using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Tritone.Content
{
    /// <summary>
    /// Executes serialized, transactional content updates with streaming verification and crash recovery.
    /// </summary>
    public sealed class ContentUpdater
    {
        private readonly ContentUpdateSettings mSettings;
        private readonly ContentTransaction mTransaction;

        // Retrieves remote manifest and bundle data.
        private readonly IContentUpdateSource mSource;

        // Converts manifests to and from their transport format.
        private readonly IContentManifestSerializer mSerializer;

        /// <summary>
        /// Initializes one transactional content updater.
        /// </summary>
        /// <param name="settings">The validated local storage settings.</param>
        /// <param name="source">The source used to retrieve remote content.</param>
        /// <param name="serializer">The serializer used for remote and local manifests.</param>
        public ContentUpdater(ContentUpdateSettings settings,
                              IContentUpdateSource source,
                              IContentManifestSerializer serializer)
        {
            mSettings   = settings ?? throw new ArgumentNullException(nameof(settings));
            mSource     = source ?? throw new ArgumentNullException(nameof(source));
            mSerializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
            mTransaction = new ContentTransaction(settings, serializer);
        }

        /// <summary>
        /// Checks, downloads, verifies, commits, and activates the latest remote content.
        /// </summary>
        /// <param name="progress">The optional progress callback.</param>
        /// <param name="cancellationToken">The token used to cancel work before the commit stage.</param>
        /// <returns>A task containing the active manifest and executed update plan.</returns>
        public async Task<ContentUpdateResult> UpdateAsync(Action<ContentUpdateProgress> progress = null,
                                                           CancellationToken cancellationToken = default)
        {
            using var lease = await ContentRootLock.AcquireAsync(mSettings.RootPath, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(mSettings.RootPath);
            mTransaction.Recover();
            Report(progress, EContentUpdateStage.Checking, null, 0, 0, 0, 0);

            cancellationToken.ThrowIfCancellationRequested();
            var localManifest = mTransaction.LoadLocalManifest();
            var remoteContent = await mSource.GetManifestAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var remoteManifest = mSerializer.Deserialize(remoteContent) ??
                                 throw new InvalidDataException("The manifest serializer returned null.");
            mSettings.ValidateBundlePaths(remoteManifest);
            var damaged = await FindDamagedFilesAsync(localManifest, remoteManifest, cancellationToken);
            var plan = ContentUpdatePlanner.CreatePlan(localManifest, remoteManifest,
                damaged == null ? null : bundle => !damaged.Contains(bundle.FileName));
            cancellationToken.ThrowIfCancellationRequested();
            if (!plan.HasChanges)
            {
                Report(progress, EContentUpdateStage.Completed, null, 0, 0, 0, 0);
                return new ContentUpdateResult(localManifest, remoteManifest, plan);
            }

            try
            {
                mTransaction.Prepare(remoteManifest);
                await DownloadAndVerifyAsync(plan, progress, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                Report(progress,
                       EContentUpdateStage.Committing,
                       null,
                       plan.DownloadBytes,
                       plan.DownloadBytes,
                       plan.Downloads.Count,
                       plan.Downloads.Count);
                mTransaction.Commit(plan);
            }
            catch (Exception exception)
            {
                try
                {
                    mTransaction.Recover();
                }
                catch (Exception rollbackException)
                {
                    throw new AggregateException("Content update failed and transaction rollback also failed.",
                                                 exception,
                                                 rollbackException);
                }
                throw;
            }

            mTransaction.TryDeleteCommittedTransaction();
            Report(progress,
                   EContentUpdateStage.Completed,
                   null,
                   plan.DownloadBytes,
                   plan.DownloadBytes,
                   plan.Downloads.Count,
                   plan.Downloads.Count);
            return new ContentUpdateResult(localManifest, remoteManifest, plan);
        }

        // A matching manifest cannot establish the integrity of the installed bytes.
        // Stream only potential reuse candidates, without scheduling a Unity frame per file.
        private async Task<HashSet<string>> FindDamagedFilesAsync(ContentManifest local,
                                                                   ContentManifest remote,
                                                                   CancellationToken cancellationToken)
        {
            if (local == null)
                return null;

            HashSet<string> damaged = null;
            var bundles = remote.Bundles;
            for (var i = 0; i < bundles.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var bundle = bundles[i];
                if (!ContentUpdatePlanner.HasMatchingLocalFile(local, bundle))
                    continue;

                var file = new FileInfo(mSettings.ResolveBundlePath(bundle.FileName));
                if (file.Exists && file.Length == bundle.Size)
                {
                    var hash = await ContentHashUtility.ComputeSha256Async(file.FullName, cancellationToken)
                                                       .ConfigureAwait(false);
                    if (string.Equals(hash, bundle.Hash, StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                damaged ??= new HashSet<string>(StringComparer.Ordinal);
                damaged.Add(bundle.FileName);
            }
            return damaged;
        }

        /// <summary>
        /// Downloads and verifies every planned bundle before any active file is modified.
        /// </summary>
        /// <param name="plan">The deterministic update plan.</param>
        /// <param name="progress">The optional progress callback.</param>
        /// <param name="cancellationToken">The token used to cancel download and verification.</param>
        /// <returns>A task completed after every staged file is verified.</returns>
        private async Task DownloadAndVerifyAsync(ContentUpdatePlan plan,
                                                  Action<ContentUpdateProgress> progress,
                                                  CancellationToken cancellationToken)
        {
            long completedBytes = 0;
            var downloads       = plan.Downloads;
            for (int i = 0, cnt = downloads.Count; i < cnt; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var bundle          = downloads[i];
                var destinationPath = mTransaction.PrepareDownload(bundle.FileName);

                long currentBytes = 0;
                await mSource.DownloadBundleAsync(
                    bundle,
                    destinationPath,
                    progress == null ? null : bytes =>
                    {
                        var received = Math.Min(bytes, bundle.Size);
                        if (received <= currentBytes)
                            return;

                        currentBytes = received;
                        Report(progress,
                               EContentUpdateStage.Downloading,
                               bundle.FileName,
                               completedBytes + currentBytes,
                               plan.DownloadBytes,
                               i,
                               downloads.Count);
                    },
                    cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();
                Report(progress,
                       EContentUpdateStage.Verifying,
                       bundle.FileName,
                       completedBytes + bundle.Size,
                       plan.DownloadBytes,
                       i,
                       downloads.Count);
                await VerifyBundleAsync(bundle, destinationPath, cancellationToken);
                completedBytes += bundle.Size;
                Report(progress,
                       EContentUpdateStage.Downloading,
                       bundle.FileName,
                       completedBytes,
                       plan.DownloadBytes,
                       i + 1,
                       downloads.Count);
            }
        }

        /// <summary>
        /// Verifies one staged bundle size and SHA-256 hash.
        /// </summary>
        /// <param name="bundle">The expected remote bundle metadata.</param>
        /// <param name="filePath">The complete staged file path.</param>
        /// <param name="cancellationToken">The token used to cancel hashing.</param>
        /// <returns>A task completed when verification succeeds.</returns>
        private static async Task VerifyBundleAsync(ContentBundle bundle,
                                                    string filePath,
                                                    CancellationToken cancellationToken)
        {
            if (!File.Exists(filePath))
                throw new InvalidDataException($"Downloaded bundle '{bundle.FileName}' does not exist.");

            var actualSize = new FileInfo(filePath).Length;
            if (actualSize != bundle.Size)
                throw new InvalidDataException($"Downloaded bundle '{bundle.FileName}' size mismatch. Expected {bundle.Size}, received {actualSize}.");

            var actualHash = await ContentHashUtility.ComputeSha256Async(filePath, cancellationToken);
            if (!string.Equals(actualHash, bundle.Hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Downloaded bundle '{bundle.FileName}' SHA-256 mismatch.");
        }

        /// <summary>
        /// Invokes the optional progress callback with one immutable value snapshot.
        /// </summary>
        /// <param name="progress">The optional callback.</param>
        /// <param name="stage">The current update stage.</param>
        /// <param name="fileName">The current file name, or null.</param>
        /// <param name="completedBytes">The completed download bytes.</param>
        /// <param name="totalBytes">The total planned download bytes.</param>
        /// <param name="completedFiles">The number of verified files.</param>
        /// <param name="totalFiles">The total number of planned files.</param>
        private static void Report(Action<ContentUpdateProgress> progress,
                                   EContentUpdateStage stage,
                                   string fileName,
                                   long completedBytes,
                                   long totalBytes,
                                   int completedFiles,
                                   int totalFiles)
        {
            if (progress == null)
                return;

            ContentUpdateProgress value = new(stage,
                                              fileName,
                                              completedBytes,
                                              totalBytes,
                                              completedFiles,
                                              totalFiles);
            progress.Invoke(value);
        }
    }
}
