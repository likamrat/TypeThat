// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TypeThat.Core;
using TypeThat.Data;

namespace TypeThat.Data.Tests
{
    [TestClass]
    public sealed class SavedDataTests
    {
        private const string Title = "SyntheticTitleCanary";
        private const string Body = "SyntheticBodyCanary";
        private const string FileName = "SyntheticFileCanary.txt";
        private const string Preferences = """
            {"Pinned":["00000000-0000-0000-0000-000000000002"],
             "Recent":["00000000-0000-0000-0000-000000000001"],
             "Expanded":["00000000-0000-0000-0000-000000000004"]}
            """;
        private const string RawLibrary = """
            {"Version":4,"Texts":[
              {"Id":"00000000-0000-0000-0000-000000000002","Name":"SyntheticTitleCanary",
               "Text":"SyntheticBodyCanary\r\n\t\uD83D\uDC4B","WordsPerMinute":212,"StartDelayMilliseconds":650,
               "NaturalPauses":false,"KeyDriven":true,"Shortcut":{"Modifiers":3,"Key":49},
               "SourceFileName":"SyntheticFileCanary.txt","TitleColor":"#fF0033","FolderId":"00000000-0000-0000-0000-000000000004"},
              {"Id":"00000000-0000-0000-0000-000000000001","Name":"Unfiled","Text":"Second"}],
             "Folders":[{"Id":"00000000-0000-0000-0000-000000000004","Name":"Z","TitleColor":"#123AbC"},
                        {"Id":"00000000-0000-0000-0000-000000000003","Name":"Empty"}]}
            """;

        private string _root = null!;
        private string _source = null!;
        private string _app = null!;

        [TestInitialize]
        public void Initialize()
        {
            _root = Directory.CreateTempSubdirectory("SyntheticPathCanary-").FullName;
            _app = Path.Combine(_root, "app");
        }

        private void CreateSourceLibrary(string library = RawLibrary, string preferences = Preferences)
        {
            _source = Directory.CreateDirectory(Path.Combine(_root, "source")).FullName;
            File.WriteAllText(Path.Combine(_source, "library.json"), library);
            File.WriteAllText(Path.Combine(_source, "picker.json"), preferences);
            File.WriteAllText(Path.Combine(_source, "settings.json"), "unrelated legacy settings");
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_root, recursive: true);

        [TestMethod]
        public async Task ExplicitCopyAndRecoveryPreserveBytesAndLeaveOriginalsAlone()
        {
            CreateSourceLibrary();
            var app = await AppData.OpenAsync(_app);
            Assert.IsFalse(Directory.Exists(_app));
            Assert.IsEmpty((await app.Store.ReadForPlaybackAsync()).Texts);
            await LibrarySnapshot.CopyAsync(_source, app.DataDirectory, includePicker: true);
            AssertSnapshot(app.DataDirectory);
            var library = await app.Store.ReadAsync();
            var picker = PickerState.Load(Path.Combine(app.DataDirectory, "picker.json"));
            Assert.AreEqual(library.Texts[0].Id, picker.Pinned.Single());
            Assert.AreEqual(library.Texts[1].Id, picker.Recent.Single());
            Assert.AreEqual(library.Folders[0].Id, picker.Expanded.Single());
            Assert.AreEqual(Title, library.Texts[0].Name);
            Assert.AreEqual(Body + "\r\n\t\U0001F44B", library.Texts[0].Text);
            Assert.AreEqual(FileName, library.Texts[0].SourceFileName);

            var backup = Path.Combine(_root, "backup");
            await LibrarySnapshot.CopyAsync(app.DataDirectory, backup, includePicker: true);
            var damaged = Path.Combine(app.DataDirectory, "library.json");
            File.WriteAllText(damaged, "{");
            await Assert.ThrowsAsync<JsonException>(() => app.Store.SaveAsync(library, new TextLibrary()));
            await Assert.ThrowsAsync<IOException>(() => LibrarySnapshot.CopyAsync(backup, app.DataDirectory));
            Assert.AreEqual("{", File.ReadAllText(damaged));

            var recovered = await AppData.OpenAsync(Path.Combine(_root, "recovered"));
            await LibrarySnapshot.CopyAsync(backup, recovered.DataDirectory, includePicker: true);
            AssertSnapshot(recovered.DataDirectory);
            var basis = await recovered.Store.ReadAsync();
            await recovered.Store.SaveAsync(basis, basis);
            var saved = await recovered.Store.ReadForPlaybackAsync();
            CollectionAssert.AreEqual(library.Texts, saved.Texts);
            CollectionAssert.AreEqual(library.Folders, saved.Folders);
            Assert.AreEqual(3, Directory.GetFileSystemEntries(_source).Length);
            Assert.AreEqual(RawLibrary, File.ReadAllText(Path.Combine(_source, "library.json")));
            Assert.AreEqual(Preferences, File.ReadAllText(Path.Combine(_source, "picker.json")));
            Assert.AreEqual("unrelated legacy settings", File.ReadAllText(Path.Combine(_source, "settings.json")));
            AssertSnapshot(backup);
        }

