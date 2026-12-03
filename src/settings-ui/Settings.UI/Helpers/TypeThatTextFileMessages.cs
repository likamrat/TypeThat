// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System;
using System.Collections.Generic;
using System.Globalization;
using TypeThat.Core;

namespace Microsoft.PowerToys.Settings.UI.Helpers
{
    internal static class TypeThatTextFileMessages
    {
        internal static (string Title, string Body) Format(TextFileBatchImport.Result result, bool fromFolder, bool refreshFailed, Func<string, string> text)
        {
            var title = result.Added switch
            {
                0 => text("AddTextFilesNone"),
                1 => text("AddTextFilesOne"),
                _ => Format("AddTextFilesResult", result.Added),
            };
            var lines = new List<string>();
            if (result.Folder is TextFolder folder)
            {
                lines.Add(Format("AddTextFilesFolderResult", folder.Name));
            }

            if (fromFolder && result.Added == 0 && result.InvalidFiles == 0)
            {
                lines.Add(result.OtherFiles > 1
                    ? Format("AddTextFilesFolderWrongTypes", result.OtherFiles)
                    : text("AddTextFilesFolderNoMatches"));
            }
            else if (result.OtherFiles == 1)
            {
                lines.Add(text(!fromFolder && result.Added == 0 && result.InvalidFiles == 0 ? "AddTextFilesWrongType" : "AddTextFilesOtherFile"));
            }
            else if (result.OtherFiles > 1)
            {
                lines.Add(Format("AddTextFilesOtherFiles", result.OtherFiles));
            }

            if (result.Subfolders == 1)
            {
                lines.Add(text("AddTextFilesSubfolder"));
            }
            else if (result.Subfolders > 1)
            {
                lines.Add(Format("AddTextFilesSubfolders", result.Subfolders));
            }

            foreach (var failure in result.Failures)
            {
                const int MaxNameLength = 100;
                var name = failure.FileName;
                if (name.Length > MaxNameLength)
                {
                    var end = char.IsHighSurrogate(name[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength;
                    name = name[..end] + "\u2026";
                }

                lines.Add(Format("AddTextFilesFailure", name, text(FailureKey(failure.Reason))));
            }

            var moreFailures = result.InvalidFiles - result.Failures.Count;
            if (moreFailures == 1)
            {
                lines.Add(text("AddTextFilesOneMoreFailure"));
            }
            else if (moreFailures > 1)
            {
                lines.Add(Format("AddTextFilesMoreFailures", moreFailures));
            }

            if (result.Renamed == 1)
            {
                lines.Add(text("AddTextFilesRenamedOne"));
            }
            else if (result.Renamed > 1)
            {
                lines.Add(Format("AddTextFilesRenamed", result.Renamed));
            }

            if (refreshFailed)
            {
                lines.Add(text("ImportRefreshFailed"));
            }

            return (title, string.Join(Environment.NewLine, lines));

            string Format(string key, params object[] values) => string.Format(CultureInfo.CurrentCulture, text(key), values);
        }

        internal static string FailureKey(TextFileImport.FailureReason reason) => reason switch
        {
            TextFileImport.FailureReason.Empty => "TextFileEmpty",
            TextFileImport.FailureReason.TooLarge => "TextFileTooLarge",
            TextFileImport.FailureReason.InvalidEncoding => "TextFileInvalidEncoding",
            TextFileImport.FailureReason.UnsupportedContent => "TextFileUnsupportedContent",
            TextFileImport.FailureReason.Link => "TextFileLink",
            _ => "TextFileUnreadable",
        };
    }
}
