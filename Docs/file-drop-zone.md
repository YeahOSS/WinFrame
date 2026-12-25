# 文件拖放热区（FileDropZone）

> **定位 · 第三种拖放接收方案**：与 [FileDropMode](file-drag-drop.md) 的
> `Ole` / `Win32` 两条窗口级路径都不冲突的**独立辅助方案**——主窗保持默认
> `Ole`（OLE 目标与控件级拖放照常），为窗口内指定元素矩形另开独立顶层覆盖
> 窗接收 `WM_DROPFILES`。不改变 `FileDropMode`、不撤销主窗 OLE 目标、不触发
> `WindowBase.FileDrop`、也不受主窗 `AllowElevatedFileDrop` 影响。

## 什么时候用

| 场景 | 推荐方案 |
| --- | --- |
| 普通窗口收文件/文本/自定义格式 | 默认 `Ole` |
| 只收文件、需要提权接收，不需要控件级拖放 | `FileDropMode.Win32` |
| **主窗要保留控件级 OLE 拖放，同时部分区域要收外部文件（尤其提权窗口）** | **`FileDropZone`** |

冲突的根源在 OLE 拖放目标注册位：OLE 命中按「鼠标下的窗口及其祖先/owner
链」查找已注册的 `IDropTarget`。主窗注册了 WPF 目标（控件级拖放需要它），
于是子 HWND、原生 owner 属于主窗的顶层窗口都会被主窗目标接管；只有**独立
顶层、无原生 owner、自己也不注册 OLE 目标**的窗口才会落到 OLE 默认拖放目标
（检查 `WS_EX_ACCEPTFILES` → drop 时投递 `WM_DROPFILES`）。

提权场景下主窗 OLE 目标跨完整性不可用（见 [file-drag-drop.md](file-drag-drop.md)），
但同一提权进程内的应用内控件级拖放（源与目标同进程，不经跨完整性 COM 代理）
仍可用——热区覆盖窗补上了「外部文件从 Explorer 拖入」这一半。

| | Ole（默认） | Win32（`FileDropMode.Win32`） | 热区（`FileDropZone`） |
| --- | --- | --- | --- |
| 主窗 OLE 目标 | 保留 | 撤销 | **保留** |
| 接收范围 | 整窗（WPF 命中测试） | 整窗 | 指定元素矩形 |
| 接收机制 | WPF `AllowDrop` | 主窗 `DragAcceptFiles` | 独立覆盖窗 `DragAcceptFiles` |
| 事件 | `DragOver` / `Drop` | `WindowBase.FileDrop` | `FileDropZone.Drop` |
| 提权 | 不可用 | `AllowElevatedFileDrop` 整窗放行 | `AllowElevatedFileDrop` 只放行覆盖窗 |
| 控件级拖放 | 可用 | 作为目标失效 | 可用 |
| Shell 虚拟项（回收站等） | `ShellDropData` | 无（不投递） | 无（仅有 `WM_DROPFILES`/HDROP） |

## API

| 成员 | 说明 |
| --- | --- |
| `new FileDropZone(WindowBase window, FrameworkElement target)` | 以 `target` 的布局矩形为热区（须在 `window` 视觉树内） |
| `new FileDropZone(WindowBase window)` | 整个窗口客户区为热区（等价于 `target = window`） |
| `Target` | 热区目标元素 |
| `IsEnabled`（默认 `true`） | 置 `false` 隐藏覆盖窗——热区位置让位给主窗原路径 |
| `AllowElevatedFileDrop`（默认 `true`） | 提权进程是否放行覆盖窗的三条拖放消息；与主窗同名属性独立 |
| `event Drop` | `EventHandler<FileDropEventArgs>`：文件落入热区触发（`Position` 为主窗客户区 DIP，`IsClientArea` 恒 `true`） |
| `Dispose()` | 销毁覆盖窗、撤销放行、解除跟踪；主窗 `Closed` 时也会自动清理 |

