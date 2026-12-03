// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.WinUI;
using Microsoft.PowerToys.Settings.UI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using TypeThat.Core;
using Windows.ApplicationModel.DataTransfer;

namespace Microsoft.PowerToys.Settings.UI.Views
{
    public sealed partial class TypeThatPage
    {
        private const string SavedTextDragToken = "PowerToys.TypeThat.SavedTextDragToken";

        private (Guid TextId, string Token)? _savedTextDrag;
        private Grid _highlightedDropTarget;
        private TypeThatLibraryEntry _folderMenuEntry;
        private TypeThatLibraryEntry _textMenuEntry;

        private void TextList_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            var source = args.OriginalSource as FrameworkElement;
            var row = source as ListViewItem ?? source?.FindAscendant<ListViewItem>();
            if (row is null || TextList.ItemFromContainer(row) is not TypeThatLibraryEntry entry ||
                (entry.IsFolder && !entry.IsFolderTarget))
            {
                return;
            }

            var menu = entry.IsFolder ? FolderRowMenu : SavedTextRowMenu;
            if (args.TryGetPosition(row, out var position))
            {
                menu.ShowAt(row, new FlyoutShowOptions { Position = position });
            }
            else
            {
                menu.ShowAt(row);
            }

            args.Handled = true;
        }

        private TypeThatLibraryEntry GetSavedTextRowMenuEntry() =>
            _ready && _locationWritable && !_saving && !_confirmingDiscard && !_refreshing &&
            SavedTextRowMenu.Target is ListViewItem row &&
            TextList.ItemFromContainer(row) is TypeThatLibraryEntry { Text: not null } entry &&
            ReferenceEquals(entry, _textMenuEntry) ? entry : null;

        private MenuFlyout FolderRowMenu => (MenuFlyout)Resources["FolderRowMenu"];

        private TypeThatLibraryEntry GetFolderRowMenuEntry() =>
            FolderRowMenu.Target is ListViewItem row &&
            TextList.ItemFromContainer(row) is TypeThatLibraryEntry { IsFolderTarget: true } entry ? entry : null;

        private TextFolder GetFolderRowMenuTarget() =>
            _ready && _locationWritable && !_saving && !_confirmingDiscard && !_refreshing &&
            _folderMenuEntry is TypeThatLibraryEntry entry && ReferenceEquals(GetFolderRowMenuEntry(), entry)
                ? _library.Folders.FirstOrDefault(folder => folder.Id == entry.Folder.Id)
                : null;

        private void FolderRowMenu_Opening(object sender, object args)
        {
            _folderMenuEntry = GetFolderRowMenuEntry();
            var enabled = GetFolderRowMenuTarget() is not null;
            foreach (var item in FolderRowMenu.Items)
            {
                item.IsEnabled = enabled;
            }
        }

