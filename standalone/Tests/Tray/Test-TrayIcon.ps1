# Copyright (c) Microsoft Corporation
# The Microsoft Corporation licenses this file to you under the MIT license.
# See the LICENSE file in the project root for more information.

# Run against an unpackaged build or publish folder without starting the app.
param([Parameter(Mandatory)][string] $AppDirectory)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$path = (Resolve-Path -LiteralPath (Join-Path $AppDirectory 'Assets\TypeThatTray.ico')).Path
$bytes = [IO.File]::ReadAllBytes($path)
$frames = for ($i = 0; $i -lt [BitConverter]::ToUInt16($bytes, 4); $i++) {
    $offset = 6 + 16 * $i
    if ($bytes[$offset] -eq $bytes[$offset + 1]) { [int]$bytes[$offset] }
}

foreach ($size in 16, 20, 24, 28, 32, 36, 40, 48, 64) {
    if ($size -notin $frames) { throw "No native ${size}px tray frame." }
    $icon = [Drawing.Icon]::new($path, $size, $size)
    try {
        $bitmap = $icon.ToBitmap()
        try {
            # Both the T and the thin caret must survive at small scales as separate solid strokes.
            $row = -join (0..($size - 1) | ForEach-Object {
                $pixel = $bitmap.GetPixel($_, $size / 2)
                if ($pixel.A -eq 0) { ' ' }
                elseif ($pixel.A -eq 255 -and $pixel.R -ge 245) { 'W' }
                elseif ($pixel.A -eq 255 -and $pixel.B -gt $pixel.R + 100) { 'B' }
                else { '.' }
            })
            if ($row -cnotmatch '^ +\.?B+W+B+W+B+\.? +$') {
                throw "Lost contrast, transparency or separation at ${size}px: [$row]"
            }
        }
        finally { $bitmap.Dispose() }
    }
    finally { $icon.Dispose() }
}
