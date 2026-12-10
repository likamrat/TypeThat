# Known limitations

- If you stop or pause typing partway, or switch to another window, the character being typed at that moment can still appear, sometimes in the other window.
- Windows Terminal, Visual Studio Code, web rich text editors that don't declare themselves multiline, and fields TypeThat doesn't recognize accept single-line text only. A text with line breaks is refused before the first character.
- TypeThat refuses administrator windows, password fields, and read-only or disabled fields.
- With **Type as I press keys** on, a key pressed with <kbd>Ctrl</kbd> or <kbd>Alt</kbd> pauses typing instead of typing the next character. This includes keys typed with <kbd>AltGr</kbd> on keyboard layouts that use it.
- Another PowerToys page may say a shortcut is used by the system when a saved text uses it.
