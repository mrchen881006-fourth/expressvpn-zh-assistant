#requires -Version 5.1
<#
.SYNOPSIS
    真实原始样本测试（可选）：把合法取得的 ExpressVPN 14.4.0 原始样本复制到临时沙箱，
    运行 apply → 校验 → restore，确认 exe 原位补丁、377 条映射、其他字段/语言保留以及完整还原。

.DESCRIPTION
    * 专有样本只从 -SampleDir 读取、只写入系统临时目录；绝不会被复制进仓库或 installer/。
    * 全程使用 --sandbox（不要求管理员、不调用 expressvpnctl/服务、不触碰 Program Files）。
    * 样本默认位置解析顺序：-SampleDir > 环境变量 HANHUA_REAL_SAMPLE > 仓库相对推导（依次尝试）：
        <repo>\..\projects\汉化一切\tasks\expressvpn-14.4-windows\source\pristine   （products 独立产品布局）
        <repo>\..\汉化一切\tasks\expressvpn-14.4-windows\source\pristine            （历史同级布局）
    * 参考 pack（可选，用于语义对照）：-PackDir > HANHUA_REAL_PACK > 同样的仓库相对推导（...\pack）
      其中 expressvpn-data-zh.json 是已验证的 377 条参考数据；若存在，会校验本工具生成的数据与其深度一致。
    * 如果找不到样本：默认以退出码 2 结束并说明；加 -AllowMissing 可视为跳过（退出码 0）。

.PARAMETER Exe
    可选：CLI exe（默认 installer\dist 下最新的 cli 构建）。

.PARAMETER SampleDir
    原始样本目录，必须包含 expressvpn-client.exe、translations.rcc、data.json、clientsettings.json。

.PARAMETER PackDir
    参考 pack 目录（可选），其中 expressvpn-data-zh.json / modern_region_meta_override.json 用于语义对照。

.PARAMETER AllowMissing
    找不到样本时跳过而不是失败。

.PARAMETER KeepTemp
    保留临时沙箱（位于 %TEMP%\hanhua-real-*）以便进一步检查；脚本会打印路径。

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\real-sample.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\real-sample.ps1 -SampleDir "D:\path\to\pristine" -PackDir "D:\path\to\pack" -KeepTemp
#>
[CmdletBinding()]
param(
    [string]$Exe = '',
    [string]$SampleDir = '',
    [string]$PackDir = '',
    [switch]$AllowMissing,
    [string]$WorkRoot = '',
    [switch]$KeepTemp
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'fixture.ps1')

$script:Pass = 0
$script:Fail = 0
$script:Failures = New-Object System.Collections.Generic.List[string]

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

