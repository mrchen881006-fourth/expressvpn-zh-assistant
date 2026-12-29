# ExpressVPN 中文助手

**三产品中的第三个：ExpressVPN 落地实例。** 先看两个通用产品：

- [汉化一切 / Hanhua Everything](https://github.com/mrchen881006-fourth/hanhua-everything) —— 通用本地化引擎：Qt TS/QM、JSON i18n、Gettext PO、翻译记忆、QA、编译与软件资源发现。
- [智能分流网络 / smart-network](https://github.com/mrchen881006-fourth/smart-network) —— VPN 无关的通用分流产品：Provider 架构（command / http / module）、本地 HTTP 代理、PAC、DSH 插件与独立 CLI。

**本仓库是「汉化一切」×「智能分流网络」的 ExpressVPN 实例**：为已合法安装并登录的 **ExpressVPN 14.4 Windows 客户端** 提供简体中文界面、377 条中文地名、14 个国内应用直连与一键还原；只包含 **ExpressVPN 专属数据、安装器、Split Tunnel 管理与 Provider 配置**。

> 独立开源项目，与 ExpressVPN 官方无隶属、合作或背书关系。不提供 VPN 账号、节点、订阅、安装包或破解；不捆绑 VPN 本体。

**快速入口**：[下载安装包](#下载与安装) · [安装器文档](installer/README.md) · [FAQ](docs/faq.md) · [验证记录](installer/TEST-RESULTS.md) · [发布说明](release/RELEASE_NOTES_v1.0.0.md) · [接入 smart-network](integrations/smart-network/README.md)

---

## 一、三产品关系

| 产品 | 仓库 | 职责 | 源码是否在本仓库 |
| --- | --- | --- | --- |
| 汉化一切（通用引擎） | [mrchen881006-fourth/hanhua-everything](https://github.com/mrchen881006-fourth/hanhua-everything) | 可复用的本地化工程能力：提取、翻译记忆、补缺、QA、编译、资源发现、通用 GUI/CLI | **否** |
| 智能分流网络（通用分流） | [mrchen881006-fourth/smart-network](https://github.com/mrchen881006-fourth/smart-network) | VPN 无关 Provider 架构、查表式按请求分流、本地 HTTP 代理与 PAC、DSH 插件、独立 CLI | **否** |
| **ExpressVPN 中文助手（本仓库）** | [mrchen881006-fourth/expressvpn-zh-assistant](https://github.com/mrchen881006-fourth/expressvpn-zh-assistant) | ExpressVPN 专属汉化资产（译文/QM/RCC、377 条地名、标签补丁规则、14 应用名单）、Windows 一键安装器、应用级 Split Tunnel 管理、ExpressVPN Provider 配置、实例文档与站点 | **是（仅本实例自身）** |

**与上游的边界**

- **属于本实例**：`packages/expressvpn-zh/` 的 ExpressVPN 汉化资产、`installer/` 的 C# 安装器与测试、`integrations/smart-network/expressvpn.provider.json`、实例文档与站点。
- **属于通用产品**：通用本地化引擎源码与通用分流源码（Provider 框架、代理/PAC、DSH 插件等）分别位于 `hanhua-everything` 与 `smart-network` 两个独立仓库。**本仓库不包含、也不再分发它们的源码**。
- 三个仓库独立发布、各自维护许可证与支持方式；本仓库只在文档中链接通用产品，并在 `integrations/` 提供一份 ExpressVPN 专属 Provider 配置供 smart-network 导入。

---

## 二、功能

- **一键汉化**：把 ExpressVPN 14.4.x 的界面切换为简体中文，并处理 Qt 翻译目录与后台缓存。
  - 译文资产：`client.zh_CN.ts` 共 1,554 条消息（220 个上下文，1,553 条非空译文，1,551 个唯一可译键）；编译为 `client.zh_CN.qm`（1,552 条消息，1,551 条非空译文）与最小 `translations.rcc`（155,154 字节，`fi` / `zh_CN` 两个别名）。
  - 原位标签补丁：把 `expressvpn-client.exe` 中唯一的 UTF-16LE `Suomeksi` 等长替换为 `简体中文（中国）`（仅 16 字节变化，文件大小不变），复用 `fi` 语言槽；**不分发客户端本体或原始翻译包**。
  - 已知硬编码/品牌标签 `Add-ons`、`Go Mobile`、`MCP Server Enabled` 仍为英文，详见[已知限制](#六已知限制与未验证项)。
- **377 条中文地名**：248 个区域名 + 219 个国家/地区名；安装时合并进本机 `data/data.json` 的 `modernRegionMeta.translations`（`fi`/`zh` 槽；原 270 条补齐到 377 条，其他语言与字段保留），同步 `modern_region_meta_override.json`，并重启 `ExpressVpnService` 让服务重新加载缓存。
- **一键还原**：首次安装前把原版 `expressvpn-client.exe`、`translations.rcc`、`data.json`、`clientsettings.json` 备份到 `%ProgramData%\HanhuaEverything\baseline`；还原时校验基线、恢复原版文件、删除 override、关闭 Split Tunnel 并重启服务。每次安装/还原前还有时间戳备份，失败自动回滚。
- **14 个国内应用 Split Tunnel**：在安装器中开启 ExpressVPN 的应用级 Split Tunnel，默认绕过 `Weixin.exe`、`WeChat.exe`、`WeChatAppEx.exe`、`WXWork.exe`、`DingtalkLauncher.exe`、`DingTalk.exe`、`DingtalkScheme.exe`、`douyin.exe`、`Doubao.exe`、`QQScLauncher.exe`、`QQ.exe`、`wps.exe`、`wpscloudsvr.exe`、`360se.exe`；可在「智能分流」页增删进程名并同步。**这是 ExpressVPN 实例专属能力**（基于官方 `expressvpnctl` 的 `set splittunnel` / `set split-app`），不是通用 smart-network 的功能。
- **安全与边界**：安装器不联网、不收集遥测、无支付流程、无运行时下载；仅操作本机已合法安装的副本；支持只读 `--status`、`--split-status` 与全沙箱测试。
- **CLI 与自动化**：GUI/CLI 两构建同源同资源，CLI 带 `--apply`、`--restore`、`--split-*`、`--sandbox` 等参数，详见 [installer/README.md](installer/README.md)。

---

## 三、下载与安装

### 发布资产（v1.0.0）

Release 资产位于本仓库 [`release/`](release/)（由维护者统一发布到 GitHub Releases；本仓库不自动上传）：

| 资产 | 说明 | 大小（字节） | SHA256 |
| --- | --- | ---: | --- |
| [`ExpressVPN-zh-Assistant-v1.0.0.exe`](release/ExpressVPN-zh-Assistant-v1.0.0.exe) | 图形界面主程序（`requireAdministrator`，启动弹 UAC） | 435,712 | `7dcc2d6c061b772f0fc977b8797bda4e5745a37e2417b7e3c56942a8c4186720` |
| [`ExpressVPN-zh-Assistant-cli-v1.0.0.exe`](release/ExpressVPN-zh-Assistant-cli-v1.0.0.exe) | CLI / 自动化构建（`asInvoker`，不弹 UAC；沙箱测试用） | 435,200 | `f93255ee7ec9795c8876309d6e1e266b49526b290b1562376f7c79fcc6548175` |
| [`expressvpn.provider.json`](release/expressvpn.provider.json) | smart-network 的 ExpressVPN Provider 配置（纯文本） | 511 | `175b77fecf106aa5cee5d74381b6813b5b72bab4043f05f8cc50a50e9c8a93ad` |
| [`RELEASE_NOTES_v1.0.0.md`](release/RELEASE_NOTES_v1.0.0.md) | 发布说明 | — | — |
| [`SHA256SUMS.txt`](release/SHA256SUMS.txt) | 资产校验清单（UTF-8 无 BOM） | — | — |

> 安装器本地构建产物在 `installer/dist/`（文件名含中文，内容与 `release/` 的 ASCII 名资产逐字节一致）。重新构建后哈希会变化，请以 `release/SHA256SUMS.txt` / `installer/dist/SHA256SUMS.txt` 为准。[TEST-RESULTS.md](installer/TEST-RESULTS.md) 记录了最终构建与测试的真实哈希。

### 安装四步

1. **安装官方客户端**：从 ExpressVPN 官方渠道安装 **Windows x64 14.4.x**（已验证 `14.4.0+17595`），并**至少启动、登录过一次**。本项目不提供 VPN 安装包、账号或节点。
2. **下载并核对**：下载 `ExpressVPN-zh-Assistant-v1.0.0.exe`，核对 [`SHA256SUMS.txt`](release/SHA256SUMS.txt)。安装器**未做代码签名**，SmartScreen 提示“未知发布者”属于预期；请只从本仓库 Release 下载。
3. **一键安装**：关闭正在进行的网络工作后双击运行，在 UAC 选择“是”；确认首页状态卡片，按需保留“启用国内应用直连”，点击 **“一键安装中文版”**。安装器会备份原版、补丁 exe、写入最小中文语言包、合并 377 条地名、设置 `language=fi`、配置 Split Tunnel 并重启 `ExpressVpnService`（VPN 会短暂中断）。
4. **使用与还原**：完成后按提示打开 ExpressVPN，界面与位置列表即中文。需要恢复英文/原版时，在同一安装器点 **“还原原版”** 并二次确认。自动更新后重跑一次安装器即可。

更细的界面说明、参数表、备份结构、恢复条件见 [installer/README.md](installer/README.md)；建议先看 [FAQ](docs/faq.md)。

---

## 四、接入「智能分流网络」

本仓库提供 ExpressVPN 专属 Provider 配置：[`integrations/smart-network/expressvpn.provider.json`](integrations/smart-network/expressvpn.provider.json)（`schema: smart-network.provider/1`，`type: command`）。顶层 `command` 指定本机官方 `expressvpnctl.exe`，`commands.*` 仅为参数数组：`["get","connectionstate"]`、`["connect"]`、`["disconnect"]`、`["get","vpnip"]`，并映射 `Connected`、`Disconnected`、`Connecting`/`Reconnecting`、`Disconnecting`/`DisconnectingToReconnect`。

- **通用 smart-network 不内置 ExpressVPN Provider**；需要你先安装通用产品，再显式导入本配置。
- 导入方式：安装通用 smart-network 后，用其 **`provider set --file`** 命令导入（以下命令对应 smart-network v1.0.0 独立 CLI，若版本不同以该仓库 README 的 Provider 章节为准）：

  ```powershell
  smart-network provider set --file integrations/smart-network/expressvpn.provider.json
  # 或直接运行源码入口
  node bin/smart-network.mjs provider set --file integrations/smart-network/expressvpn.provider.json
  ```

- 配置默认假定 ExpressVPN 装在 `C:\Program Files\ExpressVPN\`；其他位置请先改 JSON 顶层的 `command`（只有这一处可执行文件路径）。
- **不要混淆两种分流**：本仓库安装器配置的是 **ExpressVPN 应用级 Split Tunnel**（按进程名直连）；通用 smart-network 做的是 **查表式按请求分流**（命中海外规则时短暂连接、结束即断开，并可选本地 HTTP 代理/PAC）。两者由不同产品实现，可配合使用，但请避免并发切换 ExpressVPN 连接。

详见 [integrations/smart-network/README.md](integrations/smart-network/README.md)。

---

## 五、仓库结构

```text
expressvpn-zh-assistant/
├─ README.md                    本文件（实例定位、安装、边界、限制）
├─ NOTICE.md / SUPPORT.md / LICENSE   归属与第三方许可 / 自愿支持 / GPL-3.0-only
├─ packages/expressvpn-zh/       ExpressVPN 专属汉化资产（不是通用引擎）
│  ├─ locales/                  client.zh_CN.ts / client.zh_CN.qm / translations.rcc
│  ├─ data/                     place_names_zh.json（377 条）/ label_patch.json / bypass_apps.json（14 个）
│  ├─ build_assets.py           资产重建与校验（可选，Python 标准库）
│  ├─ manifest.json             文件哈希与计数
│  └─ tests/test_assets.py      9 项资产校验
├─ installer/                   Windows 一键安装器（C# WinForms / .NET Framework 4.8）
│  ├─ build.ps1                 仅用系统 csc.exe 构建 GUI + CLI
│  ├─ src/ scripts/ assets/ manifests
│  ├─ tests/                    smoke.ps1（93 项）/ real-sample.ps1（28 项）/ ui-selfcheck.ps1
│  ├─ docs/screenshots/         UI 截图与 selfcheck.json（沙箱预览 + 本机只读）
│  ├─ README.md / TEST-RESULTS.md
│  └─ dist/、obj/               构建产物与中间文件（gitignore，可重建）
├─ integrations/smart-network/  ExpressVPN Provider 配置与接入说明
├─ docs/                        faq.md 与支持卡片图片
├─ site/                        静态产品站点（可 file:// 直接打开）
├─ release/                     v1.0.0 发布资产（GUI/CLI exe、provider、发布说明、校验清单）
└─ licenses/                    ODbL-1.0 与 world-cities 归属
```

**本仓库不包含**：通用引擎源码（`hanhua-everything` 的 `hanhua-core` / 通用 GUI / 打包脚本等）、通用 smart-network 源码（Provider 框架 / 查表调度 / 代理 / PAC / DSH 插件）、ExpressVPN 客户端本体、ExpressVPN 原始语言包或完整 `data.json`。

---

## 六、已知限制与未验证项

- **仅支持 ExpressVPN 14.4.x**；目前只对 **`14.4.0+17595`** 做过真实样本与界面验收，其他 14.4.x 未逐一验证；非 14.4.x、结构不符或被其他工具修改过的客户端会被拒绝。
- **真实提权写入路径未实跑**：当前所有测试都在 `%TEMP%` 沙箱副本中完成；真实 `C:\Program Files\ExpressVPN` 的 apply / restore、`ExpressVpnService` 停止/重启、`expressvpnctl set splittunnel` / `set split-app` 写入、以及重启真实客户端，**尚未在本机实际执行**（本机仅做了只读状态查询）。公开发布前请在管理员环境按 [installer/README.md](installer/README.md) 第 3 节完成一次真机端到端验收。`requireAdministrator` 的 GUI exe 也未直接启动过（弹 UAC）；界面用同源 `asInvoker` CLI 构建自检、截图验证。
- **安装器未签名**：SmartScreen 可能提示“未知发布者”；修改 `expressvpn-client.exe` 会使 ExpressVPN 原数字签名失效。请核对 `release/SHA256SUMS.txt`。
- **自动更新**：ExpressVPN 自动更新可能覆盖汉化与分流，重新运行安装器即可；若更新后的文件不是原版或基线版本不一致，安装器会停止并说明。
- **最小 RCC**：安装后客户端只保留中文语言目录（`fi` / `zh_CN` 别名），其他界面语言会消失；点「还原原版」可恢复原始多语言资源。
- **英文标签**：`Add-ons`、`Go Mobile`、`MCP Server Enabled` 为硬编码/品牌标签，仍是英文；不声称 100% 全中文。
- **Split Tunnel 是应用级**：按进程名绕过，**不按网站域名**；浏览器访问国内网站仍走 VPN（除非把浏览器加入名单）；`expressvpnctl` 只接受无空格的进程名；修改需要管理员权限。分流写入为逐条命令，没有跨命令事务回滚，失败后可重试同步（幂等）。
- **还原依赖基线**：基线丢失/损坏、或与当前版本不一致时还原会被阻止；若客户端已被汉化且基线丢失，本工具无法安全还原，需要重新安装官方客户端。
- **环境**：Windows 10/11 x64 + .NET Framework 4.8 + Windows PowerShell 5.1；非 Windows 不支持。界面按 996×720 像素设计；非管理员读不到真实 `data.json` 时会如实提示“需要管理员权限读取”。
- **Provider 配置**：依赖 ExpressVPN 官方 CLI 的英文状态输出与默认安装路径；smart-network 的 `provider set --file` 具体命令与配置位置以通用产品实际版本为准。本配置已用 smart-network v1.0.0 的只读 `provider show` / `provider test --provider <配置>` 验证通过（识别为 ExpressVPN、状态 `disconnected`）；**未执行** `provider set --file` 写入默认配置，也未做真实 `connect`/`disconnect` 端到端联调（见验证记录）。
- **合规**：请仅用于已合法安装并登录的 ExpressVPN 副本，遵守所在地法律法规、软件许可与服务条款；不保证绕过任何地区限制。

测试与验证记录（本机实际结果）见 [installer/TEST-RESULTS.md](installer/TEST-RESULTS.md)；常见问题与隐私/安全说明见 [docs/faq.md](docs/faq.md)。

---

## 七、自愿支持

所有功能免费开源，不设付费墙、激活码或捐赠解锁。如果它确实帮到了你，可以**完全自愿**地支持作者 **10 USDT（TRC-20 / Tron 网络）**：

```text
TVi9di5dPZQySo37uLqEpRuABu13Cia2Ww
```

- 只使用 **TRON（TRC-20）** 网络上的 **USDT**；不要用 ERC-20 / BEP-20 / TRC-10 或其他币种。
- **自愿支持，不购买功能、不影响使用**；不提供优先客服、退款、投资回报或付费特权。
- 转账前请核对地址与网络；链上转账不可撤销，建议先小额测试。详见 [SUPPORT.md](SUPPORT.md)。

---

## 八、许可证与归属

- 除另有说明外，本仓库的代码、脚本、文档与原创中文翻译以 **GPL-3.0-only** 发布，全文见 [LICENSE](LICENSE)。
- ExpressVPN 英文界面源文本、产品名称与客户端文件归其权利人所有；本仓库不包含客户端本体、原始翻译包或完整用户数据，仅以互操作与本地化目的引用/翻译界面文本。与 ExpressVPN 官方无关。
- 第三方翻译参考（Hiddify Next、Qt 官方中文翻译）、世界城市数据（`@winrisef/world-cities`，**ODbL-1.0**）、Unicode CLDR、OpenCC 等的归属与许可详见 [NOTICE.md](NOTICE.md)；随附 [licenses/ODbL-1.0.txt](licenses/ODbL-1.0.txt) 与 [licenses/world-cities-NOTICE.md](licenses/world-cities-NOTICE.md)。
- 使用、修改或分发其中的地区映射数据库时，请遵守 ODbL 的署名与相同方式共享要求；分发本仓库或修改版时请遵守 GPL-3.0-only。
- 通用引擎「汉化一切」与通用分流「智能分流网络」的源码、许可与支持分别见各自仓库；本仓库不重新授权它们。
