---
name: typethat-testing
description: Use when designing, running or interpreting TypeThat regression checks, Windows interactions, setup, removal, release verification or recovery.
---

# Test TypeThat

## Choose the smallest proof

Ask: **What would the user see fail, and would this check catch it?** Match existing evidence, including user observations, to the build, entry point, input method, theme and visible result. Reuse it only for unaffected behavior whose relevant inputs and conditions still match. A new package, owner or checklist alone is not a reason to repeat a check.

Verify only the missing or affected outcome. If a specific route, theme or independent verification was requested, no substitute satisfies it, and the implementer's evidence is not independent. Combine compatible observations in one authorized pass.

For a fix, show the same check failing for the right reason before and passing after. When only a live check can show the behavior, the reported failure can serve as the before. Broaden only for an affected dependency or a required check.

- **Logic:** Extend the nearest existing test through the interface callers use. Use an independent expected result, not a copied formula, private call or mock's own answer.
- **Windows behavior:** Follow the relevant section of [Windows checks](references/windows.md) before touching a desktop, library or installation. Use the normal entry point. A click, return code or internal property alone does not prove the user saw the right result.
- **Appearance:** Compare the rendered control with the approved reference separately from navigation. For example, a path can be correct but clipped. Check a longer value only when it exercises the affected layout.
- **Final integrated product candidate:** The integrator runs the [full managed tests](../../../docs/development.md#test), applicable packaging checks and any affected or requested Windows check still lacking evidence, locally on the exact combined revision. After a correction, rerun what it affects. Interim commits and test-only changes need only focused checks. Repository documentation or guidance alone needs its content and links checked, not the managed suite. Required release checks still apply.

For managed tests, build the affected project under `tests` in Release and pass its `TargetPath` to `dotnet vstest`. Append `-- RunConfiguration.TreatNoTestsAsError=true` so the run fails if it finds no tests. For native wizard checks, include `-TestSetup` on the planned [installer build](../../../docs/development.md#build-the-installer). Neither proves what happened during an actual installation.

## Separate test development from live retries

**During a live check**, stop a failing method at the first failure. Record the last confirmed action and what may have changed. Reuse sufficient evidence. Once safe, use at most one simpler existing route for a missing observation. Otherwise mark it unverified. A different operator or a renamed script does not reset the limit.

**For a coverage gap**, name the failure existing checks miss. Prove the hardest assumption offline first, including rejection of wrong targets. Extend the nearest test or add one focused check. Keep machine coordination outside the test and reuse existing safeguards. Skip duplicate assertions, custom runners and test-only product hooks.

**Before a live pass**, identify what changed and why it addresses the gap. Confirm authorization, a known starting state and exclusive access. Run the improved check once for the missing outcome. Do not use the live desktop to debug a succession of variants. If blocked, report the last confirmed state, the missing capability and who can resolve it.

**If a write is uncertain, recovery comes first.** Freeze further writes. Check the original operation, pending work and actual state read-only. Do not replay input to discover what happened. Keep other operators out while a write could still complete. Report the risk and perform only authorized recovery. A stop request ends the check; later permission covers only the stated scope.

Restore test changes, remove only test artifacts and confirm no automation can still act.

**Check coverage against the original request.** Compare the surfaces, actions, input methods and themes the user requested with what you observed and any earlier results that still apply. Inference is not observation, and a passing sample does not prove a broader goal. Only the user can narrow the scope.

Report **worked**, **failed** or **unverified** for each requested outcome, with the build, route, input method, observed result and evidence, noting what was reused. Distinguish product behavior from tool failures. If the user will try it next, leave the requested starting screen visible and stop.
