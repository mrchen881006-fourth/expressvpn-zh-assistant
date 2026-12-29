# 接入「智能分流网络」：ExpressVPN Provider 配置

本目录是 **ExpressVPN 中文助手**（ExpressVPN 专属落地实例）提供给通用产品 [智能分流网络 / smart-network](https://github.com/mrchen881006-fourth/smart-network) 的 **ExpressVPN 专属适配**。

> **边界**：通用 smart-network 不内置 ExpressVPN，也不包含本文件；本仓库不包含 smart-network 源码。本文件只声明“如何调用本机已安装的 ExpressVPN 官方 CLI”，是两份独立产品之间的配置桥。

## 文件

- [`expressvpn.provider.json`](expressvpn.provider.json)：`smart-network.provider/1` 命令型 Provider 配置（status / connect / disconnect / ip 与状态映射）。

## 前置条件

1. 本机已通过官方渠道安装并登录 **ExpressVPN for Windows 14.4.x**，`expressvpnctl.exe` 位于默认路径 `C:\Program Files\ExpressVPN\expressvpnctl.exe`。
2. 已安装通用产品 **智能分流网络**（独立仓库：<https://github.com/mrchen881006-fourth/smart-network>；按其 README 安装 CLI / DSH 插件）。通用产品不内置 ExpressVPN Provider，需要你显式导入本配置。
3. 若你的 ExpressVPN 安装在其他盘符/目录，请先复制本配置并把顶层 `command` 改为你的实际可执行文件路径，再导入。

## 导入方式

安装通用 smart-network 后，使用其 **`provider set --file`** 命令导入本配置（在 smart-network 仓库根目录执行；以下命令对应 smart-network v1.0.0 的独立 CLI，若版本不同以该仓库 README 的 Provider 章节为准）：

```powershell
# 方式一：已安装 smart-network CLI
smart-network provider set --file integrations/smart-network/expressvpn.provider.json

# 方式二：直接运行 CLI 源码入口
node bin/smart-network.mjs provider set --file integrations/smart-network/expressvpn.provider.json
```

导入后可用 `smart-network provider show` 查看当前配置、`smart-network provider test` 只读检查状态查询与出口 IP 是否可用；`doctor` 可做只读体检。`provider set` 会校验 JSON 并写入 smart-network 的默认配置位置（`~/.smart-network/provider.json`），不会自动连接或断开 VPN。

> 本仓库发布前已用 **smart-network v1.0.0** 对配置做只读验证（未写入默认配置、未连接/断开 VPN）：
> `provider show --json --provider <本文件>` 退出码 0（识别为 `type=command`、`name=ExpressVPN`，并补齐默认超时字段）；`provider test --json --provider <本文件>` 退出码 0，返回 `state=disconnected`、`ip=null`。真实 `connect` / `disconnect` 与 `provider set --file` 写入尚未在本机执行，建议按你的 VPN 使用场景自行验收。

> 不要手动把本仓库文件复制到 `C:\Program Files\ExpressVPN`。本配置只读取官方 CLI 的状态与 IP，`connect`/`disconnect` 仍由你决定是否启用；它不会修改 ExpressVPN 的区域、协议、Split Tunnel 或系统代理/DNS/路由。

## 配置内容说明

| 字段 | 值 | 说明 |
| --- | --- | --- |
| `schema` | `smart-network.provider/1` | smart-network Provider 配置 schema |
| `type` | `command` | 通过本机命令查询/切换 VPN 状态 |
| `name` | `ExpressVPN` | 展示与识别名称 |
| `command` | `C:\Program Files\ExpressVPN\expressvpnctl.exe` | 顶层可执行文件（唯一一处路径） |
| `commands.status` | `["get", "connectionstate"]` | 参数数组：只读查询连接状态 |
| `commands.connect` | `["connect"]` | 参数数组：连接（沿用客户端当前配置） |
| `commands.disconnect` | `["disconnect"]` | 参数数组：断开 |
| `commands.ip` | `["get", "vpnip"]` | 参数数组：只读查询 VPN IP |
| `states.connected` | `Connected` | 已连接 |
| `states.disconnected` | `Disconnected` | 已断开 |
| `states.connecting` | `Connecting`、`Reconnecting` | 连接中 |
| `states.disconnecting` | `Disconnecting`、`DisconnectingToReconnect` | 断开中 |

`command` 是通用层执行的官方 CLI 可执行文件；`commands.*` 只是追加在它后面的参数数组，**不再重复 exe 路径**。`states` 是通用层解析官方 CLI 英文状态输出的映射；状态词以 ExpressVPN 14.4 的实际输出为准，版本变化后可能需要同步调整。

## 与 Split Tunnel 的关系

- **应用级 Split Tunnel**（本仓库安装器的「智能分流」页，14 个国内应用直连）由 ExpressVPN 官方 `set splittunnel` / `set split-app` 管理，是 **ExpressVPN 实例专属能力**，与 smart-network 的 Provider 配置互不替代。
- **通用 smart-network** 做的是查表式按请求分流：命中海外规则时临时 `connect`、结束/失败后 `disconnect`；它不配置 Split Tunnel，也不修改系统网络设置。两者可以同时使用，但请避免在同一时刻用其他脚本切换 ExpressVPN 区域/连接，以免与临时租约冲突。

## 已知限制

- 仅适用于 Windows 默认安装路径；其他安装位置需自行改路径（或待 smart-network 支持可移植命令写法）。
- 依赖官方 CLI 的英文状态输出与行为；ExpressVPN 升级后若输出变化，Provider 的 `states` 或命令需要更新。
- 需要本机已安装并已登录 ExpressVPN；本配置不提供 VPN 账号、节点、订阅或客户端安装包。
- 本仓库只负责提供配置；`provider set --file <路径>` 的具体参数与配置存放位置由 smart-network 决定（v1.0.0 默认为用户目录下的 `~/.smart-network/provider.json`）。

## 许可

本配置与说明以 **GPL-3.0-only** 发布，见仓库根 [LICENSE](../../LICENSE)。ExpressVPN 是其权利人的商标，本仓库与 ExpressVPN 官方无关。
