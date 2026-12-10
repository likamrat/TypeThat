# Build and try TypeThat

Build TypeThat inside a PowerToys source tree. `integration\powertoys.patch` adds the TypeThat files and registers the module with PowerToys Runner and Settings. The `src\` and `doc\` folders mirror the files the patch adds, including the [module developer page](../doc/devdocs/modules/typethat.md).

## Contents

- [Build and run with a coding agent](#build-and-run-with-a-coding-agent)
- [Before you start](#before-you-start)
- [Get the source](#get-the-source)
- [Build](#build)
  - [Rebuild after changing TypeThat](#rebuild-after-changing-typethat)
- [Run your build](#run-your-build)
- [Test with a coding agent](#test-with-a-coding-agent)
- [Finish](#finish)
- [Code map](#code-map)
- [Test](#test)
- [Debug](#debug)

## Build and run with a coding agent

Paste this into a coding agent on the Windows PC where you want to try TypeThat. To do it yourself, start at [Before you start](#before-you-start).

```text
Set up, build and start TypeThat on this Windows 11 PC: https://github.com/likamrat/TypeThat
Follow its AGENTS.md and docs/development.md.

- Check the prerequisites for this PC's architecture (x64 or ARM64), including the exact .NET SDK in the pinned global.json. Ask me before installing anything, running elevated or changing system settings.
- Clone TypeThat to C:\src\TypeThat and PowerToys to C:\src\PowerToys. If either folder exists, ask me first.
- Before building, ask me to exit PowerToys if it's running. Back up my PowerToys settings if they exist. Leave the installed copy untouched.
- Check out the pinned PowerToys commit, apply integration/powertoys.patch once and use the guide's full-solution build command for this PC. If the build fails, report the first error from its log and leave the source unchanged.
- Start C:\src\PowerToys\<platform>\Debug\PowerToys.exe --open-settings=TypeThat, using x64 or ARM64 for <platform>.

You're done when the TypeThat settings page from this build is open, or when you can name the step and error that block it. Tell me the backup path. Make no commits or pushes.
```

To test a build you already have, use the [test prompt](#test-with-a-coding-agent).

## Before you start

- Install the [PowerToys build prerequisites](https://github.com/microsoft/PowerToys/blob/34fb13fc0db65cdcf6e1c92b7ca0a1d0ca401d08/doc/devdocs/readme.md): Visual Studio with the components in [`.vsconfig`](https://github.com/microsoft/PowerToys/blob/34fb13fc0db65cdcf6e1c92b7ca0a1d0ca401d08/.vsconfig), the Windows SDK and Node.js. Use the C++ build tools and .NET SDK for your PC's architecture. The build requires the exact .NET SDK version in [`global.json`](https://github.com/microsoft/PowerToys/blob/34fb13fc0db65cdcf6e1c92b7ca0a1d0ca401d08/global.json) (11.0.100), even if you have a newer SDK. Install `nuget.exe` with `winget install Microsoft.NuGet`.
- Clone PowerToys to a short folder you can write to, such as `C:\src\PowerToys`. Deeper folders hit the 260-character Windows path limit during the WinUI build. Don't name any folder in the path like a language code (`pt`, `de`, `en`, `fr`): the build then tags every string with that language and Settings fails to start. You don't need to turn on Windows long path support; the build commands below skip that check.
- If PowerToys is installed, exit it from its tray icon (**Exit**) before making the backup. While it runs, the development build hands over to it and closes. The development build runs from its own folder and does not change your installed copy.
- Back up your PowerToys settings. A development build reads and writes the same `%LOCALAPPDATA%\Microsoft\PowerToys` folder as an installed PowerToys. This copies them to a new dated folder and prints its path; keep that path for [Finish](#finish). If you have no settings yet, it says so and there is nothing to restore:

  ```powershell
  $Settings = "$env:LOCALAPPDATA\Microsoft\PowerToys"
  $Backup = "$env:USERPROFILE\PowerToys-settings-backup-$(Get-Date -Format yyyyMMdd-HHmmss)"
  if (-not (Test-Path $Settings)) { $Backup = $null; 'No PowerToys settings to back up' }
  elseif (Test-Path $Backup) { throw "Choose an unused backup folder: $Backup" }
  else { Copy-Item $Settings $Backup -Recurse -ErrorAction Stop; $Backup }
  ```

## Get the source

```powershell
$TypeThat = 'C:\src\TypeThat'
$PowerToys = 'C:\src\PowerToys'

