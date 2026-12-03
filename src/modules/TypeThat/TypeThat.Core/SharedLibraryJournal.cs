// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    internal static class SharedLibraryJournal
    {
        internal const string DirectoryName = ".typethat-library-v1";

        private const int MaxPublications = 10_000;
        private const long MaxJournalBytes = 128 * 1024 * 1024;
        private const FileAttributes NeedsRecall = FileAttributes.Offline | (FileAttributes)0x00440000;

        internal sealed record Change(
            [property: JsonRequired] Guid Id,
            [property: JsonRequired] Guid ItemId,
            [property: JsonRequired] bool IsFolder,
            [property: JsonRequired] Guid[] Replaces,
            SavedText? Text,
            TextFolder? Folder,
            string? Digest = null,
            Guid? ConflictId = null);

        internal sealed record Publication(
            [property: JsonRequired] Guid Id,
            [property: JsonRequired] Guid[] Parents,
            [property: JsonRequired] Change[] Changes);

        internal sealed record Projection(
            TextLibrary Library, Guid[] Publications, Guid[] Tips, Dictionary<Guid, Publication> Metadata,
            Dictionary<Guid, Publication> Originals, Dictionary<Guid, Change> Payloads, HashSet<Guid> SplitPayloads,
            Dictionary<Guid, Change[]> Heads, HashSet<Guid> LiveIds, HashSet<Guid> AmbiguousTextIds, long Bytes);

        internal static async Task<Projection?> ReadAsync(string folder, Guid[] known, CancellationToken cancellationToken)
        {
            RequireAvailable(folder, directory: true);
            var path = Path.Combine(folder, DirectoryName);
            try
            {
                RequireAvailable(path, directory: true);
            }
            catch (FileNotFoundException) when (known.Length == 0)
            {
                return null;
            }
            catch (DirectoryNotFoundException) when (known.Length == 0)
            {
                return null;
            }

            var publications = new Dictionary<Guid, Publication>();
            var originals = new Dictionary<Guid, Publication>();
            var payloads = new Dictionary<Guid, Change>();
            var splitPayloads = new HashSet<Guid>();
            long totalBytes = 0;
            foreach (var file in Directory.EnumerateFiles(path, "*.json"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = Path.GetFileNameWithoutExtension(file);
                var suffix = name.Length >= 32 ? name[32..] : string.Empty;
                if (name.Length < 32 || !Guid.TryParseExact(name.AsSpan(0, 32), "N", out var id) || id == Guid.Empty ||
                    suffix is not ("" or ".shape" or ".payload"))
                {
                    throw new InvalidDataException("A shared library publication has an unexpected file name.");
                }

                RequireAvailable(file, directory: false);
                await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, useAsync: true);
                totalBytes += stream.Length;
                if (totalBytes > 2 * MaxJournalBytes)
                {
                    throw new InvalidDataException("The shared library history exceeds the supported size.");
                }

                if (suffix == ".payload")
                {
                    var payload = await JsonSerializer.DeserializeAsync<Change>(stream, TextLibraryJson.Options, cancellationToken).ConfigureAwait(false);
                    if (payload is null || payload.Id != id || !HasContent(payload) || !splitPayloads.Add(id))
                    {
                        throw new InvalidDataException("A shared library payload is invalid.");
                    }

                    AddPayload(payloads, payload);
                    continue;
                }

                var publication = await JsonSerializer.DeserializeAsync<Publication>(stream, TextLibraryJson.Options, cancellationToken).ConfigureAwait(false);
                if (publication is null || publication.Id != id || publication.Parents is null || publication.Changes is null)
                {
                    throw new InvalidDataException("A shared library publication is invalid.");
                }

                if (suffix.Length == 0)
                {
                    if (!originals.TryAdd(id, publication))
                    {
                        throw new InvalidDataException("The shared library contains duplicate publications.");
                    }

                    publication = Describe(publication, payloads);
                }

                if (publications.TryGetValue(id, out var existing))
                {
                    if (!SamePublication(existing, publication))
                    {
                        throw new InvalidDataException("A compacted copy does not match the shared publication.");
                    }
                }
                else
                {
                    publications.Add(id, publication);
                }
            }

            if (publications.Count == 0 && known.Length == 0 && payloads.Count == 0)
            {
                throw new IOException("The shared library folder exists but has no verified publications. Wait for its files or choose a separate empty folder.");
            }

            if (publications.Count == 0 || known.Any(id => !publications.ContainsKey(id)))
            {
                throw new IOException("Some shared library files are not available on this PC.");
            }

            if (publications.Count > MaxPublications)
            {
                throw new InvalidDataException("The shared library history exceeds the supported size.");
            }

            var dependencies = ValidateGraph(publications.ToDictionary(pair => pair.Key, pair => pair.Value.Parents));
            var ids = publications.Keys.Order().ToArray();
            return Project(ids, ids.Where(id => !dependencies.Contains(id)).ToArray(), publications, originals, payloads, splitPayloads, totalBytes);
        }

        internal static async Task<Projection> PublishAsync(string folder, Change[] changes, Projection? basis, Guid writer, CancellationToken cancellationToken)
        {
            if (basis?.Publications.Length >= MaxPublications)
            {
                throw new InvalidDataException("The shared library history exceeds the supported size.");
            }

            RequireAvailable(folder, directory: true);
            var path = Path.Combine(folder, DirectoryName);
            if (basis is null)
            {
                Directory.CreateDirectory(path);
            }

            RequireAvailable(path, directory: true);
            var id = Guid.NewGuid();
            var publication = new Publication(id, basis?.Tips ?? [], changes);
            var metadata = basis is null ? [] : new Dictionary<Guid, Publication>(basis.Metadata);
            var originals = basis is null ? [] : new Dictionary<Guid, Publication>(basis.Originals);
            var payloads = basis is null ? [] : new Dictionary<Guid, Change>(basis.Payloads);
            metadata.Add(id, Describe(publication, payloads));
            originals.Add(id, publication);
            var projection = Project(
                (basis?.Publications ?? []).Append(id).Order().ToArray(),
                [id],
                metadata,
                originals,
                payloads,
                basis?.SplitPayloads ?? [],
                basis?.Bytes ?? 0);
            var bytes = await PublishFileAsync(path, $"{id:N}.json", publication, writer, projection.Bytes, cancellationToken).ConfigureAwait(false);
            return projection with { Bytes = bytes };
        }

        internal static async Task CompactAsync(string folder, Projection projection, Guid writer, CancellationToken cancellationToken)
        {
            var path = Path.Combine(folder, DirectoryName);
            RequireAvailable(path, directory: true);

            foreach (var (id, original) in projection.Originals)
            {
                if (!original.Changes.Any(change => HasContent(change) && !projection.LiveIds.Contains(change.Id)))
                {
                    continue;
                }

                foreach (var payload in original.Changes.Where(change => projection.LiveIds.Contains(change.Id) && HasContent(change)))
                {
                    await PreserveAsync($"{payload.Id:N}.payload.json", payload).ConfigureAwait(false);
                }

                // A reordered provider may deliver this delete first; readers keep their verified copy until all required files arrive.
                await PreserveAsync($"{id:N}.shape.json", projection.Metadata[id]).ConfigureAwait(false);
                File.Delete(Path.Combine(path, $"{id:N}.json"));
            }

            var known = projection.Metadata.Values.SelectMany(publication => publication.Changes)
                .Where(change => change.Digest is not null).ToDictionary(change => change.Id);
            foreach (var id in projection.SplitPayloads.Where(id => !projection.LiveIds.Contains(id) && known.ContainsKey(id)))
            {
                File.Delete(Path.Combine(path, $"{id:N}.payload.json"));
            }

            async Task PreserveAsync<T>(string name, T expected)
            {
                var target = Path.Combine(path, name);
                if (!File.Exists(target))
                {
                    try
                    {
                        await PublishFileAsync(path, name, expected, writer, alreadyWritten: 0, cancellationToken).ConfigureAwait(false);
                    }
                    catch (IOException) when (File.Exists(target))
                    {
                        // Another PC may have made the same compacted copy; verify its contents below.
                    }
                }

                RequireAvailable(target, directory: false);
                await using var stream = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, useAsync: true);
                if (stream.Length > MaxJournalBytes)
                {
                    throw new InvalidDataException("A compacted shared library file exceeds the supported size.");
                }

                var observed = await JsonSerializer.DeserializeAsync<T>(stream, TextLibraryJson.Options, cancellationToken).ConfigureAwait(false);
                if (observed is null || Digest(observed) != Digest(expected))
                {
                    throw new InvalidDataException("A compacted copy does not match the shared publication.");
                }
            }
        }

        internal static bool HasObsoleteContent(Projection projection) =>
            projection.Originals.Values.Any(original => original.Changes.Any(change => HasContent(change) && !projection.LiveIds.Contains(change.Id))) ||
            projection.Metadata.Values.SelectMany(publication => publication.Changes)
                .Any(change => change.Digest is not null && projection.SplitPayloads.Contains(change.Id) && !projection.LiveIds.Contains(change.Id));

        private static async Task<long> PublishFileAsync<T>(string path, string name, T value, Guid writer, long alreadyWritten, CancellationToken cancellationToken)
        {
            var temporary = Path.Combine(path, $".{writer:N}-{Guid.NewGuid():N}.tmp");
            try
            {
                long bytes;
                await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
                {
                    await JsonSerializer.SerializeAsync(stream, value, TextLibraryJson.Options, cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    stream.Flush(flushToDisk: true);
                    bytes = alreadyWritten + stream.Length;
                    if (bytes > MaxJournalBytes)
                    {
                        throw new InvalidDataException("The shared library publication exceeds the supported size.");
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temporary, Path.Combine(path, name));
                return bytes;
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        internal static Change[] Diff(TextLibrary before, TextLibrary after, Projection? projection)
        {
            var changes = new List<Change>();
            DiffItems(
                before.Folders,
                after.Folders,
                item => item.Id,
                isFolder: true,
                (item, id, _, _) => item with { Id = id },
                (folder, id, replaces) => new Change(Guid.NewGuid(), id, true, replaces, null, folder));
            DiffItems(
                before.Texts.Select(WithoutShortcut),
                after.Texts.Select(WithoutShortcut),
                item => item.Id,
                isFolder: false,
                (item, id, previous, source) => item with
                {
                    Id = id,
                    Name = source?.Text is SavedText stored && previous?.Name == item.Name &&
                        item.Name == $"{stored.Name} (conflict copy)" ? stored.Name : item.Name,
                },
                (text, id, replaces) => new Change(Guid.NewGuid(), id, false, replaces, text, null));
            return changes.ToArray();

            void DiffItems<T>(
                IEnumerable<T> oldItems,
                IEnumerable<T> newItems,
                Func<T, Guid> getId,
                bool isFolder,
                Func<T, Guid, T?, Change?, T> normalize,
                Func<T?, Guid, Guid[], Change> create)
                where T : class
            {
                var oldById = oldItems.ToDictionary(getId);
                var newById = newItems.ToDictionary(getId);
                foreach (var id in oldById.Keys.Union(newById.Keys))
                {
                    oldById.TryGetValue(id, out var previous);
                    newById.TryGetValue(id, out var desired);
                    if (EqualityComparer<T>.Default.Equals(previous, desired))
                    {
                        continue;
                    }

                    var heads = projection?.Heads.GetValueOrDefault(id);
                    if (heads is not null && heads[0].IsFolder != isFolder)
                    {
                        throw new InvalidDataException("Two shared library items use the same identifier.");
                    }

                    var itemId = heads?[0].ItemId ?? id;
                    var change = create(desired is null ? null : normalize(desired, itemId, previous, heads?[0]), itemId, heads?.Select(head => head.Id).ToArray() ?? []);
                    changes.Add(!isFolder && id != itemId ? change with { ConflictId = id } : change);
                }
            }
        }

        internal static SavedText WithoutShortcut(SavedText text) => text with { Shortcut = null };

        private static Projection Project(
            Guid[] publications,
            Guid[] tips,
            Dictionary<Guid, Publication> metadata,
            Dictionary<Guid, Publication> originals,
            Dictionary<Guid, Change> payloads,
            HashSet<Guid> splitPayloads,
            long bytes)
        {
            var byId = new Dictionary<Guid, Change>();
            foreach (var change in metadata.Values.SelectMany(publication => publication.Changes))
            {
                if (change is null || change.Id == Guid.Empty || change.ItemId == Guid.Empty || change.Replaces is null ||
                    !byId.TryAdd(change.Id, change) || HasContent(change) || change.ConflictId == Guid.Empty ||
                    (change.Digest is null ? change.Replaces.Length == 0 : change.Digest.Length != 64 || !change.Digest.All(char.IsAsciiHexDigit)))
                {
                    throw new InvalidDataException("The shared library contains an invalid change.");
                }
            }

            foreach (var change in byId.Values)
            {
                foreach (var parentId in change.Replaces)
                {
                    if (!byId.TryGetValue(parentId, out var parent))
                    {
                        throw new IOException("A shared library change is waiting for another file.");
                    }

                    if (parent.ItemId != change.ItemId || parent.IsFolder != change.IsFolder)
                    {
                        throw new InvalidDataException("A shared library change refers to a different item.");
                    }
                }
            }

            var replaced = ValidateGraph(byId.ToDictionary(pair => pair.Key, pair => pair.Value.Replaces));
            var heads = new Dictionary<Guid, Change[]>();
            var liveIds = new HashSet<Guid>();
            var ambiguous = new HashSet<Guid>();
            var folders = new List<TextFolder>();
            var texts = new List<SavedText>();
            var folderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in byId.Values.Where(change => !replaced.Contains(change.Id)).GroupBy(change => change.ItemId).OrderBy(group => group.Key))
            {
                if (item.Select(change => change.IsFolder).Distinct().Count() != 1)
                {
                    throw new InvalidDataException("Two shared library items use the same identifier.");
                }

                var live = item.Where(change => change.Digest is not null)
                    .Select(change =>
                    {
                        if (!payloads.TryGetValue(change.Id, out var payload))
                        {
                            throw new IOException("A shared library change is waiting for its saved content.");
                        }

                        if (change.Digest != Digest(payload))
                        {
                            throw new InvalidDataException("A shared library payload does not match its change.");
                        }

                        liveIds.Add(change.Id);
                        return payload;
                    })
                    .GroupBy(change => (change.Text, change.Folder))
                    .Select(group => group.OrderBy(change => change.Id).ToArray())
                    .OrderBy(group => group[0].Id).ToArray();
                if (live.Length == 0)
                {
                    continue;
                }

                var editAndDelete = item.Any(change => change.Digest is null);
                for (var index = 0; index < live.Length; index++)
                {
                    var group = live[index];
                    var change = group[0];
                    var isConflict = change.ConflictId.HasValue || index != 0 || editAndDelete;
                    var id = change.ConflictId ?? (index == 0 && (!editAndDelete || change.IsFolder) ? item.Key : change.Id);
                    if (change.ConflictId.HasValue && heads.TryGetValue(id, out var sameBranch) && sameBranch[0].ItemId == item.Key)
                    {
                        ambiguous.Add(id);
                        id = change.Id;
                    }

                    if (!heads.TryAdd(id, group))
                    {
                        throw new InvalidDataException("Two shared library items use the same identifier.");
                    }

                    if (change.Folder is TextFolder folder)
                    {
                        folders.Add(folder with { Id = id, Name = UniqueFolderName(folder.Name, folderNames) });
                    }
                    else if (change.Text is SavedText text)
                    {
                        if ((id == item.Key && live.Length > 1) || (change.ConflictId.HasValue && change.ConflictId != id))
                        {
                            ambiguous.Add(id);
                        }

                        texts.Add(text with { Id = id, Name = isConflict ? $"{text.Name} (conflict copy)" : text.Name });
                    }
                }
            }

            var folderIds = folders.Select(folder => folder.Id).ToHashSet();
            var library = new TextLibrary
            {
                Folders = folders.ToArray(),
                Texts = texts.Select(text => text.FolderId is Guid id && !folderIds.Contains(id) ? text with { FolderId = null } : text).ToArray(),
            };
            library.Validate();
            return new(library, publications, tips, metadata, originals, payloads, splitPayloads, heads, liveIds, ambiguous, bytes);
        }

        private static Publication Describe(Publication publication, Dictionary<Guid, Change> payloads) =>
            publication with
            {
                Changes = publication.Changes.Select(change =>
                {
                    if (change is null || change.Id == Guid.Empty || change.ItemId == Guid.Empty || change.Replaces is null ||
                        change.Digest is not null || !IsValidPayload(change))
                    {
                        throw new InvalidDataException("The shared library contains an invalid change.");
                    }

                    if (!HasContent(change))
                    {
                        return change;
                    }

                    AddPayload(payloads, change);
                    return change with { Digest = Digest(change), Text = null, Folder = null };
                }).ToArray(),
            };

        private static void AddPayload(Dictionary<Guid, Change> payloads, Change change)
        {
            if (change.Digest is not null || change.Replaces is null || !IsValidPayload(change) ||
                (!payloads.TryAdd(change.Id, change) && Digest(payloads[change.Id]) != Digest(change)))
            {
                throw new InvalidDataException("The shared library contains conflicting payloads for a single change.");
            }
        }

        private static bool SamePublication(Publication left, Publication right) => Digest(left) == Digest(right);

        private static bool HasContent(Change change) => change.Text is not null || change.Folder is not null;

        private static string Digest<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, TextLibraryJson.Options)));

        private static bool TryReadStagingName(string path, out Guid writer)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            writer = Guid.Empty;
            return name.Length == 66 && name[0] == '.' && name[33] == '-' &&
                Guid.TryParseExact(name.AsSpan(1, 32), "N", out writer) &&
                Guid.TryParseExact(name.AsSpan(34), "N", out _);
        }

        internal static void RecoverStaging(string folder, Guid writer)
        {
            RequireAvailable(folder, directory: true);
            var path = Path.Combine(folder, DirectoryName);
            try
            {
                RequireAvailable(path, directory: true);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                // A failed initialization may never have created the library namespace.
                return;
            }

            // Only the device which owns this staging prefix can be known to have no write in progress.
            foreach (var staging in Directory.EnumerateFiles(path, "*.tmp"))
            {
                if (TryReadStagingName(staging, out var owner) && owner == writer)
                {
                    File.Delete(staging);
                }
            }
        }

        private static HashSet<Guid> ValidateGraph(Dictionary<Guid, Guid[]> graph)
        {
            var successors = new Dictionary<Guid, List<Guid>>();
            var incoming = new Dictionary<Guid, int>();
            foreach (var (id, parents) in graph)
            {
                if (parents.Length != parents.Distinct().Count())
                {
                    throw new InvalidDataException("The shared library contains duplicate dependencies.");
                }

                incoming.Add(id, parents.Length);
                foreach (var parent in parents)
                {
                    if (!graph.ContainsKey(parent))
                    {
                        throw new IOException("A shared library change is waiting for another file.");
                    }

                    if (!successors.TryGetValue(parent, out var children))
                    {
                        children = [];
                        successors.Add(parent, children);
                    }

                    children.Add(id);
                }
            }

            var queue = new Queue<Guid>(incoming.Where(pair => pair.Value == 0).Select(pair => pair.Key));
            var visited = 0;
            while (queue.TryDequeue(out var id))
            {
                visited++;
                if (successors.TryGetValue(id, out var children))
                {
                    foreach (var child in children)
                    {
                        if (--incoming[child] == 0)
                        {
                            queue.Enqueue(child);
                        }
                    }
                }
            }

            if (visited != graph.Count)
            {
                throw new InvalidDataException("The shared library contains circular dependencies.");
            }

            return successors.Keys.ToHashSet();
        }

        private static bool IsValidPayload(Change change)
        {
            if (change.IsFolder)
            {
                if (change.Text is not null)
                {
                    return false;
                }

                if (change.Folder is TextFolder folder)
                {
                    new TextLibrary { Folders = [folder] }.Validate();
                    return folder.Id == change.ItemId;
                }
            }
            else
            {
                if (change.Folder is not null)
                {
                    return false;
                }

                if (change.Text is SavedText text)
                {
                    new TextLibrary { Texts = [text with { FolderId = null }] }.Validate();
                    return text.Id == change.ItemId && text.Shortcut is null;
                }
            }

            return change.Replaces.Length != 0;
        }

        private static string UniqueFolderName(string name, HashSet<string> names)
        {
            var candidate = name;
            for (var copy = 2; !names.Add(candidate); copy++)
            {
                var suffix = $" ({copy})";
                var length = Math.Min(name.Length, TextFolder.MaxNameLength - suffix.Length);
                if (length < name.Length && char.IsHighSurrogate(name[length - 1]))
                {
                    length--;
                }

                candidate = name[..length].TrimEnd() + suffix;
            }

            return candidate;
        }

        private static void RequireAvailable(string path, bool directory)
        {
            var attributes = File.GetAttributes(path);
            FileSystemInfo entry = directory ? new DirectoryInfo(path) : new FileInfo(path);
            if ((attributes & NeedsRecall) != 0 || attributes.HasFlag(FileAttributes.Directory) != directory ||
                (attributes.HasFlag(FileAttributes.ReparsePoint) && entry.LinkTarget is not null))
            {
                throw new IOException("The shared library is not available locally on this PC.");
            }
        }
    }
}
