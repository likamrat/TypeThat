# TypeThat

TypeThat types saved text into the active app at a set pace. You keep a library of texts in PowerToys Settings, click into a field in another app, and press a shortcut. TypeThat then types the text one character at a time until it finishes or you stop it.

Status: not part of any PowerToys release. TypeThat has no installer, signing, Group Policy or Microsoft Learn page. See [Upstream contribution requirements](#upstream-contribution-requirements).

## Using TypeThat

1. Open **PowerToys Settings > Input & Output > TypeThat** and turn on **Enable TypeThat**.
2. Enter a title and the text to type in the editor. To start another text, select **New text** at the top of the editor. To change a saved text, select it in **Saved texts**. A new text appears in the list marked **Unsaved**, and its title follows the editor until you save.
3. Adjust the typing speed, natural pauses and delay before typing. Clear the delay to use 0 seconds. Each saved text keeps its own values. The line under **Typing options** shows about how long typing takes, including the delay, and updates as you edit.
4. Optionally, assign a keyboard shortcut that types this text directly. If the picker, another saved text, another PowerToys utility, Windows or another app already uses it, Settings says which one under the shortcut. Of these, you can save only a shortcut that another PowerToys utility uses, and that utility might act on it instead.
5. Select **Preview typing** to try the text inside the Settings page. Preview uses what is in the editor when you select it, saved or not, including the delay before typing. Edits made while it plays apply when you resume it or start it again. You can also pause the preview, as described below. Turning off **Enable TypeThat** stops a running preview and keeps your draft. When a preview finishes, the status bar shows how long it took, and **Typing preview** keeps that time under its name until you start another preview or change the text or its options. Compare it with the estimate under **Typing options**.
6. Select **Save text** at the bottom of the editor. The picker and saved-text shortcuts use only saved texts and values.
7. In another app, click a text field and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. Search the picker by name or content, choose a text and press <kbd>Enter</kbd> or select **Type selected text**. Or press that text's own shortcut to skip the picker.

Settings reports results in a bar below **Saved texts** and the editor. When an action finishes, such as saving a text, its confirmation closes after about 5 seconds unless you point at it or move focus to it. Warnings and errors stay until you close them.

The picker follows the PowerToys theme. Its **PowerToys Settings** button opens the TypeThat page.

The picker lists pinned texts first, in the order you pinned them, then the 5 texts you used last, then the rest in library order. To pin a text, right-click it in the picker, or select it and press <kbd>Shift</kbd>+<kbd>F10</kbd>, and choose **Pin to top**. A pin icon marks it until you choose **Unpin from top**. Each time TypeThat types a text, from the picker, with its own shortcut or by resuming it, the text moves to the top of the recent texts, even if you stop or pause it partway. Search keeps the same order.

The first nine texts in the picker show a number. Press that number to type the text right away. This works while the search box is empty or a text in the list has focus. Once you type in the search box, numbers go into the search.

Pins and recent texts are kept for this PC in `picker.json`, next to `library.json`. Backups don't include them. Deleting a text removes it from both lists, and copies of a text start unpinned.

To see more of a long text, drag the grip under **Text to type** or **Typing preview**, or press <kbd>Tab</kbd> to reach it and use the <kbd>Up</kbd> and <kbd>Down</kbd> arrow keys. Each box stops at a maximum height, and longer text scrolls. The sizes reset when you reopen Settings.

To stop typing, press <kbd>Esc</kbd>. Pressing any other key, clicking or scrolling the mouse, or switching to another window or field pauses typing instead. That key or click still reaches the app.

To resume, click the field to continue in and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. The picker shows **Typing paused** above the list, with how many characters were typed. Each tab counts as four characters. Select **Resume**, or press the paused text's own shortcut instead of opening the picker. TypeThat checks the field as it does before any text, waits the delay before typing, then types the rest. Choosing a text in the picker starts it from the beginning.

TypeThat remembers one paused text until you press <kbd>Esc</kbd>, start a text from the beginning, close the **Typing paused** bar, change that text's content or exit PowerToys.

To try pausing before you type into another app, use **Preview typing** in Settings. While the preview plays, press <kbd>Space</kbd>, select **Pause preview**, click the preview box or press another key in it. <kbd>Space</kbd> pauses and resumes the preview wherever focus is in the **Typing preview** card, including on its buttons. <kbd>Tab</kbd> and modifier keys such as <kbd>Shift</kbd> don't pause it, so you can still move focus with the keyboard. Pausing before any text appears stops the preview. **Resume preview** waits the delay, then types the rest after the last character shown. To stop, select **Stop preview** or press <kbd>Esc</kbd> anywhere in the card. While the preview plays or is paused, the card lists these keys under its name. If you change **Text to type** after the preview starts, it can't resume, and the next preview starts from the beginning. The finished time leaves out the time the preview was paused, counted until typing continues after the delay, and says how long that was.

Saved-text shortcuts keep working after Settings closes and after PowerToys restarts, as long as the module is enabled.

### What gets typed

- Plain Unicode text. Fonts, colors and syntax highlighting come from the app you type into.
- No final <kbd>Enter</kbd> is added. What any typed key does in the destination app is up to that app.
- Line breaks only in fields TypeThat recognizes as multiline: native Windows multiline edit controls (sent as <kbd>Enter</kbd>) and web text boxes that declare themselves multiline (sent as <kbd>Shift</kbd>+<kbd>Enter</kbd>). Terminals, Visual Studio Code and any other field are treated as single-line, and a text with line breaks is refused before the first character.
- Tabs are typed as four spaces. A <kbd>Tab</kbd> key press moves focus between controls in most apps, so TypeThat never types one.

TypeThat refuses administrator windows, password fields, and read-only or disabled fields. It never falls back to pasting, does not read or write the clipboard, and has no macros.

### Settings

| Setting | Default | Allowed values |
|---|---|---|
| Keyboard shortcut to open the text picker | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd> | Must include <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd> |
| Typing speed (per text) | 50 words per minute | 20 to 1,000 |
| Natural pauses (per text) | On | Varies each delay by ±25% and pauses longer after `. , ! ?` and line breaks |
| Delay before typing (per text) | 2 seconds | 0 to 10 seconds |
| Keyboard shortcut for this text (optional) | None | <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd> plus a letter, number or F1 to F24. One text per shortcut. <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd> and the picker shortcut are reserved |

The 50-word-per-minute default is rounded from [a large keyboard-transcription study](https://userinterfaces.aalto.fi/136Mkeystrokes/) that reported a mean of 51.56. It is a starting pace, not a speed that represents everyone.

Speed counts five characters per word. At 1,000 words per minute with natural pauses off, TypeThat waits 12 milliseconds between characters. The time shown under **Typing options** uses the same pace and the average length of natural pauses, so a run can take a little more or less time.

Unsaved edits affect only **Preview typing**. Settings asks before it discards unsaved edits when you switch texts, start a new one or close the window. Drafts are not recovered after a crash or shutdown.

Settings asks before you save a title that another text in the same folder already uses. Titles match regardless of case and surrounding spaces, and texts with no folder are compared with each other. **Replace** saves your editor contents, options and shortcut in place of the other text. **Cancel** keeps your draft and changes nothing. If more than one text already has that title, choose a different one.

### Organize saved texts

**Saved texts** lists folders first, then texts with no folder. Select a folder to expand or collapse it; the number beside it counts its saved texts. A new text starts in the folder you last selected, or in the folder of the selected text.

Choose **Actions** > **New empty folder** to create a folder. Folder names can be up to 80 characters, and two folders can't share a name, regardless of case.

To file a text, open the **Folder** menu in the editor. The current folder has a checkmark. Choose another folder, or choose **Remove from folder**, then select **Save text**. A text with no folder shows **No folder**.

You can also drag a text onto a folder, or onto any text inside an expanded folder. To take it out of a folder, drop it on a text with no folder or on the empty space below the list. Valid targets are outlined while you drag. A text with unsaved edits can't be dragged; save it first, or use **Move to folder**, which asks before discarding the edits.

Right-click a text, or select it and press <kbd>Shift</kbd>+<kbd>F10</kbd>, for these commands:

- **Rename** saves the new title right away, keeping any other unsaved edits in the editor. It won't accept a title another text in the same folder already uses. For an unsaved text, it changes only the draft.
- **Duplicate** adds an unsaved copy with its title ready to edit. Select **Save text** to keep it.
- **Move to folder** moves the text right away.
- **Duplicate to folder** starts an unsaved copy in the folder you choose.
- **Change title color** sets the color of its title in **Saved texts**.
- **Delete** asks before removing the text. For an unsaved text, it discards the draft.

Each command applies to the row you right-clicked, even when a different text is open in the editor. Title changes you type in the editor show in the list right away and are saved when you select **Save text**.

Right-click a folder for **Duplicate folder…**, **Rename folder**, **Change folder color…** and **Delete folder**. **Duplicate folder…** asks for a name, then copies every saved text in the folder; unsaved edits aren't copied. Deleting a folder moves its texts to Unfiled, the list of texts with no folder, and keeps their contents, options and shortcuts. Copies of texts never take the original's keyboard shortcut.

#### Search

The search box matches folder names and text titles and contents. Selecting a folder result clears the search and opens the folder. Text results show where the text came from (**Entered in TypeThat** or **From file**) and its folder. Folders and title colors appear only in Settings; the quick picker lists every saved text, with pinned and recent texts first.

#### Title colors

Choose **Change folder color…** or **Change title color**, pick a color on the ring or enter a hex value, and select **Apply**. The change is saved right away. A text with no color of its own uses its folder's color, and keeps its own color when you move or duplicate it. To remove a text's own color, open the dialog again and select **Use folder color**, or **Use default color** if its folder has no color. If a color would be hard to read on the current theme, **Saved texts** shows a lighter or darker shade of it.

### Add text files

Choose **Actions** > **Add files** and select one or more `.txt` or `.md` files. Each file becomes a saved text with no folder, titled with the file name without its extension.

Choose **Actions** > **Add folder** to add the `.txt` and `.md` files directly inside a folder. TypeThat creates a folder with the same name and puts the texts in it. Subfolders and other file types are skipped; add each subfolder separately.

The texts are saved right away. If a title is already used in the same place, the new text gets a number, such as "Notes (2)". If the folder name is taken, the new folder gets "(copy)". Existing texts and folders are never replaced. When it finishes, Settings reports what it added and which files it skipped.

Each file can be up to 1 MB (1,048,576 bytes) and must be UTF-8 unless it starts with a UTF-8, UTF-16 or UTF-32 byte order mark. Empty files and links are skipped. One batch can hold up to 10,000 files. TypeThat copies the text once and keeps the file name, not its location, so later changes to the file aren't picked up. An icon in the list marks texts that came from a file.

### Find files in OneDrive

If Windows has a OneDrive folder on this PC, **Actions** > **OneDrive** opens it in File Explorer, so you can find the files to add with **Add files** or **Add folder**. Opening it doesn't add files or move your saved texts, which stay where they are.

### Back up or move your library

Choose **Actions** > **Backups** > **Export backup**, read the notice and choose a new file name. TypeThat doesn't overwrite an existing file. To restore it or move it to another PC, choose **Actions** > **Backups** > **Import backup** and select the `.typethat` file.

The file isn't encrypted, so anyone who can open it can read your texts. It holds your saved texts with their typing options and shortcuts, all folders (including empty ones) and title colors. It leaves out unsaved edits, the picker shortcut and the picker's pinned and recent texts. One export holds up to 10,000 texts and 10,000 folders, and up to 64 MB.

Import adds to your library and never replaces or deletes a text. When it finishes, it shows what it added and changed:

- Texts you already have are skipped, so importing the same file again adds nothing.
- If your library has a different version of the same text, for example one you edited after exporting, the incoming one is added as "*title* (imported copy)".
- A shortcut already used by another text, by the picker or by another app is left unassigned.
- A folder you already have keeps its current name and color. A new folder whose name is taken gets a number, such as "Notes (2)".

**Import backup** reads only `.typethat` backups. To add plain text files, use **Add files** or **Add folder**.

### Known limitations

- Stopping and pausing are best effort. TypeThat checks the window, the focused field and your input between characters, but it cannot recall a character Windows has already accepted, so one queued character can still reach a newly focused field.
- What a typed key does is up to the destination app. Code editors may add indentation or closing brackets, and some fields treat <kbd>Enter</kbd> as submit.
- The local and shared libraries are unencrypted. Don't store passwords or secrets in TypeThat.
- The first change you save writes the library as format version 3. TypeThat builds that read only versions 1 and 2 can't open it.

## Architecture

| Component | Path | Role |
|---|---|---|
| Module interface (C++) | [`TypeThatModuleInterface`](/src/modules/TypeThat/TypeThatModuleInterface/dllmain.cpp) | Runner module. Registers the picker shortcut through `GetHotkeyEx`, starts the app on demand, forwards events and opens Settings. Disabled by default. |
| App (WinUI 3) | [`TypeThat.UI`](/src/modules/TypeThat/TypeThat.UI) | `WinUI3Apps\PowerToys.TypeThat.exe`. Background broker and quick picker. Registers saved-text shortcuts with `RegisterHotKey`. |
| Core | [`TypeThat.Core`](/src/modules/TypeThat/TypeThat.Core) | Library model, folders and validation, `ActiveLibraryStore` and shared publications, `TextLibraryBundle` (`.typethat` export and import) and `TextLibraryMerge`, `PlaybackEngine` pacing, `TypingPlan` (tabs typed as spaces and the time estimate), `TypingTimer` (preview time without pauses), `TextShortcutConflict`, `DestinationInputPolicy`, `TextFileImport`. No Win32 dependencies. |
| Windows input | [`TypeThat.Windows`](/src/modules/TypeThat/TypeThat.Windows) | `WindowsPlaybackTarget` (UI Automation capture and checks, `SendInput`), `InputInterruptionMonitor`, `TextShortcutRegistry`. |
| Settings | [`TypeThatPage.xaml`](/src/settings-ui/Settings.UI/SettingsXAML/Views/TypeThatPage.xaml), [`TypeThatViewModel.cs`](/src/settings-ui/Settings.UI/ViewModels/TypeThatViewModel.cs), [`TypeThatSettings.cs`](/src/settings-ui/Settings.UI.Library/TypeThatSettings.cs) | Saved texts list and editor, **Add files** and **Add folder** pickers, OneDrive folder lookup, backups, preview and picker shortcut. |

Runner and Settings registration: `knownModules` in [`main.cpp`](https://github.com/microsoft/PowerToys/blob/main/src/runner/main.cpp), the `--open-settings=TypeThat` route in [`settings_window.cpp`](https://github.com/microsoft/PowerToys/blob/main/src/runner/settings_window.cpp), `ModuleType.TypeThat`, the Input & Output navigation item and the Quick Access entry.

### Process flow

1. The picker shortcut makes the module signal `Local\PowerToys.TypeThat.ShowPicker`. If the app is not running (single-instance mutex `Local\PowerToys.TypeThat.Internal`), the module starts it non-elevated with `--background`, then forwards the request as `Local\PowerToys.TypeThat.App.ShowPicker`.
2. If the shared library is active or any local text has a shortcut, enabling the module starts the app in the background. Otherwise no TypeThat process runs until first use.
3. After a save or library switch, Settings sends the `LibraryChanged` custom action. The module signals `Local\PowerToys.TypeThat.App.LibraryChanged`, and the app reloads the active library and its shortcuts. The app also checks for shared changes while it runs.
4. Disabling the module or exiting Runner signals `Local\PowerToys.TypeThat.Shutdown`.

### Typing pipeline

1. When the app handles a picker request or a saved-text shortcut, capture the foreground window and its focused UI Automation `Edit` or `Document` element. The one exception is Windows Terminal's input control, which is accepted as a `Text` element only when its class is exactly `TermControl` and its provider is the `WindowsTerminal` process; no other `Text` element is accepted, here or in the per-character checks. This happens when the request is handled, not at the physical key press. On a cold start, the app launches first, so the foreground can change in between. Reject TypeThat's own windows, elevated processes, password, disabled or read-only fields, and providers in another session. Classify the destination as terminal, multiline editor, multiline web prompt or single-line.
2. After a text is chosen, restore the destination window. Some apps, such as Windows Terminal, give keyboard focus back to the field a moment later, so check up to 50 times, 20 ms apart, until the same captured field (same window and runtime ID) is focused again. No other field is adopted; if focus doesn't return, the validation in step 3 stops with an error. Then wait for the shortcut keys to be released.
3. Validate the whole text against the destination, then wait for the start delay.
4. For each text element (one user-perceived character): confirm the same window, owner process and focused element runtime ID; stop on <kbd>Esc</kbd>, and pause on any other user input seen by the low-level keyboard and mouse hooks or when the window or field changes; then send it with `SendInput`. TypeThat tags its own input so the hooks ignore it.
5. If Windows accepts only part of a `SendInput` batch, release any keys the accepted part left down and stop without retrying. Input Windows already accepted is not retracted.
6. A pause keeps the text ID, its content and the number of text elements typed, in memory only. Resuming from the picker or the text's shortcut runs steps 1 to 4 again for the field focused at that moment, validates only the rest of the text and skips the typed elements. Positions count elements of the text as typed, with each tab already turned into four spaces. A change to the text's content, a switched library, <kbd>Esc</kbd> or starting any text from the beginning discards the pause.

### Settings and data

- `%LOCALAPPDATA%\Microsoft\PowerToys\TypeThat\settings.json` holds only `activation_shortcut`.
- Saved texts live in `library.json` under `WinUI3Apps\TypeThat.LocalData\` next to the binaries, with `errors.log` for unhandled app exceptions. Version 3 stores `Texts[]` and `Folders[]`. Texts refer to folders by stable ID; no ID means Unfiled. Texts and folders can have an optional `TitleColor` (`#RRGGBB`). Unknown members are rejected. Versions 1 and 2 load without changing the file and are written as version 3 on the next save. Builds that read only versions 1 and 2 can't open a version 3 file. This is a development location; see [Upstream contribution requirements](#upstream-contribution-requirements). The app accepts `--data-directory <path>` to use another folder.
- `picker.json` beside the local library holds the picker's `Pinned` and `Recent` text IDs (`PickerState`). Only the app writes it. It belongs to the PC, so it isn't part of the library format, exports or a shared library. A missing or damaged file loads as empty, and the app drops IDs of texts that no longer exist when it loads the library.
- The connected folder, active selection, verified shared copy and device shortcuts are stored in `connected-library.json` beside the local library. A local file lease coordinates Settings and the picker; no cross-PC file lock is assumed. Settings has no command to connect a folder; only `ActiveLibraryStoreTests` call `ActiveLibraryStore.ConnectAsync`.
- `.typethat-library-v1` in the selected folder holds immutable publications. Causal predecessors and observed publication IDs catch known reordering or missing data. Cleanup preserves metadata and still-live payloads before removing obsolete contents. Metadata, including deletion markers, does not contain titles, saved texts or shortcuts. A fresh reader cannot detect an independent publication that has never been delivered.
- A library export (`.typethat`) is JSON of the form `{ "Format": "TypeThat.Library", "Version": 1, "Library": { ... } }`. `TextLibraryBundle` validates the whole file and limits it to 64 MB, 10,000 texts and 10,000 folders. `TextLibraryMerge` adds incoming texts by ID, gives changed texts a derived ID so a repeated import adds nothing new, and drops shortcuts that are taken or can't be registered.

## Build and test

After building the full solution, use `build.ps1` to rebuild these projects for your PC's architecture (`x64` or `ARM64`). Run it from inside each project folder in this order:

1. `src\modules\TypeThat\TypeThatModuleInterface`
2. `src\modules\TypeThat\TypeThat.UI`
3. `src\settings-ui\Settings.UI`
4. `src\settings-ui\QuickAccess.UI` (`PowerToys.QuickAccess.csproj`)
5. `src\runner`

```powershell
cd src\modules\TypeThat\TypeThat.UI
$Platform = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
..\..\..\..\tools\build\build.ps1 -Platform $Platform -Configuration Debug
```

If a build fails, look for `build.debug.x64.errors.log` or `build.debug.arm64.errors.log` under `artifacts\logs\<project>` before continuing.

Tests run with `vstest.console.exe` (from a Visual Studio Developer PowerShell), not `dotnet test`. Build each test project from its folder first.

- `src\modules\TypeThat\TypeThat.UnitTests` covers destination policy, input encoding, storage, shared folders, backups and merge, adding text files, picker order, pacing, pausing and resuming, preview timing, cancellation and shortcuts. From the repository root, run `vstest.console.exe "$Platform\Debug\tests\TypeThat.UnitTests\TypeThat.UnitTests.dll"`.
- `src\settings-ui\Settings.UI.UnitTests` holds the TypeThat view model, Saved texts entry and OneDrive folder lookup tests and the settings serialization round trip. Run `vstest.console.exe "Debug\$Platform\tests\SettingsTests\net11.0-windows10.0.26100.0\Settings.UI.UnitTests.dll" /TestCaseFilter:"FullyQualifiedName~TypeThat"`.

`TypeThat.FuzzTests` contains library, backup and text-file import fuzz targets plus a local smoke test. It is not registered with OneFuzz.

### Debugging

- Start `PowerToys.exe` from your build's `Debug` folder, enable TypeThat and press the picker shortcut. Attach to `PowerToys.TypeThat.exe` for the app, or to `PowerToys.exe` for the module interface.
- App exceptions go to `errors.log` in the data folder.
- [`Start-TypeThatLocal.ps1`](/src/modules/TypeThat/Scripts/Start-TypeThatLocal.ps1) (PowerShell 7) starts the app minimized without Runner. Pass `-Platform $Platform` to pick the build. In this mode the picker shortcut is fixed to <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>.
- Typing tests take over the keyboard and foreground window. Run them in a VM or on an isolated desktop, not on a desktop you are working on.
- Native settings code resolves `%LOCALAPPDATA%` with `SHGetKnownFolderPath`, so overriding the `LOCALAPPDATA` environment variable does not isolate a test from your real settings. Back them up and restore them afterwards.

## Upstream contribution requirements

[Creating a new PowerToy](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/development/new-powertoy.md) expects the following of any new module. These requirements are open for TypeThat:

- Move the library and `errors.log` to a per-user folder such as `%LOCALAPPDATA%\Microsoft\PowerToys\TypeThat\`. The install folder is not writable for standard users.
- Group Policy: `ModuleGpoHelper` returns `Unavailable` for TypeThat and there is no ADMX policy. See [GPO](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/processes/gpo.md).
- Installer and signing: no WiX component or ESRP signing entries. See [Installer](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/core/installer.md).
- [Shortcut conflict detection](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/core/settings/settings-implementation.md#shortcut-conflict-detection): `TypeThatViewModel` reports the picker shortcut. Saved-text shortcuts are registered by the app with `RegisterHotKey` and are not in the conflict list. The Settings editor checks them itself against the picker, other texts and `RegisterHotKey`, and sends `check_hotkey_conflict` to Runner to find other utilities that use them.
- A `UITest.Next` suite ([UI tests](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/development/ui-tests.md)).
- `OneFuzzConfig.json` for the fuzz project ([Fuzzing tests](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/tools/fuzzingtesting.md#step-3-configure-onefuzzconfigjson)).
- An out-of-box experience (OOBE) page, plus module icon and images from the design team.
- Telemetry and Desired State Configuration (DSC): neither exists. Adding telemetry events also requires entries in [`DATA_AND_PRIVACY.md`](https://github.com/microsoft/PowerToys/blob/main/DATA_AND_PRIVACY.md).
- Microsoft Learn documentation, written by the PowerToys team at merge time.
