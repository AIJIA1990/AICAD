# AICAD

AICAD — AutoCAD 里的 AI 助手插件 / An AI assistant plugin inside AutoCAD.

AICAD 通过本机运行的 OpenCode 服务，把自然语言需求交给 AI 模型处理；模型返回的 CAD / AutoLISP 代码块会由插件自动发送到当前图纸执行，并在停靠面板中显示对话、执行结果和图纸信息。

> **免责声明 / 使用范围**：本插件目前仅适用于简单场景的辅助应用，不适合复杂绘图或复杂工程场景，相关场景尚未充分测试。你可以自行尝试，但请务必先在测试图纸中验证，并自行评估结果准确性与操作风险。

> **安全提示**：本插件会**自动执行**模型生成的 CAD / LISP 代码，且执行前不会弹出确认框。请先在测试图纸中使用，执行前做好备份，避免在重要图纸上直接运行未经确认的指令。

> **注意**：本插件现已将所有后端统一为 OpenCode，原 LM Studio / Ollama 端口不再单独展示；本地模型与云端模型均可在 OpenCode 中自行加载和选择。运行本插件时请保持 OpenCode 正常运行。可在 OpenCode 的搜索（放大镜）中找到本次 CAD 对话，也可在本插件面板顶部的 OpenCode 会话下拉框中选择已有对话；模型在 OpenCode 的该会话中选择。

## 功能概览

- **命令行自然语言输入**：在 AutoCAD 命令行执行 `AI`（或输入 `ai` 触发未识别命令拦截），把自然语言需求提交给 OpenCode；无需在面板内输入。
- **自动执行模型代码块**：从模型回复中提取围栏代码块并自动发送到当前图纸执行：
  - `cad`：按行执行 AutoCAD 命令
  - `lisp`：执行 AutoLISP 表达式
  - `autocad`：同 `cad`，作为兼容标签一并识别
- **执行前自检**：代码包含 `<...>` 占位符、`...` 省略号、LISP 括号不配对，或以 `\` 结尾时取消执行并给出提示。
- **按图纸绑定 OpenCode 会话**：每张图纸自动创建/复用 `CAD · <图纸名>` 会话，切换图纸时自动切换会话；也可在面板手动切换已有 OpenCode 会话或新建会话。
- **停靠面板**：显示连接状态、OpenCode 端口、会话下拉框、聊天记录（含工具调用）、我的提问、回复代码（最近一次实际执行的代码），以及当前图纸 / 选中图元信息。
- **图纸列表**：`AICADDOCS` 打开“图纸列表”，可查看已打开图纸、切换图纸、复制完整路径。
- **AICAD 菜单**：若当前 AutoCAD 支持经典菜单栏，加载后会在菜单栏添加 `AICAD` 菜单（打开 AICAD / AI 输入 / 图纸列表）；加载完成后首次空闲时面板会自动显示一次。
- **诊断日志**：写入 `%LOCALAPPDATA%\AICAD\plugin.log`。

## 命令

| 命令 | 说明 |
|---|---|
| `AICAD` | 打开 / 激活 AICAD 面板（停靠右侧） |
| `AICADCLOSE` | 关闭（隐藏）AICAD 面板 |
| `AI` | 命令行透明命令：在 `AICAD> ` 提示符下输入自然语言需求并提交 |
| `AICADDOCS` | 打开“图纸列表”对话框：列出已打开图纸（名称 / 完整路径 / 是否当前），支持“切换过去”“复制名称”（实际复制完整路径）“刷新” |

> 说明：源码中的 `AICADDEV` / `AICADDEV2` / `AICADDEV3` 及对应的 `CLOSE` 命令仅在定义 `DEV` / `DEV2` / `DEV3` 编译符号时生成；正式构建（net48 / net8）只包含上表 4 个命令。
>
> 另外，插件会监听 AutoCAD 的未识别命令事件：当输入以 `ai` 开头、后面紧跟分隔符或中文字符（如 `ai画一个直径300mm的圆`，已实测可正常接收并绘制）时，会直接作为自然语言需求提交并打开面板。

## 支持版本

| AutoCAD 版本 | 目标框架 | DLL / 项目 |
|---|---|---|
| AutoCAD 2022 – 2024 | .NET Framework 4.8（`net48`，x64） | `dll/net48/DaiMaAICAD.dll` / `plugin/AICAD.net48.csproj` |
| AutoCAD 2025 – 2026 | .NET 8（`net8.0-windows`，x64） | `dll/net8/DaiMaAICAD.dll` / `plugin/AICAD.net8.csproj` |

> 以上版本对应关系来自工程文件的构建配置；其他同框架版本请自行编译验证。

## 环境要求

- Windows x64
- 对应版本的 AutoCAD
- 已启动且可访问的本机 OpenCode 服务（保持 OpenCode 运行）
- 当前已打开一张图纸（新建或打开 DWG；没有打开图纸时不会创建 CAD 会话）

### 与 OpenCode 的对接方式

- 插件只与 **本机 OpenCode HTTP 服务**通信（`http://127.0.0.1:<port>`），由 OpenCode 负责调用本地或云端模型；插件本身不直接读取模型配置。
- 端口自动发现顺序：先尝试首选端口 `28894`，再扫描进程名包含 `opencode` 的进程在 `netstat` 中处于 `LISTENING` 状态的 TCP 端口。
- 如果 `%USERPROFILE%\.config\opencode\service.json` 中存在 `password` 字段，插件会使用 `Basic` 认证（`opencode:<password>`）访问本机服务。
- 使用到的接口：`GET /api/session`、`GET /api/session/{id}`、`POST /api/session`、`POST /api/session/{id}/prompt`、`GET /api/session/{id}/message`、`GET /api/model`。
- 提交需求时，插件会在用户原文前附加一段 CAD 上下文（当前图纸路径，以及“只输出 `cad` / `lisp` 代码块、命令须完整可执行、缺省单位 mm、基点 0,0”等规则）；面板显示时会去掉该前缀。模型本身在 OpenCode 的对应会话中选择。

