#requires -Version 5.1
<#
.SYNOPSIS
    UI 自检：启动安装器的只读自检模式（--self-check），验证三页界面控件并保存截图与 selfcheck.json。

.DESCRIPTION
    * 默认：在临时目录创建合成夹具并 apply（沙箱），再用该夹具作为只读预览状态运行 --self-check，
      输出 01-home.png / 02-split.png / 03-about.png 与 selfcheck.json 到 -OutDir（默认 installer\docs\screenshots）。
      这样截图内容完全确定，不会暴露本机真实安装状态。
    * -RealState：不加 --sandbox，只读读取本机真实 ExpressVPN 状态做界面自检（不会修改任何文件；
      非管理员运行时 data.json 可能因 ACL 无法读取，界面会如实显示“需要管理员权限读取”）。
      默认输出到 installer\docs\screenshots\real-readonly。
    * 自检模式中所有安装/还原/分流操作按钮的点击处理都被禁用，只读取状态，不写入真实目录。
    * 使用 asInvoker 的 CLI 构建启动界面自检，因此不会弹出 UAC；主程序 GUI 构建与 CLI 构建使用同一套 UI 源码。

.PARAMETER Exe
    可选：CLI exe（默认 installer\dist 下最新的 cli 构建）。

.PARAMETER OutDir
    截图与报告输出目录（默认 installer\docs\screenshots 或 real-readonly 子目录）。

.PARAMETER RealState
    读取本机真实 ExpressVPN 的只读状态（不建夹具、不 apply）。

.PARAMETER HoldMs
    自检通过后额外停留显示的毫秒数（用于人工/CUA 截图观察；默认 0）。

