// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public static class TypeThatLogExport
    {
        public static string DefaultFileName(DateTime date) => $"TypeThat-logs-{date:yyyy-MM-dd}.zip";

        // Arguments for explorer.exe that open the zip's folder with the zip selected. Windows paths can't contain quotes.
        public static string RevealArguments(string zipPath)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
            return $"/select,\"{Path.GetFullPath(zipPath)}\"";
        }
    }
}