## 目录结构

```text
AICAD/
├─ README.md
├─ LICENSE                     # 自定义源码可用许可（非商业使用；商业使用需授权）
├─ .gitignore                  # 忽略 bin/obj/build/install、*.dll、*.zip、授权配置等
├─ AICAD_start.lsp             # 可选：AutoLISP 启动脚本（需修改 base 路径）
├─ docs/                       # README 截图
│  ├─ jiemian.png              # 原版界面
│  ├─ jiemianxz.png            # 现版界面
│  ├─ huntu.png
│  ├─ shicejieguo.png
│  └─ shicejieguo2.png
├─ plugin/
│  ├─ AICAD.cs                 # 主源码（单文件，含 OpenCode 客户端、聊天面板、图纸列表对话框）
│  ├─ AICAD.net48.csproj       # AutoCAD 2022–2024（net48）
│  └─ AICAD.net8.csproj        # AutoCAD 2025–2026（net8.0-windows）
└─ dll/                        # 整理包 / Release 附件中的预编译 DLL（GitHub 源码仓库不包含）
   ├─ net48/DaiMaAICAD.dll     # AutoCAD 2022–2024（.NET Framework 4.8）
   └─ net8/DaiMaAICAD.dll      # AutoCAD 2025–2026（.NET 8）
```

> `.gitignore` 已忽略 `*.dll` 与 `*.zip`，因此预编译 DLL 以 Release 附件 / 整理包形式分发，不随源码提交。

## 截图

**原版界面**

![AICAD 原版界面](docs/jiemian.png)

**现版界面**

![AICAD 现版界面](docs/jiemianxz.png)

**绘图效果**

![AICAD 绘图效果](docs/huntu.png)

**实测结果**

![AICAD 实测结果 1](docs/shicejieguo.png)

![AICAD 实测结果 2](docs/shicejieguo2.png)

## 安装与加载

1. 启动 AutoCAD，并先打开或新建一张图纸。
2. 启动 OpenCode（本地服务需处于运行状态）。
3. 在 AutoCAD 命令行输入 `NETLOAD`，选择与你的 AutoCAD 版本对应的 DLL：
   - AutoCAD 2022 – 2024：`dll/net48/DaiMaAICAD.dll`
   - AutoCAD 2025 – 2026：`dll/net8/DaiMaAICAD.dll`
4. 加载成功后，插件会注册 `AICAD` / `AICADCLOSE` / `AI` / `AICADDOCS` 命令；首次空闲时面板自动显示，也可执行 `AICAD` 打开。
5. 若 AutoCAD 阻止加载，请检查受信任位置 / 安全加载（`SECURELOAD`）设置后重试。

### 使用启动脚本（可选）

`AICAD_start.lsp` 提供 `AICADUI` 命令，用于自动 `NETLOAD` 并打开 `AICAD`：

1. 打开 `AICAD_start.lsp`，把 `base` 改为你的 AICAD 目录（以 `\\` 结尾）。
2. 在 CAD 中执行 `APPLOAD` 加载该 LSP。
3. 执行 `AICADUI`。

