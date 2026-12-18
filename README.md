<p align="center">
  <img src="docs/images/typethat-logo.svg" alt="TypeThat logo" width="128" height="128">
</p>

# TypeThat

Save text in TypeThat, click a field in another app and press a shortcut. TypeThat types the saved text one character at a time, at a speed you choose or [as you press keys](docs/usage.md#type-as-you-press-keys). For a demo, you can [split a script into parts](docs/usage.md#type-a-text-in-parts) and start each part when you're ready.

<img src="docs/images/typethat-overview-light.png" width="720" alt="TypeThat Settings with Welcome script selected in the Customer calls folder. The editor shows its four parts separated by [end] lines, and Saved texts lists folders and texts in their title colors.">

## Install TypeThat

TypeThat is an open-source app for Windows 11 on x64. Setup installs it only for you, without administrator permissions.

1. [Build the installer from source](docs/development.md) or use a copy from a trusted build. The build script produces an unsigned installer.
2. Run the TypeThat `.msi` file. For a new installation, select **Next** on the welcome and **About TypeThat** screens. Keep the default folder or [choose another folder](docs/usage.md#install-or-update-typethat). Select **Next**, check the destination and select **Install**. If you see **Update TypeThat** instead, select **Update** to use the existing folder.
3. If you see **TypeThat is running**, save your edits. Select **Close TypeThat** to let setup close the app, or choose **Exit** from the tray menu and then **Check again** in setup.
4. To open the app right away, check **Open TypeThat** and select **Finish**. Otherwise, select **Finish** and open **TypeThat** from the Start menu when you're ready.

If you see **Welcome to TypeThat**, choose **Start fresh** for an empty library or **Copy from folder** to [bring over existing texts](docs/usage.md#set-up-your-library). The originals stay where they are.

Updates keep your saved texts, TypeThat settings and logs. If you [uninstall TypeThat](docs/usage.md#uninstall-typethat), you can keep them (the default) or delete them permanently.

## Try it in Notepad

1. In TypeThat Settings, make sure **Enable TypeThat** is on. Give the text a name in **Title** and enter a short sentence in **Text to type**.
2. Select **Preview typing** to try it in the editor, then select **Save text**.
3. Click in a blank Notepad document and press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>T</kbd>. Choose your text and press <kbd>Enter</kbd>.

Press <kbd>Esc</kbd> to stop. Once automatic typing starts, another key, a click or a change of focus pauses it. To continue, click the field you want, open the picker again and select **Resume**.

By default, **Minimize** keeps Settings on the taskbar and **Close** hides it in the system tray. Expand [Window behavior](docs/usage.md#window-behavior) in Settings to change either action. Click the tray icon to reopen Settings or [right-click for quick actions](docs/usage.md#use-the-system-tray). **Start TypeThat when I sign in** is off by default.

## Guides

- [Use TypeThat](docs/usage.md): shortcuts, folders, text files and backups. For offline help, select **Learn more about TypeThat** in Settings.
- [Known limitations](docs/limitations.md): where TypeThat can type and what happens if you switch windows.
- [Find logs and report a problem](docs/usage.md#find-logs-and-report-a-problem).
- [Build and test the Windows app](docs/development.md).

## License

TypeThat is licensed under the [MIT License](LICENSE). The [Microsoft MIT notice](licenses/Microsoft-MIT.txt) applies to code with Microsoft copyright headers.
