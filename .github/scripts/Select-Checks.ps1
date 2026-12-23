#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

<#
.SYNOPSIS
Decides whether a pull request or a push to main can skip the Windows jobs.
.DESCRIPTION
Skips them only if every changed file is listed below. Anything else, including an error, runs
everything. Add a file only if the app, installer, bundled guide and tests never read it.
Test-SelectChecks.ps1 fails if one of them starts to.
#>
$repositoryOnly = @(
    'README\.md'
    'AGENTS\.md'
    'CLAUDE\.md'
    'docs/development\.md'
    'docs/usage\.md'
    'docs/images/typethat-[a-z0-9-]+\.(png|svg)'
    '\.github/skills/typethat-[a-z-]+/(SKILL|references/[a-z-]+)\.md'
)

$ErrorActionPreference = 'Stop'
$skip = $false
try {
    $event = Get-Content -LiteralPath $env:GITHUB_EVENT_PATH -Raw | ConvertFrom-Json
    if ($env:GITHUB_EVENT_NAME -ceq 'pull_request') {
        # GitHub tests a merge of the base branch and the pull request. Compare it with the base.
        $base, $head = @((git rev-list --parents -n 1 HEAD) -split ' ' | Select-Object -Skip 1)
        if (!$head -or $head -cne $event.pull_request.head.sha) { throw 'Unexpected pull request merge.' }
    }
    elseif ($env:GITHUB_EVENT_NAME -ceq 'push') {
        $base = $event.before
        if ($event.forced -ne $false -or $base -cnotmatch '^[0-9a-f]{40}\z') {
            throw 'No previous commit to compare with.'
        }
        git fetch --quiet --no-tags --depth=1 origin $base
        if ($LASTEXITCODE) { throw 'The previous commit is unavailable.' }
    }
    else { throw 'Only pull requests and pushes can skip the Windows jobs.' }

    # A rename lists both paths. Names with control characters are quoted, so they can't match the list.
    $files = @(git diff-tree -r --no-renames --name-only $base HEAD)
    if ($LASTEXITCODE) { throw 'Could not list the changed files.' }
    $pattern = "^($($repositoryOnly -join '|'))\z"
    # Changes this large aren't routine documentation.
    $skip = $files.Count -in 1..300 -and @($files -cnotmatch $pattern).Count -eq 0
    $reason = if ($skip) { 'Windows checks skipped: this change only affects documentation or contributor guidance.' }
    else { 'Running all checks: this change can affect the app, installer or tests.' }
}
catch { $reason = 'Running all checks: the changed files could not be confirmed.' }

# Never print file names. They come from the pull request.
"skip=$("$skip".ToLowerInvariant())" >> $env:GITHUB_OUTPUT
if ($skip) {
    $reason >> $env:GITHUB_STEP_SUMMARY
    "::notice::$reason"
}
else { $reason }
$global:LASTEXITCODE = 0