# DogSC Windows 本机软件验收记录

> 本页七项证据对应 08:02 的构建。此后的混音、导出设置、开场及素材定位只在各自新构建上做专项验证，见[工作状态](WORK_STATUS.md)。

对照基线：Mac v0.2.1（提交 cac5ae55c34ea95197b2edba17fd0173bd688910）。这是本机软件验收，不是 Mac 全功能合格证明，也不是发布包。

本轮项目回归标识：514ef9670c4b40f09033ba8bc4215120
DogSC.Windows.exe SHA-256：FCE4BD5541B6049A3FEA6B653873604F3A88A549F235EDC78A34B8F7A56ABC35
DogSC.Mcp.exe SHA-256：513770810B7EDEE22392F3AC199D4890F73C4BFFE0B938685A18BD4DA438D859

| 合成软件验收 | 通过时间（北京时间） |
| --- | --- |
| RecordingCard | 07:56:31 |
| ManualClip | 07:56:43 |
| ExportCorrectness | 07:56:46 |
| Effects | 07:57:01 |
| MotionStability | 07:57:03 |
| McpProject | 08:02:52 |
| UpdateIntegrity | 07:57:04 |

## 已覆盖

- 项目编辑和 MCP：剪辑、运镜、场景预设、双语字幕、主轨素材、效果、编辑撤销、保存、重新打开及实际 MP4/M4A 的合成证据。
- 时间线：Q/W、拖动、指针缩放、主轨多选、总览条、悬停预览与选段声画；撤销测试比较完整项目数据，源素材仍单独按字节或存在性核验。
- 音频：独立麦克风时钟、本地字幕前处理、变速、淡入淡出及字幕对应时段降低背景音乐。未播放真实项目声音。
- 应用内 AI：安全的假服务/假 CLI、逐项确认的可撤销编辑、Kimi/Gemini API 网址预设、明确选择后仅保存非密钥偏好。未登录真实账号。

- 视频音轨：叠加和主视频分离、独立系统声与麦克风、变速和重新关联通过合成导出。
- 纯摄像头提词器：当前行居中、手动翻行、模拟识别和本机音频分流通过；真实设备未验收。
- Mac 关联音轨迁移：用固定基线形状的合成样例通过，非真实 Mac 项目。
- 纯摄像头预览：同一合成输入同时生成 MP4、预览帧和安全的本机 PCM 分流。
- 恢复与变速：缺失主片段时保留有用内容；主轨 100 倍速及音频原音高通过合成验证。
- 视频、HTML 动效与贴图跨主轨/叠加轨往返；撤销依赖同一项目编辑机制，关联音轨另存复制。
- 贴图可隐藏或虚化摄像头；相邻隐私贴图不露帧，GIF 多帧跨轨保留通过合成像素验证。
- Mac 样式迁移与跨轨拖放落点通过隔离测试，项目另存包含保存的场景背景。
- Mac 动效项目内换图、摄像头留位元数据和贴图原样式通过合成导入；无框纵向主视频按合成 MP4 边缘像素验证铺满。
- Mac 备份恢复与旧像素化迁移通过；MCP 项目概览包含素材区间、画布、动效模板使用情况。
- 手动与 MCP 主轨裁剪、变速统一同步后续素材，MCP 区分输出及源时间；Kimi 与 Antigravity 原生受限会话通过模拟协议，未使用真实账号。
- 主轨与叠加视频支持最高 100 倍的正向变速；跨轨保持鼠标抓取偏移，叠加变速按钮与一次撤销通过合成软件验收。
- 没录麦克风时，字幕分析可使用录制系统声；分离后仍保持语音来源与时间，真实录制及账号未测。
- 提词器：同一构建的离屏界面验证当前句居中高亮且相邻行等高；另用模拟语音验证换句逻辑。未打开真实摄像头。
- 更新：用固定 JSON 和本地文件验证版本排序、拒绝降级、来源和摘要检查。没有联网、安装或发布。

## 仍需验证

