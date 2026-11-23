# 隐藏与捕获保护（IsDwmCloaked / CaptureProtection）

两个正交的隐藏维度，都在 `WindowBase`（SystemWindow / ChromeWindow 同一 API）：

| 属性 | Win32 能力 | 作用 |
| --- | --- | --- |
| `IsDwmCloaked` | `DWMWA_CLOAK`（13） | DWM 不把窗口合成到桌面：屏幕不可见 |
| `CaptureProtection` | `SetWindowDisplayAffinity` | 屏幕捕获与窗口表面抓取的保护 |

正交结论来自六状态实测（[Labs/CloakCapture](../Labs/WinFrame.Labs.CloakCapture/README.md)）：
Cloak 只停桌面呈现，`PrintWindow` 仍能取到实时内容；WDA 同时挡屏幕捕获与
`PrintWindow`。两者叠加 = 不可见 + 不可捕获。

## 实测矩阵

Win11 build 26100（24H2），net8 与 Framework 档（当时 net45 产物）结果一致；判读阈值见 Lab：

| 状态 | 屏幕肉眼 | 屏幕 BitBlt | PrintWindow(全内容) |
| --- | --- | --- | --- |
| 普通 | 可见 | 含内容 | 含内容 |
| `IsDwmCloaked=true` | **不可见** | 无目标内容（透底） | **含内容（实时）** |
| `CaptureProtection=Monitor` | 可见 | 黑块¹ | 黑块（100%） |
| `CaptureProtection=ExcludeFromCapture` | 可见 | 无目标内容（透底，露出下层） | 黑块（100%） |
| Cloak + Monitor | 不可见 | 无目标内容（透底） | 黑块 |
| Cloak + ExcludeFromCapture | 不可见 | 无目标内容（透底） | 黑块 |

> ¹ 窗口本体黑，外侧透明调整边框与 Win11 圆角仍露出背景，非 100% 黑
> （640×420 目标窗实测黑占比 95.9%）。
>
> 屏幕 BitBlt 可区分两种 WDA：`Monitor` 是黑窗本体，`ExcludeFromCapture`
> 整块透底；`PrintWindow` 区分不出（两者都是全黑）。Win+Shift+S 与 BitBlt
> 表现一致。透底判读依赖窗口后方不是纯黑，Lab 在目标窗后垫亮绿背板保证
> 可复现。

Shell 列表与缩略图是另一条轴，不受 Cloak 影响：

| 状态 | 任务栏按钮 / Alt+Tab 条目 | 悬停缩略图 / Alt+Tab 预览 |
| --- | --- | --- |
| 普通 | 有 | 实时内容 |
| `IsDwmCloaked=true` | **照常**（Shell 列表不由 DWM 合成决定） | **仍是实时内容**（按 HWND 的 DWM 缩略图路径） |
| `ShowInAltTab=false` | 消失（任务栏按钮连带） | 随按钮消失 |

## 用法

```xml
<wf:SystemWindow IsDwmCloaked="True" CaptureProtection="ExcludeFromCapture" />
```

```csharp
window.IsDwmCloaked = true;                              // 屏幕消失，其余照常
window.CaptureProtection = CaptureProtectionMode.Monitor; // 防截屏（黑块）
window.CaptureProtection = CaptureProtectionMode.None;    // 解除
```

两个属性都支持运行中切换；XAML 预设由句柄就绪补偿应用。

## 语义

### IsDwmCloaked

- 请求态：写 `DWMWA_CLOAK`（13）。DWM 不把窗口合成到桌面，但**仍保留其
  合成内容**（官方语义 `still composed by DWM`）——这正是缩略图、Alt+Tab
  预览与 `PrintWindow` 还能看到实时内容的原因。
- 窗口本身仍在：可见位、焦点、Z 序、输入、任务栏按钮与 Alt+Tab 条目都不变。
- 只读查询 `DWMWA_CLOAKED`（14）是**实际**状态位：`1`=应用设置、`2`=Shell
  设置、`4`=继承自 owner。系统/Shell 会自行 cloak 窗口，因此实际值可能
  不等于本属性的请求值。
- Win8+ 有效（更早系统该属性不存在，静默无效）。

### CaptureProtection

