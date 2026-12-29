# ExpressVPN 中文助手 v1.0.0 发布说明

发布日期：2026-12-29

**ExpressVPN 中文助手 = 汉化一切 × 智能分流网络的 ExpressVPN 实例。** 本版本为已合法安装并登录的 **ExpressVPN 14.4 Windows x64** 客户端提供一键简体中文界面、377 条中文地名、14 个国内应用 Split Tunnel 直连与一键还原；同时提供一份供通用「智能分流网络」导入的 ExpressVPN Provider 配置。

> 非官方开源项目，与 ExpressVPN 官方无隶属、合作或背书关系；不提供 VPN 账号、节点、订阅、安装包或破解，不捆绑 VPN 本体。

## 一、三个仓库的关系

| 产品 | 仓库 | 职责 | 是否包含在本发布物 |
| --- | --- | --- | --- |
| 汉化一切 / hanhua-everything | <https://github.com/mrchen881006-fourth/hanhua-everything> | 通用本地化引擎（Qt TS/QM、JSON i18n、Gettext、翻译记忆、QA、编译） | 否（独立产品） |
| 智能分流网络 / smart-network | <https://github.com/mrchen881006-fourth/smart-network> | VPN 无关的通用分流产品（Provider、查表式按请求分流、本地代理/PAC、DSH 插件、CLI） | 否（独立产品） |
| **ExpressVPN 中文助手（本仓库）** | <https://github.com/mrchen881006-fourth/expressvpn-zh-assistant> | ExpressVPN 专属汉化资产、Windows 安装器、应用级 Split Tunnel 管理、ExpressVPN Provider 配置、实例文档/站点 | 是（本发布物） |

- 汉化资产（译文/QM/RCC、377 条地名、标签补丁规则、14 应用名单）与安装器属于本实例。
- 通用引擎与通用分流源码在各自独立仓库；**本发布物与源码仓库均不包含它们**。
- 通用 smart-network **不内置 ExpressVPN**；本发布物附带的 `expressvpn.provider.json` 是实例侧的外部配置，安装通用产品后用 `provider set --file` 导入。

## 二、资产清单

`SHA256SUMS.txt`（UTF-8 无 BOM）覆盖下表全部资产（不含其自身）。`installer/dist/` 中同名中文文件名的构建产物与以下两个 ASCII 名 exe **逐字节一致**。

| 文件 | 说明 | 大小（字节） | SHA256 |
| --- | --- | ---: | --- |
| `ExpressVPN-zh-Assistant-v1.0.0.exe` | 图形界面主程序；WinExe，清单 `requireAdministrator`（启动弹 UAC） | 435,712 | `7dcc2d6c061b772f0fc977b8797bda4e5745a37e2417b7e3c56942a8c4186720` |
| `ExpressVPN-zh-Assistant-cli-v1.0.0.exe` | CLI / 自动化构建；清单 `asInvoker`（不弹 UAC；`--sandbox` 与测试使用） | 435,200 | `f93255ee7ec9795c8876309d6e1e266b49526b290b1562376f7c79fcc6548175` |
| `expressvpn.provider.json` | 通用 smart-network 的 ExpressVPN Provider 配置（`smart-network.provider/1`，`type: command`） | 511 | `175b77fecf106aa5cee5d74381b6813b5b72bab4043f05f8cc50a50e9c8a93ad` |
| `RELEASE_NOTES_v1.0.0.md` | 本发布说明 | 见 `SHA256SUMS.txt` | 见 `SHA256SUMS.txt` |
| `SHA256SUMS.txt` | 校验清单（UTF-8 无 BOM，`<sha256> *<文件名>`） | — | — |

> 两个 exe 同源、同资源、同版本信息，仅清单与子系统不同；安装器未做代码签名，SmartScreen 提示“未知发布者”属于预期。重新构建会因 PE 时间戳/MVID 改变哈希，请始终以随附 `SHA256SUMS.txt` 为准。

## 三、安装（四步）