> 注意：脚本默认从 `base\\build\\net8\\DaiMaAICAD.dll` 和 `base\\build\\net48\\DaiMaAICAD.dll` 加载编译产物，并且**先检查 net8、再检查 net48**，不会判断当前 AutoCAD 版本；如果你同时存在两个版本的构建产物，请只保留/修改为与当前 AutoCAD 匹配的那一份，或直接使用 `NETLOAD` 选择 `dll/` 下的 DLL。

## 构建

### 方式 1：Visual Studio

1. 用 Visual Studio 打开对应 `.csproj`。
2. 检查 `AcadDir`（或 AutoCAD 程序集引用路径）是否与本机安装路径匹配（`AcCoreMgd` / `AcDbMgd` / `AcMgd`）。
3. 选择 `Release` 配置编译。

### 方式 2：dotnet CLI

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

默认配置（见 `.csproj`）：

| 项目 | TargetFramework | 默认 `AcadDir` | 输出目录 |
|---|---|---|---|
| `AICAD.net48.csproj` | `net48`（x64，WinForms） | `C:\Program Files\Autodesk\AutoCAD 2024` | `..\build\net48\DaiMaAICAD.dll` |
| `AICAD.net8.csproj` | `net8.0-windows`（x64，WinForms / WPF） | `C:\Program Files\Autodesk\AutoCAD 2026` | `..\build\net8\DaiMaAICAD.dll` |

即相对仓库根目录输出到 `build/net48/DaiMaAICAD.dll` 与 `build/net8/DaiMaAICAD.dll`。AutoCAD 托管程序集来自本机 AutoCAD 安装目录，不包含在仓库中；`net48` 工程额外引用 `System.Net.Http` 与 `System.Web.Extensions`。

## 使用说明

1. 启动 OpenCode，并在 OpenCode 中准备好要使用的会话与模型（本地或云端模型均可）。
2. 在 AutoCAD 中打开图纸，执行 `AICAD`（或等待加载后自动显示）打开面板；面板会自动连接 OpenCode。
3. 在 CAD 命令行输入 `ai` 并回车，在 `AICAD> ` 提示符下输入自然语言需求并回车；也可直接输入 `ai画一个直径300mm的圆` 这类以 `ai` 开头并紧跟中文的内容（已实测可用）。
4. 插件把需求连同 CAD 上下文提交到当前图纸绑定的 OpenCode 会话，等待模型回复（最长约 180 秒，文本稳定后返回）。
5. 若回复中包含 `cad` / `lisp` / `autocad` 代码块，插件会先自检，再自动发送到当前图纸执行，并把结果以 `[CAD执行结果]` 追加在回复后。
6. 在面板中查看聊天记录、我的提问和回复代码；需要切换会话时使用顶部会话下拉框，或点击“新会话”。

示例（已实测可用）：

```text
命令: ai
AICAD> 画一个直径300mm的圆
```

> 以上示例已实测可用；替换为其他需求时，建议先在空白测试图纸中验证后再用于正式图纸。

### 面板说明

面板标题为“AICAD助手”，默认停靠在 AutoCAD 右侧，包含：

- **顶部状态区**：连接状态（未连接 / 连接中 / 已连接 / 就绪 / 运行中 / 超时 / 运行失败）、后端下拉框（仅 `OpenCode`）、OpenCode 会话下拉框、当前服务端口、“重连”按钮、“新会话”按钮。
- **提示区**：可折叠的 OpenCode 使用提示。
- **聊天记录**：按时间显示用户消息、AI 回复、工具调用（名称与状态）、系统消息以及本地面板提示；鼠标选中可复制。
- **我的提问**：显示最近提交的需求原文（只读）。
- **回复代码**：显示最近一次实际执行的模型代码（只读）。
- **图纸 / 图元信息**：显示当前图纸名称与路径；若在图中选中了对象，还会显示选中数量及前 3 个图元的类型、句柄、图层、块名、文字内容等，并支持一键复制。

> 面板本身不显示输入框与发送按钮，自然语言输入统一在 CAD 命令行完成（`AI` 命令或在命令行输入 `ai...`）。

### 会话与模型

- 首次连接成功后，插件会为当前图纸自动创建一个 OpenCode 会话，标题为 `CAD · <图纸名>`，工作目录为图纸所在目录（图纸未保存时回退到“我的文档”）。
- 每张图纸与其 OpenCode 会话的对应关系保存在 `%LOCALAPPDATA%\AICAD\panel_sessions.json`，重新打开图纸后会尽量复用原会话。
- 可通过面板顶部的会话下拉框选择/恢复已有 OpenCode 会话，或点击“新会话”新建；切换 AutoCAD 图纸时面板会自动切换到该图纸对应的会话。
- 插件面板不提供模型下拉框，**模型请在 OpenCode 的对应会话中选择**（本地模型与云端模型均可在 OpenCode 中加载）。
- 长时间连续使用时建议新建会话，避免历史上下文过多导致理解偏差或重复旧操作。