```csharp
// 主窗保持默认 FileDropMode.Ole；AllowDrop 等控件级拖放不受影响
var zone = new FileDropZone(window, dropTargetBorder);
zone.Drop += (s, e) =>
{
    // e.Files：文件路径；e.Position：主窗客户区 DIP 落点
};
```

窗口 `Show()` 前或之后构造均可：句柄未就绪时等窗口 `Loaded` 再建覆盖窗；元素
布局变化（移动/尺寸/显隐）、窗口移动/缩放/状态切换、主窗激活都会同步覆盖窗。

## 机制与实测

覆盖窗规格（`Native/FileDropOverlayWindow.cs`）：

| 项 | 值 | 说明 |
| --- | --- | --- |
| 窗口类 | 自注册 `WinFrame.FileDropOverlay`，`WS_POPUP` | 无边框顶层，**不传原生 owner** |
| 扩展样式 | `WS_EX_LAYERED｜WS_EX_TOOLWINDOW` + `DragAcceptFiles` 置 `WS_EX_ACCEPTFILES` | alpha=1 视觉不可见；不进任务栏/Alt+Tab |
| `WM_NCHITTEST` | 返回 `HTTRANSPARENT` | 普通点击穿透到同线程主窗控件并激活主窗 |
| `WM_DROPFILES` | `DragQueryFile` + `DragQueryPoint` + `DragFinish` → 触发 `Drop` | 坐标换算回主窗客户区物理像素再转 DIP |
| `WM_ERASEBKGND` | 返回 1 | 无绘制 |
| z 序 | `SetWindowPos` 插到主窗紧邻上方；主窗 `Activated` 时 `BringAbove` 重插 | 无 owner 关系时的层级维护 |
| 主窗消息复查 | `HwndSource` 钩子监听 `WM_SHOWWINDOW` / `WM_WINDOWPOSCHANGED` / `WM_SIZE` / `WM_ACTIVATE` → 复查显隐并重插层级（主窗 `Activated` 时也 `BringAbove`） | owned 窗口随 owner 最小化隐藏/还原时 WPF 属性不变、无 CLR 事件；还原的 z 序调整可能先于 `Activated`（见实测） |

实测（Win11 26100，探针注入真实桌面拖动 + Demo 验证）：

