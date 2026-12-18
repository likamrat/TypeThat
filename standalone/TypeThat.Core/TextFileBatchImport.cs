// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    public static class TextFileBatchImport
    {
        private const long MaxBatchCharacters = 16 * 1024 * 1024;
        private const int MaxReportedFailures = 8;

        public sealed record Failure(string FileName, TextFileImport.FailureReason Reason, Exception Diagnostic);

        public sealed record Result(
            TextLibrary Library,
            TextFolder? Folder,
            int Added,
            int Renamed,
            int InvalidFiles,
            int OtherFiles,
            int Subfolders,
            IReadOnlyList<Failure> Failures);

        public static async Task<Result> ReadAsync(
            TextLibrary library,
            IEnumerable<string> selectedFiles,
            string? sourceFolder = null,
            string folderCopySuffix = "(copy)",
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(library);
            ArgumentNullException.ThrowIfNull(selectedFiles);
            TextFolder? folder = null;
            var otherFiles = 0;
            var subfolders = 0;
            if (sourceFolder is not null)
            {
                var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(sourceFolder)).Trim();
                if (!TextFolder.IsValidName(name))
                {
                    throw new TypeThatProblemException(TypeThatProblemException.Kind.InvalidSourceFolderName);
                }

                if (library.Folders.Any(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    name = library.SuggestFolderCopyName(name, folderCopySuffix);
                }

                folder = new TextFolder(Guid.NewGuid(), name);
                var files = new List<string>();
                foreach (var entry in new DirectoryInfo(sourceFolder).EnumerateFileSystemInfos())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (entry is DirectoryInfo)
                    {
                        subfolders++;
                    }
                    else if (IsTextFile(entry.Name))
                    {
                        files.Add(entry.FullName);
                        CheckFileCount(files.Count);
                    }
                    else
                    {
                        otherFiles++;
                    }
                }

                selectedFiles = files.Order(StringComparer.OrdinalIgnoreCase);
            }

            var occupied = library.Texts.Where(text => text.FolderId == folder?.Id)
                .Select(text => text.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var additions = new List<SavedText>();
            var failures = new List<Failure>();
            var invalid = 0;
            var renamed = 0;
            var seen = 0;
            long characters = 0;
            foreach (var file in selectedFiles.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                CheckFileCount(++seen);
                if (!IsTextFile(file))
                {
                    otherFiles++;
                    continue;
                }

                SavedText text;
                try
                {
                    if (sourceFolder is not null && new FileInfo(file).LinkTarget is not null)
                    {
                        throw new TextFileImport.FileReadException(TextFileImport.FailureReason.Link);
                    }

                    await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                    text = await TextFileImport.ReadWithFailureReasonAsync(stream, file, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
                {
                    invalid++;
                    if (failures.Count < MaxReportedFailures)
                    {
                        var reason = exception is TextFileImport.FileReadException fileError ? fileError.Reason : TextFileImport.FailureReason.Unreadable;
                        failures.Add(new Failure(Path.GetFileName(file), reason, exception));
                    }

                    continue;
                }

                characters += text.Text.Length;
                if (characters > MaxBatchCharacters)
                {
                    throw new TypeThatProblemException(TypeThatProblemException.Kind.TextImportTooLarge);
                }

                var title = text.Name.Trim();
                var name = title;
                for (var copy = 2; !occupied.Add(name); copy++)
                {
                    name = FormattableString.Invariant($"{title} ({copy})");
                }

                if (name != title)
                {
                    renamed++;
                }

                additions.Add(text with { Name = name, FolderId = folder?.Id });
            }

            if (additions.Count == 0)
            {
                return new Result(library, null, 0, 0, invalid, otherFiles, subfolders, failures);
            }

            var updated = library with
            {
                Folders = folder is null ? library.Folders : [.. library.Folders, folder],
                Texts = [.. library.Texts, .. additions],
            };
            updated.Validate();
            return new Result(updated, folder, additions.Count, renamed, invalid, otherFiles, subfolders, failures);
        }

        private static bool IsTextFile(string path) =>
            Path.GetExtension(path) is string extension &&
            (extension.Equals(".txt", StringComparison.OrdinalIgnoreCase) || extension.Equals(".md", StringComparison.OrdinalIgnoreCase));

        private static void CheckFileCount(int count)
        {
            if (count > TextLibraryBundle.MaxTextCount)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.TooManyTextFiles);
            }
        }
    }
}