- 用固定 Mac 版实际创建的项目进行跨平台互操作和声画对照。
- 在明确选用外设后验证真实摄像头、麦克风、系统音、独立视频输入；Apple 有线 iPhone/iPad 与 Apple Vision 行为不能以模拟结果作为等价证据。
- 验证真实 AI 服务与各自 CLI 安装/登录。Kimi/Gemini API 预设不等于完成 Kimi Code 或 Antigravity 的原生命令行登录。
- 实机验收步骤见 [实机验收清单](MAC-021-DEVICE-ACCEPTANCE.md)。未打包、推送或发布。

## 12 月 4 日 22:49 当前构建的 MCP 项目回归

- 命令：rtk proxy pwsh -NoProfile -File Windows/verify.ps1 -Cases McpProject。正常退出，报告 PASS，运行 c210b6c7513e4242862102b653de5438。验证 MCP 协议、编辑、修订控制、撤销、保存重开和导出。无需重新编译或打包。
- 报告、DogSC.Windows.exe 与 DogSC.Mcp.exe 指纹均与 verification-manifest.json 匹配。应用 SHA256 92117799BA6900B3FA55A45324CA57FE88236CC817CDAC460045C2576F47C4D3，MCP SHA256 0C67CCAC551EA2DD3F4CC94038A650F1C65B9A62B9086E684327E10FCCCB26AB，报告 SHA256 B8E9BD779F53A2B79B038CFDF50C951EBC9153181302C14E2043CDA15D49C139。08:02 的七项记录仍只属于旧构建。
- 发布审计：固定 Mac Git 树未找到可直接复用的真实项目包；Windows 现有 Mac 形状夹具为合成。首要缺口是用原版 Mac v0.2.1 实际保存工程并导出基准，再在 Windows 副本逐项比较。真实 Windows 外设录制和账号仍需独立证据，Git 远端当前是上游 adrian147258/dogsc，未执行任何打包、推送或发布。

## 12 月 8 日隔离构建 MCP 回归

- `--mcp-project-test` 于 22:56:34 完成，退出码 0，运行 `8f1912d9f5474876808358a3803d42b3`。覆盖协议、编辑、修订、撤销、保存重开和导出。
- 工件路径 `Windows/bin/parity-local-build/bin`。以下是本次审计读取到的 SHA-256。
- `DogSC.Windows.exe` `02AC856AEEDA25BBD6DB2E42016A46188978B255B4C5B13444C84BE153965E16`
- `DogSC.Mcp.exe` `EC8DDC3429567EBD0B7A3AF3EB801E6C9AF8FB661F09EBFEB8A2099173B4A703`
- `mcp-project-results.txt` `631A5035569C8A58154EC668BE559CE6D0856AAA0696332C624D9B31DEE749CF`

## HTML 共享编辑后的 MCP 回归

- 2026-12-08 23:43:47，当前隔离构建 --mcp-project-test 退出 0、新报告 PASS，运行 9d335d5988384507b24bd06d14398135。验证 MCP 协议、编辑、修订、撤销、保存重开和导出；两可执行文件运行前后 SHA-256 一致。报告 Windows/bin/parity-local-build/bin/mcp-project-results.txt。真实 Mac 与实机验收仍待完成。
- DogSC.Windows.exe SHA-256 66E9B0EB9D62D03263D5E26D1087A01E70D3D5F531E8F3269A6C363B7C286964
- DogSC.Mcp.exe SHA-256 564DE69038CB831DC14FD42990F5D42217A76311C8D78BD612579B77AA6FE568
- mcp-project-results.txt SHA-256 E645BE0DDEE4D33028568621525F5D7EDC7D3D07AF51BECF660EA5F5C9667A94


- 21:16:55 (Beijing), fresh full MCP regression PASS, run 9fad5075cb1e408296530a9c6c09363f, report Windows/bin/dot-motion-acceptance/crop-relocation-ac1f1440/full-test/Windows/bin/mcp-project-results.txt; tested binary SHA-256 CD752B9CAE300F59DCB89168A44F351F2CC18C7BB44AB60D7DB81CD0CA5D17F0. The 21:09 failure was the recording-library assertion inspecting the now-intentionally-null occurrence override, not export behavior. Updated it to assert no override and the inherited crop after placing the unused source; full rerun completed protocol, editing, revision, undo, save, reopen, and export.
- Next check baseline editor interactions with active crop scopes and local synthetic workflow gaps while real Mac project and paired MP4 remain unavailable. Do not rerun this full suite without new changes.


