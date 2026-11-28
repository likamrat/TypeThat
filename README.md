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
- A [PowerToys](https://github.com/microsoft/PowerToys) source checkout at the pinned commit and its [build prerequisites](docs/development.md#before-you-start), including the exact .NET SDK.

## Get started with a coding agent

Paste this into a coding agent on the Windows PC where you want to try TypeThat:

```text
Set up, build and start TypeThat on this Windows 11 PC: https://github.com/likamrat/TypeThat
Follow its AGENTS.md and docs/development.md.

- Check the guide's prerequisites, including the exact .NET SDK in the pinned global.json. Ask me before installing anything, running elevated or changing system settings.
- Clone TypeThat to C:\src\TypeThat and PowerToys to C:\src\PowerToys. If either folder exists, ask me first.
- Check out the pinned commit, apply integration/powertoys.patch once and build the full solution. If the build fails, report the first error from its log and leave the source unchanged.
- Ask me to exit any running PowerToys, then back up my PowerToys settings, if present, as the guide shows. Leave the installed PowerToys untouched.
- Start C:\src\PowerToys\x64\Debug\PowerToys.exe --open-settings=TypeThat.

You're done when the TypeThat settings page from this build is open, or when you can name the step and error that block it. Tell me the backup path. Make no commits or pushes.
```

To test an existing build, use the [test prompt](docs/development.md#test-with-a-coding-agent).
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
