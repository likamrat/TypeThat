# Build and try TypeThat

TypeThat is a PowerToys module, so you build it inside a PowerToys source tree and run that build. `integration\powertoys.patch` is the complete change to PowerToys: it adds every TypeThat file and registers the module with PowerToys Runner and Settings. The `src\` and `doc\` folders hold the files the patch adds, at their PowerToys paths, so you can read them here. `doc\devdocs\modules\typethat.md` is the developer page that PowerToys expects every module to have.

## Before you start

- Install the [PowerToys build prerequisites](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/readme.md): Visual Studio with the listed workloads, the Windows SDK and Node.js. Also install `nuget.exe` (`winget install Microsoft.NuGet`).
- Clone PowerToys to a short folder such as `C:\src\PowerToys`. Deeper folders hit the 260-character Windows path limit during the WinUI build. Don't name any folder in the path like a language code (`pt`, `de`, `en`, `fr`): the build then tags every string with that language and Settings fails to start. You don't need to turn on Windows long path support; the build commands below skip that check.
- If PowerToys is installed, exit it from its tray icon (**Exit**) before making the backup. While it runs, the development build hands over to it and closes. The development build runs from its own folder and does not change your installed copy.
- Back up your PowerToys settings. A development build reads and writes the same `%LOCALAPPDATA%\Microsoft\PowerToys` folder as an installed PowerToys. This copies them to a new dated folder and prints its path; keep that path for [Finish](#finish):

  ```powershell
  $Backup = "$env:USERPROFILE\PowerToys-settings-backup-$(Get-Date -Format yyyyMMdd-HHmmss)"
  if (Test-Path $Backup) { throw "Choose an unused backup folder: $Backup" }
  Copy-Item "$env:LOCALAPPDATA\Microsoft\PowerToys" $Backup -Recurse -ErrorAction Stop
  $Backup
  ```

## Get the source

```powershell
$TypeThat = 'C:\src\TypeThat'
$PowerToys = 'C:\src\PowerToys'