        [TestMethod]
        [DataRow(1)]
        [DataRow(2)]
        [DataRow(3)]
        public async Task OlderFormatsUpgradeOnlyOnStandaloneSave(int version)
        {
            var imported = version == 1 ? "" : ",\"SourceFileName\":\"file.txt\"";
            var raw = $$$"""{"Version":{{{version}}},"Texts":[{"Id":"00000000-0000-0000-0000-000000000001","Name":"A","Text":"B"{{{imported}}}}]}""";
            CreateSourceLibrary(library: raw);
            var original = Path.Combine(_source, "library.json");
            var app = await AppData.OpenAsync(_app);
            await LibrarySnapshot.CopyAsync(_source, app.DataDirectory);
            var local = Path.Combine(app.DataDirectory, "library.json");
            var library = await app.Store.ReadAsync();
            Assert.AreEqual(raw, File.ReadAllText(local));
            Assert.AreEqual(version == 1 ? null : "file.txt", library.Texts.Single().SourceFileName);
            Assert.IsFalse(File.Exists(Path.Combine(app.DataDirectory, "picker.json")));
            await app.Store.SaveAsync(library, library);
            using var saved = JsonDocument.Parse(File.ReadAllBytes(local));
            Assert.AreEqual(3, saved.RootElement.GetProperty("Version").GetInt32());
            Assert.AreEqual(raw, File.ReadAllText(original));
        }

        [TestMethod]
        public async Task InvalidOrMissingInputsAndCancellationNeverPublishAPartialCopy()
        {
            CreateSourceLibrary();
            var target = Path.Combine(_root, "target");
            var library = Path.Combine(_source, "library.json");
            var picker = Path.Combine(_source, "picker.json");
            await Assert.ThrowsAsync<IOException>(() => LibrarySnapshot.CopyAsync(_source, Path.Combine(_source, "nested")));
            await Assert.ThrowsAsync<OperationCanceledException>(() => LibrarySnapshot.CopyAsync(_source, target, true, new CancellationToken(true)));
            File.Delete(picker);
            await Assert.ThrowsAsync<FileNotFoundException>(() => LibrarySnapshot.CopyAsync(_source, target, true));
            File.WriteAllText(picker, """{"Pinned":[],"Recent":null}""");
            await Assert.ThrowsAsync<InvalidDataException>(() => LibrarySnapshot.CopyAsync(_source, target, true));
            File.WriteAllText(library, """{"Version":4,"Texts":[],"Texts":[]}""");
            await Assert.ThrowsAsync<JsonException>(() => LibrarySnapshot.CopyAsync(_source, target));
            File.WriteAllText(library, """{"Version":5,"Texts":[]}""");
            await Assert.ThrowsAsync<InvalidDataException>(() => LibrarySnapshot.CopyAsync(_source, target));
            File.Delete(library);
            await Assert.ThrowsAsync<FileNotFoundException>(() => LibrarySnapshot.CopyAsync(_source, target));
            Assert.AreEqual(1, Directory.GetFileSystemEntries(_root).Length);
            Assert.IsFalse(Directory.Exists(Path.Combine(_source, "nested")));
        }

