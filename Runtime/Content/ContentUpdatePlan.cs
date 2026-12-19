using System;
using System.Collections.Generic;

namespace Tritone.Content
{
    /// <summary>
    /// Describes the deterministic downloads and removals required to reach one remote manifest.
    /// </summary>
    public sealed class ContentUpdatePlan
    {
        // Gets the remote manifest that becomes active after a successful update.
        public ContentManifest TargetManifest { get; }

        // Gets bundles that must be downloaded in deterministic order.
        public IReadOnlyList<ContentBundle> Downloads { get; }

        // Gets local bundle files that may be removed after all downloads succeed.
        public IReadOnlyList<string> ObsoleteFiles { get; }

        // Gets the total number of bytes expected across required downloads.
        public long DownloadBytes { get; }

        // Gets whether active manifest metadata differs from the installed manifest.
        public bool ManifestChanged { get; }

        // Gets whether files or active manifest metadata must change.
        public bool HasChanges => ManifestChanged || Downloads.Count > 0 || ObsoleteFiles.Count > 0;

        /// <summary>
        /// Initializes one immutable content update plan.
        /// </summary>
        /// <param name="targetManifest">The remote manifest that the update reaches.</param>
        /// <param name="downloads">The bundles that must be downloaded.</param>
        /// <param name="obsoleteFiles">The local files that become obsolete.</param>
        /// <param name="downloadBytes">The total expected download size in bytes.</param>
        /// <param name="manifestChanged">Whether the remote manifest differs from the installed manifest.</param>
        internal ContentUpdatePlan(ContentManifest targetManifest,
                                   List<ContentBundle> downloads,
                                   List<string> obsoleteFiles,
                                   long downloadBytes,
                                   bool manifestChanged)
        {
            // The planner relinquishes the lists here. Wrap them without copying their storage.
            TargetManifest  = targetManifest;
            Downloads       = downloads == null ? Array.Empty<ContentBundle>() : downloads.AsReadOnly();
            ObsoleteFiles   = obsoleteFiles == null ? Array.Empty<string>() : obsoleteFiles.AsReadOnly();
            DownloadBytes   = downloadBytes;
            ManifestChanged = manifestChanged;
        }
    }
}
