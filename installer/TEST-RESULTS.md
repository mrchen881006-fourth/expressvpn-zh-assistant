# 安装器测试与验证记录

- 日期：2026-12-29（Asia/Shanghai）；仓库整理为独立产品（`adapter/` → `packages/expressvpn-zh/`、链接指向本仓库）后重新构建与复测
- 环境：Windows x64；非管理员会话（Medium integrity，Medium Mandatory Level，`IsInRole(Administrator)=False`）；显示缩放 144 DPI（150%）；.NET Framework 4.8 `csc.exe` 14.8.10001.0；Windows PowerShell 5.1；Python 3.12（仅用于构建期资源生成与独立校验，不是安装器运行依赖）。
- 测试原则：**所有写入测试只在 `%TEMP%` 临时副本中进行**；未运行任何真实提权写入（真实 `C:\Program Files\ExpressVPN`、`ExpressVpnService` 重启、`expressvpnctl set`）；真实机器仅做了只读状态读取与 `get splittunnel` / `get split-app` 只读查询。未执行任何 git 操作。

本次整理内容：`adapter/` 迁移为 `packages/expressvpn-zh/`（与 `installer/build.ps1` 的相对路径一致），删除迁移前遗留的 `__pycache__`；安装器「关于与支持」页的仓库/FAQ 链接改为本仓库 `https://github.com/mrchen881006-fourth/expressvpn-zh-assistant`（FAQ 指向本仓库 `docs/faq.md`），并据此重新构建、重跑全部测试与 UI 截图。本仓库不包含通用引擎或通用 smart-network 源码（分别位于 `hanhua-everything` 与 `smart-network` 独立仓库）。

## 1. 最终构建产物（v1.0.0）

