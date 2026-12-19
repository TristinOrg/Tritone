using System;
using System.Collections.Generic;

namespace Tritone.Unity
{
    /// <summary>
    /// Tracks one reference per acquisition, including repeated loads of the same instance.
    /// </summary>
    internal abstract class LeaseScope<TKey> : IDisposable
    {
        private readonly List<(TKey Key, object Value)> mLeases = new();
        private bool mDisposed;

        protected abstract void ReleaseKey(TKey key);

        internal bool Track(TKey key, object value)
        {
            if (mDisposed)
                return false;

            mLeases.Add((key, value));
            return true;
        }

        protected bool ReleaseLease(object value)
        {
            if (mDisposed || value == null)
                return false;

            for (int i = mLeases.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(mLeases[i].Value, value))
                    continue;

                var key       = mLeases[i].Key;
                var lastIndex = mLeases.Count - 1;
                mLeases[i]    = mLeases[lastIndex];
                mLeases.RemoveAt(lastIndex);
                ReleaseKey(key);
                return true;
            }

            return false;
        }

        protected void ThrowIfDisposed()
        {
            if (mDisposed)
                throw new ObjectDisposedException(GetType().Name);
        }

        public void Dispose()
        {
            if (mDisposed)
                return;

            mDisposed = true;
            CleanupErrors errors = default;
            for (int i = mLeases.Count - 1; i >= 0; i--)
            {
                try
                {
                    ReleaseKey(mLeases[i].Key);
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            }
            mLeases.Clear();
            errors.ThrowIfAny();
        }
    }
}