| 试验 | 结果 |
| --- | --- |
| `WS_CHILD` 子 Panel + `DragAcceptFiles(true)`，主窗有 OLE 目标 | **主窗 OLE 目标接管**（`DragEnter`/`Drop`），Panel 无 `WM_DROPFILES`——祖先链被查 |
| 独立顶层覆盖窗，`CreateWindowEx` 传原生 owner = 主窗 | **仍被主窗 OLE 目标接管**（`[Ole]` 日志），收不到 `WM_DROPFILES`——OLE 沿 `GetParent`/owner 链命中主窗目标 |
| 独立顶层覆盖窗，**无原生 owner** | 覆盖窗收到 `WM_DROPFILES`（`[Zone]` 日志），路径经过主窗时主窗 OLE `DragEnter` 照常、进入覆盖窗后切到默认目标 |
| 覆盖窗 `WS_EX_LAYERED` alpha=0 | `WindowFromPoint` 穿透到主窗 → 收不到拖放；**alpha=1 仍可命中** |
| 覆盖窗显示 vs 隐藏的屏幕像素（`SetLayeredWindowAttributes` alpha=1） | 覆盖窗矩形内 30894 个像素逐通道比较**零差异**（max/avg 均为 0）：客户区不绘制任何内容（无背景刷、不擦背景、不处理 `WM_PAINT`），layered 表面在合成时无像素贡献——屏幕上完全不可见，不是「半透明膜」。alpha=1 的作用只是保持可命中（alpha=0 会被 `WindowFromPoint` 穿透） |
| 覆盖窗 alpha 扫描（运行时改 1/32/128/255） | 四档全部**零差异**（30894 像素，max=avg=0）；alpha=255 时真实拖动照常得 `[Zone]`——**无内容时 alpha 只起「0/非 0 命中开关」作用** |
| 对照：同规格 layered 窗口**带内容**（STATIC 背景刷）的 alpha 扫描 | 区域最大通道差 1 / 26 / 105 / 210（avg 0.1 / 4.24 / 15.75 / 31.33，近似线性）——**alpha 只决定内容可见度**；库覆盖窗不绘制内容，故 1..255 全为零差异 |
| 覆盖窗返回 `HTTRANSPARENT` | 点击穿透到主窗控件并激活主窗（Demo 热区内按钮可点、主窗前台）；**拖动命中不走 hit-test，仍落覆盖窗** |
| 覆盖窗加 `WS_EX_NOACTIVATE` | 穿透点击**不激活主窗**（前台不变）→ 不设 NOACTIVATE，也不拦 `WM_MOUSEACTIVATE` |
| 主窗激活后（z 序置顶） | 无 owner 的覆盖窗被压到主窗下方 → 拖动落回主窗 OLE；主窗 `Activated` 时 `BringAbove` 重插后恢复 `[Zone]` |
| 热区禁用（隐藏覆盖窗） | 落点回到主窗 → `[Ole]` 日志 |
| 最小化主窗（owned 示例窗跟随隐藏） | 子窗 HWND 可见位被系统清除（`IsWindowVisible=false`），覆盖窗随之隐藏；**WPF 的 `IsVisible`/`WindowState` 不变、`StateChanged`/`IsVisibleChanged` 不触发**——只靠 WPF 事件时覆盖窗停在隐藏态 |
| 从任务栏还原主窗 | `WM_SHOWWINDOW` 钩子复查 + `IsWindowVisible`/`IsIconic` 判据 → 覆盖窗重新显示并重插层级（实测覆盖窗的下方 z 邻居=主窗）；还原后拖文件到热区得 `[Zone]`（Demo 实测：三档 TFM；还原手段 `SW_RESTORE` / `SetForegroundWindow` / 任务栏与 Alt+Tab 同款 `SwitchToThisWindow`） |

> `HTTRANSPARENT` 的穿透只对**同线程**下层窗口有效（MSDN），覆盖窗必须与
> 主窗在同一 UI 线程创建。
> `SetWindowPos` 的 `hWndInsertAfter` 语义是「插在该窗口之后（z 序下方）」：
> 要放到主窗上方，须传主窗的**上一个 z 序邻居**（`GW_HWNDPREV`，无则
> `HWND_TOP`）；覆盖窗已紧邻主窗上方时该邻居是覆盖窗自己，要跳过自身继续
> 向上取（传自身给 `SetWindowPos` 会失败）。

### 定位与裁剪

```
target.TransformToAncestor(window)   // 相对主窗客户区的 DIP 矩形（轴对齐外接框）
  × CompositionTarget.TransformToDevice  // → 客户区物理像素
  + ClientToScreen(window) 客户区原点     // → 屏幕物理像素
  ∩ 主窗客户区物理矩形                     // 裁剪；空则隐藏
```

- 不可见条件：主窗/元素不可见、`WindowState == Minimized`、尺寸为 0、矩形裁剪后为空；
  外加 Win32 真实状态复查 `IsWindowVisible`（可见位）与 `IsIconic`（最小化）——
  owned 窗口被 owner 最小化隐藏时 WPF 层看不到，只有这两个 API 查得到。
- 复查时机：WPF 事件（`Loaded`/`LocationChanged`/`SizeChanged`/`StateChanged`/
  `IsVisibleChanged`/`LayoutUpdated`/`Activated`）+ `HwndSource` 钩子的
  `WM_SHOWWINDOW`/`WM_WINDOWPOSCHANGED`/`WM_SIZE`/`WM_ACTIVATE`（Win32 侧真实
  变化，同一时刻重插层级——还原激活的 z 序调整可能先于 `Activated` 事件）。