构建命令（任意工作目录均可）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1
```

结果：退出码 `0`。

| 产物 | 大小（字节） | SHA256 |
| --- | ---: | --- |
| `installer/dist/ExpressVPN-中文助手-v1.0.0.exe`（GUI，清单 `requireAdministrator`） | 435,712 | `7dcc2d6c061b772f0fc977b8797bda4e5745a37e2417b7e3c56942a8c4186720` |
| `installer/dist/ExpressVPN-中文助手-cli-v1.0.0.exe`（CLI，清单 `asInvoker`） | 435,200 | `f93255ee7ec9795c8876309d6e1e266b49526b290b1562376f7c79fcc6548175` |

> 上表是本次最终构建（仓库整理与链接替换为本仓库/FAQ 地址之后）的哈希；`csc` 每次编译会写入新的 PE 时间戳/MVID，重新构建后哈希会变化，请以 `dist/SHA256SUMS.txt` 与 `release/SHA256SUMS.txt` 为准。

`installer/dist/SHA256SUMS.txt` 已生成，内容与上表一致。`release/` 中的 ASCII 名资产 `ExpressVPN-zh-Assistant-v1.0.0.exe`、`ExpressVPN-zh-Assistant-cli-v1.0.0.exe` 与上述两个构建产物逐字节一致（大小与 SHA256 相同）。

构建后自检（由 `build.ps1` 执行并通过）：

- GUI 清单含 `requireAdministrator` 且不含 `asInvoker`；CLI 清单含 `asInvoker` 且不含 `requireAdministrator`；
- 两个 exe 均嵌入 6 个资源：`Hanhua.Translations.rcc`、`Hanhua.PlaceNames.json`、`Hanhua.ApplyData.ps1`、`Hanhua.Qr.png`、`Hanhua.Logo.png`、`Hanhua.Icon.ico`；
- 资源来源为仓库 `packages/expressvpn-zh/locales/translations.rcc` 与 `packages/expressvpn-zh/data/place_names_zh.json`、`installer/scripts/apply-data.ps1`、`installer/assets/*`，构建时嵌入，不复制进 `installer/`；`adapter/` 已不存在；
- 未做代码签名（未签名属预期，见 README）。

配套资产校验（Python 3.12，`python -m unittest discover -s tests -v`，位于 `packages/expressvpn-zh`）：**9 项全部通过**（TS 计数、占位符多重集、377 条地名、标签等长、QM/RCC 头、14 个应用、全量校验、manifest 哈希、无专有二进制）。

## 2. 冒烟测试 `tests/smoke.ps1`（Windows PowerShell 5.1）

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\smoke.ps1
```

**结果：退出码 `0`；通过 93 项，失败 0 项。** 全部使用合成夹具（假 exe 字节只含一处 UTF-16LE `Suomeksi`、合成原始 RCC、3 条原始翻译的最小 `data.json`、`clientsettings.json`、`version.txt 14.4.0+17595`），路径含空格与中文（`主流程 沙箱 (flow)`）；临时目录测试后已清理。

覆盖与结果摘要：

| 分组 | 结果 |
| --- | --- |
| 0. 环境与构建产物（CLI/GUI 存在、清单、6 个嵌入资源、377 条词典） | 全部 PASS |
| 1. 参数校验与沙箱护栏（缺目录；真实安装目录；真实备份目录；沙箱下 `--split-enable`；只读 status；文件未改动、未建 baseline） | 全部 PASS |
| 2. 版本护栏：`14.5.0+99999` → 退出码 3，文件未改，未建 baseline/state | 全部 PASS |
| 3. 无 baseline 还原 → 退出码 4，文件未改，未写 state | 全部 PASS |
| 4. 主流程：apply 独立期望校验（exe 仅 16 字节差异、大小不变、标签 0/1；RCC 哈希；377 条 fi/zh 377/377；新增条目仅 fi/zh；其他字段/其他语言/`country_groups`/`version` 保留；override 与 modernRegionMeta 深度一致；settings 仅 language 变化；baseline 为原版；时间戳备份；state.json 全字段；`--status` localized + 377/377） | 全部 PASS |
| 4b. 重复 apply（已汉化：跳过 exe 补丁，baseline 哈希不变，产物哈希幂等，新增 1 个 `apply-*` 备份） | 全部 PASS |
| 4c. restore（4 文件哈希回到初始、override 删除、baseline 保留、`restore-*` 备份保存当时已汉化文件与 override、state 反映还原）；再次 apply → restore 循环 | 全部 PASS |
| 5. 失败自动回滚与重试：用目录占住 override 路径，使 PowerShell 步骤在写完 data.json 后失败 → 非零退出、提示自动回滚、exe/rcc/data/settings 回到操作前、目录未被误删、state 记录 `apply-failed`、baseline 仍为原版；移除故障后重试成功并可完整还原 | 全部 PASS |
| 6. 基线损坏保护：篡改 baseline `data.json` → restore 退出码 4，当前已汉化文件不变，无新备份 | 全部 PASS |
| 7. 已汉化但基线丢失：再次 apply 退出码 4（不把已汉化文件写成基线），restore 退出码 4，现有文件保持不变 | 全部 PASS |

## 3. 真实原始样本测试 `tests/real-sample.ps1`（Windows PowerShell 5.1）

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\real-sample.ps1
# 本仓库为 products 独立产品布局：脚本自动解析到 <工作区>\projects\汉化一切\tasks\expressvpn-14.4-windows\source\pristine
# 参考 pack 自动解析到 <工作区>\projects\汉化一切\tasks\expressvpn-14.4-windows\pack（仅用于深度语义对照）
# 也可显式传入：-SampleDir <...\source\pristine> -PackDir <...\pack>
```

**结果：退出码 `0`；通过 28 项，失败 0 项。** 本次先以 `-SampleDir` / `-PackDir` 显式路径跑通 28/28；随后为 products 布局给脚本补充仓库相对自动解析候选（`..\projects\汉化一切\...` 与历史 `..\汉化一切\...`，保留 `-SampleDir` / `-PackDir` / 环境变量优先），再无参数复跑 28/28。全程 `--sandbox`（无管理员、不调用服务/`expressvpnctl`），未触碰真实安装目录，未把样本复制进仓库，临时沙箱已清理。

样本与结果数据：

- 样本 exe：`expressvpn-client.exe`，21,972,472 字节，FileVersion `14.4.0.100`（major.minor = 14.4），SHA256 `08e93cf6e3c1aac315bee04fd31c2eb8792d7ed10c15d6e8f6d3ca27e3fa0f4c`。
- 原始 `data.json`：231,099 字节，SHA256 `018150f8572a6131a1a7596e425853fa040c4718f3f87c446eaa646e74560a67`，`modernRegionMeta.translations` 270 条。
- 独立期望的补丁 exe（原字节仅替换 16 字节标签）：SHA256 `70130bf4d1fd3c3d49e0d07def71ef02ed1cf18cb2ff2ad5e543e1afe127a72f`；apply 后实际 exe 哈希与之相同，仅 16 字节变化，`Suomeksi=0`、`简体中文（中国）=1`，文件大小不变。
- 安装后 `translations.rcc` 哈希等于仓库最小语言包（155,154 字节，`b215fd30aa003dfa50700c0664f664029a4bd412d893e81695c41e3caefccb35`）。
- 安装后 `data.json`：243,908 字节，SHA256 `dbba65109f607a13c318bcf9a1b08b51765bd2c9cbf37f19732fd4eb51c20950`；`translations` 377 条（270 原有 + 107 补齐），fi 377/377、zh 377/377。
- 原有 270 条目的 16 种其他语言字段（da/de/es/fr/id/it/ja/ko/nl/no/pl/pt/ru/sv/th/tr 等）全部保留；`modernRegionMeta` 以外全部字段（含数组、空数组、null、数值、Unicode 字符串）深度相等；`country_groups` 与 `version` 不变。
- 新 `data.json` 与已验证参考 pack `pack/expressvpn-data-zh.json` **深度语义一致**；新 override 与 `pack/modern_region_meta_override.json` 深度语义一致；override 与 `data.json` 的 `modernRegionMeta` 深度一致。
- `clientsettings.json`：`language` 由 `en-US` 变为 `fi`，其余 45 个字段全部保持不变，字段数 46 → 46。
- baseline 保存样本原始 4 个文件（哈希等于样本）；manifest 记录 `14.4.0+17595` 与原始哈希；state.json 记录 `localized=true`、`lastAction=apply` 与当前 data 哈希；`--status` 报告已汉化、fi/zh 377/377。
- restore 后 4 个文件哈希与原始样本完全一致（exe 逐字节一致）、override 删除、state 记录 `localized=false` / `lastAction=restore` / 原始 data 哈希、baseline 仍保留且与样本一致。

另：独立 Python 校验（非安装器依赖）确认 apply-data.ps1 的输出与参考 `pack/expressvpn-data-zh.json` 语义完全相等（377 条，新增 107 条缺键，其他语言/字段零差异），与参考 apply 脚本行为一致；PS 5.1 对 231KB `data.json` 的 `ConvertFrom-Json` → `ConvertTo-Json -Depth 100 -Compress` 往返解析与原文件语义完全一致（约 200ms）。

## 4. UI 自检 `tests/ui-selfcheck.ps1`（Windows PowerShell 5.1）

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\ui-selfcheck.ps1            # 合成夹具沙箱预览
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\ui-selfcheck.ps1 -RealState # 本机真实状态只读预览
```

**结果：两次均退出码 `0`。**

- 沙箱预览：包装断言 **11/11 PASS**；应用内自检 **23/23 PASS**；输出 `docs/screenshots/{01-home.png, 02-split.png, 03-about.png, selfcheck.json}`（本次重建后截图 62,568 / 62,239 / 82,655 字节）。预览状态为：版本 `14.4.0+17595`、`已汉化`、中文地名 `377 / 377`、原始基线可还原、分流/服务为沙箱预览（未读取/不检测）。
- 本机真实只读：包装断言 **9/9 PASS**（真实模式少 2 项仅沙箱适用的断言）；应用内自检 **23/23 PASS**；输出 `docs/screenshots/real-readonly/`（本次重建后截图 63,911 / 60,649 / 82,655 字节）。真实只读状态：版本 `14.4.0+17595`、exe 已补丁、语言 `fi`、服务运行中、**智能分流已启用且为 14 条 bypass 规则**（通过 `expressvpnctl get *` 只读获取，窗口展示了真实启用状态与 14 个应用名单）；因非管理员会话读取 `C:\Program Files\ExpressVPN\data\data.json` 被 ACL 拒绝，界面如实显示“检测到汉化痕迹（data.json 需管理员权限读取）”“需要管理员权限读取”，未做任何写入。
- 窗口与布局诊断（本机 144 DPI）：窗口 996×720、客户区 990×680、字体为像素单位（按钮字高 20px、日志字高 16px），分页根面板 914×512，控件完整可见、无重叠/截断（据此修复了 150% DPI 下点数字号导致的重叠与分页底部按钮越界问题）。
- 界面自检包含：三页标题、主按钮/次按钮文案与可见性、默认勾选、状态卡片填充、名单可解析为 14 条、二维码已加载、支持地址正确、“自愿支持，不购买功能”声明、TRC-20 说明、真实仓库地址显示（`https://github.com/mrchen881006-fourth/expressvpn-zh-assistant`，文档常量以 `/docs/faq.md` 结尾）、仓库/文档链接使用正式名称。重建后的“关于与支持”页截图已人工核对：完整显示新仓库 URL 与页脚“ExpressVPN 中文助手 · 开源社区项目”，无截断/重叠。
- `site/assets/installer-{home,split,about}.png` 已同步为本次重建后的 `docs/screenshots/{01-home,02-split,03-about}.png`（逐字节一致）；站点其余截图/支持卡未改动。
- 说明：主程序 GUI exe（清单 `requireAdministrator`）在非管理员会话中未直接启动（会弹 UAC）；UI 自检使用同源、同资源、同 UI 代码的 `asInvoker` CLI 构建启动真实 WinForms 窗口并截图。主程序与 CLI 的两个 exe 仅清单/子系统不同。

## 5. 二维码与静态资源校验

- `assets/qr-trc20.png`（444×444，1,832 字节）由 `tools/make-assets.py`（qrcode + Pillow）生成；用独立解码库 **zxing-cpp** 解码得到 `TVi9di5dPZQySo37uLqEpRuABu13Cia2Ww`（与支持地址完全一致，格式 QR Code）。
- `assets/icon.ico` 40,978 字节（16/20/24/32/40/48/64/128/256 多尺寸）、`assets/logo.png` 15,647 字节（256px），由 Pillow 用 `msyhbd.ttc` 生成，已嵌入 exe 并用于窗口图标/标题栏/关于页。
- 仓库中 `installer/`（不含 `dist/`）无任何 ExpressVPN 专有文件：无 `expressvpn-client.exe`、`translations.rcc`、`data.json`、`clientsettings.json`、`expressvpn-data-zh.json` 等；`docs/screenshots` 只含本工具界面截图与自检报告。
- 全目录检索确认 `installer/` 的源码、文档与脚本中已无任何临时链接或未定文案；“关于与支持”页与 `AppInfo.cs` 均使用本仓库与 `docs/faq.md` 链接；旧仓库 `hanhua-everything` 只作为「汉化一切」通用引擎/上游介绍出现，`smart-network` 只作为通用分流产品出现。自检报告中的本机临时路径/用户目录已脱敏为 `%TEMP%` / `%USERPROFILE%`（`real-readonly/selfcheck.json` 保留默认安装路径 `C:\Program Files\ExpressVPN` 与 `%LOCALAPPDATA%` 等产品默认路径，不含用户名）。
- `integrations/smart-network/expressvpn.provider.json` 已按 lead 定稿的 `smart-network.provider/1` command schema 写入（顶层 `command` 为可执行文件，`commands.*` 仅参数数组），`release/` 内副本逐字节一致；JSON 可解析且字段/状态映射已核对。已用通用 smart-network v1.0.0 的 CLI 做只读校验：`provider show --json --provider <本配置>` 退出码 0（识别为 `type=command`、`name=ExpressVPN`，默认值 `timeoutMs=10000 / connectTimeoutMs=45000 / disconnectTimeoutMs=15000 / pollMs=500`）；`provider test --json --provider <本配置>` 退出码 0，返回 `state=disconnected`、`ip=null`，并明确“只读测试：未连接或断开 VPN”。**未执行** `provider set --file` 写入默认配置、也未做真实 `connect` / `disconnect` 端到端联调（见第 6 节）。

## 6. 未在本机执行的部分（需真实管理员环境验收）

1. **真实提权写入路径**：真实 `C:\Program Files\ExpressVPN` 上的 apply / restore、`ExpressVpnService` 停止/启动、`expressvpnctl set splittunnel` / `set split-app`、退出并重启真实 `expressvpn-client` 进程。当前会话非管理员，且任务明确禁止修改本机 `C:\Program Files\ExpressVPN` 与系统配置；因此这些步骤按已验证的参考脚本逻辑实现，并通过代码路径复用（`SplitRead` 只读、`StopGui`/`RestartService`/`CtlSet` 逻辑）与沙箱测试覆盖除服务/CLI 外的全部文件流程。建议在管理员环境按 README 第 3 节做一次真实端到端验收（安装 → 重启客户端看中文界面与地名 → 分流状态 → 还原）。
2. **主程序 GUI exe 直接启动**：因 `requireAdministrator` 清单需要交互式 UAC，本会话未直接启动；界面通过同源 `asInvoker` 构建的 `--self-check` 自检并截图。
3. **smart-network Provider 联调**：Provider 配置已通过通用 smart-network v1.0.0 的只读 `provider show` / `provider test --provider <本配置>` 校验（退出码 0，状态 `disconnected`）；尚未执行 `provider set --file` 写入默认配置位置，也未测试 `connect` / `disconnect` 真实连接流程（本次任务禁止改动真实 VPN 连接状态）。

以上未验证项不改变已交付的构建产物与文件逻辑验证结果，但在公开发布前请知悉并补充真机验收记录。

## 7. 复现命令

```powershell
# 构建
powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1 -Clean
# 冒烟（合成夹具，无管理员）
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\smoke.ps1
# 真实样本（可选；仅临时沙箱）
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\real-sample.ps1
# UI 自检与截图
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\ui-selfcheck.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File installer\tests\ui-selfcheck.ps1 -RealState
# 适配器资产校验（Python 3.10+ 标准库；9 项）
cd packages\expressvpn-zh
python -m unittest discover -s tests -v
```

真实样本测试的样本/参考 pack 路径解析顺序与 `-SampleDir` / `-PackDir` / 环境变量见 `tests/real-sample.ps1` 头部注释与 README 第 5.2 节；本仓库为 products 布局，脚本默认依次尝试 `..\projects\汉化一切\tasks\expressvpn-14.4-windows\...` 与 `..\汉化一切\tasks\...`，找不到时退出码 2（`-AllowMissing` 可跳过）。
