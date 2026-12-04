// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.IO.Compression;

namespace TypeThat.Core
{
    // Zips TypeThat's log files for a bug report. Only .log files under the log folders are read, so saved texts,
    // backups and settings in the TypeThat folder are never included.
    public static class TypeThatLogExport
    {
        public static readonly string[] LogFolders = ["Logs", Path.Combine("ModuleInterface", "Logs")];

        public static string DefaultFileName(DateTime date) => $"TypeThat-logs-{date:yyyy-MM-dd}.zip";

        // Arguments for explorer.exe that open the zip's folder with the zip selected. Windows paths can't contain quotes.
        public static string RevealArguments(string zipPath)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
            return $"/select,\"{Path.GetFullPath(zipPath)}\"";
        }

        // typeThatFolder is %LOCALAPPDATA%\Microsoft\PowerToys\TypeThat. Returns the number of files written.
        public static int Export(string typeThatFolder, string destination)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(typeThatFolder);
            ArgumentException.ThrowIfNullOrWhiteSpace(destination);
            var files = LogFolders
                .Select(folder => Path.Combine(typeThatFolder, folder))
                .Where(Directory.Exists)
                .SelectMany(folder => Directory.EnumerateFiles(folder, "*.log", SearchOption.AllDirectories))
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var temporary = destination + ".tmp";
            try
            {
                using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
                {
                    foreach (var file in files)
                    {
                        var entry = archive.CreateEntry(Path.GetRelativePath(typeThatFolder, file).Replace('\\', '/'), CompressionLevel.Optimal);
                        entry.LastWriteTime = File.GetLastWriteTime(file);

                        // The log writers keep their files open, so share them while copying.
                        using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var target = entry.Open();
                        source.CopyTo(target);
                    }
                }

                File.Move(temporary, destination, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }

            return files.Length;
        }
    }
}
