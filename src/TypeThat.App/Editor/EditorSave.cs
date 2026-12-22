// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable enable

using System;
using System.Linq;
using TypeThat.Core;

namespace TypeThat.App.Editor
{
    internal static class EditorSave
    {
        internal static SavedText[] TitleMatches(TextLibrary library, SavedText edit, SavedText? original)
        {
            static bool SameTitleAndFolder(SavedText left, SavedText right) =>
                left.FolderId == right.FolderId && string.Equals(left.Name.Trim(), right.Name.Trim(), StringComparison.OrdinalIgnoreCase);

            return original is not null && SameTitleAndFolder(original, edit)
                ? []
                : library.Texts.Where(item => item.Id != edit.Id && SameTitleAndFolder(item, edit)).Take(2).ToArray();
        }

        // The list selection can point at a folder or a search result. Only the loaded editor owns the save target.
        internal static (TextLibrary Library, SavedText Saved) Apply(
            TextLibrary snapshot, SavedText baseline, SavedText edit, bool isDraft, SavedText? confirmedReplacement)
        {
            var original = snapshot.Texts.FirstOrDefault(item => item.Id == baseline.Id);
            if (edit.Id != baseline.Id || (isDraft ? original is not null : original != baseline))
            {
                throw new InvalidOperationException("The saved text changed while editing.");
            }

            var matches = TitleMatches(snapshot, edit, original);
            if (matches.Length > 1 || matches.FirstOrDefault() != confirmedReplacement)
            {
                throw new InvalidOperationException("Replacement needs confirmation for this exact text.");
            }

            if (original is null && confirmedReplacement is not null)
            {
                edit = edit with { Id = confirmedReplacement.Id };
            }

            // Edits retain their position; a move goes last in its destination unless replacing an existing row.
            var position = confirmedReplacement ?? (original?.FolderId == edit.FolderId ? original : null);
            var texts = snapshot.Texts.Where(item => item.Id != edit.Id && item.Id != confirmedReplacement?.Id).ToList();
            var index = position is null ? texts.Count : snapshot.Texts.TakeWhile(item => item.Id != position.Id).Count(item => item.Id != edit.Id);
            texts.Insert(index, edit);
            return (snapshot with { Texts = texts.ToArray() }, edit);
        }
    }
}
