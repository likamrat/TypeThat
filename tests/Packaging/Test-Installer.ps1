#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.
<#
.SYNOPSIS
Checks two built MSI databases read-only. Does not install or launch TypeThat.
.DESCRIPTION
By default no desktop is accessed. On an authorized isolated Windows desktop only,
pass -WizardSha256 with the trusted installer hash while the wizard started by
msiexec /i "<absolute MSI path>" (optionally with /norestart) is in the foreground.
For Settings removal (/qb /x {ProductCode}) or direct /x removal, also provide the
original msiexec -ClientProcessId and expected -RemovalPhase (Confirm, Running, Progress or Complete).
Use 64-bit PowerShell.
This checks identity at that instant, not installation success or permission to act.
.EXAMPLE
.\Test-Installer.ps1 -Msi .\TypeThat-1.0.0-win-x64.msi -PreviousMsi .\TypeThat-0.0.1-win-x64.msi
#>
param(
    [Parameter(Mandatory)] [string] $Msi,
    [Parameter(Mandatory)] [string] $PreviousMsi,
    [ValidatePattern('^[a-fA-F0-9]{64}$')] [string] $WizardSha256,
    [ValidateSet('Confirm','Running','Progress','Complete')] [string] $RemovalPhase,
    [ValidateRange(1,2147483647)] [int] $ClientProcessId
)

$ErrorActionPreference = 'Stop'
if (($RemovalPhase -or $ClientProcessId) -and (!$WizardSha256 -or !$RemovalPhase -or !$ClientProcessId)) {
    throw 'Removal identity requires the trusted WizardSha256, original ClientProcessId and expected RemovalPhase.'
}
$installer = New-Object -ComObject WindowsInstaller.Installer
$current = $installer.OpenDatabase((Resolve-Path -LiteralPath $Msi).Path, 0)
$previous = $installer.OpenDatabase((Resolve-Path -LiteralPath $PreviousMsi).Path, 0)

function Read-Table($database, $table, [string[]] $columns) {
    $fields = ($columns | ForEach-Object { '`{0}`' -f $_ }) -join ','
    $view = $database.OpenView("SELECT $fields FROM ``$table``")
    try {
        [void]$view.Execute()
        while ($row = $view.Fetch()) {
            $values = @{}
            for ($i = 0; $i -lt $columns.Count; $i++) {
                $values[$columns[$i]] = $row.StringData($i + 1)
            }
            [pscustomobject]$values
        }
    }
    finally { [void]$view.Close() }
}

function Read-Properties($database) {
    $properties = @{}
    Read-Table $database Property Property,Value | ForEach-Object { $properties[$_.Property] = $_.Value }
    $properties
}

$old = Read-Properties $previous
$new = Read-Properties $current
if ($new.LIMITUI -or $new.OpenTypeThat -or !(Read-Table $current _Tables Name | Where-Object Name -eq MsiEmbeddedUI)) {
    throw 'Interactive setup must use the embedded wizard without opting in to launch.'
}
$wizard = @(Read-Table $current MsiEmbeddedUI FileName,Attributes,MessageFilter | Where-Object { [int]$_.Attributes -band 1 })
$required = 0x08000F03 # InstallEnd, CommonData, Progress, ActionData, ActionStart, Error, FatalExit
if ($wizard.Count -ne 1 -or [int]$wizard[0].Attributes -ne 3 -or $wizard[0].FileName -ne 'TypeThatSetup.dll' -or
    ([int]$wizard[0].MessageFilter -band $required) -ne $required) {
    throw 'The wizard must support Settings removal at basic UI and receive progress, error and product completion records.'
}
if ($new.ProductName -ne 'TypeThat' -or !$old.UpgradeCode -or $old.UpgradeCode -ne $new.UpgradeCode -or
    $old.ProductCode -eq $new.ProductCode -or
    [version]$old.ProductVersion -gt [version]$new.ProductVersion) { throw 'Expected a previous, related TypeThat product.' }
$upgrades = Read-Table $current Upgrade UpgradeCode,VersionMin,VersionMax,Attributes,ActionProperty
$upgrade = $upgrades | Where-Object ActionProperty -eq WIX_UPGRADE_DETECTED
$downgrade = $upgrades | Where-Object ActionProperty -eq WIX_DOWNGRADE_DETECTED
if ($upgrade.UpgradeCode -ne $old.UpgradeCode -or $upgrade.VersionMin -or
    $upgrade.VersionMax -ne $new.ProductVersion -or ([int]$upgrade.Attributes -band 2) -or !([int]$upgrade.Attributes -band 0x200) -or
    $downgrade.VersionMin -ne $new.ProductVersion -or !([int]$downgrade.Attributes -band 2)) {
    throw 'The upgrade must replace the earlier product and only detect newer products.'
}

