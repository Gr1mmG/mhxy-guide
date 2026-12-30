# 灵光宝匣计时 V7：代码位置与功能目录

- 记录时间：2026-12-31
- 项目目录：D:\project\mhxy-guide
- 当前用户测试版本：`.local/timer/bin/MhxyTimer-v7.exe`
- 本次更新：已移除早期浏览器计时实现，保留独立 EXE、源码和底层识别能力。

## 1. 目录总览（当前实际存在）

```text
mhxy-guide/
├─ server.mjs                         只提供攻略 HTTP 服务及数据接口
├─ docs/architecture/
│  └─ shared-monitoring-engine.md     后续统一 EXE 与公共监控引擎的设计记录
├─ tools/timer/                       新计时工具的完整源码模块
│  ├─ desktop/                        Windows 独立 EXE
│  │  ├─ Program.cs                   程序入口、单实例、模板加载、自测
│  │  ├─ TimerCore.cs                 角色 ID、计时数据和持久化
│  │  ├─ TimerForm.cs                 主浮窗、布局、鼠标交互、提醒、设置
│  │  ├─ VisionMonitor.cs             自动监控线程、身份确认、识别事件、诊断
│  │  └─ build.cmd                    C# 编译及模板资源嵌入
│  ├─ vision/                         截图与图像匹配底层
│  │  └─ WindowVision.cs              窗口枚举、截图、区域识别、模板匹配
│  ├─ templates/                      识别模板（不需要运行时额外复制）
│  │  ├─ 652x543.png
│  │  ├─ 812x663.png
│  │  └─ 1036x831.png
│  ├─ README.md                       使用说明与各版本变更记录
│  └─ docs/
│     ├─ original-analysis.md         原工具分析和参照行为
│     └─ module-map.md                本文档
├─ .local/timer/                       本机构建文件（Git 忽略）
│  └─ bin/
│  │  ├─ MhxyTimer.exe                早期构建文件；重新默认编译才会更新
│  │  ├─ MhxyTimer-v2.exe … v7.exe     历史独立构建
│  │  ├─ self-test.log                桌面测试结果
│  │  └─ layout-preview*.png           合成角色的界面测试预览
└─ 灵光宝匣计时/                       用户提供的原工具，仅作分析参考（Git 忽略）
```

桌面 EXE 状态不保存在这棵源码目录内，实际位置见第 4 节。各 EXE 是由同一套当前源码构建的历史二进制快照，不是七份不同源码。

## 2. Windows 独立 EXE：按功能找代码

| 功能分类 | 主要文件 | 职责 / 入口 |
|---|---|---|
| 启动与构建 | desktop/Program.cs、build.cmd | Main、单实例 Mutex、嵌入模板、Windows 自带 C# 编译 |
| 游戏窗口发现 | vision/WindowVision.cs | FindGames、Describe、ReadTabs、InFront、SameSnapshot |
| 角色身份 | desktop/VisionMonitor.cs | TryIdentity：服务器 + 数字 ID；ChooseWindow 选多开窗口 |
| 标签名称读取 | desktop/VisionMonitor.cs | TabAccessibility：读取标准 Windows 标签辅助功能；失败则逐个确认 |
| 图像采集 | vision/WindowVision.cs | CaptureForeground、Capture：前台可见截图、后台 PrintWindow |
| 图像匹配 | vision/WindowVision.cs、templates/ | Matcher.Analyze：文字条区域、模板裁剪、多尺度、宽区域回退、帧复用 |
| 自动识别调度 | desktop/VisionMonitor.cs | Run：窗口轮询、角色稳定确认、采集前后核验、DetectionGate 双帧确认和去重 |
| 计时与剩余时间 | desktop/TimerCore.cs | Observe、Start、Reset、ResetAll、Remaining、SetDuration |
| 角色显示排序 | desktop/TimerCore.cs、TimerForm.cs | SyncTabOrder、SyncCardOrder；排序不改角色 ID 或计时截止时间 |
| 界面与适配 | desktop/TimerForm.cs | 暗色无边框窗、SizeCards、ToggleSettings、EnsureFiveRolesFit、独立纵向滚动 |
| 鼠标操作 | desktop/TimerForm.cs | HandleRoleClick：左键记录、右键清除、Shift+右键移除；全清直接执行 |
| 窗口控制 | desktop/TimerForm.cs | FrameHit、DragCaption、穿透及恢复热键、置顶、透明度、自定义控件 |
| 到期提醒 | desktop/TimerForm.cs | Render 检测倒计时结束、播放系统提示音、角色状态颜色 |
| 设置与持久化 | desktop/TimerCore.cs、TimerForm.cs | TimerState、Save、RestorePanel、SavePanel；冷却时间、透明度、窗口位置和设置展开状态 |
| 诊断 | desktop/VisionMonitor.cs、TimerForm.cs | Observation、SaveDiagnostic、ShowDiagnostics；角色、匹配分数、帧率、耗时、采集模式 |
| 回归测试 | desktop/Program.cs、TimerForm.cs | SelfTest、VerifyFiveCardLayout、VerifySettingsCollapse、VerifyShortCollapse、VerifyDirectActions |

