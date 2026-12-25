# 文件拖放接收（FileDropMode / AllowElevatedFileDrop）

`WindowBase` 提供两条文件拖放接收路径：默认的 **Ole**（WPF 原生
`AllowDrop`/`Drop`）与可选的 **Win32**（撤销窗口 OLE 目标后接收
`WM_DROPFILES`，触发 `FileDrop` 事件）。提权进程可在 Win32 路径上按开关
放行 UIPI 拖放消息，使标准完整性的 Explorer 能把文件拖进管理员窗口。

本篇只覆盖**接收**的数据与事件。接收时显示 Shell 拖放图像与「复制/移动」
描述（目标端 `ShellDropTarget`）见 [shell-drag-image.md](shell-drag-image.md)；
把文件/数据拖出去（Shell 拖放图像与完整 Shell 语义）同样见该篇。
非 `FileDrop` 的 Shell 虚拟项（回收站/此电脑/开始菜单磁贴等，
`Shell IDList Array`）的只读解析见 [shell-drop-data.md](shell-drop-data.md)。

| 成员 | 类型 | 说明 |
| --- | --- | --- |
| `FileDropMode` | DP，默认 `Ole` | 接收路径：`Ole` / `Win32` |
| `AllowElevatedFileDrop` | DP，默认 `true` | 提权进程是否放行 Win32 拖放三消息 |
| `FileDrop` | 事件 | Win32 模式收到 `WM_DROPFILES` 时触发 |
| `FileDropEventArgs.Files` | `string[]` | 拖入的文件路径；空数组合法 |
| `FileDropEventArgs.Position` | `Point` | 落点（客户区 DIP；非客户区落点为负值/越界） |
| `FileDropEventArgs.IsClientArea` | `bool` | 落点是否在客户区 |

## 两条路径怎么选

| | Ole（默认） | Win32 |
| --- | --- | --- |
| 接收机制 | WPF 原生 `RegisterDragDrop` | `RevokeDragDrop` + `DragAcceptFiles` + `WM_DROPFILES` |
| 事件 | WPF `Drop` / `DragOver` 等 | `WindowBase.FileDrop` |
| 载荷 | 完整 OLE 数据对象（文件、文本、自定义格式） | 仅文件路径（HDROP） |
| 控件级拖放 | 保留 | 作为**目标**失效（窗口级 OLE 目标已撤销）；作为**源**不受影响；切回 `Ole` 恢复 |
| 提权接收 | **实测收不到**（放行三消息后仍不可用） | 放行三消息后可正常接收（实测） |
| 提权放行 | 不放行（放行也收不到） | `AllowElevatedFileDrop` 控制 |
| 可逆性 | — | **可切回**：切回 `Ole` 时库恢复 WPF 原生 OLE 目标；恢复不可用时退回撤销状态 |

选择建议：

- 一般场景用默认 `Ole`，尤其是需要文本/自定义格式或控件级拖放时。
- 只要接收文件、且需要提权可靠性时用 `Win32`。`Win32 → Ole` 可运行时
  切回（库恢复 WPF 原生 OLE 目标），但恢复依赖 WPF internal 注册方法，
  旧运行时可能降级为不可恢复（见下）。
- 需要**同时保留主窗 Ole（控件级拖放）与部分区域的 Win32 文件接收**
  （典型是提权窗口）时用第三种方案 [`FileDropZone`](file-drop-zone.md)：
  主窗仍保持 `Ole`，热区另开独立顶层覆盖窗收 `WM_DROPFILES`，不改
  `FileDropMode`、不撤销主窗 OLE 目标。

## 机制：OLE 目标与 WM_DROPFILES 互斥

`DragAcceptFiles` 只是置 `WS_EX_ACCEPTFILES` 位；`WM_DROPFILES` 由 **OLE 的
默认拖放目标**投递，前提是窗口**没有注册** `IDropTarget`。系统对每个窗口
只保留一个 OLE 拖放目标注册位：

```
OLE 拖放进入窗口 → 查该窗口注册的 IDropTarget
  ├─ 有 → 只交给它；WM_DROPFILES 不产生
  └─ 无 → 默认目标接管 → 检查 WS_EX_ACCEPTFILES → drop 时投递 WM_DROPFILES
```

