// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Globalization;
using Microsoft.UI.Xaml;
using TypeThat.Core;

namespace TypeThat.App.Picker
{
    // One row in the picker list: a saved text, or a folder that opens and closes. Number is the 1 to 9 key that types
    // a text, or empty.
    public sealed record PickerItem(PickerRow Row)
    {
        private const double IndentWidth = 28;

        public SavedText? Text => Row.Text;

        public TextFolder? Folder => Row.Folder;

        public bool IsFolder => Row.IsFolder;

        public bool IsPinned => Row.IsPinned;

        public bool IsExpanded => Row.IsExpanded;

        public string Name => Row.Text?.Name ?? Row.Folder!.Name;

        public string Number => Row.Number == 0 ? string.Empty : Row.Number.ToString(CultureInfo.CurrentCulture);

        public string? TitleColor => Row.TitleColor;

        // A folder row shows how many texts it holds where a text row shows its number.
        public string CountOrNumber => IsFolder ? Row.FolderTextCount.ToString("N0", CultureInfo.CurrentCulture) : Number;

        public string FolderCaption => Row.ShowsFolder ? Row.Folder!.Name : string.Empty;

        public Thickness Indent => new(Row.IsIndented ? IndentWidth : 0, 0, 0, 0);

        public Visibility ChevronVisibility => IsFolder ? Visibility.Visible : Visibility.Collapsed;

        public Visibility PinVisibility => IsPinned ? Visibility.Visible : Visibility.Collapsed;

        public Visibility CaptionVisibility => Row.ShowsFolder ? Visibility.Visible : Visibility.Collapsed;

        public string ChevronGlyph => Row.IsExpanded ? "\uE70D" : "\uE76C";

        public string Glyph => IsFolder ? "\uE8B7" : PickerWindow.SourceGlyph(Text!.SourceFileName);
    }
}
