#requires -Version 5.1
<#
.SYNOPSIS
    编译「ExpressVPN 中文助手」安装器（C# WinForms / .NET Framework 4.8）。

.DESCRIPTION
    只使用 Windows 自带的 .NET Framework 4.8 csc.exe 与内置资源，不需要 Python/Node 运行时。
    产物输出到 installer/dist/：
      * ExpressVPN-中文助手-v<版本>.exe      图形界面主程序，清单 requireAdministrator（UAC）
      * ExpressVPN-中文助手-cli-v<版本>.exe  控制台/自动化构建，清单 asInvoker（不弹 UAC；沙箱测试用它）
    两个 exe 共享同一套源码、资源、图标与版本信息，仅清单与子系统不同。

    build.ps1 从仓库相对位置读取：
      packages/expressvpn-zh/locales/translations.rcc  （最小中文语言包，构建时嵌入，不复制进 installer/）
      packages/expressvpn-zh/data/place_names_zh.json  （377 条中文地名词典）
      installer/scripts/apply-data.ps1                 （数据步骤，必须为 UTF-8 with BOM）
      installer/assets/{icon.ico,logo.png,qr-trc20.png}（由 tools/make-assets.py 预生成）

.PARAMETER Clean
    先删除 installer/dist 再构建。

.PARAMETER RegenerateAssets
    构建前用 Python + Pillow + qrcode 重新生成图标/Logo/二维码（可选，正常运行构建不需要）。

.PARAMETER Python
    -RegenerateAssets 时使用的 Python 可执行文件；默认依次尝试 python、py -3。

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1 -Clean
    python installer\tools\make-assets.py
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1 -RegenerateAssets
#>
[CmdletBinding()]
param(
    [switch]$Clean,
    [switch]$RegenerateAssets,
    [string]$Python = ''
)

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$Repo = Split-Path -Parent $Root
$Src = Join-Path $Root 'src'
$Dist = Join-Path $Root 'dist'
$Obj = Join-Path $Root 'obj'
$Assets = Join-Path $Root 'assets'
$Scripts = Join-Path $Root 'scripts'
$Version = '1.0.0'
$Csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

function Write-Step([string]$Text) { Write-Host ("==> " + $Text) -ForegroundColor Cyan }
function Fail([string]$Text) { throw $Text }

if (-not (Test-Path -LiteralPath $Csc -PathType Leaf)) {
    Fail "找不到 .NET Framework 4.8 的 csc.exe：$Csc。本构建需要 Windows 自带的 .NET Framework 4.x（4.8 最佳）。"
}
Write-Step "编译器：$Csc"
Write-Host ("    " + ((& $Csc -help 2>&1 | Select-Object -First 1) -join ''))

# ---------------------------------------------------------------------------
# Optional asset regeneration (build-time only; the installer never needs Python)
# ---------------------------------------------------------------------------
if ($RegenerateAssets) {
    Write-Step '重新生成图标 / Logo / 二维码（Python + Pillow + qrcode）'
    $pythonExe = $Python
    $pythonPrefix = @()
    if ([string]::IsNullOrWhiteSpace($pythonExe)) {
        $cmd = Get-Command 'python' -ErrorAction SilentlyContinue
        if ($cmd) { $pythonExe = $cmd.Source }
        else {
            $cmd = Get-Command 'py' -ErrorAction SilentlyContinue
            if ($cmd) { $pythonExe = $cmd.Source; $pythonPrefix = @('-3') }
        }
    }
    if ([string]::IsNullOrWhiteSpace($pythonExe)) { Fail '未找到 Python。请安装 Python + Pillow + qrcode，或手动运行 installer/tools/make-assets.py 后再构建。' }
    $genArgs = @()
    $genArgs += $pythonPrefix
    $genArgs += (Join-Path $Root 'tools\make-assets.py')
    $oldPref = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    & $pythonExe @genArgs
    $genCode = $LASTEXITCODE
    $ErrorActionPreference = $oldPref
    if ($genCode -ne 0) { Fail "make-assets.py 执行失败（退出码 $genCode）。" }
}

# ---------------------------------------------------------------------------
# Inputs
# ---------------------------------------------------------------------------
$rcc = Join-Path $Repo 'packages\expressvpn-zh\locales\translations.rcc'
$names = Join-Path $Repo 'packages\expressvpn-zh\data\place_names_zh.json'
$script = Join-Path $Scripts 'apply-data.ps1'
$qr = Join-Path $Assets 'qr-trc20.png'
$logo = Join-Path $Assets 'logo.png'
$icon = Join-Path $Assets 'icon.ico'
$manifestGui = Join-Path $Root 'app.manifest'
$manifestCli = Join-Path $Root 'app-asinvoker.manifest'

