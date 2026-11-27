# Copyright (c) Microsoft Corporation
# The Microsoft Corporation licenses this file to you under the MIT license.
# See the LICENSE file in the project root for more information.

#requires -Version 7.0
param(
    [Parameter(Mandatory)]
    [string]$RuntimeDirectory,
    [Parameter(Mandatory)]
    [string]$WinAppPath,
    [Parameter(Mandatory)]
    [string]$ArtifactsDirectory,
    [switch]$IsolatedDesktop
)
$ErrorActionPreference = 'Stop'
if (!$IsolatedDesktop) { throw 'Run this foreground-input regression check only on an isolated test desktop.' }
if (Test-Path -LiteralPath $ArtifactsDirectory) { throw 'Choose a new artifacts directory to avoid overwriting data.' }
$executable = Join-Path $RuntimeDirectory 'PowerToys.TypeThat.exe'
foreach ($path in @($executable,$WinAppPath)) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required executable not found: $path" }
}
$session = [Diagnostics.Process]::GetCurrentProcess().SessionId
if (Get-CimInstance Win32_Process -Filter "Name='PowerToys.TypeThat.exe'" | Where-Object SessionId -eq $session) {
    throw 'Another TypeThat process is running. It will not be activated or closed.'
}
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class TypeThatShortcutTestForeground
{
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
}
'@
if ([TypeThatShortcutTestForeground]::GetForegroundWindow() -eq [IntPtr]::Zero) {
    throw 'No input desktop is attached.'
}
New-Item -ItemType Directory -Path $ArtifactsDirectory | Out-Null
$data = Join-Path $ArtifactsDirectory 'data'
$results = [Collections.Generic.List[object]]::new()
$app = $null
$failure = $null
function Invoke-ShortcutTestUi {
    $output = & $WinAppPath ui @args 2>&1
    $code = $LASTEXITCODE
    Add-Content -LiteralPath (Join-Path $ArtifactsDirectory 'steps.log') -Value (($args -join ' ') + "`n" + ($output -join "`n"))
    if ($code -ne 0) { throw ($output -join ' ') }
    return ($output -join "`n")
}
function Assert-PtForegroundOrAbort([int]$AppId) {
    $owner = [uint32]0
    [void][TypeThatShortcutTestForeground]::GetWindowThreadProcessId(
        [TypeThatShortcutTestForeground]::GetForegroundWindow(),[ref]$owner)
    if ($owner -ne $AppId) { throw 'The owned test app is not foreground. No keys were sent.' }
}
try {
    $app = Start-Process -FilePath $executable -WorkingDirectory $RuntimeDirectory -WindowStyle Minimized -PassThru `
        -ArgumentList @('--minimized','--data-directory',('"' + $data + '"'))
    $event = $null
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    while (![Threading.EventWaitHandle]::TryOpenExisting('Local\PowerToys.TypeThat.App.ShowEditor',[ref]$event)) {
        $app.Refresh()
        if ($app.HasExited -or [DateTime]::UtcNow -gt $deadline) { throw 'The test app did not initialize.' }
        Start-Sleep -Milliseconds 100
    }
    try { [void]$event.Set() } finally { $event.Dispose() }
    Invoke-ShortcutTestUi wait-for TypeThatName -a $app.Id -t 8000 | Out-Null
    Invoke-ShortcutTestUi set-value TypeThatName 'Shortcut capture regression' -a $app.Id | Out-Null
    Invoke-ShortcutTestUi set-value TypeThatContent 'demo' -a $app.Id | Out-Null
    foreach ($attempt in 1..3) {
        Invoke-ShortcutTestUi invoke TypeThatClearShortcut -a $app.Id | Out-Null
        Invoke-ShortcutTestUi focus TypeThatTextShortcut -a $app.Id | Out-Null
        Assert-PtForegroundOrAbort -AppId $app.Id
        Invoke-ShortcutTestUi send-keys ctrl+alt+shift+f8 -a $app.Id --via send-input | Out-Null
        Invoke-ShortcutTestUi invoke TypeThatSave -a $app.Id | Out-Null
        $deadline = [DateTime]::UtcNow.AddSeconds(3)
        do {
            Start-Sleep -Milliseconds 100
            $stream = [IO.File]::Open((Join-Path $data 'library.json'),[IO.FileMode]::Open,[IO.FileAccess]::Read,
                [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
            $reader = [IO.StreamReader]::new($stream)
            try { $library = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
            $shortcut = $library.Texts[-1].Shortcut
            $passed = $shortcut.Modifiers -eq 7 -and $shortcut.Key -eq 119
        } while (!$passed -and [DateTime]::UtcNow -lt $deadline)
        $results.Add([pscustomobject]@{Attempt=$attempt;Passed=$passed;Shortcut=$shortcut})
        if (!$passed) { throw "Fast shortcut capture failed on attempt $attempt." }
    }
    Invoke-ShortcutTestUi screenshot -a $app.Id -o (Join-Path $ArtifactsDirectory 'shortcut-captured.png') | Out-Null
    Invoke-ShortcutTestUi invoke TypeThatNewText -a $app.Id | Out-Null
    Invoke-ShortcutTestUi set-value TypeThatName 'Conflicting shortcut draft' -a $app.Id | Out-Null
    Invoke-ShortcutTestUi set-value TypeThatContent 'another demo' -a $app.Id | Out-Null
    Invoke-ShortcutTestUi focus TypeThatTextShortcut -a $app.Id | Out-Null
    Assert-PtForegroundOrAbort -AppId $app.Id
    Invoke-ShortcutTestUi send-keys ctrl+alt+shift+f8 -a $app.Id --via send-input | Out-Null
    Invoke-ShortcutTestUi invoke TypeThatSave -a $app.Id | Out-Null
    if ($app.WaitForExit(1000)) { throw "Shortcut conflict closed the app with exit code $($app.ExitCode)." }
    $stream = [IO.File]::Open((Join-Path $data 'library.json'),[IO.FileMode]::Open,[IO.FileAccess]::Read,
        [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    $reader = [IO.StreamReader]::new($stream)
    try { $library = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
    if (@($library.Texts).Count -ne 1 -or $library.Texts[0].Name -ne 'Shortcut capture regression') {
        throw 'A conflicting shortcut changed the original saved text library.'
    }
    $status = Invoke-ShortcutTestUi inspect TypeThatStatus -a $app.Id --depth 3 --json
    if ($status -notmatch [regex]::Escape('A shortcut cannot be assigned to more than one text.')) {
        throw 'The shortcut conflict was not reported in the native status bar.'
    }
    Invoke-ShortcutTestUi screenshot -a $app.Id -o (Join-Path $ArtifactsDirectory 'shortcut-conflict.png') | Out-Null
}
catch { $failure = $_.Exception.Message }
finally {
    if ($app) {
        $app.Refresh()
        if (!$app.HasExited) {
            $shutdown = $null
            if ([Threading.EventWaitHandle]::TryOpenExisting('Local\PowerToys.TypeThat.Shutdown',[ref]$shutdown)) {
                try { [void]$shutdown.Set() } finally { $shutdown.Dispose() }
                [void]$app.WaitForExit(3000)
            }
            $app.Refresh()
            if (!$app.HasExited) { Stop-Process -Id $app.Id }
        }
    }
    [pscustomobject]@{Results=$results.ToArray();Error=$failure;RuntimeDirectory=$RuntimeDirectory} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $ArtifactsDirectory 'results.json')
}
if ($failure) { throw $failure }
