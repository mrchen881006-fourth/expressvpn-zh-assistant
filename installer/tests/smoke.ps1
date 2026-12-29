#requires -Version 5.1
<#
.SYNOPSIS
    自动化冒烟测试：使用合成夹具验证 apply → 校验 → 重跑 → restore → 哈希一致，
    以及版本护栏、基线护栏、失败自动回滚、基线损坏/丢失保护。

.DESCRIPTION
    * 不需要管理员权限、不需要安装 ExpressVPN、不需要 Python/Node、不联网。
    * 只在系统临时目录里写入合成夹具；不会触碰真实的 Program Files\ExpressVPN、
      %LOCALAPPDATA%\ExpressVPN 或 %ProgramData%\HanhuaEverything。
    * 默认使用 asInvoker 的 CLI 构建（installer\dist\ExpressVPN-中文助手-cli-v*.exe）运行，
      因此不会弹出 UAC；主程序 GUI 构建的清单与资源在此也一并校验。

.PARAMETER Exe
    可选：指定要测试的 CLI exe（默认自动使用 installer\dist 下最新的 cli 构建）。

.PARAMETER WorkRoot
    可选：测试临时目录的父目录（默认 %TEMP%）。脚本会在其中创建唯一子目录。

.PARAMETER KeepTemp
    保留临时目录以便排查（默认测试结束后删除）。

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\smoke.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\smoke.ps1 -KeepTemp
#>
[CmdletBinding()]
param(
    [string]$Exe = '',
    [string]$WorkRoot = '',
    [switch]$KeepTemp
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'fixture.ps1')

$script:Pass = 0
$script:Fail = 0
$script:Failures = New-Object System.Collections.Generic.List[string]

function Section([string]$Title) {
    Write-Host ''
    Write-Host ("=== " + $Title + " ===") -ForegroundColor Cyan
}

function Check {
    param([bool]$Condition, [string]$Name, [string]$Detail = '')
    if ($Condition) {
        $script:Pass++
        Write-Host ("  [PASS] " + $Name) -ForegroundColor Green
    }
    else {
        $script:Fail++
        $script:Failures.Add($Name) | Out-Null
        $suffix = ''
        if ($Detail) { $suffix = '  — ' + $Detail }
        Write-Host ("  [FAIL] " + $Name + $suffix) -ForegroundColor Red
    }
}

function Get-SandboxArgs {
    param([Parameter(Mandatory = $true)]$Fixture, [switch]$NoLaunch)
    $list = @('--sandbox', '--install-dir', $Fixture.InstallDir, '--appdata-dir', $Fixture.AppDataDir, '--backup-root', $Fixture.BackupRoot, '--no-service', '--no-cli')
    if ($NoLaunch) { $list += '--no-launch' }
    return $list
}

function Invoke-Apply {
    param([Parameter(Mandatory = $true)]$Fixture, [Parameter(Mandatory = $true)][string]$ResultFile)
    $argsList = @('--apply') + (Get-SandboxArgs -Fixture $Fixture -NoLaunch) + @('--result-file', $ResultFile)
    return Invoke-InstallerCli -Exe $script:Exe -Arguments $argsList -ResultFile $ResultFile
}

function Invoke-Restore {
    param([Parameter(Mandatory = $true)]$Fixture, [Parameter(Mandatory = $true)][string]$ResultFile)
    $argsList = @('--restore') + (Get-SandboxArgs -Fixture $Fixture) + @('--result-file', $ResultFile)
    return Invoke-InstallerCli -Exe $script:Exe -Arguments $argsList -ResultFile $ResultFile
}

function Invoke-Status {
    param([Parameter(Mandatory = $true)]$Fixture, [Parameter(Mandatory = $true)][string]$ResultFile)
    $argsList = @('--status') + (Get-SandboxArgs -Fixture $Fixture) + @('--result-file', $ResultFile)
    return Invoke-InstallerCli -Exe $script:Exe -Arguments $argsList -ResultFile $ResultFile
}

function Test-HashMapEqual {
    param([hashtable]$A, [hashtable]$B, [string[]]$Keys)
    foreach ($k in $Keys) {
        if ($A[$k] -ne $B[$k]) { return $false }
    }
    return $true
}

function Get-BaselineSnapshot {
    param([Parameter(Mandatory = $true)]$Fixture)
    $snap = @{}
    foreach ($name in 'expressvpn-client.exe', 'translations.rcc', 'data.json', 'clientsettings.json', 'manifest.json') {
        $p = Join-Path $Fixture.BaselineDir $name
        $snap[$name] = if (Test-Path -LiteralPath $p -PathType Leaf) { Get-Sha256Hex -Path $p } else { '<missing>' }
    }
    return $snap
}

