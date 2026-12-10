<p align="center">
  <img src="docs/images/typethat-logo.svg" alt="TypeThat logo" width="128" height="128">
</p>

# TypeThat

Save text in PowerToys Settings, click a field in another app and press a shortcut. TypeThat types the saved text one character at a time, at the speed you choose or [one character per key you press](docs/usage.md#type-as-you-press-keys). A long text can also be [typed in parts](docs/usage.md#type-a-text-in-parts), one part each time you press its shortcut.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/typethat-overview-dark.png">
  <img src="docs/images/typethat-overview-light.png" alt="The TypeThat page in PowerToys Settings with sample data: Saved texts with folders and colored titles on the left, and the selected text open in the editor on the right with its title, folder and text to type" width="960">
</picture>

<sub>Saved texts and the editor, with sample data.</sub>

> [!IMPORTANT]
> TypeThat is a PowerToys module. It is not part of any official PowerToys release and does not run on its own. To try it, build PowerToys from source with TypeThat added. There is no installer and there are no signed binaries.

## Requirements

- Windows 11 on x64 or ARM64.
- A [PowerToys](https://github.com/microsoft/PowerToys) source checkout at the pinned commit and its [build prerequisites](docs/development.md#before-you-start), including the exact .NET SDK.

## Get started with a coding agent

Paste this into a coding agent on the Windows PC where you want to try TypeThat:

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

To test an existing build, use the [test prompt](docs/development.md#test-with-a-coding-agent).

## Get started manually

1. Build PowerToys with TypeThat and start it, as described in [Build and try TypeThat](docs/development.md). Back up your PowerToys settings and exit any installed PowerToys first.
2. Open **PowerToys Settings > Input & Output > TypeThat** and turn on **Enable TypeThat**.
3. Enter a title and the text in the editor, then select **Save text**.
4. Click a text field in another app and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. Choose the text and press <kbd>Enter</kbd>.

Press <kbd>Esc</kbd> to stop typing. Any other key or a click pauses it, and the picker can resume it.

## Guides

- [Use TypeThat](docs/usage.md): save and type texts, type them in parts or as you press keys, organize them in folders in your own order, add text files and back up your library
- [Known limitations](docs/limitations.md)
- [Find logs and report a problem](docs/usage.md#find-logs-and-report-a-problem): where TypeThat writes its logs and what to attach to a bug report
- [Build and try TypeThat](docs/development.md)

## Releases

[Releases](https://github.com/likamrat/TypeThat/releases) are source snapshots for building with PowerToys. They contain no installer or signed binaries.

## Contributing

- [Report a bug or suggest an improvement](https://github.com/likamrat/TypeThat/issues).
- For a bug, select **Export logs** under **Troubleshooting** on the TypeThat page in Settings, and attach the zip file.
- Logs are in `%LOCALAPPDATA%\Microsoft\PowerToys\TypeThat`.
- Code changes follow the PowerToys [contribution guidelines](https://github.com/microsoft/PowerToys/blob/main/CONTRIBUTING.md) and coding style.

## License

TypeThat is licensed under the [MIT License](LICENSE). Source files keep their existing Microsoft Corporation copyright headers. The PowerToys integration changes files from [microsoft/PowerToys](https://github.com/microsoft/PowerToys), which is also MIT-licensed; its [license notice](licenses/PowerToys-MIT.txt) is preserved in this repository.
