# Build and develop

TypeThat is a PowerToys module, so it builds inside a PowerToys source tree. `integration\powertoys.patch` is the complete change to PowerToys: it adds every TypeThat file and registers the module with PowerToys Runner and Settings. The `src\` folder holds the same TypeThat files for reading and review.

## Get a build

You need the [PowerToys build prerequisites](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/readme.md), including Visual Studio and the Windows SDK it lists.

```powershell
$TypeThat = 'C:\src\TypeThat'     # this repository
$PowerToys = 'C:\src\PowerToys'

git clone https://github.com/microsoft/PowerToys.git $PowerToys
git -C $PowerToys checkout (Get-Content "$TypeThat\integration\POWERTOYS_COMMIT")
git -C $PowerToys submodule update --init --recursive
git -C $PowerToys apply "$TypeThat\integration\powertoys.patch"
```

Apply the patch to a clean checkout and don't copy `src\` into the PowerToys tree as well; the patch already adds those files. It targets the PowerToys commit in `integration\POWERTOYS_COMMIT` and may not apply to another commit.

Restore packages once with `tools\build\build-essentials.cmd`. Then run `tools\build\build.ps1 -Platform x64 -Configuration Debug` from inside each project folder of the PowerToys tree, in this order, and stop at the first non-zero exit code:

1. `src\modules\TypeThat\TypeThatModuleInterface`
2. `src\modules\TypeThat\TypeThat.UI`
3. `src\settings-ui\Settings.UI`
4. `src\settings-ui\QuickAccess.UI`
5. `src\runner`

On failure, read `artifacts\logs\<project>\build.debug.x64.errors.log`. Start `x64\Debug\PowerToys.exe` only after every build succeeds. Don't copy development output over an installed PowerToys.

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

Tests run with `vstest.console.exe` from a Visual Studio Developer PowerShell, not `dotnet test`. Build each test project from its folder first.

- `src\modules\TypeThat\TypeThat.UnitTests`: destination rules, input encoding, storage, pacing, cancellation and shortcuts. Run `vstest.console.exe x64\Debug\tests\TypeThat.UnitTests\TypeThat.UnitTests.dll` from the PowerToys root.
- `src\settings-ui\Settings.UI.UnitTests`: view model tests and the settings round trip. Run the built `Settings.UI.UnitTests.dll` under `Debug\x64\tests\SettingsTests\` with `/TestCaseFilter:"FullyQualifiedName~TypeThat"`.
- `src\modules\TypeThat\TypeThat.FuzzTests`: library, Unicode and file-import fuzz targets with a local smoke test.

Typing tests take over the keyboard and the foreground window. Run them in a virtual machine or on an isolated desktop, not on one you are working on.

## Debug

- Attach to `PowerToys.TypeThat.exe` for the app, or to `PowerToys.exe` for the module interface.
- App exceptions go to `errors.log` beside `library.json` in `WinUI3Apps\TypeThat.LocalData\`.
- PowerToys native settings code finds `%LOCALAPPDATA%` through `SHGetKnownFolderPath`, so changing the `LOCALAPPDATA` environment variable does not isolate a test. Back up your PowerToys settings before testing and restore them afterwards.

For how PowerToys modules fit together, see [Creating a new PowerToy](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/development/new-powertoy.md) and the [build guidelines](https://github.com/microsoft/PowerToys/blob/main/tools/build/BUILD-GUIDELINES.md).
