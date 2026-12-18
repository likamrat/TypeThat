// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;
using System.Text.Json.Serialization;
using TypeThat.Core;

namespace TypeThat.Data
{
    // Explicit migration, backup or recovery to a new directory. A .typethat export is a
    // different operation: TextLibraryBundle and TextLibraryMerge omit picker preferences.
    public static class LibrarySnapshot
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            MaxDepth = 16,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };

        private enum PickerCopy
        {
            Omit,
            Required,
            IfPresent,
        }

        /// <summary>
        /// First-run copy from a folder the user selected. Include picker preferences if
        /// present; an unreadable or damaged file must not be mistaken for a missing one.
        /// </summary>
        public static Task CopySelectedFolderAsync(
            string sourceDirectory,
            string destinationDirectory,
            CancellationToken cancellationToken = default) =>
            CopyAsync(sourceDirectory, destinationDirectory, PickerCopy.IfPresent, cancellationToken);

        /// <summary>
        /// Copies library.json and, if selected, picker.json without upgrading or editing either.
        /// Call before opening the destination store. A missing requested file is an error.
        /// </summary>
        public static Task CopyAsync(
            string sourceDirectory,
            string destinationDirectory,
            bool includePicker = false,
            CancellationToken cancellationToken = default) =>
            CopyAsync(sourceDirectory, destinationDirectory, includePicker ? PickerCopy.Required : PickerCopy.Omit, cancellationToken);

        private static async Task CopyAsync(
            string sourceDirectory,
            string destinationDirectory,
            PickerCopy pickerCopy,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = new DirectoryInfo(sourceDirectory);
            var destination = new DirectoryInfo(destinationDirectory);
            var parent = destination.Parent ?? throw new ArgumentException("Choose a new folder.", nameof(destinationDirectory));
            if (destination.Exists || File.Exists(destination.FullName))
            {
                throw new IOException("The destination already exists.");
            }

            // Never stage a backup in the original directory, including through a junction.
            for (var folder = parent; folder is not null; folder = folder.Parent)
            {
                if (string.Equals(Path.TrimEndingDirectorySeparator(source.FullName), folder.FullName, StringComparison.OrdinalIgnoreCase) ||
                    folder.LinkTarget is not null)
                {
                    throw new IOException("Choose a separate destination outside the source folder.");
                }
            }

            for (var folder = source; folder is not null; folder = folder.Parent)
            {
                if (folder.LinkTarget is not null)
                {
                    throw new IOException("Choose the original source folder rather than a link.");
                }
            }

            // Keep the validated handles open through the copy. Don't use ActiveLibraryStore
            // here: it creates a lock file and treats a missing library as an empty first run.
            await using var library = OpenSource(source, "library.json");
            await using var picker = OpenPicker(source, pickerCopy);
            var texts = await JsonSerializer.DeserializeAsync<TextLibrary>(library, Options, cancellationToken).ConfigureAwait(false);
            if (texts is null)
            {
                throw new InvalidDataException("The text library is empty.");
            }

            texts.Validate();
            if (picker is not null)
            {
                // PickerState.Load deliberately falls back to empty for normal startup. A
                // selected backup must instead tell the caller if preferences are damaged.
                var state = await JsonSerializer.DeserializeAsync<PickerState>(picker, Options, cancellationToken).ConfigureAwait(false);
                if (state?.Pinned is null || state.Recent is null || state.Expanded is null)
                {
                    throw new InvalidDataException("The picker preferences are incomplete.");
                }
            }

            var staging = parent.CreateSubdirectory($".typethat-{Guid.NewGuid():N}.tmp");
            var published = false;
            try
            {
                await CopyFileAsync(library, staging, cancellationToken).ConfigureAwait(false);
                if (picker is not null)
                {
                    await CopyFileAsync(picker, staging, cancellationToken).ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();
                Directory.Move(staging.FullName, destination.FullName);
                published = true;
            }
            finally
            {
                if (!published)
                {
                    staging.Delete(recursive: true);
                }
            }
        }

        private static FileStream? OpenPicker(DirectoryInfo source, PickerCopy pickerCopy)
        {
            try
            {
                return pickerCopy == PickerCopy.Omit ? null : OpenSource(source, "picker.json");
            }
            catch (FileNotFoundException) when (pickerCopy == PickerCopy.IfPresent)
            {
                return null;
            }
        }

        private static FileStream OpenSource(DirectoryInfo source, string name)
        {
            var file = new FileInfo(Path.Combine(source.FullName, name));
            if (file.LinkTarget is not null)
            {
                throw new IOException("Choose a data file rather than a link.");
            }

            return new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        }

        private static async Task CopyFileAsync(FileStream source, DirectoryInfo staging, CancellationToken cancellationToken)
        {
            source.Position = 0;
            var target = Path.Combine(staging.FullName, Path.GetFileName(source.Name));
            await using var copy = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true);
            await source.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
            copy.Flush(flushToDisk: true);
        }
    }
}
