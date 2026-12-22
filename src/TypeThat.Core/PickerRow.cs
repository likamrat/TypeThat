// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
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
