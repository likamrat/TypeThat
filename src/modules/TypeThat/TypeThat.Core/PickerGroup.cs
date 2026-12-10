// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    // Header is shown above the rows unless the group is Favorites, or the only group of search results with no folder.
    public sealed record PickerGroup(PickerGroupKind Kind, TextFolder? Folder, bool HasHeader, PickerRow[] Rows);

    public enum PickerGroupKind
    {
        // Pinned and recent texts, shown without a header.
        Favorites,

        // The library tree below the pinned and recent texts.
        AllTexts,

        // Search results in one folder.
        Folder,

        // Search results with no folder.
        NoFolder,
    }
}