$sequence = @{}
Read-Table $current InstallExecuteSequence Action,Sequence,Condition | ForEach-Object { $sequence[$_.Action] = $_ }
$last = 0
foreach ($action in 'FindRelatedProducts','LaunchConditions','SetINSTALLFOLDER','FindInstallation','CostInitialize','CostFinalize','ValidateFolder',
                     'SetARPINSTALLLOCATION','SetupUnavailable','RequireClosed','CloseTypeThat','InstallValidate','InstallInitialize',
                     'InstallFiles','RegisterProduct','SetRemoveStartup','RemoveStartup','InstallFinalize','RemoveExistingProducts') {
    $next = [int]$sequence[$action].Sequence
    if ($next -le $last) { throw "Missing or out-of-order installer action: $action" }
    $last = $next
}
$actions = Read-Table $current CustomAction Action,Type,Source,Target
$uninstall = 'Installed AND REMOVE="ALL" AND NOT UPGRADINGPRODUCTCODE'
foreach ($name in 'CloseTypeThat','CancelSetup','RequireClosed','FindInstallation','ValidateFolder') {
    $action = $actions | Where-Object Action -eq $name
    if ([int]$action.Type -ne 1 -or $action.Target -ne $name) { throw "$name must be a synchronous, checked DLL action." }
}
$ui = @{}
Read-Table $current InstallUISequence Action,Sequence,Condition | ForEach-Object { $ui[$_.Action] = $_ }
$last = 0
foreach ($name in 'FindRelatedProducts','LaunchConditions','SetINSTALLFOLDER','FindInstallation','CostInitialize','CostFinalize','SetupUnavailable','ExecuteAction') {
    if ([int]$ui[$name].Sequence -le $last) { throw "Missing or out-of-order setup step: $name" }
    $last = [int]$ui[$name].Sequence
}
if ($ui.FindInstallation.Condition -ne 'Installed OR WIX_UPGRADE_DETECTED' -or
    $sequence.FindInstallation.Condition -ne $ui.FindInstallation.Condition -or
    $sequence.ValidateFolder.Condition -ne 'NOT Installed AND NOT WIX_UPGRADE_DETECTED' -or
    $sequence.RequireClosed.Condition -ne '&Application=3 AND NOT UPGRADINGPRODUCTCODE' -or
    $ui.SetupUnavailable.Condition -ne 'UILevel = 5 AND NOT REMOVE AND NOT REINSTALL' -or
    $sequence.CancelSetup.Condition -ne 'TTCANCELLED = 1' -or
    [int]$sequence.CancelSetup.Sequence -le 0 -or [int]$sequence.CancelSetup.Sequence -ge [int]$sequence.FindRelatedProducts.Sequence -or
    $sequence.OpenApp -or $ui.OpenApp -or $ui.RequestSetupExit -or $sequence.RequestSetupExit) {
    throw 'The embedded window owns explicit launch and exit decisions. Cancel must stop before installation.'
}
$closing = 'Installed AND &Application=2 AND NOT UPGRADINGPRODUCTCODE'
if ($sequence.CloseTypeThat.Condition -ne $closing -or $new.TTUNINSTALLUI -or
    'TTUNINSTALLUI' -notin ($new.SecureCustomProperties -split ';') -or
    ($actions | Where-Object Action -eq SetupUnavailable).Type -ne '19' -or
    $sequence.SetupUnavailable.Condition -ne "$closing AND NOT REINSTALL AND NOT TTUNINSTALLUI AND (UILevel = 5 OR (UILevel = 3 AND NOT MsiUIProgressOnly AND NOT MsiUIHideCancel))" -or
    $sequence.OfferDataRemoval -or $ui.OfferDataRemoval -or ($actions | Where-Object Target -eq OfferDataRemoval)) {
    throw 'Confirm interactive removal before closing TypeThat. Never ask about data after uninstall.'
}
$cleanup = $actions | Where-Object Action -eq RemoveStartup
# In-script commit action, without the NoImpersonate flag.
if (([int]$cleanup.Type -band 0xE00) -ne 0x600 -or
    ($actions | Where-Object Action -eq SetRemoveStartup).Target -ne '"[INSTALLFOLDER]TypeThat.exe" --background' -or
    $sequence.RemoveStartup.Condition -ne $uninstall) {
    throw 'Startup cleanup must run as the user only on committed removal, not on upgrade.'
}
$conditions = (Read-Table $current LaunchCondition Condition).Condition
if ($conditions -notcontains 'NOT WIX_DOWNGRADE_DETECTED' -or $conditions -notcontains 'NOT ALLUSERS' -or
    $conditions -notcontains 'NOT RollbackDisabled AND DISABLEROLLBACK <> "1"' -or $new.PROMPTROLLBACKCOST -ne 'F') {
    throw 'Setup must reject downgrades, machine-wide installs and changes without rollback.'
}