git clone https://github.com/likamrat/TypeThat.git $TypeThat
if ($LASTEXITCODE -ne 0) { throw 'Cloning TypeThat failed' }
git clone https://github.com/microsoft/PowerToys.git $PowerToys
if ($LASTEXITCODE -ne 0) { throw 'Cloning PowerToys failed' }
git -C $PowerToys checkout (Get-Content "$TypeThat\integration\POWERTOYS_COMMIT")
if ($LASTEXITCODE -ne 0) { throw 'Checking out the pinned commit failed' }
git -C $PowerToys apply "$TypeThat\integration\powertoys.patch"
if ($LASTEXITCODE -ne 0) { throw 'Applying the patch failed' }
```

Apply the patch to a clean checkout and don't copy `src\` into the PowerToys tree as well; the patch already adds those files. It targets the PowerToys commit in `integration\POWERTOYS_COMMIT` and may not apply to another commit.

## Build

Open **Developer PowerShell for VS** and build PowerToys for your PC's architecture. This command builds the app without the test projects.

```powershell
cd $PowerToys
$Platform = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
.\tools\build\build.ps1 -Platform $Platform -Configuration Debug -ExtraArgs @('/p:SkipLongPathsCheck=true', '/p:BuildTests=false')
```

The command restores packages and builds `PowerToys.slnx`. The output is in `x64\Debug` or `ARM64\Debug`. Run the build on the same PC because it needs the Visual Studio debug runtime. Look for `build.debug.x64.errors.log` or `build.debug.arm64.errors.log` under `artifacts\logs\PowerToys`.

### Rebuild after changing TypeThat

After a full build, you can rebuild just the projects TypeThat touches. Use the same Developer PowerShell so `$Platform` is still set. First restore packages:

```powershell
cd $PowerToys
nuget restore src\modules\TypeThat\TypeThatModuleInterface\packages.config -PackagesDirectory "$PowerToys\packages"
if ($LASTEXITCODE -ne 0) { throw 'nuget restore failed' }
foreach ($project in 'src\modules\TypeThat\TypeThat.UI\TypeThat.UI.csproj', 'src\settings-ui\Settings.UI\PowerToys.Settings.csproj', 'src\settings-ui\QuickAccess.UI\PowerToys.QuickAccess.csproj', 'src\runner\runner.vcxproj') {
    msbuild $project /t:restore "/p:Platform=$Platform" /p:Configuration=Debug
    if ($LASTEXITCODE -ne 0) { throw "Restore failed for $project" }
}
```

Then rebuild the TypeThat module, the TypeThat app, Settings, Quick Access and Runner, in this order. The loop stops at the first failure:

```powershell
foreach ($folder in 'src\modules\TypeThat\TypeThatModuleInterface', 'src\modules\TypeThat\TypeThat.UI', 'src\settings-ui\Settings.UI', 'src\settings-ui\QuickAccess.UI', 'src\runner') {
    Push-Location "$PowerToys\$folder"
    & "$PowerToys\tools\build\build.ps1" -Platform $Platform -Configuration Debug -ExtraArgs '/p:SkipLongPathsCheck=true'
    $code = $LASTEXITCODE
    Pop-Location
    if ($code -ne 0) { throw "Build failed in $folder" }
}
```

On failure, look for `build.debug.x64.errors.log` or `build.debug.arm64.errors.log` under `artifacts\logs\<project>` in the PowerToys checkout.

## Run your build

1. Make sure any installed PowerToys has exited and, if you had PowerToys settings, you have a backup, as described in [Before you start](#before-you-start).
2. From your PowerToys folder, start `x64\Debug\PowerToys.exe` or `ARM64\Debug\PowerToys.exe`. PowerToys starts the TypeThat app when needed. Open **Settings** from the PowerToys tray icon, or start `PowerToys.exe` with `--open-settings=TypeThat` to go straight to the page.

Then try TypeThat:

1. Go to **Input & Output > TypeThat** and turn on **Enable TypeThat**.
2. Enter a title and two short lines of text in the editor, then select **Save text**. To try adding a file instead, choose **Actions** > **Add files** and select a small `.txt` file.
3. Under **Typing options**, choose a speed from 20 to 1,000 words per minute. Then select **Preview typing**. The text types into the preview box after the 2-second delay.
4. Open Notepad and click in an empty document. Press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>, choose your text and press <kbd>Enter</kbd>. After the delay, TypeThat types it into Notepad. Use a scratch document, not one with anything sensitive.
5. Start it again and press <kbd>Esc</kbd> partway through. Typing stops.
6. Optional: give the text its own keyboard shortcut, select **Save text**, close Settings and press the shortcut in Notepad.

See [Known limitations](limitations.md) for what TypeThat does not do.

## Test with a coding agent

Paste this into a coding agent that can use the Windows desktop:

```text
Test my TypeThat build at C:\src\PowerToys. The steps are in docs/development.md of https://github.com/likamrat/TypeThat.

1. Ask me to exit any installed PowerToys and back up my PowerToys settings if they exist. Start C:\src\PowerToys\<platform>\Debug\PowerToys.exe --open-settings=TypeThat, using x64 or ARM64 for <platform>. Turn on Enable TypeThat.
2. Create and save a text with a unique name such as "Agent test" plus the current time, and a sentence long enough to stop partway. Remember the name. Preview it.
3. Open a new Notepad window and confirm it has focus. Press Ctrl+Alt+T, choose your text in the TypeThat picker and press Enter. Start it the same way again and press Esc partway.
4. Close the Notepad windows you opened without saving, delete only the text you created, exit PowerToys and restore the backup if you made one.

