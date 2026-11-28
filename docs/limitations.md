# Known limitations

## Typing

- Stopping is best effort. TypeThat checks the window, the focused field and your input between characters, but it cannot recall a character Windows has already accepted. In a controlled test, one queued character reached a newly focused field before typing stopped.
- TypeThat reads the destination when it handles the request, not at the moment you press the shortcut. On a cold start the app launches first, so the foreground window can change in between.
- What a typed key does is up to the destination app. Code editors may add indentation or closing brackets, and some fields treat <kbd>Enter</kbd> as submit.

## Testing so far

Only focused checks exist, on Windows 11 x64 with Notepad and the classic PowerShell 7 console. Browsers, code editors, Windows Terminal, Windows 10 and ARM64 are untested. File import is build-tested but has not yet been checked in a running build. In a running build, Settings accepts 1,000 and rejects 1,001 words per minute, and a 200-character preview at 1,000 words per minute, with no pauses or delay, finished in about 3.4 seconds. Typing into another app above 140 words per minute has not been checked.

## Data

- Saved texts are stored as plain JSON in `WinUI3Apps\TypeThat.LocalData\library.json`, next to the PowerToys binaries. Don't store passwords or secrets in TypeThat.
- Once a text is saved, the library uses format version 2, which earlier development builds of TypeThat cannot read.

## Not included

- No installer, code signing or official PowerToys release.
- No Group Policy setting.
- Per-text shortcuts are registered by the TypeThat app, outside PowerToys shortcut conflict detection. Only the picker shortcut is checked for conflicts.