### 自动执行规则

- 识别模型回复中的围栏代码块，标签为 `cad`、`lisp`、`autocad`（不区分大小写）。
- 若没有围栏代码块，会按行兜底扫描以常见 CAD 命令或 LISP 表达式开头的行（如 `CIRCLE`、`LINE`、`PLINE`、`RECTANG`、`MOVE`、`ZOOM`、`._`、`(command`、`(setq`、`(defun` 等）。
- 每个代码块执行前会做自检，出现以下情况时取消执行并返回 `ERROR: 自检未通过(...)，已取消执行。`：
  - 包含 `<...>` 占位符
  - 包含 `...` 省略号
  - LISP 代码括号不配对
  - 以 `\` 结尾（命令不完整）
- 自检通过后通过 `SendStringToExecute` 发送到当前图纸执行；执行结果会写入回复的 `[CAD执行结果]` 段，并在面板“回复代码”中保留最近一次执行的代码。
- 该过程没有人工确认步骤；请勿在未备份的重要图纸上直接使用。

## 常见问题

### 1. `NETLOAD` 后命令不可用

- 检查 DLL 是否与 AutoCAD 版本匹配（2022–2024 用 `net48`，2025–2026 用 `net8`），并确认所选的 `net48` 文件确实是 .NET Framework 4.8 版本、`net8` 文件是 .NET 8 版本。
- 检查 AutoCAD 是否阻止了 DLL 加载（受信任位置 / `SECURELOAD` 安全提示）。
- 查看 `%LOCALAPPDATA%\AICAD\plugin.log` 是否有 `AICAD plugin initialized` 记录及异常信息。

### 2. 面板显示“未连接”或连接失败

- 确认 OpenCode 已启动并保持运行；插件会自动探测 `28894` 端口及 `opencode` 进程监听的端口，然后点击“重连”。
- 如果 OpenCode 服务设置了访问密码，确认 `%USERPROFILE%\.config\opencode\service.json` 中有正确的 `password` 字段。
- 提示“当前没有打开的图纸”时，请先新建或打开一张 DWG 图纸。

### 3. 模型无回复或超时

- 插件提交后最多等待约 180 秒获取稳定回复；面板轮询超过 15 分钟会提示超时。
- 可在 OpenCode 中打开本次 CAD 会话，确认所选模型可用、账号/额度正常，并检查是否有模型或工具报错。
- 在面板中点击“重连”后重试。

### 4. 代码块未执行或执行报错

- 让模型输出带语言标签的围栏代码块（`cad` 或 `lisp`），且命令完整、无占位符（`<...>`）、无省略号（`...`）。
- 查看回复后的 `[CAD执行结果]` 与面板“回复代码”，确认是否命中自检拦截或 AutoCAD 命令本身报错。
- 先在空白测试图纸中复现，确认命令参数适配当前 AutoCAD 环境。

### 5. 需要查看或切换其他已打开图纸

- 执行 `AICADDOCS` 打开“图纸列表”，双击某一行或选中后点击“切换过去”；点击“复制名称”可复制该图纸的完整路径。

## 开发说明

- 主逻辑全部位于 `plugin/AICAD.cs`，包括 `AicadPlugin`（入口、菜单、命令、未识别命令拦截）、`OpenCodeClient`（OpenCode HTTP 客户端、代码块提取与执行）、`ChatPane`（面板）与 `DocListDialog`（图纸列表）。
- 修改后建议先在测试图纸验证：面板打开、OpenCode 连接、会话切换、代码块提取与执行、异常提示。
- 请勿提交 `bin`、`obj`、`build`、`install` 等编译产物以及 `*.dll`、`*.zip`；这些已在 `.gitignore` 中忽略。

## 许可证

本仓库公开源码，采用**自定义源码可用许可**（详见根目录 `LICENSE`）。

- 允许：个人学习、研究、测试与评估；非商业目的的使用与修改；在保留署名与许可证文本的前提下非商业分发未修改的原始副本。
- 限制：**商业使用须事先获得作者书面授权/许可**（含收费销售、付费服务、SaaS / 托管服务、商业项目交付、企业内部生产使用、广告变现、作为商业产品或服务的一部分等）；未经授权不得再许可、转售、出租、出借；不得移除或修改版权声明、作者署名与许可证文本。
- 商标：本许可证不授予 “AICAD” 名称、标识、徽标等品牌标识的使用权；派生项目必须以不同名称和标识发布。
- 免责：软件按“现状”提供，不附带任何明示或默示担保；使用风险由使用者自行承担。

## 商业授权

商业用途（含收费销售、付费服务、商业项目交付、企业生产使用等）必须先获得作者书面授权。

- 联系方式：https://github.com/AIJIA1990/AICAD/issues

## 免责声明

本软件按“现状”提供，不含任何形式的明示或默示担保。本插件会**自动执行**由大语言模型生成的 CAD / LISP 代码，可能改动甚至损坏你的图纸文件。请务必先在测试图纸中验证，并自行保留重要图纸的备份。作者不对使用本软件造成的任何数据损失或业务损失承担责任。

---

# AICAD (English)

AICAD is an AI assistant plugin (DLL) that runs inside AutoCAD.

AICAD sends natural-language requests to a local OpenCode service. Code blocks (CAD commands / AutoLISP) returned by the model are automatically sent to and executed in the current drawing, while a docked panel shows the conversation, execution results, and drawing information.

> **Disclaimer / Scope**: This plugin is currently intended only for simple assistance scenarios. Complex drawings and engineering workflows have not been adequately tested. You may try it at your own risk, but always verify on a test drawing first and evaluate the accuracy of results and the operational risk yourself.

> **Safety**: This plugin **automatically executes** CAD / LISP code generated by the model, without asking for confirmation. Use it on test drawings first, make backups before execution, and avoid running unconfirmed commands directly on important drawings.

> **Note**: This plugin now uses OpenCode as its only backend. The former LM Studio / Ollama ports are no longer shown separately; both local and cloud models can be loaded and selected in OpenCode. Keep OpenCode running while using this plugin. You can find the current CAD conversation via the search (magnifying glass) in OpenCode, or select an existing conversation from the OpenCode conversation dropdown at the top of the plugin panel. The model is selected in that OpenCode conversation.

## Features

- **Command-line natural-language input**: run `AI` on the AutoCAD command line (or type `ai...` to trigger the unknown-command interception) to send a request to OpenCode. No input box is shown in the panel.
- **Automatic execution of model code blocks**: fenced code blocks in model replies are extracted and sent to the current drawing automatically:
  - `cad`: runs AutoCAD commands line by line
  - `lisp`: evaluates AutoLISP expressions
  - `autocad`: treated like `cad` as a compatible tag
- **Pre-execution self-check**: code is cancelled with a hint if it contains `<...>` placeholders or `...` ellipses, has unbalanced LISP parentheses, or ends with `\`.
- **Per-drawing OpenCode session binding**: each drawing automatically gets/reuses a `CAD · <drawing name>` session, and the session switches when you switch drawings. You can also switch to an existing OpenCode session or create a new one in the panel.
- **Docked panel**: shows connection status, OpenCode port, session dropdown, chat history (including tool calls), "My Question", "Reply Code" (the last executed code), and current drawing / selected entity information.
- **Drawing list**: `AICADDOCS` opens a "Drawing List" dialog to view open drawings, switch to a drawing, and copy its full path.
- **AICAD menu**: when the classic menu bar is available, an `AICAD` menu is added (Open AICAD / AI Input / Drawing List). The panel is shown automatically once on the first idle after loading.
- **Diagnostic log**: written to `%LOCALAPPDATA%\AICAD\plugin.log`.

## Commands

| Command | Description |
|---|---|
| `AICAD` | Open / activate the AICAD panel (docked on the right) |
| `AICADCLOSE` | Close (hide) the AICAD panel |
| `AI` | Transparent command-line command: enter a natural-language request at the `AICAD> ` prompt and submit it |
| `AICADDOCS` | Open the "Drawing List" dialog: lists open drawings (name / full path / active state) with "Switch To", "Copy Name" (actually copies the full path), and "Refresh" |

> `AICADDEV` / `AICADDEV2` / `AICADDEV3` and their `CLOSE` commands in the source are only generated when the `DEV` / `DEV2` / `DEV3` compilation symbols are defined. Release builds (net48 / net8) only contain the four commands above.
>
> The plugin also listens to AutoCAD's unknown-command event: input that starts with `ai` followed by a separator or a Chinese character (for example `ai画一个直径300mm的圆`, tested and working) is submitted directly as a natural-language request and opens the panel.

## Supported Versions

| AutoCAD version | Target framework | DLL / project |
|---|---|---|
| AutoCAD 2022 – 2024 | .NET Framework 4.8 (`net48`, x64) | `dll/net48/DaiMaAICAD.dll` / `plugin/AICAD.net48.csproj` |
| AutoCAD 2025 – 2026 | .NET 8 (`net8.0-windows`, x64) | `dll/net8/DaiMaAICAD.dll` / `plugin/AICAD.net8.csproj` |

> The version mapping above comes from the project build configuration. For other versions using the same framework, build and verify it yourself.

## Requirements

- Windows x64
- The corresponding AutoCAD version
- A running, reachable local OpenCode service (keep OpenCode running)
- A drawing must be open (new or existing DWG; no CAD session is created when no drawing is open)

### How AICAD Talks to OpenCode

- The plugin only communicates with the **local OpenCode HTTP service** (`http://127.0.0.1:<port>`). OpenCode is responsible for calling local or cloud models; the plugin does not read model configuration directly.
- Port discovery order: it first tries the preferred port `28894`, then scans `netstat` for TCP ports in `LISTENING` state owned by processes whose name contains `opencode`.
- If `%USERPROFILE%\.config\opencode\service.json` contains a `password` field, the plugin authenticates with `Basic` (`opencode:<password>`).
- Endpoints used: `GET /api/session`, `GET /api/session/{id}`, `POST /api/session`, `POST /api/session/{id}/prompt`, `GET /api/session/{id}/message`, `GET /api/model`.
- When submitting a request, the plugin prepends a CAD context block to the user's text (current drawing path, and rules such as "only output `cad` / `lisp` code blocks, commands must be complete and directly executable, default unit mm, base point 0,0"). The prefix is stripped when displaying messages in the panel. The model itself is selected in the corresponding OpenCode conversation.

