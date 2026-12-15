# Windows MCP 对齐验收

基准为 DogSC macOS v0.2.1 的 MCP 源码和编辑指南。Windows 已注册 36 个同名工具。参数、工作流和渲染结果按下表验收。 [MCP 源码](https://raw.githubusercontent.com/laogou717/dogsc/cac5ae55c34ea95197b2edba17fd0173bd688910/Sources/DogSCMCP/main.swift) · [编辑指南](https://raw.githubusercontent.com/laogou717/dogsc/cac5ae55c34ea95197b2edba17fd0173bd688910/Resources/Agent/DogSC-Skill.md)

| 能力 | Windows 当前状态 | 验证 |
|---|---|---|
| 主轨分割、裁剪、删除、按区间剪切 | 支持；批量操作使用稳定 ID 和修订号 | Codex 解压包实测；无效批次、撤销、保存重开与导出回归 |
| 插入黑场 | 支持；字幕和已有编辑轨道按插入时刻迁移 | Codex 解压包实测；回归检查黑场像素与成片时长 |
| 字幕 | 预览、成片烧录、双语、原位纠错、SRT 进出以及按词生成 | 双语文本和 SRT 往返、MP4 像素对照，Codex 按词生成 |
| 离线语音 | Whisper small，编辑后录屏音轨上的编号词、停顿和波形 | 中文和英文合成口播，经 Codex 从解压包实测 |
| 口播复核 | 提供波形、按词或按停顿删剪、已有和新建剪接点复核及剪后剩余停顿 | 剪接时间、源片段、两侧波形、静音帧数、停顿映射和分析 ID 失效通过回归；短噪声分组和细粒度声学指标待对齐 |
| 项目素材 | 本地原文件保持，项目拥有自己的副本；支持列出素材、共享目录和资料库目录 | Codex 实测导入；回归检查字节一致、重复导入、撤销与重开 |
| 独立音轨 | 音乐、音效、淡入淡出、音量、录屏音频驱动的背景音乐压低 | Codex 放置及导出 M4A；WPF 混音播放和 MP4/M4A 信号回归 |
| 画布、运镜、贴图和截图 | 支持现有 Windows 原生效果；设置、截图几何、缩放的目标与过渡能力仍有差距 | PNG 抓帧、3D、聚光和画布设置回归 |
| 叠加视频 | 已接入视频轨、音量和最高 4 倍缩放 | MCP 添加、抓帧，黑场主轨上的视频像素进入成片；合成素材已验证多个视频叠加时摄像头层序；摄像头运镜支持可编辑曲线，剪接点前后及回落结束的三帧通过 60 FPS MP4 像素核对 |
| HTML 动效 | 支持用户模板目录、WAV 样本、内嵌音效更新和主轨变速 | 逐帧 PNG、MP4 像素对照、立体声声道和用户模板读取通过回归；30 FPS 的 2 倍速合成导出中，画面变色与提示音起点相差约 9.3 ms；实际 Mac 用户模板仍待验收 |
| 合成音效 | 可生成并放入时间线 | 合成并放置的回归通过；完整预设试听待验收 |
| 网络素材 | 已接入 HTTPS 下载、来源信息和去重 | 受限地址与非 CC0 音效拒绝通过；同内容补齐来源与重试去重通过；公开 HTTPS 下载成功路径待验收 |

本次用生成的中英文短录屏和合成图形验证。Windows ZIP 随附 Whisper 运行时，模型单独安装。素材箱文件位于当前 Windows 用户的本地数据目录。

## Windows 摄像头录制

录制浮条可选择 DirectShow 摄像头，默认关闭。开始录屏后，摄像头与屏幕在同一个采集进程中录制，暂停与继续共用录屏控制。停止后，项目自动加入独立摄像头轨道，可以继续调整画中画及其动效。

使用合成摄像头和测试窗口通过了录制、暂停、继续、保存后重新打开及摄像头画面解码。新录制的摄像头轨按主轨源时间取帧，随裁剪、片段重排和倍速变化，插入黑场时隐藏。真实摄像头设备、音画延迟和长时间录制仍待验收。

## Windows 系统声音录制

录制浮条可开启系统声音，默认关闭。通过 Windows WASAPI 回环采集录制开始时的默认播放端点，随录屏暂停和继续。项目保存后会加入可单独调节的「系统声音」轨。

窗口录制可选择「所选窗口 App」。该模式通过 WASAPI 采集窗口所属进程及其子进程的音频，需要 Windows 构建 20348 或更新版本。

本机已用两个独立进程同时播放 733 Hz 和 997 Hz 验证录音范围。全部系统声音包含两种信号，所选窗口模式保留 733 Hz，独立进程的 997 Hz 低于检测阈值。两种模式均通过暂停、继续和保存后重开验证。新录制生成的系统声音轨跟随主轨裁剪和变速，黑场静音，仍可独立调节音量。预览和导出共用混音路径。采集延迟仍待量化验收。


- **摄像头源替换（主录制）：** 支持较短素材、忽略外部视频音轨、撤销/重做和项目相对副本，Canvas 与 MP4 及原音频逐样本通过。追加录制仍无独立摄像头源，不能计为全部 SRC-003 对齐。Windows 完整回归 15:49:04：`PASS`。


- **录制素材库：** 支持独立视频与 Windows 项目主屏幕源先入库、再从播放头插入，已放置/未放置副本都可以随项目迁移。15:54:41 完整 Windows 回归通过；摄像头、系统声、指针及多来源尚未对齐。


- **导入录制的独立摄像头：** 保留原镜头、按来源显示/替换；分割重排、短视频结束、撤销、MP4 和随项目迁移通过。16:02:22 完整 Windows 回归通过。尚未导入独立系统声与指针。


- **导入录制的系统声：** 按来源剪切、变速和重排，短轨补静音，可独立调节并随项目迁移。16:08:17 混音与实际 MP4 完整回归通过；鼠标轨迹和时间标记待补。


- **导入录制的鼠标轨迹、点击和标记：** 按来源重新映射到输出时间线，裁切 Canvas 与实际 MP4 均验证；16:21:46 完整回归通过。下一项是跨项目的多录制源导入。


- **多录制来源项目入库：** 可导入 Windows 项目所有登记来源和旧版直接追加的视频，身份与共享屏幕字节分离，独立轨道、标记及实际 MP4 已验证。16:28:34 完整 Windows 回归通过。下一批录制卡片拖放。


- **录制卡片拖放（部分对齐）：** 当前项目的录制卡可拖到主轨，缩放/滚动后按内容时间插入、近剪口贴边、支持一步撤销。手动插入及普通文件拖入不变。16:48:26 Windows 自动回归 `PASS`，证据 `Windows/bin/mcp-project-test/74c22f314b1f4c1cbc3bbe553a99c28a/multi-recording-import`；未人工桌面拖动，Mac 的完整磁吸范围、素材缩略预览及源入出点仍待对齐。下一项跨项目录制收藏。


- **跨项目录制收藏（屏幕视频）：** 主录制/录制卡可复制屏幕源进独立收藏，跨项目导入、自带项目副本，取消收藏不改已导入项目；MCP `media_list` 可见。16:57:08 Windows 回归 `PASS`，证据 `Windows/bin/mcp-project-test/5764e817a1c84272b670ab13a0127c97/recording-favorites`。不等于普通素材的全功能收藏或 Mac 收藏库互通。


- **普通素材随项目迁移：** 图片、视频、音频、动效保存到同级 `assets/media/`，保留 ID、来源及对应的时间线/画布链接；旧项目兼容。本机缓存移走后另存、搬目录、重开、MCP 列表和实际 MP4 验证 `PASS`（17:06:24），证据 `Windows/bin/mcp-project-test/b432df03af14491e998c4d730d135495/portable-project-bin`。非素材库外链不自动装入，仍非 Mac 项目包互通。


- **普通项目素材库（手动导入与浏览）：** 项目菜单可批量导入、按种类筛选并提示缺失素材，不依赖 MCP。17:11:10 Windows 自动回归 `PASS`，证据 `Windows/bin/mcp-project-test/f40a767b194349e2aa20407e8deca3e9/manual-project-media`；尚未人工点击文件选择器，也未补普通素材卡放置与预览。


- **普通素材手动上轨（部分对齐）：** 从项目素材库按播放头加入视频主轨、独立音轨或位图贴图。18:20:10 完整 `PASS`，证据 `Windows/bin/mcp-project-test/351403a35dce404292996319dffbefa0/manual-media-placement`，含真实 MP4。尚未实现普通素材轨间拖放、叠加视频或动效一键放置。


- **普通项目素材拖放（第一批）：** Windows 项目素材库的视频可拖主轨，音频与位图可拖到各自的新增轨入口，已有录制卡和播放头按钮保留。19:23:58 完整回归 `PASS`，校验缩放落点、错轨拒绝、撤销、保存重开和成品音画，证据 `Windows/bin/mcp-project-test/85466ba3687049199de2a6995b983004/manual-media-placement/placed.mp4`。未实拖鼠标；已有分层轨和监看器入出点尚未覆盖。


- **项目素材独立预览：** 普通视频、音频和 PNG/JPEG/GIF 首帧从项目素材库打开，初始暂停且不改项目内容。19:47:27 Windows 回归 PASS，实际首帧和音频长度已验证，证据 `Windows/bin/mcp-project-test/7f869e62298d42c99425e6a14eee77ba/manual-media-placement`。未验证现场原生播放；入出点、录制源复合预览、HTML/GIF 全帧仍待补。


- **普通音视频源素材入出点：** 手动预览的标记应用到同素材的播放头放置及拖放，视频主轨/独立音轨有效。19:54:15 Windows 回归 PASS，真实 MP4 验证源画面、指定音频和截断，证据 `Windows/bin/mcp-project-test/a259dd3fdb9647f59816c45b531f5d02/manual-media-placement/trimmed.mp4`。视频叠层、复合录制源及动画区间待补。


- **普通视频叠层放置：** Windows 项目素材视频可放到新增叠层，使用预览源区间、不挤动主轨。20:00:01 完整回归 PASS；保存重开、撤销及成片叠层像素已验证，证据 `Windows/bin/mcp-project-test/c7aaf30e0bd14ddfa3b2683f8deedc1f/manual-media-placement/video-overlay.mp4`。既有混合分层轨排序未覆盖。


- **视频叠层手动时间编辑：** 叠层可选中，在右侧调整时间线起点/源入点/时长、移除或撤销。20:08:11 完整回归 PASS，已验证改后成片，证据 `Windows/bin/mcp-project-test/9d2285678a3d49e6a5a0988d65eb9ba0/manual-media-placement/video-overlay.mp4`。不含时间线拖动把手或完整图层顺序。


- **叠层视频时间线拖移/裁切：** 移动保留源区间，片头/尾按速度换算且限制在可用范围。20:15:02 完整回归 `PASS`，与主轨独立，证据 `Windows/bin/mcp-project-test/62c76c2ac83d4e818c1cea8efadf6b58/manual-media-placement/video-overlay.mp4`。未验实体鼠标及混合层顺序。


- **叠层画面位置和大小：** 可在预览中拖动及等比缩放，也可输入百分比；20:20:53 完整回归 PASS，取样验证预览与成片一致，证据 `Windows/bin/mcp-project-test/cf1409d577374fd79ccfb5a59b44836f/manual-media-placement/video-overlay.mp4`。混合图层排列待补。


- **普通视频叠层前后顺序：** 可前移/后移一层，跳过摄像头槽位。20:27:39 Windows 完整回归 PASS，两种顺序已核对暂停预览和成片，证据 `Windows/bin/mcp-project-test/0d0b661a164a483db8ca0fb5ae638929/manual-media-placement`。跨类型层顺序仍缺。


- **普通视频与贴图混合顺序：** 两类可互相覆盖，支持前移/后移及置顶/置底，旧默认保持。20:43:21 项目完整回归 PASS，20:43:35 贴图界面回归 PASS，证据 `Windows/bin/mcp-project-test/680c3e75f1d74efb8a52a25074c2d662/manual-media-placement`。HTML、摄像头、字幕尚未并入同一层序。


- **独立 HTML 动效层顺序：** 与普通视频和贴图共同排序，20:52:14 Windows 完整回归 PASS，浏览器实渲染和两份导出核对通过，证据 `Windows/bin/mcp-project-test/26d1f880fb654a69a552737f68be877c/manual-media-placement`。绑定主轨、摄像头槽、字幕仍为原阶段；统一层序的 MCP 接口待补。

- **MCP 混合图层**：`visualLayerOrder` 读取，`visualLayerIndex` 写入，旧 Windows `layerIndex` 保留；21:18:07 真实管道、回滚/撤销及 MP4 核对 PASS。证据 `Windows/bin/mcp-project-test/20a9a26d0eb04dfc97c0b154d43f7d0b/manual-media-placement`。Mac 原生项目包导入仍缺。

- **Mac 原生包屏幕源**：21:40:23 Windows 全项目回归 PASS（合成清单样本，含 .dogscproject / .silkyproject、多源、入库和 MP4）；独立声轨、摄像头和原剪辑尚未对齐。

- **Mac 原生包指针、标记及系统声**：本机 21:43:38 验证来源与时间映射，21:47:07 全回归验证内嵌系统声及独立静音。外置麦克风、摄像头与原剪辑继承仍缺。

- **Mac 原生包独立摄像头**：21:51:06 Windows 回归 PASS，保存重开及成片显示窗口经验证。支持偏移、起点、固定倍率和源终点；分段同步锚点、摄像头样式、独立麦克风和原剪辑继承仍缺。

- **Mac 原生包独立麦克风**：22:19:49 Windows 完整回归 PASS，保存/重开、偏移与录制时钟、系统声与麦克风分别静音通过。Mac 素材箱与完整时间线迁移仍缺。

- **Mac 素材箱与原项目迁移**：22:27:59 素材箱、22:31:34 主轨与双语字幕、22:35:06 缩放与模糊、22:39:12 贴图、22:42:40 视频叠层与混合层级先后通过 Windows 完整回归。HTML 动效迁移、特殊画面/音频等仍缺；样本是合成清单，并非真 Mac 生成。

- **Mac 原项目独立 HTML 动效**：22:48:27 Windows 完整回归 PASS，已核对层级、位置、源偏移、基本属性、透明度和成片像素。原版主轨 HTML 及复杂动效尚未迁移。

- **Mac 原项目后续迁移**：22:55 主轨 HTML、22:59 随片音轨、23:11 独立动效摄像头槽与主轨静态图、23:17 独立音频、23:21:33 摄像头运镜通过本机完整回归。屏幕 3D 时序、复杂样式与实机样本仍缺。

- **Mac 屏幕 3D 运镜时序**：23:48:06 Windows 全回归 PASS，保存重开及实际成片核对。覆盖进退相位、片段末尾后回落、无回落保持和相邻直接衔接；未覆盖 Mac 锚点精确布局、组合与焦点特效。

- **Mac 画布样式**：23:53:06 全回归 PASS。比例、裁剪、摆放、边框、圆角、框体和背景预设经过保存重开及 MP4 验证；精确装饰尺寸、阴影和背景模糊仍未对齐。

- **Mac 包内图片/视频壁纸**：23:57:40 Windows 全回归 PASS。核验保存后整体移动文件夹，重开并输出真实图像和视频壁纸。绝对系统壁纸回退安全预设。

- **Mac 摄像头基础样式与源内裁剪**：00:02:11 Windows 全回归 PASS，保存重开及成片核验定位、裁剪和内容缩放；逐片段外观过渡、跟随缩放和美颜仍待处理。

- **Mac 摄像头运镜几何与相位**：00:10:31 Windows 全回归 PASS。保存重开、进退相位、贴边宽度与成片位置已核对；组合编辑待处理。

- **Mac 框体与工具栏缩放**：00:15:05 Windows 全回归 PASS。导入、保存重开、MCP 编辑与实际导出均验证。外圆角和内容圆角待验收。

- **Mac 框体内外圆角**：00:19:42 Windows 全回归 PASS。迁移两个独立圆角，手动与 MCP 可修改或复原；已验证保存重开、计算和实际导出。

- **Mac 运镜联动组**：00:26:29 Windows 全回归 PASS。保留分组并验证两轨边缘调整及 MCP 时间联动。整块拖动和组合预设待完成。

- **Mac 运镜整块拖动（屏幕侧）**：00:31:04 Windows 全回归 PASS。正向和反向拖动的另一轨位置从手势起点重算，未重复叠加；继续摄像头侧拖动。

- **Mac 运镜整块拖动（摄像头侧）**：00:35:41 Windows 全回归 PASS。覆盖重算配对屏幕位置、反向拖动及另一轨邻接限制；接续独立录制分段同步。

- **Mac 摄像头分段同步锚点**：00:40:47 Windows 全回归 PASS。两个不同时间斜率保存重开、预览和实际 MP4 验证；继续麦克风锚点。

- **Mac 麦克风分段同步锚点**：00:48:13 Windows 全回归 PASS。单独用两种频率核对成片中的麦克风取材和分段时间。

- **Mac 屏幕 3D 源内锚点**：00:53:04 Windows 全回归 PASS。偏心枢轴、缩放、效果辅助线及实际 MP4 使用同一变换，未改 Windows 原生项目模式。

- **Mac 焦点模糊导入**：00:58:09 Windows 全回归 PASS。保存重开及实际 MP4 对照验证；不同平台模糊核的逐像素一致性未宣称。

- **Windows 焦点模糊编辑**：01:03:16 Windows 全回归 PASS。MCP 修改、关闭及实际导出已核验；也加入手动检查器参数。

- **Mac 录制来源独立屏幕装饰**：01:08:47 Windows 全回归 PASS。每一来源保存自己的框体与边框，不覆盖画布设置；逐片段样式和过渡仍待迁移。

- **Mac 背景模糊**：01:13:51 Windows 全回归 PASS。焦点不模糊录制前景，红蓝壁纸边界通过真实 MP4 核验。

- **Mac 剪辑片段独立摄像头外观**：01:18:58 Windows 全回归 PASS。覆写片段样式不改变源摄像头，保存重开和实际成片已核验。

- **Mac 相邻片段摄像头过渡**：01:24:05 Windows 全回归 PASS。按 0.36 秒窗口核验切点连续性、半程和结束尺寸。

- **Mac 3D 初始画面一致性**：01:29:14 Windows 全回归 PASS。打开面板不改变 Windows 导入项目的初始缩放，MCP 和界面采用相同基准。

- **Mac 剪辑片段画布外观**：01:34:20 Windows 全回归 PASS。独立背景与位置保存重开、实际成片核验；项目宽高比和原裁剪不被片段偏好覆盖。

- **Mac 相邻片段画布过渡**：01:39:26 Windows 全回归 PASS；验证切点连续性、半程和结束位置。未发布。

- **Mac 逐片段指针样式**：01:53:38 Windows 全回归 PASS。逐片段形状、可见性、大小与点击效果不会污染另一段。

- **Mac 弹簧运动参数**：02:03:32 Windows 全回归 PASS。逐片段运动参数不会污染另一段，核验曲线端点。

- **Mac 摄像头随屏幕缩放**：02:08:40 Windows 全回归 PASS。恢复 Mac 随缩放的尺寸比例；原生行为不变。

- **Windows 录制重做与面板只读**：02:21:18 全回归 PASS；解决重做测试因 JSON 键顺序产生的误报，继续验证真实状态。

- **导入录制摄像头设置**：02:26:54 Windows 全回归 PASS。按录制 ID 查询和编辑，逐片段的摄像头样式保留。

- **导入录制摄像头运镜创建**：02:32:05 Windows 全回归 PASS。无需重复添加摄像头素材，按实际录制来源创建运镜。

- **项目与片段弹簧参数**：02:37:15 Windows 全回归 PASS。`settings_get` / `settings_set` 支持项目默认值；`timeline_update.motion` 支持片段独立质量、刚度、阻尼及 `null` 重置。

- **片段光标样式**：02:47:24 Windows 全回归 PASS。`timeline_inspect` 返回片段样式，`timeline_update.cursorStyle` 独立编辑，`null` 恢复项目默认。

- **导入录制摄像头面板**：02:56:46 Windows 全回归 PASS。按当前片段编辑，保留共享录制默认；可恢复默认。

- **Mac 摄像头与屏幕布局预设**：03:01:53 Windows 全回归 PASS。命名保存、覆盖、删除、重开；联动时间范围和冲突保护。MCP 应用接口正在验证。

- **Mac 光标运镜和 MCP 成对布局**：03:12:49 Windows 全回归 PASS。Mac 光标四个模式、弹簧参数/点击对齐；`camera_layout_apply` 可同时指定摄像头与屏幕的布局。

- **MCP 摄像头片段样式**：03:17:57 Windows 全回归 PASS。`timeline_update.camera` 按片段编辑，`null` 恢复源设置。

- **摄像头美颜**：03:23:08 Windows 全回归 PASS。设置可按录制或片段读写；预览与导出共享本地实现。合成图验证背景保护，真实外设和 Mac Vision 对照尚未验证。

- **录制前摄像头预览**：03:32:50 Windows 全回归 PASS。合成视频验证预览、关闭和设置保存；未验证真实设备或录制同时预览。

- **Mac 片段混音**：03:38:02 Windows 全回归 PASS。`timeline_update.audio` 支持独立音量或静音，`null` 恢复项目设置。真实 MP4 两路音色已验证。

- **场景样式和命名场景预设**：03:46:19 Windows 全回归 PASS。`timeline_update.sceneStyle` 支持片段场景及重置。预设可按选择范围应用，素材和现有混音不变。

- **新录制默认场景与片段混音面板**：04:22:24 Windows 全回归 PASS。预设更新/默认及片段音量撤销。
- **录制中预览与独立视频输入**：04:28:37 Windows 三项报告 PASS，合成录制、独立分轨及项目编辑均通过。物理设备与苹果有线采集待验收。

- 12 月 4 日 Windows 完整回归：主轨静态图片、HTML 动效、场景裁切和字幕样式（`2413f5a90c414de18fa55fffc37d28b3`）；手动字幕时间线和原文/译文两份 SRT（`293acc7ced804f78b2fc08f0b75b39df`）。这些报告不替代实际 Mac 生成项目的互操作测试。

- **12 月 4 日 08:02:52，当前 Windows 构建七项软件回归 PASS。** MCP 项目证据 `514ef9670c4b40f09033ba8bc4215120`；提词器实际 WPF 离屏验证当前句居中高亮，系统声字幕回退、手动/MCP 编辑与成片、离线更新完整性均通过。记录见 [当前软件验收](../docs/MAC-021-SOFTWARE-RESULT.md)。尚未通过 Mac v0.2.1 全功能验收：待真实 Mac 工程对照、Windows 实际录制设备、真实 AI 提供商登录；Windows DirectShow 不能当作 Apple 数据线/Continuity 等价证据，也不能把 Windows 摄像头算法当作 Apple Vision 等价。没有访问真实录制设备、播放音频、打包或发布。

- **12 月 4 日 09:11:43，补齐 Mac 工程导出预设。** 源清单的分辨率、帧率、编码和画质随 Windows 保存重开；实际 MP4 经 ffprobe 确认为 160×90、HEVC、60 FPS，原素材仍为 30 FPS，源清单字节不变。新增两个针对性用例 PASS（导出 `0a0bb3db9d8d4f68b6b6d931547d5209`，混音 `aa03a2b057864cabbdeaa946c69a132c`）；未重复跑上一构建七项，也未打包。下一步：Windows 目前只有统一淡入；Mac 根清单 `openingSequence` 包含三个预设、阶段顺序及画面/摄像头/开场贴图分离动画，继续补完真实行为。

- **12 月 4 日 09:50:28，补齐视频主轨、摄像头素材、贴图的分层开场。** 读取 Mac 清单的聚拢/侧滑/轻 3D、缓动、参与元素、顺序、时长与层间延迟，Windows 可编辑并在保存重开后保留。只执行 MacProjectOpening：按真实导出帧的红/蓝/绿色块验证贴图→屏幕→摄像头依次进场，侧滑和轻 3D 成片不同，结束后回到同一构图。夹具 `0ecd0548fd3448d6820572a33345c0a2`；未动原 Mac 清单、未开实际设备、未重复旧七项、未打包。未用真实 Mac 保存样本对照，也未单独验收静态标题卡或 HTML 主轨卡的开场。下一项检查 Mac 工程包内改名/移位后的安全素材重新定位；先查 Swift 原逻辑，不对任意外部路径兜底。

- **12 月 4 日 09:53:46，Mac 工程包装内素材换目录后可打开。** 原路径优先；失效后只在对应包内目录找同名唯一项，候选有歧义时拒绝猜测；不会跨出工程包，也不写回原清单。合成工程的录屏、鼠标事件、贴图保存重开通过（`94ac1c16db904e92a6a506413b1005ad`），同一构建的分层开场真实 MP4 也通过（`894d61cc6f57465a9daf328680a997c3`）。未重复旧七项、未打包或发布。后续审查：Mac 的 H.264 超大长边限制为 4096 像素，Windows 是否在成片、界面和 MCP 一致处理。保留 HEVC 原生尺寸；只跑输出专项。

- **12 月 4 日 10:10:57，补齐超大画布导出尺寸。** 同一 5120×720 工程，实际 H.264 成片 4096×576，HEVC 成片保持 5120×720；竖版也限长边，常规尺寸不动。导出窗口、实际编码与 MCP 输出尺寸使用同一规则，不改画布与原素材。MacExportLimit 专项 PASS，夹具 `c269b831f2dd4d3cb561da36223fa11d`。未重复旧七项、未打包发布。下一项：对照 Mac 主轨静态标题图和 HTML 动效卡在开场阶段的渲染语义，补确实不一致的路径，再跑合成像素专项。

- **12 月 4 日 10:34:49，静态图和 HTML 主轨开场修复并通过实片专项。** 只运行 `MacInsertedOpening`。合成 Mac 工程导入、保存重开后，无框静态图和带框 HTML 在首帧均露出设定背景，再参与开场；侧滑和轻 3D 在运动中分别有 417/371 个像素明显不同，落位后一致。原 Mac 清单未改；报告 `Windows/bin/mac-inserted-opening-results.txt`，凭证 `13ce1deda72b498a92a36e0a7c19d440`。本轮未重跑旧七项、未打包。下一批核对主轨插入素材的取景与边框：固定 Mac `FrameScene.swift` 799 行显示无框静态图保留画布留白和位置，仅关闭装饰；带框插入沿用屏幕边框、阴影和标题栏；目前 Windows 无框仍以全画布为容器、带框只走内容裁切，不能算对齐。

- **12 月 4 日 10:47:36，主轨静态图和 HTML 补齐取景与框体。** 无框静态图按源宽高比适配，保留画布留白、缩放和片段位置，不画边框、标题栏、阴影。带框静态图和 HTML 复用录屏的框体渲染；把投影定位在片段自身而不是全局录制锚点。合成 Mac 工程保存重开后，`MacInsertedFraming` 的实际 MP4 证实两类带框素材有边框、标题栏与阴影，对照片段关掉阴影后消失；夹具 `808762f3b3c24fe8a0b0cfeb9fa82878`。同构建的 `MacInsertedOpening` 通过，运动中两预设差异 432/722 像素，落位后均为 0；夹具 `2fa330cb67764370be580dafc4b89d0b`。未重跑旧七项、未打包。下一批：Mac `FrameScene.swift` 1239–1268 指定无框 HTML/视频仅取片段自己的裁剪，并按画布缩放和位置放置；Windows 无框 HTML 仍直接用 `HtmlMotionClip` 覆盖框，先补片段级裁剪与定位，保留独立图层/录屏裁剪的边界。

- **12 月 4 日 11:10:09，无框主轨 HTML 的片段裁剪与定位通过实片。** 导入保留 Mac 源宽高比；渲染仅取该片段裁剪，按裁后比例铺排，保留画布中的位置和缩放。固定 Mac 源规定无框开场替换几何，仅保留渐入透明度，Windows 已照此处理。`MacFlatHtml` 验证了剪掉左侧后的绿区、相邻无裁剪片段保留红绿两半（不继承录屏裁剪），第一帧纯背景、然后原位渐入。报告 `Windows/bin/mac-flat-html-results.txt`，凭证 `3d8025dd7e9d41f293c41be88bbbc7a1`；原 Mac 清单未改，未跑旧七项、未打包。下一批：Mac 主轨视频真实 `usesFrameStyle` 开关可能被随后读入的片段场景样式覆盖；Windows `Cut.UsesCover` 还把 Frame==none 当作开关，导致有独立框体/无标题栏的语义混淆。先区分导入的开关和视觉装饰，再用有无标题栏的同一视频实片验收。

- **12 月 4 日 11:13:50，主轨视频框体开关通过专项。** Mac 的 `usesFrameStyle` 单独保存，不再从是否有标题栏猜测，也不会被片段场景样式覆盖。切换不清空样式；分割、Windows 重开、MCP 读回和叠层往返接口使用同一开关。`MacVideoFrameFlag` 的实际 MP4 验证：无框铺满（边框/标题栏 0/0）；带框无标题栏（1364/0）；MCP 重新开启后恢复原框体与标题栏（1277/1439）。报告 `Windows/bin/mac-video-frame-flag-results.txt`，夹具 `57805a7a24374e0dbec4bb7b88369099`。原 Mac 清单未改，未跑旧七项、未打包。下一批：Windows 无框主轨视频 `CoverRecording` 先裁满画布再缩小，已经丢失超出画布的像素；固定 Mac `FrameScene.swift` 1244–1268 先按源比例计算覆盖矩形、再缩放和平移，可重新露出此前画布外的区域。用带横条的竖视频对比同一片段缩放前后，做好预览和导出的一致验收。

- **12 月 4 日 11:38:44（本机时间），无框主轨视频缩放恢复边缘。** 主视频只保留时间线时钟，预览和导出共同读取完整插入源；先按片段自己的裁剪和比例计算覆盖矩形，再应用缩放/定位。`MacFlatVideo` 中同一竖视频铺满时隐藏上下色边，缩小后两边重新可见，有片段裁剪时才消失；共享预览渲染与实际 MP4 一致。夹具 `7bbee5a245b947c8b6138613be22b738`，同构建的框体直接回归 `MacVideoFrameFlag` 通过（`3765c0fb03514941839149d062ff2bcf`）。素材与源清单哈希不变，未跑旧七项，未打包。下一项核对主轨插入视频的独立伴音和淡入淡出：固定 Mac `TimelineCompositionBuilder.swift` 233–246 同时用 `transferSound.path`/`soundPath` 的优先级与 `fadeIn`/`fadeOut`，Windows 导入只读取 transferSound 的音量，默认用视频本身的音轨。

- **12 月 4 日 11:46:50，主轨视频独立伴音和淡入淡出通过。** Mac `transferSound.path` 优先于 `soundPath`，后者优先于视频内嵌音；Windows 导入、便携保存和重开保留独立伴音，并以主轨片段的源起点、长度和倍速计算输出。分离时选正确伴音，不误用已替换的内嵌音。`MacVideoSound` 离线分析导出 MP4，880 Hz 样本的首/中/末幅值 `0.023/0.064/0.020`，替换段未混入内嵌或备用音，其他段能听到各自来源；夹具 `b212872567dd4356b319606d3d92d269`，报告 `Windows/bin/mac-video-sound-results.txt`。没播放声音、没用设备、没跑旧七项、没打包。下一批：固定 Mac 会跳过缺失或不可读的插入伴音；Windows 目前找不到引用就阻止整个工程导入。对经路径安全校验的缺失或不可读文件做静音降级，且不要意外播放被替换的内嵌音；独立验收。

- **12 月 4 日 12:13:53，主轨视频伴音缺失或不可读时不再卡住工程。** 只将经包内路径校验但不可用的替换伴音降级为静音；不会偷偷切回备用伴音或原声。Windows 保存重开可保留状态，导入提示及 MCP 会标记静音片段；包外引用仍拒绝。`MacMissingVideoSound` 成片证据 `1c88eea5c76a4003a634cb01fee6e854`，同构建正常伴音专项 `MacVideoSound` 通过（`81799e3716a245aaa67483312d3bc656`）。未播放声音、未改原工程、未跑旧七项、未打包。下一项核对相同容错是否覆盖主轨与叠层 HTML 动效的独立伴音：它们仍直接走 `ReadMacMotionAudio`，无文件检查的静音状态。

- **12 月 4 日 12:35:50，HTML 动效伴音容错通过实片验证。** 主轨引用缺失和叠层引用不可读时，画面仍可编辑、重开及导出；不回退播放其他音源。导入提示及 MCP 标记受影响片段。`MacMissingHtmlSound` 对比分层画面和实际 MP4 音轨，两个故障片段留有动画且静音，有效叠层伴音正常；夹具 `cb210c33fa2249b5a59ef240339743e2`。原清单未改，未播声音、未跑旧七项、未打包。下一项：固定 Mac `FrameScene.swift` 1239–1242 在插入素材时不继承录屏的马赛克与焦点，而 Windows 带框主轨视频仍走通用录屏的 `ApplyBlur` 与 `DrawImportedFocus`。用连续跨过录屏和带框插入的视频验证不误叠效果。

- **12 月 4 日 12:40:18（本机时间），录屏效果不再误叠到带框插入视频。** 合成画面的模糊与焦点跨越切点，同一构建三次导出实片对比：录屏段的平均像素差为 `23.61/100.73`，插入段仅 `1.06/1.49`（编码差）。专项 `MacInsertedEffectScope` 通过，夹具 `2e2dffb97cf04c6a8251c266d98e25e5`；不改原清单、没跑旧七项、没打包。下一批：带框插入竖视频现在还会先按录屏比例加黑边，再放进横向框体；对照固定 Mac 插入媒体实际宽高比的布局，在预览和导出保留竖视频比例，用彩色底和竖素材验收，不能用旧录屏裁剪。

- **12 月 4 日 13:10:04，带框竖视频按素材比例显示。** 预览和导出共享主轨源视频读取，按素材宽高比和本片段裁剪套框，不先套录屏比例，画布旁边也不再出现人为黑边。`MacFramedVideoAspect` 实片与预览通过（`5b4c553c2989477a9e71deb39cadaad9`）；同构建的框体开关（`316c8dea17224f68a2af49fade535f55`）和录屏效果隔离（`3058a6090081443cafd42261e53fd6ed`）直接回归通过。原清单未改，未跑旧七项、未打包。下一处：固定 Mac `ScreenCardAppearance.swift` 272 行说明独立的插入素材框体样式只在没有片段场景时应用；无片段场景的无框插入也会用居中、原缩放。对照 Windows 尚未读入静态图和 HTML 独立 `media.screenAppearance`，先补样式及优先级测试。

- **12 月 4 日 13:12:38，静态图和 HTML 的素材框体样式通过。** `media.screenAppearance` 单独保存，不会固定画布背景或裁剪；片段场景优先，素材默认值仍保留，轨道转移结构也保留它。`MacInsertedDecoration` 用同一个 MP4 对比素材青边与片段绿边，四段像素分别 `1115/0`、`986/0`、`0/1597`、`0/1597`，夹具 `a858b542cce144cbb34ce4dae4197cb5`。原 Mac 清单未改，未跑旧七项、未打包。下一项：固定 Mac 的 `FrameScene.swift` 981 行用 `insetOpacity` 作为边框透明度，Windows 尚未读入它；补导入/检查器及 MCP 的边框透明度，并用不同透明度的实际画面验证。

- **12 月 4 日 13:14:55，边框不透明度通过实片。** Mac `insetOpacity` 支持导入、保存、Windows 画布检查器及 MCP 画布/片段读改。Mac 缺省 12.5%，旧 Windows 工程缺省保持原样，录屏样式过渡会平滑混合。`MacBorderOpacity` 导出 MP4 在 0%、12.5%、40%、100% 测得边缘红信号 `0.0 / 15.0 / 77.0 / 217.3`，画面主体亮度保持不变，夹具 `c7d813f9b539415f9c68f0fccf7b8814`；关联的 `MacInsertedDecoration` 同构建通过（`10c644c20a154765a5323fd8816c87de`）。未跑旧七项、未打包。13:12 自动唤醒到达时用户这一轮专项已经在运行，未重复执行。下一项：固定 Mac `ScreenCardAppearance.swift` 272–291 无自定义片段场景时，无框视频/HTML 不继承录屏缩放或偏移；无框静态图还清除留白。Windows 目前没有同样的缺省隔离。只针对 Mac 导入标记并保留显式片段样式，用紧凑合成用例验收。

- **12 月 4 日 13:26:24，无框 Mac 插入素材默认构图通过。** 未设置片段样式的无框视频和 HTML 默认居中、原缩放；无框静态图按原宽高比适配且不继承全局留白。显式片段缩放和位置优先，原生 Windows 工程默认不变。`MacFlatDefaults` 验证保存重开和实际 MP4，四个片段均通过，夹具 `5413fdde2ca149c1a5a79b7a604c702c`；原 Mac 清单未改，未跑旧七项、未打包。下一项：固定 Mac `FrameScene.swift` 1239 将片段场景的裁剪也用于静态图；Windows 静态图 `DrawInsertedCard` 仍只传整张源图。用双色宽高不同的静态图验证只吃它自己的裁剪、适配裁后比例且不误用录屏裁剪。


- **12 月 4 日 13:47（北京时间）｜静态图片段裁剪通过实片验收。** 带框和无框的 Mac 插入图片都按片段自己的裁剪区域渲染，并以裁后比例布局，不继承录屏裁剪。红绿双彩合成样例中，修复前裁右半后仍是 320×160 的双色画面（`cc6699a2563b4a4b8f5d63121ed89988`）；修复后无裁为 320×160 双色，无框右半为 179×179 纯绿，带框左半为 143×143 纯红并保留黄边。保存重开后验收实际 MP4，原清单和 PNG 均未改。`MacInsertedStillCrop`：`9d6561ab25c547f39b9da746903bc7da`；共用绘制路径的 `MacFramedVideoAspect` 同构建回归通过：`70096460e8f3449eb4eb77e35f71eeaa`。修改 `Windows/EditorCore.cs`、`Windows/McpProjectTests.cs`、`Windows/EditorWindows.cs`、`Windows/verify.ps1`。未跑旧全套、未打包发布，真实 Mac 工程及设备验收仍为发布门槛。下一项：带框 HTML 的片段裁剪目前未传入 `ProjectMotion.DrawOne` 的带框绘制分支；按固定 Mac `FrameScene.swift` 对齐实际内容比例和裁剪，带框及无框各对照一段。


- **12 月 4 日 13:59:26（北京时间）｜带框 HTML 片段裁剪通过实片验收。** Mac 导入的主轨带框 HTML 用素材自身比例和片段裁剪，不再继承录屏裁剪；原生 Windows 素材和无框分支未改。修复前未裁带框的 2:1 双彩样例被画成 128×143（`8e7865bfe8414965b23e4de942a5ebd4`）；保存重开后实际 MP4 对照：未裁带框 288×143 双彩，裁右半带框 144×143 纯绿并保留黄边，无框同裁剪为 320×180 近满幅纯绿，无黄边。`MacFramedHtmlCrop` 证据 `5c071012dbec46c0848b0f421df4d4b3`，原清单与 HTML 字节不变。修改 `Windows/ProjectMotion.cs`、`Windows/McpProjectTests.cs`、`Windows/EditorWindows.cs`、`Windows/verify.ps1`。未跑旧全套、未打包发布。下一项：响应式主轨 HTML 的网页视口仍取全画布比例，固定 Mac `HTMLMotion.swift::insertedPixelSize` 取最终画面矩形，核对带框与无框 WebView2 视口，用 CSS 媒体查询做实际像素对照。


- **12 月 4 日 14:14:29（北京时间）｜主轨响应式 HTML 按片段尺寸排版通过。** Mac 导入的带框 HTML 用实际内容矩形，无框用未裁掉画布外部分的完整覆盖矩形；沿用 4096 像素输出长边限制，原生 Windows 素材和覆盖层不变。横版预览正确、裁成竖版前错误地沿用横版 CSS（`2d4cd3512ea84582a8e03e7bba8a05fd`）；修复后同一网页在带框横版、带框裁后竖版、无框裁后竖版依次为红、绿、绿，预览和实际 MP4 一致。`MacHtmlViewport`：`4e93a5ec3b3842a89b32aaef418a2bba`；同版 `MacFramedHtmlCrop` 回归：`fabc3f71ce374c2f80a1a85fd6202c9b`；合成样例保存重开，原清单与 HTML 字节不变。修改 `Windows/EditorCore.cs`、`Windows/ProjectMotion.cs`、`Windows/McpProjectTests.cs`、`Windows/EditorWindows.cs`、`Windows/verify.ps1`，未跑旧全套、未打包发布。下一项回到 MCP 项目编辑：固定 Mac `AgentTimelineAccess.swift` 通过 `timeline.inspect/update` 读写 `sceneStyle.canvas`，Windows 的 `SceneStyleValue/PatchSceneCanvas` 尚未暴露导入素材自己的 `crop`。核对 Mac 主轨片段语义后补读写，保留现有录屏裁剪/无样式插入默认构图，测试失败写入原子性和有效更新的重开成片。


- **12 月 4 日 14:47:16（北京时间）｜Windows MCP 素材裁剪读写通过。** `timeline_inspect` 读取已设置的 `sceneStyle.canvas.crop`，`timeline_update` 支持按坐标字段增量更新；越界批次不改变工程、版本或撤销栈。首次裁剪无框插入图片不会把它变成带框，也不会继承录屏裁剪、偏移或缩放。最小离线样例从 MCP 更新和读回，到保存重开和实际 MP4：裁右半片段全绿，另一片段仍红绿双色；原 PNG 和 Mac 清单不变。`MacMcpInsertCrop` `8049c3dace6c4b5e93076f8c26090c00`；同版 `MacInsertedStillCrop` `1491119a6a434ca3be45854ff70b64f8`。修改 `Windows/EditorMcpTimeline.cs`、`Windows/McpProjectTests.cs`、`Windows/EditorWindows.cs`、`Windows/verify.ps1`，另补 MCP README。14:42 自动唤醒合并进本轮，未重复执行。未跑旧全套、未打包发布。下一项：固定 Mac `timeline.inspect/update` 暴露插入媒体 `sourceAspectRatio`，Windows 当前能导入 HTML 比例或探测视频比例，但项目编辑 API 不读写此项；先对齐 HTML/视频并验证有效更新、非法值拒绝和重开成片。


- **12 月 4 日 14:54:16（北京时间）｜MCP 宽高比读写通过。** `timeline_inspect` 能读出主轨视频和 Mac 导入 HTML 的 `value.media.sourceAspectRatio`；`timeline_update` 可设置正数或用 `null` 恢复默认。非法值整批拒绝，保留工程、版本、撤销历史。保存重开后，HTML 的竖版媒体查询生效，邻片仍为横版；视频 1:1 与恢复原 16:9 在实际 MP4 中同高、宽 148/264 像素。`MacMcpMediaAspect`：`d01f5825494d46b689b1dbf1361af14d`，原 Mac 清单未改。改动 `Windows/EditorMcpTimeline.cs`、`Windows/McpProjectTests.cs`、`Windows/EditorWindows.cs`、`Windows/verify.ps1`，补充 README，未跑旧全套或打包发布。下一处是固定 Mac `media.screenAppearance` 的 MCP 读写，目前只导入渲染、尚未暴露在 Windows 的 MCP 媒体编辑中。按用户要求以后进度附下次自动接续时间，已更新任务说明，频率不变。


- **12 月 4 日 15:09:33（Windows 本机北京时间）｜MCP 素材独立边框样式通过。** `timeline_inspect/update` 支持主轨图片、HTML 与视频的 `media.screenAppearance`，可部分更新或 `null` 清除，不修改片段或全局样式；同批非法值原子拒绝。保存重开后 MP4 三段依次显示素材改后的红边、仍优先的片段绿边、清除媒体样式后恢复的全局黄边，像素计数 `1260/0/0, 0/1755/0, 0/0/1120`。`MacMcpMediaDecoration`：`8c6b3f2a252a4174af9692e0e18d0124`，原 Mac 清单不变。改动 `Windows/EditorMcpTimeline.cs`、`Windows/McpProjectTests.cs`、`Windows/EditorWindows.cs`、`Windows/verify.ps1`，补 README；未跑旧全套或打包发布。下一处：核对固定 Mac 视频移轨行为；Windows `TransferredSceneStyle` 保存了边框和裁剪，却漏掉 `InsertedVideoAspect`。用手动/MCP 共用移轨路径验证转为叠加、保存重开再移回主轨后仍保留素材资料和实际宽高比。


- **12 月 4 日 15:46:19（北京时间）｜视频移轨往返保留素材宽高比。** 主轨移为叠加、保存重开、移回主轨再保存重开，仍保留原片段 ID、源文件、开始时间、宽高比 1.25、裁剪和边框。修复前往返后宽高比为空（`c7eade6a47cd42bd8a4023099e6acfaf`）；修复后真实 MP4 裁后内容 `89×144`，符合 1.25 裁半后的 0.625。`MacVideoTransferAspect`：`2e60b4c2c1864678847f0576d04ace03`。叠加轨原有位置不变；原 Mac 清单与源视频字节一致。改动 `Windows/EditorCore.cs`、`Windows/McpProjectTests.cs`、`Windows/EditorWindows.cs`、`Windows/verify.ps1`，未跑旧全套或打包发布。下一项：主轨响应式 HTML 在画布预览和导出走片段视口，但 MCP 的 `PreviewMotion` 给现存片段取样时仍走全画布尺寸；核对固定 Mac 对现存实例的预览入口和取样时间定义，再补尺寸一致和真实 PNG 验证，较旧的模板预览行为保持不变。


- **12 月 4 日 16:18:25（北京时间）：HTML 片段 PNG 专项通过。** `html_preview(path)` 保留 Mac 式源码画布；新增 `html_preview(id)` 按具体主轨 HTML 内容比例取样。`MacMcpHtmlViewport` `ae36f9c5417c46238eeb70cec617dff2` 将同源的有框横向、有框裁后竖向及平铺竖向片段与编辑画布、真实 MP4 逐一对照，三者同为红/绿/绿；原文件不变。下一项：`project_summary` 中 HTML 路径和 `userEdits.movedBy` 兼容。


- **12 月 4 日 16:47:26（北京时间）：MCP 动效摘要与位移通过。** 摘要 `path` 可复用，模板字段独立，`movedBy` 和旧坐标同在。`MacMotionSummary` `2aba4965fbca42338a05f8641162c217` 重开后同源帧交替 PNG 左边缘 106/25/106，原素材不变。下一项是同源片段未恢复的文字/样式覆盖。


- **12 月 4 日 17:09:43（北京时间）：同源 HTML 外观隔离通过。** `MotionEditIsolation` `38a553bc6bc74c3e919d38985d7eecf9` 证明交替帧的文字标记、可见性、字体和图片各归各的；`MacMotionSummary` `affdaab8abcc4ad5a1ed0b72a5a21790` 位移仍正确。下一次按固定 Mac 验证元素缩放、旋转和透明度。


- **12 月 4 日 17:44:35（北京时间）：HTML 元素缩放、旋转、透明度专项通过。** `MacMotionTransform` `85f79c0b1911445597d823f32d29bba8` 已核对工程重开后的画布和实际 MP4，原 CSS 和原文件保持不变。下一轮补无命名元素的 `path:` 键。


- **12 月 4 日 18:16:06（北京时间）：无名称的 HTML 图形可用 Mac 路径定位。** `MacMotionElementPath` `b23c1000ed804751b1eb739c79930ae4` 通过保存重开后的原/改交替画面验证；非法路径和已命名的相邻元素不受影响。下一项补元素绘制样式。


- **12 月 4 日 18:29:36（北京时间）：元素颜色、填充、描边和圆角对照通过。** `MacMotionPaint` `c1ace7544ff94aec8f963df0c876e1be` 已验证重开后的预览和实际 MP4，未编辑的同源片段保留原外观。下一轮补普通 HTML 元素的背景图片替换。


- **12 月 4 日 18:32:00（北京时间）：普通元素的背景图片替换通过。** `MacMotionBackgroundImage` `cfcbda5805974375bc3baf3a0e308641` 验证 Mac PNG 既能替换普通元素背景也能替换 IMG，重开后预览与 MP4 一致且同源片段互不影响。下一处为当前帧可选元素与边界测量。


- **12 月 4 日 18:34:04（北京时间）：当前 HTML 帧的底层元素测量通过。** `MotionElementMeasure` `f903320bca494a91ad3dbf9252bf56e3` 横竖两个视口的矩形与实际 PNG 一致。下一项把测量接到只读项目工具和画布选择，尚未完成可视化编辑。


- **12 月 4 日 18:44:39（北京时间）：`html_elements` 只读查询通过。** `MacMcpHtmlElements` `06bc6060f28247eba3790e050c7365b9` 通过 MCP 路由核对了裁剪的 CSS 视口和 PNG 像素；工程修订不变。下一轮接 Windows 画布的原生选中框。


- 12 月 4 日 19:21:38（北京时间），独立 HTML 图层可选元素并显示 WPF 预览选中框。`MotionElementCanvas` `c29e8bd9ada44d88835babff3275835f` 已比对实际预览 (341,198,77,59)，验证过期结果丢弃且无工程改动。只读，不含主轨 HTML 选中或拖动。下一轮接主轨平铺/带边框内容矩形。


- 12 月 4 日 19:40（北京时间），主轨 HTML 平铺、带框与透视画布选中通过，`MainMotionElementCanvas` `ea1b068f22a144d1a9dfee26b32fd690` 比对实际预览；独立图层回归 `e2461d2106fd48a6a9b6e9261a721f46` 通过。下一轮独立图层拖动和单次撤销；整体对齐未完成。


- 12 月 4 日 19:43（北京时间），独立 HTML 图层元素可拖动，取消不改工程；`MotionElementDrag` `b4df9ade75bd4487b3a87eee8c791bd5` 验证定位后的实际预览、单次撤销、重做和保存重开。主轨拖动仍未实现，下一轮做裁剪与透视下的坐标换算。


- 12 月 4 日 19:48（北京时间），主轨 HTML 三种布局拖动通过 `MainMotionElementDrag` `5d82bfd7769b435bb6235cc9da873cab`，取消、单次撤销、重做、保存重开通过；独立图层回归 `b4892a90365e4bac851352e6fd400f72`。下一轮方向键、隐藏及快捷键作用域。


- 12 月 4 日 19:55（北京时间），HTML 元素焦点内方向键 1/10 CSS 像素微调、Delete 隐藏、Esc 清选通过 `MotionElementKeys` `70ef01da490c4847b63aad9a2f42f28e`；独立图层拖动回归 `c51c443f53694b959a95e5a4aca6c750`。下一轮直接点画布选元素，重叠选最小。


- 12 月 4 日 20:18（北京时间），当前已测量 HTML 帧可直接点选；`MotionElementPick` `35059ce89ded43618ef3f14e0200c268` 独立/透视主轨通过，重叠优先更小、空白放行、无工程改动。下一轮 Shift 加选与多元素编辑。


- 12 月 4 日 20:47（北京时间），Shift 多选、组拖动/隐藏和单次撤销通过 `MotionElementMulti` `3baac132e0b444e0bc2e9ab5e4cac078`（独立与透视主轨），键盘回归 `2d008f4f8c2f4d0da1cd24130d54116d`。下一轮主轨空白拉框选择。


- 12 月 4 日 20:50（北京时间），HTML 主轨空白拖框通过 `MotionElementMarquee` `da67e8983d654012914ca084a392aab4`，验证带框、透视、取消与独立图层空白放行。下一轮元素样式检查器，先补文本内容和字色。

- 12 月 4 日 22:07（北京时间），HTML 元素检查器的文本与字色通过 `MotionElementText`（`5bb45c861cf24f0d8a6c8e01d45a9bc0`）。独立图层与透视主轨均验证浏览器重测文字、真实预览字色、一次撤销和保存重开。下一轮字体与字号。

- 12 月 4 日 22:15，HTML 单选文字的字体、粗体与 25%–300% 元素缩放通过 MotionElementText（d8b6eb258dcd438f9547133d23e82755）。独立与透视主轨均验证 DOM 样式、实际预览、一次撤销和保存重开。

- 12 月 4 日 22:17，HTML 非文字元素大小、填充和描边通过 MotionElementShape（9a46250b726b4832ae81c5cab6bf4921），独立和透视主轨均覆盖实际预览、一次撤销和保存重开。关联 MotionElementText 回归通过（9efcfd08de65410980e1ad94b920cfc8）。

- 12 月 4 日 22:20，HTML 旋转、不透明度和圆角通过 MotionElementShape（7ed283f96c5548b78049c7823c53e4f4），独立和透视主轨均验证实际渲染、撤销与重开。22:21 MotionElementText 回归通过（9bc5910b67ce4d1a9d7f04c6eaa02eea）。

- 12 月 4 日 22:25，HTML 画布双击快捷文字编辑通过 MotionElementQuickText（79ef16afc9f2468e9730f9b7dbb18b7f），独立与透视主轨覆盖预览、取消、撤销和重开。点选回归通过（69d908cd8ffb488ca4afa048d912fbf3）。

- 12 月 4 日 22:29，HTML 多选同设大小通过 MotionElementMulti（109f70fb3f244f9180bce4ace240e9ac）。独立与透视主轨覆盖浏览器边界 120%、撤销、保存重开及批量拖动/隐藏回归。后续为拖动居中吸附。

- 12 月 4 日 22:31，HTML 单选及多选拖动中心吸附和辅助线已接入。MotionElementMulti（f07a44f4aa4344738c026a3a2721d9d8）独立与透视主轨验证双轴吸附、释放、取消及持久化；MainMotionElementDrag（2dbdb330194b402084171ff83ecbec8c）平铺、带框和透视回归通过。

- 12 月 4 日 22:34，HTML 隐藏元素显示、还原所选与全部还原通过 MotionElementMulti（8a4e554acc9946668873d9effac03564）；MotionElementKeys（67edeac8549f43a991167be32fc504f0）回归通过。

- 12 月 4 日 22:39，HTML 元素图片替换通过 MotionElementImage（4062b06c409241cca6c31713d3fc52f6），独立 IMG 与透视主轨 CSS 图覆盖真实预览、一次撤销和保存重开；MacMotionBackgroundImage（f64c85af2d5f426594aa75d56238e139）预览与 MP4 回归通过。

- 12 月 4 日 22:43，HTML 页面背景颜色与图片通过 MotionElementBackground（db59b988a1814d4eb1fb58b68a56b8aa），独立与透视主轨验证实际预览、逐次撤销和保存重开。MotionElementMarquee（298dd49b764d4e27b3170a80888c3d1d）回归通过。

- 12 月 4 日 22:58，HTML 页面背景 MP4 专项通过 MotionElementBackground（26fd515d91644a8dbbed8d68f829c5a1），独立图层及透视主轨均验证替换图写入成片且同源未编辑片段保留原图。

- 12 月 4 日 23:05，粘贴贴图属性对齐 Mac：保留目标图片、身份和时间。McpProject（9a785c006e754529a094aa196a45e6d8）回归通过。

- 12 月 4 日 23:07，独立音频和 HTML 图层属性粘贴通过 TimelineAttributes（790d1e357cf2444197b53d8d1a107cf3）。覆盖同类粘贴、跨类拒绝、目标素材和时序保留、一次撤销与保存重开。

- 12 月 4 日 23:10，独立音频与 HTML 整片复制粘贴通过 TimelineAttributes（3cf117a84611427590b027d774a821aa），验证 HTML 伴音独立及同步、一次撤销、保存重开与属性粘贴回归。

- 12 月 4 日 23:12，HTML 跨项目图片迁移通过 TimelineAttributes（1347bd935f954c0c8b0f0bd8f09d3300）；图片替换预览回归 MotionElementImage（d124139270464950a621e4ccb188c795）通过。

- 12 月 4 日 23:15，同项目主轨多选复制粘贴通过 TimelineAttributes（6cbcd4dd53ff4f55b486a4daf8bea8b2）。不连续选段连续插入、原始区间与倍速、字幕后移、重开与一次撤销通过。

- 12 月 4 日 23:16，双语字幕复制粘贴通过 TimelineAttributes（10b5c6a8acb242218c067839220c290e），验证冲突拒绝、边缘吸附、原文译文与时长、重开和撤销。

- 12 月 4 日 23:19，叠加视频及分离伴音整片复制通过 TimelineAttributes（6ad3b597492d43a9aaa3be953496ed7d）。验证独立关联、相对时序、保存重开和一次撤销。

- 12 月 4 日 23:21，主轨与双语字幕混合复制通过 TimelineAttributes（8197cbca5d204af085b8db1117158ba3）。验证保留相对位置、字幕冲突整组拒绝、重开与一次撤销。

- 12 月 4 日 23:23，主轨、独立音频、HTML 与叠加视频混合复制通过 TimelineAttributes（fcc7d4d835fa4d1c86cb1796313b44d5），保留共同偏移、保存重开及一次撤销。

- 12 月 4 日 23:25，主轨与手动缩放、屏幕 3D、摄像头运镜、贴图和模糊混合复制通过 TimelineAttributes（9ea90b62e92c44359085ede5da73dc1d）。验证排他效果冲突时整组拒绝、成对运镜使用新的关联 ID、保存重开和一次撤销。

- 12 月 7 日 14:09，非主轨发起混选和纯效果组粘贴通过 TimelineAttributes（aee5819620b6438dbe48d3cf3d10e82d）。验证反向加选主轨、纯效果相对位置、主轨保持不变、保存重开和一次撤销。

- 12 月 7 日 14:12，纯效果组跨项目粘贴通过 TimelineAttributes（d05cb8cb512c49a7a7d05db8b7900557）。HTML 图片迁入目标项目，贴图保留相对时序，重开与一次撤销通过。含主轨的组继续限定在源项目。

- 12 月 7 日 22:37，时间线右键菜单命令定向回归通过 TimelineAttributes（af765a66c82f4259994639cd4807c18e）。验证未选字幕复制、以菜单位置粘贴和一次撤销。真实鼠标弹出待验证。

- 12 月 7 日 22:40，主轨与字幕混合粘贴 MP4 验收通过 TimelineAttributes（006888f044d44b14a0c16aa4e6ca9f86）。验证重新打开后导出时长与新增字幕像素。

- 12 月 7 日，桌面鼠标右键主轨复制、空白轨道粘贴及单次撤销通过。总长 1.90 → 2.15 → 1.90 秒，另验证靠近切点的不合法插入未改时长。

- 12 月 7 日 22:44，跨项目粘贴 HTML 和贴图保存重开后的 MP4 分项对照通过 TimelineAttributes（b27231a46abc4e1f8c9c72e4259841aa）。

- 12 月 7 日 22:52，叠加视频与独立音频的混合粘贴成片通过 TimelineAttributes（e0a7bce41dcc47c886fe1f24305ffa7f）。修复多段拼接取整导致的 FFmpeg 管道中断，ExportCorrectness 回归通过（a2e6a7f6f81449c69de05a9b854bd4d5）。

- 12 月 7 日 22:56，混合粘贴的手动缩放、屏幕 3D 和摄像头运镜保存重开并导出分项对照通过 TimelineAttributes（3e1b95885fb140508b8dc85ce102a785）。

- 12 月 7 日 22:59，时间线剪贴板的三项中英文菜单与固定 Mac v0.2.1 对齐，WPF 定向验收通过 TimelineAttributes（f16a58eedec346e882cb1d878407a09f）。

- Mac 对照命令新增 windows-timeline.json 并校验保存重开前后的轨道时序与关联。合成工程验证通过，真实 Mac 工程仍待取得。

- 12 月 7 日 23:02，跨平台时间线对照新增录制音量、静音和片段覆盖。MacProjectAudio 合成多声源重开与实际 MP4 通过（7969a1a419c54784af92a08bf205c59c）。

- 12 月 7 日 23:06，独立 HTML 在播放头分割通过 TimelineAttributes（92b1dcc5df4041cfa57b062d3b514490），覆盖变速伴音连续、边界拒绝、重开及撤销。

- 12 月 7 日 23:09，叠加视频播放头分割通过 TimelineAttributes（81c6e1e912054be187e8c07e791f9430），覆盖变速源偏移、独立伴音、端点、保存重开和撤销。

- 12 月 7 日 23:12，分割后的两段叠加视频一起粘贴只复制一份共享伴音，目标组独立且一次撤销通过 TimelineAttributes（5c4ae5a68df94ca08a88af1bd209a5d0）。

- 12 月 7 日 23:17，主轨内部录屏剪切缝的合并与还原通过 TimelineAttributes（c5def9dce0e24b469d605a53d3117d29），验证字幕时序、倍速检查和逐次撤销。

- 12 月 7 日 23:21，录屏首尾还原通过 TimelineAttributes（fbd372a228d8476482e7be461766f462），覆盖裁切、字幕位置和独立撤销。

- 12 月 7 日 23:24，主轨 HTML 剪切缝合并通过 TimelineAttributes（7296a2c3fe0e40d68bd8049058b296b3），覆盖变速、样式差异拒绝、伴音及撤销。

- 剪切缝桌面控件通过 Windows UI Automation：合并和还原按钮执行了预期操作，合成项目还原 0.20 秒后总长为 1.80 秒。实际鼠标点击待验收。

- 12 月 7 日 23:30，主轨 HTML 合并前后的 MP4 解码帧、伴音及长度对照通过 TimelineAttributes（1e05ef597839485aa412aacc389b5d71）。

- 12 月 7 日 23:37，缩放轨空白创建已接入，逆向范围拟合和节目边缘约束验证通过 TimelineAttributes（3e53166c63ef4213834afb77b351e994）。

- 12 月 7 日 23:42，屏幕 3D 轨空白拖动创建的反向范围、回落拟合和最短空隙规则通过 TimelineAttributes（a34701f5f0ba4876a785ee0786bf526c）。

- 12 月 7 日 23:47，摄像头运镜轨空白创建的范围、目标布局及一次撤销通过 TimelineAttributes（1d3318afbcb24c8e88a8b8c82dad0020）。

- 12 月 7 日 23:51，三类新运镜的提交、保存重开与逐次撤销通过 TimelineAttributes（0947a7a2d4054727a9bb3ec428e6815a）。鼠标拖动仍待桌面焦点可用。

- 12 月 7 日 23:56，摄像头同步点添加、源时间映射、插值、重复保护、保存重开与撤销通过 TimelineAttributes（022bfb38b61d4168ad562213cd5ef2ed）。

- 12 月 8 日 00:01，摄像头同步点右键微调与删除通过 TimelineAttributes（112df2d6912f4f51995bd32e993204b7），覆盖保存重开及逐次撤销。

- 12 月 8 日 10:19，摄像头同步点提前 40 毫秒后的 MP4 源帧变化通过 TimelineAttributes（7b46606747e54633945608e40627f0f6）。

- 12 月 8 日 14:47，摄像头同步点拖动提交的源时间换算、偏移、冲突保护及撤销通过 TimelineAttributes（041ffe172c564fc99cc11fcbe14874c3）。

- 12 月 8 日 14:51，摄像头同步点自动试听已接入，试听时间窗与同步编辑通过 TimelineAttributes（478c22fbfa0645708c1346cdfb428c15）。桌面试听待验证。

- 12 月 8 日 14:54，摄像头试听实际预览解码、自动回位与手动暂停通过 TimelineAttributes（13e86f02930a48f0888b95885da85b3a）。

- Windows 快捷键速查补齐 Mac Command+/ 的对应入口 Ctrl+/，新编辑器按键映射验证通过。

- 12 月 8 日 14:56，Ctrl+Alt+I 接入录制素材库导入，卡片插入与撤销通过 RecordingCard（20c5be05817243e690b611f505845334）。Mac 项目批量导入选项待对齐。

- 固定 Mac v0.2.1 的录制导入面板仅导入素材源。Windows 默认选择器包含 Mac project.json，合成编辑工程的导入和撤销通过 RecordingCard（db3f99aa3eb841bf970eb75d1ce21340）。修正此前对面板支持完整时间线导入的判断。

- 当前 Windows 编辑器与 MCP 从源码隔离构建通过；MCP 协议初始化和 47 个工具的清单通过，基础五个编辑工具均存在。

- 12 月 8 日 15:02，html_preview 默认使用 Mac 的 0.3、1、2 秒。实际渲染通过 MacMcpHtmlElements（b01e4f745a9e436dbe2896606723622d），独立 MCP 构建的工具声明确认 times 可选。

- 12 月 8 日 15:09，subtitles_set_from_words 默认使用当前分析，保留错 ID 与旧分析保护。TimelineAttributes 通过（f8f7220d63504d088383af2d69d8fb4b）。

- html_create.speechAnchor 的字段与必填项对齐固定 Mac；隔离构建和 tools/list 声明验证通过。字幕 analysisId 仍可省略。

- 12 月 8 日 15:15，停顿剪辑接受固定 Mac 的 0 起数字索引，保留 Windows 字符串 ID。TimelineAttributes 通过（8fa67d149afa41f9aedb8ad7464d3bbc）。

- 12 月 8 日 15:19，显式支持 Mac 从 0 开始的词号，并保留 Windows 从 1 开始的默认行为。TimelineAttributes 通过（7861380c28974b909446283a43cb8783）。

- 12 月 8 日 15:22，零基词号的按词剪辑及 HTML 锚点通过 TimelineAttributes（82e0bbf9e37f46dd8a3179c995c0edf8）。

- 12 月 8 日 15:26，停顿剪辑保留全部时无改动、重复停顿原子拒绝通过 TimelineAttributes（7bb35426b9c74364983a5f2b03e81386）。

- 12 月 8 日 15:30，音频导出省略路径时生成可解码 M4A，重名不覆盖，通过 TimelineAttributes（13132ddb263d45efbc843c6093481f30）。

- 12 月 8 日 15:34，字幕直接测量当前语音、静音边缘收紧与撤销通过 TimelineAttributes（5a00bde78e8c46669644f8e41ea1dd31）。

- 12 月 8 日 15:38，字幕对齐按静音分组缩小有声字幕边缘并保留相邻全静音字幕，TimelineAttributes 通过（2eda05f39023443587c2734633e3dfdd）。

- 12 月 8 日 15:42，按词字幕使用测量边界且保留显式时点，TimelineAttributes 通过（18947cd1584648919ef98724a51a1931）。

- 12 月 8 日 15:45，单字字幕前音节分离通过合成对照 TimelineAttributes（f0337c7b60ff48128e73ab93adc3f416）。

- 12 月 8 日 15:49，扩展区汉字可保留在转写并触发单字字幕收边，TimelineAttributes 通过（974973368fe34d32895e71c0c4957df2）。

- 2026-12-08 22:56:34，隔离构建运行 `--mcp-project-test`，退出码 0，报告 PASS。运行 ID `8f1912d9f5474876808358a3803d42b3`。覆盖 MCP 协议、编辑、修订、撤销、保存重开和导出。报告位于 `Windows/bin/parity-local-build/bin/mcp-project-results.txt`。前一轮在 `html_create` 收到编辑器忙，复跑通过。Mac 全功能验收仍待完成。

- 公开 HTTPS 下载验收预检：系统 DNS 将固定图片和音效主机分别解析为 198.18.1.21 和 198.18.2.7。两者落在下载器拒绝的 198.18/15 范围内，已有联网测试曾因此拒绝图片。公开下载成功及音效许可与缓存复用的实网验证仍需可解析到公网地址的网络。

- 固定 Mac MCP 参数对照：timeline_add_video 在 Mac 的工具定义中声明 maskShape 枚举、maskCornerRadius 0–0.5、cameraMode 两个值，并说明省略 cameraMode 时采用最近的手动选择。Windows 的 McpParityTools.cs 只声明基础类型，ProjectVideo.cs 的 AddTimelineVideo 从当前项目最后一个非摄像头片段取值，初值为 pictureInPicture。两种默认来源在删除片段或切换项目时可能产生不同结果。待核实 Mac 手动选择的保存范围后，用切换项目和删除片段分别验证；继续兼容 Windows 的显式 hidden 和 role 参数。

- 固定 Mac cac5ae55 源码确认：AppPreferences.swift 的 newVideoCameraMode/rememberVideoCameraAbove 使用应用级 UserDefaults 键 editor.video.last-camera-above，初值为 true。EditorPostProductionInspectors.swift 的 setVideoCameraAbove 在手动叠放修改成功后写入，addVideoClip 在显式配置前读取。该偏好跨项目、删除片段和重启保留，显式 MCP 参数只覆盖当前片段。Windows BuildVideoLayerInspector 目前只有混合图层顺序，没有录制摄像头与 B-roll 的相对位置控件。实现批次应补该手动控件和独立偏好，让手动放置与 MCP 缺省值共用；验收覆盖手动调整后切换项目、删除片段、重启及显式覆盖。

- B-roll 叠放偏好已实现。ProjectVideo.cs 的 NewVideoCameraMode/AddTimelineVideo 从当前用户注册表读取默认叠放，显式 cameraMode 仍覆盖本次片段。EditorMcpMedia.cs 的 BuildVideoLayerInspector 提供手动叠放动作，成功编辑后记忆偏好，素材库新放置的 B-roll 同样读取该偏好。隔离编译和 --effects-test 退出 0，覆盖既有摄像头与叠层渲染和项目导出。初次编译因旧 C# 编译器不支持空条件运算符失败，改用显式判空后通过。实际检查器点击、切换项目、删除片段和重启的偏好测试待补。本次编译后的二进制需使用本次报告核对，旧 MCP PASS 对应旧指纹。

- B-roll 专项加入 EffectsInterfaceTests.cs 的 VerifyEffectsInterface，驱动检查器按钮并验证初始值、片段变化、一次撤销保留偏好，以及加载另一工程后继续读取偏好。使用独立临时注册表键。第一次运行在测试工程未保存确认处等待，修正测试切换流程后，隔离构建 --effects-test 生成新 PASS，退出码 0，报告 Windows/bin/parity-local-build/bin/effects-results.txt。仍需对显式 MCP 覆盖及重启追加行为证据。

- B-roll 定向验收扩展：VerifyEffectsInterface 启动 DogSC.Mcp.exe，经 stdio 和真实命名管道调用 timeline_add_video。显式 hidden 只应用本次新增片段，删除该片段后省略 cameraMode 仍沿用手动选择的 videoInFront。隔离构建 --effects-test 新报告 PASS、退出码 0。仅在同一编辑器进程内完成，跨进程重启仍待验证。

- VideoTrackTransfer：对照 Mac VisualTrackTransfer.moveToOverlay，Windows 新建主轨视频或导入未保存叠层状态的 Mac 视频，首次移到叠层采用应用偏好。已存在叠层状态时保留保存的顺序，新增标记随工程保存，已保存的旧 Windows 工程沿用已有状态。修改 ProjectVideo.cs、EditorApp.cs、EditorMcpTimeline.cs、McpProjectTests.cs。隔离编译首次暴露静态调用问题，经传入偏好修正；--mac-video-transfer-aspect-test 退出 0，运行 efc13f21fd5749c5b451d27d8f52619c，断言首次应用偏好和往返保留顺序，验证实际裁剪 MP4 89×144。跨进程偏好验收仍待完成。

- B-roll 偏好跨进程读取通过。独立 Windows PowerShell 写入临时 HKCU 测试键，另一进程加载实际 DogSC.Windows.exe 并调用 Studio.NewVideoCameraMode，返回 videoInFront，退出 0。测试键已清理，执行文件 SHA-256 F441A11ACAD007DC008E095CE9052B0F0C0D5BE2230AC26AC4591E79A77BA211。该证据覆盖跨进程持久化与编译产物读取，完整应用重启后的界面流程仍未实测。

- B-roll MCP 参数声明已补齐：McpParityTools.cs 的 timeline_add_video 声明圆角比例 0–0.5、摄像头叠放枚举和角色枚举，说明普通叠层与独立摄像头的遮罩差异，以及省略 cameraMode 时沿用手动偏好。Windows 的 hidden 和 camera 扩展仍公开。隔离构建通过，从实际 DogSC.Mcp.exe 通过 stdio 执行 initialize 和 tools/list，校验枚举和边界通过。

- 音频 MCP 参数对齐：McpParityTools.cs 的 timeline_add_audio 公开 Mac 的 music/effect 枚举、音量 0–1、以秒计的淡入淡出和相同路径/起点/类别重试复用语义，并公开 Windows 已有的播放速度 0.5–2。ProjectAudio.cs 的 AddTimelineAudio 已执行相同限制和复用。隔离编译后通过 DogSC.Mcp.exe 的 initialize、tools/list 检查枚举和边界，未重复执行既有音频渲染测试。

- HTML MCP 声明已补创建输入互斥、主轨/叠层枚举、0.05–300 秒边界和更新目标说明。隔离构建通过，实际 DogSC.Mcp.exe 的 tools/list 校验通过。发现行为缺口：固定 Mac 文档允许素材 ID，Windows ProjectMotion.FindMotion 仅按时间线片段 ID 或匹配来源路径返回第一个片段；UpdateMotion 只更新该片段。下一批核对 Mac 对共享素材的更新范围及撤销，再补素材 ID 和共享实例行为。

- 固定 Mac HTMLMotionEditing.update 已核对：接受叠层片段 ID、主轨片段 ID、项目动画素材 ID 或当前来源路径；按规范化来源 URL 更新当前项目全部引用；内容相同且已经项目化时返回 unchanged；同时保留自定义音效和摄像头留位，只替换仍跟随原始定义的值。copy:true 创建独立路径。Windows SaveMotionSource 用内容摘要命名，独立副本也可能同路径，不能按当前摘要路径直接批量修改。实现需先建立持久素材身份并在 split/复制/导入时按来源语义传播，再在一个 CommitParity 内更新共享引用及素材条目；验收覆盖独立副本、单次撤销、不变提交和自定义音效。

- HTML 来源身份第一批：ProjectMotion.cs 为 MCP 新建动效分配持久 AssetId，将 ID 纳入项目内 HTML 文件名；FindMotion 支持素材 ID、主轨 ID 和片段 ID。EditorMcpTimeline.cs 公开 assetId。拆分继续共享原 ID，独立新建可区分同字节内容，旧项目无 ID 时保留原路径行为。扩展 McpProjectTests.cs 的拆分与重开断言。隔离构建及 --timeline-attributes-test 退出 0，运行 ae05c665529241e1bc63e0c227c0ad53。共享实例批量更新、Mac 导入来源归组及素材库登记仍待实现。

- 共享 HTML 批量更新：ProjectMotion.UpdateMotion 针对同 AssetId 和同来源版本的全部片段一次提交，保留各实例参数及元素编辑，相同内容返回 unchanged，不创建撤销记录。新增 CustomSoundtrack 标记录入 MCP 创建时的显式音效。EffectsInterfaceTests 经真实命名管道执行 html_update，验证两个共享实例和独立素材、相同内容无撤销增量及一次撤销还原。隔离构建 --effects-test 新报告 PASS，退出 0。旧版自定义音效未回填，Mac 导入素材归组、素材库登记及音效/留位专项仍待验收。

- Mac 导入的主轨与叠层 HTML 现按规范化原路径生成并保存素材 ID，内容相同而来源不同的文件有独立身份。修改 EditorApp.cs 的 MacMotionAssetId、ReadMacMainMotion、ReadMacMotions，及 McpProjectTests.cs 的共享路径断言。隔离构建和 --mac-mcp-html-viewport-test 退出 0，验证主轨/叠层共享 ID、MCP 路径与片段 ID 预览及实际 MP4。素材库登记、真实 Mac 工程以及导入自定义音效分类仍待验证。

- HTML 素材库登记：ProjectMotion.cs 的 RegisterMotionAsset 在创建与共享修订的同一事务中登记或更新项目动画条目；MotionAssetPath 供时间线与查找使用，保存重开后读取项目便携路径。EffectsInterfaceTests 通过真实 MCP 修订两个实例，断言同一 ID 只生成一个素材条目并在项目重开后读取新版 HTML。隔离构建及 --effects-test 新报告通过，退出 0。导入时原 Mac 素材库条目与该 ID 的统一仍待完成。

- Mac HTML 素材库 ID 对齐：EditorApp.cs 的 ReadMacBinAssets 保留有效的 Mac 动画素材 UUID（Windows 紧凑格式），按来源路径交给 ReadMacMainMotion 和 ReadMacMotions；无登记的来源仍用路径生成 ID。MacMcpHtmlViewport 合成夹具增加已有素材库条目，保存重开后三个主轨实例与条目共享原 ID 和便携路径，通过该路径取实际预览且验证 MP4。隔离构建与 --mac-mcp-html-viewport-test 退出 0，运行 f0408994bd7241ed8977f07186662446。首次编译暴露测试直接调用未带新参数，保留可选参数后修复。实际原版 Mac 项目与导入自定义音效仍待验收。

- Mac HTML 自定义音效导入：EditorApp.cs 的 ReadMacMotionAudio 记录显式音效覆盖，含缺失与损坏的来源，供后续 html_update 保留。仅当解析后的文件位于固定 Mac 的 Inserted/TemplateSounds、符合 v1-摘要.wav 命名且 HTML 有嵌入音效定义时视为跟随音效。未重算 Swift JSON 摘要。--mac-missing-html-sound-test 隔离构建退出 0，运行 f7c59a09ea824b22984c30142c74be23。断言自定义标记保存重开、缺失段静音、正常段实片有声。真实 Mac 自动生成音效和 HTML 修订联动仍待验收。

- HTML 共享修订音效定向验收：EffectsInterfaceTests 通过实际 MCP 将嵌入 tone 从 440 Hz 改为 880 Hz。跟随音效生成新文件并保留音轨 ID，显式自定义轨保留原路径，一次撤销恢复原 HTML 与跟随音效路径。隔离构建 --effects-test 新报告 PASS，退出 0。此断言验证文件与关联变化，未做新音效频谱测量或原版 Mac 工程操作。

- 共享 HTML 摄像头留位定向验收：UpdateMotion 将实例留位规范化后比较原默认值。EffectsInterfaceTests 经实际 MCP 将默认 x 从 0.1 改为 0.2，手动覆盖仍为 0.3，一次撤销恢复 0.1。隔离 --effects-test 新报告 PASS，退出 0；该断言检查留位数值，未进行同场景的真实摄像头录制。

- HTML 放置复用：ProjectMotion.CreateMotion 按固定 Mac 的同名同内容规则复用当前素材，改变放置时间仍共享 ID，完全相同的放置不增加撤销。当前同名但内容不同要用 html_update 或 copy:true；独立副本分配名称后缀和新 ID/文件。EffectsInterfaceTests 经实际 MCP 验证四条路径，隔离 --effects-test 新报告 PASS、退出 0。原版 Mac 工程与完整跨平台验收仍待完成。

- HTML 重试修订保护：ProjectMotion.CreateMotion 在读取模板和复用已有放置前验证调用者提供的 revision。EffectsInterfaceTests 经真实 MCP 验证旧 revision 的相同创建和相同源码更新都拒绝，片段数和撤销栈不变。隔离构建 --effects-test 新报告 PASS，退出 0。当前构建完整 MCP 项目回归仍待指定验收节点。

- 2026-12-08 23:43:47，当前隔离构建 --mcp-project-test 退出 0、新报告 PASS，运行 9d335d5988384507b24bd06d14398135。验证 MCP 协议、编辑、修订、撤销、保存重开和导出；两可执行文件运行前后 SHA-256 一致。报告 Windows/bin/parity-local-build/bin/mcp-project-results.txt。真实 Mac 与实机验收仍待完成。

- HTML 素材手动上轨：EditorMcpMedia.cs 的 PlacementLabel、ProjectMediaDropTarget 和 PlaceProjectMediaAt 增加素材库按钮与新增动效拖放行，复用 CreateMotion 的渲染、配乐与撤销，并保留已有项目素材 ID。ProjectMotion.MotionAssetFileKey 将旧的非 UUID 素材 ID 安全映射为文件名。EffectsInterfaceTests 在 MCP 关闭时导入 HTML，经放置入口验证原 ID、生成内嵌音效及一次撤销保留素材。隔离 --effects-test 新报告 PASS，退出 0。物理拖放和手动插入主轨仍待验收。

- HTML 素材手动插入主轨：素材库新增插入主轨按钮，拖放以主轨或新增动效行决定落点。EditorApp.HandleLibraryDrag 与 EditorMcpMedia.PlaceProjectMediaAt 复用主轨插入和共享素材 ID。EffectsInterfaceTests 以合成拖放数据验证两行路由、主轨指针时间、项目增时、音效及一次撤销。隔离 --effects-test 新报告 PASS，退出 0。未驱动物理鼠标，也未制作此入口的独立导出对照。

- 手动主轨 HTML 成片验收：2026-12-08 23:57:08，隔离 --effects-test 退出 0，运行 e4ef725e82f746eeaeba5985c2b34c42。保存重开后在合成工程副本隔离插入动效，范围导出 MP4 验证洋红画面、插入前静音和插入处 440 Hz。首次中心像素被贴图遮盖，第二次前置音频受其他测试音效污染，调整断言和隔离后通过。成片 manual-main-html.mp4。按用户要求完成本阶段后暂停。

- Windows 互操作准备阶段：隔离构建 --mac-project-relocation-test 退出 0，运行 bb833ec04c164c53acb6fd88ad6e80b3，验证包内素材定位、重名拒绝及原路径优先。再用 --mac-interop-sample 对合成 Viewport.dogscproject 生成 Windows 对照件，退出 0，输入包所有文件 SHA-256 一致。证据 Windows/bin/parity-local-build/bin/interop-html-44c581159b1b4b6ba3fe1cc7a2a1af7f。3 个主轨 HTML 片段，320×180、60 FPS、0.683333 秒。真实原版 Mac 工程与配对基准 MP4 仍是下一道验收的输入。

## 2026-12-09 Dot 接管：Mac 运镜过渡时长

- 用户已明确停止原 Codex 会话继续编辑，由 Dot 单一写入。基线仍为 Mac v0.2.1（cac5ae55c34ea95197b2edba17fd0173bd688910），保留所有既有未提交改动。
- 导入摄像头和屏幕 3D 运镜时保留 preferredLeadInDuration / preferredReturnDuration，和实际播放时长分开存储。波纹删切后，若存在显式预设，恢复被切中的进入时长，回落受后续片段间隔限制；预设 0 与缺字段区分。
- 独立编译 Windows/bin/dot-motion-acceptance/DogSC.Windows.exe（SHA-256：c93dc90948fcc3a0c9e2c326add1e4952bce14ee86b2919e3f81bc0df15e2361）。--mac-motion-duration-import-test PASS：两轨导入、旧版缺字段、显式 0、回落限于间隔、Windows 工程序列化往返。额外以合成 MotionTiming.dogscproject 跑 --mac-interop-sample：真实 Windows 保存重开和导出 160×90 / 60 FPS / 2 s MP4 PASS，核对非默认运镜参数与 mac project.json 哈希。成片在该目录 motion-interop/windows.mp4；仅 Windows 合成验收。
- Windows 跨端时间线快照已包含裁切、运镜参数和独立音轨的音量/静音/淡入淡出。下一轮补裁切和独立音轨带非默认值的合成用例，并检查不破坏本机新建工程；不要把合成工程当真实 Mac 样本。不重复跑未改动的旧测试。最终双端仍缺原 Mac 工程与匹配基准 MP4。


## 2026-12-09 Mac recording crop scope and independent audio

- Mac v0.2.1 工程现在保留「素材裁切」和「只裁当前片段」的区别；素材裁切以录制素材 ID 保存，重开后仍生效，不影响内容相同的其他录制素材。
- Windows synthetic evidence: Windows/bin/dot-motion-acceptance/crop-mix-9bea4e4c/fixed-54323ed0. Scope regression PASS (initial inheritance, explicit override, change, save/reopen, clear override); actual exported MP4 3 s with sampled frames blue/red/red and audio RMS .00716/.03176/.00932/0/0 (fade-in, plateau, fade-out, muted, empty). Original fixture hashes unchanged. No daily executable replaced, no packaging or publication.
- Next: verify recording-vs-occurrence crop selection in inspector when different recording IDs share a hashed file; check legacy native-Windows path-keyed recording crop save/relocation and inserted items with an active project crop using new cases. Physical Mac v0.2.1 project/reference MP4 and real device parity are still unverified.


## 2026-12-09 Recording identity, old Windows crop settings, and imported inserts
- The crop inspector now groups occurrences by recording ID (legacy clips without an ID still use media paths), not by reused media bytes. A lone clip with an explicit crop can still switch back to the source crop.
- Legacy crop entries whose key matches a relocated media path are remapped on save and reopen, while recording-ID entries stay stable. Do not guess a source when an older project already stores an unrelated stale path.
- Independent build: crop-relocation-ac1f1440 under Windows/bin/dot-motion-acceptance. New regression passed recording identity, legacy path relocation, slot override, and reset. Synthetic Mac insertion with an active project crop was saved, reopened and actually exported: primary blue/blue, inserted framed red/blue; input manifest hash unchanged. Windows-only evidence; no real Mac sample and no daily binary replacement.
- Next: run one full MCP project regression against this changed build (the last full PASS was on the earlier binary), then use the actual result and remaining Windows-only gaps to choose the next test or fix.


- 21:16:55 (Beijing), fresh full MCP regression PASS, run 9fad5075cb1e408296530a9c6c09363f, report Windows/bin/dot-motion-acceptance/crop-relocation-ac1f1440/full-test/Windows/bin/mcp-project-results.txt; tested binary SHA-256 CD752B9CAE300F59DCB89168A44F351F2CC18C7BB44AB60D7DB81CD0CA5D17F0. The 21:09 failure was the recording-library assertion inspecting the now-intentionally-null occurrence override, not export behavior. Updated it to assert no override and the inherited crop after placing the unused source; full rerun completed protocol, editing, revision, undo, save, reopen, and export.
- Next check baseline editor interactions with active crop scopes and local synthetic workflow gaps while real Mac project and paired MP4 remain unavailable. Do not rerun this full suite without new changes.


## 2026-12-09 Recording crop draft and keyboard cancel
- Local fixed Mac source comparison: playback/step, S/Q/W/D, undo/redo, open/export, selected-range export, media/import/help and AI shortcuts have Windows routes. Esc crop cancellation was a true gap: the Windows inspector wrote each percentage immediately.
- Windows now routes recording/clip crop through one preview-only draft, explicit Apply/Cancel, and Esc. Scope changes carry the draft rectangle, reset is draft-only, and confirmation adds one undo entry; unchanged confirmation adds none. The preview renders a cloned document, not unsaved changes to the real timeline.
- 21:46:51 Beijing: independent WPF --dialog-test PASS, dialog-test run 994301fe65bb4abdabb83703cc629675; verified actual paused bitmap changes, exact restoration on Esc, one-step undo, no document mutation during editing and no-op confirmation. Did not rerun the full MCP suite for this build or replace the daily executable.
- Next: add Mac crop aspect presets/lock and pixel readout, then visible interactive crop handles/drag if supported by the Windows preview. Verify recording-versus-segment behavior using repeated source and an actual screenshot/export. Mac real project+reference and device acceptance remain separate.


## 2026-12-09 Crop presets, source-pixel controls and repeated-source scope
- Recording crop inspector now offers Free / Original / 16:9 / 9:16 / 1:1 / 4:3. Uses the source dimensions to fit a centered normalized rectangle, recognizes ratio on reopen, and displays rounded remaining source pixels. Exact integer margin entries release the preset selection as on fixed Mac; minimum remaining size is 24 source pixels, bounded for tiny sources.
- 22:14:40 Beijing, independent WPF --dialog-test PASS (4f255a4d433c43829800d60d0670fac1); actual control selected portrait on 640x360 and displayed 203 x 360 px, typed margins respected, live preview/Esc verified, recording scope updates two occurrences, segment scope updates only the selected occurrence, undo restores baseline. No current full MCP rerun or daily executable replacement.
- Next implement a visible crop rectangle over a source-space preview and edge/corner dragging, preserving the existing output preview option, ratio lock for dragging, scope, Escape and one-step confirm. Validate screenshot, bounds, aspect, drag/cancel, and final exported colors. A real Mac project with paired export remains missing.


## 2026-12-09 Visual crop monitor and aspect-locked dragging
- In recording crop mode, the monitor switches between the full source with shaded crop guides and the normal composed output. Edges and corners resize the draft, centre moves it, locked ratios use source-pixel geometry and opposite anchors; the normal edit is written once on Apply. Drag cancellation restores the rectangle, Esc discards the whole draft.
- Independent WPF dialog test 22:18:43 Beijing PASS, artifact efba1443f29c4caeba21f103b95a2d93 under Windows/bin/dot-motion-acceptance/crop-relocation-ac1f1440/full-test/Windows/bin/dialog-test. Verified WPF grip routed drag events, anchored 9:16 corner, cancellation, output/guide switching, save-reopen and rendered red/blue fixture. Sampling inside the retained content showed blue only (outer white area is the intentionally preserved canvas). Inspected crop-frame-locked.png. No physical-mouse test, no current full run or replacement of the daily release.
- Next run one full MCP regression on the newly changed UI build using isolated resources. Then prioritize focus/keyboard and exact Mac source-view behavior across source swaps; do not mistake synthetic results for Mac reference comparison.


## 2026-12-09 Crop monitor full regression and keyboard/target protection
- 22:43:30 Beijing: full MCP project regression PASS (379d7154b2024a66bebe9305efa3bd57; report crop-relocation-ac1f1440/full-crop-monitor-results.txt in the isolated output). Validated exact crop-monitor build SHA-256 14767334F3C4D7DEB013303C3960D5485D60E9E53C9F2E234602189F12911CDD (protocol, edit, revision, Undo, save, reopen, export).
- Then added Mac-style Enter to Apply alongside Esc cancel. Opening a second crop, edit shortcuts and timeline selection no longer replace the draft target; the playhead stays inside its selected occurrence. Canvas Layout can locate the closest recording if the playhead is on inserted nonrecording media.
- 22:43:44 Beijing: new WPF dialog suite PASS, artifact b02d945d76734185a6eeea00e15355c6 and crop-keys-results.txt; newer binary SHA-256 9333E0B7C0A496F5A0EDC3453403CB99AC9D7673F6F34BEF4E6FAE8C3775A5B5. Verified Enter, crop target pinning, Esc and MP4; this exact newer binary had the WPF targeted suite only. No daily release replaced.
- Next: compare Mac recording-library source-specific crop entry and Windows route. Reuse the crop transaction for eligible placed sources without targeting an unrelated timeline cut, and test duplicate media bytes with two distinct recording IDs if a behavior gap is confirmed. Physical Mac comparison still separate.


## 2026-12-09 Recording-library crop entry
- The fixed Mac code exposes a source-specific action from the selected-segment inspector: it finds the current or closest occurrence of the requested source. Windows now also offers that workflow directly in Recording Library, for recordings that are already placed; native primary gets its own entry. It selects only an occurrence with the requested recording ID, so deduplicated source bytes do not change the scope. No new project or clip is created.
- Isolated --dialog-test PASS, artifact 249559e5b64d444883aaa2a0890624df and crop-library-results.txt. WPF opened A's crop while the playhead was on same-file B, confirmed a 96px left crop on A only, saved/reopened the shared source and undid in one step; verified no entry for the unused recording. Latest build has targeted WPF evidence, not a fresh full MCP run. No daily app or real Mac package touched.
- Next audit fixed Mac trim/split and seam operations with active per-occurrence crop and reserved gaps, and other genuinely remaining feature differences. Do not repeat an unchanged regression.


## 2026-12-09 Timeline seam recovery, crop inheritance and timed media
- Compared fixed Mac: split/ripple preserve per-occurrence crops; gap restoration takes the preceding occurrence crop (first occurrence for leading gap), and overlay videos split at the insertion instead of borrowing new source frames. Windows already preserves crop fields and refuses merges that would erase differing authored crop; retain that safeguard.
- Insertion now leaves a real gap in independent video overlays with preserved layer order and continuous source offsets. Ripple deletion now advances independent video/audio starts when the edit consumes their head, and reduces the consumed audio fade-in. Windows timeline attributes accepted actual black/red gap playback, export, crop scope, save/reopen and one-step undo, run 697c80b9df614fa7a5e5ea6d064ed60b.
- Full MCP after these changes: PASS run 18fbf59b6c064146a4cc7db31e564745, isolated report crop-relocation-ac1f1440/full-crop-seam-results.txt, SHA-256 849C7FA6C6E5F3A88F826E04440CE30953951355FC07B77151DAF294625C5BDA.
- Added a separate follow-on change: moving just one source edge at unchanged speed reuses the same timed-gap/deletion behavior. Prior full PASS does not apply to this last patch. Dedicated timeline suite started at 23:00 local; read crop-relocation-ac1f1440/crop-trim-results.txt upon completion.


- Follow-on trim verification: Windows timeline attributes test PASS, artifact 0a90cf5bd4ce463ca559f1db8f7cc780, crop-relocation-ac1f1440/crop-trim-results.txt; latest binary SHA-256 264DFADCF735CCE1932FE5BF28FBFE29B6FE1F143F4E162FF343B3202173C70B. Both single-edge extension (video overlay stays out of new material) and trim (source seek forward) passed while preserving source/occurrence crop, plus save/reopen and actual seam MP4. Untested: combined speed+two-edge edit on this changed path uses unchanged original remap; real Mac project/reference still unavailable.
- Next: inspect existing detached overlay audio transfer test (VerifyOverlayAudioDetach already checks untouched track identity). Add, if missing, an edited/padded detached-track stress case with actual audio at start and tail after B-roll transfer, save/reopen and playback/export. Do not repeat already-covered untouched round-trip.


## 2026-12-09 Edited detached audio through both track roles
- New independent --detached-edited-transfer-test PASS, artifact detached-edited-transfer/123cfb6944954221883c94f2d218e5b0 in the existing isolated WPF test stage. Two edited detached ranges with different source offsets, gains and fades retained IDs, lengths and relative spacing when promoted and demoted. The test saved and reopened both roles and measured 440 Hz head and 880 Hz tail in the exported MP4, including the final fade. In 3 s output with an edge move, tail moved as a group to end at exactly 3.0 s; when the same group still belonged to another visual occurrence, both audio ranges stayed anchored and played once.
- The two initial assertions were test precision/window issues (binary double rounding; a 100 ms frequency window extending past 3.0 s). Revised test uses timing tolerance and a separate short last-frame window. No production change needed for these cases. Did not rerun unchanged full suite or replace the daily version.
- Next inspect the harder case that an edited detached clip no longer fits inside remaining programme duration after demotion; compare fixed Mac validation/behavior before changing Windows, then verify whether rejection, preserving data, or an explicit truncation is appropriate.

- 分离音轨超过剩余成片时按固定 Mac 行为保留时长、淡入淡出和源范围。专项保存重开及 3 秒实际 MP4 通过，运行 666fe2e3c3f6423aa123d985e83e309f。
- 当前隔离构建完整 --mcp-project-test 退出 0，新报告 PASS，运行 a5823bdf66af4a57a8015c8a4b226525，两个二进制前后 SHA-256 一致。初次使用更深的测试目录在 audio_export 返回通用错误。使用同一二进制从较短的隔离路径复跑通过，未确认初次错误的底层原因。

- 固定 Mac VideoAudioAttachment.reattachVideoAudio 按组同时恢复叠层和主轨所有者，最后移除分离音轨。Windows 原先只处理发起操作的那一轨，会让另一轨失去分离音频。ProjectAudio.cs 两个入口现共用 ReattachVideoAudioGroup，按各所有者保留或恢复源编辑。--detached-edited-transfer-test 退出 0，运行 058d5c8fd588448e851f844aa96d2aa5；混合主轨/叠层组从任一入口恢复两份关联，并只移除一组分离轨。既有越界保存重开和实际 MP4 断言继续通过。

- 同一构建完整 --mcp-project-test PASS，退出 0，运行 c9c71f9893954dffa8a2df742e231295，两个二进制指纹前后一致。下一批核对越界分离音轨在后续裁剪时的保留规则。

- 固定 Mac ProjectTimelineEditingTransforms.rippleTimed：内部波纹删除映射首尾，明确删除成片尾部时截到删除起点。Windows ProjectAudio.TrimToProgram 曾在 CommitParity 之后的 Changed 再次裁掉越界分离轨，现跳过该通用裁短；EditorMcpTimeline.ApplyTimedDeletion 只在明确删除成片尾部时按删除起点处理。--detached-edited-transfer-test PASS 96b61e1f4f3549e88259b04e054bd6bb，覆盖提交后的整理、内部删除 0.2 秒后保留 3.0 秒分离轨、明确尾删以及既有保存重开与 MP4。首次编译使用了错误的局部变量名，改为 ApplyTimedDeletion 的 oldDuration 后通过。

- 同一隔离构建 --mcp-project-test 新报告 PASS，退出 0，运行 84ed712269e749698623019b8a920661，两程序前后 SHA-256 一致。下一批对照 Mac 的 remappedTimed，核对主轨片段重排对越界音轨的影响。

- 固定 Mac ProjectTimelineEditingTransforms.remappedTimed 按旧起点所属片段的位移移动音轨，然后按重排后的成片边界截断。Windows EditorApp.ApplyPrimaryOrder 将此规则用于分离视频音轨，主轨拖放、单选和多选移动共用入口。--detached-edited-transfer-test 退出 0，运行 122ac2b97c5c4ac4ba6a2aa0ef4947ee，断言重排后起点跟随所属片段、尾部按成片边界截断、源偏移不变。此次专项重排走共用逻辑，未驱动实体鼠标。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 32bdc55fec384d7daee4cc91a065d146，两程序前后 SHA-256 一致。下一批按同一 Mac 重排规则核对普通配乐与音效。

- EditorApp.ApplyPrimaryOrder 将 Mac remappedTimed 同样应用到普通配乐和音效，排除录制时钟及绑定 HTML 的音频。--detached-edited-transfer-test PASS，运行 f738b83e818f4c55940073ffae00339b。两个普通音轨分别向相反方向移动，保留源偏移、时长与淡入淡出，录制时钟音轨保持原位；既有分离音轨的成片验收继续通过。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 17b9abbf0de64565a48be7aab6158fcb，两程序前后 SHA-256 一致。下一批核对主轨重排对叠层视频和绑定音频的影响。

- 固定 Mac ProjectTimelineEditing.movePrimarySegments 同样对 videoClips 调用 remappedTimed。Windows EditorApp.ApplyPrimaryOrder 现按原起点所属主轨片段移动普通视频叠层，并按新成片边界截断；录制时钟与摄像头层不进入此映射。--detached-edited-transfer-test PASS，运行 dc5ef759a1d94d62a6b925b9c3b4d0e2。保存重开后实际 MP4 验证两段叠层反向移动，嵌入音轨 880 Hz、重新关联音轨 440 Hz 及叠层蓝色画面出现在各自新位置。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 28898e2031964779906953f0cbf209d2，两程序前后 SHA-256 一致。下一批核对叠层 HTML 动效和其音效在主轨重排后的行为。

- 固定 Mac remappedAnimationClips 根据旧起点所属主轨位置平移并按成片末尾收边。Windows ApplyPrimaryOrder 现同样移动浮动 HTML，随 TrimToProgram 同步绑定音轨并保留素材入点，主轨 HTML 仍按片段身份同步。--detached-edited-transfer-test PASS，运行 c9fc0ac5f6b24708978d57e99f5b04f0；验证时长 0.5 秒的叠层移动后在 2.75 秒出现、保留 0.25 秒和原切入点，实际 MP4 中对应时间为洋红画面和 880 Hz。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 ce5d49253a59487eb48906808007fe5d，两程序前后 SHA-256 一致。下一批核对主轨重排时独立贴图和字幕的起点归属。

- 固定 Mac remappedStickerClips 按旧起点所属片段移动贴图，超出新成片时收边，保留作者设置的进退场时长。Windows ApplyPrimaryOrder 同样处理独立贴图。--detached-edited-transfer-test PASS，运行 c81c41bb25e64d77893bab6ba1c1bff0。验证两张贴图移位，尾部贴图在 3 秒收边并保留 0.30/0.22 秒进退场设置，另一张贴图保存重开后在实际 MP4 的新位置出现。字幕暂未改动：Mac 重排可产生字幕重叠，Windows SubtitleTrack.Validate 会拒绝这种工程，需先对齐重叠时的渲染与编辑。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 2185e21f56a44380840a7c7d6d250267，两程序前后 SHA-256 一致。

- Mac movePrimarySegments 通过 remappedTimed 保留字幕条目顺序，FrameScene 选择时间点命中的第一条字幕。Windows ApplyPrimaryOrder 现移动并收边字幕，保存允许重排后的重叠，渲染沿用列表优先。更正文字及无关 MCP 编辑保留顺序，显式批量替换和时间修改继续以现有严格规则校验。--detached-edited-transfer-test PASS，运行 b99a7741cd294cb3aa728d5a2aa5d903，覆盖重叠、保存重开、双语字段、文字修改与实际字幕绘制路径的优先级。未单独导出重叠字幕成片。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 672a7599b4ec425b9fc4b39d4cedf5b7，两程序前后 SHA-256 一致。下一批核对叠层柔化与聚焦随主轨重排的规则。

- 固定 Mac remappedMosaicClips 按原起点所在主轨片段的位移移动遮罩，截到成片末尾并按时间/ID 排序。Windows ApplyPrimaryOrder 将同一规则用于柔化和聚焦，贴图保持自身图层相对顺序。--detached-edited-transfer-test PASS，运行 f203af42109a445bb4d067d49018d8e4，覆盖两个效果反向移动、排序和保存重开，并直接验证新位置的柔化激活与聚焦暗化像素。未单独导出本组柔化与聚焦成片。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 0eeb2bb304154161900deaeba436fa9b，两程序前后 SHA-256 一致。下一批核对主轨重排时运镜、主画面运动及摄像头运动的 Mac 时间窗口。

- 手动缩放重排：对照固定 Mac remappedZoomClips，Windows ApplyPrimaryOrder 按原起点所在片段移动手动缩放，邻接重叠时收短前一个保持区，并适配进场时长与回程空间。按 Windows 既有目标区分录屏和叠层，自动缩放继续按指针重算。专项 PASS，运行 9b0e9551052e4f3ab89079f3133ec441，覆盖重排形成重叠、进场从 0.5 收到 0.3 秒、保存重开和采样缩放倍率。Mac preserveTransitionIntent 的独立意图字段尚待对齐。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 4db3652f55764ab7a9d7cfdde748c19c，两程序前后 SHA-256 一致。下一批核对主画面运动和摄像头运动的过渡规则。

- 固定 Mac remappedScreenMotionClips / normalizedScreenMotionSequence 按原起点所属主轨片段平移主画面运动，再限制成片边界、相邻保持区及回程。Windows ApplyPrimaryOrder 同样处理，独立动画起止随片段平移，保留原进场意图和相位偏移。专项 PASS 2c6646c35e854a99b8f3e96f39aaf0da，核对相邻重叠、进场从 0.5 收至 0.3 秒、保存重开和新位置缩放采样。本批没有单独导出主画面运动对照。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 d4af3978591e47a3bd52e2a152dc6771，两程序前后 SHA-256 一致。下一批处理主轨重排后的摄像头运动。

- 固定 Mac remappedCameraMotionClips / normalizedCameraMotionSequence 的落点和过渡收边现接入 Windows ApplyPrimaryOrder。保留摄像头运动原始进场意图、相位、姿态。--detached-edited-transfer-test PASS，运行 232b4d419621407f9301e1376cb60648；验证重叠时前段收短，保存重开后新位置的摄像头显示宽度从基准 40 像素到目标 88 像素。使用合成文件，未启用实际摄像头。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 04450ca4e64c478ba1da9c4d368aed46，两程序前后 SHA-256 一致。下一批核对手动缩放的原始进退场意图如何在重排后保留与恢复。

- 手动缩放保存 PreferredEnterDuration/PreferredExitDuration：EditorCore 校验、EditorApp 导入 Mac 值并在重排前保存意图，检查器、拖动时间边缘和 MCP 显式改时会按剩余空间恢复实际过渡。显式输入 0 保持为 0。专项 PASS 1a34a62950ac4b2d81c4d0222f2c91b5，验证 0.3 秒实际进场与 0.5 秒原设置同时保存，重开后移入较长窗口恢复 0.5 秒，显式零值不回填。未单独导出调整过渡后的成片。

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 66a479b7f8a64600bf495b926cccd4b9，两程序前后 SHA-256 一致。下一批核对缩放分割与波纹裁剪如何保存过渡进度。

- 已打开的 Windows 工程支持在项目素材库重新关联音视频。固定 Mac `EditorLibraryPanel.relink` 为对照，保留 ID、片段时间和混音参数，更新主轨、叠层和绑定媒体引用，一次撤销。Windows 原生文件对话框、保存重开、实际 MP4 像素及音频验证通过。专项 `52ef5a34a3ac4c0a80f7e575aa17d695`，完整回归 `53abbbd924814372a19bcb0124c30388`，均退出 0。缺失媒体导致重开失败、图片和 HTML 重新关联仍待实现。详见 [工作状态](../docs/WORK_STATUS.md)。

- Windows 工程可在使用中的素材库音视频缺失时重开到素材库逐个修复。MP4、人工与 MCP 音频出口先检查仍缺失的使用中素材。专项 `6889247bdff841a8bc9f99be79bc3104` 和最终完整回归 `4d126780b5f94617987830300b731eeb` PASS / 0。图片、HTML 和实际 Mac 工程对拍仍待验收。

- 项目素材库已支持 HTML 动效重新关联和静态源预览。主轨与叠层同时更新，在新 HTML 上保留作者元素编辑及手动伴音，支持一次撤销、手动保存重开和 MP4 导出。专项 `9a7e48e3b6694f8e971240dddcc26b0a` 及完整回归 `e44be0fa21a445b9bff187c3f671df25` 均 PASS / 0。声明参数检查器、素材播放和图片重新关联仍待完成。

- 主轨与叠层 HTML 动效已支持声明参数检查器，含文字、数字、开关和 RGB 颜色。清空文字可恢复模板默认值。一撤销、保存重开、WebView2 画面及实际 MP4 验证通过。专项 `b0bb3410e45f4fcf9fb3cf3c0c8a268f`、完整回归 `68329f08a25740d1b2e5b660b84d84f6` 均 PASS / 0。叠层恢复模板布局与时长及素材库动效播放仍待完成。

- 叠层 HTML 动效现支持恢复布局、模板相机槽和声明时长。按现有倍速换算并在成片尾部收边。专项 `cb08d7cf50a24b98bceffe6db02f99a0` 验证撤销、保存重开、实际 MP4 画面和伴音，完整回归 `170ef65a909f4c33bab1849b7200fdac` 同样 PASS / 0。

- 叠层 HTML 动效现有位置、大小、不透明度和伴音音量控制，宽度上限 2×，保留旧小尺寸。专项 `8c7e651bc56a4e9487a1aa59286240bd`、完整回归 `858dcbe6effa43dba396fa97a338574c` PASS / 0，验过撤销、重开和实际 MP4。

- 叠层 HTML 动效现可由检查器或 Delete 键删除，片段和绑定伴音一起撤销，共用素材保留。专项 `3b6c258089e84b3aad69f7a4402d858d` 和完整回归 `6e6fd27a3496419ca3ecb89bf925703a` 均 PASS / 0。
