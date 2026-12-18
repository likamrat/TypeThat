// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Globalization;
using Microsoft.UI.Xaml;
using TypeThat.Core;

namespace TypeThat.App.Picker
{
    // The rows of one picker group, with the header shown above them.
    public sealed partial class PickerItemGroup(PickerGroup group, string headerName, PickerItem[] items) : List<PickerItem>(items)
    {
        public Visibility HeaderVisibility => group.HasHeader ? Visibility.Visible : Visibility.Collapsed;

        public Visibility LabelVisibility => group.Kind == PickerGroupKind.AllTexts ? Visibility.Visible : Visibility.Collapsed;

        public Visibility FolderVisibility => group.Kind is PickerGroupKind.Folder or PickerGroupKind.NoFolder ? Visibility.Visible : Visibility.Collapsed;

        public string HeaderName => headerName;

        public string? TitleColor => group.Folder?.TitleColor;

        public string RowCount => Count.ToString("N0", CultureInfo.CurrentCulture);
    }
}
