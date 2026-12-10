// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    // A text row, or a folder row that opens and closes in the library tree. Number is the 1 to 9 key that types a text
    // row, or 0. Folder is the folder a text is in, or the folder of a folder row.
    public sealed record PickerRow(SavedText? Text, TextFolder? Folder)
    {
        public bool IsFolder => Text is null;

        public int Number { get; init; }

        public bool IsPinned { get; init; }

        public bool IsIndented { get; init; }

        public bool IsExpanded { get; init; }

        public int FolderTextCount { get; init; }

        // Pinned and recent texts name their folder, since they are listed away from it.
        public bool ShowsFolder { get; init; }

        public string? TitleColor => Text?.TitleColor ?? Folder?.TitleColor;
    }
}
