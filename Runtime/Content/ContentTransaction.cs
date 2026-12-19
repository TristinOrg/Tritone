using System;
using System.IO;
using System.Text;

namespace Tritone.Content
{
    /// <summary>
    /// Owns the on-disk journal, staged files and rollback of one content installation.
    /// </summary>
    internal sealed class ContentTransaction
    {
        // Defines private transaction subdirectories and marker files.
        private const string DownloadsDirectoryName = "downloads";
        private const string BackupsDirectoryName   = "backups";
        private const string CreatedDirectoryName   = "created";
        private const string ManifestNewFileName    = "manifest.new";
        private const string ManifestBackupFileName = "manifest.backup";
        private const string ManifestCreatedMarker  = "manifest.created";
        private const string CommittedMarker        = "committed";

        // Stores UTF-8 encoding without a byte-order mark.
        private static readonly UTF8Encoding sEncoding = new(false);

        // Stores validated local content paths.
        private readonly ContentUpdateSettings mSettings;

        // Converts manifests to and from their transport format.
        private readonly IContentManifestSerializer mSerializer;

        internal ContentTransaction(ContentUpdateSettings settings, IContentManifestSerializer serializer)
        {
            mSettings = settings;
            mSerializer = serializer;
        }

        internal string PrepareDownload(string fileName)
        {
            var path = GetTransactionBundlePath(DownloadsDirectoryName, fileName);
            EnsureParentDirectory(path);
            return path;
        }

        /// <summary>
        /// Loads and validates the active local manifest when one exists.
        /// </summary>
        /// <returns>The active local manifest, or null on first installation.</returns>
        internal ContentManifest LoadLocalManifest()
        {
            if (!File.Exists(mSettings.ManifestPath))
                return null;

            var content = File.ReadAllText(mSettings.ManifestPath, sEncoding);
            return mSerializer.Deserialize(content) ??
                   throw new InvalidDataException("The local manifest serializer returned null.");
        }

        /// <summary>
        /// Creates clean transaction storage and durably records the target manifest.
        /// </summary>
        /// <param name="remoteManifest">The manifest to activate after successful verification.</param>
        internal void Prepare(ContentManifest remoteManifest)
        {
            if (Directory.Exists(mSettings.TransactionPath))
                throw new InvalidOperationException("Content transaction storage was not cleaned before a new update.");

            Directory.CreateDirectory(GetTransactionPath(DownloadsDirectoryName));
            Directory.CreateDirectory(GetTransactionPath(BackupsDirectoryName));
            Directory.CreateDirectory(GetTransactionPath(CreatedDirectoryName));
            WriteAllTextDurable(GetTransactionPath(ManifestNewFileName),
                                mSerializer.Serialize(remoteManifest));
        }

        /// <summary>
        /// Moves verified files into active storage and records a durable commit marker.
        /// </summary>
        /// <param name="plan">The verified update plan to commit.</param>
        internal void Commit(ContentUpdatePlan plan)
        {
            // A case-only rename may refer to the same physical file on this volume.
            // Retire the previous spelling before installing the replacement.
            var obsoleteFiles = plan.ObsoleteFiles;
            for (int i = 0, cnt = obsoleteFiles.Count; i < cnt; i++)
                BackupBundle(obsoleteFiles[i]);

            var downloads = plan.Downloads;
            for (int i = 0, cnt = downloads.Count; i < cnt; i++)
            {
                var bundle = downloads[i];
                InstallBundle(bundle.FileName);
            }

            InstallManifest();
            WriteAllTextDurable(GetTransactionPath(CommittedMarker), string.Empty);
        }

        /// <summary>
        /// Replaces one active bundle while retaining enough state for rollback.
        /// </summary>
        /// <param name="fileName">The relative bundle file name to install.</param>
        private void InstallBundle(string fileName)
        {
            var stagedPath      = GetTransactionBundlePath(DownloadsDirectoryName, fileName);
            var destinationPath = mSettings.ResolveBundlePath(fileName);
            var backupPath      = GetTransactionBundlePath(BackupsDirectoryName, fileName);
            var createdMarker   = GetTransactionBundlePath(CreatedDirectoryName, fileName + ".marker");

            if (File.Exists(destinationPath))
            {
                EnsureParentDirectory(backupPath);
                File.Move(destinationPath, backupPath);
            }
            else
            {
                EnsureParentDirectory(createdMarker);
                WriteAllTextDurable(createdMarker, string.Empty);
            }

            EnsureParentDirectory(destinationPath);
            File.Move(stagedPath, destinationPath);
        }

