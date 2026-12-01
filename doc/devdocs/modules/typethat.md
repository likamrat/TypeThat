# TypeThat

TypeThat types saved text into the active app at a set pace. You keep a library of texts in PowerToys Settings, click into a field in another app, and press a shortcut. TypeThat then types the text one character at a time until it finishes or you stop it.

Status: in development and not part of any PowerToys release. There is no installer, signing, Group Policy or Microsoft Learn page yet. See [Upstream contribution requirements](#upstream-contribution-requirements).

## Using TypeThat

1. Open **PowerToys Settings > Input & Output > TypeThat** and turn on **Enable TypeThat**.
2. In the Library, select **Actions** > **New text**, then enter a name and the text to type. Or select **Actions** > **Open text file…** to start with a text file.
3. Adjust the typing speed, natural pauses and delay before typing. Clear the delay to use 0 seconds. Each saved text keeps its own values.
4. Optionally, assign a keyboard shortcut that types this text directly.
5. Select **Preview typing** to try the text inside the Settings page. Preview uses what is in the editor when you select it, saved or not, including the delay before typing. Edits made while it plays apply to the next preview. Turning off **Enable TypeThat** stops a running preview and keeps your draft.
6. Select **Save text**. The picker and saved-text shortcuts use only saved texts and values.
7. In another app, click a text field and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. Search the picker by name or content, choose a text and press <kbd>Enter</kbd> or select **Type selected text**. Or press that text's own shortcut to skip the picker.

The picker follows the PowerToys theme. Its **PowerToys Settings** button opens the TypeThat page.

To see more of a long text, drag the grip under **Text to type** or **Typing preview**, or press <kbd>Tab</kbd> to reach it and use the <kbd>Up</kbd> and <kbd>Down</kbd> arrow keys. Each box stops at a maximum height, and longer text scrolls. The sizes reset when you reopen Settings.

To stop typing, press <kbd>Esc</kbd>, press any other key, click or scroll the mouse, or switch to another window or field.

Saved-text shortcuts keep working after Settings closes and after PowerToys restarts, as long as the module is enabled.

### What gets typed

- Plain Unicode text. Fonts, colors and syntax highlighting come from the app you type into.
- No final <kbd>Enter</kbd> is added. What any typed key does in the destination app is up to that app.
- Line breaks only in fields TypeThat recognizes as multiline: native Windows multiline edit controls (sent as <kbd>Enter</kbd>) and web text boxes that declare themselves multiline (sent as <kbd>Shift</kbd>+<kbd>Enter</kbd>). Terminals, Visual Studio Code and any other field are treated as single-line, and a text with line breaks is refused before the first character.
- No tabs. Tabs move focus between controls, so a text that contains one is refused. Replace tabs with spaces.

TypeThat refuses administrator windows, password fields, and read-only or disabled fields. It never falls back to pasting, does not read or write the clipboard, and has no macros or sync.

### Settings

| Setting | Default | Allowed values |
|---|---|---|
| Keyboard shortcut to open the text picker | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd> | Must include <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd> |
| Typing speed (per text) | 50 words per minute | 20 to 1,000 |
| Natural pauses (per text) | On | Varies each delay by ±25% and pauses longer after `. , ! ?` and line breaks |
| Delay before typing (per text) | 2 seconds | 0 to 10 seconds |
| Keyboard shortcut for this text (optional) | None | <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd> plus a letter, number or F1 to F24. One text per shortcut. <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd> is reserved |

The 50-word-per-minute default is rounded from [a large keyboard-transcription study](https://userinterfaces.aalto.fi/136Mkeystrokes/) that reported a mean of 51.56. It is a starting pace, not a speed that represents everyone.

Speed counts five characters per word. At 1,000 words per minute with natural pauses off, TypeThat waits 12 milliseconds between characters.

Unsaved edits affect only **Preview typing**. Settings asks before it discards unsaved edits when you switch texts, start a new one or close the window. Drafts are not recovered after a crash or shutdown.

If saving a new title or changing a text's title or folder would match another saved title in the same folder (or another text with no folder), TypeThat asks before replacing it. **Cancel** keeps your draft and leaves the library unchanged. **Replace** saves your editor contents, options, and shortcut in place of the matched text. If several texts match, choose a different title.

### Duplicating a saved text

In the Library, right-click a saved text (or focus its row and press <kbd>Shift</kbd>+<kbd>F10</kbd>) and select **Duplicate**. An **Unsaved copy** row appears separately from the original, and **Title** is ready to edit. The original keeps its keyboard shortcut; the draft starts without one. Select **Save text** to keep the copy.

### Organize saved texts in folders

Select **Actions** > **New folder** to create a folder. In the editor, choose a different folder or use **Remove from folder**, then select **Save text** to apply the change. **No folder** means the text is stored at the Library root. New and imported drafts start in the selected folder when you are browsing one.

The Library shows folders first, then texts that aren't in a folder. Select a folder or its chevron to expand or collapse its texts inline. The number beside a folder is its saved text count. Right-click a folder, or focus its row and press <kbd>Shift</kbd>+<kbd>F10</kbd>, to rename or delete it. Deleting it returns its texts to the Library without changing their contents, typing options or shortcuts.

The search box looks across the Library for folder names and text titles or contents. Folder results expand the folder in the Library; text results open the editor. Text results show **Entered in TypeThat** or **From file**, and show the folder name when the text is filed. Importing a whole library preserves the source labels. Clear the search to see your expanded folders again. The quick picker still searches all saved texts.

To move a saved text, drop it on another folder's header or any row inside that expanded folder. To move it out of a folder, drop it on an unfiled text or in the empty space below the Library list. A valid target is outlined while you drag over it. You can also use **Move to folder** from the row menu (right-click or <kbd>Shift</kbd>+<kbd>F10</kbd>). **Duplicate to folder** starts a copy in a different destination.

To copy a whole folder, choose **Duplicate folder…** from its row menu. The provisional folder appears while you edit its name. Confirm to copy every saved text in the folder, or cancel to remove the provisional row. Unsaved edits are not copied, and the originals keep their shortcuts.

Use a folder or text row's menu to change its title color. Choose a color on the wheel or enter a hex value, then select **Apply**. A text without its own color uses its current folder's color. A custom text color stays with the text when you move or duplicate it; use **Use folder color** or **Use default color** to remove it. Only titles in the Settings Library change.

### Importing a file

**Open text file…** reads a file of up to 1 MB (1,048,576 bytes). The file must be UTF-8 unless it starts with a UTF-8, UTF-16 or UTF-32 byte order mark. The text opens as an unsaved draft. Select **Save text** to keep it. TypeThat stores a copy, so later changes to the file are not picked up. It keeps only the file name, not the folder path, to show where the text came from. An icon in the list marks texts as typed or imported, and edits and duplicates keep that marker.

### Move your library to another PC

In the Library, select **Actions** > **Export library…**. Save a new `.typethat` file, move it to the other PC and select **Actions** > **Import library…** there. The file is unencrypted and anyone with access can read your saved texts. It includes typing settings, folders (including empty ones), and title colors, but not unsaved edits or the PC's picker shortcut. Older uncolored exports still import; exports with title colors require a build that supports them.

Import adds to the destination library without replacing existing texts. A differing version of an existing text is added as an **imported copy**. Unavailable shortcuts are left unassigned, and folder name or color conflicts are reported. If an imported folder matches an existing folder's identity, the existing name and color are kept. This is separate from **Open text file…**, which opens a single text file as a draft.

### Known limitations

- Stopping is best effort. TypeThat checks the window, the focused field and your input between characters, but it cannot recall a character Windows has already accepted, so one queued character can still reach a newly focused field.
- What a typed key does is up to the destination app. Code editors may add indentation or closing brackets, and some fields treat <kbd>Enter</kbd> as submit.
- The library is a plain JSON file. Don't store passwords or secrets in it.
- After you save a text or folder change, the library uses format version 3, which earlier development builds of TypeThat cannot read.

## Architecture

| Component | Path | Role |
|---|---|---|
| Module interface (C++) | [`TypeThatModuleInterface`](/src/modules/TypeThat/TypeThatModuleInterface/dllmain.cpp) | Runner module. Registers the picker shortcut through `GetHotkeyEx`, starts the app on demand, forwards events and opens Settings. Disabled by default. |
| App (WinUI 3) | [`TypeThat.UI`](/src/modules/TypeThat/TypeThat.UI) | `WinUI3Apps\PowerToys.TypeThat.exe`. Background broker and quick picker. Registers saved-text shortcuts with `RegisterHotKey`. |
| Core | [`TypeThat.Core`](/src/modules/TypeThat/TypeThat.Core) | Library model and validation, atomic `LibraryStore`, `PlaybackEngine` pacing, `DestinationInputPolicy`, `TextFileImport`. No Win32 dependencies. |
| Windows input | [`TypeThat.Windows`](/src/modules/TypeThat/TypeThat.Windows) | `WindowsPlaybackTarget` (UI Automation capture and checks, `SendInput`), `InputInterruptionMonitor`, `TextShortcutRegistry`. |
| Settings | [`TypeThatPage.xaml`](/src/settings-ui/Settings.UI/SettingsXAML/Views/TypeThatPage.xaml), [`TypeThatViewModel.cs`](/src/settings-ui/Settings.UI/ViewModels/TypeThatViewModel.cs), [`TypeThatSettings.cs`](/src/settings-ui/Settings.UI.Library/TypeThatSettings.cs) | Library editor, preview and picker shortcut. Edits `library.json` directly through `TypeThat.Core`. |

Runner and Settings registration: `knownModules` in [`main.cpp`](https://github.com/microsoft/PowerToys/blob/main/src/runner/main.cpp), the `--open-settings=TypeThat` route in [`settings_window.cpp`](https://github.com/microsoft/PowerToys/blob/main/src/runner/settings_window.cpp), `ModuleType.TypeThat`, the Input & Output navigation item and the Quick Access entry.

### Process flow

1. The picker shortcut makes the module signal `Local\PowerToys.TypeThat.ShowPicker`. If the app is not running (single-instance mutex `Local\PowerToys.TypeThat.Internal`), the module starts it non-elevated with `--background`, then forwards the request as `Local\PowerToys.TypeThat.App.ShowPicker`.
2. If any saved text has a shortcut, enabling the module starts the app in the background so those shortcuts are registered. Otherwise no TypeThat process runs until first use.
3. After a save, Settings sends the `LibraryChanged` custom action. The module signals `Local\PowerToys.TypeThat.App.LibraryChanged`, and the app reloads the library and re-registers shortcuts.
4. Disabling the module or exiting Runner signals `Local\PowerToys.TypeThat.Shutdown`.

### Typing pipeline

1. When the app handles a picker request or a saved-text shortcut, capture the foreground window and its focused UI Automation `Edit` or `Document` element. The one exception is Windows Terminal's input control, which is accepted as a `Text` element only when its class is exactly `TermControl` and its provider is the `WindowsTerminal` process; no other `Text` element is accepted, here or in the per-character checks. This happens when the request is handled, not at the physical key press. On a cold start, the app launches first, so the foreground can change in between. Reject TypeThat's own windows, elevated processes, password, disabled or read-only fields, and providers in another session. Classify the destination as terminal, multiline editor, multiline web prompt or single-line.
2. After a text is chosen, restore the destination window. Some apps, such as Windows Terminal, give keyboard focus back to the field a moment later, so check up to 50 times, 20 ms apart, until the same captured field (same window and runtime ID) is focused again. No other field is adopted; if focus doesn't return, the validation in step 3 stops with an error. Then wait for the shortcut keys to be released.
3. Validate the whole text against the destination, then wait for the start delay.
4. For each text element (one user-perceived character): confirm the same window, owner process and focused element runtime ID; stop on <kbd>Esc</kbd> or any user input seen by the low-level keyboard and mouse hooks; then send it with `SendInput`. TypeThat tags its own input so the hooks ignore it.
5. If Windows accepts only part of a `SendInput` batch, release any keys the accepted part left down and stop without retrying. Input Windows already accepted is not retracted.

### Settings and data

- `%LOCALAPPDATA%\Microsoft\PowerToys\TypeThat\settings.json` holds only `activation_shortcut`.
- Saved texts live in `library.json` under `WinUI3Apps\TypeThat.LocalData\` next to the binaries, with `errors.log` for unhandled app exceptions. Version 3 stores `Texts[]` and `Folders[]`. Texts refer to folders by stable ID; no ID means Unfiled. Versions 1 and 2 load without changing the file and are written as version 3 on the next save. Older builds cannot read files saved as version 3. This is a development location; see [Upstream contribution requirements](#upstream-contribution-requirements). The app accepts `--data-directory <path>` to use another folder.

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

- `src\modules\TypeThat\TypeThat.UnitTests` covers destination policy, input encoding, storage, pacing, cancellation and shortcuts. From the repository root, run `vstest.console.exe "$Platform\Debug\tests\TypeThat.UnitTests\TypeThat.UnitTests.dll"`.
- `src\settings-ui\Settings.UI.UnitTests` holds the TypeThat view model tests and the settings serialization round trip. Run `vstest.console.exe "Debug\$Platform\tests\SettingsTests\net11.0-windows10.0.26100.0\Settings.UI.UnitTests.dll" /TestCaseFilter:"FullyQualifiedName~TypeThat"`.

`TypeThat.FuzzTests` contains library and text-file import fuzz targets plus a local smoke test. It is not registered with OneFuzz.

### Debugging

- Start `PowerToys.exe` from your build's `Debug` folder, enable TypeThat and press the picker shortcut. Attach to `PowerToys.TypeThat.exe` for the app, or to `PowerToys.exe` for the module interface.
- App exceptions go to `errors.log` in the data folder.
- [`Start-TypeThatLocal.ps1`](/src/modules/TypeThat/Scripts/Start-TypeThatLocal.ps1) (PowerShell 7) starts the app minimized without Runner. Pass `-Platform $Platform` to pick the build. In this mode the picker shortcut is fixed to <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>.
- Typing tests take over the keyboard and foreground window. Run them in a VM or on an isolated desktop, not on a desktop you are working on.
- Native settings code resolves `%LOCALAPPDATA%` with `SHGetKnownFolderPath`, so overriding the `LOCALAPPDATA` environment variable does not isolate a test from your real settings. Back them up and restore them afterwards.

## Upstream contribution requirements

[Creating a new PowerToy](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/development/new-powertoy.md) expects the following of any new module. TypeThat does not meet them yet:

- Move the library and `errors.log` to a per-user folder such as `%LOCALAPPDATA%\Microsoft\PowerToys\TypeThat\`. The install folder is not writable for standard users.
- Group Policy: `ModuleGpoHelper` returns `Unavailable` for TypeThat and there is no ADMX policy. See [GPO](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/processes/gpo.md).
- Installer and signing: no WiX component or ESRP signing entries. See [Installer](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/core/installer.md).
- [Shortcut conflict detection](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/core/settings/settings-implementation.md#shortcut-conflict-detection): `TypeThatViewModel` reports the picker shortcut, but saved-text shortcuts are registered by the app with `RegisterHotKey` and are not in the conflict list.
- A `UITest.Next` suite ([UI tests](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/development/ui-tests.md)).
- `OneFuzzConfig.json` for the fuzz project ([Fuzzing tests](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/tools/fuzzingtesting.md#step-3-configure-onefuzzconfigjson)).
- An out-of-box experience (OOBE) page, plus module icon and images from the design team.
- Telemetry and Desired State Configuration (DSC): neither exists. Adding telemetry events also requires entries in [`DATA_AND_PRIVACY.md`](https://github.com/microsoft/PowerToys/blob/main/DATA_AND_PRIVACY.md).
- Microsoft Learn documentation, written by the PowerToys team at merge time.
