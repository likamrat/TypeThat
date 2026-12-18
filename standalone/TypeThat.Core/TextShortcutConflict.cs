// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public sealed record TextShortcutConflict(TextShortcutConflict.Kind Source, string? TextName = null)
    {
        public enum Kind
        {
            Picker,
            Text,
            Windows = 3,
        }

        // Check TypeThat's own registrations first. Windows would report them as unavailable.
        public static TextShortcutConflict? Find(
            IEnumerable<SavedText> texts,
            Guid? textId,
            TextShortcut shortcut,
            TextShortcut? picker,
            Func<TextShortcut, bool> isAvailable)
        {
            ArgumentNullException.ThrowIfNull(texts);
            ArgumentNullException.ThrowIfNull(shortcut);
            ArgumentNullException.ThrowIfNull(isAvailable);
            if (shortcut == picker)
            {
                return new(Kind.Picker);
            }

            var saved = texts.Where(text => text.Shortcut == shortcut).ToArray();
            if (saved.FirstOrDefault(text => text.Id != textId) is SavedText other)
            {
                return new(Kind.Text, other.Name);
            }

            // An explicit shortcut takes priority over the optional Back binding.
            if (saved.Length != 0 || texts.Any(text => TextParts.BackShortcut(text) == shortcut))
            {
                return null;
            }

            return isAvailable(shortcut) ? null : new(Kind.Windows);
        }
    }
}
