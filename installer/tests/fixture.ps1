#requires -Version 5.1
<#
    Shared helpers for the installer tests. Dot-source this file:

        . (Join-Path $PSScriptRoot 'fixture.ps1')

    Everything here is synthetic: the fake expressvpn-client.exe, RCC and JSON
    fixtures contain no real ExpressVPN bytes and no proprietary data. Tests
    only ever write inside temporary directories.
#>

$script:TestsRoot = $PSScriptRoot
$script:InstallerRoot = Split-Path -Parent $PSScriptRoot
$script:RepoRoot = Split-Path -Parent $script:InstallerRoot

function Write-Utf8NoBom {
    param([Parameter(Mandatory = $true)][string]$Path, [Parameter(Mandatory = $true)][string]$Text)
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

function Read-Utf8Text {
    param([Parameter(Mandatory = $true)][string]$Path)
    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

function Read-JsonFile {
    param([Parameter(Mandatory = $true)][string]$Path)
    return (ConvertFrom-Json -InputObject (Read-Utf8Text -Path $Path))
}

function Get-Sha256Hex {
    param([Parameter(Mandatory = $true)][string]$Path)
    return (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant()
}

function Get-BytesSha256Hex {
    param([Parameter(Mandatory = $true)][byte[]]$Bytes)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $hash = $sha.ComputeHash($Bytes)
        return (($hash | ForEach-Object { $_.ToString('x2') }) -join '')
    }
    finally { $sha.Dispose() }
}

function Find-BytePattern {
    param([Parameter(Mandatory = $true)][byte[]]$Data, [Parameter(Mandatory = $true)][byte[]]$Pattern, [int]$Start = 0)
    if ($Pattern.Length -eq 0 -or $Data.Length -lt $Pattern.Length) { return -1 }
    $limit = $Data.Length - $Pattern.Length
    for ($i = [Math]::Max(0, $Start); $i -le $limit; $i++) {
        if ($Data[$i] -ne $Pattern[0]) { continue }
        $ok = $true
        for ($j = 1; $j -lt $Pattern.Length; $j++) {
            if ($Data[$i + $j] -ne $Pattern[$j]) { $ok = $false; break }
        }
        if ($ok) { return $i }
    }
    return -1
}

function Get-PatternCount {
    param([Parameter(Mandatory = $true)][byte[]]$Data, [Parameter(Mandatory = $true)][byte[]]$Pattern)
    $count = 0
    $index = 0
    while (($index = Find-BytePattern -Data $Data -Pattern $Pattern -Start $index) -ge 0) {
        $count++
        $index++
    }
    return $count
}

function ConvertTo-QuotedArgument {
    param([string]$Argument)
    if ($null -eq $Argument) { $Argument = '' }
    if ($Argument.Length -gt 0 -and $Argument -notmatch '[\s"]') { return $Argument }
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('"')
    $backslashes = 0
    foreach ($ch in $Argument.ToCharArray()) {
        if ($ch -eq [char]'\') { $backslashes++ }
        elseif ($ch -eq [char]'"') {
            [void]$sb.Append([char]'\', $backslashes * 2 + 1)
            [void]$sb.Append('"')
            $backslashes = 0
        }
        else {
            if ($backslashes -gt 0) { [void]$sb.Append([char]'\', $backslashes); $backslashes = 0 }
            [void]$sb.Append($ch)
        }
    }
    if ($backslashes -gt 0) { [void]$sb.Append([char]'\', $backslashes * 2) }
    [void]$sb.Append('"')
    return $sb.ToString()
}

<#
    Run the installer CLI with redirected UTF-8 output. When -ResultFile is given the
    JSON written by --result-file is parsed into .Result (or $null if missing).
#>
function Invoke-InstallerCli {
    param(
        [Parameter(Mandatory = $true)][string]$Exe,
        [Parameter(Mandatory = $true)][string[]]$Arguments,
        [string]$ResultFile = '',
        [int]$TimeoutMs = 240000
    )
    if ($ResultFile -and (Test-Path -LiteralPath $ResultFile)) { Remove-Item -LiteralPath $ResultFile -Force }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $Exe
    $psi.Arguments = (($Arguments | ForEach-Object { ConvertTo-QuotedArgument -Argument $_ }) -join ' ')
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
    $psi.WorkingDirectory = (Get-Location).Path
    $p = New-Object System.Diagnostics.Process
    $p.StartInfo = $psi
    [void]$p.Start()
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $errTask = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($TimeoutMs)) {
        try { $p.Kill() } catch { }
        throw "安装器 CLI 执行超时（$TimeoutMs ms）：$($psi.Arguments)"
    }
    $p.WaitForExit()
    $output = [pscustomobject]@{
        ExitCode = $p.ExitCode
        StdOut   = $outTask.Result
        StdErr   = $errTask.Result
        Result   = $null
    }
    $p.Dispose()
    if ($ResultFile -and (Test-Path -LiteralPath $ResultFile)) {
        try { $output.Result = Read-JsonFile -Path $ResultFile } catch { }
    }
    return $output
}

function Get-InstallerCliExe {
    $dist = Join-Path $script:InstallerRoot 'dist'
    if (-not (Test-Path -LiteralPath $dist)) {
        throw "找不到 $dist。请先运行：powershell -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $script:InstallerRoot 'build.ps1')`""
    }
    $exe = Get-ChildItem -LiteralPath $dist -Filter 'ExpressVPN-中文助手-cli-v*.exe' -File | Sort-Object Name -Descending | Select-Object -First 1
    if (-not $exe) {
        throw "找不到 CLI 构建（$dist\ExpressVPN-中文助手-cli-v*.exe）。请先运行 build.ps1。"
    }
    return $exe.FullName
}

function Get-PlaceNameMap {
    $path = Join-Path $script:RepoRoot 'packages\expressvpn-zh\data\place_names_zh.json'
    if (-not (Test-Path -LiteralPath $path)) { throw "找不到中文地名词典：$path" }
    $obj = Read-JsonFile -Path $path
    return $obj.names
}

function Get-ReferenceRccPath {
    $path = Join-Path $script:RepoRoot 'packages\expressvpn-zh\locales\translations.rcc'
    if (-not (Test-Path -LiteralPath $path)) { throw "找不到最小中文语言包：$path" }
    return $path
}

function Test-JsonDeepEqual {
    param($A, $B)
    if ($null -eq $A -and $null -eq $B) { return $true }
    if ($null -eq $A -or $null -eq $B) { return $false }
    $aObj = $A -is [System.Management.Automation.PSCustomObject]
    $bObj = $B -is [System.Management.Automation.PSCustomObject]
    if ($aObj -or $bObj) {
        if (-not ($aObj -and $bObj)) { return $false }
        $pa = @($A.PSObject.Properties)
        $pb = @($B.PSObject.Properties)
        if ($pa.Count -ne $pb.Count) { return $false }
        foreach ($p in $pa) {
            $q = $B.PSObject.Properties[$p.Name]
            if ($null -eq $q) { return $false }
            if (-not (Test-JsonDeepEqual -A $p.Value -B $q.Value)) { return $false }
        }
        return $true
    }
    $aList = $A -is [System.Collections.IList]
    $bList = $B -is [System.Collections.IList]
    if ($aList -or $bList) {
        if (-not ($aList -and $bList)) { return $false }
        if ($A.Count -ne $B.Count) { return $false }
        for ($i = 0; $i -lt $A.Count; $i++) {
            if (-not (Test-JsonDeepEqual -A $A[$i] -B $B[$i])) { return $false }
        }
        return $true
    }
    $aS = $A -is [string]
    $bS = $B -is [string]
    if ($aS -or $bS) {
        if (-not ($aS -and $bS)) { return $false }
        return [string]::Equals([string]$A, [string]$B, [System.StringComparison]::Ordinal)
    }
    $aBool = $A -is [bool]
    $bBool = $B -is [bool]
    if ($aBool -or $bBool) {
        if (-not ($aBool -and $bBool)) { return $false }
        return ([bool]$A -eq [bool]$B)
    }
    try { return ([decimal]$A -eq [decimal]$B) }
    catch { return ([string]$A -ceq [string]$B) }
}

<#
    Create a synthetic, self-contained ExpressVPN installation under -Root.
    Paths deliberately contain spaces (and callers may add Unicode) so command-line
    quoting is exercised. No real ExpressVPN files are used.
#>
function New-SyntheticFixture {
    param([Parameter(Mandatory = $true)][string]$Root, [string]$Version = '14.4.0+17595')

    $install = Join-Path $Root 'Program Files\ExpressVPN'
    $appdata = Join-Path $Root 'AppData\ExpressVPN'
    $backup = Join-Path $Root 'Backup Root\HanhuaEverything'
    New-Item -ItemType Directory -Force -Path (Join-Path $install 'data'), $appdata | Out-Null

    # version.txt: four lines, same shape as the real file; values are synthetic.
    $versionText = $Version + "`nExpressVPN`nexpressvpn-windows-x64-fixture_release`n1790000000`n"
    Write-Utf8NoBom -Path (Join-Path $install 'version.txt') -Text $versionText

    # Fake "exe": deterministic bytes, NOT a PE binary. Contains exactly one UTF-16LE "Suomeksi".
    $head = [System.Text.Encoding]::ASCII.GetBytes("MZ-SYNTHETIC-FIXTURE-NOT-A-REAL-EXPRESSVPN-BINARY`n")
    $mid = New-Object byte[] 2048
    $tail = New-Object byte[] 4096
    for ($i = 0; $i -lt $mid.Length; $i++) { $mid[$i] = [byte](1 + (($i * 37 + 11) % 250)) }
    for ($i = 0; $i -lt $tail.Length; $i++) { $tail[$i] = [byte](1 + (($i * 53 + 7) % 250)) }
    $label = [System.Text.Encoding]::Unicode.GetBytes('Suomeksi')
    $tailAscii = [System.Text.Encoding]::ASCII.GetBytes("`nHANHUA-SYNTHETIC-FIXTURE-END`n")
    $bytes = New-Object byte[] ($head.Length + $mid.Length + $label.Length + $tail.Length + $tailAscii.Length)
    $offset = 0
    [Array]::Copy($head, 0, $bytes, $offset, $head.Length); $offset += $head.Length
    [Array]::Copy($mid, 0, $bytes, $offset, $mid.Length); $offset += $mid.Length
    [Array]::Copy($label, 0, $bytes, $offset, $label.Length); $offset += $label.Length
    [Array]::Copy($tail, 0, $bytes, $offset, $tail.Length); $offset += $tail.Length
    [Array]::Copy($tailAscii, 0, $bytes, $offset, $tailAscii.Length)
    if ((Get-PatternCount -Data $bytes -Pattern $label) -ne 1) { throw '合成夹具 exe 必须只包含一处 UTF-16LE Suomeksi' }
    [System.IO.File]::WriteAllBytes((Join-Path $install 'expressvpn-client.exe'), $bytes)

    # Minimal synthetic original translations.rcc (1024 bytes, not a real RCC).
    $rcc = New-Object byte[] 1024
    for ($i = 0; $i -lt $rcc.Length; $i++) { $rcc[$i] = [byte](0xA0 + ($i % 32)) }
    $rccHead = [System.Text.Encoding]::ASCII.GetBytes('SYNTHETIC-ORIGINAL-RCC-NOT-REAL-EXPRESSVPN')
    [Array]::Copy($rccHead, 0, $rcc, 0, [Math]::Min($rccHead.Length, $rcc.Length))
    [System.IO.File]::WriteAllBytes((Join-Path $install 'translations.rcc'), $rcc)

    # Minimal data.json: modernRegionMeta.translations with 3 original entries (none Chinese),
    # plus assorted fields / arrays / numbers / unicode that must survive the update untouched.
    $dataJson = @'
{
  "appMessage": {"title": "Hello 世界", "enabled": false, "count": 42, "ratio": 0.5, "nothing": null, "tags": ["a", "b"], "emptyList": []},
  "flags": ["synthetic", "fixture"],
  "connectionStartTimes": {"290": 1790000000123},
  "modernRegionMeta": {
    "country_groups": {"DE": "Germany", "NL": "Netherlands", "US": "United States"},
    "translations": {
      "Albania": {"da": "Albanien", "de": "Albanien", "en": "Albania", "fi": "Albania", "fr": "Albanie"},
      "Netherlands": {"da": "Holland", "de": "Niederlande", "fi": "Alankomaat", "fr": "Pays-Bas"},
      "Germany": {"da": "Tyskland", "de": "Deutschland", "fi": "Saksa", "fr": "Allemagne"}
    },
    "version": 7
  },
  "nested": {"list": [1, 2, {"k": "v"}], "text": "line1\nline2 \"quoted\" \\ backslash", "unicode": "中文保留"}
}
'@
    Write-Utf8NoBom -Path (Join-Path $install 'data\data.json') -Text $dataJson

    $settingsJson = @'
{
  "language": "en-US",
  "themeName": "system",
  "desktopNotifications": true,
  "snoozeDuration": 300,
  "emptyList": [],
  "favoriteLocations": ["290", "160"],
  "nested": {"a": [1, 2, 3], "b": "中文值"},
  "lastCrashReportTime": 1790000000123,
  "ratio": 0.25
}
'@
    Write-Utf8NoBom -Path (Join-Path $appdata 'clientsettings.json') -Text $settingsJson

    $fixture = [pscustomobject]@{
        Root           = $Root
        InstallDir     = $install
        AppDataDir     = $appdata
        BackupRoot     = $backup
        Version        = $Version
        ExePath        = (Join-Path $install 'expressvpn-client.exe')
        RccPath        = (Join-Path $install 'translations.rcc')
        DataPath       = (Join-Path $install 'data\data.json')
        SettingsPath   = (Join-Path $appdata 'clientsettings.json')
        OverridePath   = (Join-Path $install 'data\modern_region_meta_override.json')
        VersionPath    = (Join-Path $install 'version.txt')
        BaselineDir    = (Join-Path $backup 'baseline')
        StatePath      = (Join-Path $backup 'state.json')
        Hashes         = @{}
    }
    foreach ($name in 'ExePath', 'RccPath', 'DataPath', 'SettingsPath', 'VersionPath') {
        $fixture.Hashes[$name] = Get-Sha256Hex -Path $fixture.$name
    }
    return $fixture
}

<# Hashes of the mutable files in a fixture/sandbox (missing files hash as '<missing>'). #>
function Get-FixtureFileHashes {
    param([Parameter(Mandatory = $true)]$Fixture)
    $out = [ordered]@{}
    foreach ($name in 'ExePath', 'RccPath', 'DataPath', 'SettingsPath', 'VersionPath', 'OverridePath') {
        $path = $Fixture.$name
        if (Test-Path -LiteralPath $path -PathType Leaf) { $out[$name] = Get-Sha256Hex -Path $path }
        else { $out[$name] = '<missing>' }
    }
    return $out
}