WPF 的 `HwndSource` 创建时**无条件** `RegisterDragDrop` 内部 `IDropTarget`，
与 `AllowDrop` 无关。因此 WPF 窗口若不先 `RevokeDragDrop`，OLE 会话总被该
目标接管：`AllowDrop=false`（或落点无命中元素）时它返回 `DROPEFFECT_NONE`
——即「禁止光标」，`WM_DROPFILES` 永远不会产生。

### 与 WinForms 的差异（实测）

`RevokeDragDrop` 的返回码可直接区分窗口是否注册过 OLE 目标：

| 窗口 | `AllowDrop` | 返回 | 结论 |
| --- | --- | --- | --- |
| WinForms Form | `false`（默认） | `0x80040100` E_NOTREGISTERED | 未注册 |
| WinForms Form | `true` | `S_OK` | 已注册 |
| WPF Window | `false`（默认） | `S_OK` | 已注册（无条件） |

WinForms 用 `DragAcceptFiles` 时无需撤销，不是它少一步，而是它的
`AllowDrop` 默认为 `false`、**根本没有注册 OLE 目标**。若 WinForms 同时
`AllowDrop=true` 与 `DragAcceptFiles(true)`，OLE 目标同样优先，行为与 WPF
一致。**「OLE 优先」实为注册位互斥**：有目标时只有目标，没目标才轮到
默认目标。

### 为什么 Win32 不复用 WPF 拖放事件

| 障碍 | 说明 |
| --- | --- |
| 事件源不存在 | `DragEnter`/`DragOver`/`Drop` 是 OLE 会话回调的投影；Win32 模式没有 OLE 会话，`WM_DROPFILES` 只在 drop 时刻投递一次，没有 hover 阶段 |
| 事件参数不可构造 | `DragEventArgs` 构造函数是 WPF internal，只能反射伪造；只能伪造 `Drop` 一个时间点，`Effects` 无会话可回写，`DragOver` 缺失 |
| 三档 TFM 无法验证 | net30/net6/net8 是三套 PresentationCore 实现，反射目标无法编译期校验，与库「net30 编译即验证」的原则冲突 |
| 提权场景失效 | 「撤销后自注册 `IDropTarget` 再转事件」依赖跨完整性 COM 代理——正是提权下 OLE 收不到的根因；Win32 的可靠性恰恰来自没有目标 |

结论：`FileDrop` 是 Win32 路径唯一诚实的出口，两条路径事件不同由机制决定，
不是 API 取舍。

同理，**Shell 拖放图像与描述（`ShowShellDragImage` / `ShellDropTarget`）
只在 `Ole` 路径生效**：它靠 WPF 预览拖放事件驱动 `IDropTargetHelper`、
并往 OLE 数据对象写 `DropDescription`——Win32 模式既没有 OLE 会话
（无 hover 事件）、也没有数据对象（`WM_DROPFILES` 只有 HDROP 句柄），
两者都无从谈起。见 [shell-drag-image.md](shell-drag-image.md)。

拖放图像与描述的**显示者都是目标端**：源端 `IDragSourceHelper` 只是把
图像数据（`DragImageBits`）写进数据对象，真正创建并驱动拖放窗口的是
目标端的 `IDropTargetHelper`（`DragEnter` 建窗口、`DragOver` 跟随光标
并刷新描述）。因此 Win32 模式（没有 OLE 目标 → 没人调 helper）的实际
观感是：

| 部件 | 由谁显示 | Win32 模式 |
| --- | --- | --- |
| 跟随光标的拖放图像 | **目标端** helper（读源端写的 `DragImageBits`） | **无图像**——只剩源端 OLE 的默认拖放光标（ole32「指针 + 虚线方框」）。Explorer 这类源端没有自绘能力，图像彻底不显示 |
| 「复制到 X」描述 | **目标端** helper（写 `DropDescription`） | 无 |
| 放下 | — | `WM_DROPFILES` 照常投递 → `FileDrop` |

例外只有一种：**源端自带兜底绘制**（本库 `ShellDragSource` 的
`showCursorFallback`，源端另开 layered 图像窗口自画）——那是源端行为、
与目标端模式无关；外部源端不这么做。若在 Win32 路径下也要图像与描述，
只能不撤销 OLE、自实现 native `IDropTarget` 再调 helper——等于把 OLE
路径重做一遍，且其 COM 代理在提权下恰好失效（Win32 模式存在的理由）。

