# WindowBase 管线与时序契约

`WindowBase` 是所有窗口类型的基座，负责统一 WndProc 管线与初始化时序。

## 初始化时序

```mermaid
flowchart LR
    A[OnSourceInitialized] --> B[取 HWND / AddHook]
    B --> C[OnHandleReady<br/>子类初始化]
    C --> D[采集 DWM 状态]
```

时序契约（子类依赖项）：

| 时点 | 保证 | 不保证 |
| --- | --- | --- |
| `OnHandleReady` 内 | `Handle` 有效 | `IsDwmEnabled`（恒 false，**分支不得依赖**） |
| `OnHandleReady` 之后 | `IsDwmEnabled` 已采集；`WM_DWMCOMPOSITIONCHANGED` 到达后异步重采 | 采集瞬间恰逢 DWM 重启窗口期时短暂为 false（恢复消息会重采） |

> 窗口刚创建时 DWM 框架状态未就绪，先采集会让子类拿半成品状态做分支，故采集在 `OnHandleReady` 之后。

## WndProc 管线

基座消费二十五条消息，其余转交子类 `OnWndProc(msg, wParam, lParam, ref handled)`；
`handled = true` 时返回值即消息结果。

| 消息 | 基座行为 |
| --- | --- |
| `WM_ENTERSIZEMOVE` | `SizeMoveState` → Moving/Resizing（类型由 WM_SYSCOMMAND 的 SC_MOVE/SC_SIZE 或 WM_NCLBUTTONDOWN 的 HT 码预记）；终止启动定位修正（拖拽矩形优先于居中） |
| `WM_EXITSIZEMOVE` | `SizeMoveState` → None |
| `WM_ERASEBKGND` | `EraseBackgroundBrush` 背景擦除（启动白屏闪防护） |
| `WM_DROPFILES` | Win32 文件拖放接收（`FileDropMode.Win32`）：释放 HDROP 后触发 `FileDrop`（见 [file-drag-drop.md](file-drag-drop.md)）；`Ole` 模式不注册 `DragAcceptFiles`，收不到本消息 |
| `WM_ENABLE` | `IsWin32Enabled` 翻转（模态对话框持有/释放） |
| `WM_SYSCOMMAND` | SC_MOVE/SC_SIZE 预记移动/调整类型；SC_KEYMENU 分派（Alt+Space lParam=' ' 进弹出引擎分派；Alt 单独松开 lParam=0 HMENU 呈现放行落 DefWindowProc 置菜单键盘激活态+进菜单循环（下划线 cues 粘滞载体）、WPF 呈现吞掉防菜单循环劫持图标单击，键盘入口仅 Alt+Space；其余 lParam：坐标形态进弹出引擎分派、scan code 放行）/SC_MOUSEMENU（图标单击，真实输入下由 DefWindowProc 处理 HTSYSMENU 时自发带坐标）接管态进弹出引擎分派（放行=落回 DefWindowProc 弹句柄，定位/cues/命令回传原生同款；拦截=自建弹出，锚点修正/全屏定位所在屏左上角；未接管放行，全屏补位自建弹出=同定位+锁几何灰显；菜单弹出非状态切换、不进 StateChanging；WPF 呈现=ContextMenu 弹出可主题化，助记恒转 `_` 显隐不归库自管，见 system-menu-presentation.md）；扩展项命令 id（0x8000+）分发执行；SC_CONTEXTHELP 进帮助模式（原生"?"按钮，WPF 吞该命令、基座手搓帮助循环代替）；三键能力闸（SC_MIN/MAX/CLOSE 按显隐属性吞，SC_RESTORE 分态——最大化态无最大化按钮时吞、最小化态放行）；全屏闸（SC_MOVE/SIZE/MAXIMIZE 吞，Chromium 同款锁几何）；SC_MAXIMIZE/MINIMIZE/RESTORE 触发 `StateChanging`（可取消，取消即吞命令） |
| `WM_HELP` | 帮助请求按 `HELPINFO.MousePos` 坐标派发（F1 未处理的后置翻译/菜单帮助项；F1 命令绑定派发后的重复 WM_HELP 以吞标志消噪） |
| `WM_KEYDOWN` | 帮助模式下 ESC=取消（非帮助模式透传子类） |
| `WM_LBUTTONDOWN` | 帮助模式下点击=求助点派发（吞点击；非帮助模式透传子类） |
| `WM_NCLBUTTONDOWN` | 图标（HTSYSMENU）：吞击命中先吞（菜单弹出期间穿透点击/点击收起重发，只收起不重弹）；拦截态吞入捕获状态机（单击释放弹出/拖拽转 HTCAPTION 移动）；放行态记时间戳后放行（弹出归系统，时间戳供回放消息双击兜底）；HT 码补移动/调整类型（鼠标拖边框不经 WM_SYSCOMMAND）；最大化态锁定（无最大化按钮）时吞 HTCAPTION（拦 drag-to-restore） |
| `WM_NCLBUTTONUP` | 图标释放兜路径（捕获期 NC 族停发，正常走 WM_LBUTTONUP）；未接管回落 `OnWndProc`（ChromeWindow 三键释放在子类处理） |
| `WM_NCLBUTTONDBLCLK` | 图标双击=执行菜单默认项（IsDefault 扩展项优先，否则 `SystemMenu.DefaultCommand`），吞掉防 DefWindowProc 重发 |
| `WM_NCRBUTTONUP` | 标题栏右键（HTCAPTION/HTSYSMENU）：弹出引擎分派（拦截=光标处自建弹出，内容=Items 语义；放行=DefWindowProc 光标处弹句柄）；未接管落 DefWindowProc（原生模板） |
| `WM_CONTEXTMENU` | 右键 NC 后置翻译：标题栏带内同上弹出引擎分派，未接管落默认处理；键盘菜单键（VK_APPS/Shift+F10，lParam=(-1,-1)）与客户区右键属客户区上下文菜单语义，放行留给消费者 ContextMenu |
| `WM_MOUSEMOVE` | 图标捕获期拖拽判定（超阈值转系统拖拽），其余回落 WPF |
| `WM_LBUTTONUP` | 图标捕获期释放（SetCapture 后必达）：单击计时/拖拽收口 |
| `WM_GETSYSMENU`（0x0313） | 任务栏菜单请求（缩略图右键/Shift+右键任务栏按钮，未文档化）：lParam=屏幕坐标，语义=应用在该坐标自弹系统菜单（MFC 框架层语义，DefWindowProc/WPF 均不处理——WPF 窗口原生收到即无菜单）；接管态坐标处弹增强菜单（呈现开关同样生效），总阀关吞掉（防 shell 见无应答自取句柄弹原生菜单），未接管透传（shell 取句柄弹原生） |
| `WM_INITMENUPOPUP` | 弹出菜单即将显示：wParam=本窗口系统菜单句柄即重建刷新（灰显/勾选/默认项加粗/按钮锚点随状态）——`TrackPopupMenu` 家族（标题栏右键/Alt+Space/图标单击/任务栏缩略图，含放行 DefWindowProc 的委托弹出）的实际通知 |
| `WM_INITMENU` | 同款重建刷新，但只随菜单栏激活送达（无菜单栏的 WPF 窗口恒不触发） |
| `WM_EXITMENULOOP` | 菜单循环退出=放行弹出收起：收起于图标点击打吞击闩（重发点击只收起不重弹）+双击阈值内执行菜单默认项；自建弹出的收起侧归 TrackPopupMenu 返回/WPF Closed（本消息在其模态内发出，不重复处理） |
| `WM_WINDOWPOSCHANGING` | 记录目标矩形（`WINDOWPOS`）：`WM_GETMINMAXINFO`/`WM_NCCALCSIZE` 先于窗口移动到达，取显示器须用「即将生效的位置」，按窗口句柄取会拿到旧屏——跨屏最大化时按旧屏工作区算，窗口落不回目标屏（实测 Win+Shift 跨屏后客户区仍是原屏尺寸）。`SWP_NOMOVE`/`SWP_NOSIZE` 置位的分量无意义，按窗口当前矩形补（见 [WindowBase.Geometry.cs](../WinFrame/Wpf/WindowBase.Geometry.cs)） |
| `WM_STYLECHANGING` | 提议样式修正（官方钦定入口：可检查并修改提议样式，不吞）：GWL_STYLE 按三键显隐属性覆写 min/max 能力位，并调子类钩子 `EnforceChromeStyles`（ChromeWindow 在此重剥恒剥的原生 chrome 位）；GWL_EXSTYLE 按 ShowInAltTab 覆写 TOOLWINDOW/APPWINDOW |
| `WM_DPICHANGED` | DPI 复查（**不指望它到 hook**）：WPF 在调 hook 之前就消费本消息——实测同窗口发自定义消息能到 hook、`SendMessage` 模拟的 WM_DPICHANGED 到不了（真实消息走同一窗口过程）。不吞 |
| `WM_WINDOWPOSCHANGED` | **DPI 复查的可靠时机**（跨屏移动/缩放必过）：按句柄 `GetDpiForWindow` 与上次值比较，变化时执行子类钩子 `OnDpiChanged` 并按新 DPI 重解析图标。**不提供公开的 DPI 变化事件**：net6/net8 用 WPF 原生的 `Window.DpiChanged`；net30 的 WPF 是 DPI unaware（per-monitor 支持要 .NET Framework 4.6.2+），窗口 DPI 恒为系统值、`WM_DPICHANGED` 不会到达，补事件也永不触发（见 [WindowBase.Dpi.cs](../WinFrame/Wpf/WindowBase.Dpi.cs)） |
| `WM_DWMCOMPOSITIONCHANGED` | DWM 合成可用性变化（DWM 重启/会话切换等异常态；Win8+ 官方称不再发送，实测仍会到达）：Dispatcher Background 异步重采 `IsDwmEnabled` 并重放 DWM 外观（见 [dwm-appearance.md](dwm-appearance.md)）；排队期间窗口销毁则跳过 |
| `WM_NCACTIVATE` | `KeepActiveVisuals`：wParam 固定 1 转 DefWindowProc（失活保持激活观感）；lParam 无原生标题栏窗口恒 -1（免默认处理重绘出 Classic 标题栏），有原生标题栏原样转发；Win10 深色刷新补偿发送期间放行原样转发（否则翻转被拦、标题栏不重绘）（见 [dwm-appearance.md](dwm-appearance.md)「失活观感」「Win10 的刷新补偿」） |