- `target` 未接入主窗视觉树（`TransformToAncestor` 抛 `InvalidOperationException`）时隐藏，不抛。
- 覆盖窗创建/注册类失败时静默降级（不建覆盖窗、不抛）。

## 坐标与落点

- `Drop` 的 `Position` 与 `WindowBase.FileDrop` 同口径：**主窗客户区 DIP**
  （覆盖窗客户区 → `ClientToScreen` → `ScreenToClient(主窗)` → 物理像素 →
  `TransformFromDevice`）。
- `IsClientArea` 恒 `true`：热区已裁剪在主窗客户区内；`HTTRANSPARENT` 下
  `DragQueryPoint` 的 `fNC` 实测返回 `FALSE`（不可靠），库不采用该返回值。

## 提权

- `FileDropZone.AllowElevatedFileDrop` 默认 `true`：仅当**进程提权**且启用
  时，对**覆盖窗 HWND** 放行 `WM_DROPFILES` / `WM_COPYGLOBALDATA` /
  `WM_COPYDATA`（`WindowMessageFilter.AllowAll`）；置 `false` 撤销本窗放行。
- 主窗保持 `Ole`：不放行任何消息（主窗 OLE 在提权下本就收不到 Explorer
  拖放，见 [file-drag-drop.md](file-drag-drop.md)），也不撤销主窗 OLE 目标——
  进程内控件级拖放再用不受影响。
- 非提权进程：不放行（无 UIPI 过滤面，放行无意义）。
- 验证边界：本机 UAC 关闭（`EnableLUA=0`，Explorer 与窗口同完整性、UIPI
  不生效），无法在本机复现「Explorer Medium → 提权窗口 High」的跨完整性
  拦截。已在提权令牌（High IL）下真实拖动验证：热区 `[Zone]`、框外 `[Ole]`、
  禁用热区 `[Ole]`（覆盖窗放行路径正常）。跨完整性拦截/放行效果与主窗
  Win32 路径共用同一套三消息放行（`WindowMessageFilter`）；其跨完整性复核
  环境与结论同 [file-drag-drop.md](file-drag-drop.md)「提权窗口接收拖放」。

## 限制

| 限制 | 说明 |
| --- | --- |
| 矩形热区 | 默认目标在 hover 阶段无法拒绝，落在热区外接矩形内都会投递；不规则形状需拆多个热区 |
| 同 UI 线程 | 覆盖窗与主窗必须同 UI 线程（`HTTRANSPARENT` 穿透仅同线程有效） |
| 裁剪 | 只裁剪到主窗客户区；元素被父级（如 `ScrollViewer`）裁剪的部分仍按外接矩形生效——要求 `target` 完整可见 |
| 重叠 | 多个热区不要重叠（各自独立覆盖窗，z 序未定义） |
| 无 hover / 拖放图像 | 与 `Win32` 路径相同：只有 drop 时刻，无 `DragOver`、无 Shell 拖放图像与描述 |
| 无 Shell 虚拟项 | `WM_DROPFILES` 只有 HDROP 路径列表；回收站/此电脑/开始菜单磁贴没有文件系统路径，Shell 不投递（见 [shell-drop-data.md](shell-drop-data.md)） |
| 与 `Win32` 模式不叠加 | 主窗已是 `FileDropMode.Win32` 时整窗已收文件，热区多余；热区启用时框内落点由覆盖窗优先接收 |
| 透明像素 | `alpha=1` 视觉不可见但窗口仍占据该矩形——`IsEnabled=false` 或 `Dispose` 释放 |

## Demo 与验证

Demo「文件拖放示例窗」新增：

- 复选框「启用文件拖放热区（FileDropZone；覆盖窗 WM_DROPFILES，与主窗 Ole
  共存）」（默认勾选 → `zone.IsEnabled`）：实时启用/禁用热区。
- 热区框（`Border`）内：说明文本 + 按钮「点我（穿透验证）」——点击按钮
  应记 `—— 热区下方按钮点击 ——` 且示例窗被激活（验证点击穿透与激活）。
