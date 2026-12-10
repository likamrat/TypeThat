# Use TypeThat

TypeThat runs inside a PowerToys build that includes it. See [Build and try TypeThat](development.md) to get one.

## Contents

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

## Type a saved text

1. Open **PowerToys Settings > Input & Output > TypeThat** and turn on **Enable TypeThat**.
2. Enter a title and the text to type in the editor. To start another text, select **New text** at the top of the editor. To change a saved text, select it in **Saved texts**. A new text appears in the list marked **Unsaved**, and its title follows the editor until you save.

   <picture>
     <source media="(prefers-color-scheme: dark)" srcset="images/typethat-overview-dark.png">
     <img src="images/typethat-overview-light.png" alt="The Saved texts section with sample data: the Actions menu button, a search box, an expanded folder with two colored titles, a collapsed folder and six texts with no folder. The selected text is open in the editor with New text, Title, Folder and Text to type, and its text has [end] lines between its parts" width="760">
   </picture>

   *Saved texts and the editor, with sample data.*

3. Adjust the typing speed, natural pauses and delay before typing. Type a speed in the box next to the slider or drag the slider. A typed speed outside 20 to 1,000 changes to the nearest limit. Clear the delay to use 0 seconds. Each saved text keeps its own values. The line under **Typing options** shows about how long typing takes, including the delay, and updates as you edit.
4. Optionally, assign a keyboard shortcut that types this text directly. If the picker, another saved text, another PowerToys utility, Windows or another app already uses it, Settings says which one under the shortcut. Of these, you can save only a shortcut that another PowerToys utility uses, and that utility might act on it instead.
5. Select **Preview typing** to try the text inside the Settings page. Preview uses what is in the editor when you select it, saved or not, including the delay before typing. Edits made while it plays apply when you resume it or start it again. You can also pause the preview, as described below. Turning off **Enable TypeThat** stops a running preview and keeps your draft. When a preview finishes, the status bar shows how long it took, and **Typing preview** keeps that time under its name until you start another preview or change the text or its options. Compare it with the estimate under **Typing options**.

   <picture>
     <source media="(prefers-color-scheme: dark)" srcset="images/typethat-options-dark.png">
     <img src="images/typethat-options-light.png" alt="The lower part of the editor: a line under Typing options saying the text is in 4 parts and typing takes about 39 seconds, including a 2-second delay before each part, then Type as I press keys off, speed at 50 words per minute, natural pauses on, a 2-second delay, the keyboard shortcut Ctrl+Alt+1 for this text, the typing preview with its Preview typing button, and Save text at the bottom" width="540">
   </picture>

6. Select **Save text** at the bottom of the editor, or press <kbd>Ctrl</kbd>+<kbd>S</kbd>. The picker and saved-text shortcuts use only saved texts and values.
7. In another app, click a text field and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. Search the picker by name or content, choose a text and press <kbd>Enter</kbd> or select **Type selected text**. Or press that text's own shortcut to skip the picker.

Saved-text shortcuts keep working after Settings closes and after PowerToys restarts, as long as TypeThat is enabled.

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

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-picker-dark.png">
  <img src="images/typethat-picker-light.png" alt="The TypeThat text picker with a search box. Welcome script and Follow-up email are pinned at the top in their title colors and show their folder, Customer calls, followed by the recent text Support reply. Under All texts, the Customer calls folder is closed and the Release demos folder is open with three texts. Texts show the numbers 1 to 7, and Type selected text and PowerToys Settings are at the bottom" width="320">
</picture>

*The picker with pinned and recent texts, then folders.*

Pins, recent texts and open folders are kept for this PC in `picker.json`, next to `library.json`. Backups don't include them. Deleting a text removes it from the pinned and recent texts, and copies of a text start unpinned.

### Pause and resume

To stop typing, press <kbd>Esc</kbd>. Pressing any other key, clicking or scrolling the mouse, or switching to another window or field pauses typing instead. That key or click still reaches the app.

To resume, click the field to continue in and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. The picker shows **Typing paused** above the list, with how many characters were typed. Each tab counts as four characters. Select **Resume**, or press the paused text's own shortcut instead of opening the picker. TypeThat checks the field as it does before any text, waits the delay before typing, then types the rest. Choosing a text in the picker starts it from the beginning.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-picker-paused-dark.png">
  <img src="images/typethat-picker-paused-light.png" alt="The text picker with a Typing paused bar above the list. It says that 15 of 73 characters of Support reply were typed, explains that Resume types the rest into the field the picker was opened from, and has a Resume button" width="320">
</picture>

*The picker after typing was paused.*

TypeThat remembers one paused text until you press <kbd>Esc</kbd>, start a text from the beginning, close the **Typing paused** bar, change that text's content or exit PowerToys.

To try pausing before you type into another app, use **Preview typing** in Settings. While the preview plays or is paused, the **Typing preview** card lists these keys under its name.

