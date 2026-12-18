# Known limitations

- If you stop or pause typing partway, or switch to another window, the character being typed at that moment can still appear, sometimes in the other window.
- If you interrupt automatic typing during the initial delay, there's nothing to resume. Start the text again.
- Windows Installer must be able to roll back an interrupted setup. If Windows reports that rollback is disabled, setup can't continue.
- TypeThat refuses text with line breaks in terminals and other fields it doesn't recognize as multiline. Wrapping long lines on screen doesn't make a field multiline. If TypeThat can't identify an editable field, it may not type there at all.
- TypeThat refuses administrator windows, password fields, and read-only or disabled fields.
- With **Type as I press keys** on, a key pressed with <kbd>Ctrl</kbd> or <kbd>Alt</kbd> pauses typing instead of typing the next character. This includes keys typed with <kbd>AltGr</kbd> on keyboard layouts that use it.
- The picker and saved-text shortcuts are inactive while TypeThat Settings has focus. Click a field in the destination app before pressing a shortcut. If you turned shortcuts off in the [tray menu](usage.md#use-the-system-tray), choose **Turn on shortcuts**. If Windows or another app already uses the combination, [choose another shortcut](usage.md#settings).
- If Windows can't show the tray icon, **Minimize** uses the taskbar and **Close** exits after checking for unsaved changes, regardless of [Window behavior](usage.md#window-behavior). If the icon disappears as you close Settings, the window stays visible with a warning first.
- When TypeThat starts, or opens the guide, a folder or your exported logs, Windows can show the busy pointer (an arrow with a small spinning circle) for a few seconds. TypeThat keeps working, and the pointer returns to normal on its own.

See [What gets typed](usage.md#what-gets-typed) for how TypeThat handles tabs and line breaks.
