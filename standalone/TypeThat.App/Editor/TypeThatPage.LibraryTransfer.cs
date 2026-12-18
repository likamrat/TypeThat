// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.Storage.Pickers;
using TypeThat.Core;

namespace TypeThat.App.Editor
{
    public sealed partial class TypeThatPage
    {
        private async Task<string> PickExportAsync(string label, string extension, string name)
        {
            var picker = new FileSavePicker(_window.AppWindow.Id)
            {
                SuggestedFileName = name,
                DefaultFileExtension = extension,
            };
            picker.FileTypeChoices.Add(label, new[] { extension });
            return (await picker.PickSaveFileAsync())?.Path;
        }

        private EditorFocus<Control> BeforeNextLibraryDialog(EditorFocus<Control> focus) =>
            XamlRoot is null ? default : focus.BeforeNextDialog(FocusManager.GetFocusedElement(XamlRoot));

        private async void ExportLibrary_Click(object sender, RoutedEventArgs e)
        {
            if (_saving || _confirmingDiscard)
            {
                return;
            }

            var focus = BeginEditingOperation(LibraryMenuButton);
            try
            {
                var disclosure = new ContentDialog
                {
                    Title = GetString("ExportLibraryTitle"),
                    Content = GetString("ExportLibraryDisclosure"),
                    PrimaryButtonText = GetString("ExportLibraryContinue"),
                    CloseButtonText = GetString("Cancel"),
                    DefaultButton = ContentDialogButton.Close,
                };
                var choice = await ShowEditorDialogAsync(disclosure);
                focus = AfterLibraryDismissal(focus);
                if (choice != ContentDialogResult.Primary)
                {
                    return;
                }

                focus = BeforeNextLibraryDialog(focus);
                var path = await PickExportAsync(GetString("LibraryFileFilter"), TextLibraryBundle.FileExtension, "TypeThat-library");
                focus = AfterLibraryDismissal(focus);
                if (path is not null)
                {
                    var exported = await Task.Run(() => _data.Store.ReadAsync());
                    await TextLibraryBundle.ExportAsync(path, exported);
                    _data.Log("library.export");
                    Confirm("LibraryExported");
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "ExportBackupFailed");
            }
            finally
            {
                EndEditingOperation(focus)?.Focus(FocusState.Programmatic);
            }
        }

        private async void ImportLibrary_Click(object sender, RoutedEventArgs e)
        {
            if (_saving || _confirmingDiscard)
            {
                return;
            }

            var committed = false;
            var focus = BeginEditingOperation(LibraryMenuButton);
            try
            {
                var picker = new FileOpenPicker(_window.AppWindow.Id);
                picker.FileTypeFilter.Add(TextLibraryBundle.FileExtension);
                var path = (await picker.PickSingleFileAsync())?.Path;
                focus = AfterLibraryDismissal(focus);
                if (path is null)
                {
                    return;
                }

                TextLibrary incoming;
                await using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true))
                {
                    incoming = await TextLibraryBundle.ReadAsync(stream);
                }

                var result = TextLibraryMerge.Merge(_library, incoming, _data.PickerShortcut, _picker.IsShortcutAvailable, name => FormatTransferMessage("ImportedCopyName", name));

                var refreshFailed = false;
                if (result.AddedTexts != 0 || result.AddedFolders != 0)
                {
                    await SaveActiveLibraryAsync(result.Library);
                    committed = true;
                    RefreshFolderOptions(_editorFolderId);
                    RefreshLibraryEntries();
                    refreshFailed = !TryNotifyLibraryChanged();
                }

                _data.Log("library.import");
                focus = BeforeNextLibraryDialog(focus);
                await ShowLibraryImportResultAsync(result, refreshFailed);
                focus = AfterLibraryDismissal(focus);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ReportImportFailure(exception, committed, "ImportBackupFailed");
            }
            finally
            {
                EndEditingOperation(focus)?.Focus(FocusState.Programmatic);
            }
        }

        private void ReportImportFailure(Exception exception, bool committed, string fallback)
        {
            if (committed)
            {
                _data.Log("operation.failed");
                Report("ImportPostSaveFailed", InfoBarSeverity.Warning);
            }
            else
            {
                ShowError(exception, fallback);
            }
        }

        private async Task ShowImportDetailsAsync(string title, string body)
        {
            await ShowEditorDialogAsync(new ContentDialog
            {
                Title = title,
                Content = new ScrollViewer
                {
                    MaxHeight = 300,
                    Content = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap },
                },
                CloseButtonText = GetString("Close"),
                DefaultButton = ContentDialogButton.Close,
            });
        }

        private Task ShowLibraryImportResultAsync(TextLibraryMerge.Result result, bool refreshFailed)
        {
            const int MaxDetails = 10;
            var message = new StringBuilder();
            if (result.AddedTexts == 0 && result.AddedFolders == 0)
            {
                message.Append(GetString("BackupNothingAdded"));
            }

            AppendCount(result.AddedTexts, "BackupAddedOneText", "BackupAddedTexts");
            AppendCount(result.AddedFolders, "BackupAddedOneFolder", "BackupAddedFolders");
            AppendCount(result.AlreadyPresent, "BackupOneTextPresent", "BackupTextsPresent");
            AppendCount(result.ConflictCopies, "BackupOneConflictCopy", "BackupConflictCopies");
            if (refreshFailed)
            {
                message.AppendLine().AppendLine().Append(GetString("ImportRefreshFailed"));
            }

            if (result.ClearedShortcuts.Count != 0)
            {
                message.AppendLine();
                AppendCount(result.ClearedShortcuts.Count, "BackupOneShortcutCleared", "ImportShortcutsCleared");
                foreach (var conflict in result.ClearedShortcuts.Take(MaxDetails))
                {
                    message.AppendLine().Append(FormatTransferMessage("ImportShortcutDetail", TransferDisplayName(conflict.Name), conflict.Shortcut));
                }

                AppendCount(Math.Max(0, result.ClearedShortcuts.Count - MaxDetails), "BackupOneMoreShortcut", "BackupMoreShortcuts");
            }

            if (result.FolderChanges.Count != 0)
            {
                message.AppendLine();
                AppendCount(result.FolderChanges.Count, "BackupOneFolderAdjusted", "ImportFoldersAdjusted");
                foreach (var change in result.FolderChanges.Take(MaxDetails))
                {
                    var key = change.KeptExistingColor ? "ImportFolderColorKept" : change.KeptExisting ? "ImportFolderKept" : "ImportFolderRenamed";
                    message.AppendLine().Append(FormatTransferMessage(key, change.IncomingName, change.DestinationName));
                }

                AppendCount(Math.Max(0, result.FolderChanges.Count - MaxDetails), "BackupOneMoreFolder", "BackupMoreFolders");
            }

            return ShowImportDetailsAsync(GetString("ImportLibraryResultTitle"), message.ToString());

            void AppendCount(int count, string singular, string plural)
            {
                if (count < 1)
                {
                    return;
                }

                if (message.Length > 0)
                {
                    message.AppendLine();
                }

                message.Append(count == 1 ? GetString(singular) : FormatTransferMessage(plural, count));
            }
        }

        private string FormatTransferMessage(string key, params object[] arguments) =>
            string.Format(CultureInfo.CurrentCulture, GetString(key), arguments);

        private static string TransferDisplayName(string name)
        {
            const int MaxLength = 100;
            return name.Length <= MaxLength ? name : name[..(char.IsHighSurrogate(name[MaxLength - 1]) ? MaxLength - 1 : MaxLength)] + "\u2026";
        }
    }
}
