# ExpressVPN 14.4 Windows 简体中文适配器

这是独立产品「ExpressVPN 中文助手」的 ExpressVPN 专属汉化资产，也是 Windows 一键安装器的数据来源。它只包含**我们的中文译文、中文地名映射与补丁规则**，不包含 ExpressVPN 客户端本体、原始翻译包或完整用户数据。

- 本实例仓库：<https://github.com/mrchen881006-fourth/expressvpn-zh-assistant>
- 通用本地化引擎「汉化一切」：<https://github.com/mrchen881006-fourth/hanhua-everything>

> 三产品关系：**ExpressVPN 中文助手 = 汉化一切（通用本地化引擎）× 智能分流网络（通用分流产品）的 ExpressVPN 落地实例**。通用引擎源码不在本仓库中；本目录只保留 ExpressVPN 专属数据。

## 适用版本

- 产品：ExpressVPN for Windows x64
- 已验证版本：`14.4.0+17595`
- 安装器准入：`14.4.x`；其他版本会拒绝写入
- 平台：Windows 10/11 x64
- 许可：GPL-3.0-only；第三方归属见根 [NOTICE.md](../../NOTICE.md)

## 内容

```text
locales/
  client.zh_CN.ts        Qt Linguist XML：1,554 条消息 / 220 个上下文
  client.zh_CN.qm        编译后的中文目录（1,552 条消息，其中 1,551 条非空译文）
  translations.rcc       最小 Qt 资源包：只含我们的中文目录（fi 与 zh_CN 两个别名）
data/
  place_names_zh.json    377 条国家/地区/城市中文名（英文名 → 中文）
  label_patch.json       exe 内 UTF-16LE「Suomeksi」→「简体中文（中国）」等长替换规则
  bypass_apps.json       14 个已验证的国内应用进程名
build_assets.py          可选的 QM/RCC 重建与资产校验脚本
manifest.json            文件哈希、计数与限制
tests/test_assets.py     标准库自动化校验
```

## 精确的计数：1,554 / 1,553 / 1,552 / 1,551 分别是什么？

- TS 共有 1,554 条消息，其中 1 条源文与译文都为空（Qt 元数据条目）；
- 1,553 条有非空译文；其中 `TimeProtectedCard` 的 `S` 与 `T` 两个源文各出现两次（分别表示周内不同日期），`lrelease` 会按 `(context, source)` 合并重复键 → 1,551 个唯一非空键；
- 编译后的 `client.zh_CN.qm` 实测包含 **1,552 条消息**（1,551 条非空译文 + 1 条空元数据条目），QTranslator 可正常加载；
- 历史任务记录中的「1,552 条有效译文」指的就是 QM 消息条数；本公开文档把 QM 消息数与非空译文数分开写清。

占位符按多重集合校验（允许语序调整），0 处不匹配；`UpsellDialog` 中 `%1`/`%2` 因中文语序交换，属于正常情况。

## 地名来源

- 基础 270 条来自 `@winrisef/world-cities@0.1.138`（ODbL-1.0）与 Unicode CLDR，经 OpenCC 统一简体，并对少量可读性/缺失项做人工覆盖；
- 补齐 107 条原表缺失的区域/国家名，合计 **377** 条（248 个区域名 + 219 个国家/地区名全部覆盖）；
- 完整来源、许可证与人工覆盖记录见根 [NOTICE.md](../../NOTICE.md)、[licenses/](../../licenses/) 与历史任务档案（本仓库以本文件与 NOTICE 为准）。

## 安装方式

普通用户请直接下载并运行 [Releases](https://github.com/mrchen881006-fourth/expressvpn-zh-assistant/releases/latest) 中的 Windows 中文助手安装器（详见 [安装器 README](../../installer/README.md)）。安装器会：

1. 校验 ExpressVPN 14.4.x 与管理员权限；
2. 备份原始文件到 `C:\ProgramData\HanhuaEverything\baseline`；
3. 原位替换已安装 exe 的语言标签（等长、只影响 8 个 UTF-16 code unit）；
4. 复制最小 `translations.rcc`；
5. 将本包 377 条地名合并进用户本机 `data/data.json`（不改动/不分发完整原始文件）；
6. 设置 `language=fi`，开启 Split Tunnel 并添加绕过进程；
7. 重启 `ExpressVpnService` 并校验。

**不要手动把本仓库文件覆盖到 `Program Files\ExpressVPN`。** 用安装器才能保证备份、版本检查、地名合并与回滚。

## 校验与重建

校验仅需 Python 3.10+ 标准库：

```powershell
cd packages\expressvpn-zh
python build_assets.py
python -m unittest discover -s tests -v
```

如修改了 `client.zh_CN.ts`，需要安装 Qt 工具（开发机用 PySide6 6.12.1）后重建 QM 与 RCC：

```powershell
python -m pip install pyside6
python build_assets.py --build --write-manifest
```

`build_assets.py` 只从本目录的 TS 生成 QM，并生成仅含中文目录的最小 RCC；**不会读取或重新打包 ExpressVPN 原始翻译**。

## 已知限制

- 复用 `fi` 语言槽并显示为「简体中文（中国）」；并非官方新增 `zh-CN`。
- `Add-ons`、`Go Mobile`、`MCP Server Enabled` 仍为英文（硬编码/品牌标签）。
- 最小 RCC 替换后客户端不再包含其他语言；还原会恢复原始多语言资源。
- 修改 exe 会使 ExpressVPN 原数字签名失效；ExpressVPN 自动更新可能覆盖汉化，重跑安装器即可。
- 仅 `14.4.0+17595` 经过真实安装与界面验收；其他 14.4.x 构建未逐一验证。

## 许可与独立声明

本项目与 ExpressVPN 官方无关，不提供 VPN 账号、节点、安装包或订阅。原创译文/映射/脚本以 GPL-3.0-only 发布；英文界面源文本与 ExpressVPN 商标归其权利人所有。第三方翻译与 ODbL 地名数据归属见根 [NOTICE.md](../../NOTICE.md)、[SUPPORT.md](../../SUPPORT.md) 与 [LICENSE](../../LICENSE)。
