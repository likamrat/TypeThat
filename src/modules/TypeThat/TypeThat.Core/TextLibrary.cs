// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Buffers;
using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    public sealed record TextLibrary
    {
        public const int LegacyVersion = 1;

        public const int ImportedFileNameVersion = 2;

        public const int FoldersVersion = 3;

        public const int KeyDrivenVersion = 4;

        public const int CurrentVersion = KeyDrivenVersion;

        private static readonly SearchValues<char> TitleColorHexDigits = SearchValues.Create("0123456789ABCDEFabcdef");

        [JsonRequired]
        public int Version { get; init; } = CurrentVersion;

        [JsonRequired]
        public SavedText[] Texts { get; init; } = [];

        public TextFolder[] Folders { get; init; } = [];

        // The oldest format that can hold this library. Saving with it keeps libraries without key-driven texts
        // readable by builds that know only version 3.
        [JsonIgnore]
        public int RequiredVersion => Texts.Any(text => text.KeyDriven) ? KeyDrivenVersion : FoldersVersion;

        public string SuggestFolderCopyName(string sourceName, string copySuffix)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);
            ArgumentException.ThrowIfNullOrWhiteSpace(copySuffix);
            var names = Folders.Select(folder => folder.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (var copy = 1; ; copy++)
            {
                var suffix = copy == 1 ? $" {copySuffix}" : $" {copySuffix} {copy}";
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(suffix.Length, TextFolder.MaxNameLength);
                var length = Math.Min(sourceName.Length, TextFolder.MaxNameLength - suffix.Length);
                if (length > 0 && length < sourceName.Length && char.IsHighSurrogate(sourceName[length - 1]))
                {
                    length--;
                }

                var candidate = (sourceName[..length].TrimEnd() + suffix).TrimStart();
                if (!names.Contains(candidate))
                {
                    return candidate;
                }
            }
        }

        public (TextLibrary Library, TextFolder Folder) DuplicateFolder(Guid sourceId, string name)
        {
            var source = Folders.FirstOrDefault(folder => folder.Id == sourceId) ??
                throw new ArgumentException("The source folder does not exist.", nameof(sourceId));
            if (!TextFolder.IsValidName(name) ||
                Folders.Any(folder => string.Equals(folder.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException("The copy needs a valid, unique folder name.", nameof(name));
            }

            var duplicate = source with { Id = Guid.NewGuid(), Name = name };
            return (this with
            {
                Folders = [.. Folders, duplicate],
                Texts = [.. Texts, .. Texts.Where(text => text.FolderId == sourceId)
                    .Select(text => text.DuplicateAsDraft(text.Name) with { FolderId = duplicate.Id })],
            }, duplicate);
        }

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
            if (Version is not (LegacyVersion or ImportedFileNameVersion or FoldersVersion or CurrentVersion))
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

            if (Version < FoldersVersion && Folders.Length > 0)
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

                ValidateTitleColor(folder.TitleColor);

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

                ValidateTitleColor(text.TitleColor);
                if (Version < KeyDrivenVersion && text.KeyDriven)
                {
                    throw new InvalidDataException("Older libraries cannot contain texts typed by key presses.");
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

        private void ValidateTitleColor(string? color)
        {
            if (color is null)
            {
                return;
            }

            if (Version < FoldersVersion)
            {
                throw new InvalidDataException("Older libraries cannot contain title colors.");
            }

            if (color.Length != 7 || color[0] != '#' || color.AsSpan(1).ContainsAnyExcept(TitleColorHexDigits))
            {
                throw new InvalidDataException("A title color must be a six-digit hexadecimal RGB color (#RRGGBB).");
            }
        }
    }
}