1. **安装官方客户端**：从 ExpressVPN 官方渠道安装 Windows x64 **14.4.x**（已验证 `14.4.0+17595`），至少启动、登录一次；本工具不提供 VPN 安装包、账号或节点。
2. **下载并核对**：下载 `ExpressVPN-zh-Assistant-v1.0.0.exe`，用 `SHA256SUMS.txt` 核对哈希。请只从本仓库 Releases 下载。
3. **一键安装**：保存好正在进行的网络工作；双击 GUI exe，在 UAC 选择“是”；确认首页状态卡片，按需保留“启用国内应用直连”，点击 **“一键安装中文版”**。安装器会备份原版、打 16 字节语言标签补丁、写入最小中文语言包、合并 377 条地名、设置 `language=fi`、配置应用级 Split Tunnel 并重启 `ExpressVpnService`（VPN 会短暂中断）。
4. **使用与还原**：完成后按提示打开 ExpressVPN。需要恢复英文/原版时，在同一安装器点 **“还原原版”** 并二次确认。自动更新后重跑一次安装器即可。

命令行/自动化请用 CLI 构建，支持 `--apply`、`--restore`、`--status`、`--split-*`、`--sandbox` 等，详见[安装器文档](../installer/README.md)。**不要手动把文件覆盖到 `Program Files\ExpressVPN`。**

## 四、本版本功能

- **一键汉化**：`client.zh_CN.ts` 共 1,554 条消息（220 个上下文、1,553 条非空译文、1,551 个唯一可译键）→ `client.zh_CN.qm` 1,552 条消息（1,551 条非空译文）；最小 `translations.rcc` 155,154 字节；仅保留中文语言目录。
- **377 条中文地名**：248 个区域名 + 219 个国家/地区名；安装时合并到本机 `data/data.json` 的 `modernRegionMeta.translations`（`fi`/`zh` 槽，原 270 条补齐 107 条，其他语言与字段保留），同步 override 并重启服务。
- **16 字节原位标签补丁**：`expressvpn-client.exe` 中唯一的 UTF-16LE `Suomeksi` 等长替换为 `简体中文（中国）`，文件大小不变；不分发客户端本体或原始翻译包。
- **一键还原与回滚**：首次安装前保存原版基线（`%ProgramData%\HanhuaEverything\baseline`）；每次安装/还原前时间戳备份；失败自动回滚；基线缺失/损坏/版本不一致时拒绝还原。
- **14 个国内应用 Split Tunnel**：微信、企业微信、钉钉、抖音、豆包、QQ、WPS、360 浏览器等；可在安装器「智能分流」页增删进程名并同步规则。
- **接入通用智能分流**：`expressvpn.provider.json` 顶层 `command` 指定 `C:\Program Files\ExpressVPN\expressvpnctl.exe`，`commands` 仅为参数数组（`status: ["get","connectionstate"]`、`connect`、`disconnect`、`ip: ["get","vpnip"]`），并映射 `Connected` / `Disconnected` / `Connecting` / `Reconnecting` / `Disconnecting` / `DisconnectingToReconnect`。安装通用 smart-network 后以 `provider set --file` 导入，详见[接入说明](../integrations/smart-network/README.md)。如安装路径不同，改顶层 `command` 一处即可。
- **隐私**：安装器不联网、无遥测、无广告、无支付流程、无运行时下载；不捆绑 VPN 本体；不包含通用引擎或通用 smart-network 源码。

## 五、验证摘要（本机实际执行）

- **安装器构建**：`powershell -NoProfile -ExecutionPolicy Bypass -File installer/build.ps1 -Clean` 退出码 0；GUI/CLI 清单（`requireAdministrator` / `asInvoker`）与 6 个嵌入资源自检通过，未签名属预期。
- **适配器资产校验**：`packages/expressvpn-zh` 下 `python -m unittest discover -s tests -v`：**9 / 9 通过**。
- **冒烟测试** `installer/tests/smoke.ps1`：**93 / 93 通过**（合成夹具：apply → 校验 → 重跑 → restore → 失败回滚 → 基线保护；全部在 `%TEMP%`）。
- **真实原始样本** `installer/tests/real-sample.ps1`：**28 / 28 通过**（仅临时沙箱副本；未触碰真实 `Program Files\ExpressVPN`；样本与 pack 不进入仓库）。
- **UI 只读自检**：沙箱预览包装断言 11/11、应用内 23/23；本机真实状态只读 9/9、应用内 23/23；截图与报告见 `installer/docs/screenshots/`。
- 详细记录、样本/输出哈希与复现命令见 [installer/TEST-RESULTS.md](../installer/TEST-RESULTS.md)。

