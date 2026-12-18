---
name: typethat-development
description: Use when investigating a TypeThat bug, changing the Windows app or installer, reviewing a design, or integrating fixes. Trace one user action to the responsible code and make the smallest complete change.
---

# Develop TypeThat

## Start with the reported behavior

1. Identify the entry point, what the user did, what they expected and what they saw. Use their screenshot or approved design when available. Separate the symptom from the suspected cause.
2. Match the source revision, pending edits and installed build. Different packages can share a version. If an operation might already have succeeded, check its effects without repeating it. A wrong confirmation can be the defect.
3. Keep one owner responsible for the outcome. When sharing work, agree on file ownership and pass along the evidence, constraints and stopping point. Split only independent changes.

## Find the smallest fix

Start at the relevant entry point under `standalone/` and follow the action:

| User action | Start here |
| --- | --- |
| Edit, pick a text, change settings or use the tray | `TypeThat.App` |
| Save, import or restore a library | `TypeThat.Core` for behavior, `TypeThat.Data` for storage |
| Type into another app or interrupt playback | `TypeThat.Windows` for focus and input, `TypeThat.Core` for pacing |
| Install, update or remove TypeThat | `Packaging` for the wizard and Windows Installer actions |

Reuse the existing controls and logic. Add a layer only if it removes complexity for callers. Keep unrelated cleanup, speculative options and test-only hooks out of the change.

For visual changes, check that the shipping control can deliver the approved design. Preserve keyboard access, focus and existing choices. Flag a material tradeoff before substituting a different interaction.

## Verify and integrate

- Choose the shortest check that could expose the reported failure. For a rule, extend the nearest test in `standalone/Tests` through the interface callers use. For a Windows interaction, observe the actual control or destination on an authorized isolated desktop. A calculation test alone cannot prove a drag reached its target.
- Review the diff for missing behavior and unnecessary additions. Protect unsaved edits, libraries and backup compatibility. Keep help, documentation, license notices and attribution intact and current.
- Combine related shipping changes before packaging. From the repository root, use `pwsh -NoProfile -File .\standalone\Packaging\Build-Installer.ps1` when a new installer is needed. Reuse a matching artifact for unchanged inputs. Repository-only documentation or skill changes do not require deployment.

Report the revision, changed behavior, what was observed and what remains unverified. A source fix, a working installed app and a published release are different results.
