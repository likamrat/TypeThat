# TypeThat

TypeThat types saved text into the active app at a set pace. You keep a library of texts in PowerToys Settings, click into a field in another app, and press a shortcut. TypeThat then types the text one character at a time until it finishes or you stop it.

Status: not part of any PowerToys release. TypeThat has no installer, signing, Group Policy or Microsoft Learn page. See [Upstream contribution requirements](#upstream-contribution-requirements).

## Contents

- [Using TypeThat](#using-typethat)
  - [Pick a text](#pick-a-text)
  - [Pause and resume](#pause-and-resume)
  - [Type a text in parts](#type-a-text-in-parts)
  - [Type as you press keys](#type-as-you-press-keys)
  - [What gets typed](#what-gets-typed)
  - [Settings](#settings)
  - [Organize saved texts](#organize-saved-texts)
  - [Add text files](#add-text-files)
  - [Find files in OneDrive](#find-files-in-onedrive)
  - [Back up or move your library](#back-up-or-move-your-library)
  - [Find logs and report a problem](#find-logs-and-report-a-problem)
  - [Known limitations](#known-limitations)
- [Architecture](#architecture)
  - [Process flow](#process-flow)
  - [Typing pipeline](#typing-pipeline)
  - [Settings and data](#settings-and-data)
  - [Logging](#logging)
- [Build and test](#build-and-test)
  - [Debugging](#debugging)
- [Upstream contribution requirements](#upstream-contribution-requirements)

## Using TypeThat

1. Open **PowerToys Settings > Input & Output > TypeThat** and turn on **Enable TypeThat**.
2. Enter a title and the text to type in the editor. To start another text, select **New text** at the top of the editor. To change a saved text, select it in **Saved texts**. A new text appears in the list marked **Unsaved**, and its title follows the editor until you save.
3. Adjust the typing speed, natural pauses and delay before typing. Type a speed in the box next to the slider or drag the slider. A typed speed outside 20 to 1,000 changes to the nearest limit. Clear the delay to use 0 seconds. Each saved text keeps its own values. The line under **Typing options** shows about how long typing takes, including the delay, and updates as you edit.
4. Optionally, assign a keyboard shortcut that types this text directly. If the picker, another saved text, another PowerToys utility, Windows or another app already uses it, Settings says which one under the shortcut. Of these, you can save only a shortcut that another PowerToys utility uses, and that utility might act on it instead.
5. Select **Preview typing** to try the text inside the Settings page. Preview uses what is in the editor when you select it, saved or not, including the delay before typing. Edits made while it plays apply when you resume it or start it again. You can also pause the preview, as described below. Turning off **Enable TypeThat** stops a running preview and keeps your draft. When a preview finishes, the status bar shows how long it took, and **Typing preview** keeps that time under its name until you start another preview or change the text or its options. Compare it with the estimate under **Typing options**.
6. Select **Save text** at the bottom of the editor, or press <kbd>Ctrl</kbd>+<kbd>S</kbd>. The picker and saved-text shortcuts use only saved texts and values.
7. In another app, click a text field and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. Search the picker by name or content, choose a text and press <kbd>Enter</kbd> or select **Type selected text**. Or press that text's own shortcut to skip the picker.

Saved-text shortcuts keep working after Settings closes and after PowerToys restarts, as long as the module is enabled.

Settings reports results in a bar below **Saved texts** and the editor. When an action finishes, such as saving a text, its confirmation closes after about 5 seconds unless you point at it or move focus to it. A confirmation with a button, such as **Show in folder** after you export logs, stays for about 7 seconds. Warnings and errors stay until you close them.

To see more of a long text, drag the grip under **Text to type** or **Typing preview**, or press <kbd>Tab</kbd> to reach it and use the <kbd>Up</kbd> and <kbd>Down</kbd> arrow keys. Each box stops at a maximum height, and longer text scrolls. The sizes reset when you reopen Settings.

### Pick a text

The picker follows the PowerToys theme, and its **PowerToys Settings** button opens the TypeThat page. From the top, it lists:

1. Pinned texts, in the order you pinned them.
2. The 5 texts you used last.
3. Under **All texts**, your folders and texts in the same order as **Saved texts** in Settings, then the texts with no folder.

Pinned and recent texts show their folder name in gray.

- To pin a text, right-click it, or select it and press <kbd>Shift</kbd>+<kbd>F10</kbd>, and choose **Pin to top**. A pin icon marks it until you choose **Unpin from top**.
- Each time TypeThat types a text, from the picker, with its own shortcut or by resuming it, the text moves to the top of the recent texts, even if you stop or pause it partway.

Folders in the picker work like **Saved texts** in Settings:

- Select a folder, or press <kbd>Enter</kbd> or <kbd>Right</kbd> on it, to show its texts. Select it again, or press <kbd>Enter</kbd> or <kbd>Left</kbd>, to hide them. <kbd>Left</kbd> on a text in a folder moves to the folder.
- The number beside a folder counts its texts. An open folder lists all of them, so a pinned or recent text also appears in its folder.
- The picker remembers which folders are open.
- Folders and titles have the colors you chose in Settings.

Search matches text titles and contents, and folder names. Results are grouped under their folders, with texts that have no folder last, and a folder whose name matches lists all its texts. Within each group, pinned and recent texts come first.

The first nine texts in the picker show a number, counting from the top; folders don't get one. Press that number to type the text right away. This works while the search box is empty or a text in the list has focus. Once you type in the search box, numbers go into the search.

Pins, recent texts and open folders are kept for this PC in `picker.json`, next to `library.json`. Backups don't include them. Deleting a text removes it from the pinned and recent texts, and copies of a text start unpinned.

### Pause and resume

To stop typing, press <kbd>Esc</kbd>. Pressing any other key, clicking or scrolling the mouse, or switching to another window or field pauses typing instead. That key or click still reaches the app.

To resume, click the field to continue in and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. The picker shows **Typing paused** above the list, with how many characters were typed. Each tab counts as four characters. Select **Resume**, or press the paused text's own shortcut instead of opening the picker. TypeThat checks the field as it does before any text, waits the delay before typing, then types the rest. Choosing a text in the picker starts it from the beginning.

TypeThat remembers one paused text until you press <kbd>Esc</kbd>, start a text from the beginning, close the **Typing paused** bar, change that text's content or exit PowerToys.

To try pausing before you type into another app, use **Preview typing** in Settings. While the preview plays or is paused, the **Typing preview** card lists these keys under its name.

- To pause, press <kbd>Space</kbd>, select **Pause preview**, click the preview box or press another key in it. Pausing before any text appears stops the preview.
- To resume, press <kbd>Space</kbd> or select **Resume preview**. It waits the delay, then types the rest after the last character shown.
- To stop, select **Stop preview** or press <kbd>Esc</kbd> anywhere in the card.

<kbd>Space</kbd> works wherever focus is in the card, including on its buttons. <kbd>Tab</kbd> and modifier keys such as <kbd>Shift</kbd> don't pause the preview, so you can still move focus with the keyboard.

If you change **Text to type** after the preview starts, it can't resume, and the next preview starts from the beginning. The finished time leaves out the time the preview was paused, counted until typing continues after the delay, and says how long that was.

### Type a text in parts

To type a text a part at a time, put `[end]` on a line by itself between the parts. A presenter can type part 1, talk about it, then type part 2. The **Text to type** card shows this tip under its name. A text without such a line types in one run, and blank lines are typed as usual.

```text
Thanks for joining the call. Today we'll cover:
[end]
1. Your goals for the quarter
[end]
2. A short product demo
```

TypeThat never types the `[end]` lines. Each part keeps the line break before its `[end]` line, so the next part starts on a new line. Case and spaces around `[end]` don't matter. An `[end]` line at the start or end of the text, or two in a row, adds no empty part. The line under **Typing options** shows how many parts the text has, and its time includes the delay before each part.

- To type the next part, press the text's shortcut or choose the text in the picker. Each part waits the delay before typing, unless the text types as you press keys.
- Between parts, the picker shows **Part 2 of 4 next** above the list. Select **Type part 2** to type it, or **Back** to go back one part without typing.
- To go back one part from another app, press the text's shortcut with <kbd>Shift</kbd> added, such as <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>1</kbd> for <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>1</kbd>. This works only when the text's shortcut has no <kbd>Shift</kbd> and nothing else uses the combination. Another saved text can still take it as its own shortcut. When it works, the tooltip on **Back** shows it.

Pausing works within a part:

- The picker shows **Part 2 of 4 paused**. **Resume** or the text's shortcut types the rest of that part.
- Choosing the text in the picker types that part again from its start.
- <kbd>Esc</kbd> stops the part, and the next part to type is the same one, from its start. <kbd>Esc</kbd> in the first part starts the text over.

TypeThat goes back to the first part after it types the last one, and when you close the bar, start another text, change the text's content or exit PowerToys. **Preview typing** types all the parts in one run, without the `[end]` lines.

### Type as you press keys

To type a text at your own pace, turn on **Type as I press keys** under **Typing options** and save the text. Each key you press then types the next character of the text in place of the key you pressed. Speed, natural pauses and the delay before typing don't apply, so Settings dims them, and the line under **Typing options** reads **Typing follows your key presses.**

Start the text from the picker or with its shortcut. Nothing is typed until you press a key:

- Letters, numbers, punctuation, <kbd>Space</kbd>, <kbd>Enter</kbd>, <kbd>Tab</kbd> and <kbd>Backspace</kbd> each type the next character. A tab in the text, typed as four spaces, takes one key press.
- <kbd>Shift</kbd>, <kbd>Caps Lock</kbd> and the other modifier and lock keys do nothing on their own.
- <kbd>Esc</kbd> stops typing.
- Other keys, such as the arrow keys or a key pressed with <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd>, pause typing, and so do mouse clicks and switching to another window or field. That key or click still reaches the app.
- If you don't press a key for 30 seconds, typing pauses.

The keys that type the text never reach the app. Once the last character is typed, or typing stops or pauses, your keys work as usual again. To continue a paused text, resume it from the picker or with its shortcut, as described in [Pause and resume](#pause-and-resume). Typing continues with your next key press.

**Preview typing** works the same way inside Settings. While the preview waits for keys, **Typing preview** says to press any key to type the next character, or <kbd>Esc</kbd> to stop. Typing keys pressed anywhere in the card type into the preview box, including <kbd>Tab</kbd>, so focus stays in the card until the preview ends. To stop, press <kbd>Esc</kbd> or select **Stop preview**. This preview doesn't pause.

With a text in parts, your key presses type one part at a time. The text's shortcut or the picker starts the next part without a delay, and your key presses type it. Once the part is typed, your keys work as usual until you start the next part. <kbd>Esc</kbd>, pausing, **Resume** and **Back** work as described in [Type a text in parts](#type-a-text-in-parts). The line under **Typing options** shows the number of parts, such as **In 3 parts. Typing follows your key presses.**

Saving a text with **Type as I press keys** on writes the library in format version 4. TypeThat builds without this option can't open that library or a backup exported from it. To write version 3 again, turn the option off for every text and save.

### What gets typed

- Plain Unicode text. Fonts, colors and syntax highlighting come from the app you type into.
- No final <kbd>Enter</kbd> is added. What any typed key does in the destination app is up to that app.
- Line breaks only in fields TypeThat recognizes as multiline: native Windows multiline edit controls (sent as <kbd>Enter</kbd>) and web text boxes that declare themselves multiline (sent as <kbd>Shift</kbd>+<kbd>Enter</kbd>). Terminals, Visual Studio Code and any other field are treated as single-line, and a text with line breaks is refused before the first character.
- Tabs are typed as four spaces. A <kbd>Tab</kbd> key press moves focus between controls in most apps, so TypeThat never types one.

TypeThat types into the field that has keyboard focus. That can be a text box in a Windows app, or a text box or rich text editor, such as a chat box, on a web page or in an Electron or WebView2 app. TypeThat refuses administrator windows, password fields, and read-only or disabled fields. It never falls back to pasting, does not read or write the clipboard, and has no macros.

### Settings

| Setting | Default | Allowed values |
|---|---|---|
| Keyboard shortcut to open the text picker | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd> | Must include <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd> |
| Typing speed (per text) | 50 words per minute | 20 to 1,000 |
| Natural pauses (per text) | On | Varies each delay by ±25% and pauses longer after `. , ! ?` and line breaks |
| Delay before typing (per text) | 2 seconds | 0 to 10 seconds |
| Type as I press keys (per text) | Off | When on, each key you press types the next character, and speed, natural pauses and the delay don't apply |
| Keyboard shortcut for this text (optional) | None | <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd> plus a letter, number or F1 to F24. One text per shortcut. <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd> and the picker shortcut are reserved |

The 50-word-per-minute default is rounded from [a large keyboard-transcription study](https://userinterfaces.aalto.fi/136Mkeystrokes/) that reported a mean of 51.56. It is a starting pace, not a speed that represents everyone.

Speed counts five characters per word. At 1,000 words per minute with natural pauses off, TypeThat waits 12 milliseconds between characters. The time shown under **Typing options** uses the same pace and the average length of natural pauses, so a run can take a little more or less time.

Unsaved edits affect only **Preview typing**. Settings asks before it discards unsaved edits when you switch texts, start a new one or close the window. Drafts are not recovered after a crash or shutdown.

Settings asks before you save a title that another text in the same folder already uses. Titles match regardless of case and surrounding spaces, and texts with no folder are compared with each other. **Replace** saves your editor contents, options and shortcut in place of the other text. **Cancel** keeps your draft and changes nothing. If more than one text already has that title, choose a different one.

### Organize saved texts

**Saved texts** lists folders first, then texts with no folder. Select a folder to expand or collapse it; the number beside it counts its saved texts. A new text starts in the folder you last selected, or in the folder of the selected text.

Choose **Actions** > **New empty folder** to create a folder. Folder names can be up to 80 characters, and two folders can't share a name, regardless of case.

To file a text, open the **Folder** menu in the editor. The current folder has a checkmark. Choose another folder, or choose **Remove from folder**, then select **Save text**. A text with no folder shows **No folder**.

You can also drag a text onto a folder, and drag texts and folders into the order you want. See [Change the order](#change-the-order).

Right-click a text, or select it and press <kbd>Shift</kbd>+<kbd>F10</kbd>, for these commands:

- **Rename** saves the new title right away, keeping any other unsaved edits in the editor. It won't accept a title another text in the same folder already uses. For an unsaved text, it changes only the draft.
- **Duplicate** adds an unsaved copy with its title ready to edit. Select **Save text** to keep it.
- **Move to folder** moves the text right away, to the end of that folder.
- **Move up** and **Move down** move the text one place within its folder, or within the texts with no folder.
- **Duplicate to folder** starts an unsaved copy in the folder you choose.
- **Change title color** sets the color of its title in **Saved texts** and the picker.
- **Delete** asks before removing the text. For an unsaved text, it discards the draft.

Each command applies to the row you right-clicked, even when a different text is open in the editor. Title changes you type in the editor show in the list right away and are saved when you select **Save text**.

Right-click a folder for **Duplicate folder…**, **Rename folder**, **Move up**, **Move down**, **Change folder color…** and **Delete folder**. **Duplicate folder…** asks for a name, then copies every saved text in the folder; unsaved edits aren't copied. Deleting a folder moves its texts to Unfiled, the list of texts with no folder, and keeps their contents, options and shortcuts. Copies of texts never take the original's keyboard shortcut.

#### Change the order

Folders and texts stay in the order you put them in. A new folder or text goes at the end of its list.

- **Move a text:** drag it over the top or bottom half of another text. A line shows where it goes, and the label beside the pointer says **Move here**. If that text is in another folder, the label names the folder, and your text moves into that folder too.
- **Move a text into a folder:** drop it on the folder row, which is outlined while you drag. You can drop a text on a folder whether it's open or closed; the text goes to the end of the folder, and the folder stays as it was.
- **Take a text out of a folder:** drop it beside a text with no folder, or on the empty space below the list.
- **Move a folder:** drag it over the top or bottom half of another folder. Dropping it below the last text of an open folder puts it after that folder. Folders always stay above texts with no folder.
- **Use the keyboard:** select a text or folder and press <kbd>Alt</kbd>+<kbd>Up</kbd> or <kbd>Alt</kbd>+<kbd>Down</kbd>. A text moves within its folder.

Clear the search to change the order. A text with unsaved edits can't be dragged; save it first, or use **Move to folder**, which asks before discarding the edits.

The order is saved in the library file, so backups and libraries in OneDrive keep it. Search results and the picker follow it.

#### Search

The search box matches folder names and text titles and contents. Selecting a folder result clears the search and opens the folder. Text results show where the text came from (**Entered in TypeThat** or **From file**) and its folder. The picker shows the same folders and title colors, as described in [Pick a text](#pick-a-text).

#### Title colors

Choose **Change folder color…** or **Change title color**, pick a color on the wheel or enter a hex value, and select **Apply**. The change is saved right away. A text with no color of its own uses its folder's color, and keeps its own color when you move or duplicate it. To remove a text's own color, open the dialog again and select **Use folder color**, or **Use default color** if its folder has no color. If a color would be hard to read on the current theme, **Saved texts** and the picker show a lighter or darker shade of it.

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

### Find logs and report a problem

TypeThat writes all its logs to `%LOCALAPPDATA%\Microsoft\PowerToys\TypeThat`.

The logs record what TypeThat did and why something failed:

- How many texts it loaded.
- Why typing paused or stopped.
- The error type and stack trace when something breaks.

They never contain your saved texts, titles, folder names or file names. A text appears only as its ID.

To report a problem:

1. On the TypeThat page in Settings, under **Troubleshooting**, select **Export logs** and save the zip file. It contains only TypeThat's log files, not your saved texts.
2. To find the file, select **Show in folder** on the message that confirms the export.
3. [Open an issue](https://github.com/likamrat/TypeThat/issues) and attach the zip file. Say which TypeThat release you use, what you did and what happened.

If the Settings page doesn't open, do one of these instead:

- Zip the TypeThat folder yourself.
- Right-click the PowerToys icon in the notification area and choose **Report Bug**. It saves a zip file to your desktop that also includes the logs and settings of the rest of PowerToys.

### Known limitations

- If you stop or pause typing partway, or switch to another window, the character being typed at that moment can still appear, sometimes in the other window.
- Windows Terminal, Visual Studio Code, web rich text editors that don't declare themselves multiline, and fields TypeThat doesn't recognize accept single-line text only. A text with line breaks is refused before the first character.
- TypeThat refuses administrator windows, password fields, and read-only or disabled fields.
- With **Type as I press keys** on, a key pressed with <kbd>Ctrl</kbd> or <kbd>Alt</kbd> pauses typing instead of typing the next character. This includes keys typed with <kbd>AltGr</kbd> on keyboard layouts that use it.
- Another PowerToys page may say a shortcut is used by the system when a saved text uses it.

## Architecture

| Component | Path | Role |
|---|---|---|
| Module interface (C++) | [`TypeThatModuleInterface`](/src/modules/TypeThat/TypeThatModuleInterface/dllmain.cpp) | Runner module. Registers the picker shortcut through `GetHotkeyEx`, starts the app on demand, forwards events and opens Settings. Disabled by default. |
| App (WinUI 3) | [`TypeThat.UI`](/src/modules/TypeThat/TypeThat.UI) | `WinUI3Apps\PowerToys.TypeThat.exe`. Background broker and quick picker. Registers saved-text shortcuts with `RegisterHotKey`. |
| Core | [`TypeThat.Core`](/src/modules/TypeThat/TypeThat.Core) | Library model, folders and validation, `ActiveLibraryStore` (the locked library file Settings and the app share), `TextLibraryBundle` (`.typethat` export and import) and `TextLibraryMerge`, `PlaybackEngine` pacing and key-driven typing, `TypingPlan` (tabs typed as spaces and the time estimate), `TypingTimer` (preview time without pauses), `TextParts` and `PartPosition` (typing in parts), `TextShortcutConflict`, `DestinationInputPolicy`, `TextFileImport`. No Win32 dependencies. |
| Windows input | [`TypeThat.Windows`](/src/modules/TypeThat/TypeThat.Windows) | `WindowsPlaybackTarget` (UI Automation capture and checks, `SendInput`), `InputInterruptionMonitor`, `TextShortcutRegistry`. |
| Settings | [`TypeThatPage.xaml`](/src/settings-ui/Settings.UI/SettingsXAML/Views/TypeThatPage.xaml), [`TypeThatViewModel.cs`](/src/settings-ui/Settings.UI/ViewModels/TypeThatViewModel.cs), [`TypeThatSettings.cs`](/src/settings-ui/Settings.UI.Library/TypeThatSettings.cs) | Saved texts list and editor, **Add files** and **Add folder** pickers, OneDrive folder lookup, backups, preview and picker shortcut. |

Runner and Settings registration: `knownModules` in [`main.cpp`](https://github.com/microsoft/PowerToys/blob/main/src/runner/main.cpp), the `--open-settings=TypeThat` route in [`settings_window.cpp`](https://github.com/microsoft/PowerToys/blob/main/src/runner/settings_window.cpp), `ModuleType.TypeThat`, the Input & Output navigation item and the Quick Access entry.

### Process flow

1. The picker shortcut makes the module signal `Local\PowerToys.TypeThat.ShowPicker`. If the app is not running (single-instance mutex `Local\PowerToys.TypeThat.Internal`), the module starts it non-elevated with `--background`, then forwards the request as `Local\PowerToys.TypeThat.App.ShowPicker`.
2. If any saved text has a shortcut, enabling the module starts the app in the background. Otherwise no TypeThat process runs until first use.
3. After a save, Settings sends the `LibraryChanged` custom action. The module signals `Local\PowerToys.TypeThat.App.LibraryChanged`, and the app reloads the library and its shortcuts. The app also rereads the library every 5 seconds while it runs, in case a signal was missed.
4. Disabling the module or exiting Runner signals `Local\PowerToys.TypeThat.Shutdown`.

### Typing pipeline

1. When the app handles a picker request or a saved-text shortcut, capture the foreground window and the UI Automation element that has keyboard focus (`AutomationElement.FocusedElement`), which must be inside that window. Don't search the window for a focused element instead: in apps that host web content, such as WebView2 and Electron apps, the content's root `Document` can also report keyboard focus, and it's read-only. `DestinationInputPolicy.CheckFocusedField` decides whether the element takes text, here and in the per-character checks:
   - An `Edit` or `Document` element is accepted unless it is read-only. Its Value pattern decides when it has one. A native edit control (`Edit`, `RichEdit*` or a WinForms text box) is also read-only when its window has the `ES_READONLY` style, because a multiline one has no Value pattern. An element without a Value pattern is also read-only when its MSAA state includes `STATE_SYSTEM_READONLY` or its Text pattern reports the read-only attribute for its whole text.
   - Windows Terminal's input control is accepted as a `Text` element only when its class is exactly `TermControl` and its provider is the `WindowsTerminal` process. No other `Text` element is accepted.
   - Chromium (browsers, Electron and WebView2 apps) exposes an editable region without a textbox role, such as a `contenteditable` chat box, as another control type. Such an element is accepted when its framework is `Chrome` and it supports the Text pattern; Chromium doesn't offer the Text pattern on regions that can't be edited. The same read-only checks apply.

   This happens when the request is handled, not at the physical key press. On a cold start, the app launches first, so the foreground can change in between. Reject TypeThat's own windows, elevated processes, password, disabled or read-only fields, and providers in another session. Classify the destination as terminal, multiline editor, multiline web prompt or single-line.
2. After a text is chosen, restore the destination window. Some apps, such as Windows Terminal, give keyboard focus back to the field a moment later, so check up to 50 times, 20 ms apart, until the same captured field (same window and runtime ID) is focused again. No other field is adopted; if focus doesn't return, the validation in step 3 stops with an error. Then wait for the shortcut keys to be released.
3. Validate the whole text against the destination, then wait for the start delay. A key-driven text has no delay; see step 7.
4. For each text element (one user-perceived character): confirm the same window, owner process and focused element runtime ID; stop on <kbd>Esc</kbd>, and pause on any other user input seen by the low-level keyboard and mouse hooks or when the window or field changes; then send it with `SendInput`. TypeThat tags its own input so the hooks ignore it.
5. If Windows accepts only part of a `SendInput` batch, release any keys the accepted part left down and stop without retrying. Input Windows already accepted is not retracted.
6. A pause keeps the text ID, its content and the number of text elements typed, in memory only. Resuming from the picker or the text's shortcut runs steps 1 to 4 again for the field focused at that moment, validates only the rest of the text and skips the typed elements. Positions count elements of the text as typed, with each tab already turned into four spaces. A change to the text's content, <kbd>Esc</kbd> or starting any text from the beginning discards the pause.
7. For a text with `KeyDriven` set, `InputInterruptionMonitor` runs in key-driven mode and `PlaybackEngine` waits for a key press before each text element instead of pacing itself, except for the spaces after the first that a tab becomes. The keyboard hook swallows a typing key (a character key, <kbd>Space</kbd>, <kbd>Enter</kbd>, <kbd>Tab</kbd> or <kbd>Backspace</kbd> without <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd>) and its release, and releases a semaphore that holds up to 16 waiting presses. The hook only records the key; the playback thread runs the step 4 checks and calls `SendInput`. Modifier and lock keys pass through and are ignored, <kbd>Esc</kbd> stops, and any other key or click passes through and pauses. If no key comes for 30 seconds, typing pauses with reason `Idle`. The hooks are released when the run ends, however it ends.
8. `TextParts.Split` splits a text at lines that contain only `[end]`. The app types one part per run as its own text, so validation, the delay and pause positions apply to that part. `PartPosition` keeps the ID, content and next part of one text in memory, beside the pause, and is discarded with the same changes or after the last part. `TextShortcutRegistry` registers <kbd>Shift</kbd> plus the shortcut of each text in parts, after all texts' own shortcuts, and skips a combination that is already taken. For a key-driven text in parts, each run waits for key presses only until its part is typed; after that, the hooks are released and keys reach the app until the next part starts.

### Settings and data

- `%LOCALAPPDATA%\Microsoft\PowerToys\TypeThat\settings.json` holds only `activation_shortcut`.
- Saved texts live in `library.json` under `WinUI3Apps\TypeThat.LocalData\` next to the binaries. Version 3 stores `Texts[]` and `Folders[]`. Version 4 adds `KeyDriven` to texts, written only when `true`, and a save writes version 4 only when a text has it; otherwise it writes version 3, so builds without key-driven typing can still open the file. The same applies to `.typethat` exports. Texts refer to folders by stable ID; no ID means Unfiled. The array order is the library order: Settings and the picker list folders in `Folders[]` order and each folder's texts, and then the Unfiled texts, in `Texts[]` order. Reordering changes only the arrays, so it needs no format change. Texts and folders can have an optional `TitleColor` (`#RRGGBB`). Unknown members are rejected. Versions 1 and 2 load without changing the file and are written as version 3 or 4 on the next save. This is a development location; see [Upstream contribution requirements](#upstream-contribution-requirements). The app accepts `--data-directory <path>` to use another folder.
- `picker.json` beside the local library holds the picker's `Pinned` and `Recent` text IDs and its open folders' IDs in `Expanded` (`PickerState`). `PickerLayout` builds the picker's rows and groups from it. Only the app writes it. It belongs to the PC, so it isn't part of the library format or exports. A missing or damaged file loads as empty, and the app drops IDs of texts and folders that no longer exist when it loads the library. Settings and the picker shade title colors with the same `TitleColor.Readable` contrast rule.
- `library.lock` beside the library is a file lease that Settings holds while it reads and saves. A save is refused if the library changed since Settings read it. The picker reads without the lease, because a save replaces the file in one step.
- A library export (`.typethat`) is JSON of the form `{ "Format": "TypeThat.Library", "Version": 1, "Library": { ... } }`. `TextLibraryBundle` validates the whole file and limits it to 64 MB, 10,000 texts and 10,000 folders. `TextLibraryMerge` adds incoming texts by ID, gives changed texts a derived ID so a repeated import adds nothing new, and drops shortcuts that are taken or can't be registered.

### Logging

Every TypeThat log line has the form `TypeThat <event> key=value ...`, and every log file is under `%LOCALAPPDATA%\Microsoft\PowerToys\TypeThat`. `TypeThatLog.Event` and `TypeThatLog.Failure` in `TypeThat.Core` build the lines, so values stay single tokens and exceptions are written the same way everywhere. Each writer keeps one file per day in a folder per version.

- The app writes through `ManagedCommon.Logger`, which adds the time, level and caller and deletes the folders of other versions.
- The Settings page runs in the PowerToys Settings process, whose `ManagedCommon.Logger` writes to `Settings\Logs`, so the page writes through `TypeThatLogFile` in `TypeThat.Core` instead. It uses the same entry format, in its own `Settings_<date>.log` file in the app's version folder. Writes are serialized and appended, and a failed write is ignored.
- The module interface writes through the native `Logger`. It keeps its own `ModuleInterface\Logs` folder, because `LoggerHelpers::init_logger` deletes every other folder beside its version folder, and the native and managed version folders have different names.

**Export logs**, under Troubleshooting on the Settings page, calls `TypeThatLogExport.Export`. It zips only the `.log` files under `TypeThat\Logs` and `TypeThat\ModuleInterface\Logs`, so saved texts, backups and `settings.json` are never included. It writes to a temporary file and moves it into place, and it opens each log with shared access because the writers keep their files open. The "Logs exported." message has a **Show in folder** button that runs `explorer.exe /select,"<zip path>"`, so File Explorer opens with the zip selected. The message closes after 7 seconds instead of the usual 5, so there's time to reach the button. Like other messages, it stays open while the pointer is over it or focus is inside it.

| Process | Folder under `%LOCALAPPDATA%\Microsoft\PowerToys` | Initialized by |
|---|---|---|
| App (`PowerToys.TypeThat.exe`) | `TypeThat\Logs\<version>\Log_<date>.log` | `App` constructor |
| Settings page | `TypeThat\Logs\<version>\Settings_<date>.log` | `TypeThatPage.PageLog` |
| Module interface (in Runner) | `TypeThat\ModuleInterface\Logs\<version>\log_<date>.log` | `LoggerHelpers::init_logger` |

Levels:

- Error: an operation failed or an exception went unhandled. The entry includes the exception.
- Warning: TypeThat refused or skipped something and carried on, such as a destination it won't type into or a skipped import file.
- Info: lifecycle events and the result of a user action.

Events:

| Event | Fields |
|---|---|
| `app.start`, `app.exit` | `version`, `pid`, `background`, `minimized`, `defaultData` |
| `module.load`, `module.enable`, `module.disable`, `app.launch` | `version` on load |
| `library.load`, `library.save` | `texts`, `folders`; `shortcuts` on save and in the app |
| `library.import`, `library.import.skip`, `library.export` | `kind`, counts per outcome, `reason` |
| `logs.export` | `files`: the number of log files in the zip |
| `logs.export.reveal` | none; written when **Show in folder** opens File Explorer |
| `onedrive.folder` | `source`: where the Actions menu found the OneDrive folder (`Shell`, `Environment`, `Registry` or `None`); written when it changes |
| `picker.open` | `texts`, `paused` |
| `typing.start` | `source` (`picker`, `resume`, `shortcut` or `preview`), `textId`, `from`, `total`, `wpm`, `mode` (`timed` or `keys`); for a text in parts also `part` and `parts`, with `from` and `total` counting that part |
| `typing.part` | `source` (`picker` or `shortcut`), `textId`, `next`: the part that types next after going back, and `parts` |
| `typing.finish`, `typing.pause`, `typing.stop` | `textId`, `typed`, `reason` (`Idle` when a key-driven text waited 30 seconds for a key), `duration` |
| `typing.refuse` | `textId`, `source`, `reason` (a `TypeThatProblemException.Kind`) |
| `shortcut.register`, `shortcut.set` | `kind` |
| `settings.done` | `result`: the confirmation shown, such as `Saved` or `Deleted` |
| `operation.refused`, `operation.failed` | `operation`: the status message key, native step or lookup that failed, such as `CloudFolders`; failures add the exception |
| `app.unhandled` | `source` (`async`, `xaml`, `domain` or `task`) and the exception |

WinUI ends the process with `0xC000027B`, without raising `Application.UnhandledException`, when an exception escapes an `async void` method such as an event handler. `TypeThatUnhandled` in `TypeThat.Core` watches first-chance exceptions for the runtime's rethrow of such an exception and logs it with `source=async` before the process ends. The app installs it in its `App` constructor. The Settings page installs it from its static constructor and logs only exceptions whose stack passes through TypeThat code, because other pages share the process. It writes the entry to its TypeThat log and the entry's first line to the Settings log, because the exception ends the whole Settings process.

`typed`, `from` and `total` count text elements, not characters. An exception is written as its type, HRESULT, any TypeThat reason or Win32 code, and its stack trace, followed by its inner exceptions.

Privacy: a log line never contains saved text, titles, folder names, file names, paths or exception messages, because any of them can hold user data. The one exception is the module interface's settings parsing errors, whose messages are fixed strings. Log IDs, counts, lengths and reason codes instead. Settings' own unhandled exception handler is shared PowerToys code and also writes the exception message.

The Bug Report Tool copies `%LOCALAPPDATA%\Microsoft\PowerToys`, so its zip includes all three log folders. It doesn't include `WinUI3Apps\TypeThat.LocalData`.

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

- `src\modules\TypeThat\TypeThat.UnitTests` covers destination policy, input encoding, storage, backups and merge, adding text files, picker order and folders, pacing, pausing and resuming, typing in parts, preview timing, cancellation and shortcuts. From the repository root, run `vstest.console.exe "$Platform\Debug\tests\TypeThat.UnitTests\TypeThat.UnitTests.dll"`.
- `src\settings-ui\Settings.UI.UnitTests` holds the TypeThat view model, Saved texts entry and OneDrive folder lookup tests and the settings serialization round trip. Run `vstest.console.exe "Debug\$Platform\tests\SettingsTests\net11.0-windows10.0.26100.0\Settings.UI.UnitTests.dll" /TestCaseFilter:"FullyQualifiedName~TypeThat"`.

`TypeThat.FuzzTests` contains library, backup and text-file import fuzz targets plus a local smoke test. It is not registered with OneFuzz.

### Debugging

- Start `PowerToys.exe` from your build's `Debug` folder, enable TypeThat and press the picker shortcut. Attach to `PowerToys.TypeThat.exe` for the app, or to `PowerToys.exe` for the module interface.
- Logs are in `%LOCALAPPDATA%\Microsoft\PowerToys`; see [Logging](#logging).
- [`Start-TypeThatLocal.ps1`](/src/modules/TypeThat/Scripts/Start-TypeThatLocal.ps1) (PowerShell 7) starts the app minimized without Runner. Pass `-Platform $Platform` to pick the build. In this mode the picker shortcut is fixed to <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>.
- Typing tests take over the keyboard and foreground window. Run them in a VM or on an isolated desktop, not on a desktop you are working on.
- Native settings code resolves `%LOCALAPPDATA%` with `SHGetKnownFolderPath`, so overriding the `LOCALAPPDATA` environment variable does not isolate a test from your real settings. Back them up and restore them afterwards.

## Upstream contribution requirements

[Creating a new PowerToy](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/development/new-powertoy.md) expects the following of any new module. These requirements are open for TypeThat:

- Move the library to a per-user folder such as `%LOCALAPPDATA%\Microsoft\PowerToys\TypeThat\`. The install folder is not writable for standard users.
- Group Policy: `ModuleGpoHelper` returns `Unavailable` for TypeThat and there is no ADMX policy. See [GPO](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/processes/gpo.md).
- Installer and signing: no WiX component or ESRP signing entries. See [Installer](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/core/installer.md).
- [Shortcut conflict detection](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/core/settings/settings-implementation.md#shortcut-conflict-detection): `TypeThatViewModel` reports the picker shortcut. Saved-text shortcuts are registered by the app with `RegisterHotKey` and are not in the conflict list. The Settings editor checks them itself against the picker, other texts and `RegisterHotKey`, and sends `check_hotkey_conflict` to Runner to find other utilities that use them.
- A `UITest.Next` suite ([UI tests](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/development/ui-tests.md)).
- `OneFuzzConfig.json` for the fuzz project ([Fuzzing tests](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/tools/fuzzingtesting.md#step-3-configure-onefuzzconfigjson)).
- An out-of-box experience (OOBE) page, plus module icon and images from the design team.
- Telemetry and Desired State Configuration (DSC): neither exists. Adding telemetry events also requires entries in [`DATA_AND_PRIVACY.md`](https://github.com/microsoft/PowerToys/blob/main/DATA_AND_PRIVACY.md).
- Microsoft Learn documentation, written by the PowerToys team at merge time.
