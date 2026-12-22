// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    // Picker pins and recent use belong to this PC, like the picker shortcut, so they stay out of the library and its
    // backups.
    public sealed record PickerState
    {
        public const int RecentCount = 5;

        public const int NumberedCount = 9;

        private const int MaxPinned = 10_000;

        private const int MaxExpanded = TextLibraryBundle.MaxFolderCount;

        // Extra history keeps the recent list full when some recent texts are also pinned.
        private const int MaxRecent = 20;

        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, MaxDepth = 4 };

        [JsonRequired]
        public Guid[] Pinned { get; init; } = [];

        [JsonRequired]
        public Guid[] Recent { get; init; } = [];

        // Folders the picker shows open. Absent in files written before the picker had folders.
        public Guid[] Expanded { get; init; } = [];

        public bool IsPinned(Guid id) => Pinned.Contains(id);

        public bool IsExpanded(Guid folderId) => Expanded.Contains(folderId);

        public PickerState Pin(Guid id) => IsPinned(id) ? this : this with { Pinned = [.. Pinned, id] };

        public PickerState Unpin(Guid id) => this with { Pinned = Pinned.Where(pinned => pinned != id).ToArray() };

        public PickerState RecordUse(Guid id) => this with { Recent = [id, .. Recent.Where(recent => recent != id).Take(MaxRecent - 1)] };

        public PickerState SetExpanded(Guid folderId, bool expanded) => expanded == IsExpanded(folderId)
            ? this
            : this with { Expanded = expanded ? [.. Expanded, folderId] : Expanded.Where(id => id != folderId).ToArray() };

        // Drops texts that were deleted or belong to a library that is no longer selected, and folders that are gone.
        public PickerState Prune(IEnumerable<SavedText> texts, IEnumerable<TextFolder> folders)
        {
            var ids = texts.Select(text => text.Id).ToHashSet();
            var folderIds = folders.Select(folder => folder.Id).ToHashSet();
            return this with
            {
                Pinned = Pinned.Where(ids.Contains).ToArray(),
                Recent = Recent.Where(ids.Contains).ToArray(),
                Expanded = Expanded.Where(folderIds.Contains).ToArray(),
            };
        }

        // Pinned texts in the order they were pinned, then up to RecentCount recently used texts.
        public SavedText[] Favorites(IEnumerable<SavedText> texts)
        {
            var byId = texts.ToDictionary(text => text.Id);
            var pinned = Pinned.Distinct().Where(byId.ContainsKey).Select(id => byId[id]);
            var recent = Recent.Distinct().Where(id => byId.ContainsKey(id) && !IsPinned(id)).Take(RecentCount).Select(id => byId[id]);
            return [.. pinned, .. recent];
        }

        // Pinned texts first in the order they were pinned, then recently used texts, then the rest in library order.
        public IEnumerable<SavedText> Arrange(IEnumerable<SavedText> texts)
        {
            var list = texts.ToArray();
            var favorites = Favorites(list);
            var listed = favorites.Select(text => text.Id).ToHashSet();
            return [.. favorites, .. list.Where(text => !listed.Contains(text.Id))];
        }

        public static PickerState Load(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var state = JsonSerializer.Deserialize<PickerState>(stream, Options);
                return state is null || state.Pinned is null || state.Recent is null
                    ? new PickerState()
                    : state with
                    {
                        Pinned = state.Pinned.Distinct().Take(MaxPinned).ToArray(),
                        Recent = state.Recent.Distinct().Take(MaxRecent).ToArray(),
                        Expanded = state.Expanded?.Distinct().Take(MaxExpanded).ToArray() ?? [],
                    };
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                // A missing or damaged file only loses picker order; the saved texts are unaffected.
                return new PickerState();
            }
        }

        public void Save(string path)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            Directory.CreateDirectory(directory);
            var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
            try
            {
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, this with { Pinned = Pinned.Take(MaxPinned).ToArray(), Expanded = Expanded.Take(MaxExpanded).ToArray() }, Options);
                    stream.Flush(flushToDisk: true);
                }

                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
