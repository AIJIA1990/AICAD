# AICAD

> ⚠️ **开发中 / 暂勿使用**
> 当前版本存在已知问题（会话串回复、代码执行不稳定等），正在修复中。请勿下载 Release DLL 用于实际使用；源码与发布包也将随后更新。

> ⚠️ **Work in Progress / Not Ready for Use**
> This version has known issues (session reply mix-up, unstable code execution, etc.) and is under active fixing. Please do not use the released DLL in real workflows. Source and releases will be updated.

AICAD — AutoCAD 里的 AI 助手面板 / An AI assistant panel inside AutoCAD.

AICAD 是一个运行在 AutoCAD 内部的 AI 助手插件（DLL），用于在 CAD 内完成对话与绘图/命令辅助。  
它提供面板式交互与命令行入口，可连接 OpenCode、LM Studio 或 Ollama（OpenAI 兼容接口），支持 OpenCode 中的部分 free 模型以及本地已部署模型，并可将模型回复中的 `cad` / `lisp` 代码块自动执行到当前图纸。

> **免责声明 / 使用范围说明**：本插件目前仅适用于一些简单场景的辅助应用，不适合复杂绘图或复杂工程场景；相关复杂场景尚未实测。你可以自行尝试，但请务必先在测试图纸中验证，并自行评估结果准确性与操作风险。

> **安全提示**：本插件会执行模型生成的 CAD/LISP 代码。请先在测试图纸中使用，执行前做好备份，避免在重要图纸上直接运行未经确认的指令。

## 截图 / Screenshots

![AICAD 界面](docs/jiemian.png)

![AICAD 绘图示例](docs/huntu.png)

## 功能概览

- AutoCAD 内面板交互（`AICAD`）
- 支持多种后端连接：
  - OpenCode
  - LM Studio：`http://127.0.0.1:1234`（OpenAI 兼容 `/v1/models`、`/v1/chat/completions`）
  - Ollama：`http://127.0.0.1:11434`（OpenAI 兼容接口，备用）
- 自动执行模型回复中的代码块：
  - ```cad```：按行执行 AutoCAD 命令
  - ```lisp```：执行 AutoLISP 表达式
- 提供图纸/文档相关命令（如 `AICADDOCS`）

## 命令

| 命令 | 说明 |
|---|---|
| `AICAD` | 打开 AICAD 面板 |
| `AICADCLOSE` | 关闭 AICAD 面板 |
| `AICADDOCS` | 图纸/文档相关功能（按插件内实现） |
| `AI` | 命令行透明模式入口（可在命令行直接输入提示词） |
| `AICADREG` | 授权/注册相关对话框（如启用授权校验时使用） |

## 支持版本

- 支持范围：**AutoCAD 2022 – AutoCAD 2026（前期版本）**
- **AutoCAD 2026 后期版本：未实测**

当前仓库提供的构建目标：

| AutoCAD 版本 | 构建目标 | 项目文件 |
|---|---|---|
| AutoCAD 2022 – 2024 | .NET Framework 4.8 (`net48`) | `plugin/AICAD.net48.csproj` |
| AutoCAD 2025 – 2026（前期版本） | .NET 8 (`net8.0-windows`) | `plugin/AICAD.net8.csproj` |

> 说明：仓库内 `.csproj` 默认 `AcadDir` 指向 AutoCAD 2024 / 2026 安装目录；用于其他同框架版本时，请修改 `AcadDir`（或传入 `-p:AcadDir="..."`）后再编译验证。

## 环境要求

