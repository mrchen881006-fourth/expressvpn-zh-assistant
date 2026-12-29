# 归属、第三方资源与声明

## 独立项目声明

「ExpressVPN 中文助手」是「汉化一切 / Hanhua Everything」与「智能分流网络 / smart-network」的 **ExpressVPN 落地实例**，是独立的开源社区项目，与 ExpressVPN 官方及其关联公司**没有隶属、合作、赞助或背书关系**。ExpressVPN、ExpressVPN 标志及相关产品名称是其各自权利人的商标。本项目不提供 VPN 服务、账号、订阅、节点，也不分发 ExpressVPN 客户端安装包或破解工具。

本项目只对使用者**合法安装并可正常使用的副本**做本地化与分流设置，所有修改均在用户本机完成，并保留备份与原版还原能力。

三产品关系与边界见 [README.md](README.md)：通用本地化引擎源码位于 [hanhua-everything](https://github.com/mrchen881006-fourth/hanhua-everything)，通用分流产品源码位于 [smart-network](https://github.com/mrchen881006-fourth/smart-network)；**本仓库只包含 ExpressVPN 专属汉化资产、安装器、Split Tunnel 管理、Provider 配置与实例文档/站点，不包含上述通用产品的源码**。

## 本项目原创内容

除另有说明外，本仓库中的代码、脚本、文档与原创中文翻译以 **GPL-3.0-only** 发布，见 [LICENSE](LICENSE)。  
ExpressVPN 的英文界面源文本、产品名称与客户端文件归其权利人所有；本仓库中的语言目录仅为互操作与本地化目的引用/翻译这些界面文本，不包含客户端程序本体。

## 第三方翻译与参考

### Hiddify Next

- 上游：<https://github.com/hiddify/hiddify-next>
- 文件：`assets/translations/zh-CN.i18n.json` 与 `en.i18n.json`（2026-12-29 拉取）
- 许可：GPL-3.0
- 用途：VPN/代理领域中文翻译记忆与术语参考。ExpressVPN 项目中有 114 条源文本与 Hiddify 英文键完全匹配；按上下文筛选后采用 2 条改动（`Transport → 传输方式`、`Your device → 您的设备`），其余保留更贴合语境的译法。

### Qt 官方中文翻译

- 上游：<https://github.com/qt/qttranslations>（参考 PySide6 6.12.1 自带翻译）
- 许可：LGPL-3.0 / GPL-3.0（以 Qt 项目许可证为准）
- 用途：术语与翻译记忆参考（1,638 条）。未直接批量覆盖 ExpressVPN 译文，未在运行时依赖 Qt 翻译文件。

### 世界城市/国家数据库

- 上游：`@winrisef/world-cities@0.1.138`，<https://github.com/WinriseF/world-cities>
- 许可：**ODbL-1.0**（Open Database License）
- 用途：生成国家/地区/城市中文名（原表 270 条 + 补齐 107 条 = 377 条）。
- 相关许可证与署名随附于 [licenses/ODbL-1.0.txt](licenses/ODbL-1.0.txt) 与 [licenses/world-cities-NOTICE.md](licenses/world-cities-NOTICE.md)。
- 如使用、修改或分发本项目的地区映射数据库，请遵守 ODbL 的署名与相同方式共享要求。

### Unicode CLDR

- 上游：<https://github.com/unicode-org/cldr-json>
- 许可：Unicode License v3
- 用途：国家/地区中文名交叉校验与少量参考。

### OpenCC

- 上游：<https://github.com/BYVoid/OpenCC>（`opencc-python-reimplemented` 0.1.7）
- 许可：Apache-2.0
- 用途：仅在构建阶段将混用的繁体中文地名转为简体。运行时不包含 OpenCC 代码。

### 其他地名参考

少数数据集缺失或需要可读性统一的地名参考中文维基百科/Wikidata 与通用译名（CC BY-SA / CC0），并在映射中保留人工覆盖记录。

## 运行时与系统组件

- Windows 一键安装器基于系统自带的 .NET Framework 4.8 与 Windows PowerShell 5.1 构建与运行，不分发第三方运行时。
- 本仓库不包含通用引擎 `hanhua-core` 与通用分流产品 `smart-network` 的源码或运行时；它们是独立仓库，依赖与许可以各自仓库说明为准。本仓库只提供 ExpressVPN 专属汉化资产、安装器与 Provider 配置。
- Qt 相关的 `qm` / `rcc` 文件格式由本项目代码处理；生成开发用资产时可能使用 Qt 工具链，但不随发布包分发 Qt 运行时。

## 无担保

本项目按“现状”提供，不附带任何明示或默示担保。修改第三方客户端可能影响其签名、自动更新或功能；请阅读 [FAQ 与免责声明](docs/faq.md)、[自愿支持说明](SUPPORT.md) 并自行评估。捐赠为自愿支持，不构成购买、投资或服务合同。
