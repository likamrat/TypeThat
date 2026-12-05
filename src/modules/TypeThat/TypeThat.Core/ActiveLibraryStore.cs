// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

namespace TypeThat.Core
{
    // The saved texts of this PC. Settings and the TypeThat app share the library file, so reads that may lead to a
    // save and the saves themselves hold a lock, and a save is refused if the file changed since it was read.
    public sealed class ActiveLibraryStore
    {
        private readonly string _directory;
        private readonly LibraryStore _local;

        public ActiveLibraryStore(string dataDirectory)
        {
            _directory = Path.GetFullPath(dataDirectory);
            _local = new LibraryStore(Path.Combine(_directory, "library.json"));
        }

        public async Task<TextLibrary> ReadAsync(CancellationToken cancellationToken = default)
        {
            await using var lease = await LockAsync(cancellationToken).ConfigureAwait(false);
            return await _local.LoadAsync(cancellationToken).ConfigureAwait(false);
        }

        // Launching the picker or using a hotkey doesn't wait for the lock; saves replace the file in one step.
        public Task<TextLibrary> ReadForPlaybackAsync(CancellationToken cancellationToken = default) => _local.LoadAsync(cancellationToken);

        public async Task<TextLibrary> SaveAsync(TextLibrary basis, TextLibrary desired, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(basis);
            ArgumentNullException.ThrowIfNull(desired);
            desired.Validate();
            await using var lease = await LockAsync(cancellationToken).ConfigureAwait(false);
            var current = await _local.LoadAsync(cancellationToken).ConfigureAwait(false);
            if (!basis.Texts.SequenceEqual(current.Texts) || !basis.Folders.SequenceEqual(current.Folders))
            {
                throw new InvalidOperationException("The library changed while you were editing. Keep a copy of your draft and reload the library.");
            }

            await _local.SaveAsync(desired, cancellationToken).ConfigureAwait(false);
            return desired;
        }

        private async Task<FileStream> LockAsync(CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(_directory);
            var path = Path.Combine(_directory, "library.lock");
            for (var attempt = 0; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException exception) when (attempt < 80 && (exception.HResult & 0xFFFF) is 32 or 33)
                {
                    await Task.Delay(25, cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }
}