        [TestMethod]
        public async Task SelectedFolderCopiesLegacyPreferencesOrSucceedsWithoutThem()
        {
            CreateSourceLibrary(preferences: """{"Pinned":["00000000-0000-0000-0000-000000000002"],"Recent":[]}""");
            var app = await AppData.OpenAsync(_app);
            app.Log("app.start");
            var picker = Path.Combine(_source, "picker.json");
            await LibrarySnapshot.CopySelectedFolderAsync(_source, app.DataDirectory);
            AssertSnapshot(app.DataDirectory);
            var state = PickerState.Load(Path.Combine(app.DataDirectory, "picker.json"));
            Assert.AreEqual((await app.Store.ReadAsync()).Texts.First().Id, state.Pinned.Single());
            Assert.IsEmpty(state.Expanded);

            File.Delete(picker);
            var other = await AppData.OpenAsync(Path.Combine(_root, "other"));
            await LibrarySnapshot.CopySelectedFolderAsync(_source, other.DataDirectory);
            Assert.AreEqual("library.json", Path.GetFileName(Directory.GetFileSystemEntries(other.DataDirectory).Single()));
            Assert.AreEqual(RawLibrary, File.ReadAllText(Path.Combine(other.DataDirectory, "library.json")));
        }

        [TestMethod]
        public async Task SelectedFolderDoesNotSilentlyDropInvalidOrUnreadablePreferences()
        {
            CreateSourceLibrary();
            var app = await AppData.OpenAsync(_app);
            var picker = Path.Combine(_source, "picker.json");
            using (File.Open(picker, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                await Assert.ThrowsAsync<IOException>(() => LibrarySnapshot.CopySelectedFolderAsync(_source, app.DataDirectory));
            }

            File.Delete(picker);
            Directory.CreateDirectory(picker);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => LibrarySnapshot.CopySelectedFolderAsync(_source, app.DataDirectory));
            Directory.Delete(picker);
            File.WriteAllText(picker, """{"Pinned":[],"Recent":[],"Recent":[]}""");
            await Assert.ThrowsAsync<JsonException>(() => LibrarySnapshot.CopySelectedFolderAsync(_source, app.DataDirectory));
            Assert.IsFalse(Directory.Exists(app.DataDirectory));
            File.WriteAllText(picker, Preferences);
            await LibrarySnapshot.CopySelectedFolderAsync(_source, app.DataDirectory);
            AssertSnapshot(app.DataDirectory);
        }

        [TestMethod]
        public async Task ConcurrentCopiesPublishOneCompleteSnapshotAndCleanUpTheOther()
        {
            CreateSourceLibrary();
            var target = Path.Combine(_root, "target");
            var copies = Task.WhenAll(
                LibrarySnapshot.CopyAsync(_source, target, true),
                LibrarySnapshot.CopyAsync(_source, target, true));
            await Assert.ThrowsAsync<IOException>(() => copies);
            Assert.AreEqual(1, copies.Exception!.InnerExceptions.Count);
            AssertSnapshot(target);
            Assert.AreEqual(2, Directory.GetFileSystemEntries(_root).Length);
        }

