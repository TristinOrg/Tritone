using System;
using System.Collections.Generic;

namespace Tritone.Kernel
{
    /// <summary>
    /// Owns disposable resources that share one module lifetime.
    /// </summary>
    public sealed class ModuleScope : IDisposable
    {
        // Coordinates first-use worker registration with module shutdown.
        internal object SyncRoot { get; } = new();

        // Stores owned resources in acquisition order.
        private List<IDisposable> mResources;

        // Indicates whether this scope has completed disposal.
        private volatile bool mDisposed;

        /// <summary>
        /// Adds one resource to this module lifetime.
        /// </summary>
        /// <typeparam name="T">The disposable resource type.</typeparam>
        /// <param name="resource">The resource whose ownership is transferred to this scope.</param>
        /// <returns>The same resource for concise creation and ownership.</returns>
        public T Own<T>(T resource) where T : class, IDisposable
        {
            if (resource == null)
                throw new ArgumentNullException(nameof(resource));
            lock (SyncRoot)
            {
                ThrowIfDisposed();
                mResources ??= new List<IDisposable>(4);
                mResources.Add(resource);
                return resource;
            }
        }

        internal void ThrowIfDisposed()
        {
            if (mDisposed)
                throw new ObjectDisposedException(nameof(ModuleScope));
        }

        /// <summary>
        /// Releases every owned resource in reverse acquisition order.
        /// </summary>
        public void Dispose()
        {
            List<IDisposable> resources;
            lock (SyncRoot)
            {
                if (mDisposed)
                    return;
                mDisposed  = true;
                resources  = mResources;
                mResources = null;
            }
            if (resources == null)
                return;

            List<Exception> exceptions = null;
            for (int i = resources.Count - 1; i >= 0; i--)
            {
                try
                {
                    resources[i].Dispose();
                }
                catch (Exception exception)
                {
                    exceptions ??= new List<Exception>();
                    exceptions.Add(exception);
                }
            }

            if (exceptions != null)
                throw new AggregateException(
                    "One or more module-owned resources failed to release.",
                    exceptions);
        }
    }
}