| 模式 | WDA 值 | 语义 | 最低系统 |
| --- | --- | --- | --- |
| `None` | `WDA_NONE`（0） | 不保护 | Vista |
| `Monitor` | `WDA_MONITOR`（1） | 窗口只显示在物理显示器上；捕获中窗口本体为黑块（外侧背景仍可见） | Vista |
| `ExcludeFromCapture` | `WDA_EXCLUDEFROMCAPTURE`（0x11） | 从捕获中排除，捕获到其下方内容 | Win10 2004（19041） |

- `ExcludeFromCapture` 在 build < 19041 上由本库**显式降级为 Monitor** 设置
  （官方语义也是「旧系统按 Monitor 处理」）；设置被拒时（如分层窗口）也退回
  Monitor。属性仍读请求值，实际生效值以 `GetWindowDisplayAffinity` 读回为准。
- 实测 `PrintWindow` 同样被挡（黑块 100%）：覆盖面比常规截屏工具更广，
  文档不要只写「防截屏」，而是「防屏幕捕获 + 窗口表面抓取」。
- 窗口照常显示、可交互；Alt+Tab/任务栏不受影响。
- 需要 DWM 合成开启（Win8+ 恒开；Vista/7 关 Aero 时无效）。
- **模式间切换的刷新**：已显示窗口在 `Monitor` ↔ `ExcludeFromCapture` 之间
  直接切换时，系统捕获器可能沿用旧模式的效果（实测：先切 `None` 再切目标
  模式才刷新）。本库在两种非 None 模式间切换时内部先置 None 再应用目标值；
  属性仍直接读请求值。需要强制刷新同一模式时，先置 `None` 再设回即可。

## 版本与降级

| 能力 | 最低系统 | 旧系统行为 |
| --- | --- | --- |
| `IsDwmCloaked` | Win8（build 9200） | 静默无效 |
| `CaptureProtection`（None/Monitor） | Vista（build 6000） | 静默无效 |
| `CaptureProtection=ExcludeFromCapture` | Win10 2004（19041） | 本库降级为 Monitor |

## 与 ShowInAltTab 组合

| 目标 | 组合 |
| --- | --- |
| 屏幕不可见 | `IsDwmCloaked=true` |
| 屏幕捕获 + `PrintWindow` 均不可得 | `CaptureProtection=ExcludeFromCapture`（旧系统 Monitor） |
| Alt+Tab 条目与任务栏按钮消失 | `ShowInAltTab=false`（任务栏按钮连带消失） |
| 彻底隐身 | 以上三者叠加 |

`ShowInAltTab=false` 后任务栏按钮消失，悬停缩略图随之不可用；只用 Cloak
时缩略图与 Alt+Tab 预览仍是实时内容（见上表）。

## 边界

- **不是安全边界**：官方明确 `SetWindowDisplayAffinity` 不保证严格保护窗口
  内容（例如对屏幕拍照），只约束走系统捕获管线的工具，不能替代敏感数据的
  访问控制。
- **Cloak 不是「不渲染」**：只停桌面呈现，DWM 仍保留合成内容；任务栏
  缩略图、Alt+Tab 预览与 `PrintWindow` 都能拿到实时内容。
- **WDA 只作用于自己的窗口**，且要求 DWM 合成开启；更早系统存在降级。
- **分层窗口未纳入实测**：`AllowsTransparency=true`（WS_EX_LAYERED）与
  `ExcludeFromCapture` 的组合未覆盖，严格防截屏场景优先使用非分层窗口。
- **读回值**：Cloak 的系统侧状态看 `DWMWA_CLOAKED` 位标志；WDA 的实际
  亲和看 `GetWindowDisplayAffinity`。属性本身保存的是请求值。

## 验证

- `WindowHidingTests`：默认值、运行时切换读回、XAML 预设补偿、旧系统
  Exclude→Monitor 降级、Cloak 与 WDA 正交。
- Demo：「示例窗 DWM 隐藏」勾选与「示例窗捕获保护」下拉（作用于示例窗，
  主窗自身不隐藏）。验证步骤：
  1. 打开一个示例窗，勾选 DWM 隐藏 → 窗口从屏幕消失；Alt+Tab/任务栏条目
     仍在，悬停缩略图仍是实时内容；取消勾选恢复。
  2. 捕获保护选 `Monitor` → Win+Shift+S 框选示例窗 → 窗口本体黑块（外侧
     露出背景）；选 `ExcludeFromCapture` → 窗口区域透出下层（Win10 2004+）。
  3. 两者同时开 → 屏幕不可见，且捕获（含 `PrintWindow`）得不到内容。
