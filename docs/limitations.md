# Known limitations

## Typing

- Stopping and pausing are best effort. TypeThat checks the window, the focused field and your input between characters, but it cannot recall a character Windows has already accepted, so one queued character can still reach a newly focused field.
- TypeThat reads the destination when it handles the request, not at the moment you press the shortcut. On a cold start the app launches first, so the foreground window can change in between.
- Tabs are typed as four spaces, so text aligned to tab stops can shift.
- What a typed key does is up to the destination app. Code editors may add indentation or closing brackets, and some fields treat <kbd>Enter</kbd> as submit.

## Data

- Saved texts are stored as plain JSON in `WinUI3Apps\TypeThat.LocalData\library.json`, next to the PowerToys binaries. Don't store passwords or secrets in TypeThat.
- The first change you save writes the library as format version 3. TypeThat builds that read only versions 1 and 2 can't open it, so copy `library.json` before you switch to one of those builds.
- Backups (`.typethat` files) are unencrypted. Anyone who can open the file can read your saved texts.

## Not included

- No installer, code signing or official PowerToys release.
- No Group Policy setting.
- Saved-text shortcuts are registered by the TypeThat app, not by PowerToys, so they aren't in the PowerToys shortcut conflict list. Settings checks each one against the picker, other texts, other PowerToys utilities and Windows while you edit it. While TypeThat runs, other PowerToys pages report a saved-text shortcut as a system shortcut.
