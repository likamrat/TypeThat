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
    public sealed class TypeThatLibraryScope(string name, string glyph, Guid? folderId = null, bool showsAllTexts = false) : INotifyPropertyChanged
    {
        private int _textCount;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Name { get; } = name;

        public string Glyph { get; } = glyph;

        public Guid? FolderId { get; } = folderId;

        public bool ShowsAllTexts { get; } = showsAllTexts;

        public string TextCountLabel => FolderId.HasValue ? _textCount.ToString("N0", CultureInfo.CurrentCulture) : string.Empty;

        public static void RefreshFolderCounts(IEnumerable<TypeThatLibraryScope> folders, TextLibrary library)
        {
            var textsByFolder = library.Texts.Where(text => text.FolderId.HasValue).ToLookup(text => text.FolderId);
            foreach (var folder in folders)
            {
                folder.UpdateTextCount(textsByFolder[folder.FolderId].Count());
            }
        }

        public (SavedText[] VisibleTexts, string EmptyMessageKey) Browse(TextLibrary library, string query, TypeThatLibrarySourceFilter source = TypeThatLibrarySourceFilter.All)
        {
            var texts = ShowsAllTexts ? library.Texts : library.Texts.Where(text => text.FolderId == FolderId).ToArray();
            if (texts.Length == 0)
            {
                var emptyKey = FolderId.HasValue ? "FolderEmpty" : ShowsAllTexts ? "LibraryEmpty" : "UnfiledEmpty";
                return (texts, emptyKey);
            }

            if (source == TypeThatLibrarySourceFilter.All && string.IsNullOrEmpty(query))
            {
                return (texts, null);
            }

            var visible = texts.Where(text =>
                (source == TypeThatLibrarySourceFilter.All ||
                    source == (text.SourceFileName is null ? TypeThatLibrarySourceFilter.Entered : TypeThatLibrarySourceFilter.File)) &&
                (string.IsNullOrEmpty(query) ||
                    text.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                    text.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase))).ToArray();
            return (visible, visible.Length == 0 ? "LibraryNoMatches" : null);
        }

        private void UpdateTextCount(int count)
        {
            if (_textCount != count)
            {
                _textCount = count;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TextCountLabel)));
            }
        }
    }
}
