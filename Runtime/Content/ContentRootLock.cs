using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Tritone.Content
{
    // A transaction directory belongs to a root, not to an updater instance.
    // Count queued callers as well as the owner so idle roots can be forgotten.
    internal sealed class ContentRootLock : IDisposable
    {
        private static readonly Dictionary<string, ContentRootLock> sRoots = new(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim mGate = new(1, 1);
        private readonly string mRoot;
        private int mUsers;

        private ContentRootLock(string root)
        {
            mRoot = root;
        }

        private static ContentRootLock Retain(string root)
        {
            root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            lock (sRoots)
            {
                if (!sRoots.TryGetValue(root, out var entry))
                    sRoots.Add(root, entry = new ContentRootLock(root));
                entry.mUsers++;
                return entry;
            }
        }

        // Constructors must not block Unity's synchronization context behind an active update.
        internal static ContentRootLock AcquireForStartup(string root)
        {
            var entry = Retain(root);
            if (entry.mGate.Wait(0))
                return entry;

            entry.ReleaseReference();
            throw new InvalidOperationException("Content cannot be opened during an active update.");
        }

        internal static async Task<ContentRootLock> AcquireAsync(string root, CancellationToken cancellationToken)
        {
            var entry = Retain(root);
            try
            {
                await entry.mGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                return entry;
            }
            catch
            {
                entry.ReleaseReference();
                throw;
            }
        }

        public void Dispose()
        {
            mGate.Release();
            ReleaseReference();
        }

        private void ReleaseReference()
        {
            lock (sRoots)
            {
                if (--mUsers == 0)
                {
                    sRoots.Remove(mRoot);
                    mGate.Dispose();
                }
            }
        }
    }
}
