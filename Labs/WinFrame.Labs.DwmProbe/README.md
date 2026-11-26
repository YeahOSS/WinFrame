# DWM 可用性探针

纯 Win32 诊断工具（无 WPF、不引用 WinFrame），用一个可见顶层窗口 + 200ms
轮询观察 DWM 运行时可用性：

| 观测项 | 用途 |
| --- | --- |
| `WM_DWMCOMPOSITIONCHANGED` 等消息 | Win8+ 官方称该消息不再发送，异常态是否仍到达 |
| `DwmIsCompositionEnabled` | 合成可用性是否随 DWM 进程重启翻 FALSE |
| `DwmExtendFrameIntoClientArea` | 是否复现 `0x80263001`（WindowChrome 崩溃码） |

## 运行

```bat
:: 只观察（默认 40 秒）
WinFrame.Labs.DwmProbe.exe

:: 观察 40 秒，第 5 秒自行结束当前会话的 dwm.exe（触发重启窗口期）
WinFrame.Labs.DwmProbe.exe 40 5
```

参数：`[总秒数] [结束 dwm 的秒数] [wait]`。第二个参数缺省/0 = 不碰 DWM。

退出行为：交互式控制台（手动运行 / Demo 入口 / 双击 exe）在结束前等待按
任意键，日志不会一闪而过；stdin/stdout 被重定向（脚本/管道）时不等待，
保持可自动化。第三个参数 `wait` 可强制等待。

Demo 主窗「Labs」区也有入口，固定以 `40 5` 启动（点击 5 秒后重启 DWM）。
从 Demo 以 ShellExecute 方式启动时系统会为控制台程序分配窗口；若被继承
句柄启动而无控制台，探针会自行 `AllocConsole` 兜底，日志始终可见。

> **副作用**：结束 dwm.exe 会让桌面闪黑一下（通常几百毫秒），系统会自动
> 重启它，所有窗口重绘。只结束**当前会话**的 dwm.exe；多会话机器不会波及
> 其他会话。权限不足时输出 `kill failed`，此时改由任务管理器手动结束。

## 实测记录（Win11 26100）

| 相对时刻 | 观测 |
| --- | --- |
| 0 | 稳态：`DwmIsCompositionEnabled`=TRUE、扩帧 hr=0 |
| +5.2s | 结束 dwm.exe |
| +6.02s | 收到 `WM_DWMCOMPOSITIONCHANGED` |
| +6.03s | `DwmIsCompositionEnabled` 翻 FALSE（与消息几乎同时） |
| +6.15s | 扩帧失败 `0xD0000701` → `0x80263001` |
| +6.37s | DWM 重启后再发一次 `WM_DWMCOMPOSITIONCHANGED`，API 回 TRUE |
| +7.39s | 扩帧恢复 hr=0，并收到 `WM_DWMCOLORIZATIONCOLORCHANGED` / `WM_DISPLAYCHANGE` |

结论见 [Docs/dwm-appearance.md](../../Docs/dwm-appearance.md) 的「合成状态
变化与 DWM 不可用」：消息与 API 同步翻转，「设计上不可禁用」与「运行时
瞬时不可用」并存；恢复时系统必发第二次消息，库的异步重放据此收尾。

## 构建

三档（net30 / net6.0-windows / net8.0-windows）均参与，无 WPF/库依赖；
产物与其它 Lab 同落 Demo 的 bin（按 TFM 分子目录），也可直接在命令行运行：

```bat
WinFrame.Demo\bin\Debug\net8.0-windows\WinFrame.Labs.DwmProbe.exe 40 5
```
