using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Tritone.Editor.Tables
{
    /// <summary>
    /// Reads RFC-style quoted CSV and TSV sources into raw table rows.
    /// </summary>
    public sealed class DelimitedTableSourceReader : ITableSourceReader
    {
        /// <inheritdoc />
        public bool CanRead(string path)
        {
            var extension = Path.GetExtension(path);
            return extension.Equals(".csv", StringComparison.OrdinalIgnoreCase) || extension.Equals(".tsv", StringComparison.OrdinalIgnoreCase);
        }

        /// <inheritdoc />
        public TableSourceData Read(string path, TableDiagnosticCollection diagnostics)
        {
            if (!File.Exists(path))
            {
                diagnostics.Error("TRT-TABLE-1001", $"Table source '{path}' does not exist.", new TableSourceLocation(path, 0, 0));
                return null;
            }
            var delimiter = Path.GetExtension(path).Equals(".tsv", StringComparison.OrdinalIgnoreCase) ? '\t' : ',';
            using var reader = File.OpenText(path);
            return Parse(reader, delimiter, path, diagnostics);
        }

        /// <summary>Reads quoted records without buffering the file and tracks physical line numbers.</summary>
        private static TableSourceData Parse(TextReader reader, char delimiter, string path, TableDiagnosticCollection diagnostics)
        {
            var rows = new List<TableSourceRow>();
            var cells = new List<string>();
            var cell = new StringBuilder();
            string[] headers = null;
            var headerLine = 0;
            var line = 1;
            var startLine = 1;
            var quoted = false;
            var closed = false;
            while (true)
            {
                var next = reader.Read();
                var end = next < 0;
                var character = (char)next;
                var newLine = character is '\r' or '\n';
                var crlf = character == '\r' && reader.Peek() == '\n';
                if (crlf)
                    reader.Read();
                if (newLine)
                    line++;

                if (quoted)
                {
                    if (end)
                    {
                        diagnostics.Error("TRT-TABLE-1003", "Table source contains an unclosed quoted field.",
                                          new TableSourceLocation(path, startLine, cells.Count + 1));
                        return null;
                    }
                    if (character == '"')
                    {
                        if (reader.Peek() == '"')
                        {
                            cell.Append('"');
                            reader.Read();
                        }
                        else
                        {
                            quoted = false;
                            closed = true;
                        }
                    }
                    else
                    {
                        cell.Append(character);
                        if (crlf)
                            cell.Append('\n');
                    }
                    continue;
                }
                if (end || newLine || character == delimiter)
                {
                    cells.Add(cell.ToString());
                    cell.Clear();
                    closed = false;
                    if (!end && !newLine)
                        continue;
                    if (!IsEmpty(cells))
                    {
                        if (headers == null)
                        {
                            headers = cells.ToArray();
                            headerLine = startLine;
                        }
                        else if (cells.Count > headers.Length)
                        {
                            diagnostics.Error("TRT-TABLE-1005", "Table row has more cells than the header.",
                                              new TableSourceLocation(path, startLine, headers.Length + 1));
                        }
                        else
                            rows.Add(new TableSourceRow(startLine, cells.ToArray()));
                    }
                    if (end)
                        break;
                    cells.Clear();
                    startLine = line;
                    continue;
                }
                if (closed || character == '"' && cell.Length > 0)
                {
                    diagnostics.Error("TRT-TABLE-1004", "Unexpected text around a quoted field.",
                                      new TableSourceLocation(path, startLine, cells.Count + 1));
                    return null;
                }
                if (character == '"')
                    quoted = true;
                else
                    cell.Append(character);
            }
            if (headers == null)
            {
                diagnostics.Error("TRT-TABLE-1002", "Table source has no header row.", new TableSourceLocation(path, 1, 1));
                return null;
            }
            return new TableSourceData(path, headers, rows.ToArray(), headerLine);
        }

        /// <summary>Checks whether one source row contains no values.</summary>
        /// <param name="cells">The source cells.</param>
        /// <returns>True when every cell is empty.</returns>
        private static bool IsEmpty(List<string> cells)
        {
            foreach (var value in cells)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
