// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TypeThat.Core
{
    // Picker pins and recent use belong to this PC, like the picker shortcut, so they stay out of the library,
    // its backups and shared libraries.
    public sealed record PickerState
    {
        public const int RecentCount = 5;

        public const int NumberedCount = 9;

        private const int MaxPinned = 10_000;

        // Extra history keeps the recent list full when some recent texts are also pinned.
        private const int MaxRecent = 20;

        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, MaxDepth = 4 };

        [JsonRequired]
        public Guid[] Pinned { get; init; } = [];

        [JsonRequired]
        public Guid[] Recent { get; init; } = [];

        public bool IsPinned(Guid id) => Pinned.Contains(id);

        public PickerState Pin(Guid id) => IsPinned(id) ? this : this with { Pinned = [.. Pinned, id] };

        public PickerState Unpin(Guid id) => this with { Pinned = Pinned.Where(pinned => pinned != id).ToArray() };

        public PickerState RecordUse(Guid id) => this with { Recent = [id, .. Recent.Where(recent => recent != id).Take(MaxRecent - 1)] };

        // Drops texts that were deleted or belong to a library that is no longer selected.
        public PickerState Prune(IEnumerable<SavedText> texts)
        {
            var ids = texts.Select(text => text.Id).ToHashSet();
            return this with { Pinned = Pinned.Where(ids.Contains).ToArray(), Recent = Recent.Where(ids.Contains).ToArray() };
        }

        // Pinned texts first in the order they were pinned, then recently used texts, then the rest in library order.
        public IEnumerable<SavedText> Arrange(IEnumerable<SavedText> texts)
        {
            var list = texts.ToArray();
            var byId = list.ToDictionary(text => text.Id);
            var pinned = Pinned.Distinct().Where(byId.ContainsKey).Select(id => byId[id]).ToArray();
            var recent = Recent.Distinct().Where(id => byId.ContainsKey(id) && !IsPinned(id)).Take(RecentCount).Select(id => byId[id]).ToArray();
            var listed = pinned.Concat(recent).Select(text => text.Id).ToHashSet();
            return [.. pinned, .. recent, .. list.Where(text => !listed.Contains(text.Id))];
        }

        public static PickerState Load(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var state = JsonSerializer.Deserialize<PickerState>(stream, Options);
                return state is null || state.Pinned is null || state.Recent is null
                    ? new PickerState()
                    : state with { Pinned = state.Pinned.Distinct().Take(MaxPinned).ToArray(), Recent = state.Recent.Distinct().Take(MaxRecent).ToArray() };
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
                    JsonSerializer.Serialize(stream, this with { Pinned = Pinned.Take(MaxPinned).ToArray() }, Options);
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