> 系统菜单总阀 `IsSystemMenuEnabled=false` 时弹出类入口（SC_KEYMENU/
> SC_MOUSEMENU、WM_NCRBUTTONUP 标题栏命中、WM_CONTEXTMENU 标题栏带内、
> WM_GETSYSMENU）一律吞掉禁弹；图标区命中降级 Caption（可拖，双击
> 关窗不吞）。详见 `system-menu.md` 总阀段。

## 子类消费的消息

基座不消费（或按条件放行）后由窗口类型 `OnWndProc` 接管的系统消息。
当前只有 ChromeWindow 接管一组 NC 消息（细节见 [chrome-window.md](chrome-window.md)）：

| 消息 | 用途 |
| --- | --- |
| `WM_GETMINMAXINFO` | 最大化矩形统一为「工作区外扩一圈系统边框」：系统默认按窗口样式推导，Win10 剥 `WS_DLGFRAME`（失 `WS_CAPTION` 语义）/NoResize 无 `WS_THICKFRAME` 时推成「显示器矩形外扩」——窗口盖住任务栏区域且客户区外溢出屏、内容四周被裁。改写 `ptMaxSize`/`ptMaxPosition`，**不吞**（WPF 的 Min/MaxWidth 约束照常）。`ptMaxPosition` 给相对显示器原点的偏移（系统内部再叠原点，给屏幕绝对坐标会叠两次——副屏在左时窗口甩出屏外）。所在显示器按**目标位置**取（`TryGetTargetMonitorBounds`），理由见基座表的 `WM_WINDOWPOSCHANGING` |
| `WM_NCCALCSIZE` | 客户区矩形接管：标题栏空间移除、四边内缩隐形 resize 边框、最大化对齐**目标位置**所在显示器工作区；不调 DefWindowProc（吞，返回 0） |
| `WM_NCHITTEST` | resize 热区 + HitTest 标注分发（三键/Caption 的 NC 语义） |
| `WM_NCLBUTTONDOWN`/`WM_NCLBUTTONUP`/`WM_NCLBUTTONDBLCLK`/`WM_NCMOUSELEAVE` | NC 三键捕获-释放判定与 hover/pressed 状态机（HTSYSMENU 图标路径由基座先拦） |
| `WM_MOUSEMOVE`/`WM_LBUTTONUP` | `SetCapture` 后 NC 族停发、鼠标消息以客户区形式进来：捕获期接管按钮释放与 hover 重查（图标捕获期由基座先拦） |
| `WM_NCPAINT`、`WM_NCUAHDRAWCAPTION`、`WM_NCUAHDRAWFRAME` | 吞掉主题/DWM 在 NC 带的残余绘制（Win10 恒吞 NCPAINT；全屏非最大化时亦吞） |
| `WM_NCACTIVATE` | `lParam=-1` 转 DefWindowProc（防激活切换画经典蓝框；`KeepActiveVisuals` 时基座先拦并按同款 -1 转发，wParam 固定 1） |
| `WM_GETTITLEBARINFOEX` | 汇报自绘标题栏元素矩形（Win11 Snap Layout 浮窗锚点） |

