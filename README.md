<p align="center">
  <img src="docs/images/typethat-logo.svg" alt="TypeThat logo" width="128" height="128">
</p>

# TypeThat

TypeThat types saved text into the active app at a set pace. You keep a library of texts in PowerToys Settings, click into a field in another app and press a shortcut. TypeThat types the text one character at a time until it finishes or you stop it.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/typethat-settings-dark.png">
  <img src="docs/images/typethat-settings-light.png" alt="The TypeThat page in PowerToys Settings: a library of six saved texts on the left and the selected text open in the editor, with its name, text, typing options, its own keyboard shortcut and a finished typing preview" width="960">
</picture>

<sub>Sample texts.</sub>

> [!IMPORTANT]
> TypeThat is a PowerToys module in development. It is not part of any official PowerToys release and does not run on its own. To try it, build PowerToys from source with TypeThat added. There is no installer and there are no signed binaries.

## Requirements

- Windows 11 x64. The build guide builds an x64 Debug PowerToys.
- A [PowerToys](https://github.com/microsoft/PowerToys) source checkout and its [build prerequisites](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/readme.md).

## Get started with a coding agent

Paste this prompt into a coding agent running on the Windows PC where you want to build TypeThat. It sets up the prerequisites, builds PowerToys with TypeThat and opens the TypeThat settings page. Your agent still asks you before it installs anything or changes system settings.

```text
Set up, build and start TypeThat on this Windows 11 x64 PC. TypeThat is a PowerToys module published as source at https://github.com/likamrat/TypeThat. Its build guide, docs/development.md, is the source of truth for commands; this prompt sets the order and the safety rules.

1. Prerequisites. Read integration/POWERTOYS_COMMIT from https://github.com/likamrat/TypeThat (the raw file on the main branch), then check this PC against the PowerToys build prerequisites at that commit: Visual Studio with the components in PowerToys' .vsconfig, the Windows SDK, the .NET SDK version in PowerToys' global.json, Node.js and Git. List what is missing and ask me before you install anything, run elevated or change a system setting.
2. Source. Clone TypeThat to C:\src\TypeThat and PowerToys to C:\src\PowerToys. If either folder already exists, stop and ask me what to do. Keep every folder in these paths free of names that look like language codes, such as pt or de.
3. Patch. In PowerToys, check out the commit from integration/POWERTOYS_COMMIT and apply integration/powertoys.patch once. The patch already adds the TypeThat files, so leave TypeThat's src folder where it is.
4. Build. Build the whole PowerToys solution with the full-build command in the guide's Build section. A non-zero exit code is a failure: read artifacts\logs\PowerToys\build.debug.x64.errors.log and report the first error. Fix only environment problems, such as a missing workload; leave source files unchanged.
5. Protect my setup. If an installed PowerToys is running, ask me to exit it from its tray icon and wait until it has exited. Then, if %LOCALAPPDATA%\Microsoft\PowerToys exists, back it up to a new folder as the guide's "Before you start" section shows. Leave the installed PowerToys folder untouched.
6. Start. Run C:\src\PowerToys\x64\Debug\PowerToys.exe --open-settings=TypeThat. Use this PowerToys.exe from the build output; TypeThat runs inside it.

You are done when PowerToys Settings from this build shows the TypeThat page, or when you can name the exact step, command and error that blocks it. A successful build on its own is not done. Finish by telling me the backup folder path (or that there was nothing to back up), that I can turn on Enable TypeThat to try it, and that the guide's Finish section restores my settings. Keep source and repository changes inside C:\src\TypeThat and C:\src\PowerToys, and make no commits or pushes. Prerequisite installs I approve and the settings backup are the only changes outside those folders.
```

To check a build that already exists, use the test prompt in [Build and try TypeThat](docs/development.md#test-with-a-coding-agent).

## Get started manually

1. Build PowerToys with TypeThat and start it, as described in [Build and try TypeThat](docs/development.md). Back up your PowerToys settings and exit any installed PowerToys first.
2. Open **PowerToys Settings > Input & Output > TypeThat** and turn on **Enable TypeThat**.
3. Select **New** > **Blank text**, enter a name and the text, then select **Save text**.
4. Click a text field in another app and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. Choose the text and press <kbd>Enter</kbd>.

Press <kbd>Esc</kbd> to stop typing.

## Guides

- [Use TypeThat](docs/usage.md)
- [Known limitations](docs/limitations.md)
- [Build and try TypeThat](docs/development.md)

## Releases

[Releases](https://github.com/likamrat/TypeThat/releases) are source snapshots for building with PowerToys. They contain no installer or signed binaries.

## Contributing

[Report a bug or suggest an improvement](https://github.com/likamrat/TypeThat/issues). Code changes follow the PowerToys [contribution guidelines](https://github.com/microsoft/PowerToys/blob/main/CONTRIBUTING.md) and coding style.

## License

TypeThat is licensed under the [MIT License](LICENSE). Source files keep their existing Microsoft Corporation copyright headers. The PowerToys integration changes files from [microsoft/PowerToys](https://github.com/microsoft/PowerToys), which is also MIT-licensed; its [license notice](licenses/PowerToys-MIT.txt) is preserved in this repository.
