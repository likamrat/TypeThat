// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.PowerToys.Settings.UI.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TypeThat.Core;
using TypeThat.Windows;
using WinUIEx;

namespace Microsoft.PowerToys.Settings.UI.Views
{
    public sealed partial class TypeThatPage
    {
        private string LibraryFileFilter => $"{GetString("LibraryFileFilter")} (*{TextLibraryBundle.FileExtension})\0*{TextLibraryBundle.FileExtension}\0\0";

        private async void ExportLibrary_Click(object sender, RoutedEventArgs e)
        {
            if (_saving || _confirmingDiscard)
            {
                return;
            }

            SetEditingBusy(true);
            try
            {
                var disclosure = new ContentDialog
                {
                    XamlRoot = _window.Content.XamlRoot,
                    Title = GetString("ExportLibraryTitle"),
                    Content = GetString("ExportLibraryDisclosure"),
                    PrimaryButtonText = GetString("ExportLibraryContinue"),
                    CloseButtonText = GetString("Cancel"),
                    DefaultButton = ContentDialogButton.Close,
                };
                if (await disclosure.ShowAsync() != ContentDialogResult.Primary)
                {
                    return;
                }

                var path = PickLocalFile(LibraryFileFilter, GetString("ExportLibraryTitle"), export: true);
                if (path is not null)
                {
                    await TextLibraryBundle.ExportAsync(path, await _store.LoadAsync());
                    Report("LibraryExported");
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception);
            }
            finally
            {
                SetEditingBusy(false);
            }
        }

        private async void ImportLibrary_Click(object sender, RoutedEventArgs e)
        {
            if (_saving || _confirmingDiscard)
            {
                return;
            }

            var committed = false;
            SetEditingBusy(true);
            try
            {
                var path = PickLocalFile(LibraryFileFilter, GetString("ImportLibraryTitle"));
                if (path is null)
                {
                    return;
                }

                TextLibrary incoming;
                await using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true))
                {
                    incoming = await TextLibraryBundle.ReadAsync(stream);
                }

                var destination = await _store.LoadAsync();
                var active = ViewModel.ActivationShortcut;
                var picker = active is null || active.Code == 0 ? null : new TextShortcut(
                    (active.Alt ? 1u : 0u) | (active.Ctrl ? 2u : 0u) | (active.Shift ? 4u : 0u) | (active.Win ? 8u : 0u),
                    checked((uint)active.Code));
                TextLibraryMerge.Result result;
                using (var probe = new TextShortcutRegistry(_window.GetWindowHandle()))
                {
                    result = TextLibraryMerge.Merge(destination, incoming, picker, probe.IsAvailable, name => FormatTransferMessage("ImportedCopyName", name));
                }

                var refreshFailed = false;
                if (result.AddedTexts != 0 || result.AddedFolders != 0)
                {
                    await _store.SaveAsync(result.Library);
                    committed = true;
                    var scopeFolderId = SelectedFolderId(FolderScope);
                    var showAll = FolderScope.SelectedIndex == 0;
                    var editorFolderId = SelectedFolderId(EditorFolder);
                    _library = result.Library;
                    RefreshFolderOptions(scopeFolderId, showAll, editorFolderId);
                    try
                    {
                        ViewModel.NotifyLibraryChanged();
                    }
                    catch (InvalidOperationException)
                    {
                        refreshFailed = true;
                        Report("ImportRefreshFailed", InfoBarSeverity.Warning);
                    }
                }

                await ShowLibraryImportResultAsync(result, refreshFailed);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                if (committed)
                {
                    StatusBar.Severity = InfoBarSeverity.Warning;
                    StatusBar.Message = FormatTransferMessage("ImportPostSaveFailed", exception.Message);
                    StatusBar.IsOpen = true;
                }
                else
                {
                    ShowError(exception);
                }
            }
            finally
            {
                SetEditingBusy(false);
            }
        }

        private async Task ShowLibraryImportResultAsync(TextLibraryMerge.Result result, bool refreshFailed)
        {
            const int MaxDetails = 10;
            var message = new StringBuilder(FormatTransferMessage(
                "ImportLibrarySummary", result.AddedTexts, result.AddedFolders, result.AlreadyPresent, result.ConflictCopies));
            if (refreshFailed)
            {
                message.AppendLine().AppendLine().Append(GetString("ImportRefreshFailed"));
            }

            if (result.ClearedShortcuts.Count != 0)
            {
                message.AppendLine().AppendLine().Append(FormatTransferMessage("ImportShortcutsCleared", result.ClearedShortcuts.Count));
                foreach (var conflict in result.ClearedShortcuts.Take(MaxDetails))
                {
                    message.AppendLine().Append(FormatTransferMessage("ImportShortcutDetail", TransferDisplayName(conflict.Name), conflict.Shortcut));
                }
            }

            if (result.FolderChanges.Count != 0)
            {
                message.AppendLine().AppendLine().Append(FormatTransferMessage("ImportFoldersAdjusted", result.FolderChanges.Count));
                foreach (var change in result.FolderChanges.Take(MaxDetails))
                {
                    var key = change.KeptExisting ? "ImportFolderKept" : "ImportFolderRenamed";
                    message.AppendLine().Append(FormatTransferMessage(key, change.IncomingName, change.DestinationName));
                }
            }

            await new ContentDialog
            {
                XamlRoot = _window.Content.XamlRoot,
                Title = GetString("ImportLibraryResultTitle"),
                Content = new ScrollViewer
                {
                    MaxHeight = 300,
                    Content = new TextBlock { Text = message.ToString(), TextWrapping = TextWrapping.Wrap },
                },
                CloseButtonText = GetString("Close"),
                DefaultButton = ContentDialogButton.Close,
            }.ShowAsync();
        }

        private string FormatTransferMessage(string key, params object[] arguments) =>
            string.Format(CultureInfo.CurrentCulture, GetString(key), arguments);

        private static string TransferDisplayName(string name)
        {
            const int MaxLength = 100;
            return name.Length <= MaxLength ? name : name[..(char.IsHighSurrogate(name[MaxLength - 1]) ? MaxLength - 1 : MaxLength)] + "\u2026";
        }

        [DllImport("comdlg32.dll", EntryPoint = "GetSaveFileNameW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSaveFileName([In, Out] OpenFileName fileName);
    }
}