        [TestMethod]
        public async Task ExportMergesWithoutPreferencesOrOverwritesAndRejectsRawLibraries()
        {
            CreateSourceLibrary();
            var app = await AppData.OpenAsync(_app);
            await LibrarySnapshot.CopyAsync(_source, app.DataDirectory, true);
            var library = await app.Store.ReadAsync();
            var export = Path.Combine(_root, "backup.typethat");
            await TextLibraryBundle.ExportAsync(export, library);
            await Assert.ThrowsAsync<IOException>(() => TextLibraryBundle.ExportAsync(export, new TextLibrary()));
            await using var raw = File.OpenRead(Path.Combine(app.DataDirectory, "library.json"));
            await Assert.ThrowsAsync<JsonException>(() => TextLibraryBundle.ReadAsync(raw));
            var bytes = File.ReadAllBytes(export);
            using var envelope = JsonDocument.Parse(bytes);
            Assert.AreEqual("TypeThat.Library", envelope.RootElement.GetProperty("Format").GetString());
            Assert.AreEqual(1, envelope.RootElement.GetProperty("Version").GetInt32());
            Assert.AreEqual(4, envelope.RootElement.GetProperty("Library").GetProperty("Version").GetInt32());
            Assert.AreEqual(3, envelope.RootElement.EnumerateObject().Count());
            await using var bundle = new MemoryStream(bytes);
            var incoming = await TextLibraryBundle.ReadAsync(bundle);
            var merged = TextLibraryMerge.Merge(new TextLibrary(), incoming, app.PickerShortcut, _ => true, name => name + " (copy)");
            CollectionAssert.AreEqual(library.Texts, merged.Library.Texts);
            CollectionAssert.AreEqual(library.Folders, merged.Library.Folders);
            var edited = merged.Library with { Texts = [library.Texts[0] with { Text = "Revised" }, library.Texts[1]] };
            var conflict = TextLibraryMerge.Merge(edited, incoming, app.PickerShortcut, _ => true, name => name + " (copy)");
            Assert.AreEqual(1, conflict.ConflictCopies);
            Assert.AreEqual(1, conflict.ClearedShortcuts.Count);
            Assert.AreEqual("Revised", conflict.Library.Texts[0].Text);
            Assert.IsNull(conflict.Library.Texts.Last().Shortcut);
            var repeated = TextLibraryMerge.Merge(conflict.Library, incoming, app.PickerShortcut, _ => true, name => name + " (copy)");
            Assert.AreEqual(0, repeated.AddedTexts);
            Assert.AreEqual(0, repeated.AddedFolders);
        }

        [TestMethod]
        public async Task FileAndFolderImportsSurviveBackupRestoreAndRestartWithoutCarryingPreferences()
        {
            CreateSourceLibrary();
            var app = await AppData.OpenAsync(_app);
            await LibrarySnapshot.CopySelectedFolderAsync(_source, app.DataDirectory);
            var original = await app.Store.ReadAsync();
            var folder = Directory.CreateDirectory(Path.Combine(_root, "Z")).FullName;
            var note = Path.Combine(folder, "Unfiled.md");
            var plain = Path.Combine(folder, "A.txt");
            File.WriteAllText(note, "# Heading\r\n\t" + Body);
            File.WriteAllText(plain, "Plain");
            File.WriteAllBytes(Path.Combine(folder, "Invalid.txt"), [0xFF]);
            File.WriteAllText(Path.Combine(folder, "Other.csv"), "ignored");
            Directory.CreateDirectory(Path.Combine(folder, "Nested"));
            var files = await TextFileBatchImport.ReadAsync(original, [note, note, plain]);
            Assert.AreEqual(2, files.Added);
            Assert.AreEqual(1, files.Renamed);
            await app.Store.SaveAsync(original, files.Library);

            var batch = await TextFileBatchImport.ReadAsync(files.Library, [], folder);
            Assert.AreEqual(2, batch.Added);
            Assert.AreEqual(1, batch.InvalidFiles);
            Assert.AreEqual(1, batch.OtherFiles);
            Assert.AreEqual(1, batch.Subfolders);
            Assert.AreEqual("Z (copy)", batch.Folder!.Name);
            await app.Store.SaveAsync(files.Library, batch.Library);
            var backup = Path.Combine(_root, "transfer.typethat");
            await TextLibraryBundle.ExportAsync(backup, await app.Store.ReadAsync());
            await using var input = File.OpenRead(backup);
            var incoming = await TextLibraryBundle.ReadAsync(input);
            var restoredRoot = Path.Combine(_root, "fresh");
            var restored = await AppData.OpenAsync(restoredRoot);
            var basis = await restored.Store.ReadAsync();
            var merge = TextLibraryMerge.Merge(basis, incoming, restored.PickerShortcut, _ => true, name => name + " (copy)");
            await restored.Store.SaveAsync(basis, merge.Library);

            var reopened = await AppData.OpenAsync(restoredRoot);
            var saved = await reopened.Store.ReadForPlaybackAsync();
            CollectionAssert.AreEqual(batch.Library.Texts, saved.Texts);
            CollectionAssert.AreEqual(batch.Library.Folders, saved.Folders);
            Assert.AreEqual("Unfiled (2)", saved.Texts[2].Name);
            Assert.AreEqual(File.ReadAllText(note), saved.Texts[2].Text);
            Assert.AreEqual(batch.Folder.Id, saved.Texts.Last().FolderId);
            Assert.IsFalse(File.Exists(Path.Combine(reopened.DataDirectory, "picker.json")));
            Assert.AreEqual(Preferences, File.ReadAllText(Path.Combine(app.DataDirectory, "picker.json")));
            var repeated = TextLibraryMerge.Merge(saved, incoming, reopened.PickerShortcut, _ => false, name => name + " (copy)");
            Assert.AreEqual(0, repeated.AddedTexts);
            Assert.AreEqual(0, repeated.AddedFolders);
        }

