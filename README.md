# AICAD

AICAD — AutoCAD 里的 AI 助手面板

AICAD 是一个运行在 AutoCAD 内部的 AI 助手插件（DLL），用于在 CAD 内完成对话与绘图/命令辅助。  
它提供面板式交互与命令行入口，可连接 OpenCode、LM Studio 或 Ollama（OpenAI 兼容接口），支持 OpenCode 中的部分 free 模型以及本地已部署模型，并可将模型回复中的 `cad` / `lisp` 代码块自动执行到当前图纸。

> **免责声明 / 使用范围说明**：本插件目前仅适用于一些简单场景的辅助应用，不适合复杂绘图或复杂工程场景；相关复杂场景尚未实测。你可以自行尝试，但请务必先在测试图纸中验证，并自行评估结果准确性与操作风险。

> **安全提示**：本插件会执行模型生成的 CAD/LISP 代码。请先在测试图纸中使用，执行前做好备份，避免在重要图纸上直接运行未经确认的指令。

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
5. 若模型返回 ```cad``` / ```lisp``` 代码块，插件会尝试自动执行。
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
- 先让模型输出更明确的 ```cad``` / ```lisp``` 代码块。
- 在空白测试图纸中复现，检查命令参数是否适配当前 AutoCAD 环境。

## 开发说明

- 主逻辑在 `plugin/AICAD.cs`。
- 修改后建议先在测试图纸验证：面板打开、模型连接、代码块执行、异常提示。
- 提交前避免提交 `bin/obj/build/install` 等编译产物。

## 许可证（源码）

本仓库公开的源代码以 **GPL-3.0**（GNU General Public License v3.0）授权发布，完整条款见仓库根目录的 `LICENSE` 文件。

要点：

- 你可以自由运行、研究、修改和分发本项目的代码；
- 但分发修改版或基于本代码的衍生作品时，**必须以同样的 GPL-3.0 公开全部源代码**，不得闭源后再发布；
- 本许可证**不授予**使用 “AICAD” 名称、标识或徽标的权利，派生项目请更换名称发布。

## 商业授权（双重许可）

如果你希望在自己的**闭源**产品或商业发行版中集成本项目代码，且不接受 GPL-3.0 的开源义务，请联系作者获取商业授权。GPL-3.0 授权不涵盖该情形。

## 授权说明

- 本仓库公开源码，默认以 `free` 模式发布（不启用授权限制）；如需商业授权或闭源集成，另行约定。
- **切勿把真实授权密钥（`Secret`）随插件分发给任何用户。** 本项目当前使用对称签名（HMAC）校验注册码：一旦把密钥写进随产品发布的 `license_config.json`，就等于把“能无限签发注册码的母钥”交到了每位客户手上，等同没有保护。
- 若将来要做真正的授权保护，应改用**非对称签名**——私钥只由作者本人在本地保存用于签发，仓库与插件中仅内置公钥（公钥只能验签、无法签发），这样即便源码全部公开也无法伪造注册码。
- 真实的 `license.json` / `license_config.json` 已列入 `.gitignore`，不会进入本仓库。

## 免责声明

本软件按“现状”提供，不含任何形式的明示或默示担保。本插件会执行由大语言模型生成的 CAD / LISP 代码，可能改动甚至损坏你的图纸文件。请务必先在测试图纸中验证，并自行保留重要图纸的备份。作者不对使用本软件造成的任何数据损失或业务损失承担责任。

Copyright (C) 2026 AIJIA1990
