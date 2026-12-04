// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.PowerToys.Settings.UI.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TypeThat.Core;
using WinUIEx;

namespace Microsoft.PowerToys.Settings.UI.Views
{
    public sealed partial class TypeThatPage
    {
        private readonly DispatcherTimer _libraryPoll = new() { Interval = TimeSpan.FromSeconds(5) };
        private ActiveLibraryStore.Snapshot _location;
        private TypeThatFolderLocations.Location[] _providers = [];
        private bool _locationWritable;
        private bool _readingLocation;
        private string _lastLocationDiagnostic;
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

        private async Task RefreshActiveLibraryAsync()
        {
            if (!_ready || _saving || _confirmingDiscard || _readingLocation || !IsLoaded ||
                !ViewModel.IsEnabled)
            {
                return;
            }

            var baseline = _location;
            _readingLocation = true;
            try
            {
                var observed = await Task.Run(() => _store.ReadAsync());
                if (!ReferenceEquals(baseline, _location) || _saving || _confirmingDiscard || !IsLoaded)
                {
                    return;
                }

                if (!HasUnsavedChanges() && !_isTextDraft && _folderDraft is null &&
                    (!baseline.IsSameSelection(observed) || !_library.Texts.SequenceEqual(observed.Library.Texts) ||
                    !_library.Folders.SequenceEqual(observed.Library.Folders)))
                {
                    UpdateLibraryLocation(observed, switchLibrary: !baseline.IsSameSelection(observed));
                }
                else if (!HasUnsavedChanges() && !_isTextDraft && _folderDraft is null)
                {
                    _location = observed;
                }

                UpdateLibraryLocationStatus(observed);
                SetEditingBusy(false);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                if (IsLoaded && !_saving)
                {
                    _locationWritable = false;
                    SetEditingBusy(false);
                    ShowError(exception, "LoadSavedTextsFailed");
                }
            }
            finally
            {
                _readingLocation = false;
            }
        }

        private void UpdateLibraryLocation(ActiveLibraryStore.Snapshot snapshot, bool switchLibrary)
        {
            var selected = switchLibrary ? null : _editingId;
            _location = snapshot;
            _library = snapshot.Library;
            _isTextDraft = false;
            _folderDraft = null;
            if (switchLibrary)
            {
                StopPreview();
                _expandedFolders.Clear();
                _activeFolderId = null;
                ClearLibrarySearch();
            }

            RefreshFolderOptions(editorFolderId: null);
            if (Texts.FirstOrDefault(text => text.Id == selected) is not SavedText entry)
            {
                BeginNewText(showDraft: false);
            }
            else
            {
                if (entry.FolderId is Guid folder)
                {
                    _expandedFolders.Add(folder);
                }

                SelectText(entry);
            }

            RefreshLibraryEntries();
            if (switchLibrary)
            {
                ReadProviderLocations();
            }

            ShowLibraryLocationLabel();
            UpdateLibraryLocationStatus(snapshot);
        }

        private void UpdateLibraryLocationStatus(ActiveLibraryStore.Snapshot snapshot)
        {
            _locationWritable = snapshot.CanWrite;
            var key = !snapshot.CanWrite ? "SharedFolderUnavailable" : snapshot.CleanupReason is not null ? "SharedFolderCleanupPending" : null;
            LibraryLocationStatus.Text = key is not null ? GetString(key) : string.Empty;
            var diagnostic = snapshot.UnavailableReason ?? snapshot.CleanupReason;
            if (diagnostic is not null && diagnostic != _lastLocationDiagnostic)
            {
                // The reason text can name the shared folder, so the log records only which state it is in.
                PageLog.Warning(TypeThatLog.Event("library.shared.status", ("state", snapshot.CanWrite ? "CleanupPending" : "Unavailable")));
            }

            _lastLocationDiagnostic = diagnostic;
            LibraryLocationStatus.Visibility = key is not null ? Visibility.Visible : Visibility.Collapsed;
        }

        private async Task SaveActiveLibraryAsync(TextLibrary library)
        {
            var basis = _location;
            var saved = await Task.Run(() => _store.SaveAsync(basis, library));
            _location = saved;
            _library = saved.Library;
            PageLog.Info(TypeThatLog.Event(
                "library.save",
                ("texts", saved.Library.Texts.Length),
                ("folders", saved.Library.Folders.Length),
                ("shortcuts", saved.Library.Texts.Count(text => text.Shortcut is not null)),
                ("shared", saved.IsShared)));
            UpdateLibraryLocationStatus(saved);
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
            ShowLibraryLocationLabel();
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

                // Cloud folder names only label the location, so a failed lookup must not stop the page or the Actions menu.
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

        private void ShowLibraryLocationLabel()
        {
            var shared = _location.IsShared;
            var folder = _location.Folder;
            var provider = folder is not null ? TypeThatFolderLocations.FindProvider(folder, _providers) : null;
            var sharedLabel = folder is not null ? FolderLabel(folder, provider) : string.Empty;
            var currentLabel = string.Format(CultureInfo.CurrentCulture, GetString("CurrentLocation"), shared ? sharedLabel : GetString("ThisPc"));
            AutomationProperties.SetHelpText(LibraryMenuButton, shared ? $"{currentLabel} ({folder})" : currentLabel);
            ToolTipService.SetToolTip(LibraryMenuButton, shared ? $"{currentLabel}{Environment.NewLine}{folder}" : currentLabel);

            SharedLocation.Visibility = shared ? Visibility.Visible : Visibility.Collapsed;
            LibraryLocationName.Text = shared ? sharedLabel : string.Empty;
            LibraryLocationIcon.Content = shared ? LocationIcon(provider?.Provider) : null;
            ToolTipService.SetToolTip(SharedLocation, shared ? folder : null);
        }

        private string FolderLabel(string folder, TypeThatFolderLocations.Location provider)
        {
            var name = Path.GetFileName(folder);
            if (string.IsNullOrEmpty(name) || string.Equals(folder, provider?.Path, StringComparison.OrdinalIgnoreCase))
            {
                return provider?.Provider ?? GetString("SharedFolder");
            }

            return provider?.Provider is null ? name : string.Format(CultureInfo.CurrentCulture, GetString("FolderAndProvider"), name, provider.Provider);
        }

        private static IconElement LocationIcon(string provider)
        {
            if (provider == "Dropbox")
            {
                var geometry = new PathGeometry();
                AddDiamond(1, 2);
                AddDiamond(8, 2);
                AddDiamond(1, 7);
                AddDiamond(8, 7);
                return new PathIcon { Width = 16, Height = 16, Data = geometry };

                void AddDiamond(double x, double y)
                {
                    var diamond = new PathFigure { StartPoint = new global::Windows.Foundation.Point(x, y + 2.5), IsClosed = true };
                    diamond.Segments.Add(new LineSegment { Point = new global::Windows.Foundation.Point(x + 3.5, y) });
                    diamond.Segments.Add(new LineSegment { Point = new global::Windows.Foundation.Point(x + 7, y + 2.5) });
                    diamond.Segments.Add(new LineSegment { Point = new global::Windows.Foundation.Point(x + 3.5, y + 5) });
                    geometry.Figures.Add(diamond);
                }
            }

            return new FontIcon { FontSize = 16, Glyph = provider == "OneDrive" ? "\uE753" : "\uE8B7" };
        }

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