$required = [ordered]@{
    '最小中文语言包 translations.rcc' = $rcc
    '377 条中文地名词典 place_names_zh.json' = $names
    '数据步骤脚本 apply-data.ps1' = $script
    '二维码素材 qr-trc20.png' = $qr
    'Logo 素材 logo.png' = $logo
    '图标素材 icon.ico' = $icon
    'GUI 清单 app.manifest' = $manifestGui
    'CLI 清单 app-asinvoker.manifest' = $manifestCli
    '源码目录 src' = $Src
}
foreach ($entry in $required.GetEnumerator()) {
    if (-not (Test-Path -LiteralPath $entry.Value)) {
        Fail ("缺少" + $entry.Key + "：" + $entry.Value + "。请确认在完整仓库中运行本脚本；图标/二维码可用 python installer\tools\make-assets.py 重新生成。")
    }
}

# The data script contains Chinese text and is run by Windows PowerShell 5.1; it must carry a UTF-8 BOM.
$scriptBytes = [System.IO.File]::ReadAllBytes($script)
if (-not ($scriptBytes.Length -ge 3 -and $scriptBytes[0] -eq 0xEF -and $scriptBytes[1] -eq 0xBB -and $scriptBytes[2] -eq 0xBF)) {
    Fail 'installer\scripts\apply-data.ps1 必须保存为 UTF-8 with BOM（Windows PowerShell 5.1 的解析要求）。请用 UTF-8 BOM 重新保存后再构建。'
}
$namesObj = [System.IO.File]::ReadAllText($names, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
$namesCount = @($namesObj.names.PSObject.Properties).Count
if ($namesCount -ne 377) { Fail "中文地名词典应为 377 条，实际 $namesCount 条：$names" }

# ---------------------------------------------------------------------------
# Output directory + generated build info
# ---------------------------------------------------------------------------
if ($Clean -and (Test-Path -LiteralPath $Dist)) {
    Write-Step '清理 dist/'
    Remove-Item -LiteralPath $Dist -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $Dist | Out-Null
New-Item -ItemType Directory -Force -Path $Obj | Out-Null

$buildInfoPath = Join-Path $Obj 'BuildInfo.g.cs'
$buildDate = (Get-Date).ToString('yyyy-MM-dd')
$buildInfo = @"
// <auto-generated> by installer/build.ps1 - do not edit. </auto-generated>
using System.Reflection;
[assembly: AssemblyTitle("ExpressVPN 中文助手")]
[assembly: AssemblyDescription("ExpressVPN 14.4.x 简体中文助手（非官方开源工具）")]
[assembly: AssemblyProduct("ExpressVPN 中文助手")]
[assembly: AssemblyCompany("汉化一切 开源项目")]
[assembly: AssemblyCopyright("开源社区项目 · 非官方工具 · 与 ExpressVPN 官方无关")]
[assembly: AssemblyVersion("$Version.0")]
[assembly: AssemblyFileVersion("$Version.0")]
[assembly: AssemblyInformationalVersion("$Version")]
namespace HanhuaInstaller
{
    internal static class BuildInfo
    {
        public const string Version = "$Version";
        public const string BuildDate = "$buildDate";
    }
}
"@
[System.IO.File]::WriteAllText($buildInfoPath, $buildInfo, (New-Object System.Text.UTF8Encoding($false)))

$sourceFiles = @(Get-ChildItem -LiteralPath $Src -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
if ($sourceFiles.Count -eq 0) { Fail "源码目录没有 .cs 文件：$Src" }
$sourceFiles += $buildInfoPath

$commonArgs = @(
    '/nologo',
    '/utf8output',
    '/codepage:65001',
    '/optimize+',
    '/debug-',
    '/platform:anycpu',
    '/warn:4',
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.ServiceProcess.dll',
    '/reference:System.Web.Extensions.dll'
)
$resourceArgs = @(
    "/resource:$rcc,Hanhua.Translations.rcc",
    "/resource:$names,Hanhua.PlaceNames.json",
    "/resource:$script,Hanhua.ApplyData.ps1",
    "/resource:$qr,Hanhua.Qr.png",
    "/resource:$logo,Hanhua.Logo.png",
    "/resource:$icon,Hanhua.Icon.ico"
)

$guiName = "ExpressVPN-中文助手-v$Version.exe"
$cliName = "ExpressVPN-中文助手-cli-v$Version.exe"
$guiOut = Join-Path $Dist $guiName
$cliOut = Join-Path $Dist $cliName

function Invoke-Csc {
    param(
        [Parameter(Mandatory = $true)][string]$Output,
        [Parameter(Mandatory = $true)][string[]]$Arguments
    )
    if (Test-Path -LiteralPath $Output) { Remove-Item -LiteralPath $Output -Force }
    $oldPref = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $outputLines = @(& $Csc @Arguments 2>&1 | ForEach-Object { [string]$_ })
    $code = $LASTEXITCODE
    $ErrorActionPreference = $oldPref
    if ($outputLines.Count -gt 0) { $outputLines | ForEach-Object { Write-Host ("    " + $_) } }
    if ($code -ne 0 -or -not (Test-Path -LiteralPath $Output -PathType Leaf)) {
        Fail "csc 编译失败（退出码 $code）：$Output"
    }
}

Write-Step '编译图形界面主程序（target:winexe，清单 requireAdministrator）'
$guiArgs = @('/target:winexe', "/out:$guiOut", "/win32icon:$icon", "/win32manifest:$manifestGui") + $commonArgs + $resourceArgs + $sourceFiles
Invoke-Csc -Output $guiOut -Arguments $guiArgs

Write-Step '编译命令行/自动化构建（target:exe，清单 asInvoker，符号 CLI_BUILD）'
$cliArgs = @('/target:exe', '/define:CLI_BUILD', "/out:$cliOut", "/win32icon:$icon", "/win32manifest:$manifestCli") + $commonArgs + $resourceArgs + $sourceFiles
Invoke-Csc -Output $cliOut -Arguments $cliArgs

# ---------------------------------------------------------------------------
# Post-build sanity checks: manifest, embedded resources, hashes
# ---------------------------------------------------------------------------
Write-Step '校验清单与嵌入资源'
$latin = [System.Text.Encoding]::ASCII
$guiBytes = [System.IO.File]::ReadAllBytes($guiOut)
$cliBytes = [System.IO.File]::ReadAllBytes($cliOut)
$guiText = $latin.GetString($guiBytes)
$cliText = $latin.GetString($cliBytes)
if ($guiText.IndexOf('requireAdministrator', [System.StringComparison]::Ordinal) -lt 0) { Fail '主程序清单中未找到 requireAdministrator。' }
if ($guiText.IndexOf('asInvoker', [System.StringComparison]::Ordinal) -ge 0) { Fail '主程序清单中不应出现 asInvoker。' }
if ($cliText.IndexOf('asInvoker', [System.StringComparison]::Ordinal) -lt 0) { Fail 'CLI 清单中未找到 asInvoker。' }
if ($cliText.IndexOf('requireAdministrator', [System.StringComparison]::Ordinal) -ge 0) { Fail 'CLI 清单中不应出现 requireAdministrator。' }
foreach ($needle in 'Hanhua.Translations.rcc', 'Hanhua.PlaceNames.json', 'Hanhua.ApplyData.ps1', 'Hanhua.Qr.png', 'Hanhua.Logo.png', 'Hanhua.Icon.ico') {
    if ($guiText.IndexOf($needle, [System.StringComparison]::Ordinal) -lt 0) { Fail "主程序缺少嵌入资源：$needle" }
    if ($cliText.IndexOf($needle, [System.StringComparison]::Ordinal) -lt 0) { Fail "CLI 构建缺少嵌入资源：$needle" }
}
Write-Host '    清单：GUI=requireAdministrator ✔  CLI=asInvoker ✔'
Write-Host '    嵌入资源：RCC / 377 条词典 / apply-data.ps1 / 二维码 / Logo / 图标 ✔'

$sumLines = @()
foreach ($file in @($guiOut, $cliOut)) {
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    $item = Get-Item -LiteralPath $file
    $sumLines += ("{0} *{1}" -f $hash, $item.Name)
    Write-Host ("    {0}  {1:N0} 字节  SHA256={2}" -f $item.Name, $item.Length, $hash)
}
[System.IO.File]::WriteAllText((Join-Path $Dist 'SHA256SUMS.txt'), (($sumLines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))

Write-Step '构建完成'
Write-Host ("    GUI 主程序：$guiOut")
Write-Host ("    CLI 构建  ：$cliOut")
Write-Host ("    校验文件  ：" + (Join-Path $Dist 'SHA256SUMS.txt'))
Write-Host '    下一步：powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\smoke.ps1'
exit 0