## 2026-12-09 Crop monitor full regression and keyboard/target protection
- 22:43:30 Beijing: full MCP project regression PASS (379d7154b2024a66bebe9305efa3bd57; report crop-relocation-ac1f1440/full-crop-monitor-results.txt in the isolated output). Validated exact crop-monitor build SHA-256 14767334F3C4D7DEB013303C3960D5485D60E9E53C9F2E234602189F12911CDD (protocol, edit, revision, Undo, save, reopen, export).
- Then added Mac-style Enter to Apply alongside Esc cancel. Opening a second crop, edit shortcuts and timeline selection no longer replace the draft target; the playhead stays inside its selected occurrence. Canvas Layout can locate the closest recording if the playhead is on inserted nonrecording media.
- 22:43:44 Beijing: new WPF dialog suite PASS, artifact b02d945d76734185a6eeea00e15355c6 and crop-keys-results.txt; newer binary SHA-256 9333E0B7C0A496F5A0EDC3453403CB99AC9D7673F6F34BEF4E6FAE8C3775A5B5. Verified Enter, crop target pinning, Esc and MP4; this exact newer binary had the WPF targeted suite only. No daily release replaced.
- Next: compare Mac recording-library source-specific crop entry and Windows route. Reuse the crop transaction for eligible placed sources without targeting an unrelated timeline cut, and test duplicate media bytes with two distinct recording IDs if a behavior gap is confirmed. Physical Mac comparison still separate.


## 2026-12-09 Timeline seam recovery, crop inheritance and timed media
- Compared fixed Mac: split/ripple preserve per-occurrence crops; gap restoration takes the preceding occurrence crop (first occurrence for leading gap), and overlay videos split at the insertion instead of borrowing new source frames. Windows already preserves crop fields and refuses merges that would erase differing authored crop; retain that safeguard.
- Insertion now leaves a real gap in independent video overlays with preserved layer order and continuous source offsets. Ripple deletion now advances independent video/audio starts when the edit consumes their head, and reduces the consumed audio fade-in. Windows timeline attributes accepted actual black/red gap playback, export, crop scope, save/reopen and one-step undo, run 697c80b9df614fa7a5e5ea6d064ed60b.
- Full MCP after these changes: PASS run 18fbf59b6c064146a4cc7db31e564745, isolated report crop-relocation-ac1f1440/full-crop-seam-results.txt, SHA-256 849C7FA6C6E5F3A88F826E04440CE30953951355FC07B77151DAF294625C5BDA.
- Added a separate follow-on change: moving just one source edge at unchanged speed reuses the same timed-gap/deletion behavior. Prior full PASS does not apply to this last patch. Dedicated timeline suite started at 23:00 local; read crop-relocation-ac1f1440/crop-trim-results.txt upon completion.


- Follow-on trim verification: Windows timeline attributes test PASS, artifact 0a90cf5bd4ce463ca559f1db8f7cc780, crop-relocation-ac1f1440/crop-trim-results.txt; latest binary SHA-256 264DFADCF735CCE1932FE5BF28FBFE29B6FE1F143F4E162FF343B3202173C70B. Both single-edge extension (video overlay stays out of new material) and trim (source seek forward) passed while preserving source/occurrence crop, plus save/reopen and actual seam MP4. Untested: combined speed+two-edge edit on this changed path uses unchanged original remap; real Mac project/reference still unavailable.
- Next: inspect existing detached overlay audio transfer test (VerifyOverlayAudioDetach already checks untouched track identity). Add, if missing, an edited/padded detached-track stress case with actual audio at start and tail after B-roll transfer, save/reopen and playback/export. Do not repeat already-covered untouched round-trip.

