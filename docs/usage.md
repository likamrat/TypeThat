# Use TypeThat

TypeThat runs inside a PowerToys build that includes it. See [Build and try TypeThat](development.md) to get one.

## Type a saved text

1. Open **PowerToys Settings > Input & Output > TypeThat** and turn on **Enable TypeThat**.
2. In the Library, select **Actions** > **New text**, then enter a title and the text to type. Or select **Actions** > **Open text file…** to start from a text file.

   <picture>
     <source media="(prefers-color-scheme: dark)" srcset="images/typethat-overview-dark.png">
     <img src="images/typethat-overview-light.png" alt="Illustration of the Saved texts section with sample data: the Library with the Actions button, a search box, an expanded folder with two colored titles, a collapsed folder and two texts with no folder; the selected text is open in the editor with its title, folder and text to type" width="760">
   </picture>

   *Illustration with sample data.*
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

Settings asks before you save a title that another text in the same folder already uses. Titles match regardless of case and surrounding spaces, and texts with no folder are compared with each other. **Replace** saves your editor contents, options and shortcut in place of the other text. **Cancel** keeps your draft and changes nothing. If more than one text already has that title, choose a different one.

## Organize the Library

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-menus-dark.png">
  <img src="images/typethat-menus-light.png" alt="Illustration of four TypeThat menus: the Library Actions menu with New text, New folder, Open text file, Import library and Export library; the folder row menu with Duplicate folder, Rename folder, Change folder color and Delete folder; the saved text row menu with Duplicate, Move to folder, Duplicate to folder and Change title color; and the editor Folder menu with a checkmark on the current folder and Remove from folder" width="900">
</picture>

*Illustration of the Library menus.*

The Library lists folders first, then texts with no folder. Select a folder to expand or collapse it; the number beside it counts its saved texts. New texts and opened files start in the folder you last selected, or in the folder of the selected text.

Select **Actions** > **New folder** to create a folder. Folder names can be up to 80 characters, and two folders can't share a name, regardless of case.

To file a text, open the **Folder** menu in the editor. The current folder has a checkmark. Choose another folder, or choose **Remove from folder**, then select **Save text**. A text with no folder shows **No folder**.

You can also drag a text onto a folder, or onto any text inside an expanded folder. To take it out of a folder, drop it on a text with no folder or on the empty space below the list. Valid targets are outlined while you drag. A text with unsaved edits can't be dragged; save it first, or use **Move to folder**, which asks before discarding the edits.

Right-click a text, or select it and press <kbd>Shift</kbd>+<kbd>F10</kbd>, for these commands:

- **Duplicate** adds an **Unsaved copy** row with its title ready to edit. Select **Save text** to keep it.
- **Move to folder** moves the text right away.
- **Duplicate to folder** starts an unsaved copy in the folder you choose.
- **Change title color** sets the color of its title in the Library.

Right-click a folder for **Duplicate folder…**, **Rename folder**, **Change folder color…** and **Delete folder**. **Duplicate folder…** asks for a name, then copies every saved text in the folder; unsaved edits aren't copied. Deleting a folder moves its texts to Unfiled, the list of texts with no folder, and keeps their contents, options and shortcuts. Copies of texts never take the original's keyboard shortcut.

### Search

The search box matches folder names and text titles and contents. Selecting a folder result clears the search and opens the folder. Text results show where the text came from (**Entered in TypeThat** or **From file**) and its folder. Folders and title colors appear only in Settings; the quick picker lists every saved text.

### Title colors

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/typethat-title-color-dark.png">
  <img src="images/typethat-title-color-light.png" alt="Illustration of the Text title color dialog for a text with a custom orange color: a color ring, a value slider, a hex value and red, green and blue fields, with Apply, Use folder color and Cancel" width="420">
</picture>

*Illustration of the title color dialog.*

Choose **Change folder color…** or **Change title color**, pick a color on the ring or enter a hex value, and select **Apply**. The change is saved right away. A text with no color of its own uses its folder's color, and keeps its own color when you move or duplicate it. To remove a text's own color, open the dialog again and select **Use folder color**, or **Use default color** if its folder has no color. If a color would be hard to read on the current theme, the Library shows a lighter or darker shade of it.

## Import a file

**Open text file…** reads a file of up to 1 MB (1,048,576 bytes). The file must be UTF-8 unless it starts with a UTF-8, UTF-16 or UTF-32 byte order mark. The text opens as an unsaved draft. Select **Save text** to keep it. TypeThat stores a copy, so later changes to the file are not picked up. It keeps only the file name, not the folder path, to show where the text came from. An icon in the list marks texts as typed or imported, and edits and duplicates keep that marker.

## Move your library to another PC

Select **Actions** > **Export library…**, read the notice and choose a new file name. TypeThat doesn't overwrite an existing file. On the other PC, select **Actions** > **Import library…** and choose the `.typethat` file.

The file isn't encrypted, so anyone who can open it can read your texts. It holds your saved texts with their typing options and shortcuts, all folders (including empty ones) and title colors. It leaves out unsaved edits and the picker shortcut. One export holds up to 10,000 texts and 10,000 folders, and up to 64 MB.

Import adds to your library and never replaces or deletes a text. When it finishes, it shows what it added and changed:

- Texts you already have are skipped, so importing the same file again adds nothing.
- If your library has a different version of the same text, for example one you edited after exporting, the incoming one is added as "*title* (imported copy)".
- A shortcut already used by another text, by the picker or by another app is left unassigned.
- A folder you already have keeps its current name and color. A new folder whose name is taken gets a number, such as "Notes (2)".

**Import library…** reads only `.typethat` exports. To add a single text file, use **Open text file…**.
Before you rely on TypeThat, read [Known limitations](limitations.md).