## 六、已知限制与未验证项

- **仅支持 ExpressVPN 14.4.x**；目前只对 **`14.4.0+17595`** 做过真实样本与界面验收，其他 14.4.x 未逐一验证；其他版本或结构不符的客户端会被拒绝。
- **真实提权写入路径未实跑**：真实 `C:\Program Files\ExpressVPN` 上的 apply/restore、`ExpressVpnService` 重启、`expressvpnctl set` 写入与真实客户端重启尚未在本机执行；本机只做了只读状态查询。公开发布前请在管理员环境完成一次真机端到端验收。
- **GUI 主程序 exe 未直接启动**：因 `requireAdministrator` 需交互式 UAC；界面通过同源 `asInvoker` CLI 构建的 `--self-check` 自检并截图验证。
- **安装器未签名**；修改 `expressvpn-client.exe` 会使 ExpressVPN 原数字签名失效。
- **自动更新**可能覆盖汉化与分流；重跑安装器即可。更新后文件非原版或基线版本不一致时安装器会停止并说明。
- **最小 RCC**：安装后只保留中文语言目录（`fi` / `zh_CN` 别名），其他界面语言消失；还原可恢复原始多语言资源。
- **英文标签**：`Add-ons`、`Go Mobile`、`MCP Server Enabled` 为硬编码/品牌标签，仍为英文；不声称 100% 全中文。
- **Split Tunnel 是应用级**：按进程名绕过，不按网站域名；Chrome 等浏览器访问国内站点仍走 VPN（除非加入名单）。规则写入为逐条命令，无跨命令事务回滚，失败后可重试（幂等）。
- **还原依赖基线**：基线缺失/损坏/版本不一致时拒绝还原；若已汉化且基线丢失，需重新安装官方客户端。
- **Provider 配置只做了只读校验**：按定稿 `smart-network.provider/1` command schema 写入，并通过通用 smart-network v1.0.0 的只读 `provider show` / `provider test --provider <配置>`（识别为 ExpressVPN，`state=disconnected`、`ip=null`，退出码 0）；**未执行** `provider set --file` 写入默认配置，也未测试真实 `connect` / `disconnect` 端到端流程。`provider set --file` 命令与配置存放位置以 smart-network 实际版本为准。
- **环境**：Windows 10/11 x64 + .NET Framework 4.8 + Windows PowerShell 5.1；非 Windows 不支持。
- **合规**：请仅用于已合法安装并登录的 ExpressVPN 副本，遵守所在地法律法规、软件许可与服务条款；不保证绕过任何地区限制。

## 七、自愿支持

所有功能免费开源，不设付费墙、激活码或捐赠解锁。如果它帮到了你，可以**完全自愿**地支持作者 **10 USDT（TRC-20 / Tron 网络）**：

```text
TVi9di5dPZQySo37uLqEpRuABu13Cia2Ww
```

仅使用 **TRON（TRC-20）** 网络上的 **USDT**；不要使用 ERC-20 / BEP-20 / TRC-10 或其他币种。自愿支持不购买功能、不影响使用，不提供优先客服、退款或投资回报。转账前请核对地址与网络；链上转账不可撤销。详见 [SUPPORT.md](../SUPPORT.md)。

## 八、许可证与归属

- 除另有说明外，本仓库代码、脚本、文档与原创中文翻译以 **GPL-3.0-only** 发布，见 [LICENSE](../LICENSE)。
- ExpressVPN 英文界面源文本、产品名称与客户端文件归其权利人所有；本发布物不包含客户端本体、原始翻译包或完整用户数据，与 ExpressVPN 官方无关。
- 第三方翻译参考、世界城市数据（ODbL-1.0）、Unicode CLDR、OpenCC 等的归属与许可见 [NOTICE.md](../NOTICE.md) 与 [licenses/](../licenses/)。
- 通用引擎「汉化一切」与通用分流「智能分流网络」的源码与许可见各自独立仓库；本发布物不包含、不重新授权它们。
