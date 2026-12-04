// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Globalization;

namespace TypeThat.Core
{
    // Where typing of a saved text was interrupted. Kept in memory only.
    // TypedElements counts elements of the typed text, in which each tab is already spaces.
    public sealed record PausedTyping(Guid TextId, string Text, int TypedElements)
    {
        public int TotalElements => new StringInfo(TypingPlan.GetTypedText(Text)).LengthInTextElements;

        public static PausedTyping? After(SavedText text, int typedElements)
        {
            ArgumentNullException.ThrowIfNull(text);
            var paused = new PausedTyping(text.Id, text.Text, typedElements);
            return typedElements > 0 && typedElements < paused.TotalElements ? paused : null;
        }

        // Resuming is safe only while the saved text's content is unchanged; other edits, such as speed, apply.
        public bool CanResume(SavedText? current) =>
            current is not null && current.Id == TextId && string.Equals(current.Text, Text, StringComparison.Ordinal);
    }
}