## API 面

| 成员 | 可见性 | 说明 |
| --- | --- | --- |
| `Handle` | `protected internal` | HWND；`OnHandleReady` 前为 0 |
| `TryGetTargetMonitorBounds(out, out)` | `private protected` | 窗口「即将生效」位置所在显示器的显示器矩形与工作区：供 `WM_GETMINMAXINFO`/`WM_NCCALCSIZE` 这类**先于移动**到达的消息取显示器（见 [WindowBase.Geometry.cs](../WinFrame/Wpf/WindowBase.Geometry.cs)） |
| `TryGetWindowScreenRect` / `TryGetClientScreenRect` | `private protected` | 窗口/客户区屏幕矩形（物理像素，客户区含 RTL 归一）；几何读取的单一入口，见 [geometry-pipeline.md](geometry-pipeline.md) |
| `OnDpiChanged()` | `private protected virtual` | DPI 变化钩子：子类在此刷新按 DPI 缓存的值（先于图标重解析）。库不提供公开的 DPI 事件，理由见 `WM_WINDOWPOSCHANGED` 条目（见 [WindowBase.Dpi.cs](../WinFrame/Wpf/WindowBase.Dpi.cs)） |
| `ApplyDpiIfChanged(uint)` | `internal` | DPI 复查与通知（测试注入用；真实 DPI 变化无法在测试里模拟） |
| `IsDwmEnabled` | `protected internal` | DWM 合成状态（按真实查询；DWM 重启窗口期会短暂 false，消息到达后异步重采）（见 [WindowBase.Dwm.cs](../WinFrame/Wpf/WindowBase.Dwm.cs)） |
| `OnHandleReady()` | `protected virtual` | HWND 就绪通知，子类做样式/DWM 初始化 |
| `OnWndProc(...)` | `protected virtual` | 子类消息钩子 |

> 可见性取 `protected internal` 而非 `private protected`：后者会挡住跨程序集派生
> （Demo、窗口类型的消费者都在库外）。
