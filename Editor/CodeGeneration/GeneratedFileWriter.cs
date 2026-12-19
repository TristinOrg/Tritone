using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Tritone.Editor.CodeGeneration
{
    /// <summary>Stages generated outputs beside their targets and rolls back a failed batch.</summary>
    internal static class GeneratedFileWriter
    {
        private static readonly Encoding sEncoding = new UTF8Encoding(false);

        /// <summary>Replaces one output only when its normalized text changes.</summary>
        internal static bool WriteIfChanged(string path, string content)
        {
            return Commit(new[] { (path, content) });
        }

        /// <summary>Stages all changed files before publishing any of them.</summary>
        internal static bool Commit(IEnumerable<(string Path, string Content)> files)
        {
            var changes = new List<Change>();
            var committed = 0;
            try
            {
                foreach (var file in files)
                {
                    if (string.IsNullOrWhiteSpace(file.Path))
                        throw new ArgumentException("A generated output path is required.", nameof(files));
                    var path = Path.GetFullPath(file.Path);
                    var text = Normalize(file.Content ?? throw new ArgumentNullException(nameof(file.Content)));
                    var exists = File.Exists(path);
                    if (exists && string.Equals(Normalize(File.ReadAllText(path)), text, StringComparison.Ordinal))
                        continue;

                    var directory = Path.GetDirectoryName(path);
                    Directory.CreateDirectory(directory);
                    var change = new Change(path, directory, exists);
                    changes.Add(change);
                    File.WriteAllText(change.Temporary, text, sEncoding);
                }

                foreach (var change in changes)
                {
                    if (change.Backup == null)
                        File.Move(change.Temporary, change.Path);
                    else
                        File.Replace(change.Temporary, change.Path, change.Backup);
                    committed++;
                }
            }
            catch
            {
                while (committed > 0)
                {
                    var change = changes[--committed];
                    if (change.Backup == null)
                        File.Delete(change.Path);
                    else
                        File.Replace(change.Backup, change.Path, null);
                }
                throw;
            }
            finally
            {
                foreach (var change in changes)
                    Cleanup(change.Temporary);
            }

            // Backup cleanup must not attempt to roll back a fully published transaction.
            foreach (var change in changes)
                if (change.Backup != null)
                    Cleanup(change.Backup);
            return changes.Count != 0;
        }

        private static void Cleanup(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning($"Could not remove generated temporary file '{path}': {exception.Message}");
            }
        }

        private static string Normalize(string content)
        {
            return content.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        private readonly struct Change
        {
            internal readonly string Path;
            internal readonly string Temporary;
            internal readonly string Backup;

            internal Change(string path, string directory, bool exists)
            {
                Path = path;
                var prefix = System.IO.Path.Combine(directory, ".tritone-" + Guid.NewGuid().ToString("N"));
                Temporary = prefix + ".tmp";
                Backup = exists ? prefix + ".bak" : null;
            }
        }
    }
}
