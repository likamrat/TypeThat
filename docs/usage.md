# Use TypeThat

In Settings, **Learn more about TypeThat** opens the offline guide. **Learn more about typing limits** goes to [What gets typed](#what-gets-typed). If your browser opens the guide at the top instead, select **What gets typed** in **Contents**. **See new versions** opens the TypeThat releases page and needs an internet connection.

## Contents

- [Install or update TypeThat](#install-or-update-typethat)
- [Check for new versions](#check-for-new-versions)
- [Set up your library](#set-up-your-library)
- [Window behavior](#window-behavior)
- [Use the system tray](#use-the-system-tray)
- [Type a saved text](#type-a-saved-text)
  - [Pick a text](#pick-a-text)
  - [Pause and resume](#pause-and-resume)
- [Type a text in parts](#type-a-text-in-parts)
- [Type as you press keys](#type-as-you-press-keys)
- [What gets typed](#what-gets-typed)
- [Settings](#settings)
- [Organize saved texts](#organize-saved-texts)
  - [Change the order](#change-the-order)
  - [Search](#search)
  - [Title colors](#title-colors)
- [Add text files](#add-text-files)
- [Find files in OneDrive](#find-files-in-onedrive)
- [Back up or move your library](#back-up-or-move-your-library)
- [Find logs and report a problem](#find-logs-and-report-a-problem)
- [Uninstall TypeThat](#uninstall-typethat)

## Install or update TypeThat

Check the [supported Windows versions](../README.md#install-typethat), then install TypeThat with WinGet or the installer.

To use WinGet, run this command in a terminal:

```powershell
winget install LiorKamrat.TypeThat
```

WinGet skips the setup screens and uses the default folder, `%LOCALAPPDATA%\Programs\TypeThat`. When it finishes, open **TypeThat** from the Start menu.

To choose the folder or update TypeThat, download the installer from the [releases page](https://github.com/likamrat/TypeThat/releases) and open the `.msi` file. If TypeThat is already installed, setup skips the folder choice.

### New installation

Setup opens on **Ready to install TypeThat**. Select **Install** to use the default folder, `%LOCALAPPDATA%\Programs\TypeThat`.

Before selecting **Install**, you can read the **License notices** or select **Cancel** to install later.

To install somewhere else, select **Change folder**. Enter a path or browse to a folder, then select **Use folder**. To keep the previous path, select **Back** instead.

Check the path before selecting **Install**. Setup adds `TypeThat` to the path unless the folder is already named `TypeThat`. For example, choosing `C:\Tools` installs the app in `C:\Tools\TypeThat`.

The `TypeThat` folder must be new or empty. Choose a location you can write to on a local fixed drive, outside the data folder `%LOCALAPPDATA%\TypeThat`. If setup rejects the path, try a shorter one and avoid links to other folders.

### Existing installation

Setup keeps your installation folder, saved texts and settings. The choice depends on which `.msi` file you open:

- **Update** installs a later version.
- **Install** replaces the app with a different build of the same version.
- **Repair** restores missing or damaged app files when you open the same installer again.

To go back to an older version, [back up your library](#back-up-or-move-your-library) and leave **Keep data** selected when you [uninstall TypeThat](#uninstall-typethat). Install a version that can [read your library format](#type-as-you-press-keys).

### If TypeThat is running

Save your edits first. Setup can't close TypeThat while you have unsaved changes. Select **Close TypeThat** to let setup close the app, or right-click the tray icon, choose **Exit** and select **Check again** in setup. By default, closing Settings only hides it. Choose **Cancel** to try later.

### Open TypeThat

On the last screen of an installation or update, **Open TypeThat** is unchecked by default. Check it before selecting **Finish** to open the app once, or open **TypeThat** later from the Start menu. This choice doesn't change **Start TypeThat when I sign in**.

## Check for new versions

While it's running, TypeThat asks GitHub about once a day if there's a new version. It never downloads or installs one for you.

When there's a new version, **New versions** near the bottom of Settings shows its number, and you get one Windows notification. If you're choosing or typing a text, the notification waits until you've finished. Select the notification, or **See new versions** in Settings, to open the [releases page](https://github.com/likamrat/TypeThat/releases). Your texts and settings stay in place when you [install the new version](#existing-installation).

The request gives GitHub the app's name, TypeThat. It doesn't include your version number, saved texts, settings or logs. As with any website, GitHub can see your IP address.

To stop these checks, turn off **Check for new versions** in Settings. It's on by default. **See new versions** works either way.

If TypeThat can't reach GitHub, it tries again later without showing an error.

## Set up your library

If you don't have a library yet, **Welcome to TypeThat** gives you three choices:

<img src="images/typethat-welcome-light.png" width="600" alt="Welcome to TypeThat with three choices: Copy from folder, Start fresh and Cancel.">

- **Copy from folder** makes a one-time copy of an existing library. Choose the folder containing `library.json`, not a link to it. If `picker.json` is there, TypeThat also copies your pins, recent texts and open folders. If either file is unreadable, nothing is copied. The originals stay unchanged. Later edits don't sync between the two copies.
- **Start fresh** opens the editor with an empty library. If you have a `.typethat` backup, start here and [import it](#back-up-or-move-your-library).
- **Cancel** closes TypeThat without creating a library. Open it again when you're ready.

<img src="images/typethat-initial-light.png" width="720" alt="After Start fresh, Settings shows an empty Saved texts list and a blank Title. Start TypeThat when I sign in is off, and Ctrl+Alt+T opens the picker.">

TypeThat keeps your library in `%LOCALAPPDATA%\TypeThat\Library`. To move your texts and picker preferences to a new PC, exit TypeThat and copy `library.json` and `picker.json` (if present) to a private folder on the new PC. In **Welcome to TypeThat**, choose **Copy from folder** and select that folder. Keep the originals until you've checked your texts.

If TypeThat already has a library folder, it skips library setup. To add texts to that library, use [Import backup](#back-up-or-move-your-library) or [Add files](#add-text-files).

## Window behavior

In Settings, expand **Window behavior** below **Start TypeThat when I sign in**. Each change saves immediately.

<img src="images/typethat-window-defaults-light.png" width="720" alt="Window behavior expanded, with Minimize set to Minimize to taskbar and Close set to Hide in system tray.">

- **Minimize**: choose **Minimize to taskbar** (default) or **Hide in system tray**.
- **Close**: choose **Hide in system tray** (default) or **Exit TypeThat**. This also applies to <kbd>Alt</kbd>+<kbd>F4</kbd>.

<img src="images/typethat-window-minimize-light.png" width="720" alt="The Minimize list open, with Minimize to taskbar selected and Hide in system tray as the other choice.">

<img src="images/typethat-window-close-light.png" width="720" alt="The Close list open, with Hide in system tray selected and Exit TypeThat as the other choice.">

<img src="images/typethat-window-alternatives-light.png" width="720" alt="Window behavior with Minimize set to Hide in system tray and Close set to Exit TypeThat.">

Minimizing or hiding Settings keeps your draft open without saving it and leaves your shortcuts as they were. Exiting stops the shortcuts. If you have unsaved changes, choose **Keep editing** to cancel the exit and press <kbd>Ctrl</kbd>+<kbd>S</kbd> to save, or choose **Discard changes** to quit without saving.

If Windows can't show the tray icon, TypeThat displays a warning and keeps trying. Until the icon appears, **Minimize** uses the taskbar and **Close** exits, whichever options you chose. The warning closes when the icon is back.

## Use the system tray

Click the TypeThat icon in the system tray to reopen Settings. With the icon focused, press <kbd>Enter</kbd> or <kbd>Space</kbd> to do the same.

Right-click the icon or press <kbd>Shift</kbd>+<kbd>F10</kbd> with it focused to open the menu:

<img src="images/typethat-tray-light.png" width="190" alt="The TypeThat tray menu: Open TypeThat, New text, Turn off shortcuts and Exit.">

- **Open TypeThat** returns to Settings. If the icon's tooltip says **shortcut warning**, open Settings to read the details.
- **New text** starts a draft. If you have unsaved changes, TypeThat asks before discarding them.
- **Turn off shortcuts** disables the picker and saved-text shortcuts until you choose **Turn on shortcuts** or restart TypeThat. You can still edit and preview texts in Settings.
- **Exit** quits TypeThat regardless of the **Close** setting. TypeThat still asks before discarding unsaved changes.

**New text** and the shortcut switch are unavailable while the picker is open or TypeThat is typing. Press <kbd>Esc</kbd> to stop typing. If you're editing a shortcut or a dialog is open, finish that action first.

## Type a saved text

1. In Settings, enter a **Title** and the **Text to type**. To start another text, select **New text**. To edit a saved text, select it in **Saved texts**. A new text appears in the list marked **Unsaved**, and its title updates as you type.
2. Adjust the [typing speed](#settings), natural pauses and delay under **Typing options**. Each saved text keeps its own values. Clear the delay to start immediately. The estimated time includes the delay and updates as you edit.
3. To skip the picker, select **Keyboard shortcut for this text (optional)**, press a combination and select **Save**. If the shortcut is taken, choose another one. Use **Clear** to remove a shortcut.
4. Select **Preview typing** to try your draft in Settings, including the delay. You can [pause the preview](#pause-and-resume). When it finishes, compare the time under **Typing preview** with the estimate under **Typing options**. The time stays there until you start another preview or change the text or its options.
5. Select **Save text** at the bottom of the editor, or press <kbd>Ctrl</kbd>+<kbd>S</kbd>. The picker and shortcuts use the saved version, even if you make more changes in the editor.
6. Click a text field in another app. Open the picker with your shortcut (default: <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>). Choose a text and press <kbd>Enter</kbd> or select **Type selected text**. To skip the picker, press the text's own shortcut instead.

<img src="images/typethat-overview-light.png" width="720" alt="TypeThat Settings with Welcome script selected in the Customer calls folder. The editor shows its four parts separated by [end] lines, and Saved texts lists folders and texts in their title colors.">

<img src="images/typethat-options-light.png" width="600" alt="Typing options for Welcome script: 4 parts that take about 39 seconds, 50 words per minute, natural pauses on, a 2-second delay and the shortcut Ctrl+Alt+1, above Typing preview and Save text.">

The picker and saved-text shortcuts are inactive while Settings has focus. If you turned them off in the [tray menu](#use-the-system-tray), choose **Turn on shortcuts**.

Settings reports results in a bar at the bottom of the window. The bar stays in view when you scroll the page. When an action finishes, such as saving a text, its confirmation closes after about 5 seconds unless you point at it or move focus to it. A confirmation with a button, such as **Show in folder** after you export logs, stays for about 7 seconds. Warnings and errors stay until you close them.

To see more of a long text, drag the grip under **Text to type** or **Typing preview**, or press <kbd>Tab</kbd> to reach it and use the <kbd>Up</kbd> and <kbd>Down</kbd> arrow keys. Each box stops at a maximum height, and longer text scrolls.

### Pick a text

The picker lists:

1. Pinned texts, in the order you pinned them.
2. Up to five recently used texts that aren't pinned.
3. Your folders in the order shown in **Saved texts**, then any unfiled texts not already listed above. If you have pinned or recent texts, this section is called **All texts**.

<img src="images/typethat-picker-light.png" width="440" alt="Welcome script and Follow-up email are pinned above the recent text Support reply. Under All texts, the open Release demos folder shows texts numbered 4 to 6.">

Pinned and recent texts show their folder name.

- To pin a text, right-click it, or select it and press <kbd>Shift</kbd>+<kbd>F10</kbd>, and choose **Pin to top**. A pin icon marks it until you choose **Unpin from top**.
- Using an unpinned text moves it to the top of the recent texts, even if you stop or pause it partway.

Folders in the picker work like **Saved texts** in Settings:

- Select a folder, or press <kbd>Enter</kbd> or <kbd>Right</kbd> on it, to show its texts. Select it again, or press <kbd>Enter</kbd> or <kbd>Left</kbd>, to hide them. <kbd>Left</kbd> on a text in a folder moves to the folder.
- The number beside a folder counts its texts. An open folder lists all of them, so a pinned or recent text also appears in its folder.
- The picker remembers which folders are open.
- The picker uses the folder and title colors you chose in Settings. If you use a Windows contrast theme, the picker uses system colors instead.

Search by title, content or folder name. Matching folders show all their texts. Within each folder, pinned and recent texts come first. Clear the search if nothing matches. To add or edit a text, select **TypeThat settings**.

The first nine texts in the picker show a number, counting from the top; folders don't get one. Press that number to type the text right away. This works while the search box is empty or a text in the list has focus. Once you type in the search box, numbers go into the search.

TypeThat saves your pins, recent texts and open folders in `picker.json`, next to `library.json`. A `.typethat` backup doesn't include them. Deleting a text removes it from the pinned and recent texts, and copies of a text start unpinned.

### Pause and resume

To stop typing, press <kbd>Esc</kbd>. Anything already typed stays in the field. Once automatic typing starts, pressing another key, clicking, scrolling or switching windows or fields pauses it. The key or click still reaches the app. If you interrupt the initial delay, you can resume from the first character.

The character being typed as you stop, pause or switch windows can still appear, sometimes in the other window or field.

Click the field where you want the rest of the text. Open the picker and select **Resume** under **Typing paused**, or press the paused text's own shortcut. TypeThat checks the field again. Automatic typing resumes after the start delay. With **Type as I press keys** on, typing continues with your next key press. Selecting the text in the list instead restarts the text or the current part.

<img src="images/typethat-picker-paused-light.png" width="440" alt="The picker with a Typing paused message above the list, saying how many characters of Support reply were typed, and a Resume button.">

The progress count includes four characters for each tab.

TypeThat remembers one paused text. Starting a text from the beginning, closing the **Typing paused** bar, changing the paused text's content or exiting the app clears the pause.

To try pausing before you type into another app, use **Preview typing** in Settings. While the preview plays or is paused, the **Typing preview** card lists these keys under its name.

- To pause, press <kbd>Space</kbd>, select **Pause preview**, click the preview box or press another key in it.
- To resume, press <kbd>Space</kbd> or select **Resume preview**. It waits the delay, then types the rest after the last character shown.
- To stop, select **Stop preview** or press <kbd>Esc</kbd> anywhere in the card.

<kbd>Space</kbd> works wherever focus is in the card, including on its buttons. <kbd>Tab</kbd> and modifier keys such as <kbd>Shift</kbd> don't pause the preview, so you can still move focus with the keyboard.

If you change **Text to type** after the preview starts, you can't resume it. Start a new preview instead.

The time under **Typing preview** includes the initial delay but excludes pauses. The delay after **Resume preview** counts as part of the pause. If you pause for half a second or more in total, TypeThat shows that time separately.

## Type a text in parts

To type a text a part at a time, put `[end]` on a line by itself between the parts. A presenter can type part 1, talk about it, then type part 2. The **Text to type** card shows this tip under its name. A text without such a line types in one run, and blank lines are typed as usual.

```text
Thanks for joining the call. Today we'll cover:
[end]
1. Your goals for the quarter
[end]
2. A short product demo
[end]
3. Next steps and owners
```

TypeThat skips the `[end]` lines but keeps the line break before each one, so the next part starts on a new line. Case and spaces around `[end]` don't matter. A marker at either end or two markers in a row won't add an empty part. If the text consists only of `[end]` lines, TypeThat types them as written.

The line under **Typing options** shows how many parts the text has, and its time includes the delay before each part.

- To type the next part, press the text's shortcut or choose the text in the picker. Each part waits the delay before typing, unless the text types as you press keys.
- Between parts, the picker shows **Part 2 of 4 next** above the list. Select **Type part 2** to type it, or **Back** to go back one part without typing.
- To go back one part from another app, press the text's shortcut with <kbd>Shift</kbd> added, such as <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>1</kbd> for <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>1</kbd>. This works only when the text's shortcut has no <kbd>Shift</kbd> and nothing else uses the combination. Another saved text can still take it as its own shortcut. When it works, the tooltip on **Back** shows it.

<img src="images/typethat-picker-parts-light.png" width="440" alt="The picker showing Part 2 of 4 next for Welcome script, with Type part 2 and Back buttons above the list.">

Pausing works within a part:

- The picker shows **Part 2 of 4 paused**. **Resume** or the text's shortcut types the rest of that part.
- Choosing the text in the picker types that part again from its start.
- <kbd>Esc</kbd> stops the part, and the next part to type is the same one, from its start. <kbd>Esc</kbd> in the first part starts the text over.

TypeThat goes back to the first part after it types the last one. Closing the bar, starting another text, changing the text's content or exiting the app also resets the position.

**Preview typing** runs through all parts in one go. An automatic preview waits only once at the start. The estimate includes a delay before each part, so the preview can finish sooner.

## Type as you press keys

To type a text at your own pace, turn on **Type as I press keys** under **Typing options** and save the text. Each key you press then types the next character of the text in place of the key you pressed. Speed, natural pauses and the delay before typing don't apply, so Settings dims them, and the line under **Typing options** reads **Typing follows your key presses.**

Start the text from the picker or with its shortcut. Nothing is typed until you press a key:

- Letters, numbers, punctuation, <kbd>Space</kbd>, <kbd>Enter</kbd>, <kbd>Tab</kbd> and <kbd>Backspace</kbd> each type the next character. A tab in the text, typed as four spaces, takes one key press.
- Characters you type with <kbd>AltGr</kbd> count too. The next character appears when you release <kbd>AltGr</kbd>.
- <kbd>Shift</kbd>, <kbd>Caps Lock</kbd> and the other modifier and lock keys do nothing on their own.
- <kbd>Esc</kbd> stops typing.
- Other keys, such as the arrow keys or a key pressed with <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd>, pause typing, and so do mouse clicks and switching to another window or field. That key or click still reaches the app.
- After 30 seconds without a typing key, TypeThat pauses, even if you're still waiting to type the first character.

The keys that type the text never reach the app. Once the last character is typed, or typing stops or pauses, your keys work as usual again. To continue a paused text, resume it from the picker or with its shortcut, as described in [Pause and resume](#pause-and-resume). Typing continues with your next key press.

**Preview typing** works the same way inside Settings. While the preview waits for keys, **Typing preview** says to press any key to type the next character, or <kbd>Esc</kbd> to stop. Typing keys pressed anywhere in the card type into the preview box, including <kbd>Tab</kbd>, so focus stays in the card until the preview ends. To stop, press <kbd>Esc</kbd> or select **Stop preview**. This preview doesn't pause.

With a text in parts, your key presses type one part at a time. The text's shortcut or the picker starts the next part without a delay, and your key presses type it. Once the part is typed, your keys work as usual until you start the next part. <kbd>Esc</kbd>, pausing, **Resume** and **Back** work as described in [Type a text in parts](#type-a-text-in-parts). The line under **Typing options** shows the number of parts, such as **In 3 parts. Typing follows your key presses.**

Saving a text with **Type as I press keys** on writes the library in format version 4. TypeThat builds without this option can't open that library or a backup exported from it. To write version 3 again, turn the option off for every text and save.

## What gets typed

TypeThat types only into the field that has keyboard focus, and only if it can identify that field as editable. It stays out of password fields, read-only or disabled fields, and apps running as administrator. If it can't use a field, it types nothing and gives the reason in a Windows notification and in Settings.

- TypeThat types plain Unicode text. Fonts, colors and syntax highlighting come from the app you type into.
- It doesn't add a final <kbd>Enter</kbd>. What any typed key does in the destination app is up to that app.
- Text with line breaks works in fields TypeThat recognizes as multiline. In Windows text boxes, a line break adds a line without pressing the window's default button, such as **OK** or **Send**. In web text boxes that identify themselves as multiline, TypeThat sends <kbd>Shift</kbd>+<kbd>Enter</kbd>. For other fields, save each line as its own text.
- In terminals and VS Code, a line break could run a command, so TypeThat types only single-line texts there. Save each command as its own text. This includes the VS Code editor, because its terminal is part of the same app.
- Tabs are typed as four spaces. A <kbd>Tab</kbd> key press moves focus between controls in most apps, so TypeThat never types one.

TypeThat never uses the clipboard, so whatever you've copied stays there.

## Settings

To change the picker shortcut, select the current combination under **Activation**, press the new combination and select **Save**. To have TypeThat run in the system tray when you sign in to Windows, turn on **Start TypeThat when I sign in**. If TypeThat can't read that setting, select **Check again**. If TypeThat is turned off in Windows startup apps, the switch stays off until you turn it on in Windows **Settings > Apps > Startup**.

| Setting | Default | Allowed values |
|---|---|---|
| Start TypeThat when I sign in | Off | On or off |
| Check for new versions | On | On or off. See [Check for new versions](#check-for-new-versions) |
| Keyboard shortcut to open the text picker | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd> | <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd> plus a letter, number or F1 to F24 |
| Typing speed (per text) | 50 words per minute | 20 to 1,000 |
| Natural pauses (per text) | On | Varies each delay by ±25% and pauses longer after `. , ! ?` and line breaks |
| Delay before typing (per text) | 2 seconds | 0 to 10 seconds |
| Type as I press keys (per text) | Off | When on, each key you press types the next character, and speed, natural pauses and the delay don't apply |
| Keyboard shortcut for this text (optional) | None | <kbd>Ctrl</kbd>, <kbd>Alt</kbd> or <kbd>Win</kbd> plus a letter, number or F1 to F24. One text per shortcut. <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd> and the picker shortcut are reserved |

To set the speed, drag the slider or enter 20 to 1,000 words per minute in the box next to it. A red warning icon appears only above 1,000. Point to it to see the limits. When you press <kbd>Enter</kbd>, leave the box or press <kbd>Ctrl</kbd>+<kbd>S</kbd>, TypeThat adjusts any speed outside the range to the nearest limit. For example, you can type 200 without a warning, but if you enter 2 and press <kbd>Enter</kbd>, the speed changes to 20.

The 50-word-per-minute default is rounded from [a large keyboard-transcription study](https://userinterfaces.aalto.fi/136Mkeystrokes/) that reported a mean of 51.56. It is a starting pace, not a speed that represents everyone.

Speed counts five characters per word. At 1,000 words per minute with natural pauses off, TypeThat waits 12 milliseconds between characters. The time shown under **Typing options** uses the same pace and the average length of natural pauses, so a run can take a little more or less time.

When you switch texts or start a new one with unsaved edits, select **Keep editing** to return to your draft or **Discard changes** to leave it behind. Drafts don't survive a crash or shutdown.

Settings asks before you save a title that another text in the same folder already uses. Titles match regardless of case and surrounding spaces, and texts with no folder are compared with each other. **Replace** saves your editor contents, options and shortcut in place of the other text. **Cancel** keeps your draft and changes nothing. If more than one text already has that title, choose a different one.

## Organize saved texts

**Saved texts** lists folders first, then texts with no folder. Select a folder to expand or collapse it; the number beside it counts its saved texts. A new text starts in the folder you last selected, or in the folder of the selected text.

Choose **Actions** > **New empty folder** to create a folder. Folder names can be up to 80 characters, and two folders can't share a name, regardless of case.

<img src="images/typethat-menus-actions-light.png" width="331" alt="The Actions menu with New empty folder, Add files, Add folder, OneDrive and Backups, and the Backups submenu open with Import backup and Export backup.">

<img src="images/typethat-new-folder-light.png" width="317" alt="The New folder dialog with Onboarding entered, and Create and Cancel buttons.">

To file a text, open the **Folder** menu in the editor. The menu is disabled if you have no folders. The current folder has a checkmark. Choose another folder, or choose **Remove from folder**, then select **Save text**. A text with no folder shows **No folder**.

<img src="images/typethat-menus-editor-light.png" width="203" alt="The editor Folder menu with a checkmark on Customer calls, then Release demos and Remove from folder.">

You can also drag a text onto a folder, and drag texts and folders into the order you want. See [Change the order](#change-the-order).

Right-click a text, or select it and press <kbd>Shift</kbd>+<kbd>F10</kbd>, for these commands:

- **Rename** saves the new title right away, keeping any other unsaved edits in the editor. It won't accept a title another text in the same folder already uses. For an unsaved text, it changes only the draft.
- **Duplicate** adds an unsaved copy with its title ready to edit. Select **Save text** to keep it.
- **Move to folder** moves the text right away, to the end of that folder.
- **Move up** and **Move down** move the text one place within its folder, or within the texts with no folder.
- **Duplicate to folder** starts an unsaved copy in the folder you choose.
- **Change title color** sets the color of its title in **Saved texts** and the picker.
- **Delete** asks before removing the text. For an unsaved text, it discards the draft.

<img src="images/typethat-menus-text-light.png" width="285" alt="The menu for a text row: Rename, Duplicate, Move to folder, Move up, Move down, Duplicate to folder, Change title color and Delete.">

Each command applies to the row you right-clicked, even when a different text is open in the editor. Title changes you type in the editor show in the list right away and are saved when you select **Save text**.

Right-click a folder for **Duplicate folder…**, **Rename folder**, **Move up**, **Move down**, **Change folder color…** and **Delete folder**. **Duplicate folder…** asks for a name, then copies every saved text in the folder; unsaved edits aren't copied. Deleting a folder moves its texts to Unfiled, the list of texts with no folder, and keeps their contents, options and shortcuts. Copies of texts never take the original's keyboard shortcut.

<img src="images/typethat-menus-folder-light.png" width="285" alt="The menu for a folder row: Duplicate folder, Rename folder, Move up, Move down, Change folder color and Delete folder.">

### Change the order

Folders and texts stay in the order you put them in. A new folder or text goes at the end of its list.

<img src="images/typethat-reorder-light.png" width="320" alt="Support reply being dragged in Saved texts. A blue line with a circle at its left end marks the new place above Meeting follow-up, and the label beside the pointer says Move here.">

- **Move a text:** drag it over the top or bottom half of another text. A line shows where it goes, and the label beside the pointer says **Move here**. If that text is in another folder, the label names the folder, and your text moves into that folder too.
- **Move a text into a folder:** drop it on the folder row, which is outlined while you drag. You can drop a text on a folder whether it's open or closed; the text goes to the end of the folder, and the folder stays as it was.
- **Take a text out of a folder:** drop it beside a text with no folder, or on the empty space below the list.
- **Move a folder:** drop it above another folder or below its last text. To move it after a closed or empty folder, use the bottom half of the folder row. Folders stay above unfiled texts.
- **Use the keyboard:** select a text or folder and press <kbd>Alt</kbd>+<kbd>Up</kbd> or <kbd>Alt</kbd>+<kbd>Down</kbd>. A text moves within its folder.

To scroll a long list while you drag, hold the pointer near its top or bottom edge. Scrolling gets faster closer to the edge and stops when you move away or reach the end of the list.

Clear the search to change the order. A text with unsaved edits can't be dragged; save it first, or use **Move to folder**, which asks before discarding the edits.

TypeThat saves the order in the library and includes it in backups. Search results and the picker follow it.

### Search

The search box matches folder names and text titles and contents. Selecting a folder result clears the search and opens the folder. Text results show where the text came from (**Entered in TypeThat** or **From file**) and its folder. The picker shows the same folders and title colors, as described in [Pick a text](#pick-a-text).

### Title colors

Choose **Change folder color…** or **Change title color**, pick a color on the wheel or enter a hex value, and select **Apply**. The change is saved right away. A text with no color of its own uses its folder's color, and keeps its own color when you move or duplicate it. To remove a text's own color, open the dialog again and select **Use folder color**, or **Use default color** if its folder has no color. In light and dark themes, **Saved texts** and the picker may show a lighter or darker shade to keep titles readable.

<img src="images/typethat-title-color-light.png" width="600" alt="The Text title color dialog for Follow-up email with its custom color #CA5010 on the wheel, and Apply, Use folder color and Cancel buttons.">

## Add text files

Choose **Actions** > **Add files** and select one or more `.txt` or `.md` files. Each file becomes a saved text with no folder, titled with the file name without its extension.

Choose **Actions** > **Add folder** to import the `.txt` and `.md` files directly inside a folder. TypeThat creates a folder with the same name in **Saved texts** only if it imports at least one text. Subfolders and other file types are skipped; add each subfolder separately.

The texts are saved right away. If a title is already used in the same place, the new text gets a number, such as "Notes (2)". If the folder name is taken, the new folder gets "(copy)". Existing texts and folders are never replaced. When it finishes, Settings reports what it added and which files it skipped.

Add up to 10,000 files at a time, each no larger than 1 MB (1,048,576 bytes). If TypeThat says there's too much text, select fewer files. Use UTF-8, or UTF-16 or UTF-32 with a byte order mark. TypeThat skips empty files and skips links when adding a folder.

An icon marks texts that came from a file. TypeThat keeps the file name but not its location. Later changes to the file don't affect your saved text.

## Find files in OneDrive

If Windows has a OneDrive folder on this PC, **Actions** > **OneDrive** opens it in File Explorer, so you can find the files to add with **Add files** or **Add folder**. Opening it doesn't add files or move your saved texts, which stay where they are.

## Back up or move your library

Choose **Actions** > **Backups** > **Export backup**, read the notice and select **Choose file**. Give the backup a new name. TypeThat doesn't overwrite an existing file. To restore it or move it to another PC, choose **Actions** > **Backups** > **Import backup** and select the `.typethat` file.

The file isn't encrypted, so anyone who can open it can read your texts. It holds your saved texts with their typing options and shortcuts, all folders (including empty ones), their order and title colors. For texts added from files, it includes the original file names but not their paths. It leaves out unsaved edits, the picker shortcut, pins, recent texts and which folders are open. One export holds up to 10,000 texts and 10,000 folders, and up to 64 MB.

Import adds to your library and never replaces or deletes a text. When it finishes, it shows what it added and changed:

- Texts you already have are skipped, so importing the same file again adds nothing.
- If your library has a different version of the same text, for example one you edited after exporting, the incoming one is added as "*title* (imported copy)".
- A shortcut already used by another text, by the picker or by another app is left unassigned.
- A folder you already have keeps its current name and color. A new folder whose name is taken gets a number, such as "Notes (2)".

**Import backup** reads only `.typethat` backups. To add plain text files, use **Add files** or **Add folder**.

## Find logs and report a problem

1. In TypeThat Settings, under **Troubleshooting**, select **Export logs** and save the zip file. The export contains timestamps and event codes, not your saved texts, file paths or settings.
2. To find the file, select **Show in folder** on the message that confirms the export.
3. Review the logs before sharing them. [Open an issue](https://github.com/likamrat/TypeThat/issues) and include the TypeThat version, what you did and what happened.

<img src="images/typethat-logs-light.png" width="600" alt="The bottom of Settings: Export logs under Troubleshooting, then New versions with Check for new versions turned on and a See new versions link. Below them, the Logs exported message has a Show in folder button.">

If Settings won't open, look in `%LOCALAPPDATA%\TypeThat\Logs` for the time and event code. Older logs can contain private paths. Don't attach the raw logs, your library or a `.typethat` backup.

## Uninstall TypeThat

Save any edits first. If you want a separate copy of your texts, [export a backup](#back-up-or-move-your-library).

1. Open Windows **Settings > Apps > Installed apps**. Find **TypeThat**, open its menu and choose **Uninstall**.
2. In the **Uninstall TypeThat?** window, leave **Keep data** selected (the default) or choose **Delete data**. Choosing an option alone deletes nothing.
3. If you chose **Delete data**, read the warning before you continue. The uninstaller permanently deletes your saved texts, folders, pins, recent list, settings and logs from `%LOCALAPPDATA%\TypeThat` only after Windows confirms successful removal. Both options preserve your original files, exported backups and unrelated files.
4. Select **Uninstall** to continue or **Cancel** to keep the app and your data.
5. If TypeThat is running, save any changes and select **Close TypeThat**. To close it yourself, choose **Exit** from the tray menu, then select **Check again**. By default, closing Settings only hides it.
6. When you see **TypeThat was uninstalled**, check whether the uninstaller kept or deleted your data or reported a problem, then select **Finish**.

Uninstalling turns off **Start TypeThat when I sign in** even if you keep your data. If you reinstall, turn it back on in Settings to start TypeThat automatically.

If you see a warning that some data couldn't be removed, open `%LOCALAPPDATA%\TypeThat` in File Explorer. Check for `settings.json` and `updates.json`, and look inside the `Library` and `Logs` folders if they're still there.

Upgrades and silent uninstalls keep your data without asking.
