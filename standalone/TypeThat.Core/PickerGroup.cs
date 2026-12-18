// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public sealed record PickerGroup(PickerGroupKind Kind, TextFolder? Folder, bool HasHeader, PickerRow[] Rows);

    public enum PickerGroupKind
    {
        Favorites,
        AllTexts,
        Folder,
        NoFolder,
    }
}