### 控件级拖放（panel → panel）

WPF 的控件级拖放也走 OLE，没有进程内快捷路径：源端
`DragDrop.DoDragDrop` 启动 OLE 会话（`OleDoDragDrop`），目标端由**窗口
注册的** `OleDropTarget` 接收——命中测试到鼠标下的元素后才沿元素树
raise `DragEnter`/`DragOver`/`Drop`。因此同窗口内 panel → panel 依赖
窗口级 OLE 目标：

| 场景（Win32 模式窗口） | 结果 |
| --- | --- |
| 本窗口内 panel A → panel B | **失效**（目标端没有 target） |
| 其他窗口/外部应用 → 本窗口 | **失效**（非文件数据；文件由 `WM_DROPFILES` → `FileDrop` 兜住） |
| 本窗口 → 其他 `Ole` 窗口/外部应用 | **可用**（源端 `DoDragDrop` 不依赖本窗口 target） |
| 切回 `Ole` | **恢复**（原生 target 重新注册） |

### 切换回 Ole：重新注册原生目标

WPF 的 OLE 目标注册是**无状态**的：`DragDrop.RegisterDropTarget(IntPtr)`
（internal）每次都新建 `OleDropTarget` 并 `RegisterDragDrop`；
`HwndSource` 构造时调用一次，Dispose 时计数 >0 则撤销。没有 target
字典，也没有需要复活的实例。因此切回 `Ole` 时，库反射调用该方法即可
恢复构造时同一条原生管线（命中测试 / `AllowDrop` / `Drop` 路由），
不是自建 target。

| 约束 | 说明 |
| --- | --- |
| STA | WPF 内部要求调用线程为 STA（UI 线程天然满足） |
| 空注册位 | WPF 忽略 `RegisterDragDrop` 的返回值；注册位被占用时静默失败，故必须先撤销（切换流程天然满足） |
| 降级 | 反射方法不存在或调用失败时返回 false，库保持撤销状态（不可恢复，需重建窗口） |

版本证据：.NET Framework 4.8 实测存在 `RegisterDropTarget(IntPtr)`；
net6/net8 源码同源（`HwndSource` 构造/Dispose 两处调用）；net30 按
同源实现推断，运行时反射失败自动降级。

## 基本用法

### Ole（默认）

库不自动设置 `AllowDrop`（保持 WPF 语义，由调用方控制）：

```csharp
var window = new SystemWindow { Title = "接收文件" };
window.AllowDrop = true;
window.DragOver += (s, e) =>
{
    e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
        ? DragDropEffects.Copy
        : DragDropEffects.None;
    e.Handled = true;
};
window.Drop += (s, e) =>
{
    if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
    {
        // files 与 e.GetPosition(window) 即文件列表与落点
    }
};
```

OLE 的落点由 WPF 输入命中测试决定：`Background` 为 `null` 的窗口/面板
空白区域**不参与命中测试**，拖入空白处会显示禁止光标且不触发 `Drop`。
给窗口或根容器设置背景（如 `SystemColors.WindowBrush`）即可——这是标准
WPF 行为，不是本库附加限制。`Win32` 路径按窗口矩形投递 `WM_DROPFILES`，
不受命中测试影响。

### Win32

在创建窗口时设 `FileDropMode = FileDropMode.Win32`（`Show()` 前或句柄就绪
任一时刻均可；句柄就绪时库完成接管）。收到文件时触发 `FileDrop`：

```csharp
var window = new SystemWindow
{
    Title = "接收文件（Win32）",
    FileDropMode = FileDropMode.Win32,
};
window.FileDrop += (s, e) =>
{
    // e.Files / e.Position / e.IsClientArea
};
window.Show();
```

## 生命周期与语义

