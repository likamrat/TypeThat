// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Text.Json;
using Microsoft.PowerToys.Settings.UI.Library;
using Microsoft.PowerToys.Settings.UI.Library.Interfaces;
using Microsoft.PowerToys.Settings.UI.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace CommonLibTest
{
    [TestClass]
    public sealed class TypeThatViewModelTests
    {
        private string _message = string.Empty;

        [TestMethod]
        public void EnabledStateUsesRefreshedSettingsRatherThanAnOldSnapshot()
        {
            var current = new GeneralSettings();
            using var viewModel = CreateViewModel(() => current);
            current = new GeneralSettings();
            current.Enabled.TypeThat = true;

            viewModel.RefreshEnabledState();
            Assert.IsTrue(viewModel.IsEnabled);
            viewModel.IsEnabled = false;

            Assert.IsFalse(current.Enabled.TypeThat);
            using var json = JsonDocument.Parse(_message);
            Assert.IsFalse(json.RootElement.GetProperty("general").GetProperty("enabled").GetProperty("TypeThat").GetBoolean());
        }

        [TestMethod]
        public void SavingLibraryChangesRequestsTheBackgroundShortcutRefresh()
        {
            using var viewModel = CreateViewModel();

            viewModel.NotifyLibraryChanged();

            using var json = JsonDocument.Parse(_message);
            Assert.AreEqual("LibraryChanged", json.RootElement.GetProperty("action").GetProperty("TypeThat").GetProperty("action_name").GetString());
        }

        [TestMethod]
        public void AFailedShortcutRefreshIsReportedRatherThanReturningSuccess()
        {
            using var viewModel = CreateViewModel(result: 1);

            Assert.ThrowsExactly<InvalidOperationException>(() => viewModel.NotifyLibraryChanged());
        }

        [TestMethod]
        public void ClearingThePickerShortcutSendsADisabledKeyInsteadOfNull()
        {
            using var viewModel = CreateViewModel();

            viewModel.ActivationShortcut = null;

            Assert.AreEqual(0, viewModel.ActivationShortcut.Code);
            using var json = JsonDocument.Parse(_message);
            Assert.AreEqual(0, json.RootElement.GetProperty("powertoys").GetProperty("TypeThat")
                .GetProperty("properties").GetProperty("activation_shortcut").GetProperty("value").GetProperty("code").GetInt32());
        }

        private TypeThatViewModel CreateViewModel(Func<GeneralSettings> general = null, int result = 0)
        {
            var generalSettings = new GeneralSettings();
            var generalRepository = new Mock<ISettingsRepository<GeneralSettings>>();
            generalRepository.SetupGet(repository => repository.SettingsConfig).Returns(general ?? (() => generalSettings));
            var settings = new Mock<ISettingsRepository<TypeThatSettings>>();
            settings.SetupGet(repository => repository.SettingsConfig).Returns(new TypeThatSettings());
            return new TypeThatViewModel(generalRepository.Object, settings.Object, json =>
            {
                _message = json;
                return result;
            });
        }
    }
}
