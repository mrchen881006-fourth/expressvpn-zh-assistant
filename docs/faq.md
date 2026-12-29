# ExpressVPN 中文助手 · 常见问题与边界说明

本文档是 **ExpressVPN 中文助手**（`expressvpn-zh-assistant`）实例的 FAQ，覆盖安装、还原、分流、隐私与三产品关系。安装参数与实现细节见 [installer/README.md](../installer/README.md)，真实验证结果见 [installer/TEST-RESULTS.md](../installer/TEST-RESULTS.md)。

## 1. 定位与关系

### 这是 ExpressVPN 官方中文版吗？

不是。ExpressVPN 官方 Windows 客户端没有简体中文。本项目是独立的开源社区工具，与 ExpressVPN 官方没有隶属、合作、赞助或背书关系；不提供 VPN 安装包、账号、节点、订阅或破解。它只对你**本机已合法安装并登录**的 ExpressVPN 14.4.x 做本地化与分流设置，并保留原版基线与还原能力。

### 它和「汉化一切」「智能分流网络」是什么关系？

- [汉化一切 / hanhua-everything](https://github.com/mrchen881006-fourth/hanhua-everything)：**通用本地化引擎**（Qt TS/QM、JSON i18n、Gettext、翻译记忆、QA、编译、通用 GUI/CLI）。源码在独立仓库。
- [智能分流网络 / smart-network](https://github.com/mrchen881006-fourth/smart-network)：**VPN 无关的通用分流产品**（Provider 架构、查表式按请求分流、本地 HTTP 代理、PAC、DSH 插件）。源码在独立仓库。
- **ExpressVPN 中文助手（本仓库）**：两者的 **ExpressVPN 落地实例**。只保留 ExpressVPN 专属汉化资产、安装器、应用级 Split Tunnel 管理与 Provider 配置；**不包含通用引擎源码，也不包含通用 smart-network 源码**。

### 本仓库里有什么？

`packages/expressvpn-zh/`（汉化资产）、`installer/`（Windows 安装器与测试）、`integrations/smart-network/`（ExpressVPN Provider 配置）、`site/`（静态站点）、`docs/`、`release/`、`licenses/`、`NOTICE.md`、`SUPPORT.md`、`LICENSE`。

## 2. 兼容性与安装

### 支持哪些 ExpressVPN 版本？

仅 Windows 10/11 x64 上的 **ExpressVPN 14.4.x**；目前只对 **`14.4.0+17595`** 做过真实样本与界面验收，其他 14.4.x 未逐一验证。非 14.4.x、结构不符或被其他工具修改过的客户端会被友好拒绝，不写入任何文件。

### 安装前需要什么？

1. 从官方渠道安装 ExpressVPN 14.4.x Windows x64，并至少启动、登录过一次（需要 `%LOCALAPPDATA%\ExpressVPN\clientsettings.json`）。
2. 管理员账户（主程序清单 `requireAdministrator`，会弹 UAC）。
3. 保存好正在进行的网络工作：安装/还原会退出客户端并重启 `ExpressVpnService`，VPN 会短暂中断。

### 安装器会修改哪些文件？备份在哪里？

- 备份：首次安装把原版 `expressvpn-client.exe`、`translations.rcc`、`data/data.json`、`clientsettings.json` 保存到 `%ProgramData%\HanhuaEverything\baseline`；每次安装/还原前再在 `%ProgramData%\HanhuaEverything\backups\` 留时间戳备份。
- 修改：`expressvpn-client.exe` 的 16 字节语言标签、`translations.rcc`（替换为仅含中文的最小语言包）、`data/data.json`（`modernRegionMeta.translations` 的 `fi`/`zh` 槽，补齐到 377 条）、`data/modern_region_meta_override.json`、`clientsettings.json` 的 `language=fi`，以及通过 `expressvpnctl` 设置应用级 Split Tunnel。
- **不会**修改系统代理、DNS、路由、hosts 或防火墙，不联网下载任何 ExpressVPN 文件。

### 自动更新后变回英文怎么办？

重新打开安装器点「一键安装中文版」。自动更新会替换被修改的文件；安装器会保留第一次保存的原版基线，重复安装不会把已汉化文件误当原版。若版本仍是 14.4.x 且更新后的文件为原版，旧基线会自动归档到 `baseline-archive\` 并重建；若版本或文件状态异常，会停止并说明。

### 如何还原？

安装器「汉化」页 →「还原原版」→ 二次确认（默认“否”）。CLI 真实模式需显式 `--restore --yes`。还原会恢复 4 个原始文件、删除 override、关闭 Split Tunnel 并重启服务；**基线会保留**，可随时重新安装。基线缺失、损坏或版本不一致时还原会被阻止，此时不会拿当前文件“猜原版”。

### 为什么安装后还有几个英文词？

`Add-ons`、`Go Mobile`、`MCP Server Enabled` 是客户端硬编码/品牌标签，不在翻译目录中。我们如实列为已知限制，不声称 100% 全中文；另见下文“最小语言包”。

### 最小语言包会怎样？

安装器嵌入并写入的 `translations.rcc` 只有 155,154 字节，仅包含我们的中文目录（`fi` 与 `zh_CN` 两个别名）；替换后客户端不再包含其他界面语言。还原会恢复原始多语言资源。这样做的原因是不分发 ExpressVPN 的原始翻译文件。

## 3. 智能分流

### 安装器里的「智能分流」和通用 smart-network 是同一件事吗？

不是，两层能力由不同产品实现：

- **本仓库安装器 · 应用级 Split Tunnel（ExpressVPN 实例专属）**：调用 ExpressVPN 官方 `expressvpnctl` 开启 Split Tunnel，把 14 个国内应用（微信/企业微信/钉钉/抖音/豆包/QQ/WPS/360 浏览器等）加入绕过名单直连，其他程序继续走 VPN。可在「智能分流」页自由增删进程名并同步；规则写入是逐条命令、幂等，无跨命令事务回滚。
- **通用 smart-network · 查表式按请求分流**：命中海外规则时短暂 `connect` ExpressVPN、结束/失败后 `disconnect`，并可选本地 HTTP 代理/PAC；它不配置 Split Tunnel，也不内置 ExpressVPN Provider。本仓库只提供 [`integrations/smart-network/expressvpn.provider.json`](../integrations/smart-network/expressvpn.provider.json) 供其导入。

### Split Tunnel 是按网站域名分流吗？

不是。ExpressVPN Windows 的 Split Tunnel 是**应用级（按进程名）**，名单内应用直连，其余流量走 VPN。浏览器默认不在名单中，所以 Chrome/Edge 访问国内网站仍走 VPN；如需浏览器直连，可把浏览器进程名加入名单或关闭 VPN。`expressvpnctl` 只接受无空格的进程名（相对 basename），不能填完整路径。

### 如何把 ExpressVPN 接入通用 smart-network？

先安装通用 [smart-network](https://github.com/mrchen881006-fourth/smart-network)，再用其 `provider set --file` 导入本仓库的 `integrations/smart-network/expressvpn.provider.json`。配置默认调用 `C:\Program Files\ExpressVPN\expressvpnctl.exe`；其他安装位置请先改 JSON 顶层 `command` 路径。详见 [integrations/smart-network/README.md](../integrations/smart-network/README.md)。

### 开启分流/临时租用 VPN 时，其他软件会受影响吗？

- Split Tunnel 按进程生效：未列入绕过名单的程序走 VPN。
- smart-network 的临时租用期间，ExpressVPN 作为系统级隧道会影响整机默认出口，结束后自动断开；它不是容器级隔离。
- 请勿在同一时刻用其他脚本/插件切换 ExpressVPN 区域或连接/断开，以免并发冲突。

## 4. 隐私、安全与权限

### 安装器会联网或上传数据吗？

不会自动联网，不收集遥测，没有统计、广告、支付流程或运行时下载。仅在以下情况启动其他程序：你点击仓库/文档链接（默认浏览器）、你选择打开 ExpressVPN、以及真实安装/还原/分流时调用系统服务与 `expressvpnctl`。

### 它会读取哪些本机数据？

仅 ExpressVPN 安装目录下的版本文件、`expressvpn-client.exe`、`translations.rcc`、`data/data.json`、`override`，用户目录的 `clientsettings.json`，以及 `%ProgramData%\HanhuaEverything\` 下的基线/备份/状态；分流状态通过 `expressvpnctl` 只读查询。不读取账号密码、订阅凭据、浏览器数据或其他无关文件。

### 为什么 SmartScreen 会警告？

安装器**没有代码签名**，且修改 `expressvpn-client.exe` 会使 ExpressVPN 原有数字签名失效。这是预期现象；请核对 [release/SHA256SUMS.txt](../release/SHA256SUMS.txt) 中的哈希后再运行。

### 为什么说“真实提权路径未实跑”？

当前验证都在 `%TEMP%` 的沙箱副本中完成（合成夹具 + 真实原始样本）；真实 `C:\Program Files\ExpressVPN` 的 apply/restore、服务重启、`expressvpnctl set` 写入以及重启真实客户端**尚未在本机实际执行**（本机只做了只读状态查询）。安装器 GUI 的 `requireAdministrator` 构建也未直接启动，界面由同源 `asInvoker` CLI 构建自检并截图验证。请在管理员环境按 [installer/README.md](../installer/README.md) 第 3 节做一次真机端到端验收后再公开分发。

### 沙箱模式是什么？

`--sandbox` 要求同时显式给出 `--install-dir`、`--appdata-dir`、`--backup-root`，且三者都不得是真实目录；不要求管理员，强制跳过服务、`expressvpnctl` 和自动启动，拒绝 `--split-*` 操作。所有自动化测试都用它，不会触碰真实安装目录。

### 我应该如何报告安全问题？

请通过本仓库 GitHub Issues 私下/谨慎地报告（不要附带 ExpressVPN 账号、token 或完整日志中的敏感信息）；在问题修复前请避免公开细节。支持方式见 [SUPPORT.md](../SUPPORT.md)。

## 5. 支持与许可

### 不付费会限制功能吗？

不会。所有功能免费开源，没有付费墙、激活码或捐赠解锁。10 USDT（TRC-20 / Tron 网络）只是**完全自愿**的支持建议，地址 `TVi9di5dPZQySo37uLqEpRuABu13Cia2Ww`；不提供付费特权、优先客服或退款。详见 [SUPPORT.md](../SUPPORT.md)。

### 许可证是什么？

除另有说明外，本仓库代码、脚本、文档与原创中文翻译以 **GPL-3.0-only** 发布，见 [LICENSE](../LICENSE)。第三方归属见 [NOTICE.md](../NOTICE.md)；地名数据含 ODbL-1.0 内容，见 [licenses/](../licenses/)。通用引擎与通用分流源码的许可分别见各自仓库。

### 我能用这个仓库去汉化别的软件吗？

本仓库只包含 ExpressVPN 适配资产与安装器；汉化其他软件请使用通用引擎 [汉化一切 / hanhua-everything](https://github.com/mrchen881006-fourth/hanhua-everything)。它不是“万能自动翻译器”：Qt TS/QM、JSON i18n、Gettext 等格式有现成能力，加固二进制、硬编码文本与专有格式仍需逐软件分析。