        /// <summary>
        /// Moves one obsolete active bundle into transaction backup storage.
        /// </summary>
        /// <param name="fileName">The obsolete relative bundle file name.</param>
        private void BackupBundle(string fileName)
        {
            var destinationPath = mSettings.ResolveBundlePath(fileName);
            if (!File.Exists(destinationPath))
                return;

            var backupPath = GetTransactionBundlePath(BackupsDirectoryName, fileName);
            EnsureParentDirectory(backupPath);
            File.Move(destinationPath, backupPath);
        }

        /// <summary>
        /// Replaces the active manifest after all bundle file changes succeed.
        /// </summary>
        private void InstallManifest()
        {
            var stagedPath  = GetTransactionPath(ManifestNewFileName);
            var backupPath  = GetTransactionPath(ManifestBackupFileName);
            var createdPath = GetTransactionPath(ManifestCreatedMarker);
            if (File.Exists(mSettings.ManifestPath))
                File.Move(mSettings.ManifestPath, backupPath);
            else
                WriteAllTextDurable(createdPath, string.Empty);

            EnsureParentDirectory(mSettings.ManifestPath);
            File.Move(stagedPath, mSettings.ManifestPath);
        }

        /// <summary>
        /// Restores an interrupted uncommitted transaction or cleans a committed transaction.
        /// </summary>
        internal void Recover()
        {
            if (!Directory.Exists(mSettings.TransactionPath))
                return;
            if (File.Exists(GetTransactionPath(CommittedMarker)))
            {
                DeleteCommittedTransaction();
                return;
            }

            RestoreCreatedBundles();
            RestoreBundleBackups();
            RestoreManifest();
            Directory.Delete(mSettings.TransactionPath, true);
        }

        /// <summary>
        /// Removes active files that did not exist before the interrupted transaction.
        /// </summary>
        private void RestoreCreatedBundles()
        {
            var createdRoot = GetTransactionPath(CreatedDirectoryName);
            if (!Directory.Exists(createdRoot))
                return;

            var markerPaths = Directory.GetFiles(createdRoot, "*.marker", SearchOption.AllDirectories);
            for (int i = 0, cnt = markerPaths.Length; i < cnt; i++)
            {
                var relativeMarker = GetRelativePortablePath(createdRoot, markerPaths[i]);
                var relativeFile   = relativeMarker.Substring(0, relativeMarker.Length - ".marker".Length);
                var destination    = mSettings.ResolveBundlePath(relativeFile);
                if (File.Exists(destination))
                    File.Delete(destination);
            }
        }

        /// <summary>
        /// Restores every active bundle moved into transaction backup storage.
        /// </summary>
        private void RestoreBundleBackups()
        {
            var backupRoot = GetTransactionPath(BackupsDirectoryName);
            if (!Directory.Exists(backupRoot))
                return;

            var backupPaths = Directory.GetFiles(backupRoot, "*", SearchOption.AllDirectories);
            for (int i = 0, cnt = backupPaths.Length; i < cnt; i++)
            {
                var backupPath  = backupPaths[i];
                var relativeFile = GetRelativePortablePath(backupRoot, backupPath);
                var destination = mSettings.ResolveBundlePath(relativeFile);
                if (File.Exists(destination))
                    File.Delete(destination);
                EnsureParentDirectory(destination);
                File.Move(backupPath, destination);
            }
        }

        /// <summary>
        /// Restores or removes the active manifest changed by an interrupted transaction.
        /// </summary>
        private void RestoreManifest()
        {
            var backupPath  = GetTransactionPath(ManifestBackupFileName);
            var createdPath = GetTransactionPath(ManifestCreatedMarker);
            if (File.Exists(backupPath))
            {
                if (File.Exists(mSettings.ManifestPath))
                    File.Delete(mSettings.ManifestPath);
                EnsureParentDirectory(mSettings.ManifestPath);
                File.Move(backupPath, mSettings.ManifestPath);
            }
            else if (File.Exists(createdPath) && File.Exists(mSettings.ManifestPath))
                File.Delete(mSettings.ManifestPath);
        }