## Directory Structure

```text
AICAD/
├─ README.md
├─ LICENSE                     # Custom source-available license (non-commercial use; commercial use requires authorization)
├─ .gitignore                  # Ignores bin/obj/build/install, *.dll, *.zip, license configs, etc.
├─ AICAD_start.lsp             # Optional AutoLISP startup script (edit the base path)
├─ docs/                       # README screenshots
│  ├─ jiemian.png              # Original UI
│  ├─ jiemianxz.png            # Current UI
│  ├─ huntu.png
│  ├─ shicejieguo.png
│  └─ shicejieguo2.png
├─ plugin/
│  ├─ AICAD.cs                 # Main source (single file: OpenCode client, chat panel, drawing list dialog)
│  ├─ AICAD.net48.csproj       # AutoCAD 2022–2024 (net48)
│  └─ AICAD.net8.csproj        # AutoCAD 2025–2026 (net8.0-windows)
└─ dll/                        # Prebuilt DLLs shipped with the release package / Release assets (not in the GitHub source repo)
   ├─ net48/DaiMaAICAD.dll     # AutoCAD 2022–2024 (.NET Framework 4.8)
   └─ net8/DaiMaAICAD.dll      # AutoCAD 2025–2026 (.NET 8)
```

> `.gitignore` ignores `*.dll` and `*.zip`, so prebuilt DLLs are distributed as Release assets / in the release package rather than committed to source.

