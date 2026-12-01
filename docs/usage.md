# Use TypeThat

TypeThat runs inside a PowerToys build that includes it. See [Build and try TypeThat](development.md) to get one.

## Type a saved text

1. Open **PowerToys Settings > Input & Output > TypeThat** and turn on **Enable TypeThat**.
2. In the Library, select **Actions** > **New text**, then enter a name and the text to type. Or select **Actions** > **Open text file…** to start with a text file.

   <picture>
     <source media="(prefers-color-scheme: dark)" srcset="images/typethat-library-dark.png">
     <img src="images/typethat-library-light.png" alt="The Saved texts section of the TypeThat Settings page: the library on the left and the selected text open on the right with its name, the text to type and the Save text button" width="760">
   </picture>

3. Adjust the typing speed, natural pauses and delay before typing. Clear the delay to use 0 seconds. Each saved text keeps its own values.
4. Optionally, assign a keyboard shortcut that types this text directly.
5. Select **Preview typing** to try the text inside the Settings page. Preview uses what is in the editor when you select it, saved or not, including the delay before typing. Edits made while it plays apply to the next preview. Turning off **Enable TypeThat** stops a running preview and keeps your draft.

   <picture>
     <source media="(prefers-color-scheme: dark)" srcset="images/typethat-options-dark.png">
     <img src="images/typethat-options-light.png" alt="Typing options for the selected text: typing speed at 50 words per minute, natural pauses on and a 2-second delay, its own keyboard shortcut Ctrl+Alt+1, and the typing preview with the Preview typing button" width="540">
   </picture>

6. Select **Save text**. The picker and saved-text shortcuts use only saved texts and values.
7. In another app, click a text field and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. Search the picker by name or content, choose a text and press <kbd>Enter</kbd> or select **Type selected text**. Or press that text's own shortcut to skip the picker.

The picker follows the PowerToys theme. Its **PowerToys Settings** button opens the TypeThat page.

To see more of a long text, drag the grip under **Text to type** or **Typing preview**, or press <kbd>Tab</kbd> to reach it and use the <kbd>Up</kbd> and <kbd>Down</kbd> arrow keys. Each box stops at a maximum height, and longer text scrolls. The sizes reset when you reopen Settings.

To stop typing, press <kbd>Esc</kbd>, press any other key, click or scroll the mouse, or switch to another window or field.

Saved-text shortcuts keep working after Settings closes and after PowerToys restarts, as long as TypeThat is enabled.

## What gets typed

- Plain Unicode text. Fonts, colors and syntax highlighting come from the app you type into.
- No final <kbd>Enter</kbd> is added. What any typed key does in the destination app is up to that app.
- Line breaks only in fields TypeThat recognizes as multiline: native Windows multiline edit controls (sent as <kbd>Enter</kbd>) and web text boxes that declare themselves multiline (sent as <kbd>Shift</kbd>+<kbd>Enter</kbd>). Terminals, Visual Studio Code and any other field are treated as single-line, and a text with line breaks is refused before the first character.
- No tabs. Tabs move focus between controls, so a text that contains one is refused. Replace tabs with spaces.

TypeThat refuses administrator windows, password fields, and read-only or disabled fields. It never falls back to pasting, does not read or write the clipboard, and has no macros or sync.

## Settings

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

## Duplicate a saved text

In the Library, right-click a saved text (or focus its row and press <kbd>Shift</kbd>+<kbd>F10</kbd>) and select **Duplicate**. An **Unsaved copy** row appears separately from the original, and **Title** is ready to edit. The original keeps its keyboard shortcut; the draft starts without one. Select **Save text** to keep the copy.

## Organize saved texts in folders

Select **Actions** > **New folder** to create a folder. In the editor, choose a different folder or use **Remove from folder**, then select **Save text** to apply the change. **No folder** means the text is stored at the Library root. New and imported drafts start in the selected folder when you are browsing one.

The Library shows folders first, then texts that aren't in a folder. Select a folder or its chevron to expand or collapse its texts inline. The number beside a folder is its saved text count. Right-click a folder, or focus its row and press <kbd>Shift</kbd>+<kbd>F10</kbd>, to rename or delete it. Deleting it returns its texts to the Library without changing their contents, typing options or shortcuts.

The search box looks across the Library for folder names and text titles or contents. Folder results expand the folder in the Library; text results open the editor. Text results show **Entered in TypeThat** or **From file**, and show the folder name when the text is filed. Importing a whole library preserves the source labels. Clear the search to see your expanded folders again. The quick picker still searches all saved texts.

To move a saved text, drop it on another folder's header or any row inside that expanded folder. To move it out of a folder, drop it on an unfiled text or in the empty space below the Library list. A valid target is outlined while you drag over it. You can also use **Move to folder** from the row menu (right-click or <kbd>Shift</kbd>+<kbd>F10</kbd>). **Duplicate to folder** starts a copy in a different destination.

To copy a whole folder, choose **Duplicate folder…** from its row menu. The provisional folder appears while you edit its name. Confirm to copy every saved text in the folder, or cancel to remove the provisional row. Unsaved edits are not copied, and the originals keep their shortcuts.

Use a folder or text row's menu to change its title color. Choose a color on the wheel or enter a hex value, then select **Apply**. A text without its own color uses its current folder's color. A custom text color stays with the text when you move or duplicate it; use **Use folder color** or **Use default color** to remove it. Only titles in the Settings Library change.

## Import a file

**Open text file…** reads a file of up to 1 MB (1,048,576 bytes). The file must be UTF-8 unless it starts with a UTF-8, UTF-16 or UTF-32 byte order mark. The text opens as an unsaved draft. Select **Save text** to keep it. TypeThat stores a copy, so later changes to the file are not picked up. It keeps only the file name, not the folder path, to show where the text came from. An icon in the list marks texts as typed or imported, and edits and duplicates keep that marker.

## Move your library to another PC

In the Library, select **Actions** > **Export library…**. Save a new `.typethat` file, move it to the other PC and select **Actions** > **Import library…** there. The file is unencrypted and anyone with access can read your saved texts. It includes typing settings, folders (including empty ones), and title colors, but not unsaved edits or the PC's picker shortcut. Older uncolored exports still import; exports with title colors require a build that supports them.

Import adds to the destination library without replacing existing texts. A differing version of an existing text is added as an **imported copy**. Unavailable shortcuts are left unassigned, and folder name or color conflicts are reported. If an imported folder matches an existing folder's identity, the existing name and color are kept. This is separate from **Open text file…**, which opens a single text file as a draft.

Before you rely on TypeThat, read [Known limitations](limitations.md).