git clone https://github.com/likamrat/TypeThat.git $TypeThat
git clone https://github.com/microsoft/PowerToys.git $PowerToys
git -C $PowerToys checkout (Get-Content "$TypeThat\integration\POWERTOYS_COMMIT")
git -C $PowerToys apply "$TypeThat\integration\powertoys.patch"
```

Apply the patch to a clean checkout and don't copy `src\` into the PowerToys tree as well; the patch already adds those files. It targets the PowerToys commit in `integration\POWERTOYS_COMMIT` and may not apply to another commit.

## Build

Build the whole PowerToys solution once. Run this from a **Developer PowerShell for VS**, in the PowerToys folder:

```powershell
cd $PowerToys
.\tools\build\build.ps1 -Platform x64 -Configuration Debug '/p:SkipLongPathsCheck=true'
```

This restores packages and builds `PowerToys.slnx`, the same as **Build Solution** in Visual Studio, into `x64\Debug`. It needs the Visual Studio workloads listed in the PowerToys prerequisites. Run the build on the machine where you built it; Debug builds rely on the debug runtime that Visual Studio installs. On failure, read `artifacts\logs\PowerToys\build.debug.x64.errors.log`.

### Rebuild after changing TypeThat

After a complete build, you can rebuild only the projects TypeThat touches. Run these from the same Developer PowerShell. First restore packages:

```powershell
cd $PowerToys
nuget restore src\modules\TypeThat\TypeThatModuleInterface\packages.config -PackagesDirectory "$PowerToys\packages"
if ($LASTEXITCODE -ne 0) { throw 'nuget restore failed' }
foreach ($project in 'src\modules\TypeThat\TypeThat.UI\TypeThat.UI.csproj', 'src\settings-ui\Settings.UI\PowerToys.Settings.csproj', 'src\settings-ui\QuickAccess.UI\PowerToys.QuickAccess.csproj', 'src\runner\runner.vcxproj') {
    msbuild $project /t:restore /p:Platform=x64 /p:Configuration=Debug
    if ($LASTEXITCODE -ne 0) { throw "Restore failed for $project" }
}
```

Then rebuild the TypeThat module, the TypeThat app, Settings, Quick Access and Runner, in this order. The loop stops at the first failure:

```powershell
foreach ($folder in 'src\modules\TypeThat\TypeThatModuleInterface', 'src\modules\TypeThat\TypeThat.UI', 'src\settings-ui\Settings.UI', 'src\settings-ui\QuickAccess.UI', 'src\runner') {
    Push-Location "$PowerToys\$folder"
    & "$PowerToys\tools\build\build.ps1" -Platform x64 -Configuration Debug '/p:SkipLongPathsCheck=true'
    $code = $LASTEXITCODE
    Pop-Location
    if ($code -ne 0) { throw "Build failed in $folder" }
}
```

On failure, read `artifacts\logs\<project>\build.debug.x64.errors.log` in the PowerToys folder.

## Run your build

1. Make sure any installed PowerToys has exited and you have a settings backup, as described in [Before you start](#before-you-start).
2. Start `C:\src\PowerToys\x64\Debug\PowerToys.exe` from your build output. Start this file, not `WinUI3Apps\PowerToys.TypeThat.exe`: TypeThat runs through PowerToys. A PowerToys tray icon appears; open **Settings** from it.

Then try TypeThat:

1. Go to **Input & Output > TypeThat** and turn on **Enable TypeThat**.
2. Select **New** > **Blank text**. Enter a name and two short lines of text, then select **Save text**. To try import instead, use **New** > **From file…** with a small `.txt` file, then select **Save text**.
3. Under **Typing options**, choose a speed from 20 to 1,000 words per minute. Then select **Preview typing**. The text types into the preview box after the 2-second delay.
4. Open Notepad and click in an empty document. Press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>, choose your text and press <kbd>Enter</kbd>. After the delay, TypeThat types it into Notepad. Use a scratch document, not one with anything sensitive.
5. Start it again and press <kbd>Esc</kbd> partway through. Typing stops.
6. Optional: give the text its own keyboard shortcut, select **Save text**, close Settings and press the shortcut in Notepad.

See [Known limitations](limitations.md) for what TypeThat does not do.

## Test with a coding agent

After a complete build, paste this prompt into a coding agent that can drive the Windows desktop. It runs the steps above and reports what it saw.

```text
Test my local TypeThat build. It is a PowerToys build at C:\src\PowerToys that already includes TypeThat; the steps are in "Run your build" in docs/development.md of https://github.com/likamrat/TypeThat.

Before you start: confirm C:\src\PowerToys\x64\Debug\PowerToys.exe exists. If an installed PowerToys is running, ask me to exit it from its tray icon and wait until it has exited. Then, if %LOCALAPPDATA%\Microsoft\PowerToys exists, back it up to a new folder as that guide's "Before you start" section shows, and tell me the path. Leave my existing saved texts in place.

Then drive the desktop UI:
1. Run C:\src\PowerToys\x64\Debug\PowerToys.exe --open-settings=TypeThat and turn on Enable TypeThat.
2. If the library already has a text named "Agent test", stop and ask me. Otherwise select New > Blank text, name it "Agent test" and set its text to "Hello from TypeThat. This sentence is long enough to stop partway." Select Save text.
3. Select Preview typing and confirm the text appears in the preview box.
4. Start a new, empty Notepad window yourself. Click in it and confirm Notepad has keyboard focus before you send any keys. Press Ctrl+Alt+T, choose "Agent test" and press Enter. Confirm Notepad shows the text.
5. Do step 4 again and press Esc while it is typing. Confirm typing stops before the end of the sentence.
6. Close every Notepad window you started, without saving. Delete the "Agent test" text you created, and only that one. Exit PowerToys from its tray icon. If you made a settings backup, restore it as the guide's Finish section shows.