## Screenshots

**Original UI**

![AICAD original UI](docs/jiemian.png)

**Current UI**

![AICAD current UI](docs/jiemianxz.png)

**Drawing Results**

![AICAD drawing results](docs/huntu.png)

**Test Results**

![AICAD test result 1](docs/shicejieguo.png)

![AICAD test result 2](docs/shicejieguo2.png)

## Installation and Loading

1. Start AutoCAD and open or create a drawing first.
2. Start OpenCode (the local service must be running).
3. Run `NETLOAD` on the AutoCAD command line and select the DLL that matches your AutoCAD version:
   - AutoCAD 2022 – 2024: `dll/net48/DaiMaAICAD.dll`
   - AutoCAD 2025 – 2026: `dll/net8/DaiMaAICAD.dll`
4. After loading, the plugin registers `AICAD` / `AICADCLOSE` / `AI` / `AICADDOCS`. The panel appears automatically on the first idle, or run `AICAD` to open it.
5. If AutoCAD blocks loading, check trusted locations / secure load (`SECURELOAD`) settings and retry.

### Using the Startup Script (Optional)

`AICAD_start.lsp` provides the `AICADUI` command to `NETLOAD` the DLL and open `AICAD` automatically:

1. Open `AICAD_start.lsp` and change `base` to your AICAD directory (ending with `\\`).
2. Run `APPLOAD` in AutoCAD to load the LSP.
3. Run `AICADUI`.

> Note: the script loads build outputs from `base\\build\\net8\\DaiMaAICAD.dll` and `base\\build\\net48\\DaiMaAICAD.dll`, and it **checks net8 before net48** without detecting the current AutoCAD version. If you have both build outputs, keep/edit only the one matching your AutoCAD version, or use `NETLOAD` directly with the DLL under `dll/`.

## Build

### Option 1: Visual Studio

1. Open the corresponding `.csproj` in Visual Studio.
2. Make sure `AcadDir` (or the AutoCAD assembly reference paths) matches your local installation (`AcCoreMgd` / `AcDbMgd` / `AcMgd`).
3. Build in the `Release` configuration.

