# Build and test TypeThat

TypeThat ships as a Windows app. Its assemblies are internal to the app and don't provide a supported interface for other applications.

## Before you start

Use Windows 11 on x64 or ARM64. To build the installer, you'll need:

- PowerShell 7.2 or later (`pwsh`) and the **.NET 11 software development kit (SDK)**.
- Visual Studio or Visual Studio Build Tools with the Windows SDK and the C++ build tools for the installer you want: x64, ARM64 or both. Setup uses C++ to check the installation folder, close TypeThat and handle startup and data removal on uninstall.
- The WiX Toolset command-line tool, version **5.0.2**. The build checks this version.

Check out the [TypeThat source](https://github.com/likamrat/TypeThat) at the revision you want to build or extract its source archive. Check that `packaging\Build-Installer.ps1` is present.

## Build the installer

From the repository root, run:

```powershell
pwsh -NoProfile -File .\packaging\Build-Installer.ps1
```

If `wix.exe` isn't on your path, pass its full path with `-Wix`. For example, to install the required version in a separate tools folder and use it for this build:

```powershell
$tools = Join-Path $env:LOCALAPPDATA 'TypeThatBuildTools'
dotnet tool install wix --version 5.0.2 --tool-path $tools
if ($LASTEXITCODE) { throw 'WiX installation failed.' }
pwsh -NoProfile -File .\packaging\Build-Installer.ps1 -Wix (Join-Path $tools 'wix.exe')
```

This builds the x64 installer. For ARM64, add `-Architecture arm64`. You can build either one on an x64 PC.

The script restores packages and publishes a self-contained Release build. Release builds record source paths relative to the repository, and the build stops if a TypeThat binary contains the build folder or your user folder. It checks the app version, runtime files, icons and [bundled guide](help/guide.html), adds license notices, then builds and validates the Windows Installer package. It doesn't launch the app.

A successful build prints the path and SHA-256 hash of `artifacts\installer\TypeThat-<version>-win-<architecture>.msi`. The version comes from `src\TypeThat.App\TypeThat.App.csproj`. Local development builds are unsigned. If the build fails, don't use a file left there by an earlier run.

Windows won't open the ARM64 installer on an x64 PC. On an ARM64 PC, either installer can replace the other, because both use the same upgrade code and folder. Some runtime files exist for only one of them. `Build-Installer.ps1` lists those files so that replacing one with the other leaves nothing behind, and `Test-Installer.ps1` checks it.

### Sign a release installer

**Sign TypeThat installer** (`.github/workflows/sign-release.yml`) runs only by manual dispatch (`workflow_dispatch`) on `main`. The managed tests and offline signing checks must run and pass for that commit before the protected signing job starts, on both x64 and ARM64. That one job builds and signs both installers from the same commit, so one approval covers both. If either fails, neither is uploaded.

To add ARM64 to a release whose x64 installer is already public, choose **arm64** under **architectures**. See [Add ARM64 to a public release](#add-arm64-to-a-public-release).

In GitHub Actions, restrict the protected `release` environment to `main`, require the repository owner's approval and disable bypass.

Use GitHub OpenID Connect (OIDC) to sign in to Azure without a client secret. Grant the workflow identity the signer role only on the certificate profile. Configure these values in the `release` environment:

- Secrets: `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`
- Variables: `AZURE_SIGNING_ENDPOINT`, `AZURE_SIGNING_ACCOUNT`, `AZURE_CERTIFICATE_PROFILE`

Before WiX packages the app, the workflow signs only these files for each architecture:

- App: `TypeThat.exe`, `TypeThat.dll`, `TypeThat.Core.dll`, `TypeThat.Data.dll`, `TypeThat.Windows.dll`
- Installer: `TypeThatSetup.dll`, `StartupCleanup.dll`

The workflow signs each MSI after the final metadata edits and validation. It uses SHA-256 for signatures and RFC 3161 timestamps, then verifies the publisher **Lior Kamrat** and the timestamp on each of the eight files per architecture.

The workflow artifact contains both signed MSIs, a `.msi.sha256` file for each and one `SHA256SUMS` with hashes for all 16 signed files. The ARM64 app and setup files are listed under `arm64/`. The workflow doesn't publish a release or submit a package to WinGet.

The offline test checks which files get signed, verifies checksum output and tests rejection rules with sample data. It doesn't sign files or check your Azure account, GitHub environment settings or credentials. Run it from the repository root:

```powershell
pwsh -NoProfile -File .\tests\Packaging\Test-ReleaseSigning.ps1
```

### Publish a stable GitHub release

1. Compare the intended commit with the last published release. Start the notes with `## What's new in v<version>`. Use short bullets for TypeThat users under `### Highlights`, `### Added`, `### Changed` and `### Fixed`. Omit sections that don't apply. Include any steps users need to install or upgrade TypeThat and anything they should know before they start typing.
2. Before signing, check that all four [**TypeThat Upgrade**](#check-upgrades-from-v100) jobs ran and passed on the intended commit. If they were skipped, run the workflow manually on `main` while that commit is still the latest. After signing, find the approved, successful **Sign TypeThat installer** run on `main` for that exact commit SHA. Check that the version in `TypeThat.App.csproj` at that commit matches both MSI versions. Download the run's artifact.
3. Confirm the run verified timestamped signatures from **Lior Kamrat** on the seven binaries above and the final MSI, for both architectures. Check that `SHA256SUMS` lists all 16 files. Verify each downloaded MSI's signature and timestamp, then compare its SHA-256 hash with both `SHA256SUMS` and its `.msi.sha256` file.
4. Before making changes, check existing tags, releases, drafts and assets. Keep prior releases intact. Reuse a matching draft and stop on conflicts. If an operation's outcome is unclear, check GitHub before retrying.
5. Prepare one draft with `v<version>` as both title and tag. Set the release target to the signing run's full commit SHA, leave the pre-release option unchecked and add the notes. Attach both original signed MSIs, their `.msi.sha256` files and `SHA256SUMS` from the same run.
6. Review the draft's title, tag, target SHA and notes. Download all five draft assets and compare them byte for byte with the originals. Confirm that the [automatic WinGet submission](#automatic-winget-submission) is intended. Get explicit approval to publish, separate from signing approval. Only the designated publisher should publish the release and mark it **Latest**.
7. Open the public release and check the notes and **Latest** label. Confirm the tag resolves to the signing run's commit. Download all five public assets, compare them with the originals and verify each MSI hash against both of its checksum files.

These steps are for a new version number, not for replacing the installer in a public release. The [new-version check](usage.md#check-for-new-versions) reads the release marked **Latest** and compares only version numbers, so TypeThat won't tell anyone about a replaced installer. A WinGet request for that version also expects the old file until you update the request.

### Add ARM64 to a public release

Use this only when the x64 installer is already public and the app source hasn't changed since. Never replace the x64 file or move the tag.

1. Check that `src` and `docs/help` on `main` match the release tag. Run **Sign TypeThat installer** on `main` with **arm64** chosen, and verify its files as above.
2. For v1.0.0, put the signed MSI's SHA-256 in `$firstArm64Installer` in `packaging\WinGet.ps1` and merge that change first. Until then, the WinGet check rejects a v1.0.0 release that has an ARM64 installer.
3. Add the run's eight `SHA256SUMS` lines after the published ones. Don't change the existing lines.
4. After approval to publish, attach the ARM64 MSI and its `.msi.sha256` file, and replace `SHA256SUMS`. In the release notes, link the commit that the ARM64 installer was built from, because the tag's source can't build it.
5. Download all five files and check them again. Confirm that the x64 file and the tag haven't changed.

### Automatic WinGet submission

Publishing a stable versioned release triggers the [WinGet workflow](../.github/workflows/winget.yml). It validates the release and manifests, then checks installation, detection and removal of the x64 installer from a local manifest on a hosted Windows runner. One manifest lists both installers when the release has both. The workflow doesn't install the ARM64 one. After validation it checks for duplicates and attempts to open a community pull request. If that fails, the run stops. Check the run and the upstream pull request before considering any manual action. Don't resubmit a pending or published version.

The hosted check doesn't use the public catalog. To verify availability, run `winget show --id LiorKamrat.TypeThat --exact --version X.Y.Z --source winget` with the release version without the `v` prefix. Compare the listed installer with the signed release.

## Install and run

Setup installs TypeThat only for you, without administrator permissions. Windows Installer rollback must be enabled so Windows can undo an interrupted installation.

1. Before updating, save any edits and [back up your library](usage.md#back-up-or-move-your-library).
2. Run the `.msi` file and follow [Install or update TypeThat](usage.md#install-or-update-typethat). The default destination is `%LOCALAPPDATA%\Programs\TypeThat`. Updates, replacements and repairs use the existing installation folder.
3. Check **Open TypeThat** before selecting **Finish** to launch the app, or open it from the Start menu. If you see **Welcome to TypeThat**, [choose how to set up your library](usage.md#set-up-your-library).

If you run setup without the wizard, save your edits and choose **Exit** from the tray menu first. Setup can't ask to close the app during an unattended installation.

To [uninstall TypeThat](usage.md#uninstall-typethat), use Windows **Settings > Apps > Installed apps > TypeThat > Uninstall**. This route uses Windows Installer's basic UI (`/qb`), not silent removal. Check that the tray app exits and Windows removes the app listing, shortcuts, startup entry, app files and empty installation folder.

In the **Uninstall TypeThat?** window, leave **Keep data** selected (the default) before selecting **Uninstall**. Choosing an option alone deletes nothing. **Cancel** leaves the app and data intact. After removal, **TypeThat was uninstalled** reports the result and offers only **Finish**. Upgrades and silent uninstalls keep your data without asking.

Test **Delete data** only in a disposable Windows profile. A separate `--data-directory` doesn't protect the default data folder, `%LOCALAPPDATA%\TypeThat`. Check the permanent deletion warning before selecting **Uninstall**. Deletion starts only after Windows confirms successful removal. The uninstaller deletes `settings.json`, `updates.json`, `Library\library.json`, `Library\picker.json` and dated `Logs\TypeThat_yyyy-MM-dd.log` files from the default folder. It removes `Library\library.lock` only if it's an empty regular file. It removes `Library` and `Logs` if they're empty. Check that exported backups, original files and unrelated files remain intact.

To return to an older build, back up first, uninstall the current version, keep your data and install a version that can [read your library format](usage.md#type-as-you-press-keys).

## Test

**TypeThat CI** (`.github/workflows/ci.yml`) runs on pull requests and pushes to `main`, once on x64 and once on ARM64. It builds the five managed test projects in Release, resolves each assembly's `TargetPath` and runs them with `dotnet vstest`. It also runs `Test-ReleaseSigning.ps1` and `Test-WinGetManifest.ps1` offline and builds an unsigned installer with `-TestSetup`.

**TypeThat CI** and **TypeThat Upgrade** skip their Windows jobs when a pull request or push to `main` changes only files on a short list, such as this guide or the README. The run page says when this happens. Any other change runs everything. A manual **TypeThat Upgrade** run never skips its jobs, and signing always runs the CI checks. The list is in `.github/scripts/Select-Checks.ps1`. Before you add a file to it, check that nothing builds, tests or ships that file. Then run `Test-SelectChecks.ps1`:

```powershell
pwsh -NoProfile -File .\tests\Workflows\Test-SelectChecks.ps1
```

The Data, Drag, Editor, Host and Picker tests in `tests` need Windows on x64 or ARM64, PowerShell 7.2 or later, the **.NET 11 SDK** with the Windows Desktop Runtime and either NuGet access or a populated package cache. You don't need to install TypeThat or WiX.

To run the managed tests locally, open PowerShell at the repository root:

```powershell
$assemblies = @()
foreach ($project in Get-ChildItem .\tests\*\*.Tests.csproj) {
    dotnet build $project.FullName -c Release --nologo -v:q
    if ($LASTEXITCODE) { throw "Build failed: $($project.Name)" }
    $assembly = dotnet msbuild $project.FullName -nologo -p:Configuration=Release -getProperty:TargetPath
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $assembly -PathType Leaf)) { throw "Missing test assembly: $($project.Name)" }
    $assemblies += $assembly
}
if (!$assemblies.Count) { throw 'No test projects found.' }
dotnet vstest @assemblies -- RunConfiguration.TreatNoTestsAsError=true
if ($LASTEXITCODE) { throw 'Tests failed.' }
```

These tests cover library storage and imports, drop targets, editor focus and selection rules, startup, shortcuts and playback. They don't verify the installer, focus in the running app or typing into another app.

### Check the installer

[Test-Installer.ps1](../tests/Packaging/Test-Installer.ps1) opens the current package (`-Msi`) and an earlier one (`-PreviousMsi`) in read-only mode to check upgrade rules and installer actions.

The optional `-WizardSha256` takes the current `.msi` file's trusted build hash. It compares the setup module loaded by the foreground wizard's host with the one in the package. This check requires an authorized, isolated Windows test machine and 64-bit PowerShell in the same session as the already-open wizard. An ambiguous match remains unverified.

To check an uninstall window, pass `-WizardSha256` with `-RemovalPhase` (`Confirm`, `Running`, `Progress` or `Complete`) and `-ClientProcessId`. Use the original Windows Installer client's process ID, not the separate UI host's. This read-only check identifies the foreground window at that moment. It doesn't authorize input or starting another wizard.

Add `-TestSetup` to the installer build command to check the native wizard's layout, navigation and handling of installer messages without showing the wizard. Run the ARM64 checks on an ARM64 PC.

These checks don't verify installation, the optional launch after **Finish** or removal through Windows **Settings > Apps > Installed apps**.

### Check upgrades from v1.0.0

**TypeThat Upgrade** (`.github/workflows/upgrade.yml`) runs on pushes to `main`, pull requests to `main` from branches in this repository and manual runs on `main`. On a temporary GitHub-hosted Windows runner, it silently installs the original signed v1.0.0 release, then upgrades it to an unsigned installer built from the commit under test. If the project version is still 1.0.0, only the test copy gets a higher patch number. The workflow runs the upgrade with and without a TypeThat startup entry, on both x64 and ARM64. v1.0.0 originally had only an x64 installer, so the ARM64 runs replace that x64 copy with an ARM64 one. They don't check an upgrade from one ARM64 version to the next.

The upgrade must keep the installation folder and startup choice. The sample library, backup, settings and picker data must stay unchanged and readable. The upgrade must leave one installed copy, with a Start menu shortcut that points to it. The workflow doesn't test replacing a build that has the same version number, the wizard, opening the app, typing or a signed upgrade.

The v1.0.0 files come from a commit pinned in the workflow and kept at `refs/upgrade-baselines/v1.0.0`. Don't move or delete that ref. The workflow doesn't use the public download, which can be replaced. It checks the file hashes and the installer's signature before building the new installer.

`Test-Upgrade.ps1` runs only in this workflow. To test the workflow's validation rules locally without installing anything, run:

```powershell
pwsh -NoProfile -File .\tests\Packaging\Test-UpgradeChecks.ps1
```

### Try the installed app with a separate library

Use an isolated Windows desktop and a scratch document. Typing sends keystrokes to the foreground window. Exit other copies first so they don't compete for the same shortcuts. Open PowerShell in the installation folder containing `TypeThat.exe` and start the app with a new local data folder:

```powershell
$sample = Join-Path $env:TEMP ("TypeThat-" + [guid]::NewGuid())
.\TypeThat.exe --data-directory $sample
```

This redirects the library, settings files and logs. It doesn't isolate system-wide shortcuts or the **Start TypeThat when I sign in** setting. Leave that setting unchanged. The Start menu opens the default library.

1. Choose **Start fresh**. Save two sample texts with different options. Make one multiline. Preview it and compare the time with the estimate.
2. Edit the second text without saving. Search for the first, select it and choose **Keep editing**. Check that the draft remains. Select the first again and choose **Discard changes**. Check that its own text and options appear.
3. Give a text a shortcut and save it. With the default [window behavior](usage.md#window-behavior), check that **Minimize** leaves Settings on the taskbar. Restore it and check that **Close** hides it in the tray. In a blank Notepad document, try the shortcut and the picker. Pause by switching fields, resume into the intended field and press **Esc** during typing to stop.
4. Choose **Turn off shortcuts** in the tray menu. Try both shortcuts in Notepad. The picker should stay closed and the saved text shouldn't appear. Choose **Open TypeThat** in the tray and preview a text in Settings. Choose **Turn on shortcuts** in the tray, return to Notepad and try both shortcuts again.
5. Choose **New text** in the tray and enter a draft. Choose **New text** again, then **Keep editing**. Check that the draft is intact. Save it, export a sample backup and import it into the same library. Check that no duplicate texts appear.
6. Select **Learn more about TypeThat** and **Learn more about typing limits**. Both should open the installed `Docs\guide.html` without a network connection. The first opens it at the top and the second at **What gets typed**. Check the contents links. With a network connection, select **See new versions** and check that the releases page opens in your browser.
7. Expand **Window behavior**. Set **Minimize** to **Hide in system tray** and **Close** to **Exit TypeThat**. Edit a sample without saving. Minimize, reopen from the tray and check the draft. Press **Alt+F4** and choose **Keep editing**. Check that **Exit** from the tray also asks before discarding the draft.
8. Exit and reopen the same sample folder with `--data-directory`. Check the window preferences, saved texts and shortcuts.

## Code map

| Location | What it contains |
|---|---|
| `src\TypeThat.App` | WinUI 3 app, first-run window, tray, sign-in and Settings editor |
| `src\TypeThat.App\Picker` | Text picker and shortcut registration (`PickerWindow` and `PickerShortcuts`) |
| `src\TypeThat.Data` | Settings, library location, one-time copy and the check for new versions |
| `src\TypeThat.Core` | Saved texts, folders, backups, imports and typing pace |
| `src\TypeThat.Windows` | Windows text field checks, keyboard input and interruption monitoring |
| `tests` | Test projects for the app and its internal components, plus scripts that check setup, upgrades, signing, WinGet and when CI can skip its Windows jobs |
| `docs\help\guide.html` | Local help copied to `Docs\guide.html` beside `TypeThat.exe` |
| `packaging` | Build, signing and WinGet scripts, setup wizard, WiX installer definition and uninstall actions |

For debugging, attach to `TypeThat.exe`. Look in `Logs` under the data folder you launched with, or [export logs from Settings](usage.md#find-logs-and-report-a-problem).
