# 全屏（IsFullScreen）

窗口覆盖所在显示器全矩形（含任务栏），chrome 收起、不可调整大小；退出恢复
进入前的位置、尺寸与 WindowState。SystemWindow / ChromeWindow 同一 API
（`WindowBase`）。配方 Chromium FullscreenHandler 同款（时序经实测校准）。

## 语义

| 项 | 行为 |
| --- | --- |
| 覆盖范围 | 所在显示器 `rcMonitor`（含任务栏），多显示器取窗口所在屏（`MONITOR_DEFAULTTONEAREST`） |
| chrome | SystemWindow 原生 chrome 随样式剥离收起；ChromeWindow 自绘标题栏默认模板折叠 |
| resize | 全程禁用（命中降级 + frame 样式剥除双保险） |
| 任务栏 | `ITaskbarList2::MarkFullscreenWindow` 显式登记，任务栏退让 |
| 退出 | 恢复进入前位置、尺寸、WindowState（含最大化与还原矩形） |

```xml
<wf:ChromeWindow IsFullScreen="True" />   <!-- XAML 预设由句柄就绪补偿应用 -->
```

```csharp
window.IsFullScreen = true;   // 进入；false 退出，双向可绑可命令
```

## 命令（手势外置）

| 命令 | 执行 | CanExecute | 推荐手势 |
| --- | --- | --- | --- |
| `ToggleFullScreenCommand` | 翻转 `IsFullScreen` | 恒真 | F11 |
| `ExitFullScreenCommand` | `IsFullScreen=false` | `= IsFullScreen`（无事可退不吃键） | Esc |

命令不带默认手势——与帮助管线同哲学（库给能力与路由，手势与按键语义
归消费者）：kiosk/调试器等 F11 另有用途的场景不挂 InputBinding 即可。
逃生门绑 Exit 不绑 Toggle：Exit 幂等安全，Toggle 误按会反向进入全屏；
Esc 的 CanExecute 门控保证不在全屏时不吞键（照常走取消语义）。

```csharp
window.InputBindings.Add(new KeyBinding(WindowBase.ToggleFullScreenCommand, new KeyGesture(Key.F11)));
window.InputBindings.Add(new KeyBinding(WindowBase.ExitFullScreenCommand, new KeyGesture(Key.Escape)));
```

## 进入配方（顺序敏感）

| 步 | 动作 | 原因 |
| --- | --- | --- |
| 1 | 保存 `WindowState`、`GWL_STYLE`/`GWL_EXSTYLE`、`rcNormalPosition` | 退出还原目标（Chromium 同款） |
| 2 | 剥 `WS_CAPTION\|WS_THICKFRAME` + 边缘扩展 ex 样式 | chrome 收起、防 resize；**必须先于几何变更** |
| 3 | `SetTransitionsDisabled(true)` → `SetWindowPlacement(SW_SHOWNORMAL, rcMonitor)` → 恢复 | 禁 DWM 过渡动画防中间帧；placement 单步直达全屏矩形，全程盖屏不经普通矩形 |
| 4 | `MarkFullscreenWindow(true)` | 样式启发式探测不可靠，显式登记才保证任务栏退让 |

两个替代顺序已实测踩雷（uxtheme 框架被打回经典模式，退出后底边常驻经典蓝带）：

- 勿加「最大化中转」（先 `WindowState=Maximized`）：触发全屏禁最大化守卫
 （见下），普通态进入退化成 最大化→立即还原 往返；
- 勿带框架样式先做全屏几何变更（placement/SetWindowPos 同样中招）。

代价：材质路径首次进全屏可能闪一帧经典蓝框（DWM 帧状态冷初始化窗口期，
后续切换不闪）——可接受。

## 退出配方

先拨正 WPF 状态（`WindowState=Normal`，通常 no-op；边角：任务栏自动隐藏时
全屏矩形=最大化矩形，WPF 收不到 `WM_SIZE` 仍以为最大化），样式在**全屏几何
下**还原（蓝框是 DWM 样式变更后下次合成画在窗口当前边缘的产物，满屏时贴
屏幕边缘不可见），再按进入前状态分岔：

| 进入前状态 | 路径 |
| --- | --- |
| Maximized | 禁过渡动画 → `WindowState=Maximized`（SW_MAXIMIZE 自全屏收缩到工作区，勿用 placement 一步到位——内部 restore→maximize 两步会闪帧露出背后窗口）→ `SetWindowPlacement` 静默改回还原矩形（已最大化窗口上只更新存储值、窗口不动） |
| 其他 | 无材质：同步收缩回还原矩形；**材质路径把收缩推迟一帧**（50ms，版本号防连切串扰）——同步收缩则合成时窗口已在屏幕中央、蓝框可见 |

收尾 `MarkFullscreenWindow(false)` + `SWP_FRAMECHANGED` 重申框架（退到 Normal
没有状态变化事件，作防御性刷新；原判 Win10 阴影丢失——本机 Win10 19044 复测
禁用该步后 ChromeWindow/SystemWindow 阴影仍在，触发条件未复现，保留无害）。

## 坐标单位（rcNormalPosition）

