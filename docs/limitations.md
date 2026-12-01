# Known limitations

## Typing

- Stopping is best effort. TypeThat checks the window, the focused field and your input between characters, but it cannot recall a character Windows has already accepted, so one queued character can still reach a newly focused field.
- TypeThat reads the destination when it handles the request, not at the moment you press the shortcut. On a cold start the app launches first, so the foreground window can change in between.
- What a typed key does is up to the destination app. Code editors may add indentation or closing brackets, and some fields treat <kbd>Enter</kbd> as submit.

## Data

- Saved texts are stored as plain JSON in `WinUI3Apps\TypeThat.LocalData\library.json`, next to the PowerToys binaries. Don't store passwords or secrets in TypeThat.
- The first change you save writes the library as format version 3. TypeThat v0.1.3-preview and earlier can't read that format, so copy `library.json` first if you might go back to an older build.
- Library exports (`.typethat` files) are unencrypted. Anyone who can open the file can read your saved texts.

## Not included

- No installer, code signing or official PowerToys release.
- No Group Policy setting.
- Per-text shortcuts are registered by the TypeThat app, outside PowerToys shortcut conflict detection. Only the picker shortcut is checked for conflicts.