$location = $actions | Where-Object Source -eq ARPINSTALLLOCATION
$default = $actions | Where-Object Action -eq SetINSTALLFOLDER
$directories = Read-Table $current Directory Directory,Directory_Parent,DefaultDir
$install = $directories | Where-Object Directory -eq INSTALLFOLDER
if ($location.Target -ne '[INSTALLFOLDER]' -or $install.Directory_Parent -ne 'LocalAppDataFolder' -or
    $install.DefaultDir -ne 'TypeThat' -or [int]$default.Type -ne 51 -or $default.Source -ne 'INSTALLFOLDER' -or
    $default.Target -ne '[LocalAppDataFolder]Programs\TypeThat\' -or
    $ui.SetINSTALLFOLDER.Condition -ne 'NOT INSTALLFOLDER AND NOT Installed AND NOT WIX_UPGRADE_DETECTED' -or
    $sequence.SetINSTALLFOLDER.Condition -ne $ui.SetINSTALLFOLDER.Condition) {
    throw 'Default to LocalAppData\Programs\TypeThat only for a fresh install without an explicit destination.'
}

$shortcut = Read-Table $current Shortcut Directory_,Target,Icon_,Arguments,WkDir
if ($new.ALLUSERS -or $new.ARPNOREMOVE -or $new.ARPNOREPAIR -or $new.ARPSYSTEMCOMPONENT -or
    $new.ARPNOMODIFY -ne '1' -or $shortcut.Directory_ -ne 'ProgramMenuFolder' -or
    $shortcut.Target -ne '[INSTALLFOLDER]TypeThat.exe' -or $shortcut.Arguments -or $shortcut.WkDir -ne 'INSTALLFOLDER' -or
    $shortcut.Icon_ -ne $new.ARPPRODUCTICON -or !(Read-Table $current Icon Name | Where-Object Name -eq $shortcut.Icon_)) {
    throw 'Check native repair/removal, the Start handoff and the Installed apps icon.'
}
$removals = Read-Table $current RemoveFile FileName,DirProperty,InstallMode
$parents = @{}
foreach ($dir in $directories) { $parents[$dir.Directory] = $dir.Directory_Parent }
foreach ($removal in $removals) {
    $folder = $removal.DirProperty
    $seen = @{}
    while ($folder -and $folder -ne 'INSTALLFOLDER') {
        if ($seen[$folder]) { throw 'Invalid cycle in installer directories.' }
        $seen[$folder] = $true
        $folder = $parents[$folder]
    }
    if (!$folder) { throw 'Setup must never remove the chosen parent folder or an unrelated directory.' }
}
if ((Read-Table $current Registry Root,Key | Where-Object { $_.Root -ne 1 -or $_.Key -ne 'Software\TypeThat\Installer' }) -or
    !($removals | Where-Object { $_.DirProperty -eq 'INSTALLFOLDER' -and $_.InstallMode -eq '2' })) {
    throw 'Setup must own only per-user installer markers and remove its own empty folder.'
}
$files = Read-Table $current File FileName,Version,Language,Component_
$components = Read-Table $current Component Component,Directory_,ComponentId
# Windows keeps every file of a component that both packages share, even one that the new package no longer has.
# Such a file would outlive TypeThat, and setup refuses a folder that isn't empty.
$owner = @{}
foreach ($component in $components) { $owner[$component.ComponentId] = $component }
$previousId = @{}
Read-Table $previous Component Component,ComponentId | ForEach-Object { $previousId[$_.Component] = $_.ComponentId }
$packaged = @{}
foreach ($file in $files) { $packaged["$($file.Component_)\$(($file.FileName -split '\|')[-1])"] = $true }
$named = @($removals | Where-Object FileName)
foreach ($removal in $named) {
    $name = ($removal.FileName -split '\|')[-1]
    if ($removal.InstallMode -ne '1' -or ($files.FileName | Where-Object { ($_ -split '\|')[-1] -like $name })) {
        throw "Setup must not remove a file that it installs: $name"
    }
}
$kept = foreach ($file in Read-Table $previous File FileName,Component_) {
    $component = $owner[$previousId[$file.Component_]]
    $name = ($file.FileName -split '\|')[-1]
    if ($component -and !$packaged["$($component.Component)\$name"] -and
        !($named | Where-Object { $_.DirProperty -eq $component.Directory_ -and $name -like ($_.FileName -split '\|')[-1] })) { $name }
}
if ($kept) { throw "Replacing the previous package would leave files behind: $($kept -join ', ')" }
foreach ($locale in 'gd-GB','mi-NZ','ug-CN','en-US') {
    $folder = $directories | Where-Object { $_.Directory_Parent -eq 'INSTALLFOLDER' -and $_.DefaultDir -eq $locale }
    $owners = $components | Where-Object Directory_ -eq $folder.Directory
    foreach ($name in 'Microsoft.UI.Xaml.dll.mui','Microsoft.UI.Xaml.Phone.dll.mui') {
        $resource = @($files | Where-Object { $_.Component_ -in $owners.Component -and ($_.FileName -split '\|')[-1] -eq $name })
        $language = if ($locale -eq 'en-US') { '1033' } else { '' }
        if ($resource.Count -ne 1 -or !$resource[0].Version -or $resource[0].Language -ne $language) {
            throw "Check the version and language of the packaged resource: $locale\$name"
        }
    }
}
$app = $files | Where-Object FileName -eq 'TypeThat.exe'
if ($app.Version -ne "$($new.ProductVersion).0" -or
    !($files.FileName -match '(^|\|)TypeThatTray\.ico$')) { throw 'Missing tray artwork or incorrect executable version.' }

