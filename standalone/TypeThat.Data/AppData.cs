// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using TypeThat.Core;

namespace TypeThat.Data
{
    public sealed class AppData
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            AllowDuplicateProperties = false,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };

        private readonly string _settingsPath;
        private readonly TypeThatLogFile _log;
        private readonly Lock _settingsGate = new();
        private Settings _settings;

        private AppData(string root, Settings settings)
        {
            DataDirectory = Path.Combine(root, "Library");
            Store = new ActiveLibraryStore(DataDirectory);
            _settingsPath = Path.Combine(root, "settings.json");
            _settings = settings;
            _log = new TypeThatLogFile(Path.Combine(root, "Logs"), "TypeThat");
        }

        public event EventHandler? LibraryChanged;

        public ActiveLibraryStore Store { get; }

        public string DataDirectory { get; }

        public string LogDirectory => _log.Directory;

        public TextShortcut PickerShortcut => _settings.PickerShortcut;

        public WindowBehavior WindowBehavior => _settings.WindowBehavior;

        public static async Task<AppData> OpenAsync(string? dataDirectory = null)
        {
            if (dataDirectory is null)
            {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local))
                {
                    throw new DirectoryNotFoundException("Local application data is unavailable.");
                }

                dataDirectory = Path.Combine(local, "TypeThat");
            }

            var root = Path.GetFullPath(dataDirectory);
            Settings settings;
            try
            {
                await using var file = new FileStream(Path.Combine(root, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                settings = await JsonSerializer.DeserializeAsync<Settings>(file, Options).ConfigureAwait(false)
                    ?? throw new InvalidDataException("The settings file is empty.");
                settings.PickerShortcut.Validate();
            }
            catch (FileNotFoundException)
            {
                settings = Settings.Default;
            }
            catch (DirectoryNotFoundException)
            {
                settings = Settings.Default;
            }

            return new AppData(root, settings);
        }

        public void SavePickerShortcut(TextShortcut pickerShortcut)
        {
            ArgumentNullException.ThrowIfNull(pickerShortcut);
            pickerShortcut.Validate();
            lock (_settingsGate)
            {
                WriteSettings(_settings with { PickerShortcut = pickerShortcut });
            }
        }

        public void SaveWindowBehavior(WindowBehavior behavior)
        {
            lock (_settingsGate)
            {
                WriteSettings(_settings with { WindowBehavior = behavior });
            }
        }

        private void WriteSettings(Settings desired)
        {
            var root = Path.GetDirectoryName(_settingsPath)!;
            Directory.CreateDirectory(root);
            var temporary = Path.Combine(root, $".settings-{Guid.NewGuid():N}.tmp");
            var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (file)
                {
                    JsonSerializer.Serialize(file, desired, Options);
                    file.Flush(flushToDisk: true);
                }

                File.Move(temporary, _settingsPath, overwrite: true);
                _settings = desired;
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        public void NotifyLibraryChanged() => LibraryChanged?.Invoke(this, EventArgs.Empty);

        // Event codes only. Even a valid-looking single word can be a saved title.
        public void Log(string eventCode) => _log.Info(TypeThatLog.Event(SafeEvent(eventCode)));

        private static string SafeEvent(string eventCode) => eventCode switch
        {
            "app.start" or "app.exit" or "app.start.refused" or
            "library.load" or "library.save" or "library.import" or "library.import.skip" or "library.export" or
            "logs.export" or "logs.export.reveal" or "operation.failed" or "operation.refused" or
            "settings.done" or "settings.save" or "shortcut.register" or "shortcut.failed" or "shortcut.conflict" or
            "picker.open" or "picker.failed" or "picker.state.failed" or "picker.library.failed" or
            "typing.start" or "typing.finish" or "typing.stop" or "typing.pause" or "typing.part" or
            "typing.refused" or "typing.failed" => eventCode,
            _ => "event.redacted",
        };

        public int ExportLogs(string destination)
        {
            destination = Path.GetFullPath(destination);
            if (!string.Equals(Path.GetExtension(destination), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Choose a .zip file.", nameof(destination));
            }

            var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".logs-{Guid.NewGuid():N}.tmp");
            var count = 0;
            try
            {
                using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
                {
                    foreach (var file in new DirectoryInfo(LogDirectory).EnumerateFiles("TypeThat_*.log").OrderBy(file => file.Name))
                    {
                        if (file.LinkTarget is not null ||
                            !DateOnly.TryParseExact(file.Name, "'TypeThat_'yyyy-MM-dd'.log'", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                        {
                            continue;
                        }

                        var entry = archive.CreateEntry(FormattableString.Invariant($"Logs/TypeThat_{day:yyyy-MM-dd}.log"));
                        using var source = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var reader = new StreamReader(source);
                        using var writer = new StreamWriter(entry.Open());
                        WriteEvents(reader, writer);
                        count++;
                    }
                }

                if (count == 0)
                {
                    throw new InvalidDataException("No TypeThat logs are available to export.");
                }

                File.Move(temporary, destination, overwrite: true);
                return count;
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        // Reconstruct only timestamps and known event codes. Older diagnostics can include
        // paths in stack traces, even when the exception message itself was never logged.
        private static void WriteEvents(TextReader reader, TextWriter writer)
        {
            const string prefix = "    TypeThat ";
            while (reader.ReadLine() is { } header)
            {
                var end = header.IndexOf(']');
                if (end > 1 && header[0] == '[' &&
                    TimeOnly.TryParse(header.AsSpan(1, end - 1), CultureInfo.InvariantCulture, out var time) &&
                    reader.ReadLine() is { } message && message.StartsWith(prefix, StringComparison.Ordinal))
                {
                    writer.WriteLine(FormattableString.Invariant($"[{time:HH:mm:ss.fffffff}] TypeThat {SafeEvent(message[prefix.Length..])}"));
                }
            }
        }

        private sealed record Settings(TextShortcut PickerShortcut, WindowBehavior WindowBehavior = default)
        {
            // Accept the former master switch in older files without writing it back.
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWriting)]
            public bool Enabled { get; init; }

            internal static Settings Default { get; } = new(new TextShortcut(3, 0x54));
        }
    }
}