## 12 月 10 日分离音轨跨轨回归

- 当前隔离构建完整 --mcp-project-test 退出 0，新报告 PASS，运行 a5823bdf66af4a57a8015c8a4b226525，两个二进制前后 SHA-256 一致。初次使用更深的测试目录在 audio_export 返回通用错误。使用同一二进制从较短的隔离路径复跑通过，未确认初次错误的底层原因。
- DogSC.Windows.exe SHA-256 8DB787BFB0DB4078611149AF8D278D78379D654A3E2895EB3DF882BABAB008EA
- DogSC.Mcp.exe SHA-256 D6159AECB842ED601E77666AC46CA462D65F066486BB10819D4EBE8A7786653B
- mcp-project-results.txt SHA-256 4CF4FCBF7A5FC4295DEB3D19FC06782B58423219C14A752BD4C7D746FD6DFFB7

## 分离音轨跨角色重新关联回归

- 同一构建完整 --mcp-project-test PASS，退出 0，运行 c9c71f9893954dffa8a2df742e231295，两个二进制指纹前后一致。下一批核对越界分离音轨在后续裁剪时的保留规则。
- DogSC.Windows.exe SHA-256 9E33104960637A39FA8B04A19F3D07C41A9D8C5DFC6B7ABDF484419C492D9AC5
- DogSC.Mcp.exe SHA-256 B26543A48CD495885BB5D653F17E3942BB6CEBC7CA968936016D59FC85740ADF
- mcp-project-results.txt SHA-256 29980C455979EB1F604BB0BA3A745EB5447B5AF8887CF753B01708519C282A33

## 越界分离音轨的后续裁剪回归

- 同一隔离构建 --mcp-project-test 新报告 PASS，退出 0，运行 84ed712269e749698623019b8a920661，两程序前后 SHA-256 一致。下一批对照 Mac 的 remappedTimed，核对主轨片段重排对越界音轨的影响。
- DogSC.Windows.exe SHA-256 2E0EBDE051023F1B72FE459F65544171967B904DAFAE76D56361AC4EE7A00A66
- DogSC.Mcp.exe SHA-256 FC2AC153E0B01F6248DDA1F6EA3DB1832DC4CCBAA0AFB168861AFB96F1A794AD
- mcp-project-results.txt SHA-256 2FEF91784B716D7E4438E135A478F4738E745E89D7DFC52270650D834DCF603B

## 主轨重排后的分离音轨回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 32bdc55fec384d7daee4cc91a065d146，两程序前后 SHA-256 一致。下一批按同一 Mac 重排规则核对普通配乐与音效。
- DogSC.Windows.exe SHA-256 C99088196EDB7C8D92FF58FF81C5F870473A60248BC219C3073ED52A9FB6C664
- DogSC.Mcp.exe SHA-256 46B3305BC6588E2472A6D9C9964E870EE3B55FCAE668D3BB987D019B705FE62D
- mcp-project-results.txt SHA-256 1A954D767A1F496A5C234EF98020E36A6E855008ED2FD87C24EC1C13175D82E3

## 主轨重排配乐与音效回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 17b9abbf0de64565a48be7aab6158fcb，两程序前后 SHA-256 一致。下一批核对主轨重排对叠层视频和绑定音频的影响。
- DogSC.Windows.exe SHA-256 3D1062E451F8FEFE1BDDBF08CF265CF9C312ECF2350AA7C9AB5B4D59AA3AD43C
- DogSC.Mcp.exe SHA-256 2AC8F7B6019464FC56412CB474DBB0E06C1B28D2AE676177A4548A1ECD92F2E3
- mcp-project-results.txt SHA-256 FDE6A5C890E27201EC1BF16213B0F40DCD707D1E0DD2A209D071F526D950552E

