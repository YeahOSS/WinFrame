# 窗口过渡动画：附加属性 × 双后端

给任意 WPF 窗口挂上过渡效果（显示 / 隐藏 / 关闭 / 最大化 / 还原 / 最小化），
**不侵入窗口类**：一个附加属性即挂载，与窗口类型无关（`SystemWindow` /
`ChromeWindow` / 原生 `Window` 均可）。

本实验是主线 `WindowBase` 动画特性的不侵入重建版：能力按「库提供舞台、
效果外置」设计，Lab 不内置任何具体效果。

## 问题与选型

为什么不用 `AnimateWindow`：

| 障碍 | 依据 |
| --- | --- |
| roll/slide/collapse 靠抓窗口位图 | 要求窗口过程响应 `WM_PRINT`/`WM_PRINTCLIENT`；WPF 客户区由 D3D 渲染，不响应 → 动画期间空窗 |
| 官方劝阻带阴影窗口 | 全窗带 DWM 阴影，动画会 jerk |
| 只覆盖显示/隐藏 | 状态切换无论如何要另建一套，没有理由同一件事走两条机制 |

同理 `PrintWindow` 抓不到 WPF 客户区内容，关闭动画也不能靠位图快照——
**内容源一律走 DWM 合成器层面的缩略图**。

## 形态

```csharp
WindowTransitions.SetShowTransition(window, effect);
WindowTransitions.SetCloseTransition(window, effect);
WindowTransitions.SetHideTransition(window, effect);
WindowTransitions.SetStateTransition(window, effect);     // 最大化 / 还原
WindowTransitions.SetMinimizeTransition(window, effect);
WindowTransitions.HideWithTransition(window);             // Hide 需显式接管
```

挂载点全部走公开面，主线零改动：

| 时机 | 挂载点 |
| --- | --- |
| 显示 | `WM_SHOWWINDOW`（wParam≠0，尚未合成） |
| 关闭 | `Closing` 取消本次关闭，动画播完再关 |
| 最大化 / 还原 / 最小化 | `WM_SYSCOMMAND`（`SC_MAXIMIZE`/`SC_RESTORE`/`SC_MINIMIZE`） |
| 隐藏 | 显式 API（`Hide()` 非虚、无拦截点，见下） |

每个窗口一个引擎实例，效果定义（`WindowTransition`）给 `Storyboard`（XAML 主推）
或代码回调，二选一；缓动常用 `AccelerationRatio` / `DecelerationRatio`
近似——net30 档没有缓动函数（.NET 3.5 才引入）。

## 两条呈现后端

| | 画面后端（Surface） | 几何后端（Geometry） |
| --- | --- | --- |
| 做法 | 幽灵窗承载 DWM 缩略图，改 opacity / rcDestination | 逐帧 `SetWindowPos` 改真实窗口矩形 |
| 窗口几何 | 过渡期间不变 | 每帧都在变，**内容实时重排** |
| 可动画量 | 透明度、相对矩形（位移/缩放） | 只是曲线（起止矩形由系统取） |
| 默认时机 | 显示 / 隐藏 / 关闭 | 最大化 / 还原 / 最小化（`Auto` 按此分派） |

画面后端的核心链路：

```
源窗口 ──DwmRegisterThumbnail──> 幽灵窗（LAYERED|TOOLWINDOW|TOPMOST|NOACTIVATE|NOREDIRECTIONBITMAP）
源窗口 ──DWMWA_CLOAK──> DWM 停止合成它（可见性/焦点/Z 序/任务栏按钮全不动）
每帧   ──DwmUpdateThumbnailProperties(opacity, rcDestination)──> 只改属性，不碰像素
```

**几何基准必须取 `DWMWA_EXTENDED_FRAME_BOUNDS`**：`GetWindowRect` 对 DWM 窗口
多含一圈不可见调整边框，直接拿它定位幽灵窗/取缩略图源，动画终态会比真实窗口
大一圈。做法是视觉边界定位幽灵窗，再按两者偏移裁剪 `rcSource` 取掉那圈。

`FrameArea` 用相对坐标（0–1）而非像素：效果常写成 XAML 静态资源，那里拿不到
运行时尺寸；幽灵窗几何是物理像素、XAML 数字是逻辑像素，绝对坐标在非 100% DPI
下会错位。

## 关键结论（全是实测踩出来的）

### 状态切换必须在动画**开始前**做

放到收尾做无效：那时几何已被动画送到终态，系统见「无需变化」跳过框架更新，
DWM 的圆角/阴影判定永远停在上一个状态（还原后丢圆角阴影，拖动才恢复）。

