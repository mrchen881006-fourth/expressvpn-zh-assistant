# ExpressVPN 中文助手（Windows 一键安装器）

面向普通用户的 **ExpressVPN 14.4.x 简体中文助手**：一个原生 C# WinForms 小工具，用来在你**本机合法安装并登录**的 ExpressVPN 上完成简体中文界面、中文地名与应用级智能分流的安装和还原。它是开源社区项目，**与 ExpressVPN 官方无关**，不包含 VPN 本体，也不分发任何 ExpressVPN 专有程序文件。

本目录是 **「ExpressVPN 中文助手」实例**（[expressvpn-zh-assistant](https://github.com/mrchen881006-fourth/expressvpn-zh-assistant)）的安装器；该实例是 [汉化一切 / hanhua-everything](https://github.com/mrchen881006-fourth/hanhua-everything)（通用本地化引擎）与 [智能分流网络 / smart-network](https://github.com/mrchen881006-fourth/smart-network)（通用分流产品）的 ExpressVPN 落地实例。通用引擎与通用分流源码在各自独立仓库，本仓库只包含 ExpressVPN 专属汉化资产、安装器、Split Tunnel 管理与 Provider 配置。

- 本实例开源仓库：<https://github.com/mrchen881006-fourth/expressvpn-zh-assistant>
- 本实例使用文档 / FAQ：<https://github.com/mrchen881006-fourth/expressvpn-zh-assistant/blob/main/docs/faq.md>
- 安装器源码与构建脚本：本目录 `installer/`
- 支持作者（完全自愿）：10 USDT，TRC-20（Tron 网络），地址 `TVi9di5dPZQySo37uLqEpRuABu13Cia2Ww`

> 非官方工具；修改客户端会破坏其数字签名，Windows SmartScreen 可能提示“未知发布者”。当前**未做代码签名**。

---

## 1. 交付物

运行 `build.ps1` 后输出到 `installer/dist/`（已在 `.gitignore` 中忽略）：

| 文件 | 说明 |
| --- | --- |
| `ExpressVPN-中文助手-v1.0.0.exe` | **图形界面主程序**。WinExe + 清单 `requireAdministrator`（启动时弹 UAC）。日常使用选它。 |
| `ExpressVPN-中文助手-cli-v1.0.0.exe` | **控制台 / 自动化构建**。同一套源码与资源，清单 `asInvoker`（不弹 UAC）。`--sandbox` 与全部测试用它；真实写入仍需在管理员终端中运行。 |
| `SHA256SUMS.txt` | 两个 exe 的 SHA256 与大小校验清单。 |

> 为什么是两个 exe？主程序按需求使用 `requireAdministrator` 清单，这会让任何启动（包括沙箱测试）都触发 UAC；为了让 `--sandbox` 能在**任何 Windows 机器上无管理员、无 UAC** 地运行，构建脚本用同一份源码额外编译一个 `asInvoker` 的 CLI 构建。两者仅清单与子系统不同，资源、版本、界面与引擎完全一致。

> GitHub Release 下载资产使用 ASCII 文件名：`ExpressVPN-zh-Assistant-v1.0.0.exe` 与 `ExpressVPN-zh-Assistant-cli-v1.0.0.exe`，内容与本地构建产物逐字节一致（本仓库 `release/` 已按 ASCII 名整理，哈希见 `release/SHA256SUMS.txt` 与发布页 `SHA256SUMS.txt`）。

安装器运行时**不需要 Python / Node / PySide6**；只需 Windows 自带的 .NET Framework 4.8 与 Windows PowerShell 5.1（数据处理步骤由内嵌的 `apply-data.ps1` 完成）。

### 目录结构

```
installer/
├─ build.ps1                  构建脚本（仅用 .NET Framework 4.8 csc.exe）
├─ app.manifest               GUI 清单：requireAdministrator + dpiAware
├─ app-asinvoker.manifest     CLI 清单：asInvoker + dpiAware
├─ src/                       C# 5 源码（AppInfo / Models / InstallerEngine / MainForm / Theme / Program …）
├─ scripts/apply-data.ps1     内嵌的 PowerShell 数据步骤（Apply / Verify / SetLanguage；UTF-8 with BOM）
├─ assets/                    icon.ico、logo.png、qr-trc20.png（预生成并提交；可重新生成）
├─ tools/make-assets.py       构建期资源生成器（Pillow + qrcode，可选）
├─ tests/
│  ├─ fixture.ps1             合成夹具与测试辅助函数
│  ├─ smoke.ps1               冒烟测试（合成夹具：apply → 校验 → 重跑 → restore → 哈希一致 + 护栏）
│  ├─ real-sample.ps1         可选：真实原始样本的临时沙箱测试
│  └─ ui-selfcheck.ps1        UI 只读自检（截图 + selfcheck.json）
├─ docs/screenshots/          三页界面截图（合成沙箱预览 + 本机真实状态只读预览）
├─ dist/                      构建产物（gitignore）
├─ obj/                       构建中间产物 BuildInfo.g.cs（gitignore）
├─ README.md
└─ TEST-RESULTS.md            本次实际执行的测试与结果记录
```

---

## 2. 构建

环境：Windows 10/11 x64，.NET Framework 4.8（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`），Windows PowerShell 5.1（或 PowerShell 7 运行构建脚本亦可）。

```powershell
# 在任意工作目录均可：脚本用 $PSScriptRoot 定位仓库，不硬编码盘符/绝对路径
powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1

# 可选：先清理 dist 再构建
powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1 -Clean
```

构建脚本会：

1. 校验 `packages/expressvpn-zh/locales/translations.rcc`（最小中文语言包）、`packages/expressvpn-zh/data/place_names_zh.json`（377 条词典）、`scripts/apply-data.ps1`（**必须为 UTF-8 with BOM**，否则 Windows PowerShell 5.1 会按 ANSI 解析中文而报错）、`assets/*` 与清单文件；
2. 生成 `obj/BuildInfo.g.cs`（版本、构建日期、程序集信息；位于 `installer/obj/`，已 gitignore），以 `/codepage:65001 /optimize+ /platform:anycpu` 编译；
3. 通过 `/resource:` 嵌入语言包、词典、数据脚本、二维码、Logo、图标；通过 `/win32icon:` 嵌入图标；通过 `/win32manifest:` 嵌入清单；
4. 编译 GUI（`/target:winexe` + `requireAdministrator`）与 CLI（`/target:exe` + `/define:CLI_BUILD` + `asInvoker`）两个产物；
5. 构建后自检：exe 内清单关键字、6 个嵌入资源是否存在，输出文件大小、SHA256，并写 `dist/SHA256SUMS.txt`。

> 仓库中的 `installer/` 不包含任何 ExpressVPN 专有文件（exe / 原始 RCC / 完整 data.json 等）；语言包与词典仅在**构建时**从 `packages/expressvpn-zh/` 读取并嵌入 exe；测试夹具全部是合成的。

### 重新生成图标 / 二维码（可选）

`assets/` 下的三个文件已提交，正常构建不需要 Python。仅在需要改图时：

```powershell
# 需要 Pillow 与 qrcode；Windows 字体 msyhbd.ttc / msyh.ttc / simhei.ttf
python installer\tools\make-assets.py
# 或让构建脚本代为调用（默认尝试 python / py -3；也可 -Python <路径>）
powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1 -RegenerateAssets
```

`make-assets.py` 生成 `icon.ico`（多尺寸）、`logo.png`（256px）与 `qr-trc20.png`（二维码内容为支持地址 `TVi9di5dPZQySo37uLqEpRuABu13Cia2Ww`，已用独立解码器 zxing-cpp 校验可解码且文本完全一致）。

---

## 3. 真实使用（图形界面）

**前置条件**

- 本机已通过官方安装包安装 **ExpressVPN 14.4.x**（`version.txt` 或 exe 文件版本为 14.4.x），并**至少启动、登录过一次**（需要 `%LOCALAPPDATA%\ExpressVPN\clientsettings.json`）。
- 使用管理员账户；主程序会弹 UAC。
- 请先保存正在进行的网络工作：安装/还原会退出客户端并重启 `ExpressVpnService`，**当前 VPN 连接会短暂中断**。

**步骤**

1. 双击 `dist\ExpressVPN-中文助手-v1.0.0.exe`，在 UAC 提示中选择“是”。
2. 首页确认状态卡片（ExpressVPN 版本、汉化状态、中文地名、智能分流、原始基线、服务），按需保留“启用国内应用直连（默认勾选）”。
3. 点击 **“一键安装中文版”**，等待日志与进度完成。完成后弹窗会询问是否打开 ExpressVPN。
4. 需要恢复英文/原版时点击 **“还原原版”**：会出现不可撤销的二次确认（默认按钮为“否”）；确认后从原始基线恢复文件、删除 override、关闭智能分流并重启服务。
5. “智能分流”页可查看状态、启用/停用、编辑直连应用名单（每行一个进程名），点击“应用设置”后会自动重新读取并校验；“填入默认 14 个应用”可恢复推荐名单。
6. “关于与支持”页展示版本、开源说明、仓库/FAQ 链接、自愿支持信息与二维码。**所有链接都需要你主动点击才会用默认浏览器打开；工具本身不自动联网、不收集遥测、没有支付流程。**

**界面三页截图**（合成夹具沙箱预览；`docs/screenshots/real-readonly/` 另有本机真实状态的只读截图）：

![汉化页](docs/screenshots/01-home.png)
![智能分流页](docs/screenshots/02-split.png)
![关于与支持页](docs/screenshots/03-about.png)

### 安装器实际做了什么（真实模式）

1. 校验版本仅 14.4.x（`version.txt` 与 exe 文件版本互相印证；不一致或非 14.4.x 会友好拒绝，**不写入任何文件**）；校验 `expressvpn-client.exe`、`translations.rcc`、`data\data.json`、`clientsettings.json` 存在。
2. **原始基线（baseline）**：首次安装时把当前原版 `expressvpn-client.exe`、`translations.rcc`、`data.json`、`clientsettings.json` 复制到 `%ProgramData%\HanhuaEverything\baseline\` 并写 `manifest.json`（版本、时间、每个文件 SHA256 与大小）。只有在确认当前文件是原版结构（exe 恰好 1 处 `Suomeksi`、不是本工具语言包、data 无中文地名槽、无 override）时才允许创建；**已汉化但基线缺失时会拒绝安装**，绝不把已汉化文件当作原版基线。基线已存在时永不覆盖。
3. 退出 ExpressVPN 客户端（`expressvpn-client`，最多等待约 12 秒；不先停 VPN 服务）。
4. **时间戳备份**：把当前 4 个文件（以及已存在的 override）复制到 `%ProgramData%\HanhuaEverything\backups\apply-<yyyyMMdd-HHmmss>-<rand>\` 并写 `snapshot.json`，用于失败自动回滚。
5. **原位补丁 exe**：UTF-16LE 把唯一一处 `Suomeksi`（8 个 UTF-16 码元）替换为 `简体中文（中国）`（同样 8 个码元，16 字节）；文件大小不变；只允许原版→补丁或已补丁→跳过两种状态；写入采用同目录临时文件 + `File.Replace`（保留 ACL）并重试；写后校验标签。
6. **最小中文语言包**：嵌入的 `translations.rcc`（155,154 字节，仅含中文 `client.fi.qm` 与 `client.zh_CN.qm`）原子写入 `translations.rcc` 并校验 SHA256（已是该包则跳过）。
7. **data.json / override**：内嵌 PowerShell 脚本以 `-NoProfile -NonInteractive -ExecutionPolicy Bypass` 运行（继承管理员身份，经 job JSON 传参，逐次检查退出码与结果文件）：
   - 将 377 条映射写入 `modernRegionMeta.translations`：已有条目更新 `fi` 与 `zh` 槽，缺键补为 `{fi, zh}`（原版 270 条 → 377 条，补齐 107 条）；其他语言（da/de/es/fr/id/it/ja/ko/nl/no/pl/pt/ru/sv/th/tr 等）与其他字段一律保留；
   - 同步生成 `data\modern_region_meta_override.json`（内容等于更新后的 `modernRegionMeta`）；
   - 以 UTF-8 无 BOM、同目录临时文件原子替换；写入后重新读取自检。
8. **clientsettings.json**：仅把 `language` 设为 `fi`（对应被补丁的“简体中文（中国）”槽位），其余字段与顺序保留；写后校验。
9. **安装后校验**：重新读取文件并做深度校验——fi/zh 377/377 命中、缺键 0、override 与 data 的 `modernRegionMeta` 一致、除允许的 `fi/zh` 槽之外与**操作前快照**逐字段/逐语言相等（首次安装时即与原始基线一致）、`clientsettings.json` 仅 `language` 变化；exe 标签、RCC 哈希、override 存在、`language=fi` 再核对。
10. **智能分流**（管理员且未加 `--no-cli`/`--no-split`）：调用 `expressvpnctl get splittunnel` / `get split-app` 读取现状；若未启用则 `set splittunnel true`；对 14 个默认应用逐一补齐 `set split-app bypass:<进程名>`（已存在则跳过，**不删除其他已有规则**）；再次读取校验分流已启用且 14 条规则齐全。
11. **重启服务**：停止并启动 `ExpressVpnService`，等待 Running；若启用了分流，重启后再复验分流状态与 14 条规则。
12. 写 `%ProgramData%\HanhuaEverything\state.json`（版本、时间、当前 5 个文件哈希、baseline 信息、分流开关/请求/说明/规则、lastBackupDir 等）。CLI 真实模式默认在成功后打开 ExpressVPN（`--no-launch` 可关闭）；GUI 用弹窗询问后再打开。

**失败自动回滚**：第 5 步之后的任何异常都会触发自动回滚——恢复操作前的时间戳备份（exe / rcc / data / settings / override 的存在性）、撤销本次新增的分流规则与开关改动、必要时重启服务，随后校验哈希；`state.json` 记录 `lastAction: "apply-failed"` 与错误。回滚成功时可直接重试；回滚不完整时会明确告知并给出备份路径。

### 还原（真实模式）

- 需要**原始基线存在且完整**（4 个文件哈希与大小匹配 manifest）；否则阻止并说明。基线缺失时不会尝试用当前文件“猜原版”。
- 当前版本与基线版本不一致时阻止还原（避免把旧版本文件混入新版本安装目录）。
- 前置检查 `ExpressVpnService` 与 `expressvpnctl` 可用（除非加 `--no-service` / `--no-cli`），再退出客户端、把当前文件备份到 `backups\restore-<时间>-<rand>\`。
- 从 baseline 恢复 4 个文件（原子写入）、删除 `modern_region_meta_override.json`、校验哈希与基线一致；`expressvpnctl set splittunnel false`（规则名单保留）并校验；重启服务并复验 Running 与分流已停用。
- 写 `state.json`（`localized:false`、`lastAction:"restore"`、`restoredAt`、当前原始哈希）。**基线保留**，可随时再次安装。失败时同样自动回滚到还原前状态。
- 还原是“改回原始文件”的不可逆操作（汉化会被撤销）；界面有默认“否”的确认框，真实模式 CLI 必须显式加 `--yes`。

### 备份位置与 `state.json`

```
%ProgramData%\HanhuaEverything\
├─ baseline\                    首次安装时的原版：expressvpn-client.exe、translations.rcc、data.json、clientsettings.json、manifest.json
├─ baseline-archive\<版本>-<时间>\   仅当 ExpressVPN 版本变化且当前文件为原版时，自动归档的旧基线
├─ backups\apply-...\           每次安装/重跑前的时间戳备份（含 snapshot.json，已存在的 override 也会备份）
├─ backups\restore-...\         每次还原前的时间戳备份（当时已汉化的文件与 override）
└─ state.json                   最近一次操作后的状态（版本、时间、本地化状态、当前文件哈希、分流字段、基线信息、lastBackupDir、lastError）
```

`state.json` 主要字段：`localized`、`version`、`lastAction`（`apply` / `restore` / `apply-failed` / `restore-failed`）、`appliedAt` / `restoredAt`、`hashes.*`（`expressvpn-client.exe`、`translations.rcc`、`data.json`、`modern_region_meta_override.json`、`clientsettings.json`，不存在为 `null`）、`splitTunnelRequested`、`splitTunnelEnabled`（`true`/`false`/`null`，`null` 表示跳过或未验证）、`splitTunnelNote`、`splitRules`、`mappingCount`（377）、`baseline.{version,createdAt,dir}`、`lastBackupDir`、`lastError`、`sandbox`。

沙箱模式下 `backupRoot` 由 `--backup-root` 指定，结构与上相同，全部位于临时目录。

---

## 4. 命令行 / 自动化

两个 exe 都接受同样的参数；日常自动化请使用 **CLI 构建**（不弹 UAC）。真实写入（`--apply`、`--restore`、`--split-enable/--split-disable/--split-sync`）需要管理员终端；`--status`、`--split-status`、`--self-check` 只读，无需管理员。

```powershell
# 沙箱：apply（不需要管理员；强制跳过服务、expressvpnctl、自动启动；三个目录必须全部显式给出且不得为真实路径）
.\ExpressVPN-中文助手-cli-v1.0.0.exe --apply --sandbox `
  --install-dir "$env:TEMP\hh\Program Files\ExpressVPN" `
  --appdata-dir "$env:TEMP\hh\AppData\ExpressVPN" `
  --backup-root "$env:TEMP\hh\Backup Root\HanhuaEverything" `
  --no-service --no-cli --no-launch --result-file "$env:TEMP\hh\apply.json"

# 沙箱：restore（无需 --yes）
.\ExpressVPN-中文助手-cli-v1.0.0.exe --restore --sandbox `
  --install-dir "$env:TEMP\hh\Program Files\ExpressVPN" `
  --appdata-dir "$env:TEMP\hh\AppData\ExpressVPN" `
  --backup-root "$env:TEMP\hh\Backup Root\HanhuaEverything" `
  --no-service --no-cli --result-file "$env:TEMP\hh\restore.json"

# 只读状态
.\ExpressVPN-中文助手-cli-v1.0.0.exe --status --result-file "$env:TEMP\status.json"
.\ExpressVPN-中文助手-cli-v1.0.0.exe --split-status

# 真实安装（在管理员终端中；默认启用分流并在成功后打开 ExpressVPN）
.\ExpressVPN-中文助手-cli-v1.0.0.exe --apply
# 真实还原（必须 --yes；或使用 GUI 确认框）
.\ExpressVPN-中文助手-cli-v1.0.0.exe --restore --yes

# 分流维护
.\ExpressVPN-中文助手-cli-v1.0.0.exe --split-enable --apps-file .\apps.txt   # 启用并把名单同步为文件内容
.\ExpressVPN-中文助手-cli-v1.0.0.exe --split-disable                       # 停用，规则保留
.\ExpressVPN-中文助手-cli-v1.0.0.exe --split-sync --apps-file .\apps.txt    # 仅同步规则，不改启用状态

# 只读界面自检（asInvoker CLI 构建可直接运行）
.\ExpressVPN-中文助手-cli-v1.0.0.exe --self-check --screenshot-dir .\shots
```

### 参数表

| 参数 | 说明 |
| --- | --- |
| `--apply` | 安装 / 修复中文版。真实模式需管理员。默认启用分流并（成功后）打开 ExpressVPN。 |
| `--restore` | 从原始基线还原。真实模式需管理员并加 `--yes`；沙箱模式自动确认。 |
| `--status` | 只读状态：版本、汉化状态、exe 标签、地名覆盖、基线、语言、服务、分流。 |
| `--split-status` | 只读分流状态与规则（不可与 `--sandbox` 同用）。 |
| `--split-enable [--apps-file <文件>]` | 启用分流；给文件时同时把 bypass 规则同步为该名单（添加缺失 + 移除未列出）。需管理员。 |
| `--split-disable` | 停用分流，规则保留。需管理员。 |
| `--split-sync --apps-file <文件>` | 仅同步 bypass 规则为名单内容。需管理员。 |
| `--self-check [--screenshot-dir <目录>] [--ui-hold-ms <毫秒>]` | 只读界面自检：检查三页控件、保存截图与 `selfcheck.json`；不执行安装/还原/分流写入。 |
| `--sandbox` | 沙箱模式：**必须同时显式指定** `--install-dir`、`--appdata-dir`、`--backup-root`，且都不得是真实目录（`C:\Program Files\ExpressVPN`、`%LOCALAPPDATA%\ExpressVPN`、`%ProgramData%\HanhuaEverything`，含 x86/系统盘变体）。不要求管理员；强制跳过服务、`expressvpnctl` 与自动启动；拒绝 `--split-*` 操作。 |
| `--install-dir <目录>` | 安装目录，默认 `C:\Program Files\ExpressVPN`。 |
| `--appdata-dir <目录>` | 设置目录，默认 `%LOCALAPPDATA%\ExpressVPN`。 |
| `--backup-root <目录>` | 基线与备份根目录，默认 `%ProgramData%\HanhuaEverything`。 |
| `--no-service` | 不重启 `ExpressVpnService`（真实安装不建议跳过，否则服务可能继续使用旧语言数据）。 |
| `--no-cli` | 不调用 `expressvpnctl`：安装时跳过分流设置；还原时不关闭分流。 |
| `--no-split` | 安装时“不启用、不修改”分流（等同界面不勾选“启用国内应用直连”）。 |
| `--no-launch` | 安装成功后不自动打开 ExpressVPN（沙箱总是如此）。 |
| `--yes` / `-y` | 确认真实模式的还原操作。 |
| `--apps-file <文件>` | 应用名单：每行一个进程名（如 `Weixin.exe`），`#` 开头为注释，支持 `bypass:` 前缀；不能含空格、路径分隔符或 `: / \ * ? " < > |`。 |
| `--result-file <文件>` | 把本次结果写入 JSON（UTF-8 无 BOM），含 `success/action/exitCode/message/details`，失败时也会写。 |
| `--help`、`--version` | 帮助 / 版本。 |

**退出码**：`0` 成功；`1` 一般失败；`2` 参数 / 用法错误（含沙箱护栏、真实还原未加 `--yes`）；`3` 未安装 / 版本不受支持 / exe 结构不符；`4` 基线缺失、损坏、版本不一致，或“已汉化但没有基线”拒绝；`5` 需要管理员权限；`6` 校验失败；`7` 服务或 `expressvpnctl` 失败。

---

## 5. 测试

全部测试只用临时目录与合成夹具；不会写入真实安装目录，不需要管理员，不联网。

### 5.1 冒烟测试（必跑，任何 Windows 机器）

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\smoke.ps1
# 可选：-KeepTemp 保留临时目录；-Exe <路径> 指定 CLI exe
```

覆盖（当前 **93 项断言全通过**，见 `TEST-RESULTS.md`）：

- CLI/GUI 构建存在、GUI 清单 `requireAdministrator`、CLI 清单 `asInvoker`、6 个嵌入资源存在；
- 参数与沙箱护栏（缺目录、真实安装目录 / 真实备份目录、沙箱下 `--split-enable` 均被拒绝且不落盘）；
- 版本护栏（14.5.0 被拒绝，退出码 3，文件不变，不创建 baseline / state）；
- 无 baseline 时还原被拒绝（退出码 4），文件不变；
- 主流程（夹具路径含空格与中文）：apply → 独立计算期望的补丁 exe 哈希并比对、只差 16 字节、最小 RCC 哈希、377 条映射 fi/zh 覆盖、原有条目其他语言保留、其他字段深度保留、override 与 `modernRegionMeta` 深度一致、settings 仅 language 变化、baseline 保存原版、时间戳备份、state.json 全字段、只读 `--status` → 重复 apply（幂等、不覆盖基线、新增备份）→ restore（哈希与初始完全一致、override 删除、基线保留、还原前备份）→ 再次 apply / restore 循环；
- 失败自动回滚与重试：用同名目录占住 override 路径，使 PowerShell 步骤在写完 data.json 后失败 → 退出码非零、错误提示自动回滚、exe/rcc/data/settings 哈希回到操作前、目录保持原样、state 记录 `apply-failed`、baseline 仍为原版；移除故障后重试成功并可完整还原；
- 基线损坏保护：篡改 baseline 的 data.json 后 restore 被拒绝（退出码 4），当前已汉化文件不变；
- 已汉化但基线丢失：再次 apply 被拒绝（退出码 4，不把已汉化文件写成基线），restore 同样被拒绝，现有文件不变。

### 5.2 真实原始样本测试（可选，需要合法样本；不进仓库）

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\real-sample.ps1
# 样本目录解析顺序：-SampleDir > 环境变量 HANHUA_REAL_SAMPLE > 仓库相对推导（依次尝试 <repo>\..\projects\汉化一切\tasks\... 与 <repo>\..\汉化一切\tasks\...）
# 参考 pack：-PackDir > HANHUA_REAL_PACK > 同上相对推导（...\pack）
# 找不到样本时退出码 2；加 -AllowMissing 可跳过（退出码 0）；-KeepTemp 保留临时沙箱
```

脚本把原始样本复制到 `%TEMP%\hanhua-real-*`，用 CLI 沙箱执行 apply → restore，**不触碰** `C:\Program Files\ExpressVPN`，也不把样本复制进仓库。本仓库按 products 独立产品布局放置，脚本不带参数时会自动解析到 `..\projects\汉化一切\tasks\expressvpn-14.4-windows\source\pristine` 与 `...\pack`（也可用 `-SampleDir` / `-PackDir` 显式指定）。当前 **28 项断言全通过**：exe 等于“原字节仅替换 16 字节标签”的独立期望（SHA256 一致、只差 16 字节、标签计数 0/1）、RCC 哈希等于最小语言包、377 条映射、fi/zh 377/377、原有 270 条的 16 种其他语言与全部其他字段保留、override 同步、`data.json` 与已验证参考 pack（`pack/expressvpn-data-zh.json`）**深度语义一致**、settings 仅 language 变化、baseline / state 正确、restore 后 4 个文件哈希与原始样本完全一致且 override 删除。

### 5.3 UI 自检（只读；截图证据）

```powershell
# 合成夹具沙箱预览（输出 installer\docs\screenshots\）
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\ui-selfcheck.ps1
# 本机真实状态只读预览（输出 installer\docs\screenshots\real-readonly\；非管理员读不到 data.json 时会如实显示“需要管理员权限读取”）
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\ui-selfcheck.ps1 -RealState
# 可选：-HoldMs 8000 让窗口停留便于人工/CUA 截图
```

`--self-check` 在 asInvoker CLI 构建中启动真实的 WinForms 主窗口（与主程序同一份 UI 源码），遍历三个分页、检查关键控件/文案/二维码/14 条默认名单/真实链接，保存 `01-home.png`、`02-split.png`、`03-about.png` 与 `selfcheck.json`；自检期间所有写入操作被禁用，只读取状态。当前 **23 项界面内检查全部通过；包装断言沙箱预览 11 项、真实只读 9 项全部通过**（`selfcheck.json` 中的本机路径已脱敏为 `%TEMP%` / `%USERPROFILE%`）。

**已完成/未完成的验证边界**（诚实说明）：

- 已实际验证：编译、两构建的清单/资源、合成夹具全流程、真实原始样本沙箱全流程、UI 自检 + 截图（沙箱预览与本机真实状态只读各一套）、二维码独立解码、PS 5.1 对真实 `data.json` / `clientsettings.json` 的往返保真。
- 未在本机执行：**真实提权写入路径**（真实 `Program Files` 安装/还原、`ExpressVpnService` 重启、`expressvpnctl set` 写操作）——当前会话不是管理员且按任务要求不得修改本机 `C:\Program Files\ExpressVPN` 或系统配置；这些路径按已验证的参考脚本逻辑实现，但需要在真实管理员环境做一次端到端人工验收（沙箱覆盖了除服务/CLI 外的全部文件逻辑；CLI 的只读状态/规则读取已在本机真实验证）。主程序 GUI 构建因清单 `requireAdministrator` 在本会话未直接启动；界面通过同源 `asInvoker` CLI 构建自检并截图验证。

---

## 6. 已知限制与风险

- **非官方工具**，与 ExpressVPN 官方无关；不提供任何官方支持或担保。
- **破坏签名**：原位补丁 `expressvpn-client.exe` 会使其数字签名失效；安装包**没有代码签名**，SmartScreen 可能提示“未知发布者”，请核对仓库发布的 SHA256（`dist/SHA256SUMS.txt`）。
- **自动更新**：ExpressVPN 自动更新后，汉化与分流可能被还原；重新运行本助手即可。若版本仍是 14.4.x 且更新后的文件为原版，旧基线会自动归档（`baseline-archive\`）并重建；若检测到已汉化或非原版文件与基线版本不一致，会停止并说明。
- **最小语言包只包含中文**（`client.fi.qm` + `client.zh_CN.qm`，155,154 字节），会移除其他界面语言。参考完整中文包口径：TS 1,554 条消息 / QM 1,552 条消息 / 1,551 条非空译文；另含 377 条中文地名映射。`Add-ons`、`Go Mobile`、`MCP Server Enabled` 等硬编码/品牌标签不在翻译目录内。
- **仅支持 ExpressVPN 14.4.x**（本机已验证样本为 14.4.0+17595）。其他版本、被其他工具修改过的 exe、或结构不符的客户端会被拒绝。
- **智能分流是应用级**（按进程名）：名单内应用直连，其余流量走 VPN；**不按网站域名分流**，浏览器访问国内网站仍会走 VPN（除非把浏览器加入名单）。`expressvpnctl` 只接受无空格的进程名（相对 basename），不能填完整路径。修改分流需要管理员权限；沙箱模式不调用 `expressvpnctl`/服务。分流写入为逐条命令，若中途失败会报告当前实际状态，重试“应用设置”即可继续同步（幂等），不会做跨命令事务回滚。
- **还原依赖 baseline**：baseline 丢失或被篡改/损坏时，还原会被阻止；如果此时客户端已被汉化，本工具无法安全还原，需重新安装官方 ExpressVPN 14.4.x。已汉化且 baseline 丢失时也**不会**继续安装/重建基线。
- **版本一致性**：baseline 与当前版本不一致时还原被阻止；`--no-service` 或 `--no-cli` 可跳过对应步骤，但真实安装不应跳过服务重启，否则服务可能继续使用旧数据。沙箱外的 `--no-service/--no-cli` 仍属真实模式：需要管理员，还原仍需 `--yes`。
- **环境**：Windows 10/11 x64 + .NET Framework 4.8 + Windows PowerShell 5.1（数据处理脚本依赖内置 PowerShell，不兼容被移除/禁用的环境）；非 Windows 不支持。界面按固定 996×720 像素设计（像素字体、关闭 DPI 自动缩放），在高分屏上可能偏小。
- **命令行与 Windows PowerShell 编码**：`.ps1` 含中文时必须保存为 UTF-8 with BOM（`apply-data.ps1` 已如此，构建脚本会校验）；CLI 输出在重定向时使用 UTF-8，直接显示在旧控制台如乱码可先 `chcp 65001`。
- **法律与合规**：请仅用于已合法安装并登录的 ExpressVPN 副本；是否使用 VPN、如何分流以及由此产生的合规责任由使用者自行承担，并请遵守所在地法律法规。本工具不保证绕过任何地区限制。
- 不捆绑 VPN 本体、不提供账号、不下载任何 ExpressVPN 文件；不自动联网、不收集遥测、无支付流程。

---

## 7. 关于与支持

- 本工具是 **「ExpressVPN 中文助手」**（[expressvpn-zh-assistant](https://github.com/mrchen881006-fourth/expressvpn-zh-assistant)）的安装器；「ExpressVPN 中文助手」是 [汉化一切 / hanhua-everything](https://github.com/mrchen881006-fourth/hanhua-everything)（通用本地化引擎）与 [智能分流网络 / smart-network](https://github.com/mrchen881006-fourth/smart-network)（通用分流产品）的 ExpressVPN 落地实例。通用引擎与通用分流源码在各自独立仓库，本仓库不包含它们。
- 智能分流网络接入：本仓库 `integrations/smart-network/expressvpn.provider.json` 是 ExpressVPN 专属 Provider 配置；通用 smart-network 不内置 ExpressVPN，安装后用其 `provider set --file` 导入，详见 [integrations/smart-network/README.md](../integrations/smart-network/README.md)。本安装器的「智能分流」页管理的是 ExpressVPN 应用级 Split Tunnel，与通用 smart-network 的查表式按请求分流是两层能力。
- 如果它帮到了你，可以**完全自愿**地支持作者 **10 USDT（TRC-20 / Tron 网络）**：`TVi9di5dPZQySo37uLqEpRuABu13Cia2Ww`。界面“关于与支持”页提供复制按钮与二维码（已用独立解码器验证）。
- **自愿支持，不购买功能、不影响使用**：不付费也能使用全部功能，不提供付费特权，也不影响安装、还原或分流。转账前请核对地址与网络（TRC-20）；加密货币转账不可撤销，请谨慎操作。

## 8. 数据来源与许可提示

- 中文地名词典 `place_names_zh.json`（377 条）：由项目 `library/world-cities`（ODbL-1.0）与 ExpressVPN `data.json` 的地区/国家名生成，少量人工覆盖见项目任务档案；本安装器只嵌入该 377 条 `name → 中文` 映射，不嵌入 ExpressVPN 的完整 `data.json`。
- 中文界面翻译（1,551 条非空译文）及其 QM/RCC 构建细节见 [packages/expressvpn-zh/README.md](../packages/expressvpn-zh/README.md) 与 [manifest.json](../packages/expressvpn-zh/manifest.json)；本目录只使用构建产物 `translations.rcc`（由 `packages/expressvpn-zh/locales/translations.rcc` 嵌入）与地名词典。
- 本项目不主张对 ExpressVPN 商标、程序或数据的任何权利；所有对 ExpressVPN 的修改仅发生在本机合法安装的副本上，原始文件会先备份。若你是权利人并认为本项目有不妥之处，请通过仓库 Issue 联系。
