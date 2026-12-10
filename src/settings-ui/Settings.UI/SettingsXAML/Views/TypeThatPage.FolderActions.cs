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

        private LibraryDrag _libraryDrag;
        private Grid _highlightedDropTarget;
        private LibraryDropCue _highlightedDropCue;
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
            _ready && !_saving && !_confirmingDiscard && !_refreshing &&
            SavedTextRowMenu.Target is ListViewItem row &&
            TextList.ItemFromContainer(row) is TypeThatLibraryEntry { Text: not null } entry &&
            ReferenceEquals(entry, _textMenuEntry) ? entry : null;

        private MenuFlyout FolderRowMenu => (MenuFlyout)Resources["FolderRowMenu"];

        private TypeThatLibraryEntry GetFolderRowMenuEntry() =>
            FolderRowMenu.Target is ListViewItem row &&
            TextList.ItemFromContainer(row) is TypeThatLibraryEntry { IsFolderTarget: true } entry ? entry : null;

        private TextFolder GetFolderRowMenuTarget() =>
            _ready && !_saving && !_confirmingDiscard && !_refreshing &&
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

            MoveFolderUpMenuItem.IsEnabled = enabled && CanShift(_folderMenuEntry, down: false);
            MoveFolderDownMenuItem.IsEnabled = enabled && CanShift(_folderMenuEntry, down: true);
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
            MoveTextUpMenuItem.IsEnabled = entry is { IsDraft: false } && CanShift(entry, down: false);
            MoveTextDownMenuItem.IsEnabled = entry is { IsDraft: false } && CanShift(entry, down: true);

            MoveSavedTextMenu.Items.Clear();
            DuplicateToFolderMenu.Items.Clear();

            if (entry is { IsDraft: false, Text: SavedText source })
            {
                if (source.FolderId.HasValue)
                {
                    AddDestination(source.Id, null, GetString("Unfiled"));
                }

                foreach (var folder in _library.Folders)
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
            _libraryDrag = null;
            if (_saving || _confirmingDiscard || e.Items.Count != 1 || e.Items[0] is not TypeThatLibraryEntry { IsDraft: false } entry ||
                (entry.IsFolder && IsSearching))
            {
                e.Cancel = true;
                return;
            }

            if (entry.Text is SavedText text && _editingId == text.Id && HasUnsavedChanges())
            {
                e.Cancel = true;
                Report("FinishEditingBeforeMove");
                return;
            }

            // Only a drag originating in this page can move a library row. Never put the saved text in the package.
            var token = Guid.NewGuid().ToString("N");
            _libraryDrag = new LibraryDrag(entry.Text?.Id, entry.Folder?.Id, token);
            e.Data.Properties[SavedTextDragToken] = token;
            e.Data.RequestedOperation = DataPackageOperation.Move;
        }

        private void TextList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs e)
        {
            _libraryDrag = null;
            SetDropHighlight(null);
        }

        private void LibraryTarget_DragOver(object sender, DragEventArgs e)
        {
            e.Handled = true;
            var accepted = TryGetLibraryDrop(sender, e, out var drop);
            e.AcceptedOperation = accepted ? DataPackageOperation.Move : DataPackageOperation.None;
            e.DragUIOverride.IsGlyphVisible = true;
            e.DragUIOverride.IsCaptionVisible = accepted;
            if (accepted)
            {
                e.DragUIOverride.Caption = drop.FolderChanged
                    ? FormatFolderAction("MoveToFolderCue", GetDestinationName(drop.DestinationFolderId))
                    : GetString("MoveHereCue");
            }

            SetDropHighlight(accepted ? sender as Grid : null, accepted ? drop.Cue : LibraryDropCue.None);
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

        private void SetDropHighlight(Grid target, LibraryDropCue cue = LibraryDropCue.None)
        {
            if (ReferenceEquals(target, _highlightedDropTarget) && cue == _highlightedDropCue)
            {
                return;
            }

            if (DropCueFor(_highlightedDropTarget, _highlightedDropCue) is UIElement previous)
            {
                previous.Visibility = Visibility.Collapsed;
            }

            _highlightedDropTarget = target;
            _highlightedDropCue = cue;
            if (DropCueFor(target, cue) is UIElement next)
            {
                next.Visibility = Visibility.Visible;
            }
        }

        private UIElement DropCueFor(Grid target, LibraryDropCue cue) => cue switch
        {
            LibraryDropCue.Outline when ReferenceEquals(target, UnfiledDropSpace) => UnfiledDropCue,
            LibraryDropCue.Outline => target?.FindName("RowDropCue") as UIElement,
            LibraryDropCue.Before => target?.FindName("RowInsertBefore") as UIElement,
            LibraryDropCue.After => target?.FindName("RowInsertAfter") as UIElement,
            _ => null,
        };

        private async void LibraryTarget_Drop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            e.AcceptedOperation = DataPackageOperation.None;
            SetDropHighlight(null);
            if (!TryGetLibraryDrop(sender, e, out var drop))
            {
                return;
            }

            var deferral = e.GetDeferral();
            try
            {
                var moved = drop.TextId is Guid textId
                    ? await MoveSavedTextAsync(textId, drop.DestinationFolderId, confirmDiscard: false, placed: drop.Library)
                    : await SaveLibraryOrderAsync(drop.Library, drop.FolderId.Value, focusRow: false);
                if (moved)
                {
                    e.AcceptedOperation = DataPackageOperation.Move;
                }
            }
            finally
            {
                deferral.Complete();
            }
        }

        private async Task<bool> MoveSavedTextAsync(Guid textId, Guid? folderId, bool confirmDiscard = true, TextLibrary placed = null)
        {
            if (_saving || _confirmingDiscard)
            {
                return false;
            }

            var committed = false;
            try
            {
                if (placed is null && FindTextForFolderAction(textId, folderId) is null)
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

                if ((placed is null ? FindTextForFolderAction(textId, folderId) : Texts.FirstOrDefault(text => text.Id == textId)) is not SavedText source)
                {
                    return false;
                }

                SetEditingBusy(true);
                try
                {
                    var folderChanged = source.FolderId != folderId;
                    var library = placed ?? _library.MoveText(textId, folderId, beforeTextId: null);
                    var moved = library.Texts.First(text => text.Id == textId);
                    await SaveActiveLibraryAsync(library);
                    committed = true;

                    if (_editingId == textId && folderChanged)
                    {
                        _activeFolderId = folderId;

                        // A drop leaves the destination folder as it was, open or closed.
                        if (folderId is Guid id && placed is null)
                        {
                            _expandedFolders.Add(id);
                        }

                        SelectPersistedText(moved);
                    }

                    RefreshLibraryEntries();
                    if (TryNotifyLibraryChanged() && folderChanged)
                    {
                        ShowStatus(FormatFolderAction("TextMovedToFolder", GetDestinationName(folderId)), InfoBarSeverity.Success, dismiss: true);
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
                    LogDiagnostic(exception, "MovePostSaveFailed");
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
                    ShowStatus(FormatFolderAction("DuplicateDraftInFolder", GetDestinationName(folderId)), InfoBarSeverity.Informational, dismiss: false);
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
    }
}