```
Show → OnSourceInitialized
         ├─ FileDropMode == Win32 ?
         │    RevokeDragDrop(hwnd)          // 失败则不接管，避免双注册
         │    DragAcceptFiles(hwnd, true)   // 置 WS_EX_ACCEPTFILES
         └─ Win32 已接管 && 提权 && AllowElevatedFileDrop ?
              AllowAll(WM_DROPFILES / WM_COPYGLOBALDATA / WM_COPYDATA)
...
WM_DROPFILES → 解析文件/落点 → DragFinish → 触发 FileDrop
...
FileDropMode 切回 Ole → DragAcceptFiles(false) + 反射 RegisterDropTarget
                       （恢复 WPF 原生 OLE 目标）
Close → DragAcceptFiles(hwnd, false)（窗口销毁时系统清理放行位）
```

- **Win32 接管是原子的**：`RevokeDragDrop` 返回失败（`< 0`）时不注册
  `WM_DROPFILES`，保持原 OLE 目标，不会出现双注册。
- **`DragFinish` 恒定调用一次**：无论当前模式是否已接管（Ole 模式收到
  `WM_DROPFILES` 的异常情况也会释放 HDROP，只是不触发事件）。
- **事件在 `DragFinish` 后触发**：处理器里不需要（也不能）再释放 HDROP。
- **Win32 → Ole 可切回**：`RevokeDragDrop` 摘掉 WPF 在 `HwndSource` 创建
  时无条件注册的 OLE 目标；切回 `Ole` 时库摘除 Win32 接收并反射调用
  WPF internal 的 `DragDrop.RegisterDropTarget(hwnd)` 重新注册原生目标，
  完整恢复 `Drop`/`DragOver` 与控件级拖放（源码依据见上节）。该注册是
  无状态的（每次新建 `OleDropTarget`），重调即等同构造时的注册。
- **恢复的降级**：反射方法不存在（旧运行时）或调用失败时，库保持撤销
  状态——窗口 OLE 拖放不恢复，需重建窗口。第三方在 Win32 期间抢先注册
  了自定义 target 时，WPF 会静默忽略注册失败（不检查 HRESULT），库无法
  探测，不承诺这种场景。
- **运行时切换的方向**：`Ole ↔ Win32` 双向可切；切到 Win32 时先
  `RevokeDragDrop`，失败（目标已不存在）则不接管，保持当前状态。
- **提权放行跟随 Win32 接管**：只有成功接管的窗口才放行三消息；撤销只
  针对本库放行过的窗口——系统无引用计数，对未放行窗口 `RevokeAll` 会
  误伤其他组件的放行位。
- **Ole 模式**下库不放行任何拖放消息（放行无效，见「提权窗口接收
  拖放」）；句柄就绪时也不碰 WPF 的拖放注册，只有从 `Win32` 切回时
  才重新注册原生目标。

## 落点坐标

`DragQueryPoint` 返回落点与区域标志。**实测（Win11 26100）坐标恒为
客户区物理像素**，与 MSDN 的表述不同：

| 落点 | 返回值 | 坐标（实测） | MSDN 表述 |
| --- | --- | --- | --- |
| 客户区 | TRUE | 客户区坐标（物理像素） | 一致 |
| 非客户区 | FALSE | **仍是客户区坐标**（负值/越界） | 「屏幕坐标」——实测不成立 |

实测方法：注入真实鼠标拖动桌面文件到顶置探针窗（`WS_EX_ACCEPTFILES`
的 WinForms 窗），分别落在客户区中心与标题栏中心，`DragQueryPoint`
原始 `pt` 均等于「屏幕落点 − 客户区屏幕原点」：

| 目标点（屏幕） | fNC | 原始 pt |
| --- | --- | --- |
| 客户区中心 (1790,400) | FALSE | (121,162) |
| 标题栏中心 (1790,215) | TRUE | (121,-23) |

两行 pt 减去各自屏幕点都得到同一客户区屏幕原点 (1669,238)——非客户区
落点没有被换算成屏幕坐标。

「非客户区」是窗口真实命中的 NC 区域：标题栏（含系统图标与最小化/
最大化/关闭按钮）、边框与缩放边框、滚动条/菜单栏（若有）。DWM 阴影
不属于窗口命中区——拖到阴影上不会投递给该窗口，所以不会出现「阴影
落点」。非客户区也需要 `WS_EX_ACCEPTFILES` 窗口接收 drop：鼠标在标题栏
松开时 `WM_DROPFILES` 照常投递，只是 `DragQueryPoint` 返回 FALSE。

