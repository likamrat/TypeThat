// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.PowerToys.Settings.UI.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TypeThat.Core;

namespace Microsoft.PowerToys.Settings.UI.Views
{
    public sealed partial class TypeThatPage
    {
        private TypeThatFolderLocations.Location[] _providers = [];
        private TypeThatFolderLocations.OneDriveSource? _lastOneDriveSource;

        private bool TryNotifyLibraryChanged()
        {
            try
            {
                ViewModel.NotifyLibraryChanged();
                return true;
            }
            catch (InvalidOperationException exception)
            {
                LogDiagnostic(exception);
                Report("ImportRefreshFailed", InfoBarSeverity.Warning);
                return false;
            }
        }

        private void ShowLoadedLibrary(TextLibrary library)
        {
            _library = library;
            _isTextDraft = false;
            _folderDraft = null;
            StopPreview();
            _expandedFolders.Clear();
            _activeFolderId = null;
            ClearLibrarySearch();
            RefreshFolderOptions(editorFolderId: null);
            BeginNewText(showDraft: false);
            RefreshLibraryEntries();
            ReadProviderLocations();
        }

        private async Task SaveActiveLibraryAsync(TextLibrary library)
        {
            var basis = _library;
            _library = await Task.Run(() => _store.SaveAsync(basis, library));
            PageLog.Info(TypeThatLog.Event(
                "library.save",
                ("texts", _library.Texts.Length),
                ("folders", _library.Folders.Length),
                ("shortcuts", _library.Texts.Count(text => text.Shortcut is not null))));
        }

        private void SelectPersistedText(SavedText requested)
        {
            if (Texts.FirstOrDefault(text => text.Id == requested.Id && text.Text == requested.Text) is SavedText persisted)
            {
                SelectText(persisted);
            }
            else
            {
                BeginNewText(showDraft: false);
            }
        }

        private void LibraryMenu_Opening(object sender, object args)
        {
            ReadProviderLocations();
        }

        private void ReadProviderLocations()
        {
            var oneDrive = TypeThatFolderLocations.OneDriveSource.None;
            try
            {
                _providers = TypeThatFolderLocations.Discover(out oneDrive);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                LogDiagnostic(exception, "CloudFolders");

                // Without the cloud folder list the Shell can still find OneDrive, and a failed lookup only hides the OneDrive item.
                try
                {
                    _providers = TypeThatFolderLocations.DiscoverShellLocations(out oneDrive);
                }
                catch (Exception shellException) when (IsExpectedError(shellException))
                {
                    LogDiagnostic(shellException, "OneDriveFolder");
                    _providers = [];
                }
            }

            // The menu reads the locations each time it opens, so only a change in where OneDrive was found is logged.
            if (oneDrive != _lastOneDriveSource)
            {
                _lastOneDriveSource = oneDrive;
                PageLog.Info(TypeThatLog.Event("onedrive.folder", ("source", oneDrive)));
            }

            OneDriveMenuItem.Visibility = FindOneDrivePath() is null ? Visibility.Collapsed : Visibility.Visible;
        }

        private string FindOneDrivePath() =>
            _providers.FirstOrDefault(location => location.Provider == "OneDrive" && Directory.Exists(location.Path))?.Path;

        private void OneDrive_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var folder = FindOneDrivePath();
                if (folder is null)
                {
                    Report("OneDriveUnavailable", InfoBarSeverity.Warning);
                    return;
                }

                StartProcessHelper.Start(folder);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "OneDriveOpenFailed");
            }
        }
    }
}
