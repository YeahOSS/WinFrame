# Alt+Tab 与任务栏按钮可见性（ShowInAltTab）

是否在 Alt+Tab（任务切换）列表中出现，默认 true。false 通过
`WS_EX_TOOLWINDOW` 让 Shell 把窗口排除出 Alt+Tab 与任务栏列表；
SystemWindow / ChromeWindow 同一 API（`WindowBase`）。Alt+Tab 条目与
任务栏按钮共用同一组 Shell 过滤位，本页一并记录两者的联动。

## 语义

| 项 | 行为 |
| --- | --- |
| Alt+Tab | `ShowInAltTab=false` 时条目消失 |
| 任务栏按钮 | **连带消失**（`ShowInTaskbar=true` 被压制，见下） |
| 悬停缩略图 | 随任务栏按钮消失 |
| 屏幕/捕获 | 不受影响（可见性、DWM 合成、PrintWindow 均不变） |
| `WindowStyle.ToolWindow` | 该样式本就用 TOOLWINDOW 位：属性 true 时位保留，false 时叠加摘 APPWINDOW |

```xml
<wf:SystemWindow ShowInAltTab="False" />   <!-- XAML 预设由句柄就绪补偿应用 -->
```

```csharp
window.ShowInAltTab = false;   // 双向可切；运行中切换即时刷新 Shell 列表
```

## 为什么任务栏按钮保不住

Shell 的任务栏按钮列表与 Alt+Tab 列表共用同一组扩展样式过滤位：

| 位 | 语义 |
| --- | --- |
| `WS_EX_TOOLWINDOW` | 排除：工具窗不进列表 |
| `WS_EX_APPWINDOW` | 强制上屏：即使被排除/有 owner 也进列表 |

**APPWINDOW 优先于 TOOLWINDOW**（两位同时置位时任务栏按钮与 Alt+Tab
条目都回来）。因此只置 TOOLWINDOW 而保留 APPWINDOW 藏不住 Alt+Tab；`ShowInAltTab=false`
必须连 APPWINDOW 一起摘，任务栏按钮随之消失。这两位组合不出「只藏
Alt+Tab、保留任务栏按钮」。

对照：WPF 的 `ShowInTaskbar=false` 走另一条路——**隐藏 owner 窗口 +
清 APPWINDOW**，不设 TOOLWINDOW（那一位专属 `WindowStyle.ToolWindow`），
所以它挡得住任务栏按钮，挡不住 Alt+Tab。这也是 `ShowInTaskbar` 与
`ShowInAltTab` 的分工。

## 组合效果

| 扩展样式位 | 任务栏按钮 | Alt+Tab 条目 | 窗口外观 |
| --- | --- | --- | --- |
| 无两位（普通窗口） | 在 | 在 | 普通标题栏 |
| TOOLWINDOW，无 APPWINDOW | 无 | 无 | 工具窗框架（见副作用表） |
| TOOLWINDOW + APPWINDOW | 在 | 在 | 工具窗框架（同上） |

`WindowStyle="ToolWindow"` 与手动置 TOOLWINDOW 位视觉一致（同一位）。
Alt+Tab 面板总包含当前前台窗口——手工验证时先把焦点移到别的窗口再按
Alt+Tab。

## 样式位的所有权与修正

| 位 | 所有者 |
| --- | --- |
| `WS_EX_TOOLWINDOW` | `WindowStyle.ToolWindow` 与 `ShowInAltTab` 共用（有效位 = 两者任一） |
| `WS_EX_APPWINDOW` | `ShowInTaskbar`（`ShowInAltTab=false` 时强制摘除） |

WPF 改 `WindowStyle` / `ShowInTaskbar` 会重算扩展样式位，直接写位会被冲掉。
`WM_STYLECHANGING`（官方语义：可检查并修改提议样式）统一按属性修正——
与标题栏三键能力位同机制，任何来源的样式写入都过这道闸。

## 运行中切换

Shell 不监听样式位变更：属性变更时按 WPF `ShowInTaskbar` 同款 workaround
隐藏→改位→显示（`SWP_HIDEWINDOW` / `SWP_SHOWWINDOW`，`SWP_NOACTIVATE`
不抢焦点），强制重新枚举列表。隐藏态不刷新（避免 `SWP_SHOWWINDOW` 绕过
WPF 直接显示窗口），首次显示时 Shell 自然按新样式枚举。

## 副作用

| 项 | 说明 |
| --- | --- |
| 工具窗外观 | 与 `WindowStyle="ToolWindow"` 视觉一致（同一位置位）：SystemWindow 标题栏图标、最大/最小化按钮与帮助按钮消失（帮助按钮即使 min/max 缺席、`ResizeMode=NoResize` 也不渲染）、关闭按钮变红色小方块常驻、最大/最小化动画消失、阴影变浅变小，失活时关闭按钮红色背景消失、阴影不变；ChromeWindow 自绘标题栏不受影响 |
| 窗口位置语义 | `rcNormalPosition` 的单位随位不同：普通窗口=工作区坐标，工具窗=屏幕坐标（差值=工作区原点）；切换位本身不挪窗，WPF `RestoreBounds` 与最小化/还原跨位一致（实测）；但把一种状态下读出的 `rcNormalPosition` 在另一状态下写回会偏移一个工作区原点——自行保存/恢复位置时须按当前位换算 |
| 任务栏能力 | 进度、跳转列表、缩略图等依赖任务栏按钮的 API 随按钮消失而不可用 |
| Snap 布局 | 不受工具窗位限制：拖到屏幕顶部仍有 Snap Layout，Win+方向键仍可用 |

## 边界

- **Shell 行为非 API 契约**：Alt+Tab/任务栏过滤是实现细节（经典算法 +
  TOOLWINDOW/APPWINDOW 覆盖位）。
- **与 DWM Cloak 无关**：Cloak 只影响桌面呈现（DWM 仍保留合成内容），
  不影响任务栏与 Alt+Tab；两者可叠加（Shell 列表归本属性，桌面呈现归
  DWM）。捕获（WDA）与 Cloak 是独立维度，见 [window-hiding.md](window-hiding.md)。
- **彻底隐身组合**：`ShowInAltTab=false` + `ShowInTaskbar=false` + Cloak
  后，Alt+Tab/任务栏/悬停缩略图/桌面合成全隐；窗口表面仍可被 PrintWindow
  抓取（防捕获由 WDA 另行管理）。

## 验证

- `ShowInAltTabTests`：默认值、开关的两位读写、XAML 预设补偿、
  `WindowStyle.ToolWindow` 共用位、`WindowStyle` 变更后的修正、
  `ShowInTaskbar` 变更不能绕过、切换前后窗口位置不变。
- Demo：「Alt+Tab 显示（ShowInAltTab）」勾选框切主窗（示例窗经绑定
  同步）；取消后 Alt+Tab 与任务栏按钮同时消失，原生标题栏变工具窗
  样式。