function Resolve-DefaultRealDir {
    param([string]$Sub)
    $parent = Split-Path -Parent $script:RepoRoot
    $candidates = @(
        (Join-Path $parent ('projects\汉化一切\tasks\expressvpn-14.4-windows\' + $Sub)),
        (Join-Path $parent ('汉化一切\tasks\expressvpn-14.4-windows\' + $Sub)),
        (Join-Path (Split-Path -Parent $parent) ('projects\汉化一切\tasks\expressvpn-14.4-windows\' + $Sub))
    )
    foreach ($c in $candidates) {
        if (Test-Path -LiteralPath $c -PathType Container) { return $c }
    }
    return $candidates[0]
}

# ---- Resolve inputs -------------------------------------------------------
if (-not $Exe) { $Exe = Get-InstallerCliExe }
$Exe = (Resolve-Path -LiteralPath $Exe).Path
if (-not $SampleDir) {
    if ($env:HANHUA_REAL_SAMPLE) { $SampleDir = $env:HANHUA_REAL_SAMPLE }
    else { $SampleDir = Resolve-DefaultRealDir -Sub 'source\pristine' }
}
if (-not $PackDir) {
    if ($env:HANHUA_REAL_PACK) { $PackDir = $env:HANHUA_REAL_PACK }
    else { $PackDir = Resolve-DefaultRealDir -Sub 'pack' }
}

Write-Host ''
Write-Host '=== 真实原始样本测试（仅临时沙箱；不触碰真实安装目录） ===' -ForegroundColor Cyan
Write-Host ("  CLI exe  ：" + $Exe)
Write-Host ("  样本目录 ：" + $SampleDir)

$script:PackPath = Get-ReferenceRccPath
$script:PackHash = Get-Sha256Hex -Path $script:PackPath
$sampleNames = @('expressvpn-client.exe', 'translations.rcc', 'data.json', 'clientsettings.json')
$sampleFiles = @{}
$missing = @()
foreach ($n in $sampleNames) {
    $p = Join-Path $SampleDir $n
    if (Test-Path -LiteralPath $p -PathType Leaf) { $sampleFiles[$n] = $p } else { $missing += $n }
}
if ($missing.Count -gt 0) {
    $msg = "找不到真实样本文件：$($missing -join ', ')（目录：$SampleDir）。请通过 -SampleDir 或环境变量 HANHUA_REAL_SAMPLE 指定合法取得的原始样本目录；本脚本不会下载任何 ExpressVPN 文件。"
    if ($AllowMissing) {
        Write-Host ("  [SKIP] " + $msg) -ForegroundColor Yellow
        exit 0
    }
    Write-Host ("  [ERROR] " + $msg) -ForegroundColor Red
    exit 2
}
$refPackData = Join-Path $PackDir 'expressvpn-data-zh.json'
$refOverride = Join-Path $PackDir 'modern_region_meta_override.json'
$haveRefPack = (Test-Path -LiteralPath $refPackData -PathType Leaf) -and (Test-Path -LiteralPath $refOverride -PathType Leaf)
Write-Host ("  参考 pack：" + $(if ($haveRefPack) { $PackDir + '（存在，将做语义对照）' } else { '<未找到，跳过 pack 语义对照>' }))

# ---- Build a temporary sandbox copy --------------------------------------
$work = if ($WorkRoot) {
    $b = Join-Path $WorkRoot ('hanhua-real-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Force -Path $b | Out-Null
    $b
} else { Join-Path $env:TEMP ('hanhua-real-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$install = Join-Path $work 'Program Files\ExpressVPN'
$appdata = Join-Path $work 'AppData\ExpressVPN'
$backup = Join-Path $work 'Backup Root\HanhuaEverything'
New-Item -ItemType Directory -Force -Path (Join-Path $install 'data'), $appdata | Out-Null
Copy-Item -LiteralPath $sampleFiles['expressvpn-client.exe'] -Destination (Join-Path $install 'expressvpn-client.exe') -Force
Copy-Item -LiteralPath $sampleFiles['translations.rcc'] -Destination (Join-Path $install 'translations.rcc') -Force
Copy-Item -LiteralPath $sampleFiles['data.json'] -Destination (Join-Path $install 'data\data.json') -Force
Copy-Item -LiteralPath $sampleFiles['clientsettings.json'] -Destination (Join-Path $appdata 'clientsettings.json') -Force

$exeFile = Join-Path $install 'expressvpn-client.exe'
$vi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($exeFile)
$version = '14.4.0+17595'
if (-not ($vi.FileMajorPart -eq 14 -and $vi.FileMinorPart -eq 4)) {
    Write-Host ("  [ERROR] 样本 exe 的文件版本为 " + $vi.FileVersion + "，不是 14.4.x；本工具仅支持 14.4.x，已停止。") -ForegroundColor Red
    exit 2
}
Write-Utf8NoBom -Path (Join-Path $install 'version.txt') -Text ($version + "`nExpressVPN`nexpressvpn-windows-x64-14.4.0.17595_release`n1796906399`n")

$fx = [pscustomobject]@{
    Root = $work; InstallDir = $install; AppDataDir = $appdata; BackupRoot = $backup; Version = $version
    ExePath = $exeFile; RccPath = (Join-Path $install 'translations.rcc'); DataPath = (Join-Path $install 'data\data.json')
    SettingsPath = (Join-Path $appdata 'clientsettings.json'); OverridePath = (Join-Path $install 'data\modern_region_meta_override.json')
    VersionPath = (Join-Path $install 'version.txt')
    BaselineDir = (Join-Path $backup 'baseline'); StatePath = (Join-Path $backup 'state.json')
}
$initial = Get-FixtureFileHashes -Fixture $fx
Write-Host ("  临时沙箱 ：" + $work)
Write-Host ("  样本 exe FileVersion：" + $vi.FileVersion + "；样本 exe SHA256：" + $initial.ExePath)
Write-Host ("  样本 data.json SHA256：" + $initial.DataPath + "（" + (Get-Item -LiteralPath $fx.DataPath).Length + " 字节）")

$sandboxArgs = @('--sandbox', '--install-dir', $fx.InstallDir, '--appdata-dir', $fx.AppDataDir, '--backup-root', $fx.BackupRoot, '--no-service', '--no-cli', '--no-launch')
$localized = $false
try {
    Write-Host ''
    Write-Host '=== 1. apply（沙箱） ===' -ForegroundColor Cyan
    $resultFile = Join-Path $work 'apply-result.json'
    $r = Invoke-InstallerCli -Exe $Exe -Arguments (@('--apply') + $sandboxArgs + @('--result-file', $resultFile)) -ResultFile $resultFile
    Check ($r.ExitCode -eq 0 -and $r.Result -ne $null -and $r.Result.success -eq $true) 'apply 退出码 0，result.success=true' ("exit=" + $r.ExitCode)
    if ($r.ExitCode -ne 0) {
        Write-Host $r.StdOut -ForegroundColor DarkYellow
        Write-Host $r.StdErr -ForegroundColor DarkYellow
        throw 'apply 失败，后续校验跳过'
    }
    $localized = $true

    # ---- exe patch ----
    # Read the pristine bytes from the source sample (the source is never modified).
    $pristineExe = [System.IO.File]::ReadAllBytes($sampleFiles['expressvpn-client.exe'])
    $oldLabel = [System.Text.Encoding]::Unicode.GetBytes('Suomeksi')
    $newLabel = [System.Text.Encoding]::Unicode.GetBytes('简体中文（中国）')
    $idx = Find-BytePattern -Data $pristineExe -Pattern $oldLabel
    $expected = [byte[]]$pristineExe.Clone()
    [Array]::Copy($newLabel, 0, $expected, $idx, $newLabel.Length)
    $expectedSha = Get-BytesSha256Hex -Bytes $expected
    $patchedExe = [System.IO.File]::ReadAllBytes($fx.ExePath)
    Check ((Get-Sha256Hex -Path $fx.ExePath) -eq $expectedSha) 'exe 等于“原始字节仅原位替换 16 字节标签”的独立期望（SHA256 一致）'
    Check ($patchedExe.Length -eq $pristineExe.Length) 'exe 文件大小不变'
    Check ((Get-PatternCount -Data $patchedExe -Pattern $oldLabel) -eq 0 -and (Get-PatternCount -Data $patchedExe -Pattern $newLabel) -eq 1) 'exe 中 Suomeksi=0 处、简体中文（中国）=1 处'
    $diffBytes = 0
    for ($i = 0; $i -lt $pristineExe.Length; $i++) { if ($pristineExe[$i] -ne $patchedExe[$i]) { $diffBytes++ } }
    Check ($diffBytes -eq 16) 'exe 仅有 16 个字节发生变化' ("diff=" + $diffBytes)

    # ---- rcc ----
    $packHash = Get-Sha256Hex -Path $script:PackPath
    Check ((Get-Sha256Hex -Path $fx.RccPath) -eq $packHash) ('translations.rcc 哈希等于仓库最小中文语言包（' + (Get-Item -LiteralPath $script:PackPath).Length + ' 字节）')
    Check ((Get-ChildItem -LiteralPath $fx.RccPath).Length -lt 200000) '安装后的 translations.rcc 为最小语言包（< 200KB，不含其他语言）'

    # ---- data.json ----
    $origData = Read-JsonFile -Path $sampleFiles['data.json']
    $newData = Read-JsonFile -Path $fx.DataPath
    $mapping = Get-PlaceNameMap
    $origTr = $origData.modernRegionMeta.translations
    $newTr = $newData.modernRegionMeta.translations
    $fiHits = 0
    $zhHits = 0
    $missingKeys = 0
    foreach ($np in $mapping.PSObject.Properties) {
        $ep = $newTr.PSObject.Properties[$np.Name]
        if ($null -eq $ep) { $missingKeys++; continue }
        if ($null -ne $ep.Value.PSObject.Properties['fi'] -and [string]::Equals([string]$ep.Value.fi, [string]$np.Value, [StringComparison]::Ordinal)) { $fiHits++ }
        if ($null -ne $ep.Value.PSObject.Properties['zh'] -and [string]::Equals([string]$ep.Value.zh, [string]$np.Value, [StringComparison]::Ordinal)) { $zhHits++ }
    }
    Check (@($newTr.PSObject.Properties).Count -eq 377) 'translations 共 377 条（原 270 条 + 补齐 107 条缺键）' ("count=" + @($newTr.PSObject.Properties).Count)
    Check ($fiHits -eq 377 -and $zhHits -eq 377 -and $missingKeys -eq 0) 'fi 槽与 zh 槽 377/377 命中映射表' ("fi=$fiHits zh=$zhHits missing=$missingKeys")

    $fieldDiffs = @()
    foreach ($p in $origData.PSObject.Properties) {
        if ($p.Name -eq 'modernRegionMeta') { continue }
        $np = $newData.PSObject.Properties[$p.Name]
        if ($null -eq $np -or -not (Test-JsonDeepEqual -A $p.Value -B $np.Value)) { $fieldDiffs += $p.Name }
    }
    Check ($fieldDiffs.Count -eq 0) 'data.json 的 modernRegionMeta 以外字段全部保留（深度比较）' ($fieldDiffs -join ',')
    Check ((Test-JsonDeepEqual -A $origData.modernRegionMeta.country_groups -B $newData.modernRegionMeta.country_groups) -and [string]$origData.modernRegionMeta.version -eq [string]$newData.modernRegionMeta.version) 'modernRegionMeta.country_groups / version 保留'

    $langDiffs = @()
    foreach ($tp in $origTr.PSObject.Properties) {
        $ne = $newTr.PSObject.Properties[$tp.Name]
        if ($null -eq $ne) { $langDiffs += ($tp.Name + ' (missing)'); continue }
        foreach ($lp in $tp.Value.PSObject.Properties) {
            if ($lp.Name -eq 'fi' -or $lp.Name -eq 'zh') { continue }
            $nl = $ne.Value.PSObject.Properties[$lp.Name]
            if ($null -eq $nl -or -not (Test-JsonDeepEqual -A $lp.Value -B $nl.Value)) { $langDiffs += ($tp.Name + '.' + $lp.Name) }
        }
    }
    Check ($langDiffs.Count -eq 0) '原有 270 条目的其他语言字段全部保留（da/de/es/fr/id/it/ja/ko/nl/no/pl/pt/ru/sv/th/tr 等）' ($langDiffs -join ',')
    $remain = @()
    foreach ($tp in $origTr.PSObject.Properties) {
        if ($null -eq $newTr.PSObject.Properties[$tp.Name]) { $remain += $tp.Name }
    }
    Check ($remain.Count -eq 0) '原有 270 条地名条目全部保留' ($remain -join ',')

    $overrideObj = Read-JsonFile -Path $fx.OverridePath
    Check (Test-JsonDeepEqual -A $overrideObj -B $newData.modernRegionMeta) 'modern_region_meta_override.json 与 data.json 的 modernRegionMeta 深度一致'

    if ($haveRefPack) {
        $refData = Read-JsonFile -Path $refPackData
        $refOv = Read-JsonFile -Path $refOverride
        Check (Test-JsonDeepEqual -A $newData -B $refData) '新 data.json 与已验证的参考 pack（expressvpn-data-zh.json）深度语义一致'
        Check (Test-JsonDeepEqual -A $overrideObj -B $refOv) '新 override 与参考 pack 的 modern_region_meta_override.json 深度语义一致'
    }

    # ---- settings ----
    $origSettings = Read-JsonFile -Path $sampleFiles['clientsettings.json']
    $newSettings = Read-JsonFile -Path $fx.SettingsPath
    $settingDiffs = @()
    foreach ($sp in $origSettings.PSObject.Properties) {
        if ($sp.Name -eq 'language') { continue }
        $nsp = $newSettings.PSObject.Properties[$sp.Name]
        if ($null -eq $nsp -or -not (Test-JsonDeepEqual -A $sp.Value -B $nsp.Value)) { $settingDiffs += $sp.Name }
    }
    Check ($newSettings.language -eq 'fi') 'clientsettings.json 的 language 变为 fi' ("language=" + $newSettings.language)
    Check ($settingDiffs.Count -eq 0 -and @($newSettings.PSObject.Properties).Count -eq @($origSettings.PSObject.Properties).Count) 'clientsettings.json 其他字段保持不变' ($settingDiffs -join ',')

    # ---- baseline / state ----
    Check ((Get-Sha256Hex -Path (Join-Path $fx.BaselineDir 'expressvpn-client.exe')) -eq $initial.ExePath -and (Get-Sha256Hex -Path (Join-Path $fx.BaselineDir 'data.json')) -eq $initial.DataPath -and (Get-Sha256Hex -Path (Join-Path $fx.BaselineDir 'translations.rcc')) -eq $initial.RccPath -and (Get-Sha256Hex -Path (Join-Path $fx.BaselineDir 'clientsettings.json')) -eq $initial.SettingsPath) 'baseline 保存了真实样本的原始 4 个文件（哈希一致）'
    $bm = Read-JsonFile -Path (Join-Path $fx.BaselineDir 'manifest.json')
    Check ($bm.version -eq $version -and $bm.files.PSObject.Properties['data.json'].Value.sha256 -eq $initial.DataPath) 'baseline manifest 记录样本版本与原始哈希'
    $state = Read-JsonFile -Path $fx.StatePath
    Check ($state.localized -eq $true -and $state.lastAction -eq 'apply' -and $state.version -eq $version -and $state.hashes.'data.json' -eq (Get-Sha256Hex -Path $fx.DataPath)) 'state.json 记录 localized=true、版本与当前 data.json 哈希'

    $statusFile = Join-Path $work 'status.json'
    $rs = Invoke-InstallerCli -Exe $Exe -Arguments (@('--status') + $sandboxArgs + @('--result-file', $statusFile)) -ResultFile $statusFile
    Check ($rs.ExitCode -eq 0 -and $rs.Result.details.localized -eq $true -and $rs.Result.details.fiCoverage -eq 377 -and $rs.Result.details.zhCoverage -eq 377) '--status 报告已汉化且 fi/zh 覆盖 377/377'

    Write-Host ''
    Write-Host '=== 1b. 同进程再次只读状态与外部 Python 校验提示 ===' -ForegroundColor Cyan
    Write-Host ("  apply 结果 JSON：" + $resultFile)
    Write-Host ("  新 data.json 大小：" + (Get-Item -LiteralPath $fx.DataPath).Length + " 字节；SHA256=" + (Get-Sha256Hex -Path $fx.DataPath))

    Write-Host ''
    Write-Host '=== 2. restore（沙箱） ===' -ForegroundColor Cyan
    $restoreResult = Join-Path $work 'restore-result.json'
    $rr = Invoke-InstallerCli -Exe $Exe -Arguments (@('--restore') + $sandboxArgs + @('--result-file', $restoreResult)) -ResultFile $restoreResult
    Check ($rr.ExitCode -eq 0 -and $rr.Result -ne $null -and $rr.Result.success -eq $true) 'restore 退出码 0，result.success=true' ("exit=" + $rr.ExitCode)
    if ($rr.ExitCode -ne 0) {
        Write-Host $rr.StdOut -ForegroundColor DarkYellow
        Write-Host $rr.StdErr -ForegroundColor DarkYellow
        throw 'restore 失败'
    }
    $final = Get-FixtureFileHashes -Fixture $fx
    Check ($final.ExePath -eq $initial.ExePath -and $final.RccPath -eq $initial.RccPath -and $final.DataPath -eq $initial.DataPath -and $final.SettingsPath -eq $initial.SettingsPath) 'restore 后 exe / translations.rcc / data.json / clientsettings.json 哈希与原始样本完全一致'
    Check ($final.OverridePath -eq '<missing>' -and -not (Test-Path -LiteralPath $fx.OverridePath)) 'restore 后 modern_region_meta_override.json 已删除'
    Check ((Get-Sha256Hex -Path $fx.ExePath) -eq $initial.ExePath) 'restore 后 exe 与原始样本逐字节一致（SHA256 相同）'
    $state2 = Read-JsonFile -Path $fx.StatePath
    Check ($state2.localized -eq $false -and $state2.lastAction -eq 'restore' -and $state2.hashes.'data.json' -eq $initial.DataPath) 'state.json 反映已还原（localized=false、lastAction=restore、原始 data 哈希）'
    Check ((Get-Sha256Hex -Path (Join-Path $fx.BaselineDir 'expressvpn-client.exe')) -eq $initial.ExePath) 'restore 后 baseline 仍保留且与原始样本一致'
}
catch {
    if ($_.Exception.Message -notmatch 'apply 失败|restore 失败') {
        $script:Fail++
        $script:Failures.Add('脚本异常：' + $_.Exception.Message) | Out-Null
        Write-Host ("  [FAIL] 脚本异常：" + $_.Exception.Message) -ForegroundColor Red
    }
}
finally {
    Write-Host ''
    Write-Host ('================ 真实样本测试汇总：通过 ' + $script:Pass + ' 项，失败 ' + $script:Fail + ' 项 ================') -ForegroundColor $(if ($script:Fail -eq 0 -and $localized) { 'Green' } else { 'Red' })
    if ($script:Fail -gt 0) {
        foreach ($f in $script:Failures) { Write-Host ('  - ' + $f) -ForegroundColor Red }
    }
    if ($KeepTemp) {
        Write-Host ('临时沙箱已保留（请勿提交到仓库）：' + $work) -ForegroundColor Yellow
    }
    else {
        try { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction Stop } catch { Write-Host ('清理临时沙箱失败（可手动删除）：' + $work) -ForegroundColor Yellow }
    }
}
if ($script:Fail -eq 0 -and $localized) { exit 0 } else { exit 1 }