        [TestMethod]
        public async Task OlderSettingsKeepTheirShortcutAndDropTheMasterSwitchOnlyOnSave()
        {
            const string legacy = """{"Enabled":false,"PickerShortcut":{"Modifiers":6,"Key":88}}""";
            var path = Path.Combine(Directory.CreateDirectory(_app).FullName, "settings.json");
            File.WriteAllText(path, legacy);

            var app = await AppData.OpenAsync(_app);
            Assert.AreEqual(new TextShortcut(6, 0x58), app.PickerShortcut);
            Assert.AreEqual(WindowAction.MinimizeToTaskbar, app.WindowBehavior.OnMinimize(trayAvailable: true));
            Assert.AreEqual(WindowAction.HideInTray, app.WindowBehavior.OnClose(trayAvailable: true));
            Assert.AreEqual(legacy, File.ReadAllText(path));

            app.SaveWindowBehavior(new(true, true));
            using var saved = JsonDocument.Parse(File.ReadAllText(path));
            Assert.IsFalse(saved.RootElement.TryGetProperty("Enabled", out _));
            var reopened = await AppData.OpenAsync(_app);
            Assert.AreEqual(new TextShortcut(6, 0x58), reopened.PickerShortcut);
            Assert.AreEqual(new WindowBehavior(true, true), reopened.WindowBehavior);
        }

        [TestMethod]
        [DataRow(false, false, WindowAction.MinimizeToTaskbar, WindowAction.HideInTray)]
        [DataRow(false, true, WindowAction.MinimizeToTaskbar, WindowAction.Exit)]
        [DataRow(true, false, WindowAction.HideInTray, WindowAction.HideInTray)]
        [DataRow(true, true, WindowAction.HideInTray, WindowAction.Exit)]
        public async Task WindowActionsSurviveOtherSettingsChangesAndNeverHideWithoutATray(
            bool minimizeToTray, bool exitOnClose, WindowAction minimize, WindowAction close)
        {
            var app = await AppData.OpenAsync(_app);
            var shortcut = new TextShortcut(6, 0x58);
            app.SavePickerShortcut(shortcut);
            app.SaveWindowBehavior(new(minimizeToTray, exitOnClose));

            app = await AppData.OpenAsync(_app);
            Assert.AreEqual(shortcut, app.PickerShortcut);
            app.SavePickerShortcut(new TextShortcut(3, 0x55));

            var reopened = await AppData.OpenAsync(_app);
            Assert.AreEqual(new TextShortcut(3, 0x55), reopened.PickerShortcut);
            Assert.AreEqual(minimize, reopened.WindowBehavior.OnMinimize(trayAvailable: true));
            Assert.AreEqual(close, reopened.WindowBehavior.OnClose(trayAvailable: true));
            Assert.AreEqual(WindowAction.MinimizeToTaskbar, reopened.WindowBehavior.OnMinimize(trayAvailable: false));
            Assert.AreEqual(WindowAction.Exit, reopened.WindowBehavior.OnClose(trayAvailable: false));
        }

        [TestMethod]
        [DataRow("null")]
        [DataRow("""{"ExitOnClose":true}""")]
        [DataRow("""{"MinimizeToTray":true,"ExitOnClose":1}""")]
        [DataRow("""{"MinimizeToTray":false,"ExitOnClose":true,"ExitOnClose":false}""")]
        [DataRow("""{"MinimizeToTray":false,"ExitOnClose":true,"Unknown":false}""")]
        public async Task MalformedWindowBehaviorDoesNotSilentlyChangeHowCloseWorks(string behavior)
        {
            var path = Path.Combine(Directory.CreateDirectory(_app).FullName, "settings.json");
            var damaged = $$"""{"Enabled":true,"PickerShortcut":{"Modifiers":3,"Key":84},"WindowBehavior":{{behavior}}}""";
            File.WriteAllText(path, damaged);
            await Assert.ThrowsAsync<JsonException>(() => AppData.OpenAsync(_app));
            Assert.AreEqual(damaged, File.ReadAllText(path));
        }

