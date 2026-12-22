// Copyright (c) 2026 Lior Kamrat
// Licensed under the MIT license. See LICENSE in the project root.

#:property TargetFramework=net11.0-windows10.0.26100.0
#:property PublishAot=false
#:property GenerateProgramFile=false
#:project ../../src/TypeThat.Data/TypeThat.Data.csproj

using TypeThat.Core;
using TypeThat.Data;

if (args is not ["seed" or "check", var root] || !Path.IsPathFullyQualified(root))
{
    throw new ArgumentException("Expected seed or check and an absolute disposable data directory.");
}

var folder = new TextFolder(Guid.Parse("00000000-0000-0000-0000-000000000001"), "Work");
var text = new SavedText(Guid.Parse("00000000-0000-0000-0000-000000000002"), "Note", "First\nSecond",
    Shortcut: new TextShortcut(3, 85)) { FolderId = folder.Id };
var backup = Path.Combine(root, "sample.typethat");
var picker = Path.Combine(root, "Library", "picker.json");
if (args[0] == "seed")
{
    if (Directory.Exists(root)) throw new IOException("Expected a new sample data directory.");
    Directory.CreateDirectory(Path.GetDirectoryName(picker)!);
    // Keep the released format fixed, even when the candidate starts writing a newer one.
    const string library = """
        {"Version":3,"Folders":[{"Id":"00000000-0000-0000-0000-000000000001","Name":"Work"}],
         "Texts":[{"Id":"00000000-0000-0000-0000-000000000002","Name":"Note","Text":"First\nSecond",
         "Shortcut":{"Modifiers":3,"Key":85},"FolderId":"00000000-0000-0000-0000-000000000001"}]}
        """;
    File.WriteAllText(Path.Combine(root, "Library", "library.json"), library);
    File.WriteAllText(backup, """{"Format":"TypeThat.Library","Version":1,"Library":""" + library + "}");
    File.WriteAllText(picker, """{"Pinned":["00000000-0000-0000-0000-000000000002"],"Recent":[]}""");
    File.WriteAllText(Path.Combine(root, "settings.json"), """
        {"PickerShortcut":{"Modifiers":6,"Key":88},"WindowBehavior":{"MinimizeToTray":true,"ExitOnClose":true}}
        """);
}

var app = await AppData.OpenAsync(root);
var saved = await app.Store.ReadForPlaybackAsync();
await using var stream = File.OpenRead(backup);
var exported = await TextLibraryBundle.ReadAsync(stream);
if (saved.Folders.Single() != folder || saved.Texts.Single() != text ||
    exported.Folders.Single() != folder || exported.Texts.Single() != text ||
    !PickerState.Load(picker).IsPinned(text.Id) || app.PickerShortcut != new TextShortcut(6, 88) ||
    app.WindowBehavior != new WindowBehavior(true, true))
{
    throw new InvalidDataException("The candidate cannot read the released library, backup, picker or settings.");
}
