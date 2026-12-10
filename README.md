# MF8Framework

[![stars](https://img.shields.io/github/stars/ExcCoder/MF8Framework.svg)](https://github.com/ExcCoder/MF8Framework/stargazers)
[![forks](https://img.shields.io/github/forks/ExcCoder/MF8Framework?color=eb6ea5)](https://github.com/ExcCoder/MF8Framework/fork)
[![license](https://img.shields.io/badge/license-MIT-green.svg)](https://opensource.org/licenses/MIT)
[![Unity Version](https://img.shields.io/badge/unity-2021|2022|2023|6000-blue)](https://unity.com)
[![Platform](https://img.shields.io/badge/platform-Win%20%7C%20Android%20%7C%20iOS%20%7C%20Mac%20%7C%20Linux%20%7C%20WebGL-orange)]()

中文 | [English](#english)

> **MF8Framework** 是一个基于 [F8Framework](https://github.com/TippingGame/F8Framework) 二创魔改，融合了 **Luban 4.5.0（含 Unity 可视化工作台）** 与 **unity-mcp（MCP for Unity v10.0.0）** 的 Unity 游戏开发缝合框架：保留「按 F8 一键跑通全流程」的轻量开发体验，装好框架就能直接用 Luban 导表并接入 AI 协同开发。

---

## 一、核心缝合组件

| 组件 | 作用 | 在本仓库中的位置与改动 |
| --- | --- | --- |
| **[F8Framework](https://github.com/TippingGame/F8Framework)** | 游戏框架底座 | 提供资源/AB 管理、热更新、UI、本地化、FSM、流程、事件、对象池、网络、SDK 等核心模块与 F5/F8 构建流水线 |
| **[Luban 4.5.0](https://github.com/focus-creative-games/luban)** | 游戏配置表系统 | **已移除原框架自研 Excel 导表工具**，内置 Luban CLI (`Editor/LubanTool/Luban~/`) 与运行时 (`Plugins/Luban/`)，新增 Unity 可视化导表工作台，不再切出去改/跑 `.bat` |
| **[unity-mcp (v10.0.0)](https://github.com/CoplayDev/unity-mcp)** | AI ↔ Unity 桥接 | **已内联进 `Plugins/MCPForUnity/`**，适配嵌入式路径与包版本识别，安装框架即可直接配置 Antigravity / Cursor / Claude / VSCode 等 AI 客户端 |

---

## 二、安装方式

### 方式 1：Unity Package Manager（推荐）
1. 打开 Unity Editor → `Window` → `Package Manager`
2. 点击左上角 `+` → `Add package from git URL...`
3. 输入：
   ```text
   https://github.com/ExcCoder/MF8Framework.git
   ```
   UPM 会自动安装配套依赖 `com.unity.nuget.newtonsoft-json` 与 `com.unity.test-framework`。

### 方式 2：克隆 / 下载源码放入工程（方便直接改框架源码）
```text
git clone https://github.com/ExcCoder/MF8Framework.git
```
或直接下载 [ZIP 包](https://codeload.github.com/ExcCoder/MF8Framework/zip/refs/heads/main) 放入 `Assets/` 或 `Packages/`。
> 注意：如果直接复制源码到 `Assets/`，请确认 Package Manager 里已安装 `com.unity.nuget.newtonsoft-json` 与 `com.unity.test-framework`。

---

## 三、常用开发流程

### 1. Luban 可视化导表流程（`F7`）
彻底替代外部 `gen.bat` 批处理，全程在 Unity 内完成：

1. 菜单打开 **`开发工具/Luban 导表工具 _F7`**（或右键/菜单一键触发 **`开发工具/2: Luban导表-F8`**）。
2. **首次使用**：若当前工程还没有 `luban.conf`，在窗口顶部点击 **「初始化示例工程」**，自动在工程根目录生成 `Luban/`（含 `luban.conf`、`Defines/builtin.xml`、`Datas/__tables__.xlsx`、`DemoWorkSheet.xlsx`、`LocalizedStrings.xlsx`）。
3. **四个可视化标签页**：
   * **导表控制台**：支持 `一键导表 (代码 + 数据)`、`仅导出数据`、`仅生成代码`、`仅校验配置 (-f)`、PlayMode `运行中热重载`；可视化选择 `Target`（自动读取 `luban.conf`）、`Code Target`（`cs-bin`/`cs-simple-json` 等）、`Data Target`（`bin`/`json` 等）、常用 CLI 参数及命令行预览。
   * **配置表浏览**：自动读取 `__tables__.xlsx` 与数据目录，支持搜索、直接打开 Excel 表格、单表导出（`-o`）。
   * **luban.conf 编辑**：在 Inspector 风格界面中增删改 `groups`、`schemaFiles`、`dataDir`、`targets`、`xargs` 并保存。
   * **执行日志**：完整捕获 UTF-8 输出，支持按 Info / Warning / Error 过滤、搜索与复制。
4. **代码调用**：导表后会自动生成 `F8DataManager.cs`（含 `ILocalizationItem` 本地化实现），可通过 `FF8.Config.Tables` 访问全部配置表：
   ```csharp
   // 同步或异步加载全部配置后使用 Luban 原生 Tables
   FF8.Config.LoadAll();
   var item = FF8.Config.Tables.TbSheet1.Get(1);
   ```

### 2. AI 协同开发流程（内联 Unity-MCP）
1. 菜单打开 **`开发工具/MCP AI 工具 (Unity-MCP)`**（或 `Window/MCP for Unity/Toggle MCP Window`），首次导入也可通过 **`开发工具/MCP 初始化向导`** 检查本机 `python` / `uv` 环境。
2. 在客户端列表选择 **Antigravity / Cursor / Claude Code / Codex / VSCode / Rider** 等点击配置即可接入。
3. 仓库 `Tests/AISkills/` 内已附带框架各模块的 AI Skills 规范，配合 `unity-mcp` 可让 AI 直接按照 F8 规范读写场景、生成模块、操作 UI 和运行测试。

### 3. 运行、打包与热更新流程（`F8` / `F5`）
* **编辑器快速开发模式**：勾选 `开发工具/编辑器模式（勾选）`，运行时配置和资源直接走编辑器加载路径，无需频繁打 AssetBundle。
* **一键流水线 (`_F8`)**：菜单 `开发工具/1: F8Run _F8` 按序执行：Luban 导表（若启用且代码变更则自动等待编译完成继续）→ 生成热更新 DLL → 打包 AssetBundle。
* **完整打包 / 出热更包 (`_F5`)**：菜单 `开发工具/打包工具 _F5` 选择平台、版本号、远程地址与分包策略，面板内集成了 `【Luban 配置数据】` 开关及「配置表同 AB 批量加载」选项，支持构建 Player 与热更新包（及 Jenkins 命令行构建）。

---

## 四、内置模块与文档索引

* **框架入口参考**：[Launcher/GameLauncher.cs](https://github.com/ExcCoder/MF8Framework/blob/main/Launcher/GameLauncher.cs) | [Launcher/FF8.cs](https://github.com/ExcCoder/MF8Framework/blob/main/Launcher/FF8.cs)
* **扩展与工程化**：
  * [热更新版本管理](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/HotUpdateManager/README.md) | [HybridCLR 热更接入](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/HybridCLR/README.md) | [Obfuz 代码混淆](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Obfuz/README.md) | [AISkills 规范](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/AISkills/README.md)
* **核心运行时模块**：
  * [AssetManager（资源加载）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/AssetManager/README.md) | [ModuleCenter（模块中心）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Module/README.md) | [LogF8（日志）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Log/README.md) | [AudioManager（音频）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Audio/README.md)
  * [MessageManager（事件）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Event/README.md) | [TimerManager（计时器）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Timer/README.md) | [Tween（补间动画）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Tween/README.md) | [ReferencePool（引用池）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/ReferencePool/README.md)
  * [GameObjectPool（对象池）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/GameObjectPool/README.md) | [Localization（本地化）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Localization/README.md) | [FSMManager（状态机）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/FSM/README.md) | [DownloadManager（下载）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Download/README.md)
  * [UIManager（UI 管理）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/UI/README.md) | [InputManager（输入系统）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Input/README.md) | [ProcedureManager（流程）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Procedure/README.md) | [StorageManager（存储）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Storage/README.md)
  * [SDKManager（原生 SDK 与构建文档）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/SDKManager/README.md) | [NetworkManager（KCP/TCP/WebSocket）](https://github.com/ExcCoder/MF8Framework/blob/main/Tests/Network/README.md)

---

## 五、致谢与开源协议

本项目基于以下开源项目二次整合与改造，感谢各位原作者的开源贡献：

* [TippingGame/F8Framework](https://github.com/TippingGame/F8Framework)（框架主体）
* [focus-creative-games/luban](https://github.com/focus-creative-games/luban)（配置表解决方案）
* [CoplayDev/unity-mcp](https://github.com/CoplayDev/unity-mcp)（Unity MCP Bridge）
* [ICSharpCode.SharpZipLib](https://github.com/icsharpcode/SharpZipLib) / [kcp2k](https://github.com/MirrorNetworking/kcp2k) / [Telepathy](https://github.com/MirrorNetworking/Telepathy) / [SimpleWebTransport](https://github.com/James-Frowen/SimpleWebTransport) / [LitJson](https://github.com/LitJSON/litjson)

本项目遵循 [MIT License](https://github.com/ExcCoder/MF8Framework/blob/main/LICENSE.md)。

---

## English

**MF8Framework** is a derivative Unity game framework built on top of [F8Framework](https://github.com/TippingGame/F8Framework), integrating **Luban 4.5.0 (with an in-Editor visual workbench)** and **unity-mcp (MCP for Unity v10.0.0)** out of the box.

### What's Integrated
* **[F8Framework](https://github.com/TippingGame/F8Framework)**: AssetBundle/Resource management, hot-update pipeline, UI, Localization, FSM, Procedure, Event, Audio, Pooling, Tween, Input, Storage, SDK, and KCP/TCP/WebSocket networking.
* **[Luban 4.5.0](https://github.com/focus-creative-games/luban)**: Replaces the original built-in Excel exporter. Includes bundled Luban CLI (`Editor/LubanTool/Luban~/`) & runtime (`Plugins/Luban/`), plus a visual Editor window (`开发工具/Luban 导表工具 _F7`) for `luban.conf` editing, table browsing, export/validation (`-f`), play-mode hot reload, and automatic `F8DataManager` + `ILocalizationItem` generation.
* **[unity-mcp v10.0.0](https://github.com/CoplayDev/unity-mcp)**: Embedded under `Plugins/MCPForUnity/` with UPM dependencies (`com.unity.nuget.newtonsoft-json`, `com.unity.test-framework`). Open `开发工具/MCP AI 工具 (Unity-MCP)` to connect Antigravity, Cursor, Claude Code, Codex, VSCode, Rider, etc.

### Installation
* **Unity Package Manager (Git URL)**: `https://github.com/ExcCoder/MF8Framework.git`
* **Manual Clone**: `git clone https://github.com/ExcCoder/MF8Framework.git` (if copied into `Assets/`, ensure `com.unity.nuget.newtonsoft-json` and `com.unity.test-framework` are installed in Package Manager).

### Quick Workflow
1. **Tables (`F7`)**: Open `开发工具/Luban 导表工具 _F7` → initialize sample workspace if needed → export code & data (`FF8.Config.Tables`).
2. **AI (`MCP`)**: Open `开发工具/MCP AI 工具 (Unity-MCP)` → configure your AI IDE/agent alongside `Tests/AISkills/`.
3. **Build (`F8` / `F5`)**: Press **F8** for `F8Run` pipeline (Luban → HotUpdate DLL → AssetBundles) or **F5** for Player / Hot-Update builds.

### Credits & License
Built with [F8Framework](https://github.com/TippingGame/F8Framework), [Luban](https://github.com/focus-creative-games/luban), [unity-mcp](https://github.com/CoplayDev/unity-mcp), [SharpZipLib](https://github.com/icsharpcode/SharpZipLib), [kcp2k](https://github.com/MirrorNetworking/kcp2k), [Telepathy](https://github.com/MirrorNetworking/Telepathy), [SimpleWebTransport](https://github.com/James-Frowen/SimpleWebTransport), and [LitJson](https://github.com/LitJSON/litjson). Released under the [MIT License](https://github.com/ExcCoder/MF8Framework/blob/main/LICENSE.md).
