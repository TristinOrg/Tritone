using System.Threading.Tasks;
using Tritone.Assets;

namespace Tritone.Unity.Assets
{
    /// <summary>
    /// Tracks asset references so its owner can release them as one lifetime.
    /// </summary>
    internal sealed class AssetScope : LeaseScope<AssetKey>, IAssetScope
    {
        // Stores the shared asset module.
        private readonly AssetModule mModule;

        /// <summary>
        /// Initializes an empty ownership scope.
        /// </summary>
        internal AssetScope(AssetModule module)
        {
            mModule = module;
        }

        /// <inheritdoc />
        public T Load<T>(string path) where T : class
        {
            ThrowIfDisposed();
            return mModule.Load<T>(this, path);
        }

        /// <inheritdoc />
        public Task<T> LoadAsync<T>(string path) where T : class
        {
            ThrowIfDisposed();
            return mModule.LoadAsync<T>(this, path);
        }

        /// <inheritdoc />
        public bool Release<T>(T asset) where T : class
        {
            return ReleaseLease(asset);
        }

        protected override void ReleaseKey(AssetKey key)
        {
            mModule.Release(key);
        }
    }
}
