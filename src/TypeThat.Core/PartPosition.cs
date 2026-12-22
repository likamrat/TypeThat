// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    // Which part of a saved text in parts types next, counted from 0. Kept in memory only, like PausedTyping.
    public sealed record PartPosition(Guid TextId, string Text, int Next)
    {
        public int Count => TextParts.Count(Text);

        // The position after typing a part, or null once the last part is typed or the text has only one part.
        public static PartPosition? After(SavedText text, int typedPart)
        {
            ArgumentNullException.ThrowIfNull(text);
            var position = new PartPosition(text.Id, text.Text, typedPart + 1);
            return position.Next < position.Count ? position : null;
        }

        public PartPosition Back() => this with { Next = Math.Max(0, Next - 1) };

        // Like a pause, the position holds only while the saved text's content is unchanged.
        public bool CanContinue(SavedText? current) =>
            current is not null && current.Id == TextId && string.Equals(current.Text, Text, StringComparison.Ordinal) && Next < Count;
    }
}
