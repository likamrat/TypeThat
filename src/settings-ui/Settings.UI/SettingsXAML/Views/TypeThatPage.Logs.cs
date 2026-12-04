// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using TypeThat.Core;

namespace Microsoft.PowerToys.Settings.UI.Views
{
    public sealed partial class TypeThatPage
    {
        private async void ExportLogs_Click(object sender, RoutedEventArgs e)
        {
            ExportLogsButton.IsEnabled = false;
            try
            {
                var path = PickLocalFile(
                    $"{GetString("LogsFileFilter")} (*.zip)\0*.zip\0\0",
                    GetString("ExportLogsTitle"),
                    export: true,
                    exportName: TypeThatLogExport.DefaultFileName(DateTime.Now),
                    exportExtension: ".zip");
                if (path is not null)
                {
                    // PageLog writes to <TypeThat folder>\Logs\<version>.
                    var typeThatFolder = Path.GetDirectoryName(Path.GetDirectoryName(PageLog.Directory));
                    var files = await Task.Run(() => TypeThatLogExport.Export(typeThatFolder, path));
                    PageLog.Info(TypeThatLog.Event("logs.export", ("files", files)));
                    Confirm("LogsExported", ShowInFolderButton(path));
                }
            }
            catch (Exception exception) when (IsExpectedError(exception))
            {
                ShowError(exception, "ExportLogsFailed");
            }
            finally
            {
                ExportLogsButton.IsEnabled = true;
            }
        }

        private Button ShowInFolderButton(string zipPath)
        {
            var button = new Button { Content = GetString("ShowLogsInFolder") };
            AutomationProperties.SetAutomationId(button, "TypeThatShowExportedLogs");
            SetCommandHelp(button, "ShowLogsInFolderTip");
            button.Click += (_, _) =>
            {
                try
                {
                    if (!File.Exists(zipPath))
                    {
                        Report("ExportedLogsMissing", InfoBarSeverity.Error);
                        return;
                    }

                    using var explorer = Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), TypeThatLogExport.RevealArguments(zipPath)) { UseShellExecute = false });
                    PageLog.Info(TypeThatLog.Event("logs.export.reveal"));
                }
                catch (Exception exception) when (IsExpectedError(exception))
                {
                    ShowError(exception, "ShowLogsInFolderFailed");
                }
            };
            return button;
        }
    }
}