        /// <summary>
        /// Best-effort removes transaction backups after the durable commit marker exists.
        /// </summary>
        internal void TryDeleteCommittedTransaction()
        {
            try
            {
                DeleteCommittedTransaction();
            }
            catch (IOException)
            {
                // Retry cleanup on the next check, keeping the commit marker until then.
            }
            catch (UnauthorizedAccessException)
            {
                // A temporarily locked backup must not invalidate an installed version.
            }
        }

        private void DeleteCommittedTransaction()
        {
            // Recursive deletion has no ordering guarantee. Discard all undo records
            // before the marker so a crash during cleanup cannot undo a committed update.
            DeleteJournalDirectory(BackupsDirectoryName);
            DeleteJournalDirectory(CreatedDirectoryName);
            File.Delete(GetTransactionPath(ManifestBackupFileName));
            File.Delete(GetTransactionPath(ManifestCreatedMarker));
            Directory.Delete(mSettings.TransactionPath, true);
        }

        private void DeleteJournalDirectory(string name)
        {
            var path = GetTransactionPath(name);
            if (Directory.Exists(path))
                Directory.Delete(path, true);
        }

        /// <summary>
        /// Resolves one relative bundle path beneath a private transaction subdirectory.
        /// </summary>
        /// <param name="directoryName">The private transaction subdirectory.</param>
        /// <param name="fileName">The validated manifest bundle file name.</param>
        /// <returns>The normalized private absolute file path.</returns>
        private string GetTransactionBundlePath(string directoryName, string fileName)
        {
            mSettings.ResolveBundlePath(fileName);
            return GetTransactionPath(directoryName + "/" + fileName);
        }

        /// <summary>
        /// Resolves one private relative transaction path without allowing traversal.
        /// </summary>
        /// <param name="relativePath">The private forward-slash relative path.</param>
        /// <returns>The normalized absolute transaction path.</returns>
        private string GetTransactionPath(string relativePath)
        {
            ContentUpdateSettings.ValidateRelativePath(relativePath, nameof(relativePath));
            var platformPath = relativePath.Replace('/', Path.DirectorySeparatorChar);
            var fullPath     = Path.GetFullPath(Path.Combine(mSettings.TransactionPath, platformPath));
            var prefix       = mSettings.TransactionPath + Path.DirectorySeparatorChar;
            var comparison   = Path.DirectorySeparatorChar == '\\'
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!fullPath.StartsWith(prefix, comparison))
                throw new InvalidOperationException($"Transaction path '{relativePath}' escapes private storage.");
            return fullPath;
        }

        /// <summary>
        /// Gets one portable relative path from a known private root and child file.
        /// </summary>
        /// <param name="rootPath">The complete private root path.</param>
        /// <param name="filePath">The complete child file path.</param>
        /// <returns>A forward-slash relative path.</returns>
        private static string GetRelativePortablePath(string rootPath, string filePath)
        {
            return Path.GetRelativePath(rootPath, filePath)
                       .Replace(Path.DirectorySeparatorChar, '/');
        }

        /// <summary>
        /// Creates the parent directory of one file when necessary.
        /// </summary>
        /// <param name="filePath">The complete file path whose parent is required.</param>
        private static void EnsureParentDirectory(string filePath)
        {
            var directoryPath = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directoryPath))
                Directory.CreateDirectory(directoryPath);
        }

        /// <summary>
        /// Writes UTF-8 text and flushes it through the operating-system file buffers.
        /// </summary>
        /// <param name="filePath">The complete destination file path.</param>
        /// <param name="content">The complete text content.</param>
        private static void WriteAllTextDurable(string filePath, string content)
        {
            EnsureParentDirectory(filePath);
            using FileStream stream = new(filePath,
                                          FileMode.Create,
                                          FileAccess.Write,
                                          FileShare.None);
            using StreamWriter writer = new(stream, sEncoding, 1024, true);
            writer.Write(content);
            writer.Flush();
            stream.Flush(true);
        }
    }
}
