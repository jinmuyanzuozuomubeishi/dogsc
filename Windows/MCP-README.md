# DogSC Windows · MCP 项目编辑

此 ZIP 面向 Windows x64，运行需要 .NET Framework 4.8。HTML 动效的预览与导出需要 Microsoft Edge WebView2 Runtime。若电脑缺少运行时，请先安装微软提供的 Evergreen WebView2 Runtime，再重新启动 DogSC。 [微软 WebView2 下载](https://developer.microsoft.com/en-us/microsoft-edge/webview2/)

1. 解压 ZIP，运行 `Start-DogSC.cmd`，打开一段视频或已有的 `.dogscwin` 项目。
2. 点击 DogSC 工具栏的文件夹图标，选择「启用 MCP 编辑」。状态栏会显示是否启用成功。每次启动后按需开启。
3. 在 PowerShell 把下面的路径替换为解压后的实际绝对路径，然后运行。

```powershell
codex mcp add dogsc-windows -- 'D:\Apps\DogSC\Windows\bin\DogSC.Mcp.exe'
codex mcp list
```

4. 启动新的 Codex 会话，试用下面这段话。

```text
请用 dogsc-windows 读取我在 DogSC 打开的项目。在第 2 秒分割第一段录屏，
然后在第 0.5 到 1.5 秒加一个 1.8 倍的手动缩放。修改后告诉我时间线现在有几段。
```

预览改动后按 Ctrl+Z 可以逐次撤销，按 Ctrl+S 保存项目，使用 DogSC 的导出窗口生成视频。关闭项目菜单里的 MCP 开关可断开连接。

## 工具与时间

- `get_project` 读取当前项目，返回剪辑片段、手动缩放、项目会话 ID 和修订号。
- `split_clip` 按成片时间分割。
- `trim_clip` 按单个片段播放时间保留一个区间，片段起点为 0 秒。会根据倍速换算到素材时间。
- `delete_clip` 删除项目里的片段。片段索引从 0 开始，项目至少保留一段。
- `add_zoom` 按成片时间添加手动缩放，倍率为 1 至 3。

写入工具都需要 `project_session_id` 和 `revision`。编辑、撤销或换项目后，用最新工具结果或重新读项目再继续。连接同一 Windows 用户下已启用 MCP 的 DogSC 窗口。编辑通过本机命名管道传递，提供给 Codex 的项目摘要包含基础时间线数据。

在 Windows 编辑器里点击左侧「摄像头」或时间线上的摄像头轨道，即可调整画框、遮罩、水平镜像和取景。Codex 可通过 `timeline_get` 找到 `role: "camera"` 的轨道 ID，再用 `timeline_update` 的 `changes` 对该 ID 提交 `patch: {"mirror": true}`。预览和导出会在原有位置及遮罩内水平翻转画面。

调整取景时，在同一个摄像头轨道上提交 `contentScale`（1–4 倍）以及 `contentPosition`（源画面归一化坐标 `x`、`y`）。例如 `{"contentScale": 2, "contentPosition": {"x": 0.3, "y": 0.5}}` 会放大偏左的画面。画框本身的位置和大小可用 `x`、`y`、`width` 单独调整。

在「摄像头」面板添加运镜后，可从独立时间线轨道选中并编辑目标位置、宽度、圆角、不透明度、过渡时长和过渡曲线。Codex 可通过 `camera_motion_add` 创建，并用 `timeline_get.cameraMotion` 查看。传入 `curve`（`x1`、`y1`、`x2`、`y2` 均为 0 到 1）可使用自定义曲线。

新录制项目的系统声音可在左侧「声音」面板或点击对应时间线轨道后单独调节。滑到 0 可静音，素材音量独立保留。

用 `html_update` 修改同一个 HTML 动效时，修改后的内嵌 `dogsc-sound` 会重新生成对应的声音。提交空数组可移除该声音。画面和声音作为一次项目编辑，可一起撤销。

叠加 HTML 动效的音轨跟随实例的时间、时长和源起点。在 `timeline_update` 中给动效 ID 提交 `patch: {"soundtrack": {"volume": 0.35}}` 可独立调整这一处的音量。

主轨 HTML 动效在 `timeline_get.mainTrack` 中标为 `html`。用主轨片段 ID 修改 `source.start`、`source.end` 或 `source.speed`，画面和内嵌声音随主轨片段同步。分割后两段继续引用原动效素材的对应区间。

HTML 动效的摄像头插槽支持通过 `timeline_update` 对实例提交 `cameraSlot`，可修改画框边界、圆角、与动效的图层顺序以及框内取景。例如已有插槽时，可提交 `{"cameraSlot": {"width": 0.25}}`。插槽未指定的取景倍率和中心继承摄像头轨设置。

Mac 的用户模板可以复制到 Windows 用户的「视频」文件夹下的 `DogSC\模板`。Windows 支持 `.html` 和 `.dmhtml`，也能解析模板内相对该目录的音效样本引用。若用户模板与内置模板同名，可使用 `library/` 前缀明确选择用户模板。

录制时可点击浮条的「标记」，或使用按钮提示的全局快捷键。默认是 Ctrl+Alt+M，若已被占用则尝试 Ctrl+Shift+M。标记随项目保存，`get_project.recording_markers_seconds` 返回剪辑后时间。

在 Windows 导出窗口选择「仅音频」，可将当前时间线混音保存为 M4A。对主轨的裁剪、重排和变速，以及项目音轨的音量设置，都会反映在导出结果中。

项目菜单的「将视频添加到主轨末尾…」可加入另一份录屏。各片段引用各自的原始素材，保存后请保留原文件。不同宽高比的追加素材会等比适配项目画面。每份素材在时间线上显示自己的缩略图和音频波形。

Codex 可调用 Windows 扩展工具 `timeline_add_recording`，提交本机绝对路径和 `timeline_get` 返回的修订号。省略 `start` 会追加到末尾，也可指定成片秒数插入。主轨片段的 `source.path` 用于区分各自的录屏素材。

多录屏项目的语音复核会在剪接点两侧列出各自的 `sourcePath`。切换源文件或修改片段时间后，请重新获取语音分析 ID。

`canvas_snapshot` 返回当前片段的 `sourcePath`。使用 `view: "source"` 可获取未套用项目画布的源画面，`maxDimension` 限制输出最长边，并保留该素材的比例。

Windows 编辑器中可选中缩放、屏幕 3D、贴图或柔化片段，用 Ctrl+C 复制整个效果、Ctrl+V 粘贴到鼠标指向的时间线位置（鼠标在时间线外时使用播放头）。Ctrl+Shift+V 向选中的同类片段粘贴属性，保留该片段原有的起止时间。

可通过 `settings_get.cursor` 查看光标设置，用 `settings_set` 提交 `patch: {"cursor": {"timeOffset": -0.125}}` 将独立光标和点击反馈提前 125 毫秒。MCP 的单位是秒，正值延后，范围为 −2 到 2 秒。校准留在各自的主轨片段内。


## 扩展编辑工具

- `project_summary`、`timeline_get`、`timeline_inspect` 查看项目和轨道对象。后两者提供稳定的对象 ID，读取的修订号可用于批量写入。
- `timeline_cut` 按成片秒数批量删除区间。已有的字幕、贴图、缩放和 3D 轨道随剪辑移动。`timeline_update` 按 ID 修改片段属性，`timeline_remove` 按 ID 批量删除。
- `zoom_add`、`motion3d_add`、`highlight_add`、`timeline_add_sticker` 编辑运镜、柔化、聚光和贴图。`pointer_events` 读取鼠标事件。
- `subtitles_set` 接收已有时间码的双语字幕，`subtitles_update_text` 原位纠错，`subtitles_get` 和 `subtitles_style` 读取字幕和调整排版。字幕会显示在预览和导出画面。
- `canvas_snapshot` 返回本机 PNG 路径，`settings_get` 和 `settings_set` 读取和修改部分画布与音量设置。

本地 UTF-8 SRT 可通过 `subtitles_import_srt` 和 `subtitles_export_srt` 导入导出。`audio_export` 将剪后录屏音轨导出成 M4A。

## 本地语音识别

在解压目录中用 PowerShell 运行 `powershell -NoProfile -File .\Windows\Setup-Whisper.ps1`。运行时随 ZIP 提供，脚本单独下载并校验约 488 MB 的多语言 Whisper small 模型。已有模型文件时，可给脚本传入 `-ModelFile` 和该文件的绝对路径，本地文件也会校验。之后转写和波形分析在本机进行。

- `audio_transcribe` 返回成片时间上的字幕片段和编号词。指定 `language` 为 `zh`、`en` 或 `auto`。
- `audio_analyze_edits` 返回停顿、重复短语候选和按需返回的波形。停顿是剪辑参考。
- `timeline_cut` 可使用同一分析返回的 `analysisId`，并提供 `wordRanges` 或 `pauses`。剪后重新分析，再用 `subtitles_set_from_words` 写字幕。`subtitles_align_to_speech` 可在现有字幕边界内收紧静音。
- `timeline_insert_black` 按成片时刻插入全黑片段，默认 2 秒。后续轨道随之向后移动，可撤销。

`media_import` 将本地素材复制到当前项目的素材箱，原文件保留。`media_list` 返回素材 ID、路径和缺失状态。项目素材副本保存在当前 Windows 用户的 `%LOCALAPPDATA%\DogSC.Windows\McpMedia\projects`。

`timeline_add_audio` 可加入本地背景音乐或音效。支持音量、淡入淡出和录屏音轨驱动的背景音乐压低。预览、MP4 和 M4A 使用同一套混音。

尚待移植的功能包括网络素材下载、合成音效、叠加视频、完整的口播剪接复核和 HTML 动效。


### MCP 混合图层顺序

`timeline_get` 和 `timeline_inspect` 返回 `visualLayerOrder`，由后到前列出普通视频、贴图和独立悬浮 HTML 动效的 `id`、`kind` 和从 0 开始的 `visualLayerIndex`。在 `timeline_update` 中按列表里的 ID 传 `patch: {"visualLayerIndex": 0}` 可置底；多个修改按请求顺序执行，一次撤销。建议同时传读取时取得的 `revision`，防止覆盖别处的编辑。

Windows 为保留既有客户端兼容性，原视频 `layerIndex` 仍表示视频列表位置，不与 `visualLayerIndex` 混用。主轨、摄像头、字幕以及绑定主轨、画框或摄像头槽的 HTML 不属于这份排序。

## 应用内 AI 助手（Windows）

在项目文件夹菜单选 **AI Assistant**。填写兼容 OpenAI 的 API 基础网址（例如模型服务文档中的 `/v1` 地址）和模型名；如果服务要求密钥，在窗口内填写。密钥只在当前窗口中保存，不写入项目。基础网址要求 HTTPS；仅本机回环地址可用 HTTP。应用不会跟随服务端的重定向。

打开窗口不发请求。点击 **Send** 后，当前输入和有限的最近聊天发送给选定服务。开启项目时长选项后，发送的项目数据只包含时长，不包含媒体、文件名或字幕。助手提出的缩放、3D、摄像头运镜或突出显示会先列出参数，只有点击 **Apply proposed edit** 才应用；项目版本变化后要重新生成，已应用的改动可撤销。

这是 Windows 应用内 API 聊天，不替代外部 Codex/Claude 的 MCP 接入。上述流程目前使用合成数据验收，不代表已连接任何真实账号。

开启“共享播放头处这条字幕”只会把所选一条的文字交给提供商，其他字幕和媒体不会发送。模型可提议改原文、翻译，或基于项目时长提议添加短合成音效。仍须逐项确认，字幕时段不变。

Windows AI 助手也支持 **Codex CLI**。只有你选择受信任的本机 `codex.exe` 并点击发送才启动它。它使用已有登录，运行在单独目录，不把项目路径作为工作目录，也不注册外部 MCP；返回的可用项目编辑仍须在 DogSC 内确认。动画标题使用自带的安全样式，只接收文字和时间，不运行模型生成的 HTML。

这条路径用模拟 CLI 验收，不代表已验证你安装的实际版本或账号。CLI 参数来源见 [Codex 命令参考](https://learn.chatgpt.com/docs/developer-commands?surface=cli)；配置项见 [Codex 配置基础](https://learn.chatgpt.com/docs/config-file/config-basic)。

**Claude Code** 也可由用户选择受信任的本机 `claude.exe`。DogSC 在独立目录启动，并按 [Claude Code 命令参数说明](https://code.claude.com/docs/en/cli-reference) 禁用内置工具和外部 MCP。命令行接入只通过了合成测试，不代表已验证真实安装或账号。

在编辑器按 **F1** 或从项目文件夹菜单打开快捷键速查。新增 Shift+左右键移动五帧、Ctrl+E 导出、Ctrl+K 打开 AI、Ctrl+Alt+L 切换素材箱、Ctrl+Alt+I 添加录制；现有 Ctrl+B、Ctrl+Y 等仍可用。

在字幕检查器可点击 **本地生成字幕**。Whisper 在本机运行，支持单独的麦克风轨及其同步校准，不需要把视频或音频交给 AI 服务；如果已有字幕，需先确认替换。AI 助手可提出单个时段的裁切建议，但必须由人确认才修改时间线，源文件保留并可撤销。

### 视频声音分离与重关联

选中主视频片段后到「声音」检查器，或选中叠加视频进入该图层检查器，点击「分离声音」。独立音轨可修剪、移动、调音量和速度；重新关联时保留源时间上的修剪、音量、速度和淡入淡出，不采用独立轨在时间线上的位置。该操作支持撤销，不修改源媒体。
通过 MCP，使用 `timeline_get`/ `timeline_inspect` 取得片段 ID 和当前修订号，再用 `timeline_update` 单独提交 `patch: {"audioLink": "detach"}` 或 `patch: {"audioLink": "reattach"}`。`audioDetached` 和 `audioReattached` 表示关联状态。仍需在应用内手动保存。

### 主轨与叠加轨间移动

选中自己的视频、HTML 动效或贴图，在检查器点「移到主轨」或「移到叠加轨」。移回去时保留素材、源时间、位置和声音；原录制不作为素材移动。从主轨移到叠加轨时，剩余主轨必须能容纳片段长度。
MCP 在 `timeline_update` 的单个修改上提交 `videoPlacement`、`motionPlacement` 或 `stickerPlacement`，值为 `{"track": "main", "start": 0.5}`，或将 `track` 改为 `overlay`。每次移轨只需撤销一步。保存项目后，关联音轨也会从项目自带的文件读取。

### 受限模式的原生 CLI

DogSC 可从自己安装的 Kimi Code 或 Antigravity CLI 生成编辑建议。先在供应商终端完成登录，再在 DogSC 的 AI 助手里选择可信的本机可执行文件。没有自动安装或保存可执行文件路径，也不会把打开的项目作为 CLI 工作目录。只有主动勾选才会附带项目时长或当前字幕摘录。

- Kimi Code 使用 [ACP](https://moonshotai.github.io/kimi-code/en/reference/kimi-acp.html)：请求规划模式，拒绝工具授权，不向会话提供项目文件或 MCP 服务。若 CLI 不支持规划模式，建议用兼容 API 而不是开启自动审批。
- Antigravity 使用 [无界面模式](https://antigravity.google/docs/cli/headless/)和[限定工具的本地代理配置](https://antigravity.google/docs/subagents?app=antigravity)。不会启用跳过权限的选项。若启动时报告额外工具，不继续处理回复。
- 两者输出的编辑建议都要在 DogSC 内审核后才会应用，修改可撤销。隔离验证使用模拟协议数据；真实安装、版本和账号仍需要用户现场验收。


### Mac 导入素材的片段裁剪

用 `timeline_inspect` 取主轨片段 ID、当前 `revision` 和已经设置的 `value.sceneStyle.canvas.crop`。用 `timeline_update` 在 `changes` 中提交该 ID 和 `patch: {"sceneStyle":{"canvas":{"crop":{"x":0.5,"width":0.5}}}}`，只保留右半。坐标是原素材的 0 到 1 比例；未填写的坐标沿用当前值。用 `{"x":0,"y":0,"width":1,"height":1}` 恢复完整画面。它不改变录屏裁剪，也不改变素材的有框/无框状态。


主轨视频和 Mac 导入的主轨 HTML 支持 `value.media.sourceAspectRatio`。在 `timeline_update` 提交 `patch: {"media":{"sourceAspectRatio":1.5}}` 设置宽÷高，提交 `null` 恢复自动比例。这个操作不修改源文件。

主轨插入素材可以用 `timeline_inspect` 读取 `value.media.screenAppearance`，再用 `timeline_update` 提交 `patch: {"media":{"screenAppearance":{"borderColor":"#FF0000"}}}`。未提交的边框字段保持不变，`screenAppearance: null` 清除素材独立样式；片段样式仍优先。


### HTML 动效取样

`html_preview` 传 `path` 时保持整画布的源码预览；要检查主轨 HTML 片段的响应式布局，请改传 `timeline_inspect` 中的动效或主轨片段 `id`（两者只选其一：`path` 或 `id`）。`times` 始终是 HTML 源时间，不是时间线位置。按 `id` 取样会使用 Mac 导入主轨 HTML 片段的有框或平铺内容区，PNG 只包含动效本身，不带成片的背景和边框。


`project_summary.motions[].path` 是可交给 `html_preview` 的动效引用（不保证磁盘已有独立 HTML 文件）；`templatePath` 单独表示模板来源。元素位移在 `userEdits` 同时提供 Mac 格式 `movedBy: {x,y}` 和已有 `dx/dy`（如果原条目有这两个字段）。


`html_elements` 是只读查询：传 `{"id":"<HTML 动效或主轨片段 ID>","time":0.15}`。`time` 用 HTML 源秒数，省略时取片段剪入点。返回 `width`、`height`（CSS 视口大小），`elements`（稳定 `key`、`x/y/w/h`、类型和文字等），以及 `motionId`、`sourceTime` 和 `revision`。这些矩形属于 `html_preview(id)` 的内容视口，不是整个成片画布。
