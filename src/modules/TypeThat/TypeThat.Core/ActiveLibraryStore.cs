// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    public sealed class ActiveLibraryStore
    {
        private readonly string _directory;
        private readonly string _statePath;
        private readonly string _stagingPath;
        private readonly LibraryStore _local;

        private sealed record Connection(
            [property: JsonRequired] Guid Selection,
            [property: JsonRequired] string Folder,
            [property: JsonRequired] bool Active,
            [property: JsonRequired] Guid[] Publications,
            [property: JsonRequired] TextLibrary LastVerified);

        public sealed record Snapshot(TextLibrary Library, string? Folder, bool IsShared, string? UnavailableReason)
        {
            public bool CanWrite => UnavailableReason is null;

            public string? CleanupReason { get; init; }

            public bool IsSameSelection(Snapshot other) => other is not null && Selection == other.Selection;

            internal Guid Selection { get; init; }

            internal Guid[] Publications { get; init; } = [];
        }

        public sealed record Candidate(string Folder, bool HasLibrary)
        {
            internal Guid[] Publications { get; init; } = [];
        }

        public sealed record PlaybackLibrary(TextLibrary Library, bool IsShared)
        {
            public bool IsSameSelection(PlaybackLibrary? other) => other is not null && Selection == other.Selection;

            internal Guid Selection { get; init; }
        }

        public ActiveLibraryStore(string dataDirectory)
        {
            _directory = Path.GetFullPath(dataDirectory);
            _statePath = Path.Combine(_directory, "connected-library.json");
            _stagingPath = Path.Combine(_directory, "shared-library-staging.path");
            _local = new LibraryStore(Path.Combine(_directory, "library.json"));
        }

        public async Task<Snapshot> ReadAsync(CancellationToken cancellationToken = default)
        {
            await using var lease = await LockAsync(cancellationToken).ConfigureAwait(false);
            var cleanup = await TryRecoverStagingAsync(cancellationToken).ConfigureAwait(false);
            var (snapshot, _) = await RefreshAsync(await ReadStateAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
            return cleanup is null ? snapshot : snapshot with { CleanupReason = cleanup };
        }

        public async Task<PlaybackLibrary> ReadForPlaybackAsync(CancellationToken cancellationToken = default)
        {
            // Launching a picker or using a hotkey must not wait on I/O from the provider folder.
            var state = await ReadStateAsync(cancellationToken).ConfigureAwait(false);
            return state?.Active == true
                ? new PlaybackLibrary(state.LastVerified, true) { Selection = state.Selection }
                : new PlaybackLibrary(await _local.LoadAsync(cancellationToken).ConfigureAwait(false), false) { Selection = state?.Selection ?? Guid.Empty };
        }

        public async Task<Candidate> InspectAsync(string folder, CancellationToken cancellationToken = default)
        {
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            if (IsInside(folder, _directory) || IsInside(_directory, folder) ||
                folder.Split(Path.DirectorySeparatorChar).Contains(SharedLibraryJournal.DirectoryName, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Choose a folder outside TypeThat's local data and shared library files.", nameof(folder));
            }

            var projection = await SharedLibraryJournal.ReadAsync(folder, [], cancellationToken).ConfigureAwait(false);
            if (projection is null && Directory.EnumerateFileSystemEntries(folder).Any())
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.CheckSharedFolder);
            }

            return new Candidate(folder, projection is not null) { Publications = projection?.Publications ?? [] };
        }

        public async Task<Snapshot> ConnectAsync(Snapshot expected, Candidate candidate, CancellationToken cancellationToken = default)
        {
            await using var lease = await LockAsync(cancellationToken).ConfigureAwait(false);
            var state = await ReadStateAsync(cancellationToken).ConfigureAwait(false);
            RequireSelection(expected, state);
            if (state is not null && string.Equals(state.Folder, candidate.Folder, StringComparison.OrdinalIgnoreCase))
            {
                return await ActivateAsync(state, shared: true, cancellationToken).ConfigureAwait(false);
            }

            var observed = await InspectAsync(candidate.Folder, cancellationToken).ConfigureAwait(false);
            var projection = await SharedLibraryJournal.ReadAsync(observed.Folder, observed.Publications, cancellationToken).ConfigureAwait(false);
            if (!candidate.Publications.SequenceEqual(projection?.Publications ?? []))
            {
                throw new InvalidOperationException("The selected shared library changed after review. Review it again before connecting.");
            }

            var original = await _local.LoadAsync(cancellationToken).ConfigureAwait(false);

            // Treat the initial local library as a separate branch, never as an update to a remote text.
            var initial = SharedLibraryJournal.Diff(new TextLibrary(), original, projection: null);
            var published = projection is null || initial.Length != 0;
            if (published)
            {
                var writer = await BeginStagingAsync(observed.Folder, cancellationToken).ConfigureAwait(false);
                projection = await SharedLibraryJournal.PublishAsync(observed.Folder, initial, projection, writer, cancellationToken).ConfigureAwait(false);
                cancellationToken = CancellationToken.None;
            }

            projection = projection ?? throw new InvalidOperationException("The selected shared library is unavailable.");
            var next = new Connection(Guid.NewGuid(), observed.Folder, true, projection.Publications, WithShortcuts(projection, original));
            try
            {
                await WriteStateAsync(next, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (published && exception is IOException or UnauthorizedAccessException)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.SharedConnectionIncomplete, exception);
            }

            return await FinishVerifiedAsync(next, projection, cancellationToken).ConfigureAwait(false);
        }

        public async Task<Snapshot> ActivateAsync(Snapshot expected, bool shared, CancellationToken cancellationToken = default)
        {
            await using var lease = await LockAsync(cancellationToken).ConfigureAwait(false);
            var state = await ReadStateAsync(cancellationToken).ConfigureAwait(false);
            RequireSelection(expected, state);
            if (state is null)
            {
                if (shared)
                {
                    throw new InvalidOperationException("No shared library folder is connected.");
                }

                return CreateSnapshot(null, await _local.LoadAsync(cancellationToken).ConfigureAwait(false), error: null);
            }

            return await ActivateAsync(state, shared, cancellationToken).ConfigureAwait(false);
        }

        public async Task<Snapshot> SaveAsync(Snapshot basis, TextLibrary desired, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(desired);
            desired.Validate();
            await using var lease = await LockAsync(cancellationToken).ConfigureAwait(false);
            var state = await ReadStateAsync(cancellationToken).ConfigureAwait(false);
            RequireSelection(basis, state);
            var (current, projection) = await RefreshAsync(state, cancellationToken).ConfigureAwait(false);
            if (!current.CanWrite)
            {
                throw new IOException("The shared library cannot be changed while it is unavailable.", new IOException(current.UnavailableReason));
            }

            if (!SameContent(basis.Library, current.Library) || !basis.Publications.SequenceEqual(current.Publications))
            {
                throw new InvalidOperationException("The library changed while you were editing. Keep a copy of your draft and reload the library.");
            }

            if (!current.IsShared)
            {
                await _local.SaveAsync(desired, cancellationToken).ConfigureAwait(false);
                return current with { Library = desired };
            }

            if (state is null || projection is null)
            {
                throw new InvalidOperationException("The shared library is not available for editing.");
            }

            var changes = SharedLibraryJournal.Diff(current.Library, desired, projection);
            if (changes.Length != 0)
            {
                var writer = await BeginStagingAsync(state.Folder, cancellationToken).ConfigureAwait(false);
                projection = await SharedLibraryJournal.PublishAsync(state.Folder, changes, projection, writer, cancellationToken).ConfigureAwait(false);
                cancellationToken = CancellationToken.None;
            }

            var updated = state with { Publications = projection.Publications, LastVerified = WithShortcuts(projection, desired) };
            try
            {
                await WriteStateAsync(updated, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (changes.Length != 0 && exception is IOException or UnauthorizedAccessException)
            {
                throw new TypeThatProblemException(TypeThatProblemException.Kind.SharedSaveIncomplete, exception);
            }

            return await FinishVerifiedAsync(updated, projection, cancellationToken).ConfigureAwait(false);
        }

        private async Task<Snapshot> ActivateAsync(Connection state, bool shared, CancellationToken cancellationToken)
        {
            var selected = state.Active == shared ? state : state with { Active = shared, Selection = Guid.NewGuid() };
            var (snapshot, _) = await RefreshAsync(selected, cancellationToken).ConfigureAwait(false);
            if (selected != state)
            {
                var persisted = await ReadStateAsync(cancellationToken).ConfigureAwait(false);
                if (persisted?.Selection != selected.Selection)
                {
                    await WriteStateAsync(selected, cancellationToken).ConfigureAwait(false);
                }
            }

            return snapshot;
        }

        private async Task<(Snapshot Snapshot, SharedLibraryJournal.Projection? Projection)> RefreshAsync(Connection? state, CancellationToken cancellationToken)
        {
            if (state?.Active != true)
            {
                return (CreateSnapshot(state, await _local.LoadAsync(cancellationToken).ConfigureAwait(false), error: null), null);
            }

            SharedLibraryJournal.Projection projection;
            try
            {
                projection = await SharedLibraryJournal.ReadAsync(state.Folder, state.Publications, cancellationToken).ConfigureAwait(false)
                    ?? throw new IOException("The previously connected library folder is missing.");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException)
            {
                return (CreateSnapshot(state, state.LastVerified, exception.Message), null);
            }

            if (state.Publications.SequenceEqual(projection.Publications))
            {
                return (await FinishVerifiedAsync(state, projection, cancellationToken).ConfigureAwait(false), projection);
            }

            var refreshed = state with { Publications = projection.Publications, LastVerified = WithShortcuts(projection, state.LastVerified) };
            await WriteStateAsync(refreshed, cancellationToken).ConfigureAwait(false);
            return (await FinishVerifiedAsync(refreshed, projection, cancellationToken).ConfigureAwait(false), projection);
        }

        private async Task<Snapshot> FinishVerifiedAsync(Connection state, SharedLibraryJournal.Projection projection, CancellationToken cancellationToken)
        {
            var snapshot = CreateSnapshot(state, state.LastVerified, error: null);
            if (await TryRecoverStagingAsync(cancellationToken).ConfigureAwait(false) is string failure)
            {
                return snapshot with { CleanupReason = failure };
            }

            if (!SharedLibraryJournal.HasObsoleteContent(projection))
            {
                return snapshot;
            }

            try
            {
                var writer = await BeginStagingAsync(state.Folder, cancellationToken).ConfigureAwait(false);
                await SharedLibraryJournal.CompactAsync(state.Folder, projection, writer, cancellationToken).ConfigureAwait(false);
                File.Delete(_stagingPath);
                return snapshot;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException)
            {
                return snapshot with { CleanupReason = exception.Message };
            }
        }

        private async Task<Guid> BeginStagingAsync(string folder, CancellationToken cancellationToken)
        {
            if (await TryRecoverStagingAsync(cancellationToken).ConfigureAwait(false) is string failure)
            {
                throw new IOException("An interrupted shared library write must be cleaned up on this PC before publishing more files.", new IOException(failure));
            }

            var writer = await GetWriterAsync(cancellationToken).ConfigureAwait(false);
            var temporary = Path.Combine(_directory, $".shared-library-staging.{Guid.NewGuid():N}.tmp");
            try
            {
                await WriteTextDurablyAsync(temporary, folder, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, _stagingPath);
                return writer;
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        private async Task<string?> TryRecoverStagingAsync(CancellationToken cancellationToken)
        {
            try
            {
                string folder;
                try
                {
                    folder = await File.ReadAllTextAsync(_stagingPath, cancellationToken).ConfigureAwait(false);
                }
                catch (FileNotFoundException)
                {
                    return null;
                }

                if (!Path.IsPathFullyQualified(folder))
                {
                    throw new InvalidDataException("This PC's interrupted shared library write information is invalid.");
                }

                var writer = await GetWriterAsync(cancellationToken).ConfigureAwait(false);
                SharedLibraryJournal.RecoverStaging(folder, writer);
                File.Delete(_stagingPath);
                return null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return exception.Message;
            }
        }

        private async Task<Guid> GetWriterAsync(CancellationToken cancellationToken)
        {
            var path = Path.Combine(_directory, "journal-writer.id");
            string value;
            try
            {
                value = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            }
            catch (FileNotFoundException)
            {
                var writer = Guid.NewGuid();
                var temporary = Path.Combine(_directory, $".journal-writer.{writer:N}.tmp");
                try
                {
                    await WriteTextDurablyAsync(temporary, writer.ToString("N"), cancellationToken).ConfigureAwait(false);
                    File.Move(temporary, path);
                    return writer;
                }
                finally
                {
                    File.Delete(temporary);
                }
            }

            if (!Guid.TryParseExact(value, "N", out var id) || id == Guid.Empty)
            {
                throw new InvalidDataException("This PC's shared library writer information is invalid.");
            }

            return id;
        }

        private static async Task WriteTextDurablyAsync(string path, string value, CancellationToken cancellationToken)
        {
            await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true);
            await stream.WriteAsync(Encoding.UTF8.GetBytes(value), cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            stream.Flush(flushToDisk: true);
        }

        private async Task<Connection?> ReadStateAsync(CancellationToken cancellationToken)
        {
            FileStream stream;
            try
            {
                stream = new FileStream(_statePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, useAsync: true);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }

            await using (stream.ConfigureAwait(false))
            {
                var state = await JsonSerializer.DeserializeAsync<Connection>(stream, TextLibraryJson.Options, cancellationToken).ConfigureAwait(false);
                if (state is null || state.Selection == Guid.Empty || !Path.IsPathFullyQualified(state.Folder ?? string.Empty) ||
                    state.Publications is null || state.Publications.Length == 0 || state.LastVerified is null)
                {
                    throw new InvalidDataException("This PC's connected library information is invalid.");
                }

                return state with { LastVerified = TextLibraryJson.Validate(state.LastVerified) };
            }
        }

        private async Task WriteStateAsync(Connection state, CancellationToken cancellationToken)
        {
            var temporary = Path.Combine(_directory, $".connected-library.{Guid.NewGuid():N}.tmp");
            try
            {
                await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
                {
                    var saved = state with { LastVerified = state.LastVerified with { Version = state.LastVerified.RequiredVersion } };
                    await JsonSerializer.SerializeAsync(stream, saved, TextLibraryJson.Options, cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    stream.Flush(flushToDisk: true);
                }

                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temporary, _statePath, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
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

        private static bool IsInside(string path, string parent)
        {
            var relative = Path.GetRelativePath(parent, path);
            return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
        }

        private static void RequireSelection(Snapshot expected, Connection? state)
        {
            ArgumentNullException.ThrowIfNull(expected);
            if (expected.Selection != (state?.Selection ?? Guid.Empty))
            {
                throw new InvalidOperationException("The active library changed. Reopen TypeThat Settings before continuing.");
            }
        }

        private static Snapshot CreateSnapshot(Connection? state, TextLibrary library, string? error) =>
            new(library, state?.Folder, state?.Active == true, error)
            {
                Selection = state?.Selection ?? Guid.Empty,
                Publications = state?.Active == true ? state.Publications : [],
            };

        private static bool SameContent(TextLibrary left, TextLibrary right) =>
            left.Texts.SequenceEqual(right.Texts) && left.Folders.SequenceEqual(right.Folders);

        private static TextLibrary WithShortcuts(SharedLibraryJournal.Projection projection, TextLibrary local)
        {
            var shortcuts = local.Texts.Where(text => text.Shortcut is not null).ToDictionary(text => text.Id, text => text.Shortcut);
            return projection.Library with
            {
                Texts = projection.Library.Texts.Select(text => text with
                {
                    Shortcut = projection.AmbiguousTextIds.Contains(text.Id) ? null : shortcuts.GetValueOrDefault(text.Id),
                }).ToArray(),
            };
        }
    }
}
