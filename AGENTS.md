# TypeThat

TypeThat is a PowerToys module. This repository is a source overlay for PowerToys and doesn't build on its own; [docs/development.md](docs/development.md) has the build, run and test commands.

- `integration/powertoys.patch` is the complete change to PowerToys at the commit in `integration/POWERTOYS_COMMIT`. Apply it once to a clean checkout of that commit.
- `src/` and `doc/` mirror every file the patch adds, at the same paths. Make a change in a PowerToys tree where the patch was applied with `git apply --index`. Stage only the source and doc files you changed, regenerate the patch with `git diff --cached --binary <commit>`, and copy the changed files into the mirror, so the patch and the mirror stay identical. Build output and local data stay unstaged. The patch contains binary files and mixed line endings, so keep it byte for byte; `.gitattributes` marks it `-text` to stop Git converting it.
- Build the full PowerToys solution before using the guide's TypeThat-only rebuild commands. Use a PowerToys path in which no folder is named like a language code, such as `pt` or `de`; MakePri reads those as language tags and Settings fails to start.
- Run tests with `vstest.console.exe` as the guide's Test section shows.
- A development build reads and writes `%LOCALAPPDATA%\Microsoft\PowerToys`, the same folder as an installed PowerToys. Back it up before running a build, and keep saved texts in `WinUI3Apps\TypeThat.LocalData` intact.
- Keep the MIT license notices and the Microsoft copyright headers in source files.
- User documentation is in `docs/`. `doc/devdocs/modules/typethat.md` is the module page PowerToys expects for every module, and `src/modules/TypeThat/Docs/guide.html` is the guide bundled with the app; keep their user-facing sections consistent with `docs/usage.md`.
