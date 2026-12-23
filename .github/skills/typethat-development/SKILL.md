---
name: typethat-development
description: Use when investigating a TypeThat bug, changing the Windows app or installer, reviewing a design, or integrating fixes.
---

# Develop TypeThat

## Start with the reported behavior

1. Start from the user's own words, their screenshots opened directly and any approved design. Identify the entry point, what they did, what they expected and what they saw. Treat a suggested diagnosis as a hypothesis to confirm.
2. Match the source revision, pending edits and installed build. Different packages can share a version. If an operation might already have succeeded, check its effects without repeating it. A wrong confirmation can be the defect.
3. Keep one owner responsible for the outcome. When sharing work, agree on file ownership and pass along the original evidence, scope, constraints and stopping point. Split only independent changes.

## Find the smallest fix

Start at the relevant entry point and follow the action:

| User action | Start here |
| --- | --- |
| Edit, pick a text, change settings or use the tray | `src/TypeThat.App` |
| Save, import or restore a library | `src/TypeThat.Core` for behavior, `src/TypeThat.Data` for storage |
| Type into another app or interrupt playback | `src/TypeThat.Windows` for focus and input, `src/TypeThat.Core` for pacing |
| Install, update or remove TypeThat | `packaging` for the wizard and Windows Installer actions |

Reuse the existing controls and logic. Add a layer only if it removes complexity for callers. Keep unrelated cleanup, speculative options and test-only hooks out of the change. Report unrelated defects separately.

For visual changes, check that the shipping control can deliver the approved design. Preserve keyboard access, focus and existing choices. Flag a material tradeoff before substituting a different interaction.

## Verify and integrate

- Use `typethat-testing` to decide which observations still apply, close evidence gaps and recover from uncertain actions. Before accepting a change, follow its guidance to check coverage against the original request.
- Review the diff for missing behavior and unnecessary additions. Protect unsaved edits, libraries and backup compatibility. Keep help, documentation, license notices and attribution intact and current.
- Combine related shipping changes before packaging. Reuse a verified installer for unchanged inputs. Repository-only documentation or skill changes do not require deployment. For a new package or an approved release, follow the [development guide](../../../docs/development.md).

Report the revision, changed behavior, what was observed and what remains unverified. A source fix, a working installed app and a published release are different results.