- Windows
- 对应版本的 AutoCAD
- 后端/模型服务（按需选择）
  - OpenCode
  - [LM Studio](https://lmstudio.ai/)：开启本地 Server（默认 `1234` 端口）
  - [Ollama](https://ollama.com/)：本地服务（默认 `11434` 端口）

## 目录结构

```text
AICAD/
├─ README.md
├─ LICENSE
├─ .gitignore
├─ AICAD_start.lsp            # 可选启动脚本（需修改 base 路径）
└─ plugin/
   ├─ AICAD.cs                # 主源码
   ├─ AICAD.net48.csproj      # AutoCAD 2022–2024 (net48)
   └─ AICAD.net8.csproj       # AutoCAD 2025–2026 (net8-windows)
```

## 构建

### 方式 1：Visual Studio

1. 用 Visual Studio 打开对应 `.csproj`。
2. 检查 `AcadDir`（或 AutoCAD 程序集引用路径）是否与本机安装路径匹配（如 `AcCoreMgd` / `AcDbMgd` / `AcMgd`）。
3. 选择 `Release` 配置编译。

### 方式 2：dotnet CLI（需本机 SDK/引用匹配）

在 `plugin` 目录执行：

```bash
dotnet build AICAD.net48.csproj -c Release
dotnet build AICAD.net8.csproj -c Release
```

如果 AutoCAD 安装目录不同，可传入 `AcadDir`：

```bash
dotnet build AICAD.net48.csproj -c Release -p:AcadDir="C:\Program Files\Autodesk\AutoCAD 2024"
dotnet build AICAD.net8.csproj -c Release -p:AcadDir="C:\Program Files\Autodesk\AutoCAD 2026"
```

编译产物（默认输出）：

- `build/net48/DaiMaAICAD.dll`（AutoCAD 2022–2024，net48）
- `build/net8/DaiMaAICAD.dll`（AutoCAD 2025–2026，net8-windows）

> 说明：AutoCAD 托管程序集（`AcCoreMgd/AcDbMgd/AcMgd`）来自本机 AutoCAD 安装目录，不包含在仓库中。输出路径已在 `.csproj` 中配置为 `build/net48` 与 `build/net8`。

## 安装与加载

### 手动加载

1. 启动 AutoCAD。
2. 在命令行输入 `NETLOAD`。
3. 选择与你的 CAD 版本对应的 DLL。
4. 执行命令 `AICAD` 打开面板。

### 使用启动脚本（可选）

仓库内提供了 `AICAD_start.lsp`：

1. 打开 `AICAD_start.lsp`，把 `base` 改成你的 AICAD 项目目录（以 `\\` 结尾）。
2. 在 CAD 中 `APPLOAD` 加载该 LSP。
3. 执行 `AICADUI`（脚本会尝试加载对应 DLL 并打开 `AICAD`）。

## 使用说明

1. 启动并确认你要使用的后端可用（OpenCode / LM Studio / Ollama）。
2. 在 CAD 中执行 `AICAD` 打开 AICAD 面板。
3. 在面板中选择后端/模型。
4. 在 CAD 命令行按下方格式输入自然语言需求。
5. 若模型返回 `cad` / `lisp` 代码块，插件会尝试自动执行。
6. 如需关闭面板，执行 `AICADCLOSE`。

### 命令行对话（CAD 命令行）

所有命令和自然语言输入都在 CAD 命令行进行。使用格式：

1. 在命令行输入 `ai` + 空格
2. 出现 `AICAD> :` 提示后，输入自然语言需求

示例：

```text
命令: ai
AICAD> : 画一个直径300mm的圆
```

### 对话面板说明

- 面板用于查看对话与执行结果（命令输出/提示信息）。
- 可在面板中选择后端与模型。
- 面板中的下拉对话框可用于切换/选择会话（例如查看或恢复已有对话）。长时间连续使用时建议新建对话，避免上下文被“污染”。所谓污染，通常是指历史消息过多或混入错误/无关内容后，模型会把旧上下文当作参考，导致理解偏差、指令遗忘、回复质量下降，甚至重复之前的错误操作。
- 自然语言需求在 CAD 命令行输入（格式见上文）。
- 当模型返回可执行代码块时，插件会尝试自动执行；执行结果会在 CAD 命令行/面板中反馈。

### 快速自检（建议）

- 先在空白测试图纸中执行 `AICAD`，确认面板能正常打开。
- 先测试简单指令，确认本地模型连接和代码块执行正常。
- 确认无误后，再在正式图纸中使用。

### 已测试示例

当前仅测试过一些简单绘图（如圆、矩形/方形等基本图形）。自然语言指令可以正常使用，例如：

```text
命令: ai
AICAD> : 画一个直径300mm的圆
```

## 常见问题

### 1. `NETLOAD` 后命令不可用

- 检查是否加载了正确版本的 DLL（AutoCAD 2022–2024 用 net48，AutoCAD 2025–2026 用 net8）。
- 检查 AutoCAD 是否阻止了 DLL 加载（信任路径/安全提示）。

### 2. 模型连接失败

- 若使用 OpenCode：确认 OpenCode 已启动并可正常连接。
- 若使用 LM Studio：确认 Server 已启动（默认 `127.0.0.1:1234`）。
- 若使用 Ollama：确认服务已启动（默认 `127.0.0.1:11434`）。
- 确认本地模型已加载/可用。

### 3. 代码块未执行或执行报错

- 先让模型输出更明确的 `cad` / `lisp` 代码块。
- 在空白测试图纸中复现，检查命令参数是否适配当前 AutoCAD 环境。

## 开发说明

- 主逻辑在 `plugin/AICAD.cs`。
- 修改后建议先在测试图纸验证：面板打开、模型连接、代码块执行、异常提示。
- 提交前避免提交 `bin/obj/build/install` 等编译产物。

## 许可证

本仓库公开源码，采用**自定义源码可用许可**（见根目录 `LICENSE`）。

- 允许：个人学习、研究、测试与评估；非商业目的的使用与修改；在保留版权与许可证的前提下非商业分发原始副本。
- 限制：**商业使用须事先获得作者书面授权/许可**（含收费销售、付费服务、SaaS/托管服务、商业项目交付、企业内部生产使用等）；未经授权不得再许可、转售、出租、出借；不得移除版权声明与许可证文本。
- 商标：本许可证不授予 “AICAD” 名称、标识、徽标的使用权，派生项目须更换名称和标识发布。

## 商业授权

商业用途（含收费销售、付费服务、商业项目交付、企业生产使用等）必须先获得作者书面授权。

- 联系方式：https://github.com/AIJIA1990/AICAD/issues

## 授权说明

- 本仓库公开源码，默认以 `free` 模式发布（不启用授权限制）；如需商业授权，按上方联系方式联系作者。
- **切勿把真实授权密钥（`Secret`）随插件分发给任何用户。** 本项目当前使用对称签名（HMAC）校验注册码：一旦把密钥写进随产品发布的 `license_config.json`，就等于把“能无限签发注册码的母钥”交到了每位客户手上，等同没有保护。
- 若将来要做真正的授权保护，应改用**非对称签名**——私钥只由作者本人在本地保存用于签发，仓库与插件中仅内置公钥（公钥只能验签、无法签发），这样即便源码全部公开也无法伪造注册码。
- 真实的 `license.json` / `license_config.json` 已列入 `.gitignore`，不会进入本仓库。

## 免责声明

本软件按“现状”提供，不含任何形式的明示或默示担保。本插件会执行由大语言模型生成的 CAD / LISP 代码，可能改动甚至损坏你的图纸文件。请务必先在测试图纸中验证，并自行保留重要图纸的备份。作者不对使用本软件造成的任何数据损失或业务损失承担责任。

---

# AICAD (English)

AICAD — an AI assistant panel inside AutoCAD.

AICAD is an AutoCAD in-process AI assistant plugin (DLL) for chat and drawing/command assistance inside CAD.  
It provides a panel UI and a command-line entry. It can connect to OpenCode, LM Studio, or Ollama (OpenAI-compatible APIs), use available free/local models, and automatically execute `cad` / `lisp` code blocks from model replies in the current drawing.

> **Disclaimer / Scope**: This plugin is currently intended for simple, assistive scenarios only. It is not suitable for complex drafting or complex engineering workflows; those scenarios have not been fully tested. You may try it at your own discretion, but always verify in a test drawing first and evaluate the results and risks yourself.

> **Safety Notice**: This plugin executes CAD/LISP code generated from model output. Use it in test drawings first, keep backups, and do not run unreviewed commands on important drawings.

## Features

- In-AutoCAD panel interaction (`AICAD`)
- Multiple backend connections:
  - OpenCode
  - LM Studio: `http://127.0.0.1:1234` (OpenAI-compatible `/v1/models`, `/v1/chat/completions`)
  - Ollama: `http://127.0.0.1:11434` (OpenAI-compatible API, fallback)
- Auto-executes code blocks from model replies:
  - ```cad```: executes AutoCAD commands line by line
  - ```lisp```: executes AutoLISP expressions
- Drawing/document related commands (e.g. `AICADDOCS`)

## Commands

| Command | Description |
|---|---|
| `AICAD` | Open the AICAD panel |
| `AICADCLOSE` | Close the AICAD panel |
| `AICADDOCS` | Drawing/document related features (implementation-dependent) |
| `AI` | Command-line transparent entry (type prompt in command line) |
| `AICADREG` | License/registration dialog (when license checks are enabled) |

## Supported Versions

- Supported: **AutoCAD 2022 – AutoCAD 2026 (early releases)**
- **AutoCAD 2026 later releases: not tested**

Build targets in this repository:

| AutoCAD Version | Target | Project |
|---|---|---|
| AutoCAD 2022 – 2024 | .NET Framework 4.8 (`net48`) | `plugin/AICAD.net48.csproj` |
| AutoCAD 2025 – 2026 (early releases) | .NET 8 (`net8.0-windows`) | `plugin/AICAD.net8.csproj` |

> Note: The `.csproj` files default `AcadDir` to AutoCAD 2024 / 2026 install paths. For other versions in the same framework family, update `AcadDir` (or pass `-p:AcadDir="..."`) before building.

## Requirements

- Windows
- Matching AutoCAD version
- Backend/model service (choose one as needed)
  - OpenCode
  - [LM Studio](https://lmstudio.ai/): start local Server (default port `1234`)
  - [Ollama](https://ollama.com/): local service (default port `11434`)

## Project Structure

```text
AICAD/
├─ README.md
├─ LICENSE
├─ .gitignore
├─ AICAD_start.lsp            # optional startup script (edit base path)
└─ plugin/
   ├─ AICAD.cs                # main source
   ├─ AICAD.net48.csproj      # AutoCAD 2022–2024 (net48)
   └─ AICAD.net8.csproj       # AutoCAD 2025–2026 (net8-windows)
```

## Build

### Option 1: Visual Studio

1. Open the corresponding `.csproj` in Visual Studio.
2. Check `AcadDir` (or AutoCAD assembly references) matches your local install path (e.g. `AcCoreMgd` / `AcDbMgd` / `AcMgd`).
3. Build with `Release` configuration.

### Option 2: dotnet CLI (requires matching SDK/references)

Run in `plugin`:

```bash
dotnet build AICAD.net48.csproj -c Release
dotnet build AICAD.net8.csproj -c Release
```

If AutoCAD is installed elsewhere, pass `AcadDir`:

```bash
dotnet build AICAD.net48.csproj -c Release -p:AcadDir="C:\Program Files\Autodesk\AutoCAD 2024"
dotnet build AICAD.net8.csproj -c Release -p:AcadDir="C:\Program Files\Autodesk\AutoCAD 2026"
```

Default outputs:

- `build/net48/DaiMaAICAD.dll` (AutoCAD 2022–2024, net48)
- `build/net8/DaiMaAICAD.dll` (AutoCAD 2025–2026, net8-windows)

> Note: AutoCAD managed assemblies (`AcCoreMgd/AcDbMgd/AcMgd`) come from your local AutoCAD installation and are not included in this repository.

## Install / Load

### Manual

1. Start AutoCAD.
2. Run `NETLOAD`.
3. Select the DLL for your AutoCAD version.
4. Run `AICAD`.

### Startup script (optional)

`AICAD_start.lsp` is included:

1. Open `AICAD_start.lsp` and set `base` to your AICAD project directory (end with `\\`).
2. `APPLOAD` it in AutoCAD.
3. Run `AICADUI` (it loads the matching DLL and opens AICAD).

## Usage

1. Start and confirm your backend is available (OpenCode / LM Studio / Ollama).
2. Run `AICAD` in AutoCAD.
3. Select backend/model in the panel.
4. Type natural-language requests in the AutoCAD command line (format below).
5. If the model returns `cad` / `lisp` code blocks, the plugin will try to execute them.
6. Run `AICADCLOSE` to close the panel.

### Command-line chat

All commands and natural-language input happen in the AutoCAD command line:

1. Type `ai` + space
2. When `AICAD> :` appears, type your request

Example:

```text
Command: ai
AICAD> : draw a circle with diameter 300mm
```

### Panel notes

- The panel shows conversation and execution results.
- You can switch backend/model in the panel.
- The session dropdown can switch/restore conversations. For long sessions, create a new conversation to avoid context pollution (old/irrelevant/error messages degrading model behavior).
- Natural-language input is entered in the CAD command line.
- When executable code blocks are returned, the plugin attempts to execute them and reports results in the command line/panel.

### Quick check

- Open `AICAD` in a blank test drawing first.
- Try a simple command to confirm backend connection and code-block execution.
- Only then use it on real drawings.

### Tested example

Only simple drawings have been tested so far (e.g. circles, rectangles/squares).

```text
Command: ai
AICAD> : draw a circle with diameter 300mm
```

## Troubleshooting

### 1. Commands unavailable after `NETLOAD`

- Make sure you loaded the correct DLL (2022–2024: net48, 2025–2026: net8).
- Check AutoCAD trust path/security prompts.

### 2. Model connection failed

- OpenCode: make sure it is running and reachable.
- LM Studio: make sure Server is running (default `127.0.0.1:1234`).
- Ollama: make sure service is running (default `127.0.0.1:11434`).
- Confirm the local model is loaded.

### 3. Code block not executed / execution error

- Ask the model to output clearer `cad` / `lisp` code blocks.
- Reproduce in a blank drawing and verify parameters for your AutoCAD environment.

## Development

- Main logic: `plugin/AICAD.cs`.
- After changes, verify in a test drawing: panel open, model connection, code execution, error handling.
- Do not commit `bin/obj/build/install` artifacts.

## License

This repository is source-available under a **custom license** (see `LICENSE`).

- Allowed: personal learning, research, testing, and evaluation; non-commercial use and modification; non-commercial redistribution of unmodified copies with copyright and license notices preserved.
- Restrictions: **Commercial use requires prior written authorization/licensing from the author** (including paid products/services, SaaS/hosting, commercial delivery, internal production use in a business, etc.). No sublicensing/resale/rent/lending without written permission. Do not remove copyright or license notices.
- Trademark: The "AICAD" name/logo/branding are not licensed. Forks/derivatives must use a different name and branding.

## Commercial Licensing

Commercial use requires prior written authorization from the author.

- Contact: https://github.com/AIJIA1990/AICAD/issues

## Authorization Notice

- This repository is published in `free` mode by default (no license restriction enabled).
- **Do not distribute a real authorization `Secret` with the plugin.** The current implementation uses symmetric (HMAC) registration-code verification. If you ship the secret in `license_config.json`, anyone can generate valid codes.
- For real protection, use **asymmetric signing**: keep the private key local for signing only; ship only the public key for verification.
- Real `license.json` / `license_config.json` are ignored by `.gitignore`.

## Disclaimer

This software is provided "as is", without warranties of any kind. It executes LLM-generated CAD/LISP code and may modify or damage drawings. Test in blank drawings first and keep backups. The author is not liable for data loss or business damage.

Copyright (C) 2026 AIJIA
