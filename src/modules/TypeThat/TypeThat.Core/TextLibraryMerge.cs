// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TypeThat.Core
{
    public static class TextLibraryMerge
    {
        public static Result Merge(
            TextLibrary destination,
            TextLibrary incoming,
            TextShortcut? pickerShortcut,
            Func<TextShortcut, bool> isShortcutAvailable,
            Func<string, string> importedCopyName)
        {
            ArgumentNullException.ThrowIfNull(isShortcutAvailable);
            ArgumentNullException.ThrowIfNull(importedCopyName);
            destination = TextLibraryJson.Validate(destination);
            incoming = TextLibraryJson.Validate(incoming);

            var texts = destination.Texts.ToDictionary(text => text.Id);
            var originalIds = incoming.Texts.Select(text => text.Id).ToHashSet();
            var shortcuts = destination.Texts.Where(text => text.Shortcut is not null).Select(text => text.Shortcut!).ToHashSet();
            if (pickerShortcut is not null)
            {
                shortcuts.Add(pickerShortcut);
            }

            var added = new List<SavedText>();
            var cleared = new List<ClearedShortcut>();
            int copies = 0;
            foreach (var source in incoming.Texts)
            {
                var existing = texts.GetValueOrDefault(source.Id);
                if (IsSameText(existing, source))
                {
                    continue;
                }

                bool isCopy = existing is not null;
                var imported = isCopy ? source with { Name = importedCopyName(source.Name) } : source;
                var derivedId = source.Id;
                if (isCopy || source.Shortcut is not null)
                {
                    // Look up a previous import before checking availability: its own shortcut may now be registered.
                    if (TryFindPreviousImport(source, imported, isCopy, texts, originalIds, out derivedId))
                    {
                        continue;
                    }
                }

                if (source.Shortcut is TextShortcut shortcut &&
                    (shortcuts.Contains(shortcut) || !isShortcutAvailable(shortcut)))
                {
                    cleared.Add(new ClearedShortcut(imported.Name, shortcut));
                    imported = imported with { Id = derivedId, Shortcut = null };
                }
                else if (source.Shortcut is not null)
                {
                    shortcuts.Add(source.Shortcut);
                }

                if (isCopy)
                {
                    imported = imported with { Id = derivedId };
                    copies++;
                }

                texts.Add(imported.Id, imported);
                added.Add(imported);
            }

            var folders = MergeFolders(destination, incoming, out var folderChanges);
            var merged = destination with { Texts = [.. destination.Texts, .. added], Folders = folders };
            merged.Validate();
            return new Result(merged, added.Count, copies, incoming.Texts.Length - added.Count, cleared, folders.Length - destination.Folders.Length, folderChanges);
        }

        private static bool TryFindPreviousImport(
            SavedText source,
            SavedText imported,
            bool isCopy,
            Dictionary<Guid, SavedText> destination,
            HashSet<Guid> originalIds,
            out Guid id)
        {
            // Namespace and all original fields take part, not just text content or title.
            using var sha = SHA256.Create();
            using var crypto = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
            using (var fields = new BinaryWriter(crypto, Encoding.UTF8, leaveOpen: true))
            {
                fields.Write("TypeThat.Library.Import.v1");
                fields.Write(isCopy);
                fields.Write(source.Id.ToByteArray());
                fields.Write(source.Name);
                fields.Write(source.Text);
                fields.Write(source.WordsPerMinute);
                fields.Write(source.StartDelayMilliseconds);
                fields.Write(source.NaturalPauses);
                fields.Write(source.SourceFileName ?? string.Empty);
                fields.Write((source.FolderId ?? Guid.Empty).ToByteArray());
                fields.Write(source.Shortcut?.Modifiers ?? 0);
                fields.Write(source.Shortcut?.Key ?? 0);
                if (source.TitleColor is not null)
                {
                    // Preserve the deterministic IDs of previously imported texts without a custom color.
                    fields.Write(source.TitleColor.ToUpperInvariant());
                }

                if (source.KeyDriven)
                {
                    fields.Write("KeyDriven");
                }
            }

            crypto.FlushFinalBlock();
            Span<byte> candidate = stackalloc byte[32 + sizeof(int)];
            sha.Hash!.CopyTo(candidate);
            Span<byte> digest = stackalloc byte[32];
            for (int attempt = 0; ; attempt++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(candidate[32..], attempt);
                SHA256.HashData(candidate, digest);
                digest[7] = (byte)((digest[7] & 0x0F) | 0x80);
                digest[8] = (byte)((digest[8] & 0x3F) | 0x80);
                id = new Guid(digest[..16]);
                if (originalIds.Contains(id))
                {
                    continue;
                }

                if (!destination.TryGetValue(id, out var found))
                {
                    return false;
                }

                var expected = imported with { Id = id };
                if ((isCopy && IsSameText(found, expected)) || IsSameText(found, expected with { Shortcut = null }))
                {
                    return true;
                }
            }
        }

        private static bool IsSameText(SavedText? existing, SavedText expected) =>
            existing == expected ||
            (existing is not null &&
             string.Equals(existing.TitleColor, expected.TitleColor, StringComparison.OrdinalIgnoreCase) &&
             existing == expected with { TitleColor = existing.TitleColor });

        private static TextFolder[] MergeFolders(TextLibrary destination, TextLibrary incoming, out List<FolderChange> changes)
        {
            var added = new List<TextFolder>();
            changes = [];
            var existing = destination.Folders.ToDictionary(folder => folder.Id);
            var usedNames = destination.Folders.Select(folder => folder.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var reservedNames = incoming.Folders.Select(folder => folder.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in incoming.Folders)
            {
                if (existing.TryGetValue(folder.Id, out var current))
                {
                    var colorDiffers = !string.Equals(folder.TitleColor, current.TitleColor, StringComparison.OrdinalIgnoreCase);
                    if (colorDiffers || !string.Equals(folder.Name, current.Name, StringComparison.Ordinal))
                    {
                        changes.Add(new FolderChange(folder.Name, current.Name, KeptExisting: true, KeptExistingColor: colorDiffers));
                    }

                    continue;
                }

                var name = folder.Name.Trim();
                if (!usedNames.Add(name))
                {
                    for (int index = 2; ; index++)
                    {
                        var suffix = $" ({index.ToString(CultureInfo.InvariantCulture)})";
                        int length = Math.Min(name.Length, TextFolder.MaxNameLength - suffix.Length);
                        if (length < name.Length && char.IsHighSurrogate(name[length - 1]))
                        {
                            length--;
                        }

                        var adjusted = name[..length].TrimEnd() + suffix;
                        if (!reservedNames.Contains(adjusted) && usedNames.Add(adjusted))
                        {
                            added.Add(folder with { Name = adjusted });
                            changes.Add(new FolderChange(folder.Name, adjusted, KeptExisting: false));
                            break;
                        }
                    }
                }
                else
                {
                    added.Add(folder);
                }
            }

            return [.. destination.Folders, .. added];
        }

        public sealed record Result(
            TextLibrary Library,
            int AddedTexts,
            int ConflictCopies,
            int AlreadyPresent,
            IReadOnlyList<ClearedShortcut> ClearedShortcuts,
            int AddedFolders,
            IReadOnlyList<FolderChange> FolderChanges);

        public sealed record ClearedShortcut(string Name, TextShortcut Shortcut);

        public sealed record FolderChange(string IncomingName, string DestinationName, bool KeptExisting, bool KeptExistingColor = false);
    }
}
