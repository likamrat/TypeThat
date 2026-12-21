# Windows checks

Use only the section that matches the change. Work on an authorized, isolated Windows desktop with one operator. Confirm the target, preserve a recoverable backup and identify how to restore the starting state. These instructions grant no machine access or permission to discard data.

## Interaction evidence

Match the requested gesture to a visible change. For example, a keyboard adjustment can prove that a color changed, not that pointer selection worked. A focus ring or hover effect alone does not prove a selection. If saving matters, check the value after reopening. Report unobserved gestures separately; do not expand a general request into a test of every input method.

## Typing, editing and shortcuts

Exit other TypeThat instances normally after saving any edits. From the installed app folder, start with a new sample library in PowerShell:

```powershell
$sample = Join-Path $env:TEMP ("TypeThat-" + [guid]::NewGuid())
.\TypeThat.exe --data-directory $sample
```

This redirects the library, settings and logs, not global shortcuts, sign-in registration or the uninstaller. Launching from Start uses the default library. Leave sign-in unchanged unless it is the authorized subject of the check.

Use disposable text and a blank scratch document. Confirm focus before sending input. If uncertain, stop. Never submit or execute typed text. Observe the intended field, not just the picker closing. For interruption changes, switch fields after automatic typing begins and confirm it pauses. Esc should stop typing.

## Setup and completion

Identify the exact package by build and hash. Record whether the action was a fresh install, replacement, update or repair. These exercise different paths.

An embedded wizard can run in a different process from the installer client. Before input, establish that the visible window belongs to the expected installation in the intended session. A matching title, familiar controls or a verified client alone is insufficient. If the association is ambiguous, withhold input. Confirm each transition before continuing.

Check two outcomes separately:

1. **What Windows did.** If uncertain, inspect the original Windows Installer result and pending operations. Corroborate with the installed product entry, destination and file identity. A pre-existing entry or matching version alone cannot identify a replacement.
2. **What the wizard reported.** Record the actual final screen. If launch was requested, check that the intended installed copy opened once. Do not infer launch from a checked box.

If Windows installed the expected files but the wizard reported failure, record installation success and a confirmation defect. If evidence conflicts, leave the uncertain part unverified. Neither case calls for another install to diagnose the first.

## Removal and handback

Use the requested route. For normal Windows removal, open **Settings > Apps > Installed apps > TypeThat > Uninstall**. This uses Windows Installer's basic UI (`/qb`). Removing through the installer file or running a silent uninstall doesn't verify the Settings entry point.

In the **Uninstall TypeThat?** window, check that **Keep data** is selected and **Cancel** has keyboard focus. Choosing an option alone deletes nothing. **Cancel** leaves the app and data intact. Leave **Keep data** selected and choose **Uninstall**. If TypeThat is running, save any edits before choosing **Close TypeThat**.

Check that **TypeThat was uninstalled** reports the result and offers only **Finish**. Confirm the tray process exits, the installed app entry, shortcuts and startup entry disappear, and no app files or empty program folder remain. Check saved data and unrelated files are intact. Distinguish a downloaded installer from an installed app in search results.

Only test **Delete data** when requested, using a disposable Windows profile with sample data and no originals in `%LOCALAPPDATA%\TypeThat`. A separate `--data-directory` does not protect the default data from uninstall. Check the permanent deletion warning before selecting **Uninstall**. Deletion must wait for Windows to confirm successful removal. Preserve exported backups and unrelated files.

For a user-led installation, confirm absence and no pending installer activity without reinstalling to demonstrate removal. For local installer review, leave the verified package selected and unopened in File Explorer and give its full path.

## WinGet availability

For a catalog check, query the official `winget` source for the exact package ID and requested version. Match publisher, architecture, scope, installer URL and SHA-256 to the signed release. A local manifest check, a submission or a merged pull request does not prove catalog availability. A lookup error is not proof of absence. Report any mismatch before recommending installation. A lookup never requires installing the app.
