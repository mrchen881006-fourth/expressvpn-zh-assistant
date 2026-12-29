#requires -Version 5.1
<#
    apply-data.ps1 - data step of the "ExpressVPN 中文助手" installer.

    This script is embedded into the installer exe and extracted to a temporary
    directory at runtime. It is executed with Windows PowerShell 5.1 (the OS
    built-in shell) and inherits the installer's (elevated) identity. It never
    downloads anything and never touches the real ExpressVPN installation on
    its own; all paths come from a UTF-8 job file:

        powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass ^
            -File apply-data.ps1 -JobFile <job.json>

    job.json:
    {
      "mode": "Apply" | "Verify" | "SetLanguage",
      "dataFile": "...\\data\\data.json",
      "overrideFile": "...\\data\\modern_region_meta_override.json",
      "namesFile": "...\\place_names_zh.json",
      "settingsFile": "...\\clientsettings.json",
      "originalDataFile": "...\\<pre-apply snapshot>\\data.json",
      "originalSettingsFile": "...\\<pre-apply snapshot>\\clientsettings.json",
      "resultFile": "...\\result.json"
    }

    Modes
      Apply        Update modernRegionMeta.translations with all 377 Chinese
                   names (fi + zh slots, missing keys added as {fi, zh}),
                   preserve every other field/language, then write the override.
      Verify       Verify 377/377 fi + zh coverage, override sync, and that
                   everything except the allowed translation slots is identical
                   to the pre-apply snapshot (originalDataFile / settingsFile).
      SetLanguage  Set clientsettings.json "language" to "fi" (the slot whose
                   visible label the installer patches to 简体中文（中国）).

    Exit code 0 = ok, 1 = failure. A compact JSON result is always written to
    resultFile (when supplied). JSON files are UTF-8 without BOM; writes are
    atomic (temp file in the same directory + replace/move).
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$JobFile
)

$ErrorActionPreference = 'Stop'
$script:Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$script:Result = [ordered]@{ ok = $false; mode = ''; error = ''; errors = @() }
$script:ResultFile = $null
$script:ExpectedNames = 377

try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }

