// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    public sealed record TextLibrary
    {
        public const int LegacyVersion = 1;

        public const int ImportedFileNameVersion = 2;

        public const int CurrentVersion = 3;

        [JsonRequired]
        public int Version { get; init; } = CurrentVersion;

        [JsonRequired]
        public SavedText[] Texts { get; init; } = [];

        public TextFolder[] Folders { get; init; } = [];

        public TextLibrary RemoveFolder(Guid folderId)
        {
            var folders = Folders.Where(folder => folder.Id != folderId).ToArray();
            if (folders.Length == Folders.Length)
            {
                throw new ArgumentException("The folder does not exist.", nameof(folderId));
            }

            return this with
            {
                Folders = folders,
                Texts = Texts.Select(text => text.FolderId == folderId ? text with { FolderId = null } : text).ToArray(),
            };
        }

        public void Validate()
        {
            if (Version is not (LegacyVersion or ImportedFileNameVersion or CurrentVersion))
            {
                throw new InvalidDataException("This text library version is not supported.");
            }

            if (Texts is null)
            {
                throw new InvalidDataException("The saved text list is missing.");
            }

            if (Folders is null)
            {
                throw new InvalidDataException("The saved text folder list is missing.");
            }

            if (Version < CurrentVersion && Folders.Length > 0)
            {
                throw new InvalidDataException("Older libraries cannot contain folders.");
            }

            var folderIdentifiers = new HashSet<Guid>();
            var folderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in Folders)
            {
                if (folder is null || folder.Id == Guid.Empty || !TextFolder.IsValidName(folder.Name))
                {
                    throw new InvalidDataException("The library contains an invalid folder.");
                }

                if (!folderIdentifiers.Add(folder.Id) || !folderNames.Add(folder.Name))
                {
                    throw new InvalidDataException("Folder identifiers and names must be unique.");
                }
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

                if (text.FolderId is Guid folderId && !folderIdentifiers.Contains(folderId))
                {
                    throw new InvalidDataException("A saved text refers to a folder that does not exist.");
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