## 主轨重排叠层视频与音频回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 28898e2031964779906953f0cbf209d2，两程序前后 SHA-256 一致。下一批核对叠层 HTML 动效和其音效在主轨重排后的行为。
- DogSC.Windows.exe SHA-256 3DCB9AAB2E5259E3E808CD8F8CE8FF650D750AEB2BB528AEF02577A3ECB16026
- DogSC.Mcp.exe SHA-256 F1A62D6E1BFEAF9CECBEC569A1F6376CD2571F3CDEB1BB770496DA231829B149
- mcp-project-results.txt SHA-256 D35D219F261C69C5D3192935A26489B9224DE266A12A5E2C34EF9BC3CAB0D498

## 主轨重排 HTML 叠层回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 ce5d49253a59487eb48906808007fe5d，两程序前后 SHA-256 一致。下一批核对主轨重排时独立贴图和字幕的起点归属。
- DogSC.Windows.exe SHA-256 6CC27D542C7B0F615B4CD2BB943BF8C020A78482180E4CC4CD051C296F48D7E5
- DogSC.Mcp.exe SHA-256 F0CDA63602520CE69CE7103647547CBC6BE6738172D77E0330FB80BB50B5125B
- mcp-project-results.txt SHA-256 9F6DA2A211106EAAC8AE8F99E9DB471D4A0339C58A420CC8B7924505FEC1A9D8

## 主轨重排独立贴图回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 2185e21f56a44380840a7c7d6d250267，两程序前后 SHA-256 一致。
- DogSC.Windows.exe SHA-256 1875AA02ACF65C1EC78AAB89AF90FDD49B6C54321BDF9AF277A4B3D4E29E763F
- DogSC.Mcp.exe SHA-256 2C9918C58FD4CE9DBE443041E0BE4825F96A57EC1A4122FE14AEFDBF59AC519E
- mcp-project-results.txt SHA-256 B3AB97B67958EE804808BFB3B2832376F62915526AB31BA82237582A149390B4

## 主轨重排字幕回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 672a7599b4ec425b9fc4b39d4cedf5b7，两程序前后 SHA-256 一致。下一批核对叠层柔化与聚焦随主轨重排的规则。
- DogSC.Windows.exe SHA-256 074A6384D8A58FD513A0E4BB00E35BACF5AB19C7D29348F03F13B75E03CA1ACD
- DogSC.Mcp.exe SHA-256 B77180A01A49F8613C0F77F34000AE224E0EBB566B8005C4FCF7763DF35919B1
- mcp-project-results.txt SHA-256 C051BFB663811E963804DF8A831E69FAAB9C518D630F8075D8AE86406EF7134B

## 主轨重排柔化与聚焦回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 0eeb2bb304154161900deaeba436fa9b，两程序前后 SHA-256 一致。下一批核对主轨重排时运镜、主画面运动及摄像头运动的 Mac 时间窗口。
- DogSC.Windows.exe SHA-256 9B73F24809B2DDB9C3F3CD92A09B410E85E49E20E3B868D750B98497C31355BD
- DogSC.Mcp.exe SHA-256 AF9D6EFB3A2D5F91981447F086820C0EA0CC048CF1AFD6EAEFABC02928DFFFCD
- mcp-project-results.txt SHA-256 37D7B347FC2E200956410C01F81AB64A7A77EB2F096EC8D48A1D359279CCAFD3

## 主轨重排手动缩放回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 4db3652f55764ab7a9d7cfdde748c19c，两程序前后 SHA-256 一致。下一批核对主画面运动和摄像头运动的过渡规则。
- DogSC.Windows.exe SHA-256 E06D8C59B214279AB969DA454F97C23BA092522CD128C152DA1C59C7F71BEF35
- DogSC.Mcp.exe SHA-256 D353D2F2C4403A6477DAEBCE8C0946B2846DB1DDC65B017045B3C99B2CFE8ED4
- mcp-project-results.txt SHA-256 E95F212E5A070068789D0E5A42A572C17A8D63F7208B315957FA62F0EB5A1935

