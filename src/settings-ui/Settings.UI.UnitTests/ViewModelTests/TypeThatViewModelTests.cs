// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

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
        [TestMethod]
        public void EnabledStateUsesRefreshedSettingsRatherThanAnOldSnapshot()
        {
            var current = new GeneralSettings();
            var general = new Mock<ISettingsRepository<GeneralSettings>>();
            general.SetupGet(repository => repository.SettingsConfig).Returns(() => current);
            var settings = new Mock<ISettingsRepository<TypeThatSettings>>();
            settings.SetupGet(repository => repository.SettingsConfig).Returns(new TypeThatSettings());
            string message = string.Empty;
            using var viewModel = new TypeThatViewModel(general.Object, settings.Object, json =>
            {
                message = json;
                return 0;
            });
            current = new GeneralSettings();
            current.Enabled.TypeThat = true;

            viewModel.RefreshEnabledState();
            Assert.IsTrue(viewModel.IsEnabled);
            viewModel.IsEnabled = false;

            Assert.IsFalse(current.Enabled.TypeThat);
            using var json = JsonDocument.Parse(message);
            Assert.IsFalse(json.RootElement.GetProperty("general").GetProperty("enabled").GetProperty("TypeThat").GetBoolean());
        }

        [TestMethod]
        public void SavingLibraryChangesRequestsTheBackgroundShortcutRefresh()
        {
            var general = new Mock<ISettingsRepository<GeneralSettings>>();
            general.SetupGet(repository => repository.SettingsConfig).Returns(new GeneralSettings());
            var settings = new Mock<ISettingsRepository<TypeThatSettings>>();
            settings.SetupGet(repository => repository.SettingsConfig).Returns(new TypeThatSettings());
            string message = string.Empty;
            using var viewModel = new TypeThatViewModel(general.Object, settings.Object, json =>
            {
                message = json;
                return 0;
            });

            viewModel.NotifyLibraryChanged();

            using var json = JsonDocument.Parse(message);
            Assert.AreEqual("LibraryChanged", json.RootElement.GetProperty("action").GetProperty("TypeThat").GetProperty("action_name").GetString());
        }

        [TestMethod]
        public void AFailedShortcutRefreshIsReportedRatherThanReturningSuccess()
        {
            var general = new Mock<ISettingsRepository<GeneralSettings>>();
            general.SetupGet(repository => repository.SettingsConfig).Returns(new GeneralSettings());
            var settings = new Mock<ISettingsRepository<TypeThatSettings>>();
            settings.SetupGet(repository => repository.SettingsConfig).Returns(new TypeThatSettings());
            using var viewModel = new TypeThatViewModel(general.Object, settings.Object, _ => 1);

            Assert.ThrowsExactly<System.InvalidOperationException>(() => viewModel.NotifyLibraryChanged());
        }

        [TestMethod]
        public void ClearingThePickerShortcutSendsADisabledKeyInsteadOfNull()
        {
            var general = new Mock<ISettingsRepository<GeneralSettings>>();
            general.SetupGet(repository => repository.SettingsConfig).Returns(new GeneralSettings());
            var settings = new Mock<ISettingsRepository<TypeThatSettings>>();
            settings.SetupGet(repository => repository.SettingsConfig).Returns(new TypeThatSettings());
            string message = string.Empty;
            using var viewModel = new TypeThatViewModel(general.Object, settings.Object, json =>
            {
                message = json;
                return 0;
            });

            viewModel.ActivationShortcut = null;

            Assert.AreEqual(0, viewModel.ActivationShortcut.Code);
            using var json = JsonDocument.Parse(message);
            Assert.AreEqual(0, json.RootElement.GetProperty("powertoys").GetProperty("TypeThat")
                .GetProperty("properties").GetProperty("activation_shortcut").GetProperty("value").GetProperty("code").GetInt32());
        }
    }
}