Report PASS, FAIL or BLOCKED for each step, based on what you saw on screen. If you cannot drive the desktop UI, report BLOCKED and tell me which step to do by hand; unit test results do not count as a UI result.
```

## Finish

Exit your build from its tray icon (**Exit**) rather than ending the process, so TypeThat's background app shuts down with it. To go back to your installed PowerToys, put your backup back and start PowerToys from the Start menu. The test settings are renamed, not deleted:

```powershell
$Backup = '<backup path printed in Before you start>'
if (-not (Test-Path "$Backup\settings.json")) { throw "No PowerToys settings found in $Backup" }
Rename-Item "$env:LOCALAPPDATA\Microsoft\PowerToys" "PowerToys-typethat-test-$(Get-Date -Format yyyyMMdd-HHmmss)" -ErrorAction Stop
Copy-Item $Backup "$env:LOCALAPPDATA\Microsoft\PowerToys" -Recurse -ErrorAction Stop
```

Saved texts stay in `C:\src\PowerToys\x64\Debug\WinUI3Apps\TypeThat.LocalData\` and are removed with the PowerToys folder.

## Code map

Paths are relative to the PowerToys tree.

| Component | Path | Role |
|---|---|---|
| Module interface (C++) | `src\modules\TypeThat\TypeThatModuleInterface` | Runner module. Registers the picker shortcut, starts the app on demand and opens Settings. Disabled by default. |
| App (WinUI 3) | `src\modules\TypeThat\TypeThat.UI` | `WinUI3Apps\PowerToys.TypeThat.exe`. Background broker and quick picker. Registers per-text shortcuts. |
| Core | `src\modules\TypeThat\TypeThat.Core` | Library model and storage, pacing, destination rules, file import. No Win32 dependencies. |
| Windows input | `src\modules\TypeThat\TypeThat.Windows` | UI Automation destination checks, `SendInput` typing, interruption hooks. |
| Settings | `src\settings-ui\...\TypeThatPage.xaml`, `TypeThatViewModel.cs`, `TypeThatSettings.cs` | Library editor, preview and picker shortcut. |

The integration patch adds TypeThat to Runner's module list, the Settings navigation and routing, Quick Access and the solution file, along with the TypeThat source.

## Test

Tests run with `vstest.console.exe` from a Visual Studio Developer PowerShell, not `dotnet test`. Build each test project from its folder first, with the same `build.ps1` command as above.

- `src\modules\TypeThat\TypeThat.UnitTests`: destination rules, input encoding, storage, pacing, cancellation and shortcuts. Run `vstest.console.exe x64\Debug\tests\TypeThat.UnitTests\TypeThat.UnitTests.dll` from the PowerToys root.
- `src\settings-ui\Settings.UI.UnitTests`: view model tests and the settings round trip. Run `vstest.console.exe Debug\x64\tests\SettingsTests\net11.0-windows10.0.26100.0\Settings.UI.UnitTests.dll /TestCaseFilter:"FullyQualifiedName~TypeThat"`.
- `src\modules\TypeThat\TypeThat.FuzzTests`: library and file-import fuzz targets with a local smoke test. Run `vstest.console.exe x64\Debug\tests\TypeThat.FuzzTests\TypeThat.FuzzTests.dll`.

Typing tests take over the keyboard and the foreground window. Run them in a virtual machine or on an isolated desktop, not on one you are working on.

## Debug

- Attach to `PowerToys.TypeThat.exe` for the app, or to `PowerToys.exe` for the module interface.
- App exceptions go to `errors.log` beside `library.json` in `WinUI3Apps\TypeThat.LocalData\`.
- PowerToys native settings code finds `%LOCALAPPDATA%` through `SHGetKnownFolderPath`, so changing the `LOCALAPPDATA` environment variable does not isolate a test. Use the backup from [Before you start](#before-you-start).

For how PowerToys modules fit together, see [Creating a new PowerToy](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/development/new-powertoy.md) and the [build guidelines](https://github.com/microsoft/PowerToys/blob/main/tools/build/BUILD-GUIDELINES.md).