`WINDOWPLACEMENT.rcNormalPosition` 的单位随 `WS_EX_TOOLWINDOW` 位变化，
与其余几何 API 不一致：

| 窗口 | `rcNormalPosition` 单位 | 原点 |
| --- | --- | --- |
| 普通顶层窗口 | 工作区坐标 | 所在显示器 `rcWork` 左上角 |
| 工具窗（`WindowStyle.ToolWindow` / `ShowInAltTab=false`） | 屏幕坐标 | 虚拟桌面原点 |

其余 API（`GetWindowRect`/`SetWindowPos`/`MONITORINFO.rcMonitor`）一律
屏幕坐标。库内统一：**还原矩形保存为屏幕坐标**，只有读写 `WINDOWPLACEMENT`
时按当前工具窗位换算（偏移 = `rcWork` 原点 − `rcMonitor` 原点）。

| 路径 | 换算 |
| --- | --- |
| 进入时保存 `GetWindowPlacement` | 普通窗工作区 → 屏幕（加偏移）；工具窗原样；`GetWindowRect` 兜底已是屏幕 |
| 进入时写 `placement.rcNormalPosition` | `rcMonitor` 屏幕 → 工作区（减偏移）；工具窗原样 |
| 退出最大化写回还原矩形 | 屏幕 → 工作区（减偏移）；工具窗原样 |
| 退出收缩（`RestoreFullScreenBounds`） | `SetWindowPos` 直接用屏幕坐标，不换算 |

偏移只在任务栏位于左/顶时非零（=任务栏厚度），右/底为 0——所以该问题
只在任务栏不在底部时暴露：直接写 `rcMonitor` 会让普通窗全屏矩形正向偏移
一个任务栏厚度，退出还原反向偏移。工具窗的 placement 本就是屏幕坐标，
不受影响（[show-in-alttab.md](show-in-alttab.md) 的样式副作用）。

## 两型差异

| | SystemWindow | ChromeWindow |
| --- | --- | --- |
| chrome 收起机制 | 剥 `WS_CAPTION` 后原生标题栏/边框/三键自然消失；模板折叠 `ResizeGrip`（Generic.xaml） | 默认模板 DataTrigger 折叠 `TitleBar`/`ResizeGrip`（Generic.xaml） |
| NCCALCSIZE | 不接管（默认计算随样式剥除零非客户区） | 全屏分支零内缩（客户区=整窗矩形，不留顶锚） |
| NCPAINT | 不接管 | 全屏吞掉（失活默认路径会画经典蓝框） |
| 命中测试 | 无 NC 命中可降级 | resize 全禁；caption/最大化钮降级 HTCLIENT |

自定义模板保留标题栏时命中测试降级兜底：拖拽/双击最大化/最大化钮失效，
min/close/help 保持可用（退出全屏的消费侧途径：Esc、内容按钮、`IsFullScreen=false`）。

## 状态交互

| 交互 | 行为 |
| --- | --- |
| `SC_MAXIMIZE`（Win+Up/任务栏菜单/直发） | 命令闸吞掉，不惊动 `StateChanging` |
| 最大化（Snap 布局/程序化 `WindowState=Maximized`） | `OnStateChanged` 守卫拨回 Normal |
| `StateChanging` | 只覆盖窗口状态命令，全屏进出是 DP 翻转不经命令管线——不触发 |
| `SC_MINIMIZE` | 照常可用；还原后回到全屏几何 |
| 最大化态锁定（无最大化按钮） | 正交：全屏中窗口态恒 Normal，不触 drag-to-restore 拦截 |

进入时保存的样式带 `WS_MAXIMIZE` 瞬态位（zoomed 态下保存），退出还原时剥除
并强制 `WS_VISIBLE`（crbug.com/1062251）——窗口状态只由 WPF `WindowState` 恢复。

## 边界

- **最小化中进入**：placement `SW_SHOWNORMAL` 会把窗口直接显示为全屏；
 退出回普通矩形（不重新最小化）。
- **DPI/多显示器**：`rcMonitor` 与 `GetWindowRect` 同为物理像素，跨屏移动后
  进入取新所在屏。
- **WindowStyle.None / NoResize**：照常工作（剥的是已有位，还原回保存值）。
- **快速连切**：材质路径的推迟收缩以版本号作废旧定时器；进入遇挂起收缩
  沿用旧还原矩形（重存会被全屏几何污染）。

## 验证

- `FullScreenTests`：两型进入盖 `rcMonitor` + frame 剥除/标题栏折叠、退出还原
 几何与样式、最大化往返（还原矩形写回）、工具窗（`ShowInAltTab=false`）进出
 与最大化往返、placement 坐标换算纯函数（覆盖任务栏左/顶的非零偏移）、
  `SC_MAXIMIZE` 命令闸、程序化最大化守卫、XAML 预设补偿、全屏命中降级
 （resize 禁用）、Toggle/Exit 命令语义（Exit 的 CanExecute 门控只出不进）。
- Demo：「全屏（F11 切换，Esc 退出）」勾选主窗全屏；F11/Esc 经 InputBinding
 挂库命令（手势外置的标准姿势）。示例窗内容内「全屏切换」按钮各自验证
 （ChromeWindow 看标题栏折叠，退出看原位还原）。
