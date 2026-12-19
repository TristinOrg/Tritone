using System;
using System.Threading.Tasks;
using Tritone.Assets;
using Tritone.Content;
using Tritone.Unity.Assets.AssetBundles;

namespace Tritone.Unity.ContentUpdates
{
    /// <summary>
    /// Activates manifest-backed AssetBundle providers only when no old content references remain.
    /// </summary>
    public sealed class ContentAssetBundleProvider : IAssetProvider
    {
        // Opens physical AssetBundle handles beneath the local content root.
        private readonly IAssetBundleSource mBundleSource;

        // Stores the currently active immutable manifest provider.
        private AssetBundleAssetProvider mProvider;

        // Stores the number of provider operations awaiting completion.
        private int mPendingCount;

        // Indicates whether content update commit and activation currently own provider access.
        private bool mUpdating;

        /// <summary>
        /// Initializes one content-managed AssetBundle provider and activates installed content when available.
        /// </summary>
        /// <param name="settings">The validated local content storage settings.</param>
        /// <param name="serializer">The local manifest serializer.</param>
        /// <param name="bundleSource">The source used to open installed AssetBundle files.</param>
        public ContentAssetBundleProvider(ContentUpdateSettings settings,
                                          IContentManifestSerializer serializer,
                                          IAssetBundleSource bundleSource)
        {
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));
            mBundleSource = bundleSource ?? throw new ArgumentNullException(nameof(bundleSource));

            var manifest = settings.LoadInstalledManifest(serializer);
            if (manifest != null)
                Activate(manifest);
        }

        /// <inheritdoc />
        public object Load(string path, Type assetType)
        {
            var provider = GetRequiredProvider();
            mPendingCount++;
            try
            {
                return provider.Load(path, assetType);
            }
            finally
            {
                mPendingCount--;
            }
        }

        /// <inheritdoc />
        public async Task<object> LoadAsync(string path, Type assetType)
        {
            var provider = GetRequiredProvider();
            mPendingCount++;
            try
            {
                return await provider.LoadAsync(path, assetType);
            }
            finally
            {
                mPendingCount--;
            }
        }

        /// <inheritdoc />
        public void Release(object asset)
        {
            mPendingCount++;
            try
            {
                mProvider?.Release(asset);
            }
            finally
            {
                mPendingCount--;
            }
        }

        /// <summary>
        /// Activates one verified local manifest after all old content references are gone.
        /// </summary>
        /// <param name="manifest">The verified manifest to activate.</param>
        internal void Activate(ContentManifest manifest)
        {
            if (manifest == null)
                throw new ArgumentNullException(nameof(manifest));
            if (mPendingCount > 0 || mProvider?.HasActiveLeases == true)
                throw new InvalidOperationException(
                    "Updated content cannot be activated while old assets are loaded or loading.");

            mProvider = new AssetBundleAssetProvider(manifest.CreateAssetBundleRegistry(),
                                                     mBundleSource);
        }

        /// <summary>
        /// Prevents new asset requests after confirming that old content has no active references.
        /// </summary>
        internal void BeginUpdate()
        {
            if (mUpdating)
                throw new InvalidOperationException("A content activation gate is already active.");
            if (mPendingCount > 0 || mProvider?.HasActiveLeases == true)
                throw new InvalidOperationException(
                    "Content cannot be updated while old assets are loaded or loading.");

            mUpdating = true;
        }

        /// <summary>
        /// Allows asset requests after content update completion or failure.
        /// </summary>
        internal void EndUpdate()
        {
            mUpdating = false;
        }

        /// <summary>
        /// Gets the active provider or reports that initial content has not been installed.
        /// </summary>
        /// <returns>The currently active AssetBundle provider.</returns>
        private AssetBundleAssetProvider GetRequiredProvider()
        {
            if (mUpdating)
                throw new InvalidOperationException(
                    "Content assets cannot be loaded while an update is active.");

            return mProvider ??
                   throw new InvalidOperationException(
                       "No active content manifest is available. Complete UpdateContentAsync before loading content assets.");
        }
    }
}
