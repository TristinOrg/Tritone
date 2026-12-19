using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.AddressableAssets;

namespace Tritone.Unity.Assets
{
    /// <summary>
    /// Executes catalog operations through Unity Addressables and releases every operation handle.
    /// </summary>
    public sealed class UnityAddressablesCatalogBackend : IAddressablesCatalogBackend
    {
        /// <inheritdoc />
        public async Task<IReadOnlyList<string>> CheckForUpdatesAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var handle = Addressables.CheckForCatalogUpdates(false);
            try
            {
                var catalogs = await AddressablesOperation.WaitAsync(handle);
                cancellationToken.ThrowIfCancellationRequested();
                AddressablesOperation.Validate(handle, "check Addressables catalogs");
                return CopyStrings(catalogs);
            }
            finally
            {
                Addressables.Release(handle);
            }
        }

        /// <inheritdoc />
        public async Task<IReadOnlyList<string>> UpdateCatalogsAsync(IReadOnlyList<string> catalogIds, CancellationToken cancellationToken)
        {
            if (catalogIds == null)
                throw new ArgumentNullException(nameof(catalogIds));

            cancellationToken.ThrowIfCancellationRequested();
            var handle = Addressables.UpdateCatalogs(catalogIds, false);
            try
            {
                var locators = await AddressablesOperation.WaitAsync(handle);
                cancellationToken.ThrowIfCancellationRequested();
                AddressablesOperation.Validate(handle, "update Addressables catalogs");
                var locatorIds = new string[locators.Count];
                for (int i = 0, cnt = locators.Count; i < cnt; i++)
                    locatorIds[i] = locators[i].LocatorId;
                return locatorIds;
            }
            finally
            {
                Addressables.Release(handle);
            }
        }

        /// <summary>
        /// Copies Unity-owned catalog results before their operation handle is released.
        /// </summary>
        /// <param name="values">The Unity-owned string list.</param>
        /// <returns>An independently owned immutable result view.</returns>
        private static IReadOnlyList<string> CopyStrings(IList<string> values)
        {
            if (values == null || values.Count == 0)
                return Array.Empty<string>();

            var result = new string[values.Count];
            for (int i = 0, cnt = values.Count; i < cnt; i++)
                result[i] = values[i];
            return result;
        }
    }
}