### Option 2: dotnet CLI

Run from the `plugin` directory:

```bash
dotnet build AICAD.net48.csproj -c Release
dotnet build AICAD.net8.csproj -c Release
```

If AutoCAD is installed elsewhere, pass `AcadDir`:

```bash
dotnet build AICAD.net48.csproj -c Release -p:AcadDir="C:\Program Files\Autodesk\AutoCAD 2024"
dotnet build AICAD.net8.csproj -c Release -p:AcadDir="C:\Program Files\Autodesk\AutoCAD 2026"
```

Default configuration (see the `.csproj` files):

| Project | TargetFramework | Default `AcadDir` | Output |
|---|---|---|---|
| `AICAD.net48.csproj` | `net48` (x64, WinForms) | `C:\Program Files\Autodesk\AutoCAD 2024` | `..\build\net48\DaiMaAICAD.dll` |
| `AICAD.net8.csproj` | `net8.0-windows` (x64, WinForms / WPF) | `C:\Program Files\Autodesk\AutoCAD 2026` | `..\build\net8\DaiMaAICAD.dll` |

That is, relative to the repository root, outputs go to `build/net48/DaiMaAICAD.dll` and `build/net8/DaiMaAICAD.dll`. The AutoCAD managed assemblies come from the local AutoCAD installation and are not included in the repository. The `net48` project additionally references `System.Net.Http` and `System.Web.Extensions`.

## Usage

1. Start OpenCode and prepare the conversation and model you want to use (local or cloud models both work).
2. Open a drawing in AutoCAD and run `AICAD` (or wait for the panel to appear automatically after loading) to open the panel; it connects to OpenCode automatically.
3. On the CAD command line, type `ai` and press Enter, then enter your request at the `AICAD> ` prompt and press Enter. You can also type input that starts with `ai` immediately followed by Chinese text, such as `ai画一个直径300mm的圆` (tested and working).
4. The plugin sends the request, together with CAD context, to the OpenCode conversation bound to the current drawing and waits for the model reply (up to about 180 seconds, until the text stabilizes).
5. If the reply contains `cad` / `lisp` / `autocad` code blocks, the plugin runs a self-check and automatically sends them to the current drawing for execution, appending the result to the reply under `[CAD执行结果]`.
6. Use the panel to review the chat history, your question, and the reply code. Use the session dropdown at the top to switch conversations, or click "新会话" (New Session) to create one.

Example (tested and working):

```text
Command: ai
AICAD> 画一个直径300mm的圆
```

> The example above has been tested and works end-to-end through OpenCode. For other requests, verify on a blank test drawing before using them on production drawings.

### Panel Overview

The panel is titled "AICAD助手" and docks on the right side of AutoCAD by default. It contains:

- **Top status area**: connection status (未连接 / 连接中 / 已连接 / 就绪 / 运行中 / 超时 / 运行失败), backend dropdown (only `OpenCode`), OpenCode conversation dropdown, current service port, "重连" (Reconnect), and "新会话" (New Session).
- **Hint area**: collapsible OpenCode usage hint.
- **Chat history**: user messages, AI replies, tool calls (name and status), system messages, and local panel hints, ordered by time; text can be selected and copied.
- **My Question (我的提问)**: the most recent submitted request text (read-only).
- **Reply Code (回复代码)**: the code from the most recent actual execution (read-only).
- **Drawing / Entity Info (图纸 / 图元信息)**: current drawing name and path; when entities are selected, also shows the selection count and type, handle, layer, block name, and text content of the first 3 entities, with one-click copy.

> The panel does not show an input box or send button. All natural-language input is entered on the CAD command line (`AI` command or `ai...` input).

### Sessions and Models

- After the first successful connection, the plugin automatically creates an OpenCode conversation for the current drawing titled `CAD · <drawing name>`, using the drawing's folder as the working directory (falling back to "My Documents" if the drawing is unsaved).
- The mapping between drawings and OpenCode conversations is stored in `%LOCALAPPDATA%\AICAD\panel_sessions.json`, so the original conversation is reused when possible after reopening a drawing.
- Use the conversation dropdown at the top of the panel to select/resume an existing OpenCode conversation, or click "新会话" (New Session) to create one. Switching AutoCAD drawings automatically switches the panel to that drawing's conversation.
- The panel does not provide a model dropdown. **Select the model in the corresponding OpenCode conversation** (local and cloud models can both be loaded in OpenCode).
- For long continuous sessions, start a new conversation to avoid excessive history causing misunderstandings or repeating old operations.

### Auto-Execution Rules