function Read-Utf8Text {
    param([Parameter(Mandatory = $true)][string]$Path)
    if (-not [System.IO.File]::Exists($Path)) {
        throw "找不到文件：$Path"
    }
    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

function Read-JsonFile {
    param([Parameter(Mandatory = $true)][string]$Path)
    $raw = Read-Utf8Text -Path $Path
    return (ConvertFrom-Json -InputObject $raw)
}

function Write-AtomicText {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$Text
    )
    $dir = [System.IO.Path]::GetDirectoryName($Path)
    if (-not [string]::IsNullOrEmpty($dir) -and -not [System.IO.Directory]::Exists($dir)) {
        [System.IO.Directory]::CreateDirectory($dir) | Out-Null
    }
    $tmp = Join-Path $dir ('.' + [System.IO.Path]::GetFileName($Path) + '.' + [Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [System.IO.File]::WriteAllText($tmp, $Text, $script:Utf8NoBom)
        if ([System.IO.File]::Exists($Path)) {
            $attrs = [System.IO.File]::GetAttributes($Path)
            if (($attrs -band [System.IO.FileAttributes]::ReadOnly) -ne 0) {
                [System.IO.File]::SetAttributes($Path, ($attrs -band (-bnot [System.IO.FileAttributes]::ReadOnly)))
            }
            try {
                # [NullString]::Value passes a true NULL ('' is not a legal backup path).
                [System.IO.File]::Replace($tmp, $Path, [NullString]::Value)
            }
            catch [System.PlatformNotSupportedException] {
                [System.IO.File]::Copy($tmp, $Path, $true)
                [System.IO.File]::Delete($tmp)
            }
        }
        else {
            [System.IO.File]::Move($tmp, $Path)
        }
    }
    finally {
        if ([System.IO.File]::Exists($tmp)) {
            try { [System.IO.File]::Delete($tmp) } catch { }
        }
    }
}

function ConvertTo-CompactJson {
    param([Parameter(Mandatory = $true)]$Object)
    return (ConvertTo-Json -InputObject $Object -Depth 100 -Compress)
}

function Get-FileSha256 {
    param([Parameter(Mandatory = $true)][string]$Path)
    return (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant()
}

function Test-IsJsonObject {
    param($Value)
    return ($null -ne $Value -and $Value -is [System.Management.Automation.PSCustomObject])
}

function Test-JsonEqual {
    param($A, $B)
    if ($null -eq $A -and $null -eq $B) { return $true }
    if ($null -eq $A -or $null -eq $B) { return $false }

    $aIsObj = $A -is [System.Management.Automation.PSCustomObject]
    $bIsObj = $B -is [System.Management.Automation.PSCustomObject]
    if ($aIsObj -or $bIsObj) {
        if (-not ($aIsObj -and $bIsObj)) { return $false }
        $pa = @($A.PSObject.Properties)
        $pb = @($B.PSObject.Properties)
        if ($pa.Count -ne $pb.Count) { return $false }
        foreach ($p in $pa) {
            $q = $B.PSObject.Properties[$p.Name]
            if ($null -eq $q) { return $false }
            if (-not (Test-JsonEqual -A $p.Value -B $q.Value)) { return $false }
        }
        return $true
    }

    $aIsList = $A -is [System.Collections.IList]
    $bIsList = $B -is [System.Collections.IList]
    if ($aIsList -or $bIsList) {
        if (-not ($aIsList -and $bIsList)) { return $false }
        if ($A.Count -ne $B.Count) { return $false }
        for ($i = 0; $i -lt $A.Count; $i++) {
            if (-not (Test-JsonEqual -A $A[$i] -B $B[$i])) { return $false }
        }
        return $true
    }

    $aIsString = $A -is [string]
    $bIsString = $B -is [string]
    if ($aIsString -or $bIsString) {
        if (-not ($aIsString -and $bIsString)) { return $false }
        return [string]::Equals([string]$A, [string]$B, [System.StringComparison]::Ordinal)
    }

    $aIsBool = $A -is [bool]
    $bIsBool = $B -is [bool]
    if ($aIsBool -or $bIsBool) {
        if (-not ($aIsBool -and $bIsBool)) { return $false }
        return ([bool]$A -eq [bool]$B)
    }

    try { return ([decimal]$A -eq [decimal]$B) }
    catch { return ([string]$A -ceq [string]$B) }
}

function Read-Names {
    param([Parameter(Mandatory = $true)][string]$Path)
    $obj = Read-JsonFile -Path $Path
    if (-not (Test-IsJsonObject $obj) -or -not (Test-IsJsonObject $obj.names)) {
        throw "中文地名词典结构异常（缺少 names 对象）：$Path"
    }
    $names = $obj.names
    $props = @($names.PSObject.Properties)
    if ($props.Count -ne $script:ExpectedNames) {
        throw "中文地名词典应有 $($script:ExpectedNames) 条，实际 $($props.Count) 条：$Path"
    }
    foreach ($p in $props) {
        if ([string]::IsNullOrWhiteSpace([string]$p.Value)) {
            throw "中文地名词典存在空译文：$($p.Name)"
        }
    }
    return $names
}

function Get-Translations {
    param([Parameter(Mandatory = $true)]$Data)
    if (-not (Test-IsJsonObject $Data)) { throw 'data.json 顶层不是 JSON 对象。' }
    $metaProp = $Data.PSObject.Properties['modernRegionMeta']
    if ($null -eq $metaProp -or -not (Test-IsJsonObject $metaProp.Value)) {
        throw 'data.json 缺少 modernRegionMeta 对象。'
    }
    $meta = $metaProp.Value
    $trProp = $meta.PSObject.Properties['translations']
    if ($null -eq $trProp -or -not (Test-IsJsonObject $trProp.Value)) {
        throw 'data.json 缺少 modernRegionMeta.translations 对象。'
    }
    return $trProp.Value
}

function Invoke-Apply {
    param($Job)
    $dataFile = [string]$Job.dataFile
    $overrideFile = [string]$Job.overrideFile
    $namesFile = [string]$Job.namesFile
    foreach ($pair in @(@('dataFile', $dataFile), @('overrideFile', $overrideFile), @('namesFile', $namesFile))) {
        if ([string]::IsNullOrWhiteSpace($pair[1])) { throw "作业缺少参数：$($pair[0])" }
    }
    $names = Read-Names -Path $namesFile
    $raw = Read-Utf8Text -Path $dataFile
    $data = ConvertFrom-Json -InputObject $raw
    $tr = Get-Translations -Data $data
    $beforeCount = @($tr.PSObject.Properties).Count

    $added = New-Object System.Collections.Generic.List[string]
    $updated = 0
    foreach ($np in @($names.PSObject.Properties)) {
        $name = [string]$np.Name
        $zh = [string]$np.Value
        $ep = $tr.PSObject.Properties[$name]
        if ($null -eq $ep) {
            $entry = [pscustomobject][ordered]@{ fi = $zh; zh = $zh }
            $tr | Add-Member -MemberType NoteProperty -Name $name -Value $entry
            $added.Add($name) | Out-Null
        }
        else {
            $entry = $ep.Value
            if (-not (Test-IsJsonObject $entry)) {
                throw "data.json 中的地名条目结构异常（应为对象）：$name"
            }
            if ($null -ne $entry.PSObject.Properties['fi']) { $entry.fi = $zh }
            else { $entry | Add-Member -MemberType NoteProperty -Name 'fi' -Value $zh }
            if ($null -ne $entry.PSObject.Properties['zh']) { $entry.zh = $zh }
            else { $entry | Add-Member -MemberType NoteProperty -Name 'zh' -Value $zh }
            $updated++
        }
    }
    $meta = $data.modernRegionMeta
    $dataText = ConvertTo-CompactJson -Object $data
    $overrideText = ConvertTo-CompactJson -Object $meta

    Write-AtomicText -Path $dataFile -Text $dataText
    Write-AtomicText -Path $overrideFile -Text $overrideText

    # Read back what actually landed on disk and check it before reporting success.
    $dataCheck = Read-JsonFile -Path $dataFile
    $trCheck = Get-Translations -Data $dataCheck
    $overrideCheck = Read-JsonFile -Path $overrideFile
    $fiTotal = 0
    $zhTotal = 0
    $fiCover = 0
    $zhCover = 0
    foreach ($p in @($trCheck.PSObject.Properties)) {
        $e = $p.Value
        $hasFi = ($null -ne $e.PSObject.Properties['fi'])
        $hasZh = ($null -ne $e.PSObject.Properties['zh'])
        if ($hasFi) { $fiTotal++ }
        if ($hasZh) { $zhTotal++ }
        $expected = $names.PSObject.Properties[$p.Name]
        if ($null -ne $expected) {
            if ($hasFi -and [string]::Equals([string]$e.fi, [string]$expected.Value, [System.StringComparison]::Ordinal)) { $fiCover++ }
            if ($hasZh -and [string]::Equals([string]$e.zh, [string]$expected.Value, [System.StringComparison]::Ordinal)) { $zhCover++ }
        }
    }
    $overrideSynced = ((Test-JsonEqual -A $overrideCheck -B $dataCheck.modernRegionMeta))
    if (($fiCover -ne $script:ExpectedNames) -or ($zhCover -ne $script:ExpectedNames) -or (-not $overrideSynced)) {
        throw "写入后自检失败：fi 覆盖 $fiCover/$($script:ExpectedNames)，zh 覆盖 $zhCover/$($script:ExpectedNames)，override 同步=$overrideSynced"
    }
    return [ordered]@{
        mode                = 'Apply'
        namesTotal          = $script:ExpectedNames
        translationsBefore  = $beforeCount
        translationsAfter   = @($trCheck.PSObject.Properties).Count
        entriesAdded        = $added.Count
        entriesUpdated      = $updated
        fiTotal             = $fiTotal
        zhTotal             = $zhTotal
        fiCoverage          = $fiCover
        zhCoverage          = $zhCover
        overrideSynced      = $overrideSynced
        dataSha256          = (Get-FileSha256 -Path $dataFile)
        overrideSha256      = (Get-FileSha256 -Path $overrideFile)
        dataBytes           = (Get-Item -LiteralPath $dataFile).Length
        overrideBytes       = (Get-Item -LiteralPath $overrideFile).Length
    }
}

function Invoke-Verify {
    param($Job)
    $errors = New-Object System.Collections.Generic.List[string]
    $addError = {
        param([string]$Message)
        if ($errors.Count -lt 40) { $errors.Add($Message) | Out-Null }
    }
    $dataFile = [string]$Job.dataFile
    $overrideFile = [string]$Job.overrideFile
    $namesFile = [string]$Job.namesFile
    if ([string]::IsNullOrWhiteSpace($dataFile) -or [string]::IsNullOrWhiteSpace($overrideFile) -or [string]::IsNullOrWhiteSpace($namesFile)) {
        throw 'Verify 缺少 dataFile / overrideFile / namesFile 参数。'
    }
    $names = Read-Names -Path $namesFile
    $data = Read-JsonFile -Path $dataFile
    $tr = Get-Translations -Data $data
    $meta = $data.modernRegionMeta
    $translationsCount = @($tr.PSObject.Properties).Count
    $overrideSynced = $false
    $overrideCheck = $null
    if (-not [System.IO.File]::Exists($overrideFile)) {
        & $addError "缺少 override 文件：$overrideFile"
    }
    else {
        try {
            $overrideCheck = Read-JsonFile -Path $overrideFile
            $overrideSynced = (Test-JsonEqual -A $overrideCheck -B $meta)
            if (-not $overrideSynced) { & $addError 'modern_region_meta_override.json 与 data.json 的 modernRegionMeta 不一致。' }
        }
        catch {
            & $addError "override 文件无法解析：$($_.Exception.Message)"
        }
    }

    $fiCoverage = 0
    $zhCoverage = 0
    $missing = 0
    $fiMismatch = 0
    $zhMismatch = 0
    $nonCjk = 0
    foreach ($np in @($names.PSObject.Properties)) {
        $name = [string]$np.Name
        $expected = [string]$np.Value
        $ep = $tr.PSObject.Properties[$name]
        if ($null -eq $ep) {
            $missing++
            if ($missing -le 8) { & $addError "缺少地名条目：$name" }
            continue
        }
        $entry = $ep.Value
        if (-not (Test-IsJsonObject $entry)) { & $addError "地名条目不是对象：$name"; continue }
        $fiProp = $entry.PSObject.Properties['fi']
        $zhProp = $entry.PSObject.Properties['zh']
        if ($null -ne $fiProp -and [string]::Equals([string]$fiProp.Value, $expected, [System.StringComparison]::Ordinal)) { $fiCoverage++ }
        else { $fiMismatch++; if ($fiMismatch -le 8) { & $addError "fi 槽不匹配：$name" } }
        if ($null -ne $zhProp -and [string]::Equals([string]$zhProp.Value, $expected, [System.StringComparison]::Ordinal)) { $zhCoverage++ }
        else { $zhMismatch++; if ($zhMismatch -le 8) { & $addError "zh 槽不匹配：$name" } }
        if ($expected -notmatch '[\u4e00-\u9fff]') { $nonCjk++; if ($nonCjk -le 8) { & $addError "译文不含中文：$name" } }
    }

    $originalMissing = 0
    $otherFieldDiffs = 0
    $otherLanguageDiffs = 0
    $unexpectedProps = 0
    $originalChecked = $false
    $originalDataFile = [string]$Job.originalDataFile
    if ([string]::IsNullOrWhiteSpace($originalDataFile)) {
        & $addError 'Verify 缺少 originalDataFile（操作前快照 data.json）。'
    }
    elseif (-not [System.IO.File]::Exists($originalDataFile)) {
        & $addError "找不到操作前快照 data.json：$originalDataFile"
    }
    else {
        $originalChecked = $true
        $original = Read-JsonFile -Path $originalDataFile
        $originalProps = @($original.PSObject.Properties)
        # 1) Top-level fields other than modernRegionMeta must be identical; no keys added/removed.
        $newTopNames = @($data.PSObject.Properties | ForEach-Object { $_.Name })
        $oldTopNames = @($originalProps | ForEach-Object { $_.Name })
        if ($newTopNames.Count -ne $oldTopNames.Count) {
            $otherFieldDiffs++
            & $addError "data.json 顶层字段数量发生变化：$($oldTopNames.Count) -> $($newTopNames.Count)"
        }
        foreach ($op in $originalProps) {
            $nprop = $data.PSObject.Properties[$op.Name]
            if ($null -eq $nprop) {
                if ($op.Name -eq 'modernRegionMeta') { continue }
                $otherFieldDiffs++
                if ($otherFieldDiffs -le 8) { & $addError "顶层字段丢失：$($op.Name)" }
                continue
            }
            if ($op.Name -eq 'modernRegionMeta') { continue }
            if (-not (Test-JsonEqual -A $op.Value -B $nprop.Value)) {
                $otherFieldDiffs++
                if ($otherFieldDiffs -le 8) { & $addError "顶层字段被改动：$($op.Name)" }
            }
        }
        foreach ($np in @($data.PSObject.Properties)) {
            if ($null -eq $original.PSObject.Properties[$np.Name]) {
                $otherFieldDiffs++
                if ($otherFieldDiffs -le 8) { & $addError "出现意外的顶层字段：$($np.Name)" }
            }
        }
        # 2) modernRegionMeta fields other than translations must be identical.
        $originalMeta = $original.modernRegionMeta
        if ($null -eq $originalMeta -or -not (Test-IsJsonObject $originalMeta)) {
            & $addError '操作前快照缺少 modernRegionMeta，无法校验字段保留。'
        }
        else {
            foreach ($mp in @($originalMeta.PSObject.Properties)) {
                if ($mp.Name -eq 'translations') { continue }
                $nmp = $meta.PSObject.Properties[$mp.Name]
                if ($null -eq $nmp -or -not (Test-JsonEqual -A $mp.Value -B $nmp.Value)) {
                    $otherFieldDiffs++
                    if ($otherFieldDiffs -le 8) { & $addError "modernRegionMeta.$($mp.Name) 被改动" }
                }
            }
            foreach ($mp in @($meta.PSObject.Properties)) {
                if ($mp.Name -eq 'translations') { continue }
                if ($null -eq $originalMeta.PSObject.Properties[$mp.Name]) {
                    $otherFieldDiffs++
                    if ($otherFieldDiffs -le 8) { & $addError "modernRegionMeta 出现意外字段：$($mp.Name)" }
                }
            }
            # 3) Every pre-existing translation entry keeps all of its other languages.
            $originalTr = $originalMeta.PSObject.Properties['translations']
            if ($null -eq $originalTr -or -not (Test-IsJsonObject $originalTr.Value)) {
                & $addError '操作前快照缺少 modernRegionMeta.translations，无法校验语言保留。'
            }
            else {
                $oldTr = $originalTr.Value
                foreach ($tp in @($oldTr.PSObject.Properties)) {
                    $name = [string]$tp.Name
                    $oldEntry = $tp.Value
                    $newEp = $tr.PSObject.Properties[$name]
                    if ($null -eq $newEp) {
                        $originalMissing++
                        if ($originalMissing -le 8) { & $addError "原有的地名条目丢失：$name" }
                        continue
                    }
                    $newEntry = $newEp.Value
                    if (-not (Test-IsJsonObject $oldEntry) -or -not (Test-IsJsonObject $newEntry)) {
                        & $addError "地名条目结构异常：$name"
                        continue
                    }
                    $isMapped = ($null -ne $names.PSObject.Properties[$name])
                    foreach ($lp in @($oldEntry.PSObject.Properties)) {
                        $lang = [string]$lp.Name
                        $allowed = $isMapped -and ($lang -eq 'fi' -or $lang -eq 'zh')
                        if ($allowed) { continue }
                        $newLang = $newEntry.PSObject.Properties[$lang]
                        if ($null -eq $newLang -or -not (Test-JsonEqual -A $lp.Value -B $newLang.Value)) {
                            $otherLanguageDiffs++
                            if ($otherLanguageDiffs -le 8) { & $addError "其他语言被改动：$name.$lang" }
                        }
                    }
                    foreach ($lp in @($newEntry.PSObject.Properties)) {
                        $lang = [string]$lp.Name
                        $allowedNew = ($null -ne $oldEntry.PSObject.Properties[$lang]) -or ($isMapped -and ($lang -eq 'fi' -or $lang -eq 'zh'))
                        if (-not $allowedNew) {
                            $unexpectedProps++
                            if ($unexpectedProps -le 8) { & $addError "条目出现意外语言字段：$name.$lang" }
                        }
                    }
                }
                # 4) Newly added entries must contain only the fi and zh slots.
                foreach ($tp in @($tr.PSObject.Properties)) {
                    if ($null -ne $oldTr.PSObject.Properties[$tp.Name]) { continue }
                    $newEntry = $tp.Value
                    $langs = @($newEntry.PSObject.Properties | ForEach-Object { [string]$_.Name })
                    $onlyAllowed = ($langs.Count -eq 2) -and ($langs -contains 'fi') -and ($langs -contains 'zh')
                    if (-not $onlyAllowed) {
                        $unexpectedProps++
                        if ($unexpectedProps -le 8) { & $addError "新增条目应只包含 fi/zh 槽：$($tp.Name)（实际：$($langs -join ','))" }
                    }
                }
            }
        }
    }

    # 5) clientsettings.json: language must be fi; all other fields must equal the snapshot.
    $settingsLanguage = $null
    $settingsOtherDiffs = 0
    $settingsChecked = $false
    $settingsFile = [string]$Job.settingsFile
    $originalSettingsFile = [string]$Job.originalSettingsFile
    if (-not [string]::IsNullOrWhiteSpace($settingsFile)) {
        if (-not [System.IO.File]::Exists($settingsFile)) {
            & $addError "找不到客户端设置文件：$settingsFile"
        }
        else {
            try {
                $settings = Read-JsonFile -Path $settingsFile
                if (-not (Test-IsJsonObject $settings)) { throw 'clientsettings.json 顶层不是对象。' }
                $langProp = $settings.PSObject.Properties['language']
                $settingsLanguage = if ($null -ne $langProp) { [string]$langProp.Value } else { $null }
                if (-not [string]::Equals($settingsLanguage, 'fi', [System.StringComparison]::Ordinal)) {
                    & $addError "clientsettings.json 的 language 不是 fi（实际：$settingsLanguage）"
                }
                if (-not [string]::IsNullOrWhiteSpace($originalSettingsFile)) {
                    if (-not [System.IO.File]::Exists($originalSettingsFile)) {
                        & $addError "找不到操作前快照 clientsettings.json：$originalSettingsFile"
                    }
                    else {
                        $settingsChecked = $true
                        $oldSettings = Read-JsonFile -Path $originalSettingsFile
                        $oldProps = @($oldSettings.PSObject.Properties)
                        $newProps = @($settings.PSObject.Properties)
                        if ($oldProps.Count -ne $newProps.Count) {
                            $settingsOtherDiffs++
                            & $addError "clientsettings.json 字段数量发生变化：$($oldProps.Count) -> $($newProps.Count)"
                        }
                        foreach ($sp in $oldProps) {
                            if ($sp.Name -eq 'language') { continue }
                            $nsp = $settings.PSObject.Properties[$sp.Name]
                            if ($null -eq $nsp -or -not (Test-JsonEqual -A $sp.Value -B $nsp.Value)) {
                                $settingsOtherDiffs++
                                if ($settingsOtherDiffs -le 8) { & $addError "clientsettings.json 字段被改动：$($sp.Name)" }
                            }
                        }
                        foreach ($sp in $newProps) {
                            if ($null -eq $oldSettings.PSObject.Properties[$sp.Name]) {
                                $settingsOtherDiffs++
                                if ($settingsOtherDiffs -le 8) { & $addError "clientsettings.json 出现意外字段：$($sp.Name)" }
                            }
                        }
                    }
                }
            }
            catch {
                & $addError "clientsettings.json 无法解析：$($_.Exception.Message)"
            }
        }
    }

    $ok = ($errors.Count -eq 0) -and ($missing -eq 0) -and ($fiCoverage -eq $script:ExpectedNames) -and ($zhCoverage -eq $script:ExpectedNames) -and ($fiMismatch -eq 0) -and ($zhMismatch -eq 0) -and $overrideSynced -and ($otherFieldDiffs -eq 0) -and ($otherLanguageDiffs -eq 0) -and ($unexpectedProps -eq 0) -and ($originalMissing -eq 0) -and ($settingsOtherDiffs -eq 0)
    if (-not $ok) {
        $script:Result.ok = $false
        $script:Result.error = ("校验未通过：" + (($errors | Select-Object -First 6) -join '；'))
    }
    return [ordered]@{
        ok                  = $ok
        mode                = 'Verify'
        namesTotal          = $script:ExpectedNames
        translationsCount   = $translationsCount
        fiCoverage          = $fiCoverage
        zhCoverage          = $zhCoverage
        missing             = $missing
        fiMismatch          = $fiMismatch
        zhMismatch          = $zhMismatch
        nonCjk              = $nonCjk
        overrideSynced      = $overrideSynced
        originalChecked     = $originalChecked
        originalMissing     = $originalMissing
        otherFieldDiffs     = $otherFieldDiffs
        otherLanguageDiffs  = $otherLanguageDiffs
        unexpectedProps     = $unexpectedProps
        settingsChecked     = $settingsChecked
        settingsLanguage    = $settingsLanguage
        settingsOtherDiffs  = $settingsOtherDiffs
        errorCount          = $errors.Count
        errors              = @($errors | Select-Object -First 20)
    }
}

function Invoke-SetLanguage {
    param($Job)
    $settingsFile = [string]$Job.settingsFile
    if ([string]::IsNullOrWhiteSpace($settingsFile)) { throw 'SetLanguage 缺少 settingsFile 参数。' }
    $settings = Read-JsonFile -Path $settingsFile
    if (-not (Test-IsJsonObject $settings)) { throw 'clientsettings.json 顶层不是对象。' }
    $settings | Add-Member -MemberType NoteProperty -Name 'language' -Value 'fi' -Force
    $text = ConvertTo-Json -InputObject $settings -Depth 100
    Write-AtomicText -Path $settingsFile -Text $text
    $check = Read-JsonFile -Path $settingsFile
    $lang = [string]$check.language
    if (-not [string]::Equals($lang, 'fi', [System.StringComparison]::Ordinal)) {
        throw "clientsettings.json 写入后 language 不是 fi（实际：$lang）"
    }
    return [ordered]@{
        mode           = 'SetLanguage'
        language       = $lang
        settingsSha256 = (Get-FileSha256 -Path $settingsFile)
    }
}

# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------
try {
    if (-not [System.IO.File]::Exists($JobFile)) { throw "找不到作业文件：$JobFile" }
    $job = Read-JsonFile -Path $JobFile
    if (-not (Test-IsJsonObject $job)) { throw '作业文件顶层不是 JSON 对象。' }
    $mode = [string]$job.mode
    $script:ResultFile = [string]$job.resultFile
    $script:Result.mode = $mode
    switch ($mode) {
        'Apply' { $details = Invoke-Apply -Job $job; $script:Result.ok = $true }
        'Verify' {
            $details = Invoke-Verify -Job $job
            $script:Result.ok = [bool]$details.ok
            if (-not $script:Result.ok) {
                if ([string]::IsNullOrEmpty([string]$script:Result.error)) { $script:Result.error = '校验未通过。' }
            }
        }
        'SetLanguage' { $details = Invoke-SetLanguage -Job $job; $script:Result.ok = $true }
        default { throw "不支持的模式：$mode（可用：Apply / Verify / SetLanguage）" }
    }
    foreach ($k in $details.Keys) { $script:Result[$k] = $details[$k] }
    $script:Result['success'] = [bool]$script:Result.ok
    $script:Result['timestamp'] = (Get-Date).ToString('yyyy-MM-ddTHH:mm:sszzz')
}
catch {
    $script:Result.ok = $false
    $script:Result.success = $false
    $msg = $_.Exception.Message
    if ([string]::IsNullOrWhiteSpace($msg)) { $msg = [string]$_ }
    $script:Result.error = $msg
    $script:Result['errors'] = @($msg)
    try { [Console]::Error.WriteLine("apply-data.ps1 ERROR: $msg") } catch { }
}
finally {
    if (-not [string]::IsNullOrWhiteSpace($script:ResultFile)) {
        try {
            Write-AtomicText -Path $script:ResultFile -Text (ConvertTo-CompactJson -Object $script:Result)
        }
        catch {
            try { [Console]::Error.WriteLine("apply-data.ps1: cannot write result file: $($_.Exception.Message)") } catch { }
        }
    }
}
if ($script:Result.ok) { exit 0 } else { exit 1 }