库直接把 `pt` 按窗口 DPI 转 DIP，**不做 `ScreenToClient`**，因此
`Position` 恒为客户区坐标系的 DIP：`IsClientArea=false` 时 `Position`
可为负或超出客户区范围（标题栏落点 y 为负，右边框落点 x 大于客户区
宽度）。测试 `Non_client_drop_point_is_already_client_coordinates` 用
fNC=1 + 负坐标合成落点，断言 `Position` 等于 `pt` 的 DIP 换算。

> 边界：其他 Windows 版本未逐一实测。若某实现确实按 MSDN 返回屏幕
> 坐标，`Position` 会明显偏离窗口（绝对值远大于客户区尺寸），可据此
> 识别。

- `Files` 为空数组表示拖放源未携带文件（合法情况，处理器应容忍）。

## 提权窗口接收拖放

UIPI 会拦掉中/低完整性进程发给提权窗口的拖放消息。Win32 路径接收文件
需要放行三条：

| 消息 | 值 | 用途 |
| --- | --- | --- |
| `WM_DROPFILES` | 0x0233 | Shell 向 `DragAcceptFiles` 窗口投递 HDROP |
| `WM_COPYGLOBALDATA` | 0x0049 | OLE 拖放跨完整性传递全局内存（未公开消息） |
| `WM_COPYDATA` | 0x004A | Shell/拖放组件传递数据块 |

`AllowElevatedFileDrop` 默认 `true`，**仅 Win32 路径已接管且当前进程提权时
生效**（非提权进程不加过滤面）：

| 值 | Win32 + 提权 | Win32 + 非提权 | Ole（任意） |
| --- | --- | --- | --- |
| `true` | 逐条放行三消息（`MSGFLT_ALLOW`） | 不做任何事 | 不放行 |
| `false` | 若本窗口已放行则逐条撤销（`MSGFLT_DISALLOW`） | 不做任何事 | 不放行 |

- **Ole 不放行**：OLE 跨完整性还依赖 `IDropTarget` 远程代理，窗口消息
  放行救不了 COM；实测放行后仍收不到（见下），放行无收益、只扩大提权
  窗口的攻击面。
- 撤销只针对本库放行过的窗口：系统无引用计数，对未放行窗口调
  `RevokeAll` 会误伤其他组件的放行位（方向是功能退化，不是安全放松）。
  详见 [uipi-message-filter.md](uipi-message-filter.md)。
- **不放行时的光标（预期边界）**：拖拽光标由**源端** Explorer 的默认
  拖放目标按目标窗口 `WS_EX_ACCEPTFILES` 样式决定（跨完整性读取窗口
  样式不受 UIPI 限制），所以提权窗口在 `AllowElevatedFileDrop=false` 时
  仍显示「可接受」的拖拽光标，松手后 `WM_DROPFILES` 被 UIPI 拦掉、
  `FileDrop` 不触发——「光标可接受 + 无事件」是正常现象。库刻意不摘该
  样式：同完整性（提权 → 提权）拖放无需放行即可接收，摘样式会一并
  破坏这条路径。
- 窗口销毁时系统自动清理放行位；运行时置 `false` 立即撤销。
- **提权场景用 Win32**：管理员启动实测（本机与另一台机器复核）——三消息
  放行后 `Ole` 仍收不到 Explorer 拖入的文件，`Win32` 可正常接收。OLE 跨
  完整性还依赖 `IDropTarget` 远程代理与拖放源行为，库不替调用方保证；
  可靠的提权文件接收用 `FileDropMode.Win32`。
- **管理员账户 / UAC 关闭**：提权判定用 `TokenElevation`（当前令牌是否
  提升），不是「是否为管理员组成员」。UAC 关闭时普通启动的进程也可能是
  High 完整性，与 Explorer 同 IL——此时 UIPI 不放行也放行不了；但 OLE
  路径的不可用与此无关（同 IL 仍收不到），Win32 路径照常。

## 安全边界

- 放行只影响**窗口消息投递**，不改变 COM 激活、文件系统 ACL、令牌权限；
  且只在提权进程的 Win32 路径上发生，Ole 窗口不放行。
- `WM_COPYDATA` / `WM_COPYGLOBALDATA` 可携带任意载荷：接收方必须校验路径
  与内容，不能因「来自 Shell」就信任。

