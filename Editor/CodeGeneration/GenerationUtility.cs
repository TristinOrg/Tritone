using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace Tritone.Editor.CodeGeneration
{
    /// <summary>
    /// Provides shared schema loading, naming, and source validation.
    /// </summary>
    internal static class GenerationUtility
    {
        private static readonly HashSet<string> sKeywords = new(StringComparer.Ordinal)
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
            "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
            "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
            "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
            "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
            "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
            "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw",
            "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using",
            "virtual", "void", "volatile", "while", "__arglist", "__makeref", "__refvalue", "__reftype"
        };

        /// <summary>Escapes C# literals, including every C# line break character.</summary>
        internal static string EscapeLiteral(string value)
        {
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"")
                        .Replace("\r", "\\r").Replace("\n", "\\n").Replace("\0", "\\0")
                        .Replace("\u0085", "\\u0085").Replace("\u2028", "\\u2028").Replace("\u2029", "\\u2029");
        }

        /// <summary>Keeps user documentation inside a single XML comment line.</summary>
        internal static string EscapeXml(string value)
        {
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
                        .Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ')
                        .Replace('\u0085', ' ').Replace('\u2028', ' ').Replace('\u2029', ' ');
        }

        /// <summary>
        /// Reads and deserializes one required JSON schema.
        /// </summary>
        /// <typeparam name="TSchema">The serializable schema root type.</typeparam>
        /// <param name="path">The project-relative schema path.</param>
        /// <returns>The parsed schema instance.</returns>
        internal static TSchema ReadSchema<TSchema>(string path) where TSchema : class
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("Tritone generation schema was not found.", path);
            var schema = JsonUtility.FromJson<TSchema>(File.ReadAllText(path));
            return schema ?? throw new InvalidDataException($"Schema '{path}' is empty or invalid.");
        }

        /// <summary>
        /// Validates one C# identifier without invoking compiler services.
        /// </summary>
        /// <param name="value">The identifier to validate.</param>
        /// <param name="label">The schema label used in validation errors.</param>
        internal static void ValidateIdentifier(string value, string label)
        {
            if (string.IsNullOrEmpty(value) || sKeywords.Contains(value) ||
                (!char.IsLetter(value[0]) && value[0] != '_'))
                throw new InvalidDataException($"{label} '{value}' is not a valid C# identifier.");
            for (int i = 1, cnt = value.Length; i < cnt; i++)
            {
                if (!char.IsLetterOrDigit(value[i]) && value[i] != '_')
                    throw new InvalidDataException($"{label} '{value}' is not a valid C# identifier.");
            }
        }

        /// <summary>
        /// Validates one dot-separated C# namespace.
        /// </summary>
        /// <param name="value">The namespace to validate.</param>
        /// <param name="label">The schema label used in validation errors.</param>
        internal static void ValidateNamespace(string value, string label)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new InvalidDataException($"{label} is required.");
            var parts = value.Split('.');
            for (int i = 0, cnt = parts.Length; i < cnt; i++)
                ValidateIdentifier(parts[i], label);
        }
    }
}