## 主轨重排主画面运动回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 d4af3978591e47a3bd52e2a152dc6771，两程序前后 SHA-256 一致。下一批处理主轨重排后的摄像头运动。
- DogSC.Windows.exe SHA-256 8B0EE6581D60605577F88EA5C5AEC7EB2E7CB28002B345E20E24284184930863
- DogSC.Mcp.exe SHA-256 848E2114E91107A14922B65F7FCE68B1B7C7A2AF0A0F22A574C8156E423A2672
- mcp-project-results.txt SHA-256 C5125E868BE430146A5AFE7DE024C452061E1ECC5E2161B876D585EB1235415C

## 主轨重排摄像头运动回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 04450ca4e64c478ba1da9c4d368aed46，两程序前后 SHA-256 一致。下一批核对手动缩放的原始进退场意图如何在重排后保留与恢复。
- DogSC.Windows.exe SHA-256 929FCB3AF39828928B112D13860D14DA420801FCAF4AAE48D5D23B960BD28FE5
- DogSC.Mcp.exe SHA-256 006323B81F1E0E4E05A2534605569EA356B37CFA4F55707BACAEB1602F01AB11
- mcp-project-results.txt SHA-256 C8445D5BFF2490AD9787820CB478148033A65EF15FB1EAD546F8845B8B8A7C0F

## 手动缩放原始过渡时长回归

- 同一隔离构建 --mcp-project-test PASS，退出 0，运行 66a479b7f8a64600bf495b926cccd4b9，两程序前后 SHA-256 一致。下一批核对缩放分割与波纹裁剪如何保存过渡进度。
- DogSC.Windows.exe SHA-256 F2BAC7EA985DAA9DAD91E1C675A679B98710805300D83B2FF649CCB430F2844A
- DogSC.Mcp.exe SHA-256 1CF09305AFEAD25175F16B84D0629484721ADB8FA46D698CAE11F70055118371
- mcp-project-results.txt SHA-256 EB5B532F51CF77FF89A78D880B045907F89EE6CCC7129D96BCA920CC8B120DF8

## 已打开工程的项目素材重新关联

- 隔离构建 `Windows/bin/parity-local-build/media-relink` 的专项 `--project-media-relink-test` 和完整 `--mcp-project-test` 均 PASS / 0。完整运行 `53abbbd924814372a19bcb0124c30388`，含原生视频选择框的独立实测见 [工作状态](WORK_STATUS.md)。证据来自 Windows 合成项目。
- DogSC.Windows.exe SHA-256 `3171973856E48DB45F8AE1DFE6B033648696220F6FE3AA365175EF804A83B735`
- DogSC.Mcp.exe SHA-256 `8CC166E6BF1D6642F3E97C80E1B9E2B2B21EE713E49A53647673BB7FF68C791C`
- full-mcp-project-results.txt SHA-256 `03797759592C855402005AB1FE5A15144F7EA1E588E34B16922BBF85B6FD9D96`

## 项目素材缺失时受限重开

- 隔离构建 `Windows/bin/parity-local-build/media-recovery-final` 专项 `6889247bdff841a8bc9f99be79bc3104`、完整 `--mcp-project-test` `4d126780b5f94617987830300b731eeb` 均 PASS / 0。修复后的 MP4 抽样解码画面和完整 PCM 与缺失前一致。
- DogSC.Windows.exe SHA-256 `A33742A05AB4705370C7AB6FD67C277ED5E22C571A4FD57B7D36310D1982FCA4`
- DogSC.Mcp.exe SHA-256 `6E4EDE77DD02941737201668853760BACF3C289AA457A5F47D19F30ABE7BA4C4`
- full-mcp-project-results.txt SHA-256 `52C1C4C5376716A892D1486DAEADF573D2670FA49EADC8D82FE21EBD09D35FB2`

## HTML 动效素材重新关联