function Get-SetupHash($database) {
    $view = $database.OpenView('SELECT `Data` FROM `MsiEmbeddedUI` WHERE `Attributes` = 3')
    try {
        [void]$view.Execute()
        $row = $view.Fetch()
        $size = $row.DataSize(1)
        # msiReadStreamBytes returns one character per byte, including embedded zeros.
        $bytes = [Text.Encoding]::Latin1.GetBytes($row.ReadStream(1, $size, 1))
        if (!$size -or $bytes.Length -ne $size) { throw 'Incomplete embedded setup image.' }
        [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
    }
    finally { [void]$view.Close() }
}

function Assert-WizardClient($processes, $owner, $path, $product, $clientId, $serviceId) {
    $package = [regex]::Escape($path)
    if ($clientId) {
        $exe = [regex]::Escape("$env:WINDIR\System32\msiexec.exe")
        $code = [regex]::Escape($product)
        $command = '^(?:"{0}"|{0})\s+(?:/qb\s+/x\s+{1}|/x\s+(?:{1}|"{2}"))\s*$' -f $exe,$code,$package
    }
    else {
        $command = '^(?:"[^"]+"|\S+)\s+/i\s+"{0}"(?:\s+/norestart)?\s*$' -f $package
    }
    $client = @($processes | Where-Object CommandLine -Match $command)
    $hostProcess = @($processes | Where-Object ProcessId -eq $owner)
    if ($client.Count -ne 1 -or ($clientId -and $client[0].ProcessId -ne $clientId) -or $hostProcess.Count -ne 1 -or
        !$client[0].CreationDate -or !$hostProcess[0].CreationDate -or $hostProcess[0].CreationDate -lt $client[0].CreationDate -or
        ($processes | Where-Object {
            # CIM can omit the image path for the separate Windows Installer UI host.
            $image = $_.ExecutablePath
            if (!$image) { $image = [TypeThatSetupWindow]::ProcessImage($_.ProcessId) }
            $image -ne "$env:WINDIR\System32\msiexec.exe"
        })) {
        throw 'Unverified wizard: expected one setup client and its host in this session.'
    }

    # A removal custom action can keep a second, windowless msiserver child alive through completion.
    $extra = @($processes | Where-Object { $_.ProcessId -notin $owner,$client[0].ProcessId })
    if ($extra.Count -and (!$clientId -or !$serviceId -or $owner -eq $clientId -or $extra.Count -ne 1 -or
        $hostProcess[0].ParentProcessId -ne $serviceId -or $extra[0].ParentProcessId -ne $serviceId -or
        !$extra[0].CreationDate -or $extra[0].CreationDate -le $hostProcess[0].CreationDate -or $extra[0].CommandLine -or
        (Get-Process -Id $extra[0].ProcessId -ErrorAction Stop).MainWindowHandle -ne [IntPtr]::Zero)) {
        throw 'Unverified wizard: unexpected additional installer process.'
    }
}

function Assert-RemovalPhase($phase, $title, $primary, $cancel, $keep, $delete) {
    $expected = switch ($phase) {
        Confirm  { 'Uninstall TypeThat?', '&Uninstall', 'Cancel', '&Keep data', '&Delete data' }
        Running  { 'TypeThat is running', 'Check &again', 'Cancel', '', '' }
        Progress { 'Uninstalling TypeThat', '', 'Cancel', '', '' }
        Complete { 'TypeThat was uninstalled', '&Finish', '', '', '' }
    }
    if ($title -cne $expected[0] -or $primary -cne $expected[1] -or $cancel -cne $expected[2] -or
        $keep -cne $expected[3] -or $delete -cne $expected[4]) {
        throw 'Unexpected uninstall page or controls.'
    }
}

$result = [pscustomobject]@{
    PreviousVersion = $old.ProductVersion
    PreviousProductCode = $old.ProductCode
    PreviousSha256 = (Get-FileHash -LiteralPath $PreviousMsi).Hash
    Version = $new.ProductVersion
    ProductCode = $new.ProductCode
    UpgradeCode = $new.UpgradeCode
    FileCount = $files.Count
    Sha256 = (Get-FileHash -LiteralPath $Msi).Hash
}
if ($PSBoundParameters.ContainsKey('WizardSha256')) {
    if (![Environment]::Is64BitProcess -or $result.Sha256 -ne $WizardSha256) { throw 'Expected 64-bit PowerShell and the approved installer.' }
    $setupHash = Get-SetupHash $current

    # SetupWindow.cpp passes the DLL instance to both the dialog and its controls.
    # Resolve that mapping on the window owner, not the client or a list of loaded modules.
    if (!('TypeThatSetupWindow' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

public static class TypeThatSetupWindow {
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr w, out int pid);
    [DllImport("user32")] static extern IntPtr GetDlgItem(IntPtr w, int id);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32", CharSet=CharSet.Unicode)] static extern IntPtr SendMessageTimeoutW(
        IntPtr w, uint msg, IntPtr wp, StringBuilder text, uint flags, uint timeout, out UIntPtr result);
    [DllImport("user32")] static extern IntPtr GetWindowLongPtrW(IntPtr w, int index);
    [DllImport("kernel32")] static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32", CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(
        SafeProcessHandle process, uint flags, StringBuilder path, ref int size);
    [DllImport("kernel32", CharSet=CharSet.Unicode)] static extern uint K32GetMappedFileNameW(
        SafeProcessHandle process, IntPtr address, StringBuilder path, int size);
    [DllImport("kernel32", CharSet=CharSet.Unicode)] static extern uint QueryDosDeviceW(
        string drive, StringBuilder device, int size);

    public static string ProcessImage(int pid) {
        using var process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        var path = new StringBuilder(32768);
        int size = path.Capacity;
        if (process.IsInvalid || !QueryFullProcessImageNameW(process, 0, path, ref size))
            throw new InvalidOperationException();
        return path.ToString();
    }
    public static int Owner(IntPtr window) {
        GetWindowThreadProcessId(window, out int pid);
        return pid;
    }
    public static string Caption(IntPtr window, int id) {
        var control = GetDlgItem(window, id);
        if (control == IntPtr.Zero || Owner(control) != Owner(window)) throw new InvalidOperationException();
        if (!IsWindowVisible(control)) return "";
        var text = new StringBuilder(128);
        if (SendMessageTimeoutW(control, 0x000D, (IntPtr)text.Capacity, text, 2, 1000, out var length) == IntPtr.Zero ||
            length == UIntPtr.Zero) throw new InvalidOperationException();
        return text.ToString();
    }
    public static bool RadioChecked(IntPtr window, int id) {
        var control = GetDlgItem(window, id);
        // BS_AUTORADIOBUTTON, BM_GETCHECK. A missing or unresponsive control is not an unchecked one.
        if (!IsWindowVisible(control) || Owner(control) != Owner(window) ||
            (GetWindowLongPtrW(control, -16).ToInt64() & 15) != 9 ||
            SendMessageTimeoutW(control, 0x00F0, IntPtr.Zero, null, 2, 1000, out var state) == IntPtr.Zero ||
            state.ToUInt64() > 1) throw new InvalidOperationException();
        return state.ToUInt64() == 1;
    }
    public static IntPtr Instance(IntPtr window) {
        var title = GetDlgItem(window, 100);
        var instance = GetWindowLongPtrW(window, -6); // GWLP_HINSTANCE
        if (title == IntPtr.Zero || Owner(title) != Owner(window) || GetWindowLongPtrW(title, -6) != instance)
            return IntPtr.Zero;
        return instance;
    }
    public static string Image(int pid, IntPtr instance) {
        using var process = OpenProcess(0x0400, false, pid); // PROCESS_QUERY_INFORMATION
        var path = new StringBuilder(32768);
        uint length = K32GetMappedFileNameW(process, instance, path, path.Capacity);
        var drive = Path.GetPathRoot(Environment.SystemDirectory).Substring(0, 2);
        var device = new StringBuilder(1024);
        if (length == 0 || length >= path.Capacity || QueryDosDeviceW(drive, device, device.Capacity) == 0 ||
            !path.ToString().StartsWith(device.ToString() + "\\", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException();
        return drive + path.ToString().Substring(device.Length);
    }
}
'@
    }
    try {
        $step = 'matching the running package, user and foreground owner'
        $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
        $window = [TypeThatSetupWindow]::GetForegroundWindow()
        $owner = [TypeThatSetupWindow]::Owner($window)
        if (!$session -or !$owner) { throw 'No foreground owner.' }
        $filter = "Name='msiexec.exe' AND SessionId=$session"
        $processes = @(Get-CimInstance Win32_Process -Filter $filter)
        $serviceId = if ($RemovalPhase -in 'Progress','Complete' -and $processes.Count -eq 3) {
            (Get-CimInstance Win32_Service -Filter "Name='msiserver' AND State='Running'").ProcessId
        }
        Assert-WizardClient $processes $owner (Resolve-Path -LiteralPath $Msi).Path $new.ProductCode $ClientProcessId $serviceId
        foreach ($process in $processes) {
            $user = Invoke-CimMethod -InputObject $process -MethodName GetOwnerSid
            if ($user.Sid -ne [Security.Principal.WindowsIdentity]::GetCurrent().User.Value) { throw 'Different user.' }
        }
        $step = 'matching the dialog and its mapped setup image'
        $instance = [TypeThatSetupWindow]::Instance($window)
        if ($instance -eq [IntPtr]::Zero -or (Get-FileHash -LiteralPath ([TypeThatSetupWindow]::Image($owner, $instance))).Hash -ne $setupHash) {
            throw 'Unmatched setup image.'
        }
        if ($RemovalPhase) {
            $step = "checking the $RemovalPhase uninstall controls"
            # Title, IDOK, IDCANCEL, KeepData and DeleteData in Setup.h.
            Assert-RemovalPhase $RemovalPhase ([TypeThatSetupWindow]::Caption($window, 100)) `
                ([TypeThatSetupWindow]::Caption($window, 1)) ([TypeThatSetupWindow]::Caption($window, 2)) `
                ([TypeThatSetupWindow]::Caption($window, 114)) ([TypeThatSetupWindow]::Caption($window, 115))
            if ($RemovalPhase -eq 'Confirm') {
                $keep = [TypeThatSetupWindow]::RadioChecked($window, 114)
                $delete = [TypeThatSetupWindow]::RadioChecked($window, 115)
                if ($keep -eq $delete) { throw 'Expected exactly one data choice.' }
                $result | Add-Member -NotePropertyName DataChoice -NotePropertyValue ($keep ? 'Keep data' : 'Delete data')
            }
        }
        $step = 'rechecking the same processes and foreground wizard'
        if ((Compare-Object $processes @(Get-CimInstance Win32_Process -Filter $filter) -Property ProcessId,CreationDate) -or
            [TypeThatSetupWindow]::Owner($window) -ne $owner -or [TypeThatSetupWindow]::Instance($window) -ne $instance -or
            [TypeThatSetupWindow]::GetForegroundWindow() -ne $window) { throw 'Setup changed.' }
    }
    catch { throw "Wizard identity unverified while $step." }
    $result | Add-Member -NotePropertyName WizardIdentityVerified -NotePropertyValue $true
}
$result
