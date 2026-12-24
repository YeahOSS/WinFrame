# 启动定位修正（CenterScreen / CenterOwner）

## 现象

`WindowStartupLocation` 为 `CenterScreen`/`CenterOwner` 时，窗口落点偏移——混 DPI 环境（如 125% 主屏 + 100% 副屏）偏得最多。

## 成因

这是原生 WPF 问题，与窗口类型无关：

| 问题 | 上游 | 表现 |
| --- | --- | --- |
| 混 DPI 居中基准错误 | [dotnet/wpf#4127](https://github.com/dotnet/wpf/issues/4127) | WPF 在首个 DWM 帧前按**系统度量**居中，缩放基准取自启动显示器而非目标显示器 |
| PerMonitorV2 下 `Left/Top` 缩放错误 | [dotnet/wpf#4172](https://github.com/dotnet/wpf/issues/4172) | 清单声明 PerMonitorV2 后 Left/Top 读写换算错误 |

> Demo 清单声明 PerMonitorV2 正是为了让这两个问题可复现、修正可验证。

## 解法

双时点修正，全部按目标显示器**物理像素**计算：

```mermaid
flowchart LR
    A[SourceInitialized<br/>样式初始化后] -->|首修<br/>含混 DPI 微移| B[目标矩形]
    C[Loaded] -->|终修一次<br/>不再动 DPI| B
    D[WM_ENTERSIZEMOVE<br/>用户拖拽] -.终止修正.-> E[保留拖拽矩形]
```

- **居中参照与夹取一次判定**（`TryGetCenteringGeometry`）：

| 场景 | 居中参照 | 夹取边界 |
| --- | --- | --- |
| CenterOwner，owner 普通态 | owner 窗口矩形 | owner 显示器工作区 |
| CenterOwner，owner 最小化/最大化/无 | 退化为屏幕居中 | 同上 |
| CenterScreen，有 owner | owner 显示器工作区 | 同参照 |
| CenterScreen，无 owner | 光标所在显示器工作区 | 同参照 |

- **混 DPI 微移**：首修先偏 1px 写一记（逼 WPF 采用目标显示器 DPI），第二记才写精确矩形——#4127 的绕行。
- **夹取**：窗口比工作区大或居中后越界时收敛回工作区（CenterScreen 时参照与边界同矩形，夹取为 no-op）。

**边界**（不修正/早退的场景）：

| 场景 | 行为 |
| --- | --- |
| `WindowStartupLocation=Manual` | 不干预，`Left/Top` 归消费者 |
| 最大化/最小化启动 | 不修正——摆位归系统（WS_MAXIMIZE），挪动破坏其几何 |
| 全屏启动（`IsFullScreen=true`） | 首修照做（在 `EnterFullScreen` 之前，保存的还原矩形即居中位，退出全屏落回中间），终修跳过（全屏几何不许动） |
| 用户拖拽/调整（`WM_ENTERSIZEMOVE`） | 终止修正，拖拽矩形优先于居中 |

## 验证

`StartupPositionTests`：物理像素 ±2px 断言 CenterScreen 工作区居中、CenterOwner owner 矩形居中，ChromeWindow 类壳同修（定位在基座层，两型通用）。

## 已知系统现象：打开时首帧在屏幕左上角闪（Win11 24H2+）

> 现象发生在系统合成层（与 WPF 渲染、创建方式、定位修正无关）；**有对策但均需代价**（末段「对策与代价」）。记录于此以免后人重走弯路。

**现象**：新开窗口（居中类尤甚）偶发在屏幕左上角闪现一帧——形态为「初始创建几何 + 未渲染内容」（暗色主题下黑块、亮色下白块，矩形尺寸已是目标尺寸）。**录屏软件逐帧可见**（本机已逐帧确认）；但**低频连续采样容易漏采**——本库的 1ms 采样 / 进程内打点 / 全屏连续抓帧（约 30ms 周期）与外部帖楼主的 ffmpeg 120fps 均曾漏过，需逐帧核对或人工留意。

**归属与实测**（2026-12-23；本机 Win11 26100 = 24H2）：

| 对照 | 剥离的变量 | 结果 |
| --- | --- | --- |
| 库窗口（WPF） | — | 闪 |
| WPF 宿主内纯 Win32 窗（两段式 / 一步式；修正→显示延迟 0–300ms） | 创建方式、延迟 | 闪 |
| 非 WPF 进程（PowerShell）一步式原生窗 | 进程、WPF 渲染管线 | 闪 |
| Win10 虚拟机 | 系统版本 | **不复现** |

- 进程内打点（300+ 轮开窗）证明**窗口可见位全程无泄漏**——闪帧不在「窗口显示序列」里，而在**合成层（DWM 首帧）**；
- WPF 源码（`Window.cs` 的 `CreateSourceWindow` 文档注释）确认「`CW_USEDEFAULT` 创建 + 默认尺寸后 resize」是 **WPF 原生设计**，两段式非本库引入。

**对策与代价**（合成层现象的两条可用通道，均以观感交换）：

| 通道 | 效果 | 代价 |
| --- | --- | --- |
| **cloak 压合成**：句柄就绪起 `DwmSetWindowAttribute(DWMWA_CLOAKED, true)` 压住合成，首帧渲染完成后解除 | **确实无闪**（实测 cloak 期间不合成） | **丢打开动画**——WPF 首显连同其打开动画被消耗在 cloak 期间，解除只剩生硬出现 |
| cloak +「隐藏 → 隔帧 → 解除 cloak → 隔帧 → 显示」重播 | 无闪 + 动画重播 | **前台/激活抖动**——隐藏前台窗口会把前台甩给 owner（主窗标题栏连闪，实测） |

**已实测无效（勿再试）**：`DwmFlush`、显示前 cloak 一拍（set→reset 同拍）、显示前推几何（+1px 往返）、各档「修正→显示」延迟、一步式创建。

**外部佐证**：[Total Commander 论坛帖](https://www.ghisler.ch/board/viewtopic.php?t=84173)（2024-10～11）：纯 Win32 第三方程序用户报告同现象——Win10/23H2 不复现、同机其他程序也出现、疑为 24H2 引入；作者 ghisler 实测「改用 `SetWindowPos(..., SWP_SHOWWINDOW)` 直接给位置仍闪」「疑似与显卡速度相关」「平时被 buffering 掩盖」，最终**标记 Will not be changed（不修）**。

**结论**：Win11 24H2 起系统对新顶层窗口首帧的行为。应用侧**有对策但均需代价**（上表：cloak 压合成 → 丢打开动画；cloak+重播 → 前台抖动）——**本库按「保留打开动画」的取舍未启用**（2026-12-22 曾实现 cloak 方案，因动画/激活代价弃用），故当前无代码对策。若消费侧接受「无打开动画」，cloak 压合成是一条已验证可用的路径。
