#Requires -Version 7.2
# Copyright (c) 2026 Lior Kamrat
# Licensed under the MIT license. See LICENSE in the project root.

function Assert-ReleaseEnvironment {
    if ($env:GITHUB_ACTIONS -ne 'true' -or $env:GITHUB_EVENT_NAME -cne 'workflow_dispatch' -or
        $env:GITHUB_REF -cne 'refs/heads/main' -or $env:GITHUB_REPOSITORY -ne 'likamrat/TypeThat') {
        throw 'Use the manual TypeThat signing workflow on main.'
    }
    if ($env:AZURE_SIGNING_ENDPOINT -notmatch '^https://[a-z0-9-]+\.codesigning\.azure\.net/?\z' -or
        [string]::IsNullOrWhiteSpace($env:AZURE_SIGNING_ACCOUNT) -or
        [string]::IsNullOrWhiteSpace($env:AZURE_CERTIFICATE_PROFILE)) {
        throw 'Check the signing endpoint, account and certificate profile in the release environment.'
    }
}

function Get-ReleaseBinaries([string] $Publish, [string] $Stage) {
    foreach ($name in 'TypeThat.exe', 'TypeThat.dll', 'TypeThat.Core.dll', 'TypeThat.Data.dll', 'TypeThat.Windows.dll') {
        Join-Path $Publish $name
    }
    Join-Path $Stage 'TypeThatSetup.dll'
    Join-Path $Stage 'StartupCleanup.dll'
}

function Assert-ReleaseSignature($Signature) {
    if ($Signature.Status -ne 'Valid' -or $Signature.SignatureType -ne 'Authenticode' -or
        !$Signature.TimeStamperCertificate -or
        $Signature.SignerCertificate.GetNameInfo('SimpleName', $false) -cne 'Lior Kamrat') {
        throw "Expected a valid timestamped signature from Lior Kamrat on $($Signature.Path)."
    }
}

function Invoke-ReleaseSigning([string[]] $Path) {
    Assert-ReleaseEnvironment
    foreach ($file in $Path) {
        # ArtifactSigning splits its Files parameter on commas.
        $item = Get-Item -LiteralPath $file -ErrorAction Stop
        if ($item.PSIsContainer -or $item.Attributes -band [IO.FileAttributes]::ReparsePoint -or
            $file.Contains(',') -or ![IO.Path]::IsPathFullyQualified($file)) {
            throw "Invalid release file: $file"
        }
    }

    # Only the Azure CLI session established by azure/login may supply the signing identity.
    Invoke-ArtifactSigning -Endpoint $env:AZURE_SIGNING_ENDPOINT -CodeSigningAccountName $env:AZURE_SIGNING_ACCOUNT `
        -CertificateProfileName $env:AZURE_CERTIFICATE_PROFILE -Files ($Path -join ',') `
        -FileDigest SHA256 -TimestampRfc3161 'http://timestamp.acs.microsoft.com' -TimestampDigest SHA256 `
        -ExcludeEnvironmentCredential -ExcludeWorkloadIdentityCredential -ExcludeManagedIdentityCredential `
        -ExcludeSharedTokenCacheCredential -ExcludeVisualStudioCredential -ExcludeVisualStudioCodeCredential `
        -ExcludeAzurePowerShellCredential -ExcludeAzureDeveloperCliCredential -ExcludeInteractiveBrowserCredential `
        -ErrorAction Stop
    foreach ($file in $Path) {
        Assert-ReleaseSignature (Get-AuthenticodeSignature -LiteralPath $file -ErrorAction Stop)
    }
}

function Write-ReleaseHashes([string[]] $Binaries, [string] $Msi) {
    $lines = foreach ($file in $Binaries + $Msi) {
        $hash = Get-FileHash -LiteralPath $file -Algorithm SHA256
        "$($hash.Hash)  $([IO.Path]::GetFileName($file))"
    }
    $lines | Set-Content -LiteralPath (Join-Path (Split-Path $Msi) 'SHA256SUMS') -Encoding ascii
    $lines[-1] | Set-Content -LiteralPath "$Msi.sha256" -Encoding ascii
}