- To pause, press <kbd>Space</kbd>, select **Pause preview**, click the preview box or press another key in it. Pausing before any text appears stops the preview.
- To resume, press <kbd>Space</kbd> or select **Resume preview**. It waits the delay, then types the rest after the last character shown.
- To stop, select **Stop preview** or press <kbd>Esc</kbd> anywhere in the card.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-preview-paused-dark.png">
  <img src="images/typethat-preview-paused-light.png" alt="The Typing preview card while paused. Under its name it says to press Space to pause or resume, or Esc to stop. It has Resume preview and Stop preview buttons, and the preview box shows the first words of the sample text" width="540">
</picture>

*A paused preview.*

<kbd>Space</kbd> works wherever focus is in the card, including on its buttons. <kbd>Tab</kbd> and modifier keys such as <kbd>Shift</kbd> don't pause the preview, so you can still move focus with the keyboard.

If you change **Text to type** after the preview starts, it can't resume, and the next preview starts from the beginning. The finished time leaves out the time the preview was paused, counted until typing continues after the delay, and says how long that was.

## Type a text in parts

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

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-picker-parts-dark.png">
  <img src="images/typethat-picker-parts-light.png" alt="The text picker with a bar above the list that says Part 2 of 4 next and Part 1 of Welcome script typed, with Type part 2 and Back buttons" width="320">
</picture>

*The picker between two parts of a text.*

Pausing works within a part:

- The picker shows **Part 2 of 4 paused**. **Resume** or the text's shortcut types the rest of that part.
- Choosing the text in the picker types that part again from its start.
- <kbd>Esc</kbd> stops the part, and the next part to type is the same one, from its start. <kbd>Esc</kbd> in the first part starts the text over.

TypeThat goes back to the first part after it types the last one, and when you close the bar, start another text, change the text's content or exit PowerToys. **Preview typing** types all the parts in one run, without the `[end]` lines.

## Type as you press keys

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

## What gets typed

- Plain Unicode text. Fonts, colors and syntax highlighting come from the app you type into.
- No final <kbd>Enter</kbd> is added. What any typed key does in the destination app is up to that app.
- Line breaks only in fields TypeThat recognizes as multiline: native Windows multiline edit controls (sent as <kbd>Enter</kbd>) and web text boxes that declare themselves multiline (sent as <kbd>Shift</kbd>+<kbd>Enter</kbd>). Terminals, Visual Studio Code and any other field are treated as single-line, and a text with line breaks is refused before the first character.
- Tabs are typed as four spaces. A <kbd>Tab</kbd> key press moves focus between controls in most apps, so TypeThat never types one.

TypeThat types into the field that has keyboard focus. That can be a text box in a Windows app, or a text box or rich text editor, such as a chat box, on a web page or in an Electron or WebView2 app. TypeThat refuses administrator windows, password fields, and read-only or disabled fields. It never falls back to pasting, does not read or write the clipboard, and has no macros.

## Settings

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

## Organize saved texts

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-menus-dark.png">
  <img src="images/typethat-menus-light.png" alt="Four TypeThat menus: the Actions menu with New empty folder, Add files, Add folder, OneDrive and Backups, which holds Import backup and Export backup; the menu of the Release demos folder with Duplicate folder, Rename folder, Move up, Move down, Change folder color and Delete folder; the menu of the Meeting follow-up text with Rename, Duplicate, Move to folder, Move up, Move down, Duplicate to folder, Change title color and Delete; and the editor Folder menu with a checkmark on Customer calls, the other folders and Remove from folder" width="790">
</picture>

*The Actions menu, the folder and text row menus, and the editor Folder menu.*

**Saved texts** lists folders first, then texts with no folder. Select a folder to expand or collapse it; the number beside it counts its saved texts. A new text starts in the folder you last selected, or in the folder of the selected text.

Choose **Actions** > **New empty folder** to create a folder. Folder names can be up to 80 characters, and two folders can't share a name, regardless of case.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-new-folder-dark.png">
  <img src="images/typethat-new-folder-light.png" alt="The New folder dialog with Onboarding entered in the Folder name box, and Create and Cancel buttons" width="380">
</picture>

*The New folder dialog.*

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

### Change the order

Folders and texts stay in the order you put them in. A new folder or text goes at the end of its list.

- **Move a text:** drag it over the top or bottom half of another text. A line shows where it goes, and the label beside the pointer says **Move here**. If that text is in another folder, the label names the folder, and your text moves into that folder too.
- **Move a text into a folder:** drop it on the folder row, which is outlined while you drag. You can drop a text on a folder whether it's open or closed; the text goes to the end of the folder, and the folder stays as it was.
- **Take a text out of a folder:** drop it beside a text with no folder, or on the empty space below the list.
- **Move a folder:** drag it over the top or bottom half of another folder. Dropping it below the last text of an open folder puts it after that folder. Folders always stay above texts with no folder.
- **Use the keyboard:** select a text or folder and press <kbd>Alt</kbd>+<kbd>Up</kbd> or <kbd>Alt</kbd>+<kbd>Down</kbd>. A text moves within its folder.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-reorder-dark.png">
  <img src="images/typethat-reorder-light.png" alt="Saved texts while Support reply is dragged above Meeting follow-up. A line between install-steps and Meeting follow-up marks where it goes, and a Move here label appears beside the pointer" width="234">
