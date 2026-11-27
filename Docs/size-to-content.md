# SizeToContent（窗口按内容自适应）

窗口设 `SizeToContent` 后尺寸由内容决定。WPF 的算式是「模板内容 desired + NC」，
而**那个 NC 是窗口创建那一刻量下来的**——自绘 chrome 窗口剥原生标题栏样式晚于
此刻，量到的是含原生标题栏的 NC，直接用会把窗口撑高约一个系统标题栏。

## 现象（实测：内容 300×200，DPI 125%）

| | 窗口 | 客户区 | 模板内容 | 内容下方留白 |
| --- | --- | --- | --- | --- |
| `ChromeWindow` 修前 | 314.4 × 269.6 | 300.0 × 262.4 | 300 × 232 | **37.6** ✗ |
| `ChromeWindow` 修后 | 314.4 × 239.2 | 300.0 × 232.0 | 300 × 232 | 7.2 ✓ |
| `SystemWindow`（原生 chrome） | 314.4 × 237.6 | 300.0 × 200.0 | 300 × 200 | — ✓ |

宽度一直是对的，**只有高度多出一整个系统标题栏**（30.4 DIP，恰是系统 caption
的高）→ 窗口下方露出一条自己的底色。留白 7.2 = 底部 resize 边框，是应有的量。

`SystemWindow` 不受影响：它的 NC 真实存在，WPF 量到的就是生效值，算式自洽。

## 根因：缓存的 NC 来自窗口创建时

```
CreateWindowEx ─┬─ 此刻 WS_CAPTION 还在
                └─ WPF 量「窗口矩形 - 客户区矩形」= 物理 47px → 缓存
OnHandleReady ──┬─ 剥 WS_CAPTION、接管 WM_NCCALCSIZE
                └─ 实际 NC 只剩 resize 边框 = 物理 9px
```

这个缓存同时决定两件事，首次测量时两者不一致：

| 用途 | 取的 NC |
| --- | --- |
| 窗口尺寸（= 模板内容 + NC） | **缓存值**（含标题栏） |
| 模板内容与渲染根视觉的内缩 | **实测值**（只剩边框） |

于是窗口被撑高一个标题栏，而模板内容按实测值内缩——多出来的那条就是窗口底色。

缓存的刷新要一次**真正的重新测量**。实测各手段：

| 手段 | 结果 |
| --- | --- |
| `UpdateLayout()` | ✗ |
| `InvalidateVisual()` + `UpdateLayout()` | ✗ |
| `SetWindowPos(SWP_FRAMECHANGED)` 零几何（= 全屏切换用的 `RefreshNonClientFrame`） | ✗ |
| 改窗口尺寸再改回 | ✗ |
| `InvalidateMeasure()` | ✓ |

## 修法：首帧按实测 NC 定尺寸，显示后交还 WPF

**「自己按实际 NC 算 MeasureOverride 返回值」行不通**（试过）：那会破坏「窗口
尺寸 = 客户区 + 缓存 NC」这个不变量——渲染根视觉按返回值走，模板内容却按实测
NC 内缩，渲染区比真实客户区大一个标题栏，窗口边框盖住内容底部。实测数据：

```
按实际 NC 返回：窗口 436.4 / 模板根 429.2 / 渲染根视觉 436.4
                → 渲染区比客户区高 7.2 DIP，底部一条内容被边框盖住
```

（Demo 里的可见症状：窗口底部一条白带压住按钮下半截，拖一下触发重排才恢复。）

**「剥样式后强制 WM_SIZE 预热缓存」也不行**（试过）：WPF 要等窗口**真正显示**
后才刷新那个缓存，显示前的 WM_SIZE 不起作用。

正解分两步：

1. **首帧**（`OnHandleReady`，剥样式后、首次布局前）：把 `SizeToContent` 暂设
   `Manual`，`ApplyTemplate()` 后以无限约束测出模板自然尺寸，按「内容 + 实测
   NC」设 `Width`/`Height`——窗口首次显示**就是最终尺寸**，没有跳动；
2. **显示后**（Dispatcher 队列，`Loaded` 优先级）：恢复 `SizeToContent`（此刻
   WPF 已刷新缓存），`Width`/`Height` 置回 `NaN`。另保留一次
   `InvalidateMeasure` 重测兜底其它触发路径。

只重测（不暂设 Manual）的版本窗口会先以「内容 + 缓存 NC」显示、再缩回正解——
一次性的启动跳动；首帧修正正是为消掉它。

## 顺带：重测后要重新居中

重测会改写窗口高度，而 `CenterScreen`/`CenterOwner` 的定位在显示时只算一次
（`WindowBase` 的启动定位修正也在 `Loaded` 里跑完了），位置不会跟着尺寸走——
实测子窗中心偏离 owner 中心 15 DIP（旧高度与正解之差的一半，竖直方向；宽度
没变所以水平不偏）。

居中要**再排一拍**（`DispatcherPriority.Background`）：重测那一拍里 `GetWindowRect`
读到的还是旧尺寸，居中逻辑会因「位置没变」直接跳过。Demo 实测补这一拍后
`dy = 0`。

## Demo

「基础样式」区的 **打开 SizeToContent 示例（窗口按内容自适应）**：自绘 chrome
窗口 + `SizeToContent="WidthAndHeight"`，拖内容宽/高滑块即见窗口跟着长缩，
面板实时显示窗口与客户区尺寸；另有「同内容开 SystemWindow 对照」。

## 测试

`WinFrame.Tests/SizeToContentTests.cs`：**首帧尺寸即正确**（不 pump Dispatcher
直接量，锁定启动跳动）、客户区恰好容纳内容（宽高两分量）、**渲染区与客户区之差
等于实际 NC**（锁定上面那个坑）、内容下方无标题栏高的留白、改内容尺寸后跟得上、
**CenterOwner 竖直居中**、NoResize 档、RTL、Min 尺寸夹取、Manual 回归、
SystemWindow 回归。