- 隔离构建 `Windows/bin/parity-local-build/motion-relink` 的 `--project-motion-relink-test` 运行 `9a7e48e3b6694f8e971240dddcc26b0a` 和完整 `--mcp-project-test` 运行 `e44be0fa21a445b9bff187c3f671df25` 均 PASS / 0。Windows 合成工程验证主轨和叠层的新画面、作者元素编辑及 930 Hz 手动伴音。
- DogSC.Windows.exe SHA-256 `1EC5927CEA43779D059DC3189E0C22E9728D53B3595E06CA8168EDA80C7557C2`
- DogSC.Mcp.exe SHA-256 `59E3A8A1C234FD50BA017F789B861AC9B77FF39B6D022C68275031A8EA726EAB`
- full-mcp-project-results.txt SHA-256 `F898C3C4A773074E8246A2A9D01831C6FA0A5D52BE816D92C980C1A77B06863F`

## HTML 动效声明参数检查器

- 隔离构建 `Windows/bin/parity-local-build/motion-parameters` 的专项 `b0bb3410e45f4fcf9fb3cf3c0c8a268f`、完整 `--mcp-project-test` `68329f08a25740d1b2e5b660b84d84f6` 均 PASS / 0。专项覆盖原生检查器、撤销、保存重开、WebView2 和 MP4 解码采样。
- DogSC.Windows.exe SHA-256 `E19D01A2B1226F618050CCC81DE7FE42B4F0572B8A1719EA3D813C7EBF45CD0F`
- DogSC.Mcp.exe SHA-256 `3686D973AC5BBDCF9E1F9A3A8AA49B01544299F9A40E626754361093BAC41166`
- full-mcp-project-results.txt SHA-256 `42BDA50101E0AA0CF3B76CBA3F2B58D4B68691FACFB8F6F9444B764F10CC8DDC`

## 叠层 HTML 动效恢复模板

- 隔离构建 `Windows/bin/parity-local-build/motion-template` 的专项 `cb08d7cf50a24b98bceffe6db02f99a0` 和完整 `--mcp-project-test` `170ef65a909f4c33bab1849b7200fdac` PASS / 0。验收覆盖 2× 播放及成片尾部收边、无时长声明的对照、一步撤销、保存重开和导出的伴音与相机槽。
- DogSC.Windows.exe SHA-256 `7A1CAD619C2552F21DA410BB7E64DA2588F66F51E22B3BEA0FD19817B229B99F`
- DogSC.Mcp.exe SHA-256 `A4481A0A0D1598DD28B475C06004A3BD9F2378348E0BE96F790E5181C1800A19`
- full-mcp-project-results.txt SHA-256 `886A29E741895253E81F556201A6EA485DFBE9189199F7789FDACDCAA33278B5`

## 叠层 HTML 动效布局与音量

- 隔离构建 `Windows/bin/parity-local-build/motion-layout` 的专项 `8c7e651bc56a4e9487a1aa59286240bd`、完整 `--mcp-project-test` `858dcbe6effa43dba396fa97a338574c` PASS / 0。验收覆盖 WPF 控件、撤销、工程保存重开和导出 MP4 的像素与音频。
- DogSC.Windows.exe SHA-256 `8A927A129716BB7F22A644CCF06A74F8236DC994F4EB5A2D1B22166DBD087C91`
- DogSC.Mcp.exe SHA-256 `60082B9B95503D138A86EB4FE5525DDF406A51542758EE856C413D2737BA7281`
- full-mcp-project-results.txt SHA-256 `A249E5EE0347D2A84FBAF3D08A2171F01C6885708BE17A3068E45AA8C36347F5`

## 叠层 HTML 动效手动删除

- 隔离构建 `Windows/bin/parity-local-build/motion-delete` 专项 `3b6c258089e84b3aad69f7a4402d858d`、完整回归 `6e6fd27a3496419ca3ecb89bf925703a` 均 PASS / 0。验过两个删除入口、共享素材、撤销、保存重开和 MP4。
- DogSC.Windows.exe SHA-256 `87DB34662108E90DC0BB63C31768FE1BC99CF55EC344968A64AA59682DA8DC0F`
- DogSC.Mcp.exe SHA-256 `559C2901800E6E27BF332BE9499C083C7814F7C44D166A29A95B146CF2F2BB1B`
- full-mcp-project-results.txt SHA-256 `6F2DFD4661ED255B62FD862D8C579258FB89FC336C8E11B05B340AA7FA7F8FCF`