切换会让几何瞬移，用三层压住：`WM_SETREDRAW(0)` 冻结 → 幽灵窗顶替呈现 →
cloak 源窗；`DefWindowProc` 切状态并读回终点后，拉回起点、**仍 cloaked 时**
解冻 + `RedrawWindow(RDW_UPDATENOW)`，再撤幽灵窗、显式解 cloak。

> 解 cloak 必须显式做：`GhostWindow.Dispose()` 有意不解（退场要靠 cloak 保持
> 到窗口销毁），漏了窗口会一直停在「不合成」状态——表现为最大化后整个消失。

### 最小化在动画**结束后**才生效

先最小化的话窗口几何就没了，无从逐帧驱动。顺序是：动画飞到任务栏块 → 建顶替
幽灵窗 → 几何还原成动画起点 → 延迟一帧（等 WPF 布局+渲染，否则任务栏预览
抓到压扁的内容）→ 真正最小化。

最小化目标取**任务栏几何近似**：按钮矩形无公开 API（Win11 任务栏重写后按钮
连 HWND 都没有，UIA 也只能按标题猜），故取任务栏内侧边上与窗口位置对应的
40px 块。不保证压在按钮上，观感即「飞向任务栏」。

三个防漂移的必守点（快速连点任务栏按钮可复现，缺一即逐轮失真）：

| 要点 | 不这么做会怎样 |
| --- | --- |
| 最小化前的正常矩形在动画**开始时**记录，还原收尾写回 `rcNormalPosition` | 逐帧 `SetWindowPos` 改写窗口的「正常位置」记录，还原缩到任务栏小块，逐轮变小 |
| 过渡中到达的状态命令**排队**（只留最后一个），跑完补执行 | 打断让窗口停在半途，半途几何被下一轮当起点，逐轮漂移 |
| 画面 / 几何两套帧回调**各用一个字段** | 共用时后注册的覆盖前一个，前者永远摘不掉，反复收尾 |

### 收尾顺序决定闪不闪

| 方向 | 顺序 | 理由 |
| --- | --- | --- |
| 入场 | 解 cloak → 撤幽灵窗 | 已完全重合，先让源窗回合成即无缝 |
| 关闭退场 | 撤幽灵窗 → 保持源窗 cloak → `Close()` | 幽灵窗已全透明；此刻解 cloak 会闪回一帧原尺寸 |
| 隐藏退场 | 先真正 `Hide()` → 再解 cloak | 反过来会在「已回合成、尚未隐藏」时闪回 |

### `Hide()` 不能自动生效

隐藏是唯一必须抢在发生**前**的时机：一旦隐藏，缩略图源失效（DWM 退回占位图）。
而 `Hide()` 非虚，`WM_SHOWWINDOW(FALSE)` 只是通知。唯一插入点
`VisibilityProperty` 的 Coerce 也走不通——要短路 `ShowHelper` 就得让 WPF 私有
`_isVisible` 为 false，而那同时等于告诉 WPF「别渲染了」，窗口表面被清空
（实测：空白窗口在渐隐）。故由 `HideWithTransition()` 显式接管。

## 已知限制

| 项 | 原因 |
| --- | --- |
| 缩放类入场四角露浅灰 | 缩略图无逐像素 alpha，源窗圆角外的透明区渲染成暗色；缩略图填满幽灵窗时不可见，一缩小就显形。`SetWindowRgn` 对 `NOREDIRECTIONBITMAP` 无效，内缩源矩形会连圆角一起裁掉 |
| 进出全屏没做 | 试过一版（几何后端 + `rcMonitor` 为目标），实测观感不理想，回退 |
| 最小化不精确压在按钮上 | 按钮矩形无公开 API |
| 过渡中用户拖拽未协同 | 应与 `SizeMoveState` 联动（拖拽立即打断），未接 |
| 像素级效果（溶解/粒子） | 缩略图物理上只支持仿射 |

## 运行

三档 TFM 全出 exe 到 Demo 的 bin（同 TFM 目录），主 Demo「Labs：窗口过渡动画」
按钮启动；也可直接运行 `WinFrame.Labs.WindowAnimation.exe`。

Lab 主窗口自己就是演示体：按标题栏的最大化/还原/最小化直接看几何后端
（下方色块随宽度流式换行，重排一目了然）；开出的子窗验证任意窗口可挂，
「隐藏 / 关闭」验证画面后端。