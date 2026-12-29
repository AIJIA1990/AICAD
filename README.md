# AICAD

AICAD — AutoCAD 里的 AI 助手面板 / An AI assistant panel inside AutoCAD.

AICAD 是一个运行在 AutoCAD 内部的 AI 助手插件（DLL），用于在 CAD 内完成对话与绘图/命令辅助。  
本整理包：界面/使用流程以 OpenCode 为主（后端下拉仅 OpenCode，提示要求保持 OpenCode 正常运行）。源码中仍有 LM Studio/Ollama 探测/兼容代码痕迹，但本整理包 UI 不再单独展示/选择；模型回复中的 `cad` / `lisp` 代码块可自动执行到当前图纸。

> **免责声明 / 使用范围说明**：本插件目前仅适用于一些简单场景的辅助应用，不适合复杂绘图或复杂工程场景；相关复杂场景尚未实测。你可以自行尝试，但请务必先在测试图纸中验证，并自行评估结果准确性与操作风险。

> **注意**：本插件现将所有后端改为opencode，之前设计的Lm studio，ollama端口不再单独展示，所有本地模型以及云端模型可在opencode里面自行加载，运行本插件时请保持 OpenCode正常运行，可在opencode放大镜里找到本次cad对话，也可在本插件对话框选项（opencode右边）选择opencode已有对话，请在相应对话里面选择合适模型。

> **安全提示**：本插件会执行模型生成的 CAD/LISP 代码。请先在测试图纸中使用，执行前做好备份，避免在重要图纸上直接运行未经确认的指令。


## 版本差异说明（原版源码 vs 本版源码）

> 对比基准：原版源码 VS 本版源码
> - 原版源码：(3271 行)
> - 本版源码：(2924 行)

### 差异

| 项目 | 原版 | 本版 |
|---|---|---|
| 行数/体量 | 3271 行 | 2924 行（更精简） |
| 命令 | 含 `AICADREG` | 不含 `AICADREG`（命令：`AICADDEV/AICADDEV2/AICADDEV3/AICAD/AICADDEVCLOSE/AICADDEV2CLOSE/AICADDEV3CLOSE/AICADCLOSE/AI/AICADDOCS`） |
| 授权/注册码 | 有 `LicenseManager` / `LicenseConfig` / `LicenseStatus` / `ShowLicense` / `GetMachineCode` / `SaveCode_Click` / `RejectCode_Click` 等授权链路及 `AICADREG` 入口 | 无相关注册码/机器码/授权字段与逻辑 |
| 界面/交互 | 有 `Stop_Click`、`Quick_Click`、`Models_Changed`、`BuildPayload`、`BuildBlockedMsg` 等；UI 含授权/停止/保存/清除/代码自检框/我的信息等项 | 无上述方法；UI 为简化版（含端口显示、提示说明、发送记录/我的提问/模型回复等） |
| 消息处理 | 无 `ExtractLastAssistantTextAfter` / `GetLatestAssistantMark` / `GetMsgTime` / `IsAfterBaseline` / `MsgTime` / `ToLong` / `ToLongObj` | 有上述 7 个方法（用于按时间/标记提取最新助手回复的处理逻辑） |
| DLL | 见附件 | 见附件 |


## 截图 / Screenshots

![AICAD原版界面](docs/jiemian.png)

![AICAD现版界面](docs/jiemianxz.png)

![AICAD 绘图示例](docs/huntu.png)

AICAD实测结果

![实测结果1](docs/shicejieguo.png)

![实测结果2](docs/shicejieguo2.png)

## 功能概览

- AutoCAD 面板交互（`AICAD`）
- 后端：界面下拉仅暴露 `OpenCode`（本版源码 `ChatPane` 中后端选项只添加 OpenCode，默认选中）；界面提示“本插件现将所有后端改为opencode，Lm studio，ollama端口不再单独展示”。源码中仍保留 LM Studio/Ollama 本地探测/兼容代码痕迹，但 UI 不提供选择入口。
- 自动执行模型回复中的代码块：
  - ```cad```：按行执行 AutoCAD 命令
  - ```lisp```：执行 AutoLISP 表达式
- 提供图纸/文档管理命令（`AICADDOCS`）
## 命令

| 命令 | 说明 |
|---|---|
| `AICAD` | 打开 AICAD 面板 |
| `AICADCLOSE` | 关闭 AICAD 面板 |
| `AICADDOCS` | 图纸/文档相关功能（按插件内实现） |
| `AI` | 命令行透明模式入口（可在命令行直接输入提示词） |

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
- OpenCode 本地服务（本整理包 UI 仅支持/显示 OpenCode；运行插件时需保持 OpenCode 正常运行）
- 说明：源码里仍有 LM Studio/Ollama 探测相关代码，但本整理包界面不再单独展示/选择 LM Studio、Ollama 端口
## 目录结构