        private void SavedTextRowMenu_Opening(object sender, object args)
        {
            _textMenuEntry = SavedTextRowMenu.Target is ListViewItem target
                ? TextList.ItemFromContainer(target) as TypeThatLibraryEntry : null;
            var entry = GetSavedTextRowMenuEntry();
            foreach (var item in SavedTextRowMenu.Items)
            {
                item.IsEnabled = entry is not null;
            }

            DuplicateSavedTextMenuItem.IsEnabled = entry is { IsDraft: false };
            TextTitleColorMenuItem.IsEnabled = entry is { IsDraft: false };

            MoveSavedTextMenu.Items.Clear();
            DuplicateToFolderMenu.Items.Clear();

            if (entry is { IsDraft: false, Text: SavedText source })
            {
                if (source.FolderId.HasValue)
                {
                    AddDestination(source.Id, null, GetString("Unfiled"));
                }

                foreach (var folder in _library.Folders.OrderBy(folder => folder.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    if (folder.Id != source.FolderId)
                    {
                        AddDestination(source.Id, folder.Id, FormatFolderAction("NamedFolder", folder.Name));
                    }
                }
            }

            var visibility = MoveSavedTextMenu.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            MoveSavedTextMenu.Visibility = visibility;
            DuplicateToFolderMenu.Visibility = visibility;

            void AddDestination(Guid textId, Guid? folderId, string label)
            {
                var move = new MenuFlyoutItem { Text = label };
                move.Click += async (_, _) => await MoveSavedTextAsync(textId, folderId);
                MoveSavedTextMenu.Items.Add(move);

                var duplicate = new MenuFlyoutItem { Text = label };
                duplicate.Click += async (_, _) => await DuplicateSavedTextToFolderAsync(textId, folderId);
                DuplicateToFolderMenu.Items.Add(duplicate);
            }
        }

        private async void RenameSavedText_Click(object sender, RoutedEventArgs e)
        {
            if (GetSavedTextRowMenuEntry() is not TypeThatLibraryEntry entry)
            {
                return;
            }

            SetEditingBusy(true);
            try
            {
                var nameBox = new TextBox { Header = GetString("TextTitleLabel"), Text = entry.Name };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(nameBox, GetString("RenameTextTitle"));
                var message = new TextBlock { TextWrapping = TextWrapping.Wrap };
                var dialog = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = GetString("RenameTextTitle"),
                    Content = new StackPanel { Spacing = 8, Children = { nameBox, message } },
                    PrimaryButtonText = GetString("RenameFolderLabel"),
                    CloseButtonText = GetString("Cancel"),
                    DefaultButton = ContentDialogButton.Primary,
                };
                nameBox.TextChanged += (_, _) => ValidateName();
                dialog.Opened += (_, _) =>
                {
                    nameBox.Focus(FocusState.Programmatic);
                    nameBox.SelectAll();
                };
                ValidateName();
                if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                {
                    return;
                }

                var name = nameBox.Text.Trim();
                if (!entry.IsDraft)
                {
                    var edited = entry.Text with { Name = name };
                    await SaveActiveLibraryAsync(_library with
                    {
                        Texts = Texts.Select(text => text.Id == edited.Id ? edited : text).ToArray(),
                    });
                    if (_baseline?.Id == edited.Id)
                    {
                        _baseline = _baseline with { Name = name };
                    }
                }

                if (_editingId == entry.Text.Id)
                {
                    NameBox.Text = name;
                }

                RefreshLibraryEntries();
                if (!entry.IsDraft)
                {
                    TryNotifyLibraryChanged();
                }

                void ValidateName()
                {
                    var name = nameBox.Text.Trim();
                    var inUse = Texts.Any(text => text.Id != entry.Text.Id && text.FolderId == entry.Text.FolderId &&
                        string.Equals(text.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
                    message.Text = inUse ? GetString("TextNameInUse") : string.Empty;
                    message.Visibility = inUse ? Visibility.Visible : Visibility.Collapsed;
                    dialog.IsPrimaryButtonEnabled = name.Length > 0 && !inUse;
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "SaveTextFailed");
            }
            finally
            {
                SetEditingBusy(false);
                RevealLibraryEntry(FindVisibleText(entry.Text.Id), focusRow: true);
            }
        }

        private void TextList_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
        {
            SetDropHighlight(null);
            _savedTextDrag = null;
            if (_saving || _confirmingDiscard || e.Items.Count != 1 || e.Items[0] is not TypeThatLibraryEntry { IsDraft: false, Text: SavedText text })
            {
                e.Cancel = true;
                return;
            }

            if (_editingId == text.Id && HasUnsavedChanges())
            {
                e.Cancel = true;
                Report("FinishEditingBeforeMove");
                return;
            }

            // Only a drag originating in this page can move a library row. Never put the saved text in the package.
            var token = Guid.NewGuid().ToString("N");
            _savedTextDrag = (text.Id, token);
            e.Data.Properties[SavedTextDragToken] = token;
            e.Data.RequestedOperation = DataPackageOperation.Move;
        }

        private void TextList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs e)
        {
            _savedTextDrag = null;
            SetDropHighlight(null);
        }

        private void LibraryTarget_DragOver(object sender, DragEventArgs e)
        {
            e.Handled = true;
            var accepted = TryGetFolderDrop(sender, e, out _, out var folderId);
            e.AcceptedOperation = accepted ? DataPackageOperation.Move : DataPackageOperation.None;
            e.DragUIOverride.IsGlyphVisible = true;
            e.DragUIOverride.IsCaptionVisible = accepted;
            if (accepted)
            {
                e.DragUIOverride.Caption = FormatFolderAction("MoveToFolderCue", GetDestinationName(folderId));
            }

            SetDropHighlight(accepted ? sender as Grid : null);
        }

        private void LibraryTarget_DragLeave(object sender, DragEventArgs e) => ClearDropHighlightFor(sender);

        private void LibraryTarget_Unloaded(object sender, RoutedEventArgs e) => ClearDropHighlightFor(sender);

        private void ClearDropHighlightFor(object sender)
        {
            if (ReferenceEquals(sender, _highlightedDropTarget))
            {
                SetDropHighlight(null);
            }
        }

        private void SetDropHighlight(Grid target)
        {
            if (ReferenceEquals(target, _highlightedDropTarget))
            {
                return;
            }

            if (DropCueFor(_highlightedDropTarget) is Border previous)
            {
                previous.Visibility = Visibility.Collapsed;
            }

            _highlightedDropTarget = target;
            if (DropCueFor(target) is Border next)
            {
                next.Visibility = Visibility.Visible;
            }
        }

        private Border DropCueFor(Grid target) =>
            ReferenceEquals(target, UnfiledDropSpace) ? UnfiledDropCue : target?.FindName("RowDropCue") as Border;

        private async void LibraryTarget_Drop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            e.AcceptedOperation = DataPackageOperation.None;
            SetDropHighlight(null);
            if (!TryGetFolderDrop(sender, e, out var textId, out var folderId))
            {
                return;
            }

            var deferral = e.GetDeferral();
            try
            {
                if (await MoveSavedTextAsync(textId, folderId, confirmDiscard: false))
                {
                    e.AcceptedOperation = DataPackageOperation.Move;
                }
            }
            finally
            {
                deferral.Complete();
            }
        }