</picture>

*Dragging a text to a new place.*

Clear the search to change the order. A text with unsaved edits can't be dragged; save it first, or use **Move to folder**, which asks before discarding the edits.

The order is saved in the library file, so backups and libraries in OneDrive keep it. Search results and the picker follow it.

### Search

The search box matches folder names and text titles and contents. Selecting a folder result clears the search and opens the folder. Text results show where the text came from (**Entered in TypeThat** or **From file**) and its folder. The picker shows the same folders and title colors, as described in [Pick a text](#pick-a-text).

### Title colors

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-title-color-dark.png">
  <img src="images/typethat-title-color-light.png" alt="The Text title color dialog for Follow-up email, which has a custom orange color: a color wheel, a color preview, a brightness slider, the hex value #CA5010, red, green and blue fields, and Apply, Use folder color and Cancel buttons" width="500">
</picture>

*The title color dialog.*

Choose **Change folder color…** or **Change title color**, pick a color on the wheel or enter a hex value, and select **Apply**. The change is saved right away. A text with no color of its own uses its folder's color, and keeps its own color when you move or duplicate it. To remove a text's own color, open the dialog again and select **Use folder color**, or **Use default color** if its folder has no color. If a color would be hard to read on the current theme, **Saved texts** and the picker show a lighter or darker shade of it.

## Add text files

Choose **Actions** > **Add files** and select one or more `.txt` or `.md` files. Each file becomes a saved text with no folder, titled with the file name without its extension.

Choose **Actions** > **Add folder** to add the `.txt` and `.md` files directly inside a folder. TypeThat creates a folder with the same name and puts the texts in it. Subfolders and other file types are skipped; add each subfolder separately.

The texts are saved right away. If a title is already used in the same place, the new text gets a number, such as "Notes (2)". If the folder name is taken, the new folder gets "(copy)". Existing texts and folders are never replaced. When it finishes, Settings reports what it added and which files it skipped.

Each file can be up to 1 MB (1,048,576 bytes) and must be UTF-8 unless it starts with a UTF-8, UTF-16 or UTF-32 byte order mark. Empty files and links are skipped. One batch can hold up to 10,000 files. TypeThat copies the text once and keeps the file name, not its location, so later changes to the file aren't picked up. An icon in the list marks texts that came from a file.

## Find files in OneDrive

If Windows has a OneDrive folder on this PC, **Actions** > **OneDrive** opens it in File Explorer, so you can find the files to add with **Add files** or **Add folder**. Opening it doesn't add files or move your saved texts, which stay where they are.

## Back up or move your library

Choose **Actions** > **Backups** > **Export backup**, read the notice and choose a new file name. TypeThat doesn't overwrite an existing file. To restore it or move it to another PC, choose **Actions** > **Backups** > **Import backup** and select the `.typethat` file.

The file isn't encrypted, so anyone who can open it can read your texts. It holds your saved texts with their typing options and shortcuts, all folders (including empty ones) and title colors. It leaves out unsaved edits, the picker shortcut and the picker's pinned and recent texts. One export holds up to 10,000 texts and 10,000 folders, and up to 64 MB.

Import adds to your library and never replaces or deletes a text. When it finishes, it shows what it added and changed:

- Texts you already have are skipped, so importing the same file again adds nothing.
- If your library has a different version of the same text, for example one you edited after exporting, the incoming one is added as "*title* (imported copy)".
- A shortcut already used by another text, by the picker or by another app is left unassigned.
- A folder you already have keeps its current name and color. A new folder whose name is taken gets a number, such as "Notes (2)".

**Import backup** reads only `.typethat` backups. To add plain text files, use **Add files** or **Add folder**.

## Find logs and report a problem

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

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-logs-dark.png">
  <img src="images/typethat-logs-light.png" alt="A green message saying Logs exported, with a Show in folder button, above the Troubleshooting section. The Logs card says that it saves TypeThat's log files to a zip file without saved texts, and has an Export logs button" width="760">
</picture>

*The message after exporting logs, and the Logs card under Troubleshooting.*

If the Settings page doesn't open, do one of these instead:

- Zip the TypeThat folder yourself.
- Right-click the PowerToys icon in the notification area and choose **Report Bug**. It saves a zip file to your desktop that also includes the logs and settings of the rest of PowerToys.

Before you rely on TypeThat, read [Known limitations](limitations.md).