        [TestMethod]
        public async Task SettingsPublishOnlyAfterSuccessfulPersistenceAndNeverResetCorruption()
        {
            var app = await AppData.OpenAsync(_app);
            var shortcut = new TextShortcut(6, 0x58);
            Assert.AreEqual(new TextShortcut(3, 0x54), app.PickerShortcut);
            Assert.AreEqual(new WindowBehavior(false, false), app.WindowBehavior);
            app.SavePickerShortcut(shortcut);
            var reopened = await AppData.OpenAsync(_app);
            Assert.AreEqual(shortcut, reopened.PickerShortcut);
            var path = Path.Combine(_app, "settings.json");
            var before = File.ReadAllBytes(path);
            using (File.OpenRead(path))
            {
                var error = Assert.Throws<Exception>(() => app.SavePickerShortcut(new TextShortcut(3, 0x55)));
                Assert.IsTrue(error is IOException or UnauthorizedAccessException);
                error = Assert.Throws<Exception>(() => app.SaveWindowBehavior(new(true, true)));
                Assert.IsTrue(error is IOException or UnauthorizedAccessException);
            }

            Assert.Throws<ArgumentException>(() => app.SavePickerShortcut(new TextShortcut(0, 0x55)));
            Assert.AreEqual(new WindowBehavior(false, false), app.WindowBehavior);
            Assert.AreEqual(shortcut, app.PickerShortcut);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            Assert.AreEqual(1, Directory.GetFileSystemEntries(_app).Length);
            const string damaged = """{"Enabled":false}""";
            File.WriteAllText(path, damaged);
            await Assert.ThrowsAsync<JsonException>(() => AppData.OpenAsync(_app));
            Assert.AreEqual(damaged, File.ReadAllText(path));
        }

        [TestMethod]
        public async Task OnlyExplicitNotificationsAndNoStaleOrCancelledWrites()
        {
            var app = await AppData.OpenAsync(_app);
            var other = await AppData.OpenAsync(_app);
            var count = 0;
            app.LibraryChanged += (_, _) => count++;
            var basis = await app.Store.ReadAsync();
            using var source = new MemoryStream(Encoding.UTF8.GetBytes(RawLibrary));
            var desired = await TextLibraryJson.DeserializeAsync(source);
            await app.Store.SaveAsync(basis, desired);
            Assert.AreEqual(0, count);
            app.NotifyLibraryChanged();
            await Assert.ThrowsAsync<InvalidOperationException>(() => other.Store.SaveAsync(basis, basis));
            await Assert.ThrowsAsync<OperationCanceledException>(() => app.Store.SaveAsync(desired, basis, new CancellationToken(true)));
            Assert.AreEqual(1, count);
            CollectionAssert.AreEqual(desired.Texts, (await other.Store.ReadForPlaybackAsync()).Texts);
        }

