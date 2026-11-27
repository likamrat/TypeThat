# Copyright (c) Microsoft Corporation
# The Microsoft Corporation licenses this file to you under the MIT license.
# See the LICENSE file in the project root for more information.

#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$RuntimeDirectory,
    [Parameter(Mandatory)][string]$WinAppPath,
    [Parameter(Mandatory)][string]$ForegroundGuardScript,
    [Parameter(Mandatory)][string]$ArtifactsDirectory,
    [switch]$IsolatedDesktop
)
$ErrorActionPreference = 'Stop'
if (!$IsolatedDesktop) { throw 'Run this foreground-input regression only on an isolated test desktop.' }
if (Test-Path -LiteralPath $ArtifactsDirectory) { throw 'Choose a new artifacts directory.' }
foreach ($file in @((Join-Path $RuntimeDirectory 'PowerToys.TypeThat.exe'),$WinAppPath,$ForegroundGuardScript)) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Required file not found: $file" }
}
$session = [Diagnostics.Process]::GetCurrentProcess().SessionId
if (Get-CimInstance Win32_Process -Filter "Name='PowerToys.TypeThat.exe'" | Where-Object SessionId -eq $session) {
    throw 'Another TypeThat process is running. It will not be activated or closed.'
}
$env:PATH = (Split-Path $WinAppPath) + ';' + $env:PATH
. $ForegroundGuardScript
if ([PtFg]::GetForegroundWindow() -eq [IntPtr]::Zero) { throw 'No input desktop is attached.' }
Add-Type -AssemblyName UIAutomationClient
New-Item -ItemType Directory -Path $ArtifactsDirectory | Out-Null
$originalForeground = [PtFg]::GetForegroundWindow()
$fixture = Join-Path $ArtifactsDirectory 'Wait-ConsoleInput.ps1'
$readyPath = Join-Path $ArtifactsDirectory 'console-ready.json'
$app = $null
$console = $null
$ready = $null
$failure = $null
$providerProcessId = 0
$windowOwner = [uint32]0
$passed = $false
$diagnostic = $null
@'
#requires -Version 7.0
param([string]$ReadyPath)
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class TypeThatCaptureConsole { [DllImport("kernel32.dll")] public static extern IntPtr GetConsoleWindow(); [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd); }'
[Console]::Title = 'TypeThat console capture regression'
[Console]::WriteLine('Disposable console fixture. No entered text will be executed.')
[pscustomobject]@{
    ProcessId = $PID
    Window = [TypeThatCaptureConsole]::GetConsoleWindow().ToInt64()
    Visible = [TypeThatCaptureConsole]::IsWindowVisible([TypeThatCaptureConsole]::GetConsoleWindow())
    InputRedirected = [Console]::IsInputRedirected
} | ConvertTo-Json | Set-Content -LiteralPath $ReadyPath
[void][Console]::ReadLine()
'@ | Set-Content -LiteralPath $fixture -Encoding utf8
function Invoke-ConsoleTestUi {
    $output = & $WinAppPath ui @args 2>&1
    $code = $LASTEXITCODE
    Add-Content -LiteralPath (Join-Path $ArtifactsDirectory 'steps.log') -Value (($args -join ' ') + "`n" + ($output -join "`n"))
    if ($code -ne 0) { throw ($output -join ' ') }
    return ($output -join "`n")
}
try {
    $app = Start-Process -FilePath (Join-Path $RuntimeDirectory 'PowerToys.TypeThat.exe') -WorkingDirectory $RuntimeDirectory -WindowStyle Minimized -PassThru `
        -ArgumentList @('--minimized','--data-directory',('"' + (Join-Path $ArtifactsDirectory 'data') + '"'))
    $event = $null
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    while (![Threading.EventWaitHandle]::TryOpenExisting('Local\PowerToys.TypeThat.App.ShowPicker',[ref]$event)) {
        $app.Refresh()
        if ($app.HasExited -or [DateTime]::UtcNow -gt $deadline) { throw 'TypeThat did not initialize.' }
        Start-Sleep -Milliseconds 100
    }
    $event.Dispose()
    $arguments = '"' + (Join-Path $PSHOME 'pwsh.exe') + '" -NoLogo -NoProfile -File "' + $fixture + '" -ReadyPath "' + $readyPath + '"'
    $console = Start-Process -FilePath (Join-Path $env:WINDIR 'System32\conhost.exe') -ArgumentList $arguments -WindowStyle Minimized -PassThru
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    while (!(Test-Path -LiteralPath $readyPath) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 100 }
    if (!(Test-Path -LiteralPath $readyPath)) { throw 'The console fixture did not initialize.' }
    $ready = Get-Content -LiteralPath $readyPath -Raw | ConvertFrom-Json
    if (!$ready.Visible -or $ready.InputRedirected) { throw 'The fixture is not a visible native console with real input.' }
    $window = [IntPtr][long]$ready.Window
    [void][PtFg]::GetWindowThreadProcessId($window,[ref]$windowOwner)
    if ($windowOwner -ne $ready.ProcessId) { throw 'The console window is not owned by the fixture shell.' }
    Assert-PtForegroundOrAbort -AppId "$windowOwner"
    Invoke-ConsoleTestUi focus 'Text Area' -w $window | Out-Null
    if ([PtFg]::GetForegroundWindow() -ne $window) { throw 'The exact owned console is not foreground. No keys were sent.' }
    $deadline = [DateTime]::UtcNow.AddSeconds(5)
    do {
        if ([PtFg]::GetForegroundWindow() -ne $window) { throw 'The console lost foreground while its input was initializing.' }
        $focused = [System.Windows.Automation.AutomationElement]::FromHandle($window).FindFirst(
            [System.Windows.Automation.TreeScope]::Subtree,
            [System.Windows.Automation.AndCondition]::new(
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::HasKeyboardFocusProperty,$true),
                [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Document)))
        $focusedDocument = $null -ne $focused
        if ($focusedDocument) { break }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    if (!$focusedDocument) { throw 'The console document did not acquire accessibility focus.' }
    $providerProcessId = $focused.Current.ProcessId
    if ($providerProcessId -eq $windowOwner) { throw 'This environment did not provide the cross-process console case required by the regression.' }
    Assert-PtForegroundOrAbort -AppId "$windowOwner"
    Invoke-ConsoleTestUi send-keys ctrl+alt+t -w $window --via send-input | Out-Null
    Invoke-ConsoleTestUi wait-for TypeThatPickerSearch -a $app.Id -t 8000 | Out-Null
    Invoke-ConsoleTestUi screenshot -a $app.Id -o (Join-Path $ArtifactsDirectory 'console-picker.png') | Out-Null
    $passed = $true
}
catch {
    $failure = $_.Exception.Message
    if ($app) {
        $app.Refresh()
        if (!$app.HasExited) {
            try {
                $status = Invoke-ConsoleTestUi inspect TypeThatStatus -a $app.Id --depth 3 --json
                $diagnostic = @([regex]::Matches($status,'"name"\s*:\s*"([^"]*)"') | ForEach-Object {$_.Groups[1].Value}) -join '; '
            }
            catch { $diagnostic = 'Status inspection failed: ' + $_.Exception.Message }
        }
        else { $diagnostic = "App exit code: $($app.ExitCode)" }
    }
}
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
    if ($ready) {
        $child = Get-CimInstance Win32_Process -Filter ("ProcessId=" + $ready.ProcessId)
        if ($child -and $child.CommandLine -and $child.CommandLine.Contains($fixture)) { Stop-Process -Id $child.ProcessId }
    }
    if ($console) {
        $console.Refresh()
        if (!$console.HasExited) { Stop-Process -Id $console.Id }
    }
    [void][PtFg]::SetForegroundWindow($originalForeground)
    [pscustomobject]@{Passed=$passed;WindowOwner=$windowOwner;ProviderProcessId=$providerProcessId;Error=$failure;Diagnostic=$diagnostic} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $ArtifactsDirectory 'results.json')
}
if ($failure) { throw $failure }
