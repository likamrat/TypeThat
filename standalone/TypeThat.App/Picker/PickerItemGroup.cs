// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Globalization;
using Microsoft.UI.Xaml;
using TypeThat.Core;

namespace TypeThat.App.Picker
{
    public sealed partial class PickerItemGroup(PickerGroup group, string headerName) : List<PickerItem>(group.Rows.Select(row => new PickerItem(row)))
    {
        public Visibility HeaderVisibility => group.HasHeader ? Visibility.Visible : Visibility.Collapsed;

        public Visibility LabelVisibility => group.Kind == PickerGroupKind.AllTexts ? Visibility.Visible : Visibility.Collapsed;

        public Visibility FolderVisibility => group.Kind is PickerGroupKind.Folder or PickerGroupKind.NoFolder ? Visibility.Visible : Visibility.Collapsed;

        public string HeaderName => headerName;

        public string? TitleColor => group.Folder?.TitleColor;

        public string RowCount => Count.ToString("N0", CultureInfo.CurrentCulture);
    }
}