        [TestMethod]
        public async Task LocalAndExportedLogsHaveOnlyFixedEventsAndNoDataOrPaths()
        {
            CreateSourceLibrary();
            var app = await AppData.OpenAsync(_app);
            await LibrarySnapshot.CopyAsync(_source, app.DataDirectory, true);
            var text = (await app.Store.ReadAsync()).Texts.First();
            app.SavePickerShortcut(app.PickerShortcut);
            app.Log("picker.open");
            app.Log(text.Name);
            app.Log(text.Text);
            app.Log(text.SourceFileName!);
            app.Log("library.save " + app.DataDirectory);
            app.Log("typing.failed\r\n" + Body);
            var old = Path.Combine(app.LogDirectory, "Settings_2026-03-09.log");
            File.WriteAllText(old, $"[12:00:00] [Error]\r\n    operation.failed {_source}\r\n");
            var privateLog = Path.Combine(app.LogDirectory, Title + ".log");
            File.WriteAllText(privateLog, Body);
            var current = Directory.GetFiles(app.LogDirectory, "TypeThat_*.log").Single();
            var local = File.ReadAllText(current);
            StringAssert.Contains(local, "TypeThat picker.open");
            StringAssert.Contains(local, "TypeThat event.redacted");
            File.AppendAllText(current, $"[12:00:00] {FileName}\r\n    TypeThat {Title}\r\n    at {Body} in {_root}\r\n");
            var zip = Path.Combine(_root, "diagnostics.zip");
            using (File.Open(current, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            {
                Assert.AreEqual(1, app.ExportLogs(zip));
            }
            Assert.AreEqual(Body, File.ReadAllText(privateLog));
            StringAssert.Contains(File.ReadAllText(old), _source);
            using var archive = ZipFile.OpenRead(zip);
            var entry = archive.Entries.Single();
            using var reader = new StreamReader(entry.Open());
            var log = entry.FullName + await reader.ReadToEndAsync();
            StringAssert.Contains(log, "TypeThat picker.open");
            StringAssert.Contains(log, "TypeThat event.redacted");
            foreach (var privateValue in new[] { Title, Body, FileName, "SyntheticPathCanary", "library.json", "picker.json", "settings.json", "Settings_", @":\" })
            {
                Assert.IsFalse(local.Contains(privateValue, StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(log.Contains(privateValue, StringComparison.OrdinalIgnoreCase));
            }
        }

        [TestMethod]
        public async Task UnhandledFailureLogsOneFixedEventWithoutExceptionDetails()
        {
            var app = await AppData.OpenAsync(_app);
            var unhandled = new TypeThatUnhandled(app.Log);
            var error = new AggregateException(
                new IOException(Path.Combine(_root, FileName)),
                new TypeThatProblemException(TypeThatProblemException.Kind.ReadOnly, new IOException(Body)));
            unhandled.Log(error);
            unhandled.Log(error);

            var lines = File.ReadAllLines(Directory.GetFiles(app.LogDirectory).Single());
            Assert.AreEqual(2, lines.Length);
            Assert.AreEqual("    TypeThat operation.failed", lines[1]);
            Assert.IsFalse(lines[0].Contains(_root, StringComparison.Ordinal));
            Assert.IsFalse(lines[0].Contains(FileName, StringComparison.Ordinal));
            Assert.IsFalse(lines[0].Contains(Body, StringComparison.Ordinal));
        }

        [TestMethod]
        public void RevealArgumentsQuoteTheDatedArchivePathWithSpaces()
        {
            var name = TypeThatLogExport.DefaultFileName(new DateTime(2026, 3, 9));
            Assert.AreEqual(
                "/select,\"C:\\My Logs\\TypeThat-logs-2026-03-09.zip\"",
                TypeThatLogExport.RevealArguments(Path.Combine(@"C:\My Logs\.", name)));
        }

        [TestMethod]
        public async Task FailedLogExportLeavesPriorZipAndSavedDataAlone()
        {
            CreateSourceLibrary();
            var app = await AppData.OpenAsync(_app);
            app.Log("app.start");
            await LibrarySnapshot.CopySelectedFolderAsync(_source, app.DataDirectory);
            var library = Path.Combine(app.DataDirectory, "library.json");
            Assert.Throws<ArgumentException>(() => app.ExportLogs(library));
            Assert.AreEqual(RawLibrary, File.ReadAllText(library));
            var zip = Path.Combine(_root, "previous.zip");
            File.WriteAllText(zip, "previous");
            using (File.Open(Directory.GetFiles(app.LogDirectory).Single(), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.Throws<IOException>(() => app.ExportLogs(zip));
            }

            Assert.AreEqual("previous", File.ReadAllText(zip));
            Assert.IsEmpty(Directory.GetFiles(_root, "*.tmp"));
        }

        private void AssertSnapshot(string directory)
        {
            Assert.AreEqual(2, Directory.GetFileSystemEntries(directory).Length);
            foreach (var name in new[] { "library.json", "picker.json" })
            {
                CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(_source, name)), File.ReadAllBytes(Path.Combine(directory, name)));
            }
        }
    }
}