Report PASS, FAIL or BLOCKED for preview, typing and Esc, based on what you see on screen. If you can't use the desktop, report BLOCKED and tell me which step to do by hand.
```

## Finish

Exit your build from its tray icon (**Exit**) rather than ending the process, so TypeThat's background app shuts down with it. To go back to your installed PowerToys, put your backup back, if you made one, and start PowerToys from the Start menu. The test settings are renamed, not deleted:

```powershell
$Backup = '<backup path printed in Before you start, or leave empty if there was none>'
if ($Backup -and -not (Test-Path "$Backup\settings.json")) { throw "No PowerToys settings found in $Backup" }
Rename-Item "$env:LOCALAPPDATA\Microsoft\PowerToys" "PowerToys-typethat-test-$(Get-Date -Format yyyyMMdd-HHmmss)" -ErrorAction Stop
if ($Backup) { Copy-Item $Backup "$env:LOCALAPPDATA\Microsoft\PowerToys" -Recurse -ErrorAction Stop }
```

Saved texts stay in `WinUI3Apps\TypeThat.LocalData\` under your build's `Debug` folder. Deleting the PowerToys folder deletes those texts.

## Code map

Paths are relative to the PowerToys tree.

| Component | Path | Role |
|---|---|---|
| Module interface (C++) | `src\modules\TypeThat\TypeThatModuleInterface` | Runner module. Registers the picker shortcut, starts the app on demand and opens Settings. Disabled by default. |
| App (WinUI 3) | `src\modules\TypeThat\TypeThat.UI` | `WinUI3Apps\PowerToys.TypeThat.exe`. Background broker and quick picker. Registers per-text shortcuts. |
| Core | `src\modules\TypeThat\TypeThat.Core` | Library model, folders and storage, backups, pacing, destination rules, text file import. No Win32 dependencies. |
| Windows input | `src\modules\TypeThat\TypeThat.Windows` | UI Automation destination checks, `SendInput` typing, interruption hooks. |
| Settings | `src\settings-ui\...\TypeThatPage.xaml`, `TypeThatViewModel.cs`, `TypeThatSettings.cs` | Saved texts with folders and their order, editor, title colors, backups, adding text files, preview and picker shortcut. |

The integration patch adds TypeThat to Runner's module list, the Settings navigation and routing, Quick Access and the solution file, along with the TypeThat source.

## Test

Build each test project from its folder with `build.ps1` without `/p:BuildTests=false`. Run these commands from the PowerToys root in the same Developer PowerShell:

- `src\modules\TypeThat\TypeThat.UnitTests`: destination rules, input encoding, storage, backups and merge, adding text files, picker order and folders, pacing, typing as keys are pressed, pausing and resuming, typing in parts, preview timing, cancellation and shortcuts. Run `vstest.console.exe "$Platform\Debug\tests\TypeThat.UnitTests\TypeThat.UnitTests.dll"`.
- `src\settings-ui\Settings.UI.UnitTests`: view model, Saved texts entry and OneDrive folder lookup tests and the settings round trip. Run `vstest.console.exe "Debug\$Platform\tests\SettingsTests\net11.0-windows10.0.26100.0\Settings.UI.UnitTests.dll" /TestCaseFilter:"FullyQualifiedName~TypeThat"`.
- `src\modules\TypeThat\TypeThat.FuzzTests`: library, backup and file-import fuzz targets with a local smoke test. Run `vstest.console.exe "$Platform\Debug\tests\TypeThat.FuzzTests\TypeThat.FuzzTests.dll"`.

Typing tests take over the keyboard and the foreground window. Run them in a virtual machine or on an isolated desktop, not on one you are working on.

For a library/editor smoke test:

1. Save two scratch texts with different names, contents and typing options. Make the second text multiline.
2. Edit the second text without saving, then search for the first text so the second row is hidden.
3. Select the first row and choose **Keep editing**. The draft should stay open and no row should be selected.
4. Select the first row again and choose **Discard changes**. The editor should show the first text and its options.
5. Save an edit to the first text, reopen Settings, and confirm only that text changed.
6. Switch away from the unchanged multiline text and confirm no discard prompt appears.

To check backups, choose **Actions** > **Backups** > **Export backup**, then import that file back into the same library with **Import backup**. The results should report every text as already present and add nothing.

## Debug

- Attach to `PowerToys.TypeThat.exe` for the app, or to `PowerToys.exe` for the module interface.
- All TypeThat logs are in `%LOCALAPPDATA%\Microsoft\PowerToys\TypeThat`, in a folder per version. The [module developer page](../doc/devdocs/modules/typethat.md#logging) lists the events and what a log line may contain.
- PowerToys native settings code finds `%LOCALAPPDATA%` through `SHGetKnownFolderPath`, so changing the `LOCALAPPDATA` environment variable does not isolate a test. Use the backup from [Before you start](#before-you-start).

For how PowerToys modules fit together, see [Creating a new PowerToy](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/development/new-powertoy.md) and the [build guidelines](https://github.com/microsoft/PowerToys/blob/main/tools/build/BUILD-GUIDELINES.md).