        private bool TryGetFolderDrop(object sender, DragEventArgs e, out Guid textId, out Guid? folderId)
        {
            textId = default;
            folderId = null;
            if (_saving || _confirmingDiscard || _refreshing ||
                _savedTextDrag is not { } drag ||
                (_editingId == drag.TextId && HasUnsavedChanges()) ||
                !e.DataView.Properties.TryGetValue(SavedTextDragToken, out var token) ||
                token is not string value || value != drag.Token)
            {
                return false;
            }

            if (ReferenceEquals(sender, UnfiledDropSpace))
            {
                if (IsSearching)
                {
                    return false;
                }
            }
            else
            {
                if (sender is not Grid { DataContext: TypeThatLibraryEntry entry } ||
                    TextList.ContainerFromItem(entry) is not ListViewItem container ||
                    !ReferenceEquals(container.ContentTemplateRoot, sender))
                {
                    return false;
                }

                folderId = entry.DropFolderId;
                if (folderId is null && (IsSearching || entry is not { IsDraft: false, Text: { FolderId: null } }))
                {
                    return false;
                }
            }

            if (FindTextForFolderAction(drag.TextId, folderId) is null)
            {
                return false;
            }

            textId = drag.TextId;
            return true;
        }

        private async Task<bool> MoveSavedTextAsync(Guid textId, Guid? folderId, bool confirmDiscard = true)
        {
            if (_saving || _confirmingDiscard)
            {
                return false;
            }

            var committed = false;
            try
            {
                if (FindTextForFolderAction(textId, folderId) is null)
                {
                    return false;
                }

                if (_editingId == textId)
                {
                    if (!confirmDiscard && HasUnsavedChanges())
                    {
                        Report("FinishEditingBeforeMove");
                        return false;
                    }

                    if (confirmDiscard && !await ConfirmDiscardAsync())
                    {
                        return false;
                    }
                }

                if (FindTextForFolderAction(textId, folderId) is not SavedText source)
                {
                    return false;
                }

                SetEditingBusy(true);
                try
                {
                    var moved = source with { FolderId = folderId };
                    var library = _library with { Texts = Texts.Select(text => text.Id == textId ? moved : text).ToArray() };
                    await SaveActiveLibraryAsync(library);
                    committed = true;

                    if (_editingId == textId)
                    {
                        _activeFolderId = folderId;
                        if (folderId is Guid id)
                        {
                            _expandedFolders.Add(id);
                        }

                        SelectPersistedText(moved);
                    }

                    RefreshLibraryEntries();
                    if (TryNotifyLibraryChanged())
                    {
                        ShowFolderActionMessage("TextMovedToFolder", GetDestinationName(folderId));
                    }
                }
                finally
                {
                    SetEditingBusy(false);
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                if (committed)
                {
                    LogDiagnostic(exception);
                    Report("MovePostSaveFailed", InfoBarSeverity.Warning);
                }
                else
                {
                    ShowError(exception);
                }
            }

            return committed;
        }

        private async Task DuplicateSavedTextToFolderAsync(Guid textId, Guid? folderId)
        {
            try
            {
                if (FindTextForFolderAction(textId, folderId) is not null &&
                    await ConfirmDiscardAsync() &&
                    FindTextForFolderAction(textId, folderId) is SavedText source)
                {
                    OpenDuplicateDraft(source with { FolderId = folderId });
                    ShowFolderActionMessage("DuplicateDraftInFolder", GetDestinationName(folderId));
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
        }

        private SavedText FindTextForFolderAction(Guid textId, Guid? folderId) =>
            folderId is null || _library.Folders.Any(folder => folder.Id == folderId)
                ? Texts.FirstOrDefault(text => text.Id == textId && text.FolderId != folderId)
                : null;

        private string GetDestinationName(Guid? folderId) =>
            folderId is Guid id ? _library.Folders.First(folder => folder.Id == id).Name : GetString("Unfiled");

        private string FormatFolderAction(string key, string value) =>
            string.Format(CultureInfo.CurrentCulture, GetString(key), value);

        private void ShowFolderActionMessage(string key, string value, InfoBarSeverity severity = InfoBarSeverity.Informational)
        {
            StatusBar.Message = FormatFolderAction(key, value);
            StatusBar.Severity = severity;
            StatusBar.IsOpen = true;
        }
    }
}
