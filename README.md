<p align="center">
  <img src="docs/images/typethat-logo.svg" alt="TypeThat logo" width="128" height="128">
</p>

# TypeThat

TypeThat is an open-source Windows app that types saved text into the field you choose, one character at a time. Press a shortcut to start. Switching fields pauses typing. Press <kbd>Esc</kbd> to stop.

![TypeThat demo: a shortcut types a saved text, the text moves into a folder and gets a new speed, and a second shortcut types another text.](https://github.com/user-attachments/assets/8264e684-9f5d-4c5e-8ee2-72c1be10b2d0)

## Install TypeThat

TypeThat runs on Windows 11 and has an installer for each kind of PC:

- **x64:** the file ending in `-win-x64.msi`
- **ARM64:** the file ending in `-win-arm64.msi`

It installs only for your Windows account and doesn't require administrator permissions. Windows Installer rollback must be enabled.

1. Download the installer for your PC from **Assets** on the [TypeThat releases page](https://github.com/likamrat/TypeThat/releases), not the source code ZIP.
2. Open the `.msi` file and select **Install**.
3. To launch the app right away, check **Open TypeThat** before selecting **Finish**. You can also open **TypeThat** from the Start menu.

TypeThat checks GitHub for new versions and tells you when there's one. You can [turn this off](docs/usage.md#check-for-new-versions) in Settings.

> [!NOTE]
> The [request for WinGet support](https://github.com/microsoft/winget-pkgs/pull/511263) is awaiting approval.

<img src="docs/images/typethat-readme-light.png" width="720" alt="TypeThat Settings with a saved text called Look, no hands. The text to type is: Look, no hands! This text is typing itself.">

## Guides

- [Use TypeThat](docs/usage.md), including [installation options and updates](docs/usage.md#install-or-update-typethat)
- [Build and test the Windows app](docs/development.md)

## License

TypeThat is licensed under the [MIT License](LICENSE). The [Microsoft MIT notice](licenses/Microsoft-MIT.txt) applies to code with Microsoft copyright headers.
