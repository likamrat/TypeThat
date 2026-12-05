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
            PowerToys,
            Windows,
        }

        /// <summary>
        /// Finds what already uses a text's shortcut, in the order the user is most likely to fix it.
        /// </summary>
        /// <param name="texts">Saved texts. A saved shortcut is registered by the TypeThat app, so Windows is asked only about others.</param>
        /// <param name="textId">The text being edited, which may keep its own saved shortcut.</param>
        /// <param name="shortcut">The shortcut to check.</param>
        /// <param name="picker">The picker shortcut, or null when it is turned off.</param>
        /// <param name="isAvailable">Asks Windows whether the shortcut can be registered.</param>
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

            // The TypeThat app also registers Shift with the shortcut of a text in parts to go back one part. A text's
            // own shortcut takes that key combination over, so Windows isn't asked about it.
            if (saved.Length == 0 && texts.Any(text => TextParts.BackShortcut(text) == shortcut))
            {
                return null;
            }

            return saved.Length == 0 && !isAvailable(shortcut) ? new(Kind.Windows) : null;
        }
    }
}
