// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public enum FocusedFieldType
    {
        Edit,
        Document,
        Text,
        Other,
    }

    // What UI Automation reports about the element that has keyboard focus. ValueIsReadOnly is null
    // when the element has no Value pattern. WindowStyle is the GWL_STYLE of the element's own window,
    // or 0 when it has none. AccessibleState is its MSAA state, or 0 when unknown. TextIsReadOnly is the
    // Text pattern's read-only attribute for the whole text, or null when unknown or mixed.
    public sealed record FocusedField(
        FocusedFieldType Type,
        string? ClassName,
        string? FrameworkId,
        string? ProviderProcessName,
        bool IsPassword,
        bool IsEnabled,
        bool IsKeyboardFocusable,
        bool? ValueIsReadOnly,
        bool SupportsTextPattern,
        long WindowStyle = 0,
        int AccessibleState = 0,
        bool? TextIsReadOnly = null);
}
