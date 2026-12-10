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
    // when the element has no Value pattern.
    public sealed record FocusedField(
        FocusedFieldType Type,
        string? ClassName,
        string? FrameworkId,
        string? ProviderProcessName,
        bool IsPassword,
        bool IsEnabled,
        bool IsKeyboardFocusable,
        bool? ValueIsReadOnly,
        bool SupportsTextPattern);
}
