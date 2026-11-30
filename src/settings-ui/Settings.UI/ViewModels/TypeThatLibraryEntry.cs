// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Globalization;
using System.Linq;
using TypeThat.Core;

namespace Microsoft.PowerToys.Settings.UI.ViewModels
{
    public sealed class TypeThatLibraryEntry
    {
        private TypeThatLibraryEntry(TextFolder folder, SavedText text, TextFolder parentFolder, int folderCount, bool showParent = true)
        {
            Folder = folder;
            Text = text;
            ParentFolder = showParent ? parentFolder : null;
            TitleColor = folder?.TitleColor ?? text?.TitleColor ?? parentFolder?.TitleColor;
            FolderCountLabel = folder is null ? string.Empty : folderCount.ToString("N0", CultureInfo.CurrentCulture);
        }

        public TextFolder Folder { get; }

        public SavedText Text { get; }

        public TextFolder ParentFolder { get; }

        public string Name => Folder?.Name ?? Text.Name;

        public string TitleColor { get; }

        public bool IsFolder => Folder is not null;

        public string FolderCountLabel { get; }

        public static (TypeThatLibraryEntry[] Entries, string EmptyMessageKey) Browse(TextLibrary library, Guid? folderId, string query)
        {
            query = query?.Trim();
            var search = !string.IsNullOrEmpty(query);
            var entries = library.Texts.Where(text => search
                ? Matches(text.Name, query) || Matches(text.Text, query)
                : text.FolderId == folderId);

            if (!search && folderId.HasValue)
            {
                var parent = library.Folders.FirstOrDefault(folder => folder.Id == folderId);
                var folderEntries = entries.Select(text => new TypeThatLibraryEntry(null, text, parent, 0, showParent: false)).ToArray();
                return (folderEntries, folderEntries.Length == 0 ? "FolderEmpty" : null);
            }

            var counts = library.Texts.Where(text => text.FolderId.HasValue).ToLookup(text => text.FolderId.Value);
            var folders = library.Folders.Where(folder => !search || Matches(folder.Name, query))
                .OrderBy(folder => folder.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(folder => new TypeThatLibraryEntry(folder, null, null, counts[folder.Id].Count()));
            var parents = search ? library.Folders.ToDictionary(folder => folder.Id) : null;
            var visible = folders.Concat(entries.Select(text => new TypeThatLibraryEntry(
                null,
                text,
                parents is not null && text.FolderId is Guid id ? parents[id] : null,
                0))).ToArray();
            return (visible, visible.Length == 0 ? (search ? "LibraryNoMatches" : "LibraryEmpty") : null);
        }

        private static bool Matches(string value, string query) => value.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }
}
