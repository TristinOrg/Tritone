using System.Threading.Tasks;
using Tritone.Tables;

namespace Tritone.Unity.Tables
{
    /// <summary>
    /// Tracks table references so its owner can release them as one lifetime.
    /// </summary>
    internal sealed class TableScope : LeaseScope<TableKey>, ITableScope
    {
        // Stores the shared table module.
        private readonly TableModule mModule;

        /// <summary>
        /// Initializes one empty table ownership scope.
        /// </summary>
        /// <param name="module">The shared table module.</param>
        internal TableScope(TableModule module)
        {
            mModule = module;
        }

        /// <inheritdoc />
        public Table<TKey, TRow> Load<TKey, TRow>(string path) where TRow : ITableRow<TKey>
        {
            ThrowIfDisposed();
            return mModule.Load<TKey, TRow>(this, path);
        }

        /// <inheritdoc />
        public Task<Table<TKey, TRow>> LoadAsync<TKey, TRow>(string path)
            where TRow : ITableRow<TKey>
        {
            ThrowIfDisposed();
            return mModule.LoadAsync<TKey, TRow>(this, path);
        }

        /// <inheritdoc />
        public bool Release<TKey, TRow>(Table<TKey, TRow> table) where TRow : ITableRow<TKey>
        {
            return ReleaseLease(table);
        }

        protected override void ReleaseKey(TableKey key)
        {
            mModule.Release(key);
        }
    }
}
