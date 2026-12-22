// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    // A line that contains only [end], the marker ZoomIt's DemoType uses, splits a saved text into parts that are
    // typed one at a time. The marker line is never typed; the line break before it stays with the earlier part.
    public static class TextParts
    {
        public const string Marker = "[end]";

        private const uint Shift = 4;

        // Returns the parts without empty ones, so a marker at the start, at the end or twice in a row adds none.
        // A text without a marker, or with nothing but markers, is one part: the text itself.
        public static string[] Split(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            var parts = new List<string>();
            var partStart = 0;
            var lineStart = 0;
            while (lineStart <= text.Length)
            {
                var lineEnd = text.AsSpan(lineStart).IndexOfAny('\r', '\n');
                lineEnd = lineEnd < 0 ? text.Length : lineStart + lineEnd;
                var next = lineEnd == text.Length ? text.Length + 1
                    : text[lineEnd] == '\r' && lineEnd + 1 < text.Length && text[lineEnd + 1] == '\n' ? lineEnd + 2
                    : lineEnd + 1;
                if (text.AsSpan(lineStart, lineEnd - lineStart).Trim().Equals(Marker, StringComparison.OrdinalIgnoreCase))
                {
                    if (lineStart > partStart)
                    {
                        parts.Add(text[partStart..lineStart]);
                    }

                    partStart = Math.Min(next, text.Length);
                }

                lineStart = next;
            }

            if (partStart < text.Length)
            {
                parts.Add(text[partStart..]);
            }

            return parts.Count == 0 ? [text] : [.. parts];
        }

        public static int Count(string text) => Split(text).Length;

        // The text as a single run, without its marker lines, as the Settings preview types it.
        public static string WithoutMarkers(string text) => string.Concat(Split(text));

        // Shift added to a text's own shortcut goes back one part. Only texts in parts whose shortcut doesn't already
        // use Shift have one.
        public static TextShortcut? BackShortcut(SavedText text)
        {
            ArgumentNullException.ThrowIfNull(text);
            return text.Shortcut is { } shortcut && (shortcut.Modifiers & Shift) == 0 && Count(text.Text) > 1
                ? shortcut with { Modifiers = shortcut.Modifiers | Shift }
                : null;
        }
    }
}
