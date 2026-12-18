// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

#nullable disable

using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using TypeThat.Core;

namespace TypeThat.App.Editor
{
    public sealed partial class TypeThatPage
    {
        private async void AddTextFiles_Click(object sender, RoutedEventArgs e) => await AddTextFilesAsync(fromFolder: false);

        private async void AddFolderOfTexts_Click(object sender, RoutedEventArgs e) => await AddTextFilesAsync(fromFolder: true);

        private async Task AddTextFilesAsync(bool fromFolder)
        {
            if (_saving || _confirmingDiscard || !_ready)
            {
                return;
            }

            var focus = BeginEditingOperation(LibraryMenuButton);
            var committed = false;
            try
            {
                string folder = null;
                string[] files = [];
                if (fromFolder)
                {
                    folder = TypeThatFolderLocations.PickFolder(WinRT.Interop.WindowNative.GetWindowHandle(_window));
                    focus = AfterLibraryDismissal(focus);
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
                    focus = AfterLibraryDismissal(focus);
                    if (selection is not { Count: > 0 })
                    {
                        return;
                    }

                    files = selection.Select(file => file.Path).ToArray();
                }

                var library = _library;
                var copySuffix = GetString("CopySuffix");
                var result = await Task.Run(() => TextFileBatchImport.ReadAsync(library, files, folder, copySuffix));
                if (result.InvalidFiles > 0)
                {
                    _data.Log("library.import.skip");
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

                _data.Log("library.import");
                focus = BeforeNextLibraryDialog(focus);
                await ShowTextFileImportResultAsync(result, fromFolder, refreshFailed);
                focus = AfterLibraryDismissal(focus);
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ReportImportFailure(exception, committed, fromFolder ? "AddFromFolderFailed" : "AddFilesFailed");
            }
            finally
            {
                EndEditingOperation(focus)?.Focus(FocusState.Programmatic);
            }
        }

        private Task ShowTextFileImportResultAsync(TextFileBatchImport.Result result, bool fromFolder, bool refreshFailed)
        {
            var (title, body) = TypeThatTextFileMessages.Format(result, fromFolder, refreshFailed, GetString);
            if (result.Renamed == 0 && result.InvalidFiles == 0 && result.OtherFiles == 0 && result.Subfolders == 0 && !refreshFailed)
            {
                var added = result.Added != 0;
                ShowStatus(string.IsNullOrEmpty(body) ? title : $"{title}. {body}", added ? InfoBarSeverity.Success : InfoBarSeverity.Warning, dismiss: added);
                return Task.CompletedTask;
            }

            return ShowImportDetailsAsync(title, body);
        }
    }
}
