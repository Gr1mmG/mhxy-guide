# 共享游戏窗口监听

`MonitoringEngine` 负责发现游戏窗口、确认当前角色、读取标签、截图和订阅调度。一个 Windows 进程内的多个功能共用同一个引擎实例。每轮到期的识别任务共用同一张截图，全部取消订阅后暂停查找窗口和截图。

## 接入

将这个目录下的 C# 源文件加入宿主构建，引用 `System.Drawing` 和 `Accessibility`。独立计时器使用现有构建脚本把这些源文件和模板一起编进 EXE。宿主在创建窗口前调用一次 `MonitoringEngine.InitializeDpiAwareness()`，并负责引擎实例的生命周期。

```csharp
using System.Diagnostics;
using MhxyTools.Monitoring;

// engine 由宿主传入，同一进程中的功能共用这个实例。
var subscription = engine.Subscribe(
    frame => frame.Image.Size,
    (frame, size) => {
        Trace.WriteLine(frame.Status.RoleId + " " + size);
        return 250; // 下一次采样的间隔，单位为毫秒
    });
```

功能关闭时调用 `subscription.Dispose()`。宿主退出时释放 `engine`。

- 第一个回调从画面计算结果。引擎在截图后和派发结果前核对窗口与角色，识别过程中切换角色时会丢弃该轮结果。
- 第二个回调接收已确认的结果并返回下次采样间隔。`frame.Status` 包含角色 ID、窗口句柄、当前标签和可取得的标签名，`frame.CaptureMode` 和 `frame.CapturedAt` 提供采集方式及时间。
- 可选的 `status` 回调接收等待窗口、截图失败等状态。`reset` 回调可在窗口失效、角色切换或识别异常时清理识别缓存及待确认结果。
- 回调在同一个采集线程上同步执行。按只读方式使用 `frame.Image`，需要在回调结束后使用图像时先复制。界面更新通过 `BeginInvoke` 等方式异步提交。

当前按窗口优先级选择一个游戏窗口，采集它的当前有效角色。计时 V7、科举查题和攻略监听均订阅这个引擎，各自运行的独立 EXE 拥有各自的实例。计时功能负责宝匣模板和诊断截图，科举查题负责题干 OCR 和题库匹配，攻略监听读取右侧任务追踪栏。科举和攻略使用同一个 Windows OCR 封装。
