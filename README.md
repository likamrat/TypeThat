<p align="center">
  <img src="docs/images/typethat-logo.svg" alt="TypeThat logo" width="128" height="128">
</p>

# TypeThat

TypeThat types saved text into the active app at a set pace. You keep a library of texts in PowerToys Settings, click into a field in another app and press a shortcut. TypeThat types the text one character at a time until it finishes or you stop it.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/typethat-settings-dark.png">
  <img src="docs/images/typethat-settings-light.png" alt="Mockup of the TypeThat page in PowerToys Settings: a library of six saved texts on the left and the selected text open in the editor, with its name, text, typing options, its own keyboard shortcut and a preview button" width="960">
</picture>

<sub>Mockup with sample texts.</sub>

> [!IMPORTANT]
> TypeThat is a PowerToys module in development. It is not part of any official PowerToys release and does not run on its own. To try it, build PowerToys from source with TypeThat added. There is no installer and there are no signed binaries.

## Requirements

- Windows 11 x64. Windows 10 and ARM64 are untested.
- A [PowerToys](https://github.com/microsoft/PowerToys) source checkout and its [build prerequisites](https://github.com/microsoft/PowerToys/blob/main/doc/devdocs/readme.md).

## Get started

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