- Fenced code blocks in the model reply are recognized when tagged `cad`, `lisp`, or `autocad` (case-insensitive).
- If there are no fenced code blocks, lines starting with common CAD commands or LISP expressions are scanned as a fallback (such as `CIRCLE`, `LINE`, `PLINE`, `RECTANG`, `MOVE`, `ZOOM`, `._`, `(command`, `(setq`, `(defun)`, etc.).
- Each block passes a pre-execution self-check. Execution is cancelled with `ERROR: 自检未通过(...)，已取消执行。` when the code:
  - contains `<...>` placeholders
  - contains `...` ellipses
  - has unbalanced LISP parentheses
  - ends with `\` (incomplete command)
- Blocks that pass the self-check are sent to the current drawing via `SendStringToExecute`. The result is appended to the reply under `[CAD执行结果]`, and the last executed code is kept in the panel's "回复代码".
- There is no manual confirmation step. Do not use it on important drawings without a backup.

## Troubleshooting

### 1. Commands are unavailable after `NETLOAD`

- Make sure the DLL matches your AutoCAD version (net48 for 2022–2024, net8 for 2025–2026), and confirm the `net48` file really targets .NET Framework 4.8 and the `net8` file targets .NET 8.
- Check whether AutoCAD blocked the DLL (trusted locations / `SECURELOAD` security prompt).
- Check `%LOCALAPPDATA%\AICAD\plugin.log` for `AICAD plugin initialized` and any exceptions.

### 2. Panel shows "未连接" (Not Connected) or connection fails

- Make sure OpenCode is running. The plugin discovers port `28894` and ports listened to by `opencode` processes automatically; then click "重连" (Reconnect).
- If the OpenCode service requires a password, make sure `%USERPROFILE%\.config\opencode\service.json` contains the correct `password` field.
- If it reports that no drawing is open, create or open a DWG drawing first.

### 3. No model reply or timeout

- The plugin waits up to about 180 seconds for a stable reply after submitting; the panel reports a timeout after polling for more than 15 minutes.
- Open the CAD conversation in OpenCode to confirm the selected model is available and the account/quota is fine, and check for model or tool errors.
- Click "重连" (Reconnect) in the panel and try again.

### 4. Code blocks are not executed or execution fails

- Ask the model to output fenced code blocks tagged `cad` or `lisp`, with complete commands and no placeholders (`<...>`) or ellipses (`...`).
- Check `[CAD执行结果]` appended to the reply and "回复代码" in the panel to see whether the self-check blocked the code or AutoCAD reported a command error.
- Reproduce on a blank test drawing and verify that the command arguments fit your AutoCAD environment.

### 5. View or switch to other open drawings

- Run `AICADDOCS` to open the "Drawing List", double-click a row or select one and click "切换过去" (Switch To); click "复制名称" (Copy Name) to copy the drawing's full path.

## Development

- All main logic is in `plugin/AICAD.cs`: `AicadPlugin` (entry point, menu, commands, unknown-command interception), `OpenCodeClient` (OpenCode HTTP client, code-block extraction and execution), `ChatPane` (panel), and `DocListDialog` (drawing list).
- After changes, verify on a test drawing first: panel opening, OpenCode connection, conversation switching, code-block extraction and execution, and error messages.
- Do not commit build artifacts such as `bin`, `obj`, `build`, `install`, or `*.dll` / `*.zip`; they are ignored by `.gitignore`.

## License

This repository is publicly available under a **custom source-available license** (see `LICENSE` in the repository root).

- Permitted: personal learning, research, testing, and evaluation; non-commercial use and modification; non-commercial redistribution of unmodified copies, provided attribution and the license text are preserved.
- Restricted: **commercial use requires prior written authorization/licensing from the author** (including paid sales, paid services, SaaS / hosting, commercial project delivery, internal production use within a business, ad-monetized use, or inclusion as part of a commercial product or service); sublicensing, resale, rental, or lending without authorization is prohibited; copyright notices, author attribution, and the license text must not be removed or altered.
- Trademark: this license does not grant rights to use the "AICAD" name, logo, or other brand identifiers; derivative projects must be released under a different name and branding.
- Disclaimer: the software is provided "AS IS", without warranty of any kind, express or implied; you assume all risks arising from use.

## Commercial Licensing

Commercial use (including paid sales, paid services, commercial project delivery, enterprise production use, etc.) requires prior written authorization from the author.

- Contact: https://github.com/AIJIA1990/AICAD/issues

## Disclaimer

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. This plugin **automatically executes** CAD / LISP code generated by large language models, which may modify or even damage your drawing files. Always verify on test drawings first and keep backups of important drawings. The author is not liable for any data loss or business loss caused by the use of this software.
