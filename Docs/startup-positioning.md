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