# ===========================================================================
# 0. Environment / build artifacts
# ===========================================================================
Section '0. 环境与构建产物'
if (-not $Exe) { $Exe = Get-InstallerCliExe }
$Exe = (Resolve-Path -LiteralPath $Exe).Path
$script:Exe = $Exe
$dist = Split-Path -Parent $Exe
$work = if ($WorkRoot) {
    $base = Join-Path $WorkRoot ('hanhua-smoke-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Force -Path $base | Out-Null
    $base
} else {
    Join-Path $env:TEMP ('hanhua-smoke-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
}
if (-not (Test-Path -LiteralPath $work)) { New-Item -ItemType Directory -Force -Path $work | Out-Null }
$script:Mapping = Get-PlaceNameMap
$script:PackPath = Get-ReferenceRccPath
$script:PackHash = Get-Sha256Hex -Path $script:PackPath
$guiExe = Get-ChildItem -LiteralPath $dist -Filter 'ExpressVPN-中文助手-v*.exe' -File | Where-Object { $_.Name -notlike '*-cli-*' } | Select-Object -First 1

Write-Host ("  测试 exe ：" + $Exe)
Write-Host ("  exe 大小 ：" + (Get-Item -LiteralPath $Exe).Length + " 字节")
Write-Host ("  exe SHA256：" + (Get-Sha256Hex -Path $Exe))
Write-Host ("  临时目录 ：" + $work)
Write-Host ("  当前管理员：" + ([Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))

Check (Test-Path -LiteralPath $Exe -PathType Leaf) 'CLI exe 存在'
Check ((Split-Path -Leaf $Exe) -match '-cli-') '默认使用 asInvoker 的 CLI 构建（不弹 UAC）'
if ($guiExe) {
    Check (Test-Path -LiteralPath $guiExe.FullName -PathType Leaf) ('GUI 主程序存在：' + $guiExe.Name + '（' + $guiExe.Length + ' 字节）')
    $guiText = [System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($guiExe.FullName))
    $cliText = [System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($Exe))
    Check ($guiText.IndexOf('requireAdministrator', [StringComparison]::Ordinal) -ge 0 -and $guiText.IndexOf('asInvoker', [StringComparison]::Ordinal) -lt 0) 'GUI 清单为 requireAdministrator（UAC）'
    Check ($cliText.IndexOf('asInvoker', [StringComparison]::Ordinal) -ge 0 -and $cliText.IndexOf('requireAdministrator', [StringComparison]::Ordinal) -lt 0) 'CLI 清单为 asInvoker'
    foreach ($res in 'Hanhua.Translations.rcc', 'Hanhua.PlaceNames.json', 'Hanhua.ApplyData.ps1', 'Hanhua.Qr.png', 'Hanhua.Logo.png', 'Hanhua.Icon.ico') {
        Check ($guiText.IndexOf($res, [StringComparison]::Ordinal) -ge 0) ('GUI 已嵌入资源：' + $res)
    }
}
else {
    Check $false '找到 GUI 主程序（ExpressVPN-中文助手-v*.exe）'
}
Check (@($script:Mapping.PSObject.Properties).Count -eq 377) '仓库中文地名词典为 377 条'
Check (Test-Path -LiteralPath $script:PackPath -PathType Leaf) '仓库最小中文语言包存在'

# ===========================================================================
# 1. Argument validation & sandbox safety guards
# ===========================================================================
Section '1. 参数校验与沙箱安全护栏'
$r = Invoke-InstallerCli -Exe $Exe -Arguments @('--apply', '--sandbox')
Check ($r.ExitCode -eq 2) '--apply --sandbox 未给目录参数 → 退出码 2' ("exit=" + $r.ExitCode)
Check ($r.StdOut -match '必须同时显式指定') '错误提示要求显式指定三个沙箱目录'

$fx = New-SyntheticFixture -Root (Join-Path $work 'guard')
$guardBefore = Get-FixtureFileHashes -Fixture $fx
$r = Invoke-InstallerCli -Exe $Exe -Arguments @('--apply', '--sandbox', '--install-dir', 'C:\Program Files\ExpressVPN', '--appdata-dir', $fx.AppDataDir, '--backup-root', $fx.BackupRoot, '--no-service', '--no-cli', '--no-launch')
Check ($r.ExitCode -eq 2 -and $r.StdOut -match '沙箱模式禁止') '沙箱模式拒绝真实安装目录（C:\Program Files\ExpressVPN）' ("exit=" + $r.ExitCode)
$r = Invoke-InstallerCli -Exe $Exe -Arguments @('--restore', '--sandbox', '--install-dir', $fx.InstallDir, '--appdata-dir', $fx.AppDataDir, '--backup-root', 'C:\ProgramData\HanhuaEverything', '--no-service', '--no-cli')
Check ($r.ExitCode -eq 2 -and $r.StdOut -match '沙箱模式禁止') '沙箱模式拒绝真实备份目录（C:\ProgramData\HanhuaEverything）' ("exit=" + $r.ExitCode)
$r = Invoke-InstallerCli -Exe $Exe -Arguments (@('--split-enable') + (Get-SandboxArgs -Fixture $fx))
Check ($r.ExitCode -eq 2 -and $r.StdOut -match '不能在 --sandbox') '--split-enable 与 --sandbox 同用被拒绝' ("exit=" + $r.ExitCode)
$r = Invoke-Status -Fixture $fx -ResultFile (Join-Path $work 'guard-status.json')
Check ($r.ExitCode -eq 0 -and $r.Result -ne $null -and $r.Result.details.stateText -eq '未汉化（原版）') '未修改夹具的只读状态为“未汉化（原版）”' ("exit=" + $r.ExitCode + " state=" + $(if ($r.Result) { $r.Result.details.stateText } else { '<none>' }))
$guardAfter = Get-FixtureFileHashes -Fixture $fx
Check (Test-HashMapEqual -A $guardBefore -B $guardAfter -Keys @('ExePath', 'RccPath', 'DataPath', 'SettingsPath', 'VersionPath', 'OverridePath')) '护栏测试未修改夹具文件'
Check (-not (Test-Path -LiteralPath $fx.BaselineDir)) '护栏测试未创建 baseline'

# ===========================================================================
# 2. Version guard
# ===========================================================================
Section '2. 版本护栏：仅支持 14.4.x'
$fx = New-SyntheticFixture -Root (Join-Path $work 'unsupported') -Version '14.5.0+99999'
$before = Get-FixtureFileHashes -Fixture $fx
$r = Invoke-Apply -Fixture $fx -ResultFile (Join-Path $work 'unsupported.json')
Check ($r.ExitCode -eq 3) '14.5.0+99999 被拒绝（退出码 3）' ("exit=" + $r.ExitCode)
Check ($r.StdOut -match '14\.4\.x') '错误信息说明仅支持 14.4.x'
$after = Get-FixtureFileHashes -Fixture $fx
Check (Test-HashMapEqual -A $before -B $after -Keys @('ExePath', 'RccPath', 'DataPath', 'SettingsPath', 'VersionPath', 'OverridePath')) '拒绝后未修改任何文件'
Check (-not (Test-Path -LiteralPath $fx.BaselineDir) -and -not (Test-Path -LiteralPath $fx.StatePath)) '拒绝后未创建基线 / state.json'

# ===========================================================================
# 3. Restore without baseline is blocked
# ===========================================================================
Section '3. 还原护栏：无 baseline 时阻止还原'
$fx = New-SyntheticFixture -Root (Join-Path $work 'no-baseline')
$before = Get-FixtureFileHashes -Fixture $fx
$r = Invoke-Restore -Fixture $fx -ResultFile (Join-Path $work 'no-baseline.json')
Check ($r.ExitCode -eq 4) '无 baseline 还原被拒绝（退出码 4）' ("exit=" + $r.ExitCode)
Check ($r.StdOut -match '找不到原始基线') '错误信息说明缺少原始基线备份'
$after = Get-FixtureFileHashes -Fixture $fx
Check (Test-HashMapEqual -A $before -B $after -Keys @('ExePath', 'RccPath', 'DataPath', 'SettingsPath', 'VersionPath', 'OverridePath')) '拒绝后未修改任何文件'
Check (-not (Test-Path -LiteralPath $fx.StatePath)) '拒绝后未写入 state.json'

# ===========================================================================
# 4. Main flow: apply -> verify -> re-apply -> restore -> hashes
# ===========================================================================
Section '4. 主流程：apply → 验证 → 重跑 → restore → 哈希一致（含空格与中文路径）'
$fx = New-SyntheticFixture -Root (Join-Path $work '主流程 沙箱 (flow)')
$initial = Get-FixtureFileHashes -Fixture $fx
$originalExe = [System.IO.File]::ReadAllBytes($fx.ExePath)
$originalData = Read-JsonFile -Path $fx.DataPath
$originalSettings = Read-JsonFile -Path $fx.SettingsPath
$oldLabel = [System.Text.Encoding]::Unicode.GetBytes('Suomeksi')
$newLabel = [System.Text.Encoding]::Unicode.GetBytes('简体中文（中国）')
$labelIndex = Find-BytePattern -Data $originalExe -Pattern $oldLabel
$expectedPatched = [byte[]]$originalExe.Clone()
[Array]::Copy($newLabel, 0, $expectedPatched, $labelIndex, $newLabel.Length)
$expectedPatchedSha = Get-BytesSha256Hex -Bytes $expectedPatched

$r = Invoke-Apply -Fixture $fx -ResultFile (Join-Path $work 'flow-apply1.json')
Check ($r.ExitCode -eq 0 -and $r.Result -ne $null -and $r.Result.success -eq $true) 'apply 退出码 0，result.success=true' ("exit=" + $r.ExitCode + " err=" + $r.Result.message)
if ($r.ExitCode -ne 0) { Write-Host ($r.StdOut + "`n" + $r.StdErr) -ForegroundColor DarkYellow }
$cur = Get-FixtureFileHashes -Fixture $fx
$exeNow = [System.IO.File]::ReadAllBytes($fx.ExePath)
Check ((Get-Sha256Hex -Path $fx.ExePath) -eq $expectedPatchedSha) 'exe 哈希与“原字节仅替换 16 字节标签”的独立期望一致'
Check ($exeNow.Length -eq $originalExe.Length) 'exe 文件大小不变'
Check ((Get-PatternCount -Data $exeNow -Pattern $oldLabel) -eq 0 -and (Get-PatternCount -Data $exeNow -Pattern $newLabel) -eq 1) 'exe 中 Suomeksi 为 0 处、简体中文（中国）为 1 处'
Check ($cur.RccPath -eq $script:PackHash) 'translations.rcc 哈希与仓库最小中文语言包一致'
Check (Test-Path -LiteralPath $fx.OverridePath -PathType Leaf) '已生成 modern_region_meta_override.json'

$newData = Read-JsonFile -Path $fx.DataPath
$tr = $newData.modernRegionMeta.translations
$trProps = @($tr.PSObject.Properties)
$fiHits = 0
$zhHits = 0
$missingKeys = 0
$unexpectedNew = @()
foreach ($np in $script:Mapping.PSObject.Properties) {
    $ep = $tr.PSObject.Properties[$np.Name]
    if ($null -eq $ep) { $missingKeys++; continue }
    $entry = $ep.Value
    $fiProp = $entry.PSObject.Properties['fi']
    $zhProp = $entry.PSObject.Properties['zh']
    if ($null -ne $fiProp -and [string]::Equals([string]$fiProp.Value, [string]$np.Value, [StringComparison]::Ordinal)) { $fiHits++ }
    if ($null -ne $zhProp -and [string]::Equals([string]$zhProp.Value, [string]$np.Value, [StringComparison]::Ordinal)) { $zhHits++ }
    if ($null -eq $originalData.modernRegionMeta.translations.PSObject.Properties[$np.Name]) {
        $langs = @($entry.PSObject.Properties | ForEach-Object { $_.Name })
        if (-not ($langs.Count -eq 2 -and ($langs -contains 'fi') -and ($langs -contains 'zh'))) { $unexpectedNew += $np.Name }
    }
}
Check ($trProps.Count -eq 377) 'modernRegionMeta.translations 共 377 条（补入 374 个缺键）' ("count=" + $trProps.Count)
Check ($missingKeys -eq 0 -and $fiHits -eq 377 -and $zhHits -eq 377) '377 条映射全部命中 fi 槽与 zh 槽（377/377）' ("missing=$missingKeys fi=$fiHits zh=$zhHits")
Check ($unexpectedNew.Count -eq 0) '新增条目只含 fi / zh 两个槽'

$fieldDiffs = @()
foreach ($p in $originalData.PSObject.Properties) {
    if ($p.Name -eq 'modernRegionMeta') { continue }
    $np = $newData.PSObject.Properties[$p.Name]
    if ($null -eq $np -or -not (Test-JsonDeepEqual -A $p.Value -B $np.Value)) { $fieldDiffs += $p.Name }
}
Check ($fieldDiffs.Count -eq 0) 'data.json 中 modernRegionMeta 以外的所有字段原样保留（含数组/空数组/null/数字/Unicode）' ($fieldDiffs -join ',')
Check ((Test-JsonDeepEqual -A $originalData.modernRegionMeta.country_groups -B $newData.modernRegionMeta.country_groups) -and [string]$originalData.modernRegionMeta.version -eq [string]$newData.modernRegionMeta.version) 'modernRegionMeta.country_groups 与 version 原样保留'

$langDiffs = @()
foreach ($tp in $originalData.modernRegionMeta.translations.PSObject.Properties) {
    $ne = $tr.PSObject.Properties[$tp.Name]
    if ($null -eq $ne) { $langDiffs += ($tp.Name + ' (missing)'); continue }
    foreach ($lp in $tp.Value.PSObject.Properties) {
        if ($lp.Name -eq 'fi' -or $lp.Name -eq 'zh') { continue }
        $nl = $ne.Value.PSObject.Properties[$lp.Name]
        if ($null -eq $nl -or -not (Test-JsonDeepEqual -A $lp.Value -B $nl.Value)) { $langDiffs += ($tp.Name + '.' + $lp.Name) }
    }
}
Check ($langDiffs.Count -eq 0) '原有 3 个条目的其他语言（da/de/en/fr）全部保留' ($langDiffs -join ',')

$overrideObj = Read-JsonFile -Path $fx.OverridePath
Check (Test-JsonDeepEqual -A $overrideObj -B $newData.modernRegionMeta) 'override 文件与 data.json 的 modernRegionMeta 深度一致'

$newSettings = Read-JsonFile -Path $fx.SettingsPath
$settingDiffs = @()
foreach ($sp in $originalSettings.PSObject.Properties) {
    if ($sp.Name -eq 'language') { continue }
    $nsp = $newSettings.PSObject.Properties[$sp.Name]
    if ($null -eq $nsp -or -not (Test-JsonDeepEqual -A $sp.Value -B $nsp.Value)) { $settingDiffs += $sp.Name }
}
Check ($newSettings.language -eq 'fi') 'clientsettings.json 的 language 变为 fi'
Check ($settingDiffs.Count -eq 0 -and @($newSettings.PSObject.Properties).Count -eq @($originalSettings.PSObject.Properties).Count) 'clientsettings.json 其余字段与数量保持不变' ($settingDiffs -join ',')

$baselineFiles = @{
    'expressvpn-client.exe' = $initial.ExePath
    'translations.rcc'      = $initial.RccPath
    'data.json'             = $initial.DataPath
    'clientsettings.json'   = $initial.SettingsPath
}
$baselineOk = $true
foreach ($bf in $baselineFiles.GetEnumerator()) {
    $bp = Join-Path $fx.BaselineDir $bf.Key
    if (-not (Test-Path -LiteralPath $bp -PathType Leaf) -or (Get-Sha256Hex -Path $bp) -ne $bf.Value) { $baselineOk = $false }
}
Check $baselineOk 'baseline 中保存的是原版 exe / rcc / data / settings（哈希等于初始值）'
$bm = Read-JsonFile -Path (Join-Path $fx.BaselineDir 'manifest.json')
Check ($bm.version -eq $fx.Version -and $bm.files.PSObject.Properties['expressvpn-client.exe'].Value.sha256 -eq $initial.ExePath -and $bm.files.PSObject.Properties['data.json'].Value.sha256 -eq $initial.DataPath) 'baseline manifest 记录版本 14.4.0+17595 与原始哈希'

$applyBackups = @(Get-ChildItem -LiteralPath (Join-Path $fx.BackupRoot 'backups') -Directory -Filter 'apply-*')
Check ($applyBackups.Count -eq 1) '生成了 1 个时间戳备份目录（apply-*）' ("count=" + $applyBackups.Count)
if ($applyBackups.Count -ge 1) {
    $bdir = $applyBackups[0].FullName
    Check ((Get-Sha256Hex -Path (Join-Path $bdir 'expressvpn-client.exe')) -eq $initial.ExePath -and (Get-Sha256Hex -Path (Join-Path $bdir 'data.json')) -eq $initial.DataPath -and (Test-Path -LiteralPath (Join-Path $bdir 'snapshot.json'))) '时间戳备份包含操作前文件与 snapshot.json'
}

$state = Read-JsonFile -Path $fx.StatePath
Check ($state.localized -eq $true -and $state.version -eq $fx.Version -and $state.lastAction -eq 'apply' -and $state.appliedAt) 'state.json：localized=true、版本、lastAction=apply、时间'
Check ($state.hashes.'expressvpn-client.exe' -eq $cur.ExePath -and $state.hashes.'translations.rcc' -eq $cur.RccPath -and $state.hashes.'data.json' -eq $cur.DataPath -and $state.hashes.'modern_region_meta_override.json' -eq $cur.OverridePath -and $state.hashes.'clientsettings.json' -eq $cur.SettingsPath) 'state.json 的 hashes 与当前 5 个文件一致'
Check ($state.splitTunnelRequested -eq $false -and $null -eq $state.splitTunnelEnabled -and $state.splitTunnelNote -match '沙箱') 'state.json 记录启用分流字段（沙箱：requested=false、enabled=null、note 注明跳过）'
Check ($state.mappingCount -eq 377 -and $state.baseline.version -eq $fx.Version -and $state.lastBackupDir -eq $applyBackups[0].FullName) 'state.json 记录 mappingCount / 基线版本 / 最近备份目录'

$r = Invoke-Status -Fixture $fx -ResultFile (Join-Path $work 'flow-status.json')
Check ($r.ExitCode -eq 0 -and $r.Result.details.localized -eq $true -and $r.Result.details.fiCoverage -eq 377 -and $r.Result.details.zhCoverage -eq 377 -and $r.Result.details.stateText -eq '已汉化') '只读 --status：已汉化、fi/zh 覆盖 377/377' ("state=" + $(if ($r.Result) { $r.Result.details.stateText } else { '<none>' }))
Check ($r.Result.details.baseline.valid -eq $true -and $r.Result.details.baseline.version -eq $fx.Version -and $r.Result.details.split.available -eq $false) '只读 --status：基线有效、沙箱不读取真实分流'

# ---- idempotent re-apply (must not overwrite baseline; adds a new timestamped backup) ----
$baselineBefore = Get-BaselineSnapshot -Fixture $fx
$localizedHashes = Get-FixtureFileHashes -Fixture $fx
$r = Invoke-Apply -Fixture $fx -ResultFile (Join-Path $work 'flow-apply2.json')
Check ($r.ExitCode -eq 0 -and $r.Result.details.alreadyLocalized -eq $true -and $r.Result.details.exePatchedNow -eq $false) '重复 apply 成功，检测到已汉化并跳过 exe 补丁' ("exit=" + $r.ExitCode)
$baselineAfter = Get-BaselineSnapshot -Fixture $fx
Check (Test-HashMapEqual -A $baselineBefore -B $baselineAfter -Keys @('expressvpn-client.exe', 'translations.rcc', 'data.json', 'clientsettings.json', 'manifest.json')) '重复 apply 未覆盖原始基线（baseline 哈希不变）'
$againHashes = Get-FixtureFileHashes -Fixture $fx
Check (Test-HashMapEqual -A $localizedHashes -B $againHashes -Keys @('ExePath', 'RccPath', 'DataPath', 'SettingsPath', 'OverridePath')) '重复 apply 后各文件哈希与首次安装结果一致（幂等）'
$applyBackups2 = @(Get-ChildItem -LiteralPath (Join-Path $fx.BackupRoot 'backups') -Directory -Filter 'apply-*')
Check ($applyBackups2.Count -eq 2) '重复 apply 新增了时间戳备份（apply-* 共 2 个）' ("count=" + $applyBackups2.Count)

# ---- restore ----
$r = Invoke-Restore -Fixture $fx -ResultFile (Join-Path $work 'flow-restore1.json')
Check ($r.ExitCode -eq 0 -and $r.Result -ne $null -and $r.Result.success -eq $true) 'restore 退出码 0，result.success=true' ("exit=" + $r.ExitCode + " msg=" + $r.Result.message)
if ($r.ExitCode -ne 0) { Write-Host ($r.StdOut + "`n" + $r.StdErr) -ForegroundColor DarkYellow }
$restored = Get-FixtureFileHashes -Fixture $fx
Check ($restored.ExePath -eq $initial.ExePath -and $restored.RccPath -eq $initial.RccPath -and $restored.DataPath -eq $initial.DataPath -and $restored.SettingsPath -eq $initial.SettingsPath) 'restore 后 exe / rcc / data / settings 哈希与原始夹具完全一致'
Check ($restored.OverridePath -eq '<missing>') 'restore 后 modern_region_meta_override.json 已删除'
Check ((Get-FileHash -Algorithm SHA256 -LiteralPath $fx.ExePath).Hash.ToLowerInvariant() -eq $initial.ExePath) 'restore 后 exe 即原版字节'
$baselinePostRestore = Get-BaselineSnapshot -Fixture $fx
Check (Test-HashMapEqual -A $baselineBefore -B $baselinePostRestore -Keys @('expressvpn-client.exe', 'translations.rcc', 'data.json', 'clientsettings.json', 'manifest.json')) 'restore 后原始基线仍保留且完整'
$restoreBackups = @(Get-ChildItem -LiteralPath (Join-Path $fx.BackupRoot 'backups') -Directory -Filter 'restore-*')
Check ($restoreBackups.Count -eq 1) 'restore 生成了还原前时间戳备份（restore-*）' ("count=" + $restoreBackups.Count)
if ($restoreBackups.Count -ge 1) {
    Check ((Get-Sha256Hex -Path (Join-Path $restoreBackups[0].FullName 'expressvpn-client.exe')) -eq $localizedHashes.ExePath -and (Test-Path -LiteralPath (Join-Path $restoreBackups[0].FullName 'modern_region_meta_override.json'))) '还原前备份保存了当时已汉化的文件与 override'
}
$state2 = Read-JsonFile -Path $fx.StatePath
Check ($state2.localized -eq $false -and $state2.lastAction -eq 'restore' -and $state2.restoredAt) 'state.json：localized=false、lastAction=restore、restoredAt 已记录'
Check ($state2.hashes.'expressvpn-client.exe' -eq $initial.ExePath -and $state2.hashes.'data.json' -eq $initial.DataPath -and $null -eq $state2.hashes.'modern_region_meta_override.json') 'state.json 的 hashes 反映还原后的原版文件与已删除的 override'

# ---- apply again after restore, then restore again ----
$r = Invoke-Apply -Fixture $fx -ResultFile (Join-Path $work 'flow-apply3.json')
$cur3 = Get-FixtureFileHashes -Fixture $fx
Check ($r.ExitCode -eq 0 -and $cur3.ExePath -eq $expectedPatchedSha -and $cur3.RccPath -eq $script:PackHash) '还原后再次 apply 成功（可重复安装）' ("exit=" + $r.ExitCode)
if ($r.ExitCode -eq 0) {
    $tr3 = (Read-JsonFile -Path $fx.DataPath).modernRegionMeta.translations
    Check (@($tr3.PSObject.Properties).Count -eq 377) '再次 apply 后 translations 仍为 377 条'
}
$r = Invoke-Restore -Fixture $fx -ResultFile (Join-Path $work 'flow-restore2.json')
$finalHashes = Get-FixtureFileHashes -Fixture $fx
Check ($r.ExitCode -eq 0 -and $finalHashes.ExePath -eq $initial.ExePath -and $finalHashes.RccPath -eq $initial.RccPath -and $finalHashes.DataPath -eq $initial.DataPath -and $finalHashes.SettingsPath -eq $initial.SettingsPath -and $finalHashes.OverridePath -eq '<missing>') '第二次 restore 后所有文件哈希再次与原始夹具一致'

# ===========================================================================
# 5. Failure -> automatic rollback -> retry
# ===========================================================================
Section '5. 失败自动回滚与重试'
$fx = New-SyntheticFixture -Root (Join-Path $work 'rollback')
$initial = Get-FixtureFileHashes -Fixture $fx
$rollbackOriginalExe = [System.IO.File]::ReadAllBytes($fx.ExePath)
$idx2 = Find-BytePattern -Data $rollbackOriginalExe -Pattern $oldLabel
$expectedPatched2 = [byte[]]$rollbackOriginalExe.Clone()
[Array]::Copy($newLabel, 0, $expectedPatched2, $idx2, $newLabel.Length)
$expectedPatchedSha2 = Get-BytesSha256Hex -Bytes $expectedPatched2
# Inject a failure after data.json has already been rewritten: occupy the override file path with a directory.
New-Item -ItemType Directory -Force -Path $fx.OverridePath | Out-Null
$r = Invoke-Apply -Fixture $fx -ResultFile (Join-Path $work 'rollback-fail.json')
Check ($r.ExitCode -ne 0) '注入故障（override 路径被目录占用）后 apply 返回非零退出码' ("exit=" + $r.ExitCode)
Check ($r.StdOut -match '自动回滚') '错误信息说明已自动回滚到操作前状态'
$afterFail = Get-FixtureFileHashes -Fixture $fx
Check (Test-HashMapEqual -A $initial -B $afterFail -Keys @('ExePath', 'RccPath', 'DataPath', 'SettingsPath')) '失败后 exe / rcc / data / settings 自动回滚为操作前内容'
Check (Test-Path -LiteralPath $fx.OverridePath -PathType Container) '占用路径的目录保持原样（未被误删）'
Check (Test-Path -LiteralPath $fx.StatePath) '失败后写入了 state.json'
if (Test-Path -LiteralPath $fx.StatePath) {
    $failState = Read-JsonFile -Path $fx.StatePath
    Check ($failState.lastAction -eq 'apply-failed' -and $failState.localized -eq $false -and [string]$failState.lastError -ne '') 'state.json 记录 apply-failed、localized=false 与错误信息'
}
Check (Test-Path -LiteralPath (Join-Path $fx.BaselineDir 'manifest.json')) '失败前创建的原始基线保留'
$bmFail = Read-JsonFile -Path (Join-Path $fx.BaselineDir 'manifest.json')
Check ($bmFail.version -eq $fx.Version -and (Get-Sha256Hex -Path (Join-Path $fx.BaselineDir 'expressvpn-client.exe')) -eq $initial.ExePath) '失败后基线内容仍是原版'

Remove-Item -LiteralPath $fx.OverridePath -Recurse -Force
$r = Invoke-Apply -Fixture $fx -ResultFile (Join-Path $work 'rollback-retry.json')
Check ($r.ExitCode -eq 0 -and $r.Result.success -eq $true) '移除故障后重试 apply 成功' ("exit=" + $r.ExitCode)
Check ((Get-Sha256Hex -Path $fx.ExePath) -eq $expectedPatchedSha2 -and (Test-Path -LiteralPath $fx.OverridePath -PathType Leaf)) '重试后 exe 已补丁且 override 已生成'
$r = Invoke-Restore -Fixture $fx -ResultFile (Join-Path $work 'rollback-restore.json')
$afterRetryRestore = Get-FixtureFileHashes -Fixture $fx
Check ($r.ExitCode -eq 0 -and (Test-HashMapEqual -A $initial -B $afterRetryRestore -Keys @('ExePath', 'RccPath', 'DataPath', 'SettingsPath', 'OverridePath'))) '重试成功后仍可完整还原到原始哈希'

# ===========================================================================
# 6. Corrupted baseline blocks restore
# ===========================================================================
Section '6. 基线损坏保护'
$fx = New-SyntheticFixture -Root (Join-Path $work 'tamper')
$r = Invoke-Apply -Fixture $fx -ResultFile (Join-Path $work 'tamper-apply.json')
Check ($r.ExitCode -eq 0) '准备：apply 成功'
$localized = Get-FixtureFileHashes -Fixture $fx
[System.IO.File]::AppendAllText((Join-Path $fx.BaselineDir 'data.json'), "`n", (New-Object System.Text.UTF8Encoding($false)))
$r = Invoke-Restore -Fixture $fx -ResultFile (Join-Path $work 'tamper-restore.json')
Check ($r.ExitCode -eq 4) '基线被篡改后 restore 被拒绝（退出码 4）' ("exit=" + $r.ExitCode)
Check ($r.StdOut -match '基线') '错误信息说明原始基线不完整或已损坏'
$afterTamper = Get-FixtureFileHashes -Fixture $fx
Check (Test-HashMapEqual -A $localized -B $afterTamper -Keys @('ExePath', 'RccPath', 'DataPath', 'SettingsPath', 'OverridePath')) '拒绝还原时当前已汉化文件未被改动'
Check (-not (Test-Path -LiteralPath (Join-Path $fx.BackupRoot 'backups\restore-*'))) '拒绝还原时未产生新的备份或写入'

# ===========================================================================
# 7. Localized install without baseline: never treat localized files as originals
# ===========================================================================
Section '7. 基线丢失且已汉化：拒绝把已汉化文件误当原版'
$fx = New-SyntheticFixture -Root (Join-Path $work 'localized-no-baseline')
$r = Invoke-Apply -Fixture $fx -ResultFile (Join-Path $work 'localized-apply.json')
Check ($r.ExitCode -eq 0) '准备：apply 成功'
$localized = Get-FixtureFileHashes -Fixture $fx
Remove-Item -LiteralPath $fx.BaselineDir -Recurse -Force
$r = Invoke-Apply -Fixture $fx -ResultFile (Join-Path $work 'localized-apply-again.json')
Check ($r.ExitCode -eq 4) '基线丢失且已汉化时再次 apply 被拒绝（退出码 4）' ("exit=" + $r.ExitCode)
Check ($r.StdOut -match '找不到可用的原始基线备份') '错误信息说明缺少原始基线、不会把已汉化文件当作原版'
$afterRefuse = Get-FixtureFileHashes -Fixture $fx
Check (Test-HashMapEqual -A $localized -B $afterRefuse -Keys @('ExePath', 'RccPath', 'DataPath', 'SettingsPath', 'OverridePath')) '拒绝时当前已汉化文件未被覆盖或修改'
Check (-not (Test-Path -LiteralPath $fx.BaselineDir)) '没有把已汉化文件写成新的 baseline'
$r = Invoke-Restore -Fixture $fx -ResultFile (Join-Path $work 'localized-restore.json')
Check ($r.ExitCode -eq 4) '基线丢失时 restore 也被阻止（退出码 4）' ("exit=" + $r.ExitCode)
$afterRefuse2 = Get-FixtureFileHashes -Fixture $fx
Check (Test-HashMapEqual -A $localized -B $afterRefuse2 -Keys @('ExePath', 'RccPath', 'DataPath', 'SettingsPath', 'OverridePath')) 'restore 被阻止后文件仍保持原样'

# ===========================================================================
# Summary
# ===========================================================================
Write-Host ''
Write-Host ('================ 冒烟测试汇总：通过 ' + $script:Pass + ' 项，失败 ' + $script:Fail + ' 项 ================') -ForegroundColor $(if ($script:Fail -eq 0) { 'Green' } else { 'Red' })
if ($script:Fail -gt 0) {
    Write-Host '失败项：' -ForegroundColor Red
    foreach ($f in $script:Failures) { Write-Host ('  - ' + $f) -ForegroundColor Red }
}
if ($KeepTemp) {
    Write-Host ('临时目录已保留：' + $work) -ForegroundColor Yellow
}
else {
    try { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction Stop } catch { Write-Host ('清理临时目录失败（可手动删除）：' + $work) -ForegroundColor Yellow }
}
if ($script:Fail -eq 0) { exit 0 } else { exit 1 }