## 相关

- [shell-drag-image.md](shell-drag-image.md)：Shell 拖放图像与描述（源端/目标端）
- [shell-drop-data.md](shell-drop-data.md)：Shell 拖放项解析（`ShellDropData`）
- [file-drop-zone.md](file-drop-zone.md)：文件拖放热区（`FileDropZone`，覆盖窗 Win32 接收，与 Ole 共存）
- [uipi-message-filter.md](uipi-message-filter.md)：提权放行（`AllowElevatedFileDrop`）
- 默认放行扩大了提权窗口的消息攻击面。敏感窗口显式设
  `AllowElevatedFileDrop = false`；不需要文件拖放的窗口也可关闭。
- 库只把路径交给处理器，**不自动打开/执行/解析**拖入文件。

## 版本矩阵

| 系统 | build | Win32 路径 | 提权放行 |
| --- | --- | --- | --- |
| XP | < 6000 | 可用（`WM_DROPFILES` 自 Win95） | 跳过（无 UIPI） |
| Vista | 6000–7599 | 可用 | 进程级 `ChangeWindowMessageFilter` |
| Win7+ | ≥ 7600 | 可用 | 窗口级 `ChangeWindowMessageFilterEx` |

`WM_DROPFILES` + `DragQueryFile`/`DragQueryPoint`/`DragFinish` 是 Win95 起的
Shell API；`RevokeDragDrop` 是 OLE 基础 API。版本分档只影响 UIPI 放行策略，
由 `Native/OsInfo` 集中管理。

## Demo

- 主窗：「新建示例窗初始模式」下拉 + 「新建示例窗初始提权放行」勾选 +
  「打开文件拖放示例窗」按钮。示例窗同时挂两条事件路径（Ole 的
  `AllowDrop`/`Drop`、Win32 的 `FileDrop`），日志按 `[Ole]`/`[Win32]`
  标注来源，均显示拖入文件与落点。
- 示例窗内两项都可对**已打开窗口实时切换**：
  - 「当前拖放模式」下拉 Ole ↔ Win32 往返，提示文本随模式更新；
    切回 Ole 是「恢复原生目标」的现场演示。
  - 「提权放行拖放消息」勾选直接设 `AllowElevatedFileDrop`（库按窗口
    状态逐条放行/撤销三消息）；仅 Win32 接管 + 进程提权时有可见差别，
    Ole 下与未提权进程切换均无效果（提示文本注明）。
  - 每次切换记入日志。
- 主窗两项只作为新建示例窗的初始值（不随 `BindSampleFromMain` 绑定）；
  初始放行勾选只在初始模式为 Win32 时可用（Ole 下禁用）。
- 管理员启动 Demo 时 Ole 收不到拖放（见上），示例窗内切到 Win32
  验证提权接收，并勾/取消放行对比拦截效果。

## 验证

| 测试 | 覆盖 |
| --- | --- |
| `FileDropTests.Defaults_are_ole_and_allow_elevated` | 默认值 |
| `FileDropTests.Synthetic_drop_files_parses_directly` | 合成 DROPFILES 的解析与 Unicode 封送 |
| `FileDropTests.Win32_mode_registers_accept_files` | Win32 接管后 `WS_EX_ACCEPTFILES` 置位 |
| `FileDropTests.Win32_mode_raises_file_drop_with_paths_and_point` | `WM_DROPFILES` → 文件列表/落点/事件 |
| `FileDropTests.Non_client_drop_point_is_already_client_coordinates` | 非客户区落点：pt 已是客户区坐标，直接转 DIP |
| `FileDropTests.Ole_mode_does_not_raise_file_drop` | Ole 模式不触发事件、不注册位 |
| `FileDropTests.Switching_back_to_ole_restores_wpf_drop_target` | Win32 → Ole 恢复原生目标（再切 Win32 接管成功反证） |

手工：Demo 示例窗内 Ole → Win32 → Ole 往返切换，每态各拖入文件（日志
来源标注应随切换变化，切回 Ole 后 `[Ole]` 重新出现）；以管理员身份重启
Demo 后重复——Ole 收不到（实测）、Win32 可接收；Win32 态下示例窗内
勾/取消提权放行，应即时切换能否接收（非提权进程切换无可见差别）。