### 主要调用链

```text
Program.Main
  ├─ TimerCore（加载本机状态）
  ├─ 加载 EXE 内嵌的模板
  └─ TimerForm（界面线程）
       ├─ VisionMonitor（后台监控线程）
       │    ├─ WindowVision：发现/描述窗口、获取标签索引
       │    ├─ TryIdentity / TabAccessibility：角色确认、标签名称
       │    ├─ WindowVision：采集当前有效游戏画面
       │    ├─ Matcher：匹配宝匣提示文字
       │    └─ DetectionGate：确认后发布 Observation
       ├─ OnObservation：转回 UI 线程，按 ID 调用 TimerCore
       ├─ TimerCore：记录冷却、排序、写入本地状态
       └─ Render：更新角色显示，触发到期提醒
```

手工左键、右键和全清不依赖图像识别，可在监控不可用时继续使用。自动识别只识别选定窗口的当前有效角色，不代表已经实现所有后台角色同时采集。

### V7 功能目录

- **计时**：自动识别宝匣提示、手工记录、清除、全清、调整冷却分钟数、到期状态和声音提醒。
- **角色**：ID 隔离、自动加入角色、手工添加角色、标签顺序同步、移除后识别并恢复对应位置。最多保留 32 个角色；默认五行完整显示，更多角色按需要纵向滚动。
- **浮窗**：无边框暗色风格、拖动/边缘缩放、位置尺寸记忆、设置展开/收起、置顶及透明度。
- **穿透**：独立的关闭穿透控件，以及 Ctrl+Shift+F10 恢复热键。
- **诊断**：监控状态、候选窗口、窗口尺寸、标签位置、匹配分数、前后台、采集 FPS 和耗时；用户主动操作时才保存近一帧检测图。
- **可靠性**：角色切换稳定确认、采集前后身份一致性检查、双帧确认、持续可见提示不重复触发、冷却中自动识别不延长现有计时（手工记录可覆盖）。

## 3. 当前构建及测试入口

在项目根目录运行（关闭同名正在运行的 EXE 后重建）：

```powershell
tools\timer\desktop\build.cmd MhxyTimer-v7.exe
```

输出：`.local/timer/bin/MhxyTimer-v7.exe`。模板嵌入 EXE，独立版不需要 Node.js、网页服务器或额外的识别助手。

```powershell
$p = Start-Process -FilePath ".\.local\timer\bin\MhxyTimer-v7.exe" -ArgumentList "--self-test" -Wait -PassThru
$p.ExitCode
Get-Content .local\timer\bin\self-test.log

```

现有 V7 的离线自测日志全通过；实际游戏的背景采集、匹配与标签读序仍需实机验证。

## 4. 数据与 Git 管理边界

| 数据 | 位置 | Git |
|---|---|---|
| 桌面角色、计时及设置 | %LOCALAPPDATA%\MhxyTools\Timer\state.json（同时保留 .bak） | 不提交个人运行数据 |
| 主动保存的检测帧图 | %LOCALAPPDATA%\MhxyTools\Timer\diagnostics\frame.png、region.png | 不提交 |
| EXE、测试日志、预览图 | .local/timer/bin/ | 忽略 |
| 新工具源代码、模板和文档 | tools/timer/、docs/architecture/ | 应由项目版本管理 |
| 原始用户提供的工具 | 灵光宝匣计时/ | 忽略 |
| 攻略数据、攻略图片 | data/、images/ | 与计时运行状态分离 |

本次检查时 tools/timer/ 与 docs/ 尚未被 Git 跟踪；源码及文档已保存在项目目录，但本次未提交或推送。不会将历史 EXE、个人计时状态或原工具加入版本库。

## 5. 未来架构的复用边界

后续做独立监控模块时，优先抽离 WindowVision.cs 和 VisionMonitor.cs 中的窗口、身份、截图、识别调度与诊断能力到规划中的 shared-monitoring/，共用一个采集循环。TimerCore.cs 与 TimerForm.cs 仍为计时业务，模板仍按业务管理。

详细初版计划参见 [共享游戏监控引擎架构](../../../docs/architecture/shared-monitoring-engine.md)。当前未创建规划目录，未移动或重命名独立 EXE 源码，保证构建路径与现有 V7 兼容。