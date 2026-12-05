// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Globalization;

namespace TypeThat.Core
{
    public static class TypingPlan
    {
        public const int SpacesPerTab = 4;

        public const int CharactersPerWord = 5;

        private static readonly string TabSpaces = new(' ', SpacesPerTab);

        // A typed Tab key moves focus in most apps, so each tab is typed as spaces.
        public static string GetTypedText(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            return text.Replace("\t", TabSpaces, StringComparison.Ordinal);
        }

        public static double GetCharacterMilliseconds(int wordsPerMinute) => 60000.0 / (wordsPerMinute * CharactersPerWord);

        public static bool PausesAfter(string? textElement) => textElement is "." or "," or "!" or "?" or "\r" or "\n" or "\r\n";

        // For each text element of the typed text, whether it is one of the spaces after the first that a tab becomes.
        // Typing driven by key presses types a whole tab with one key.
        public static bool[] GetTabContinuations(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            var continuations = new List<bool>();
            var elements = StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
            {
                continuations.Add(false);
                if (elements.GetTextElement() == "\t")
                {
                    for (var space = 1; space < SpacesPerTab; space++)
                    {
                        continuations.Add(true);
                    }
                }
            }

            return [.. continuations];
        }

        // Natural pauses vary each delay by ±25% around the same average, so the estimate uses that average.
        public static TimeSpan EstimateTypingTime(string text, int wordsPerMinute, bool naturalPauses)
        {
            ArgumentNullException.ThrowIfNull(text);
            ArgumentOutOfRangeException.ThrowIfLessThan(wordsPerMinute, 1);
            var elements = StringInfo.GetTextElementEnumerator(GetTypedText(text));
            var gaps = 0L;
            var pauses = 0L;
            string? previous = null;
            while (elements.MoveNext())
            {
                if (previous is not null)
                {
                    gaps++;
                    if (naturalPauses && PausesAfter(previous))
                    {
                        pauses++;
                    }
                }

                previous = elements.GetTextElement();
            }

            return TimeSpan.FromMilliseconds((gaps + (2 * pauses)) * GetCharacterMilliseconds(wordsPerMinute));
        }
    }
}
