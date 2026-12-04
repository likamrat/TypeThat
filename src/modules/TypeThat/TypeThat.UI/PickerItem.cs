// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using Microsoft.UI.Xaml;
using TypeThat.Core;

namespace TypeThat.UI
{
    // One row in the picker list. Number is the 1 to 9 key that types the text, or empty after the ninth row.
    public sealed record PickerItem(SavedText Text, string Number, bool IsPinned)
    {
        public Visibility PinVisibility => IsPinned ? Visibility.Visible : Visibility.Collapsed;
    }
}
