using System;
using System.Collections.Generic;

namespace Tritone.Unity
{
    /// <summary>
    /// Collects cleanup failures without allocating on the successful path.
    /// </summary>
    internal struct CleanupErrors
    {
        private List<Exception> mErrors;

        internal void Add(Exception error)
        {
            (mErrors ??= new List<Exception>()).Add(error);
        }

        internal void Dispose(IDisposable resource)
        {
            try
            {
                resource?.Dispose();
            }
            catch (Exception error)
            {
                Add(error);
            }
        }

        internal void ThrowIfAny()
        {
            if (mErrors != null)
                throw new AggregateException("One or more resources failed to release.", mErrors);
        }
    }
}
