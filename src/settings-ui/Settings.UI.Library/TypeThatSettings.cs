// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json.Serialization;
using ManagedCommon;
using Microsoft.PowerToys.Settings.UI.Library.Helpers;
using Microsoft.PowerToys.Settings.UI.Library.Interfaces;

namespace Microsoft.PowerToys.Settings.UI.Library
{
    public sealed class TypeThatSettings : BasePTModuleSettings, ISettingsConfig, IHotkeyConfig
    {
        public const string ModuleName = "TypeThat";

        public TypeThatSettings()
        {
            Name = ModuleName;
            Version = "1.0";
        }

        [JsonPropertyName("properties")]
        public TypeThatProperties Properties { get; set; } = new();

        public string GetModuleName() => ModuleName;

        public ModuleType GetModuleType() => ModuleType.TypeThat;

        public bool UpgradeSettingsConfiguration() => false;

        public HotkeyAccessor[] GetAllHotkeyAccessors() =>
        [
            new(
                () => Properties.ActivationShortcut.Value,
                value => Properties.ActivationShortcut.Value = value ?? new HotkeySettings(),
                "TypeThat_ActivationShortcut"),
        ];
    }
}
