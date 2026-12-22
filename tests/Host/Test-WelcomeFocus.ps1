# Copyright (c) Microsoft Corporation
# The Microsoft Corporation licenses this file to you under the MIT license.
# See the LICENSE file in the project root for more information.

# On an isolated desktop, pass the process ID of an untouched first-run window.
# Read focus only: activating the window or setting focus here would mask a regression.
param([Parameter(Mandatory)][int] $ProcessId)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$element = [Windows.Automation.AutomationElement]
$scope = [Windows.Automation.TreeScope]
$process = Get-Process -Id $ProcessId
if ($process.ProcessName -ne 'TypeThat') { throw 'Expected a TypeThat process.' }
$window = $element::FromHandle($process.MainWindowHandle)
$condition = [Windows.Automation.PropertyCondition]::new($element::AutomationIdProperty, 'TypeThatCopyFolder')
$copy = $window.FindFirst($scope::Descendants, $condition)
if (!$copy -or !$copy.Current.IsEnabled -or !$copy.Current.IsKeyboardFocusable -or $copy.Current.IsOffscreen) {
    throw 'Copy from folder is not ready.'
}

foreach ($sample in 1, 2) {
    Start-Sleep -Milliseconds 1000
    $focused = $element::FocusedElement
    if (!$focused -or $focused.Current.ProcessId -ne $ProcessId) {
        throw 'Inconclusive: TypeThat does not have keyboard focus.'
    }

    while ($focused -and ![Windows.Automation.Automation]::Compare($focused, $copy) -and
        ![Windows.Automation.Automation]::Compare($focused, $window)) {
        $focused = [Windows.Automation.TreeWalker]::RawViewWalker.GetParent($focused)
    }

    if (!$focused -or ![Windows.Automation.Automation]::Compare($focused, $copy)) {
        throw "Sample ${sample}: keyboard focus is outside Copy from folder."
    }
}
Write-Output 'PASS: Copy from folder retained initial keyboard focus.'
