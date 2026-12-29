<#
.SYNOPSIS
  Checks an Android APK (or a folder of .so files) for Android 16 KB page size compatibility.

.DESCRIPTION
  Android 15+ devices can run with 16 KB memory pages, and Google Play requires 16 KB support for apps
  that target Android 15 or higher. For the 64-bit ABIs (arm64-v8a, x86_64) every native library must:
    1. have ELF LOAD segments aligned to at least 16384 bytes (0x4000), and
    2. if it is stored uncompressed in the APK, start at a file offset that is a multiple of 16384.
  The script reads both from the APK itself, so it checks what is really shipped, including libraries
  that come from NuGet packages. 32-bit ABIs are ignored because they always use 4 KB pages.

.PARAMETER Path
  An .apk file, or a folder that is searched recursively for .so files (ELF check only).

.EXAMPLE
  .\scripts\check-android-16kb.ps1 v2\RecipeRecorder.Maui\bin\Release\net9.0-android\com.companyname.reciperecorder.maui-Signed.apk
#>
param(
    [Parameter(Mandatory = $true)][string]$Path
)

$ErrorActionPreference = 'Stop'
$required = 16384

function Get-ElfLoadAlignment([byte[]]$b) {
    if ($b.Length -lt 64 -or $b[0] -ne 0x7F -or $b[1] -ne 0x45 -or $b[2] -ne 0x4C -or $b[3] -ne 0x46) { return $null }
    if ($b[4] -ne 2) { return $null }                       # 32-bit ELF
    $phoff = [BitConverter]::ToUInt64($b, 0x20)
    $phentsize = [BitConverter]::ToUInt16($b, 0x36)
    $phnum = [BitConverter]::ToUInt16($b, 0x38)
    if ($phoff -gt [uint64]$b.Length) { return $null }
    $min = $null
    for ($i = 0; $i -lt $phnum; $i++) {
        $o = [int]$phoff + $i * $phentsize
        if ($o + 56 -gt $b.Length) { break }
        if ([BitConverter]::ToUInt32($b, $o) -eq 1) {          # PT_LOAD
            $a = [BitConverter]::ToUInt64($b, $o + 48)
            if ($null -eq $min -or $a -lt $min) { $min = $a }
        }
    }
    return $min
}

$results = @()

if ((Get-Item $Path).PSIsContainer) {
    foreach ($f in Get-ChildItem $Path -Recurse -File -Filter *.so) {
        $a = Get-ElfLoadAlignment ([IO.File]::ReadAllBytes($f.FullName))
        if ($null -eq $a) { continue }
        $results += [pscustomobject]@{ Library = $f.FullName.Substring((Resolve-Path $Path).Path.Length); ElfAlign = $a; ZipOffsetOk = $null; Ok = ($a -ge $required) }
    }
}
else {
    Add-Type -AssemblyName System.IO.Compression
    $bytes = [IO.File]::ReadAllBytes((Resolve-Path $Path).Path)
    $ms = New-Object IO.MemoryStream (, $bytes)
    $zip = New-Object IO.Compression.ZipArchive($ms, [IO.Compression.ZipArchiveMode]::Read)

    # Local file header offsets are not exposed by ZipArchive, so read the central directory.
    $eocd = -1
    for ($i = $bytes.Length - 22; $i -ge [Math]::Max(0, $bytes.Length - 65557); $i--) {
        if ($bytes[$i] -eq 0x50 -and $bytes[$i + 1] -eq 0x4B -and $bytes[$i + 2] -eq 5 -and $bytes[$i + 3] -eq 6) { $eocd = $i; break }
    }
    if ($eocd -lt 0) { throw 'Not a valid zip/apk file.' }
    $count = [BitConverter]::ToUInt16($bytes, $eocd + 10)
    $pos = [int][BitConverter]::ToUInt32($bytes, $eocd + 16)
    $headers = @{}
    for ($n = 0; $n -lt $count; $n++) {
        $method = [BitConverter]::ToUInt16($bytes, $pos + 10)
        $nameLen = [BitConverter]::ToUInt16($bytes, $pos + 28)
        $extraLen = [BitConverter]::ToUInt16($bytes, $pos + 30)
        $commentLen = [BitConverter]::ToUInt16($bytes, $pos + 32)
        $localOffset = [BitConverter]::ToUInt32($bytes, $pos + 42)
        $name = [Text.Encoding]::UTF8.GetString($bytes, $pos + 46, $nameLen)
        $headers[$name] = @{ Method = $method; LocalOffset = $localOffset }
        $pos += 46 + $nameLen + $extraLen + $commentLen
    }

    foreach ($entry in $zip.Entries | Where-Object { $_.FullName -match '^lib/(arm64-v8a|x86_64)/.*\.so$' }) {
        $buf = New-Object IO.MemoryStream
        $s = $entry.Open(); $s.CopyTo($buf); $s.Dispose()
        $elf = Get-ElfLoadAlignment $buf.ToArray()

        $h = $headers[$entry.FullName]
        $zipOk = $true
        if ($h.Method -eq 0) {
            $lo = [int]$h.LocalOffset
            $dataOffset = $lo + 30 + [BitConverter]::ToUInt16($bytes, $lo + 26) + [BitConverter]::ToUInt16($bytes, $lo + 28)
            $zipOk = ($dataOffset % $required) -eq 0
        }
        $results += [pscustomobject]@{
            Library     = $entry.FullName
            ElfAlign    = $elf
            ZipOffsetOk = if ($h.Method -eq 0) { $zipOk } else { 'compressed' }
            Ok          = ($null -ne $elf) -and ($elf -ge $required) -and $zipOk
        }
    }
}

$results | Sort-Object Library | Format-Table -AutoSize
$bad = @($results | Where-Object { -not $_.Ok })
if ($bad.Count -gt 0) {
    Write-Host "$($bad.Count) of $($results.Count) 64-bit libraries are NOT 16 KB compatible." -ForegroundColor Red
    exit 1
}
Write-Host "All $($results.Count) 64-bit native libraries are 16 KB compatible." -ForegroundColor Green
