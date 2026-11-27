// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.PowerToys.Settings.UI.Library;
using Microsoft.PowerToys.Settings.UI.Library.Interfaces;
using Microsoft.PowerToys.Settings.UI.Library.ViewModels.Commands;
using Microsoft.PowerToys.Settings.UI.SerializationContext;

namespace Microsoft.PowerToys.Settings.UI.ViewModels
{
    public sealed class TypeThatViewModel : PageViewModelBase
    {
        protected override string ModuleName => TypeThatSettings.ModuleName;

        private readonly ISettingsRepository<GeneralSettings> _generalRepository;
        private readonly TypeThatSettings _settings;
        private readonly Func<string, int> _send;

        public TypeThatViewModel(
            ISettingsRepository<GeneralSettings> general,
            ISettingsRepository<TypeThatSettings> settings,
            Func<string, int> send)
        {
            ArgumentNullException.ThrowIfNull(general);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(send);
            _generalRepository = general;
            _settings = settings.SettingsConfig;
            _send = send;
            OpenEditorCommand = new ButtonClickCommand(() => _send("{\"action\":{\"TypeThat\":{\"action_name\":\"Launch\",\"value\":\"\"}}}"));
        }

        public ButtonClickCommand OpenEditorCommand { get; }

        public override Dictionary<string, HotkeySettings[]> GetAllHotkeySettings() => new()
        {
            [ModuleName] = [ActivationShortcut],
        };

        public bool IsEnabled
        {
            get => _generalRepository.SettingsConfig.Enabled.TypeThat;
            set
            {
                if (IsEnabled != value)
                {
                    var general = _generalRepository.SettingsConfig;
                    general.Enabled.TypeThat = value;
                    _send(new OutGoingGeneralSettings(general).ToString());
                    OnPropertyChanged();
                }
            }
        }

        public HotkeySettings ActivationShortcut
        {
            get => _settings.Properties.ActivationShortcut.Value;
            set
            {
                _settings.Properties.ActivationShortcut.Value = value ?? new HotkeySettings();
                var json = JsonSerializer.Serialize(_settings, SourceGenerationContextContext.Default.TypeThatSettings);
                _send("{\"powertoys\":{\"TypeThat\":" + json + "}}");
                OnPropertyChanged();
            }
        }

        public void RefreshEnabledState() => OnPropertyChanged(nameof(IsEnabled));

        public void NotifyLibraryChanged()
        {
            if (_send("{\"action\":{\"TypeThat\":{\"action_name\":\"LibraryChanged\",\"value\":\"\"}}}") != 0)
            {
                throw new InvalidOperationException("The text was saved, but PowerToys could not refresh its keyboard shortcuts.");
            }
        }
    }
}
