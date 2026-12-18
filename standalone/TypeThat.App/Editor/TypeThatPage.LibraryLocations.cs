// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TypeThat.Core;

namespace TypeThat.App.Editor
{
    public sealed partial class TypeThatPage
    {
        private TypeThatFolderLocations.Location[] _providers = [];

        private bool TryNotifyLibraryChanged()
        {
            try
            {
                _data.NotifyLibraryChanged();
                return true;
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                _data.Log("operation.failed");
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
            ReadProviderLocations();
        }

        private async Task SaveActiveLibraryAsync(TextLibrary library)
        {
            var basis = _library;
            _library = await Task.Run(() => _data.Store.SaveAsync(basis, library));
            _data.Log("library.save");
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
            try
            {
                _providers = TypeThatFolderLocations.Discover();
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                _data.Log("operation.failed");

                // Without the cloud folder list the Shell can still find OneDrive, and a failed lookup only hides the OneDrive item.
                try
                {
                    _providers = TypeThatFolderLocations.DiscoverShellLocations();
                }
                catch (Exception shellException) when (IsExpectedError(shellException))
                {
                    _data.Log("operation.failed");
                    _providers = [];
                }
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

                using var explorer = Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "OneDriveOpenFailed");
            }
        }
    }
}
