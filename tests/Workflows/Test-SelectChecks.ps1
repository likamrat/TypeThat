#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").ProviderPath
$script = "$root/.github/scripts/Select-Checks.ps1"

# These files can skip the Windows jobs only while nothing that builds, tests or ships reads them.
$readers = git -C $root grep -n -I -i -E 'docs[\\/]+(images|usage|development)|README|(AGENTS|CLAUDE|usage|development)\.md|\.github[\\/]+skills|images[\\/]+typethat-' -- `
    src tests packaging docs/help licenses .github/workflows ':!tests/Workflows/Test-SelectChecks.ps1'
if ($LASTEXITCODE -ne 1) { throw "A file listed in Select-Checks.ps1 is now used: $($readers -join '; ')" }

$saved = @{}
foreach ($name in 'GITHUB_EVENT_NAME', 'GITHUB_EVENT_PATH', 'GITHUB_OUTPUT', 'GITHUB_STEP_SUMMARY') { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }
$stage = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName()))
$origin = "$stage/origin"
$clone = "$stage/clone"
$failures = [Collections.Generic.List[string]]::new()

function Invoke-Git {
    $out = git -C $origin -c user.name=test -c user.email=test@example.com -c core.protectNTFS=false @args
    if ($LASTEXITCODE) { throw 'Could not prepare a test commit.' }
    $out
}
# Build commits without a working tree, so names that Windows can't store are tested too.
function New-Commit([string[]] $Parent, [hashtable] $Files) {
    $env:GIT_INDEX_FILE = "$stage/index"
    try {
        if ($Parent) { Invoke-Git read-tree $Parent[0] } else { Invoke-Git read-tree --empty }
        $added = foreach ($path in $Files.Keys) { if ($Files[$path]) { '--cacheinfo', "100644,$($blobs[$Files[$path]]),$path" } }
        $removed = @($Files.Keys | Where-Object { !$Files[$_] })
        if ($added) { Invoke-Git update-index --add @added }
        if ($removed) { Invoke-Git update-index --force-remove '--' @removed }
        $tree = Invoke-Git write-tree
    }
    finally { Remove-Item Env:GIT_INDEX_FILE }
    New-Merge $Parent $tree
}
function New-Merge([string[]] $Parent, [string] $Tree) {
    $parents = foreach ($item in $Parent) { '-p', $item }
    Invoke-Git commit-tree $Tree @parents -m test
}
function Assert-Checks([string] $Name, [bool] $Skip, [string] $Event, $Payload, [string] $Repository = $origin) {
    $Payload | ConvertTo-Json -Depth 5 | Set-Content "$stage/event.json"
    Remove-Item "$stage/output", "$stage/summary" -ErrorAction SilentlyContinue
    $env:GITHUB_EVENT_NAME = $Event
    $env:GITHUB_EVENT_PATH = "$stage/event.json"
    $env:GITHUB_OUTPUT = "$stage/output"
    $env:GITHUB_STEP_SUMMARY = "$stage/summary"
    Push-Location $Repository
    try { $log = & $script 2>&1 | Out-String } finally { Pop-Location }
    $output = @(Get-Content "$stage/output")
    $summary = "$(Get-Content "$stage/summary" -Raw -ErrorAction SilentlyContinue)"
    $said = if ($Skip) { $summary -like 'Windows checks skipped: *' -and $log -like '::notice::Windows checks skipped*' }
    else { !$summary -and $log -like '*Running all checks*' -and $log -notmatch '::' }
    if ($output.Count -ne 1 -or $output[0] -cne "skip=$("$Skip".ToLowerInvariant())" -or !$said) { $failures.Add("$Name -> $($output -join ',') $log") }
}
function Test-Change([string] $Name, [bool] $Skip, [hashtable] $Files) {
    $commit = New-Commit $first $Files
    # GitHub checks out a merge whose first parent is the base branch.
    Test-PullRequest $Name $Skip $commit (New-Merge $first, $commit "$commit^{tree}")
}
function Test-PullRequest([string] $Name, [bool] $Skip, [string] $Head, [string] $Merge) {
    Invoke-Git update-ref --no-deref HEAD $Merge
    Assert-Checks "pull request: $Name" $Skip pull_request @{ pull_request = @{ head = @{ sha = $Head } } }
}
function Test-Push([string] $Name, [bool] $Skip, [string] $Before, [string] $After, [bool] $Forced = $false) {
    # Start without the previous commit, as the workflow's shallow checkout does.
    if (Test-Path $clone) { Remove-Item $clone -Recurse -Force }
    git init -q $clone
    git -C $clone fetch -q --no-tags --depth=1 $origin $After
    if ($LASTEXITCODE) { throw "Could not prepare: $Name" }
    git -C $clone update-ref --no-deref HEAD $After
    git -C $clone remote add origin $origin
    Assert-Checks "push: $Name" $Skip push @{ before = $Before; forced = $Forced } $clone
}

try {
    git init -q $origin
    $blobs = @{}
    foreach ($text in 'a', 'b') {
        Set-Content "$stage/$text" $text
        $blobs[$text] = Invoke-Git hash-object -w "$stage/$text"
    }
    $first = New-Commit @() @{
        'README.md' = 'a'; 'AGENTS.md' = 'a'; 'LICENSE' = 'a'; 'docs/usage.md' = 'a'; 'docs/help/guide.html' = 'a'
        'docs/images/typethat-tray-light.png' = 'a'; 'src/TypeThat.App/App.xaml' = 'a'
    }

    foreach ($path in 'README.md', 'AGENTS.md', 'CLAUDE.md', 'docs/development.md', 'docs/usage.md', 'docs/images/typethat-new-light.png',
        'docs/images/typethat-logo.svg', '.github/skills/typethat-testing/SKILL.md', '.github/skills/typethat-testing/references/windows.md') {
        Test-Change $path $true @{ $path = 'b' }
    }
    Test-Change 'several listed files' $true @{ 'README.md' = 'b'; 'docs/usage.md' = 'b'; 'CLAUDE.md' = 'b' }
    Test-Change 'deleted listed file' $true @{ 'docs/images/typethat-tray-light.png' = $null }
    Test-Change 'renamed within the list' $true @{ 'docs/images/typethat-tray-light.png' = $null; 'docs/images/typethat-menu-light.png' = 'a' }

    foreach ($path in 'docs/help/guide.html', 'LICENSE', 'licenses/Microsoft-MIT.txt', 'src/TypeThat.App/Assets/TypeThat.png', 'src/README.md',
        'tests/Picker/PickerTests.cs', 'packaging/WinGet.ps1', '.github/workflows/ci.yml', '.github/scripts/Select-Checks.ps1', '.github/dependabot.yml',
        '.github/skills/typethat-testing/check.ps1', '.github/skills/typethat-testing/scripts/notes.md', '.gitignore', '.gitattributes', 'global.json',
        'docs/new-page.md', 'docs/images/other.png', 'docs/images/typethat-tray-light.gif', 'docs/images/nested/typethat-tray.png', 'new-file') {
        Test-Change $path $false @{ $path = 'b' }
    }
    Test-Change 'listed and source file' $false @{ 'README.md' = 'b'; 'src/TypeThat.App/App.xaml' = 'b' }
    Test-Change 'deleted source file' $false @{ 'src/TypeThat.App/App.xaml' = $null }
    Test-Change 'source moved onto the list' $false @{ 'src/TypeThat.App/App.xaml' = $null; 'CLAUDE.md' = 'a' }
    Test-Change 'listed file moved into source' $false @{ 'README.md' = $null; 'src/README.txt' = 'a' }
    Test-Change 'nothing changed' $false @{}

    # File names are untrusted. None may match by accident, or reach the log or the output.
    foreach ($path in 'readme.md', 'README.md ', "README.md`nskip=true", "README.md`r", "x`n::error::injected", 'docs/usage.md;echo injected', '$(injected).md', '`injected`.md',
        '"README.md"', '-README.md', "docs/images/typethat-$([char]0xE9).png", 'docs/images/typethat-a.png/injected.cs', 'docs/::notice::injected') {
        Test-Change "odd name $($path | ConvertTo-Json)" $false @{ $path = 'b' }
    }

    $many = @{}; foreach ($i in 1..300) { $many["docs/images/typethat-$i.png"] = 'b' }
    Test-Change '300 listed files' $true $many
    $many['docs/images/typethat-301.png'] = 'b'
    Test-Change '301 listed files' $false $many

    $source = New-Commit $first @{ 'src/TypeThat.App/App.xaml' = 'b' }
    $guide = New-Commit $source @{ 'README.md' = 'b' }
    $guide2 = New-Commit $guide @{ 'docs/usage.md' = 'b' }
    Test-Push 'several commits, source first' $false $first $guide2
    Test-Push 'several listed commits' $true $source $guide2
    Test-Push 'first push' $false ('0' * 40) $guide
    Test-Push 'force push' $false $source $guide $true
    Test-Push 'missing previous commit' $false ('1' * 40) $guide
    Test-Push 'invalid previous commit' $false '--upload-pack=injected' $guide
    Assert-Checks 'push: without details' $false push @{} $clone

    $main = New-Commit $source @{ 'packaging/WinGet.ps1' = 'b' }
    $merge = New-Commit $main, $guide @{ 'README.md' = 'b' }
    Test-PullRequest 'behind main, counts only its own files' $true $guide $merge
    Test-PullRequest 'head does not match' $false $source $merge
    Test-PullRequest 'no merge commit' $false $guide $guide
    foreach ($event in 'workflow_dispatch', 'workflow_call', 'schedule', 'pull_request_target', 'release', '') {
        Assert-Checks "event '$event'" $false $event @{ before = $source; forced = $false }
    }
}
finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name]) }
    Remove-Item -LiteralPath $stage.FullName -Recurse -Force
}
if ($failures.Count) { throw "Incorrect decisions:`n$($failures -join "`n")" }
$global:LASTEXITCODE = 0