```text
AICAD/
├─ README.md
├─ LICENSE
├─ .gitignore
├─ AICAD_start.lsp            # 可选：自启动脚本（需修改 base 路径）
├─ docs/                      # README 截图
│  ├─ jiemian.png
│  ├─ jiemianxz.png
│  ├─ huntu.png
│  ├─ shicejieguo.png
│  └─ shicejieguo2.png
├─ dll/                       # 本包附带的 DLL（非本次重新编译）
│  ├─ net48/DaiMaAICAD.dll    # AutoCAD 2022–2024
│  └─ net8/DaiMaAICAD.dll     # AutoCAD 2025–2026
└─ plugin/
   ├─ AICAD.cs                # 主源码（本版）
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

> 说明：AutoCAD 托管程序集（`AcCoreMgd/AcDbMgd/AcMgd`）来自测试机器 AutoCAD 安装目录，不包含在仓库中。输出路径已在 `.csproj` 中配置为 `build/net48` 与 `build/net8`。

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

1. 启动并确认 OpenCode 可用（本整理包 UI 仅使用 OpenCode）。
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

- 本整理包界面仅使用 OpenCode：确认 OpenCode 已启动并可正常连接（插件运行时需保持 OpenCode 正常运行）。
- 在 OpenCode 中确认会话/模型可用（本包源码中 OpenCode 模式模型列表按名称含 `free` 过滤）。
- 若你自行改用源码中的 LM Studio/Ollama 兼容逻辑：需自行确认对应本地服务与端口（源码里有 `1234/11434` 探测痕迹），但这不是本整理包 UI 的默认使用方式。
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

# AICAD (English, this package)

AICAD is an AutoCAD .NET plugin (DLL) that brings AI-assisted drawing/command help into CAD.

For this package: the UI/workflow is OpenCode-only (backend dropdown exposes only OpenCode; the UI note asks users to keep OpenCode running). The source still contains LM Studio/Ollama probing/compatibility code traces, but this package UI does not expose them. `cad` / `lisp` code blocks from model replies can be executed in the current drawing.

> Scope: currently for simple scenarios. Not tested for complex drawings/workflows.
> Safety: model-generated CAD/LISP code is executed. Use on test drawings and back up important files first.

### Features

- In-AutoCAD panel (`AICAD`)
- Backend: OpenCode only in UI (LM Studio/Ollama ports are not shown as selectable in this package UI; source still has related probe code traces)
- Auto-execute code blocks:
  - ```cad```: run AutoCAD commands line by line
  - ```lisp```: execute AutoLISP expressions

### Commands

| Command | Description |
|---|---|
| `AICAD` | Open panel |
| `AICADCLOSE` | Close panel |
| `AICADDOCS` | Drawing/document helper |
| `AI` | Command-line prompt entry |

### Supported Versions

- Supported: **AutoCAD 2022 - AutoCAD 2026 (early builds)**
- **AutoCAD 2026 late builds: not verified**

| AutoCAD Version | Target | Project |
|---|---|---|
| AutoCAD 2022 - 2024 | .NET Framework 4.8 (`net48`) | `plugin/AICAD.net48.csproj` |
| AutoCAD 2025 - 2026 (early) | .NET 8 (`net8.0-windows`) | `plugin/AICAD.net8.csproj` |

### Build

```bash
cd plugin
dotnet build AICAD.net48.csproj -c Release
dotnet build AICAD.net8.csproj -c Release
```

Outputs:
- `plugin/build/net48/DaiMaAICAD.dll`
- `plugin/build/net8/DaiMaAICAD.dll`

### Install / Load

1. Start AutoCAD
2. Run `NETLOAD`
3. Select the DLL for your AutoCAD version
4. Run `AICAD`

Optional LSP autoload: edit `AICAD_start.lsp` (`base` path), load with `APPLOAD`, then run `AICADUI`.

### Before Use

1. Start and confirm OpenCode is available (this package UI uses OpenCode only).
2. Prepare an available model/session in OpenCode.
3. Recommended: verify in a blank/test drawing first.

### Troubleshooting

- **`NETLOAD` fails**: make sure DLL version matches your AutoCAD version (2022-2024 net48, 2025-2026 net8).
- **Model connection fails**: ensure OpenCode is running and reachable. In this package source, OpenCode model list is filtered to names containing `free`.
- **Code did not execute**: make sure model reply contains valid ```cad``` / ```lisp``` code blocks.
