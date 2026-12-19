using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Tritone.Unity.Assets
{
    /// <summary>
    /// Executes dependency cache operations through Unity Addressables.
    /// </summary>
    public sealed class UnityAddressablesDownloadBackend : IAddressablesDownloadBackend
    {
        /// <inheritdoc />
        public async Task<long> GetDownloadSizeAsync(string key, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var handle = Addressables.GetDownloadSizeAsync(key);
            try
            {
                var size = await AddressablesOperation.WaitAsync(handle);
                cancellationToken.ThrowIfCancellationRequested();
                AddressablesOperation.Validate(handle, "get Addressables download size");
                return size;
            }
            finally
            {
                Addressables.Release(handle);
            }
        }

        /// <inheritdoc />
        public async Task DownloadDependenciesAsync(string key, Action<AddressablesDownloadProgress> progress, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var handle = Addressables.DownloadDependenciesAsync(key, false);
            try
            {
                while (!handle.IsDone)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ReportProgress(handle, progress);
                    await Task.Yield();
                }

                cancellationToken.ThrowIfCancellationRequested();
                AddressablesOperation.Validate(handle, "download Addressables dependencies");
                ReportProgress(handle, progress);
            }
            finally
            {
                Addressables.Release(handle);
            }
        }

        /// <inheritdoc />
        public async Task<bool> ClearDependencyCacheAsync(string key, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var handle = Addressables.ClearDependencyCacheAsync(key, false);
            try
            {
                var cleared = await AddressablesOperation.WaitAsync(handle);
                cancellationToken.ThrowIfCancellationRequested();
                AddressablesOperation.Validate(handle, "clear Addressables dependency cache");
                return cleared;
            }
            finally
            {
                Addressables.Release(handle);
            }
        }

        /// <summary>
        /// Reports one operation download snapshot when a listener exists.
        /// </summary>
        /// <param name="handle">The active dependency operation.</param>
        /// <param name="progress">The optional progress callback.</param>
        private static void ReportProgress(AsyncOperationHandle handle, Action<AddressablesDownloadProgress> progress)
        {
            if (progress == null)
                return;

            var status = handle.GetDownloadStatus();
            progress.Invoke(new AddressablesDownloadProgress(status.DownloadedBytes, status.TotalBytes));
        }
    }
}
