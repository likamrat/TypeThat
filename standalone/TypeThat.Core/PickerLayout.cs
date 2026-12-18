// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public static class PickerLayout
    {
        public static PickerGroup[] Build(PickerState state, IReadOnlyList<SavedText> texts, IReadOnlyList<TextFolder> folders, string? query)
        {
            var search = query?.Trim() ?? string.Empty;
            var foldersById = new Dictionary<Guid, TextFolder>();
            var folderOrder = folders.Where(folder => foldersById.TryAdd(folder.Id, folder)).ToArray();

            TextFolder? FolderOf(SavedText text) => text.FolderId is Guid id && foldersById.TryGetValue(id, out var folder) ? folder : null;

            // Text rows are built in display order. Folder headers don't consume a digit.
            var number = 0;
            PickerRow TextRow(SavedText text, bool indented, bool showsFolder)
            {
                var folder = FolderOf(text);
                return new(text, folder)
                {
                    IsPinned = state.IsPinned(text.Id),
                    IsIndented = indented,
                    ShowsFolder = showsFolder && folder is not null,
                    Number = number < PickerState.NumberedCount ? ++number : 0,
                };
            }

            var groups = new List<PickerGroup>();
            if (search.Length == 0)
            {
                var favorites = state.Favorites(texts);
                if (favorites.Length > 0)
                {
                    groups.Add(new PickerGroup(PickerGroupKind.Favorites, null, false, favorites.Select(text => TextRow(text, false, true)).ToArray()));
                }

                var listed = favorites.Select(text => text.Id).ToHashSet();
                var byFolder = texts.Where(text => FolderOf(text) is not null).ToLookup(text => text.FolderId!.Value);
                var rows = new List<PickerRow>();
                foreach (var folder in folderOrder)
                {
                    var children = byFolder[folder.Id];
                    var expanded = state.IsExpanded(folder.Id);
                    rows.Add(new PickerRow(null, folder) { IsExpanded = expanded, FolderTextCount = children.Count() });
                    if (expanded)
                    {
                        rows.AddRange(children.Select(text => TextRow(text, true, false)));
                    }
                }

                rows.AddRange(texts.Where(text => FolderOf(text) is null && !listed.Contains(text.Id)).Select(text => TextRow(text, false, false)));
                if (rows.Count > 0)
                {
                    groups.Add(new PickerGroup(PickerGroupKind.AllTexts, null, groups.Count > 0, [.. rows]));
                }
            }
            else
            {
                var matches = state.Arrange(texts).Where(text =>
                    Matches(text.Name) || Matches(text.Text) || (FolderOf(text) is { } folder && Matches(folder.Name))).ToArray();
                var byFolder = matches.Where(text => FolderOf(text) is not null).ToLookup(text => text.FolderId!.Value);
                foreach (var folder in folderOrder.Where(folder => byFolder.Contains(folder.Id)))
                {
                    groups.Add(new PickerGroup(PickerGroupKind.Folder, folder, true, byFolder[folder.Id].Select(text => TextRow(text, true, false)).ToArray()));
                }

                var unfiled = matches.Where(text => FolderOf(text) is null).ToArray();
                if (unfiled.Length > 0)
                {
                    var hasHeader = groups.Count > 0;
                    groups.Add(new PickerGroup(PickerGroupKind.NoFolder, null, hasHeader, unfiled.Select(text => TextRow(text, hasHeader, false)).ToArray()));
                }
            }

            return [.. groups];

            bool Matches(string value) => value.Contains(search, StringComparison.CurrentCultureIgnoreCase);
        }
    }
}