- 日志前缀：热区 `[Zone]`，主窗 Ole `[Ole]`，Win32 `[Win32]`；日志都带主窗
  客户区 DIP 落点。

手工步骤（普通权限）：

1. 打开示例窗，拖桌面文件到热区框内 → `[Zone] ...`；拖到框外 → `[Ole] ...`
   （证明主窗 OLE 目标仍在，与热区共存）。
2. 点击热区框内按钮 → 日志记按钮点击，主窗激活（热区不挡下方控件交互）；
   激活后再拖文件到热区 → 仍 `[Zone]`（z 序重插生效）。
3. 取消勾选「启用文件拖放热区」→ 再拖到热区框内 → `[Ole]`（热区让位）。
4. 勾选后切当前拖放模式到 `Win32`：框内 `[Zone]`、框外 `[Win32]`（热区在
   Win32 下多余，仅作对照）。

管理员启动 Demo（UAC 开启的跨完整性环境）：

5. 主窗 Ole 收不到 Explorer 拖入；拖文件到热区框内 → `[Zone]`（覆盖窗已放行
   三消息）；取消勾选热区后再拖 → 无事件（热区也禁用、主窗 OLE 被拦）。
6. 示例窗内（同进程）控件级拖放（其它示例窗）仍可用。

> 本机 UAC 关闭（`EnableLUA=0`）时跨完整性拦截不复现，第 5 步按同完整性
> 表现；已在提权令牌（High IL）下验证热区/框外/禁用行为与普通权限一致。

| 测试 | 覆盖 |
| --- | --- |
| `FileDropZoneTests.Zone_creates_overlay_with_accept_files_and_no_ole_target` | 覆盖窗样式（ACCEPTFILES/LAYERED/TOOLWINDOW、无 TRANSPARENT/NOACTIVATE、无原生 owner、紧邻主窗上方）、无 OLE 目标（`RevokeDragDrop` 返回 `E_NOTREGISTERED`）、主窗 OLE 目标保留 |
| `FileDropZoneTests.Overlay_hit_test_is_transparent_and_does_not_empty_background` | `WM_NCHITTEST` 返回 `HTTRANSPARENT`、`WM_ERASEBKGND` 返回 1 |
| `FileDropZoneTests.Synthetic_drop_files_on_overlay_raises_zone_drop_with_main_client_coordinates` | 合成 `WM_DROPFILES` → `Drop`（文件列表、`IsClientArea=true`、主窗客户区 DIP 落点换算） |
| `FileDropZoneTests.Zone_follows_target_bounds_and_hides_with_target` | 覆盖窗跟随元素布局位置/移动；元素隐藏则隐藏、恢复则显示 |
| `FileDropZoneTests.Zone_is_hidden_when_disabled_and_shown_again` | `IsEnabled` 隐藏/恢复（含隐藏后重新显示） |
| `FileDropZoneTests.Zone_recovers_after_owner_window_minimize_and_restore` | owner 最小化（owned 子窗 HWND 隐藏、覆盖窗隐藏）→ 还原后覆盖窗重新显示（Win32 可见性复查） |
| `FileDropZoneTests.Full_window_zone_matches_client_area` | 整窗热区等于主窗客户区矩形 |
| `FileDropZoneTests.Dispose_destroys_overlay_and_window_close_cleans_up` | `Dispose` 销毁覆盖窗、幂等；主窗关闭自动清理 |
| `FileDropZoneTests.Allow_elevated_file_drop_defaults_to_true` | 非 CLR 零值默认值锚定 |
| `FileDropZoneTests.Null_window_or_target_is_rejected` | 空参数拒绝 |

## 相关

- [file-drag-drop.md](file-drag-drop.md)：窗口级拖放接收路径（Ole / Win32）与提权
- [shell-drop-data.md](shell-drop-data.md)：Shell 虚拟项只读解析（热区不适用：只有 HDROP）
- [shell-drag-image.md](shell-drag-image.md)：Shell 拖放图像与描述（仅 Ole 路径）
