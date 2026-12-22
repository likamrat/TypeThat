// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Buffers;
using System.Text;
using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    public sealed record SavedText(
        Guid Id,
        string Name,
        string Text,
        int WordsPerMinute = SavedText.DefaultWordsPerMinute,
        int StartDelayMilliseconds = 2000,
        bool NaturalPauses = true,
        TextShortcut? Shortcut = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceFileName = null)
    {
        public const int DefaultWordsPerMinute = 50;

        public const int MinWordsPerMinute = 20;

        public const int MaxWordsPerMinute = 1000;

        public const int MaxSourceFileNameLength = 255;

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? FolderId { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? TitleColor { get; init; }

        // Each key the user presses types the next text element, so speed, natural pauses and the start delay don't apply.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool KeyDriven { get; init; }

        // A speed the user types is rounded to whole words and kept in range. An empty or invalid entry keeps the current speed.
        public static int CoerceWordsPerMinute(double value, int current) => double.IsFinite(value)
            ? (int)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), MinWordsPerMinute, MaxWordsPerMinute)
            : current;

        public SavedText DuplicateAsDraft(string name) =>
            this with { Id = Guid.NewGuid(), Name = name, Shortcut = null };

        public void Validate()
        {
            if (Id == Guid.Empty)
            {
                throw new ArgumentException("A saved text must have a stable identifier.");
            }

            ArgumentException.ThrowIfNullOrWhiteSpace(Name);
            ArgumentException.ThrowIfNullOrEmpty(Text);
            ArgumentOutOfRangeException.ThrowIfLessThan(WordsPerMinute, MinWordsPerMinute);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(WordsPerMinute, MaxWordsPerMinute);
            ArgumentOutOfRangeException.ThrowIfNegative(StartDelayMilliseconds);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(StartDelayMilliseconds, 10000);
            if (SourceFileName is not null && !IsLeafFileName(SourceFileName))
            {
                throw new ArgumentException("The imported file name must be a file name without a folder path.");
            }

            Shortcut?.Validate();
            if (Shortcut == new TextShortcut(3, 0x54))
            {
                throw new ArgumentException("Ctrl+Alt+T is reserved for the default TypeThat picker shortcut.");
            }

            var remaining = Text.AsSpan();
            while (!remaining.IsEmpty)
            {
                if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != OperationStatus.Done)
                {
                    throw new ArgumentException("Saved text contains an incomplete Unicode character.");
                }

                if (Rune.IsControl(rune) && rune.Value is not ('\r' or '\n' or '\t'))
                {
                    throw new ArgumentException("Saved text contains an unsupported control character.");
                }

                remaining = remaining[consumed..];
            }
        }

        private static bool IsLeafFileName(string fileName) =>
            !string.IsNullOrWhiteSpace(fileName) &&
            fileName.Length <= MaxSourceFileNameLength &&
            fileName is not ("." or "..") &&
            fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }
}
