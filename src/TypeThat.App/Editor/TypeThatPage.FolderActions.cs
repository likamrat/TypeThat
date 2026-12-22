// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.WinUI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using TypeThat.Core;
using global::Windows.ApplicationModel.DataTransfer;

namespace TypeThat.App.Editor
{
    public sealed partial class TypeThatPage
    {
        private const string SavedTextDragToken = "TypeThat.SavedTextDragToken";
        private const double DragScrollBand = 32;
        private const double DragScrollMaxStep = 14;

        private LibraryDrag _libraryDrag;
        private DispatcherQueueTimer _dragScrollTimer;
        private double _dragScrollStep;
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
            _closingRowMenus.Remove((MenuFlyout)sender);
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
            _closingRowMenus.Remove((MenuFlyout)sender);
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

            var focus = BeginEditingOperation(TextList);
            try
            {
                var nameBox = new TextBox { Header = GetString("TextTitleLabel"), Text = entry.Name };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(nameBox, GetString("RenameTextTitle"));
                var message = new TextBlock { TextWrapping = TextWrapping.Wrap };
                var dialog = new EditorDialog
                {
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
                var result = await ShowEditorDialogAsync(dialog);
                focus = AfterLibraryDismissal(focus);
                if (result != ContentDialogResult.Primary)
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
                if (EndEditingOperation(focus) is not null)
                {
                    RevealLibraryEntry(FindVisibleText(entry.Text.Id), focusRow: true);
                }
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

            if (entry.Text is not null && !IsSearching)
            {
                ExtendUnfiledDropSpace();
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
            StopDragScroll();
            SetDropHighlight(null);
            UnfiledDropSpace.ClearValue(FrameworkElement.HeightProperty);
        }

        // The list isn't a drop target, so WinUI never raises drag events on it; the rows and footer drive scrolling.
        private void UpdateDragScroll(DragEventArgs e)
        {
            var scroller = _libraryDrag is null ? null : TextList.FindDescendant<ScrollViewer>();
            _dragScrollStep = scroller is { ScrollableHeight: > 0 }
                ? DragScrollStep(e.GetPosition(scroller).Y, scroller.ViewportHeight, DragScrollBand, DragScrollMaxStep)
                : 0;
            if (_dragScrollStep == 0)
            {
                _dragScrollTimer?.Stop();
                return;
            }

            if (_dragScrollTimer is null)
            {
                _dragScrollTimer = DispatcherQueue.CreateTimer();
                _dragScrollTimer.Interval = TimeSpan.FromMilliseconds(40);
                _dragScrollTimer.Tick += DragScrollTimer_Tick;
            }

            if (!_dragScrollTimer.IsRunning)
            {
                _dragScrollTimer.Start();
            }
        }

        private void DragScrollTimer_Tick(DispatcherQueueTimer sender, object args)
        {
            if (_libraryDrag is null || TextList.FindDescendant<ScrollViewer>() is not ScrollViewer scroller ||
                NextDragScrollOffset(scroller.VerticalOffset, _dragScrollStep, scroller.ScrollableHeight) is not double target)
            {
                StopDragScroll();
                return;
            }

            // A different row moves under a resting pointer; its cue returns with the next drag-over.
            SetDropHighlight(null);
            scroller.ChangeView(null, target, null, disableAnimation: true);
        }

        private void StopDragScroll()
        {
            _dragScrollStep = 0;
            _dragScrollTimer?.Stop();
        }

        private void ExtendUnfiledDropSpace()
        {
            // WinUI pins the footer to the bottom of a short list. Reuse the gap above it,
            // without making the rows, scrollbar or surrounding controls into drop targets.
            if (TextList.Items.Count == 0 || !UnfiledDropSpace.IsLoaded ||
                TextList.FindDescendant<ScrollViewer>() is not ScrollViewer scroller ||
                TextList.ContainerFromIndex(TextList.Items.Count - 1) is not ListViewItem { IsLoaded: true } lastRow)
            {
                return;
            }

            var lastRowBottom = lastRow.TransformToVisual(TextList).TransformPoint(new(0, lastRow.ActualHeight)).Y;
            var footerTop = UnfiledDropSpace.TransformToVisual(TextList).TransformPoint(default).Y;
            var height = UnfiledDropHeight(lastRowBottom, footerTop, UnfiledDropSpace.ActualHeight, scroller.ScrollableHeight);
            if (height > UnfiledDropSpace.ActualHeight)
            {
                UnfiledDropSpace.Height = height;
            }
        }

        private void LibraryTarget_DragOver(object sender, DragEventArgs e)
        {
            e.Handled = true;
            UpdateDragScroll(e);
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

        private void LibraryTarget_DragLeave(object sender, DragEventArgs e)
        {
            UpdateDragScroll(e);
            ClearDropHighlightFor(sender);
        }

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
            StopDragScroll();
            SetDropHighlight(null);
            if (!TryGetLibraryDrop(sender, e, out var drop))
            {
                return;
            }

            // Restore the natural footer before a saved move can add visible rows.
            UnfiledDropSpace.ClearValue(FrameworkElement.HeightProperty);
            var scroller = TextList.FindDescendant<ScrollViewer>();
            var offset = scroller?.VerticalOffset ?? 0;
            var selected = TextList.SelectedItem as TypeThatLibraryEntry;
            var visibleSelection = IsLibraryRowVisible(selected) ? selected : null;
            var focus = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
            var hadListFocus = focus == TextList || focus?.FindAscendant<ListView>() == TextList;
            var origin = hadListFocus ? null : focus as Control;
            var editedBefore = _editingId;
            var (state, selection) = CaptureEditorFocus(origin);
            var deferral = e.GetDeferral();
            try
            {
                var save = drop.TextId is Guid textId
                    ? MoveSavedTextAsync(textId, drop.DestinationFolderId, confirmDiscard: false, placed: drop.Library)
                    : SaveLibraryOrderAsync(drop.Library, drop.FolderId.Value, focusRow: false);

                // Both save paths disable the list before awaiting storage. Only take focus
                // back if it is still where WinUI moved it, not where the user moved it.
                var busyFocus = FocusManager.GetFocusedElement(XamlRoot);
                var editorFocus = new EditorFocus<Control>(origin, busyFocus);
                if (!await save)
                {
                    RestoreDropEditor();
                    return;
                }

                e.AcceptedOperation = DataPackageOperation.Move;
                if (!TextList.IsLoaded)
                {
                    return;
                }

                if (selected?.Folder is TextFolder folder)
                {
                    SetListSelection(FindVisibleFolder(folder.Id));
                }

                // Replacing ItemsSource resets the viewport even when the selected ID survives.
                if (scroller is { IsLoaded: true } && offset > 0)
                {
                    TextList.UpdateLayout();
                    scroller.ChangeView(null, Math.Min(offset, scroller.ScrollableHeight), null, disableAnimation: true);
                    TextList.UpdateLayout();
                }

                var anchor = DropAnchor(TextList.Items.OfType<TypeThatLibraryEntry>(), drop, visibleSelection);
                var restoreFocus = hadListFocus && ReferenceEquals(FocusManager.GetFocusedElement(XamlRoot), busyFocus);
                RevealLibraryEntry(anchor, restoreFocus, scrollPage: false);

                // The anchor can be a selected row elsewhere on the page. Follow the dropped row instead.
                ShowRowOnPage(DropAnchor(TextList.Items.OfType<TypeThatLibraryEntry>(), drop, visibleSelection: null));
                RestoreDropEditor();

                // The editor can still hold the same text even if the drop hid its row in a closed folder.
                void RestoreDropEditor()
                {
                    if (origin is not null && CanRestoreFocus &&
                        editorFocus.DropTarget(FocusManager.GetFocusedElement(XamlRoot), editedBefore, _editingId) is Control target)
                    {
                        RestoreEditorFocus(target, state, selection);
                    }
                }
            }
            finally
            {
                deferral.Complete();
            }
        }

        private bool IsLibraryRowVisible(TypeThatLibraryEntry entry)
        {
            if (entry is null || TextList.ContainerFromItem(entry) is not ListViewItem { IsLoaded: true } row)
            {
                return false;
            }

            var top = row.TransformToVisual(TextList).TransformPoint(default).Y;
            return top < TextList.ActualHeight && top + row.ActualHeight > 0;
        }

        // IsOpen can already be false between Closing and Closed.
        private readonly HashSet<MenuFlyout> _closingRowMenus = [];

        private void RowMenu_Closing(FlyoutBase sender, FlyoutBaseClosingEventArgs args) => _closingRowMenus.Add((MenuFlyout)sender);

        private void RowMenu_Closed(object sender, object args) => _closingRowMenus.Remove((MenuFlyout)sender);

        private async Task<bool> DismissMoveMenuAsync(MenuFlyout menu)
        {
            var root = XamlRoot;
            if (!IsLoaded || root is null || !root.IsHostVisible)
            {
                return false;
            }

            var closing = _closingRowMenus.Contains(menu);
            if (!menu.IsOpen && !closing)
            {
                return true;
            }

            var dismissal = new MoveMenuDismissal();
            void OnClosed(object sender, object args) => dismissal.Closed();
            void OnReopening(object sender, object args) => dismissal.Interrupt();
            void OnUnloaded(object sender, RoutedEventArgs args) => dismissal.Interrupt();
            void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
            {
                if (!sender.IsHostVisible)
                {
                    dismissal.Interrupt();
                }
            }

            menu.Closed += OnClosed;
            menu.Opening += OnReopening;
            Unloaded += OnUnloaded;
            root.Changed += OnRootChanged;
            try
            {
                if (!closing)
                {
                    menu.Hide();
                }

                await dismissal.WaitAsync();
                return !dismissal.Interrupted && root == XamlRoot && !menu.IsOpen;
            }
            finally
            {
                menu.Closed -= OnClosed;
                menu.Opening -= OnReopening;
                Unloaded -= OnUnloaded;
                root.Changed -= OnRootChanged;
            }
        }

        private bool TryFinishMoveDismissal(bool closed, ref EditorFocus<Control> focus)
        {
            // Check again on the caller's continuation, immediately before it can write.
            if (!closed || !IsLoaded || XamlRoot?.IsHostVisible != true)
            {
                focus = default;
                _data.Log("operation.refused");
                return false;
            }

            focus = AfterLibraryDismissal(focus);
            return true;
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

                var focus = BeginEditingOperation(TextList);
                try
                {
                    if (placed is null && !TryFinishMoveDismissal(await DismissMoveMenuAsync(SavedTextRowMenu), ref focus))
                    {
                        return false;
                    }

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
                    if (EndEditingOperation(focus) is not null && placed is null)
                    {
                        var entry = FindVisibleText(source.Id);
                        if (entry is null && committed && folderId is Guid destination)
                        {
                            entry = FindVisibleFolder(destination);
                        }

                        RevealLibraryEntry(entry, focusRow: true);
                    }
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                if (committed)
                {
                    _data.Log("operation.failed");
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
