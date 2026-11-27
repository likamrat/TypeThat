// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json.Serialization;

namespace Microsoft.PowerToys.Settings.UI.Library
{
    public sealed class TypeThatProperties
    {
        [JsonPropertyName("activation_shortcut")]
        public KeyboardKeysProperty ActivationShortcut { get; set; } = new(new HotkeySettings(false, true, true, false, 0x54));
    }
}