.PARAMETER KeepTemp
    保留合成夹具临时目录（仅默认模式）。

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\ui-selfcheck.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\ui-selfcheck.ps1 -RealState
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\ui-selfcheck.ps1 -HoldMs 8000
#>
[CmdletBinding()]
param(
    [string]$Exe = '',
    [string]$OutDir = '',
    [switch]$RealState,
    [int]$HoldMs = 0,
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

if (-not $Exe) { $Exe = Get-InstallerCliExe }
$Exe = (Resolve-Path -LiteralPath $Exe).Path
if (-not $OutDir) {
    if ($RealState) { $OutDir = Join-Path $script:InstallerRoot 'docs\screenshots\real-readonly' }
    else { $OutDir = Join-Path $script:InstallerRoot 'docs\screenshots' }
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path -LiteralPath $OutDir).Path
$work = if ($WorkRoot) {
    $b = Join-Path $WorkRoot ('hanhua-ui-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Force -Path $b | Out-Null
    $b
} else { Join-Path $env:TEMP ('hanhua-ui-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }

Write-Host ''
Write-Host '=== UI 自检（只读界面；不执行安装/还原/分流写入） ===' -ForegroundColor Cyan
Write-Host ("  CLI exe ：" + $Exe)
Write-Host ("  输出目录：" + $OutDir)
Write-Host ("  模式    ：" + $(if ($RealState) { '读取本机真实状态（只读）' } else { '合成夹具沙箱预览' }))

try {
    $argsList = @('--self-check')
    if ($RealState) {
        Write-Host '  提示：非管理员运行时 data.json 可能显示“需要管理员权限读取”，这是预期的只读限制。'
    }
    else {
        $fx = New-SyntheticFixture -Root (Join-Path $work '沙箱 界面')
        Write-Host ("  夹具目录：" + $fx.Root)
        $applyResult = Join-Path $work 'apply-result.json'
        $applyArgs = @('--apply', '--sandbox', '--install-dir', $fx.InstallDir, '--appdata-dir', $fx.AppDataDir, '--backup-root', $fx.BackupRoot, '--no-service', '--no-cli', '--no-launch', '--result-file', $applyResult)
        $ra = Invoke-InstallerCli -Exe $Exe -Arguments $applyArgs -ResultFile $applyResult
        Check ($ra.ExitCode -eq 0 -and $ra.Result -ne $null -and $ra.Result.success -eq $true) '夹具 apply（沙箱）成功，用作“已汉化”预览状态' ("exit=" + $ra.ExitCode)
        if ($ra.ExitCode -ne 0) {
            Write-Host $ra.StdOut -ForegroundColor DarkYellow
            throw '夹具 apply 失败，无法继续 UI 自检'
        }
        $argsList += @('--sandbox', '--install-dir', $fx.InstallDir, '--appdata-dir', $fx.AppDataDir, '--backup-root', $fx.BackupRoot)
    }
    $argsList += @('--screenshot-dir', $OutDir)
    if ($HoldMs -gt 0) { $argsList += @('--ui-hold-ms', [string]$HoldMs) }

    $r = Invoke-InstallerCli -Exe $Exe -Arguments $argsList -TimeoutMs 180000
    Check ($r.ExitCode -eq 0) '--self-check 退出码 0' ("exit=" + $r.ExitCode)
    if ($r.ExitCode -ne 0) {
        Write-Host $r.StdOut -ForegroundColor DarkYellow
        Write-Host $r.StdErr -ForegroundColor DarkYellow
    }
    foreach ($line in ($r.StdOut -split "`r?`n")) {
        if ($line.Trim().Length -gt 0) { Write-Host ("  " + $line.Trim()) }
    }

    # Sanitize machine-specific paths before the report is kept in docs/ (public repo):
    # temp fixture paths -> %TEMP%, user profile -> %USERPROFILE%, screenshot paths -> file names.
    # The report is JSON text, so paths appear with doubled backslashes; replace both forms.
    $reportPathForSanitize = Join-Path $OutDir 'selfcheck.json'
    if (Test-Path -LiteralPath $reportPathForSanitize -PathType Leaf) {
        $rawReport = Read-Utf8Text -Path $reportPathForSanitize
        $replacements = @(
            @(($OutDir + '\'), ''),
            @($work, '%TEMP%\hanhua-ui-fixture'),
            @($env:TEMP, '%TEMP%'),
            @($env:LOCALAPPDATA, '%LOCALAPPDATA%'),
            @($env:APPDATA, '%APPDATA%'),
            @($env:USERPROFILE, '%USERPROFILE%')
        )
        foreach ($pair in $replacements) {
            $old = [string]$pair[0]
            $new = [string]$pair[1]
            if ([string]::IsNullOrEmpty($old)) { continue }
            $rawReport = $rawReport.Replace($old.Replace('\', '\\'), $new.Replace('\', '\\'))
            $rawReport = $rawReport.Replace($old, $new)
        }
        Write-Utf8NoBom -Path $reportPathForSanitize -Text $rawReport
    }

    $reportPath = Join-Path $OutDir 'selfcheck.json'
    Check (Test-Path -LiteralPath $reportPath -PathType Leaf) '已写出 selfcheck.json'
    $report = $null
    if (Test-Path -LiteralPath $reportPath -PathType Leaf) { $report = Read-JsonFile -Path $reportPath }
    if ($report) {
        Check ($report.ok -eq $true) 'selfcheck.json 报告 ok=true'
        Check ([string]$report.ui -match 'WinForms') ('UI 技术：' + $report.ui)
        Check ($report.sandboxPreview -eq (-not $RealState)) ('预览模式与参数一致（sandboxPreview=' + $report.sandboxPreview + '）')
        $failedChecks = @($report.checks | Where-Object { $_ -notlike 'PASS *' })
        Check ($failedChecks.Count -eq 0 -and @($report.checks).Count -ge 15) ('界面自检项全部通过（' + @($report.checks).Count + ' 项）')
        Write-Host ("  窗口：" + $report.window.width + "×" + $report.window.height + "，客户区 " + $report.window.clientWidth + "×" + $report.window.clientHeight + "，DPI=" + $report.window.dpiX + "，按钮字高=" + $report.window.buttonFontHeight + "px，日志字高=" + $report.window.logFontHeight + "px")
        Write-Host ("  布局：homeRoot=" + $report.layout.homeRoot + " splitRoot=" + $report.layout.splitRoot + " logCard=" + $report.layout.logCard + " txtSplitApps=" + $report.layout.txtSplitApps + " lblSplitHint=" + $report.layout.lblSplitHint)
        foreach ($name in '01-home.png', '02-split.png', '03-about.png') {
            $p = Join-Path $OutDir $name
            $okPng = $false
            $len = 0
            if (Test-Path -LiteralPath $p -PathType Leaf) {
                $len = (Get-Item -LiteralPath $p).Length
                $bytes = [System.IO.File]::ReadAllBytes($p)
                $okPng = ($bytes.Length -gt 8 -and $bytes[0] -eq 0x89 -and $bytes[1] -eq 0x50 -and $bytes[2] -eq 0x4E -and $bytes[3] -eq 0x47)
            }
            Check ($okPng -and $len -gt 8000) ('截图有效：' + $name + '（' + $len + ' 字节）')
        }
        if ($RealState) {
            Write-Host ("  只读状态：exe=" + $report.status.exeState + "，汉化状态=" + $report.status.stateText + "，dataReadable=" + $report.status.dataReadable + "，split.available=" + $report.split.available)
        }
        else {
            Check ($report.status.localized -eq $true -and $report.status.fiCoverage -eq 377) '预览状态显示为已汉化且中文地名 377/377'
        }
    }
}
catch {
    $script:Fail++
    $script:Failures.Add('脚本异常：' + $_.Exception.Message) | Out-Null
    Write-Host ("  [FAIL] 脚本异常：" + $_.Exception.Message) -ForegroundColor Red
}
finally {
    Write-Host ''
    Write-Host ('================ UI 自检汇总：通过 ' + $script:Pass + ' 项，失败 ' + $script:Fail + ' 项 ================') -ForegroundColor $(if ($script:Fail -eq 0) { 'Green' } else { 'Red' })
    if ($script:Fail -gt 0) {
        foreach ($f in $script:Failures) { Write-Host ('  - ' + $f) -ForegroundColor Red }
    }
    if ($KeepTemp -and -not $RealState) { Write-Host ('临时夹具已保留：' + $work) -ForegroundColor Yellow }
    elseif (-not $RealState) {
        try { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction Stop } catch { Write-Host ('清理临时夹具失败（可手动删除）：' + $work) -ForegroundColor Yellow }
    }
}
if ($script:Fail -eq 0) { exit 0 } else { exit 1 }
