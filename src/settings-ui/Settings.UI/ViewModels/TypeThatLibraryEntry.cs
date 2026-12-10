// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using TypeThat.Core;

namespace Microsoft.PowerToys.Settings.UI.ViewModels
{
    public sealed class TypeThatLibraryEntry : INotifyPropertyChanged
    {
        private string _name;

        private TypeThatLibraryEntry(TextFolder folder, SavedText text, TextFolder parentFolder, int folderCount, bool search, bool expanded = false, bool draft = false)
        {
            Folder = folder;
            Text = text;
            _name = folder?.Name ?? text.Name;
            ParentFolder = search ? parentFolder : null;
            TitleColor = folder?.TitleColor ?? text?.TitleColor ?? parentFolder?.TitleColor;
            FolderCountLabel = folder is null || draft ? string.Empty : folderCount.ToString("N0", CultureInfo.CurrentCulture);
            IsIndented = !search && parentFolder is not null;
            IsExpanded = expanded;
            IsDraft = draft;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public TextFolder Folder { get; }

        public SavedText Text { get; }

        public TextFolder ParentFolder { get; }

        public string Name => _name;

        public string TitleColor { get; }

        public bool IsFolder => Folder is not null;

        public bool IsFolderTarget => IsFolder && !IsDraft;

        public Guid? DropFolderId => IsFolderTarget ? Folder.Id : IsIndented ? Text.FolderId : null;

        public bool IsIndented { get; }

        public bool IsExpanded { get; }

        public bool IsDraft { get; }

        public string FolderCountLabel { get; }

        public static (TypeThatLibraryEntry[] Entries, string EmptyMessageKey) Browse(
            TextLibrary library, IReadOnlySet<Guid> expandedFolders, string query, SavedText textDraft = null, TextFolder folderDraft = null)
        {
            query = query?.Trim();
            var search = !string.IsNullOrEmpty(query);
            var textsByFolder = library.Texts.Where(text => text.FolderId.HasValue).ToLookup(text => text.FolderId.Value);
            var parents = library.Folders.ToDictionary(folder => folder.Id);
            var entries = new List<TypeThatLibraryEntry>();
            foreach (var folder in library.Folders)
            {
                if (search && !Matches(folder.Name, query))
                {
                    continue;
                }

                var children = textsByFolder[folder.Id];
                var expanded = !search && expandedFolders.Contains(folder.Id);
                entries.Add(new TypeThatLibraryEntry(folder, null, null, children.Count(), search, expanded));
                if (expanded)
                {
                    entries.AddRange(children.Select(text => TextEntry(text, folder)));
                    if (textDraft?.FolderId == folder.Id)
                    {
                        entries.Add(TextEntry(textDraft, folder, draft: true));
                    }
                }
            }

            if (folderDraft is not null)
            {
                entries.Add(new TypeThatLibraryEntry(folderDraft, null, null, 0, search, draft: true));
            }

            // Search results follow the library order: folders in order, then texts without a folder.
            var folderOrder = library.Folders.Select((folder, index) => (folder.Id, index)).ToDictionary(item => item.Id, item => item.index);
            var visibleTexts = library.Texts.Where(text => search
                ? Matches(text.Name, query) || Matches(text.Text, query)
                : !text.FolderId.HasValue)
                .OrderBy(text => text.FolderId is Guid id ? folderOrder[id] : int.MaxValue);
            entries.AddRange(visibleTexts.Select(text => TextEntry(text, ParentOf(text))));
            if (textDraft is not null && (search || !textDraft.FolderId.HasValue))
            {
                entries.Add(TextEntry(textDraft, ParentOf(textDraft), draft: true));
            }

            return (entries.ToArray(), entries.Count == 0 ? (search ? "LibraryNoMatches" : "LibraryEmpty") : null);

            TypeThatLibraryEntry TextEntry(SavedText text, TextFolder parent, bool draft = false) => new(null, text, parent, 0, search, draft: draft);

            TextFolder ParentOf(SavedText text) => text.FolderId is Guid id ? parents[id] : null;
        }

        public void UpdateDraftName(string name)
        {
            if (IsDraft)
            {
                UpdateName(name);
            }
        }

        public void UpdateName(string name)
        {
            if (_name != name)
            {
                _name = name;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        private static bool Matches(string value, string query) => value.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }
}
