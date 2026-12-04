// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.PowerToys.Settings.UI.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using TypeThat.Core;
using WinUIEx;

namespace Microsoft.PowerToys.Settings.UI.Views
{
    public sealed partial class TypeThatPage
    {
        private async void AddTextFiles_Click(object sender, RoutedEventArgs e) => await AddTextFilesAsync(fromFolder: false);

        private async void AddFolderOfTexts_Click(object sender, RoutedEventArgs e) => await AddTextFilesAsync(fromFolder: true);

        private async Task AddTextFilesAsync(bool fromFolder)
        {
            if (_saving || _confirmingDiscard || !_locationWritable)
            {
                return;
            }

            SetEditingBusy(true);
            var committed = false;
            try
            {
                string folder = null;
                string[] files = [];
                if (fromFolder)
                {
                    folder = TypeThatFolderLocations.PickFolder(_window.GetWindowHandle());
                    if (folder is null)
                    {
                        return;
                    }
                }
                else
                {
                    var picker = new FileOpenPicker(_window.AppWindow.Id);
                    picker.FileTypeFilter.Add(".txt");
                    picker.FileTypeFilter.Add(".md");
                    var selection = await picker.PickMultipleFilesAsync();
                    if (selection is not { Count: > 0 })
                    {
                        return;
                    }

                    files = selection.Select(file => file.Path).ToArray();
                }

                var library = _library;
                var copySuffix = GetString("CopySuffix");
                var result = await Task.Run(() => TextFileBatchImport.ReadAsync(library, files, folder, copySuffix));
                foreach (var failure in result.Failures)
                {
                    PageLog.Warning(TypeThatLog.Event("library.import.skip", ("kind", fromFolder ? "folder" : "files"), ("reason", failure.Reason)));
                }

                var refreshFailed = false;
                if (result.Added > 0)
                {
                    await SaveActiveLibraryAsync(result.Library);
                    committed = true;
                    RefreshFolderOptions(_editorFolderId);
                    if (result.Folder is TextFolder addedFolder)
                    {
                        _expandedFolders.Add(addedFolder.Id);
                    }

                    RefreshLibraryEntries();
                    refreshFailed = !TryNotifyLibraryChanged();
                }

                PageLog.Info(TypeThatLog.Event(
                    "library.import",
                    ("kind", fromFolder ? "folder" : "files"),
                    ("added", result.Added),
                    ("renamed", result.Renamed),
                    ("invalid", result.InvalidFiles),
                    ("other", result.OtherFiles),
                    ("subfolders", result.Subfolders)));
                await ShowTextFileImportResultAsync(result, fromFolder, refreshFailed);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                if (committed)
                {
                    LogDiagnostic(exception, "ImportPostSaveFailed");
                    Report("ImportPostSaveFailed", InfoBarSeverity.Warning);
                }
                else
                {
                    ShowError(exception, fromFolder ? "AddFromFolderFailed" : "AddFilesFailed");
                }
            }
            finally
            {
                SetEditingBusy(false);
            }
        }

        private async Task ShowTextFileImportResultAsync(TextFileBatchImport.Result result, bool fromFolder, bool refreshFailed)
        {
            var (title, body) = TypeThatTextFileMessages.Format(result, fromFolder, refreshFailed, GetString);
            if (result.Renamed == 0 && result.InvalidFiles == 0 && result.OtherFiles == 0 && result.Subfolders == 0 && !refreshFailed)
            {
                var added = result.Added != 0;
                ShowStatus(string.IsNullOrEmpty(body) ? title : $"{title}. {body}", added ? InfoBarSeverity.Success : InfoBarSeverity.Warning, dismiss: added);
                return;
            }

            await new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = title,
                Content = new ScrollViewer
                {
                    MaxHeight = 300,
                    Content = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap },
                },
                CloseButtonText = GetString("Close"),
                DefaultButton = ContentDialogButton.Close,
            }.ShowAsync();
        }
    }
}
