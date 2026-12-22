// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;

namespace TypeThat.Core
{
    public sealed class LibraryStore
    {
        private readonly string _path;

        public LibraryStore(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            _path = Path.GetFullPath(path);
        }

        public async Task<TextLibrary> LoadAsync(CancellationToken cancellationToken = default)
        {
            FileStream stream;
            try
            {
                stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (FileNotFoundException)
            {
                return new TextLibrary();
            }
            catch (DirectoryNotFoundException)
            {
                return new TextLibrary();
            }

            await using (stream.ConfigureAwait(false))
            {
                return await TextLibraryJson.DeserializeAsync(stream, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task SaveAsync(TextLibrary library, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(library);
            library.Validate();
            var snapshot = library with { Texts = library.Texts.ToArray(), Folders = library.Folders.ToArray() };
            snapshot.Validate();
            if (snapshot.Version != TextLibrary.CurrentVersion)
            {
                throw new InvalidDataException("Only the current text library version can be saved.");
            }

            var directory = Path.GetDirectoryName(_path)!;
            Directory.CreateDirectory(directory);
            var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(_path)}.{Guid.NewGuid():N}.tmp");

            try
            {
                await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await JsonSerializer.SerializeAsync(stream, snapshot with { Version = snapshot.RequiredVersion }, TextLibraryJson.Options, cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    stream.Flush(flushToDisk: true);
                }

                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temporaryPath, _path, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
