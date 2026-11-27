// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    public sealed record TextLibrary
    {
        public const int LegacyVersion = 1;

        // Version 2 adds the optional SourceFileName for texts imported from a file.
        public const int CurrentVersion = 2;

        [JsonRequired]
        public int Version { get; init; } = CurrentVersion;

        [JsonRequired]
        public SavedText[] Texts { get; init; } = [];

        public void Validate()
        {
            if (Version is not (LegacyVersion or CurrentVersion))
            {
                throw new InvalidDataException("This text library version is not supported.");
            }

            if (Texts is null)
            {
                throw new InvalidDataException("The saved text list is missing.");
            }

            var identifiers = new HashSet<Guid>();
            var shortcuts = new HashSet<TextShortcut>();
            foreach (var text in Texts)
            {
                if (text is null)
                {
                    throw new InvalidDataException("The library contains a missing saved text.");
                }

                text.Validate();
                if (Version == LegacyVersion && text.SourceFileName is not null)
                {
                    throw new InvalidDataException("Version 1 libraries cannot record imported file names.");
                }

                if (!identifiers.Add(text.Id))
                {
                    throw new InvalidDataException("Saved text identifiers must be unique.");
                }

                if (text.Shortcut is not null && !shortcuts.Add(text.Shortcut))
                {
                    throw new InvalidDataException("A shortcut cannot be assigned to more than one text.");
                }
            }
        }
    }
}
