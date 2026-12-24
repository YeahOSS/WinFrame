# Shell 拖放图像

> **定位 · 库的 Shell 集成面**：接收侧（目标端）天然是窗口行为——OLE
> 目标绑定在 HWND 上。本篇的源端不是：发起拖放仍由调用方调用 WPF 的
> `DragDrop.DoDragDrop`，库不替换它，只补 WPF 缺失的 Shell 拖放协议
> （图像注入、文件数据对象的 Shell 语义），与源窗口零绑定、任何控件
> 拖出内容都可用。边界口径：**窗口内容拖出时的 Shell 观感完整性**，
> 不是窗口行为——后续非窗口维度的特性按同一口径先过定位。

WPF 的拖放是 OLE 的薄封装，**不支持 Shell 的拖放图像**（拖动时跟随光标的
半透明位图与「复制/移动」描述）。本库通过 `IDragSourceHelper2` 补齐源端：
拖动时由 Shell 渲染自定义图像；拖放数据对象同时具备完整 Shell 语义
（`FileDrop` / `FileNameW` / `Shell IDList Array`）。

本篇覆盖两层：**源端**（把文件/数据拖出去，Shell 渲染自定义图像）与
**目标端**（接收拖放时显示 Shell 图像与「复制/移动」描述）。文件接收
本身（OLE/Win32 数据与事件）见 [file-drag-drop.md](file-drag-drop.md)。

| 成员 | 说明 |
| --- | --- |
| `ShellDragSource.DoDragDrop` | 以任意 WPF 数据对象发起拖放，可带自定义图像 |
| `ShellDragSource.DoDragDropFiles` | 文件路径便捷重载：优先 `SHCreateDataObject`，失败回退自实现 `CF_HDROP` |
| `showCursorFallback` 参数 | 默认 `true`：Shell 分层拖放窗口不可用时用图像窗口兜底（光标仍是系统光标，见「兜底图像」） |
| `ShellDataObject` | 自实现 COM 数据对象（可精细控制格式与介质） |
| `WindowBase.ShowShellDragImage` / `DropDescriptionRequested` | 目标端**内置**落点：接收拖放时显示 Shell 图像与描述（不耦合 `AllowDrop`） |
| `ShellDropTarget` | 落点实现与静态工具（`SetDropDescription` / `GetKeyStateEffect`）；非 `WindowBase` 宿主手动挂接 |
| `ShellDropDescriptionEventArgs` | 描述请求参数（Message / Insert 自定义文案 + Target 命中元素） |
| `DragImage`（internal） | `ImageSource` → 非预乘 Bgra32 物理像素快照 |

```csharp
// 最常用：拖出文件 + 自定义图像（offset 缺省 = 图像左下角贴合光标）
DragDropEffects result = ShellDragSource.DoDragDropFiles(
    dragSource: card,                 // 任意 DependencyObject/Visual（取 DPI 用）
    files: new[] { path1, path2 },
    allowedEffects: DragDropEffects.Copy | DragDropEffects.Move,
    dragImage: imageSource);

// 完整重载：自定义图像内热点位置 + 关闭兜底图像
ShellDragSource.DoDragDropFiles(card, files, effects, imageSource,
    dragImageOffset: new Point(24, 24), showCursorFallback: false);
```

## 为什么必须走 COM

Shell 拖放图像不是 OLE 标准，而是**数据对象上的私有格式**：源端把图像写进
`DragImageBits`（`SHDRAGIMAGE` 头 + 32bpp DIB），并在拖放期间提供
`DragWindow` / `IsShowingLayered` 等状态格式；目标端（资源管理器、Outlook）
见到这些格式才绘制拖放图像与描述。WPF 完全不写这些格式，也没有对应 API。

系统提供的 `CLSID_DragDropHelper` 组件实现了 `IDragSourceHelper2`：调用
`InitializeFromBitmap` 后，它把上述格式写进**你交给它的数据对象**，并在
拖放全程维护拖放窗口。

关键约束：helper 写入的数据对象必须与交给 `DragDrop.DoDragDrop` 的是
**同一个 COM 实例**，否则目标端看不到图像。WPF 的 `DataObject` 有
`internal DataObject(ComTypes.IDataObject)` 构造（库内反射获取），用于把
自实现 COM 数据对象包成 WPF 数据对象但保持底层实例不变：

```
ShellDataObject（托管 COM 对象，CCW 暴露）
        │
        ├─ new DataObject(comDataObject)   ← 反射 internal 构造
        │        │
        │        └─ 交给 DragDrop.DoDragDrop（WPF 只做转发）
        │
        └─ 交给 IDragSourceHelper2.InitializeFromBitmap
                 └─ 向同一实例写入 DragImageBits / DragWindow
```

## 源端调用序列

```
① 构建数据对象
   ├─ DoDragDropFiles：SHCreateDataObject → 完整 Shell 格式
   │    同父目录：共同父目录 PIDL + 相对子 PIDL
   │    跨目录：  桌面 PIDL + 绝对子 PIDL
   │    仅旧系统/路径无效/调用失败 → ShellDataObject.SetFileDrop
   └─ DoDragDrop     ：复用传入的 ShellDataObject，或 FromDataObject 转换
② 反射构造 WPF DataObject(comDataObject)
③ DragDropHelper.SetFlags(DSH_ALLOWDROPDESCRIPTIONTEXT)
④ DragDropHelper.InitializeFromBitmap(SHDRAGIMAGE, comDataObject)
   └─ 成功：HBITMAP 所有权转移给 helper（调用方不得再删除）
      失败：调用方 DeleteObject
⑤ DragDrop.DoDragDrop(visual, wpfDataObject, allowedEffects)
   └─ GiveFeedback（每次光标反馈，都自己接管光标）
        ├─ IsShowingLayered 或有效 DragWindow（Shell 在显示图像）
        │    ├─ PostMessage(DDWM_UPDATEWINDOW) 刷新拖放窗口
        │    └─ 光标 = 纯箭头（可放置）/ 禁止符号（effect = None）
        ├─ 两者都不可用且未关闭兜底
        │    ├─ 图像 = 独立 layered 窗口（跟随光标）
        │    └─ 光标 = 系统光标（Cursors.Arrow / Cursors.No）
        └─ 无图像 → 不接管，保持 WPF 默认
⑥ finally：移除 GiveFeedback 处理器；Mouse.OverrideCursor = null；
   若数据对象由本库转换而来则 Dispose
```

要点：

- `SetFlags(DSH_ALLOWDROPDESCRIPTIONTEXT)` 必须在 `InitializeFromBitmap`
  之前调用（允许目标端写描述文本）；旧版 helper 无此方法时忽略失败。
- `DDWM_UPDATEWINDOW` 让 Shell 重算拖放窗口位置：源窗口状态（滚动、高亮）
  变化后投递即可刷新；本库挂 `GiveFeedback` 每帧投递，幂等且开销可忽略。
- **光标与图像是两个部件**：拖放窗口只画图像，指针负责指示落点。
  OLE 的默认拖放光标（`DRAGDROP_S_USEDEFAULTCURSORS`）是 ole32 内置
  的「箭头 + 虚线方框」（资源 2/3，实测导出确认），与 Explorer 的
  纯指针观感不同；本库在 `GiveFeedback` 中自己接管：可放置 → 系统
  纯箭头，`effect = None` → 禁止符号（WPF 内置 `Cursors.Arrow` /
  `Cursors.No`，随系统光标方案与 DPI）。光标本身不区分效果——系统
  没有 Copy「+」角标之类的叠加；效果差异只体现在 `DropDescription`
  的图标（复制/移动/链接，见「目标端」）与拖放图像上。
- 标 `Handled` 但不设 `Mouse.OverrideCursor` 会让 OLE 收到 `S_OK`
  且光标不刷新，表现为「只有图像、没有指针」——两种接管分支必须
  成对设置。
- 无图像（未提供或渲染失败）时保持 `GiveFeedback` 默认——不覆盖
  目标端的光标反馈。
- 拖放图像一次会话固定：DPI 在拖放开始时取样，拖动中跨显示器不重算
  （helper 图像与兜底图像窗口共用同一份快照）。

## ShellDataObject 语义

自实现 `ComTypes.IDataObject`（同时实现 `System.Windows.IDataObject` 视图）。
介质支持两类：**HGLOBAL**（文件列表、Shell 格式、拖放位图，读写）与
**ISTREAM**（仅 helper 写入的 `DragContext`，需拷贝）：

| 方法 | 行为 |
| --- | --- |
| `SetData(fRelease: true)` | **接管**传入介质；`false` 时深拷贝（HGLOBAL 复制内容，ISTREAM 走 `IStream::Clone`） |
| 同格式再次 `SetData` | 释放旧介质后替换 |
| `GetData` | 返回**深拷贝**（调用方负责 `ReleaseStgMedium`）；缺失格式/已释放返回**空介质**（`S_OK`、`tymed=0`），不抛异常 |
| `QueryGetData` | 命中 `S_OK`，否则 `DV_E_FORMATETC`（int 返回，不经托管异常） |
| `EnumFormatEtc` | 受管枚举器（CLR 提供跨进程封送，与 WPF `DataObject` 同路）；非 `DATADIR_GET` 返回空枚举器 |
| `GetCanonicalFormatEtc` | 返回 `DATA_S_SAMEFORMATETC`（S_FALSE 类成功码：没有不同的规范形式，输出与输入相同、`ptd` 置空）；与 WPF/WinForms `DataObject` 一致，`E_NOTIMPL` 会让部分目标端按失败处理 |
| `DAdvise` / `DUnadvise` / `EnumDAdvise` | 不支持（`DAdvise`/`EnumDAdvise` 返回 `OLE_E_ADVISENOTSUPPORTED`，`DUnadvise` 静默） |
| `Dispose` | 释放全部介质；之后格式不可见（`GetData` 返回空介质，`SetData` 静默忽略并释放 `fRelease` 介质） |

**ISTREAM 为何必须支持**：`IDragSourceHelper2.InitializeFromBitmap` 把拖放
状态写进 `DragContext` 格式，介质是 `TYMED_ISTREAM`。若 `GetData` 只克隆
HGLOBAL，目标端读取 `DragContext` 得到 `DV_E_TYMED`，helper 的拖放窗口
（`DragWindow`）建不起来——**拖放能完成，但没有跟随光标的预览图像**。
修复方式：`TryClone` 对 `TYMED_ISTREAM` 调用 `IStream::Clone` 返回副本。

**格式匹配**：`FORMATETC.lindex = -1` 在存储侧与查询侧都表示「任意索引」，
因此存储 `-1` 可满足任意查询索引，查询 `-1` 接受任意存储索引。Shell
目标端读 `DragImageBits` 常传 `lindex = 0`，严格相等会全部失配。

**调试器下不中断**：拖放目标会探测大量不存在的格式（`DragWindow`、
`IsComputingImage`、`Shell ID List Array` 等）。若 `GetData` 对缺失格式
抛托管 `COMException`，VS 调试器按「首次异常」反复中断，表现为拖放卡死。
因此本实现**所有 COM 接口方法都不抛托管异常**：缺失格式返回空介质
（`S_OK`、`tymed=0`，目标端按无数据放弃），与 WPF / WinForms `DataObject`
的语义一致；严格的存在性判断交给 `QueryGetData`（返回 `DV_E_FORMATETC`）。

便捷写入：`SetText`（CF_UNICODETEXT）、`SetFileDrop`（手工编码
`DROPFILES` 头 + UTF-16 双 NUL 多字符串）、`SetBytes`、`SetData(object)`
（`string` / `string[]` / `byte[]` / `Stream`）。

## SHCreateDataObject 的两种构造方式

`DoDragDropFiles` 按文件位置自动选择，无需调用方判断。**跨目录同样走
`SHCreateDataObject`**：桌面 shell folder 是唯一接受绝对 child PIDL 的
folder，以桌面 PIDL 作 `pidlFolder`、绝对 PIDL 作 `apidl` 即可。

| | 同父目录 | 跨目录 |
| --- | --- | --- |
| `pidlFolder` | 共同父目录（`ILClone`+`ILRemoveLastID`） | 桌面 PIDL（`SHGetSpecialFolderLocation(CSIDL_DESKTOP)`） |
| `apidl` | 相对子 PIDL（`ILFindLastID`） | 每项的绝对 PIDL（`ILCreateFromPathW` 原值） |
| 暴露格式 | FileDrop / FileNameW / **Shell IDList Array** 等 | 同左 |
| 拖放图像 | 支持（helper 写进数据对象，与构造方式无关） | 支持（同上） |

**为什么不能混用**：若跨目录时仍用首项父目录 + 相对子 PIDL，系统不报错，
但会把不在该目录下的项**静默解析成「该目录下的同名文件」**（实测
`C:\a\alpha.txt` + `C:\b\beta.txt` 会生成 `C:\a\alpha.txt` +
`C:\a\beta.txt`）。所以先 `ILIsEqual` 判定同父，不同父才切换桌面 PIDL。

回退自实现 `CF_HDROP` 只发生在 Vista 以下、路径无效或
`SHCreateDataObject` 调用失败时（此时只有 FileDrop / FileNameW，无
Shell IDList Array）。

所有 PIDL 用 `ILFree` 释放；返回的原生 COM 对象在拖放结束后
`Marshal.FinalReleaseComObject`。

## 图像：DPI 与 alpha

`DragImage`（`ImageSource` → 位图）：

```
ImageSource
  → DrawingVisual → RenderTargetBitmap(Pbgra32, 96 DPI)
      尺寸 = round(源 DIP 尺寸 × TransformToDevice)   ← 物理像素
  → FormatConvertedBitmap(Bgra32)                    ← 反预乘
  → CopyPixels → CreateDIBSection
      负高度（自顶向下）、BI_RGB、32bpp
```

- **必须非预乘**：Shell 按 Bgra32 直通 alpha；预乘图像会出现暗边。
- DPI 取样用 `PresentationSource.CompositionTarget.TransformToDevice`
  （net30 无 `VisualTreeHelper.GetDpi`）；混 DPI 下图像按源窗口缩放比输出。
- `SHDRAGIMAGE.ptOffset` 是**光标在图像内的位置**，默认 `(0, Height)`：
  图像左下角贴合光标（Shell 常规观感）。单位是物理像素（DIP × 缩放）。
- `crColorKey = 0xFFFFFFFF`：32bpp 带 alpha 时不使用色键，填满仅为结构完整。
- 尺寸上限 4096 像素，超出视为不可渲染（返回 null，拖放继续但无图像）。

## 兜底图像

Shell 分层拖放窗口不是必然存在：该窗口由**目标端**的 helper 创建
（源端只提供 `DragImageBits` 数据），**提权进程里 UIPI 会拦截 Shell
消息**，旧系统或 `CLSID_DragDropHelper` 注册缺失时目标端 helper 也建
不起窗口——此时拖动全程没有任何图像反馈（源端本身不画图像）。`showCursorFallback`（默认 `true`）启动兜底：
**只补图像，不碰光标**——图像由独立的 layered 窗口绘制，指针直接用
WPF 内置的系统光标（`Cursors.Arrow` / `Cursors.No`），与「Shell 在显示
图像」分支完全同一套光标逻辑：

```
GiveFeedback
  ├─ IsShowingLayered 或有效 DragWindow → Shell 在显示图像，不接管
  └─ 两者都不可用 → 兜底
       图像：DragImageWindow（WS_EX_LAYERED 顶层窗口）
         DragImage（非预乘 Bgra32 物理像素）
           → 预乘 alpha → CreateDIBSection
           → UpdateLayeredWindow（SourceConstantAlpha = 75%，
             系统混合时再乘在 per-pixel alpha 上）
           → 首次显示 SetWindowPos(HWND_TOPMOST)
       光标：Cursors.Arrow（可放置）/ Cursors.No（effect = None）
             ——系统光标，形状/尺寸/阴影/热点按用户指针方案与 DPI 渲染
       位置：窗口左上角 = GetCursorPos − 图像内偏移（物理像素）
```

| 项 | 处理 |
| --- | --- |
| 架构 | 图像由 layered 窗口绘制、光标是系统光标——不加载 `.cur` 文件、不做位图缩放、不复刻光标；指针永远是系统自己的样子（指针方案、指针大小、DPI 缩放、阴影全部正确） |
| 光标 | `Cursors.Arrow` / `Cursors.No`（WPF 内置系统光标），与「Shell 在显示图像」分支共用；`effect & ~Scroll == None` 时切禁止符号 |
| 图像不透明度 | 75%，经 `UpdateLayeredWindow` 的 `SourceConstantAlpha` 交给系统混合器（不改像素数据） |
| 图像窗口样式 | `WS_EX_LAYERED`（per-pixel alpha）+ `TOOLWINDOW`（不进 Alt+Tab）+ `NOACTIVATE`（不抢焦点）+ `TRANSPARENT`（鼠标命中穿透，目标端判定不受图像遮挡）+ `TOPMOST`（跟随拖动置顶） |
| 偏移与定位 | `dragImageOffset`（DIP）按拖放开始 DPI 换算为物理像素，与 `SHDRAGIMAGE.ptOffset` 同义；窗口左上角 = 光标屏幕坐标 − 偏移，默认 `(0, Height)` 即图像底边贴指针 |
| 更新时机 | 每次 `GiveFeedback` 用 `GetCursorPos` 定位（OLE 拖动中高频回调，移动 layered 窗口开销很小）；光标随 effect 在箭头/禁止符号间切换 |
| 防双图像 | 判据是「`IsShowingLayered` **或** 有效 `DragWindow` 任一存在」——宁可少兜底，也不在 Shell 图像之上再叠一个；Shell 图像恢复显示时隐藏窗口 |
| 代价 | 兜底期间目标端自定义光标（来自 `IDropTarget::GiveFeedback`）被覆盖；需要完整目标端反馈时设 `showCursorFallback: false`，接受无图像 |
| 失败降级 | 图像窗口创建失败 → 不接管（无图像，光标与拖放照常） |

## 组件实例的创建：绕开 ComImport 类激活

源端（`IDragSourceHelper2`）与目标端（`IDropTargetHelper`）的 helper 一律
经 `DragDropHelperFactory.Create<T>()` 创建，**不用 `new DragDropHelper()`**：

| | `new [ComImport] 类` | `CoCreateInstance` + `GetUniqueObjectForIUnknown` |
| --- | --- | --- |
| 包装来源 | CLR 的 RCW 缓存（按 IUnknown 指针复用） | 每次新建，绕开缓存 |
| 本组件是进程内单例 | 每次激活返回**同一 IUnknown 指针** → 复用旧包装 | — |
| 跨公寓（每个 STA 线程一个公寓） | 拿到属于别的公寓的包装，调用即失败 | 正常 |
| net30 | 唯一可用（无 `GetUniqueObjectForIUnknown`，.NET 4.0 才引入） | 不可用 |

症状是 `ShellDropTarget.IsSupported = false`、源端拖放图像静默消失（都被
兜底捕获成了「无 helper」降级）。测试宿主**每个用例新建一个 STA 线程**，
故该失败在测试里必现；应用通常单公寓，不易察觉但同样脆。

net30 走条件编译回落类激活——测试不覆盖该 TFM，行为由该 TFM 的消费侧验证。

## 目标端

目标端 helper（`IDropTargetHelper`）让**接收方**窗口显示源端注入的
Shell 拖放图像，并在拖放窗口下方显示「复制/移动到 …」描述。WPF 的
`AllowDrop`/`Drop` 只处理数据、不显示图像——这一层由本库补齐，且
**`WindowBase` 已内置、零配置**（被动能力，与 `FileDrop` 同族）：

```csharp
// 接收拖放仍由窗口自己开（库不耦合 AllowDrop）
window.AllowDrop = true;
window.DropDescriptionRequested += (s, e) =>   // 可选：自定义描述文案
{
    e.Message = "复制到 %1";
    e.Insert = "WinFrame";
};
window.ShowShellDragImage = false;             // 可选：关掉图像与描述
```

```
WindowBase 句柄就绪（ShowShellDragImage 默认 true）
  └─ 内置落点订阅预览事件 DragEnter / DragOver / DragLeave / Drop
       ├─ DragEnter：GetCursorPos（屏幕物理像素）→ helper.DragEnter(hwnd, 数据对象, effect)
       ├─ DragOver ：描述变化才写 DropDescription → helper.DragOver(pt, effect)
       ├─ Drop     ：写描述 → helper.Drop(pt, effect)
       └─ DragLeave：拖动仍在接收区（左键按住）才保持会话；否则 helper.DragLeave()
```

| 项 | 处理 |
| --- | --- |
| 内置位置 | `WindowBase.ShowShellDragImage`（DP，默认 `true`）+ `DropDescriptionRequested` 事件；落点在句柄就绪时挂接、窗口关闭时释放 |
| 不耦合 `AllowDrop` | 库恒不改 `AllowDrop`——接收与否归用户（WPF 习惯）；未接收拖放时预览事件不来，内置部分零 helper 调用 |
| 接收路径 | **只在 `Ole` 接收路径生效**（即 WPF `AllowDrop`）：`FileDropMode.Win32` 撤销了 OLE 目标，既无 hover 事件也无数据对象，图像与描述都不显示（拖放图像的显示者本就是目标端 helper，源端只提供 `DragImageBits` 数据，见 [file-drag-drop.md](file-drag-drop.md)） |
| 非 `WindowBase` 宿主 | 手动 `new ShellDropTarget(window)`（同一实现）；静态工具 `SetDropDescription` / `ClearDropDescription` / `GetKeyStateEffect` 也在该类上 |
| 观察者式 | 挂 `Preview*` 事件但不标 `Handled`、不改 `Effects`——应用自己的 `AllowDrop`/`Drop` 逻辑照常 |
| 坐标 | 一律 `GetCursorPos` 屏幕**物理像素**（拖放点就是光标位置），不经过 DIP 换算 |
| effect | WPF `DragDropEffects` 与 OLE `DROPEFFECT` 数值一致（Copy=1/Move=2/Link=4）；helper 只接受单值，按 Copy > Move > Link 归并，`Scroll` 位剔除 |
| 描述 | `DROPDESCRIPTION`（图标类型 + 主文案 + 插入文案，定长 260 宽字符、截断 259）写进源数据对象的 `DropDescription` 格式；**图标是效果差异的唯一体现**（光标本身没有 Copy「+」角标），仅当源端设置 `DSH_ALLOWDROPDESCRIPTIONTEXT` 才允许写 |
| 描述格式化 | `Message` 是**格式串**（不是成品文案）且以**高亮**渲染；`%1` 处由 `Insert` 替换，**替换进去的那段为普通字体**（字面 `%` 写 `%%`）。系统同款文案：`复制到 %1` / `移动到 %1` / `在 %1 创建链接`——例：`Message = "复制到 %1"`、`Insert = "WinFrame"` → 「<高亮>复制到</高亮> WinFrame」；`Message` 里没有 `%1` 时 `Insert` 不会显示 |
| 修饰键 | `ShellDropTarget.GetKeyStateEffect(keyStates, allowedEffects)` 按系统惯例推导：Ctrl = 复制、Shift = 移动、Ctrl+Shift / Alt = 链接（系统文案「在 %1 创建链接」）；与源端允许效果求交，不被允许 → `None`（禁止放下）；无修饰键取默认（Copy > Move > Link）。调用方在 `PreviewDragEnter/Over` 设置 `e.Effects`，并在窗口显示前订阅（内置落点在句柄就绪时挂接），描述图标才能读到同一份效果 |
| 描述时机 | `DropDescriptionRequested` 每次 `DragOver` 触发，文案/图标**变化时才写**（跨进程 `SetData` 有开销）；未订阅不写，沿用系统默认 |
| 数据对象 | 取 `e.Data` 的 COM 视图（`ComTypes.IDataObject`）；不是 COM 数据对象时不调用 helper |
| `ShowShellDragImage` | 默认 `true`；`false` 时完全不调用 helper——无图像、无描述，拖放本身照常（手动挂接时是 `ShellDropTarget.ShowDragImage`） |
| 生命周期 | 窗口 `Closed` 自动解绑；`Dispose` 幂等；helper 缺失（`IsSupported = false`）时静默降级 |
| 异常防护 | 事件处理与 helper 调用全程兜底捕获异常——本类运行在 OLE 拖放的 **COM 边界内**，异常穿出去会直接终止进程；拖放能力失败绝不能影响拖放本身 |

### 局部拖放（窗口内只有部分区域接收）

落点内置在窗口、挂的是 `Preview*`（隧道）事件，路由从根开始——**窗口
内任一 `AllowDrop` 元素接收拖放都能看到**，Panel/控件局部接收无需额外
挂接。

窗口内多个 `AllowDrop` 元素之间切换时，WPF 会在旧元素上引发
`DragLeave`——本库按「光标是否仍在本窗口之上」（`WindowFromPoint` +
顶层窗口比较，被其它窗口覆盖同样判为已离开）**且拖动仍在进行**
（左键按住，`KeyStates` 含 `LeftMouseButton`）区分：

| 光标位置 / 时机 | 处理 |
| --- | --- |
| 窗口外 | 结束会话（`helper.DragLeave()`） |
| 窗口内、仍落在接收区（点命中 `AllowDrop` 元素）且左键按住 | 保持会话：`DragEnter` 不重建 helper、描述不重写 |
| 窗口内、不接收的区域 | 结束会话（图像消失）——那里没有拖放事件再驱动拖放窗口，保持会话会让图像停在原地不跟随光标；光标禁止由系统按 `effect = None` 显示。移回接收区会重新 `DragEnter` |
| 禁止放下/取消时松手 | 结束会话——OLE 不发 `Drop` 而直接发 `DragLeave`，光标还在接收区上但左键已抬起 |

**禁止放下为什么靠键态区分**：窗口内切换接收区引发的 `DragLeave` 来自
WPF `OleDragOver`，键态是 OLE 传入的真实键态（拖动中必含
`LeftMouseButton`）；禁止放下/取消时 OLE 不调用 `Drop`，而是直接调用
`OleDragLeave`，WPF 固定传 0 键态（`KeyStates = None`）。早先只按
「光标仍在接收区」判保持会话，松手后被误判为接收区切换、
`helper.DragLeave()` 从未调用，拖放窗口（`SysDragImage`）残留
（Win10/Win11 均复现，非系统差异）。判据封装在
`ShellDropTarget.ShouldKeepDragLeaveSession`。

（Demo「局部拖放示例窗」即此场景：窗口 `AllowDrop = false`，两个
`Border` 接收区各自定制文案，区域外图像消失。）

需要**按区域**给不同文案时，用 `DropDescriptionRequested` 的 `Target`
——它是**本地声明 `AllowDrop` 的接收元素**（`AllowDrop` 是继承属性，
落在接收区内子元素上时事件源是那个子元素，`Target` 会归到接收区本身；
窗口级接收时为窗口）：

```csharp
window.DropDescriptionRequested += (s, e) =>
{
    e.Message = e.Target is Border ? "复制到 %1" : "移动到 %1";
    e.Insert = "WinFrame";
};
```

静态方法 `ShellDropTarget.SetDropDescription(data, effect, message, insert)`
/ `ClearDropDescription(data)` 供手动控制（`Clear` 写 `DROPIMAGE_INVALID`，
恢复系统默认）。`ShellDropTarget` 与源端 `ShellDragSource` 同属「库的
Shell 集成面」（见开篇定位）：源端不挂钩窗口，目标端天然是窗口行为。

## 版本与降级

| 能力 | 门槛 | 缺失时 |
| --- | --- | --- |
| `IDragSourceHelper2` | Win2000+（`DSH_ALLOWDROPDESCRIPTIONTEXT` 需 Vista+） | 组件创建失败 → 无图像，拖放照常 |
| `SHCreateDataObject` | Vista+ | 回退自实现 `CF_HDROP`（无 Shell 扩展格式） |
| `DDWM_UPDATEWINDOW` | Vista+ | 投递无效，图像位置不刷新 |
| 兜底图像窗口（`UpdateLayeredWindow`） | Win2000+ | 创建失败 → 无图像，光标与拖放照常 |
| `IDropTargetHelper` | Win2000+（`DropDescription` 描述需 Vista+） | 组件创建失败 → `IsSupported = false`，无图像/描述，拖放照常 |
| 反射 internal `DataObject(ComTypes.IDataObject)` | 现存所有 .NET WPF 版本 | 反射失败 → 抛 `InvalidOperationException`（仅当数据对象不是 `ShellDataObject`） |

失败原则：**拖放本身永不因图像能力缺失而失败**——所有图像路径静默降级。

## Demo 与验证

- Demo「打开 Shell 拖放图像示例窗」：两张可拖卡片（同目录 → SH 同父模式；
  跨目录 → SH 桌面 PIDL 模式），拖动时显示自定义渐变卡片图像。
  勾选框「Shell 分层拖放窗口不可用时，用图像窗口 + 系统光标兜底」对应
  `showCursorFallback`（默认勾选）。
- Demo「打开 Shell 拖放落点示例窗」：从资源管理器/桌面拖文件进来，
  显示 Shell 拖放图像与描述（Message 普通字体 + Insert 蓝色高亮）；
  按 Ctrl / Shift / Ctrl+Shift 切换 复制 / 移动 / 链接，描述图标
  与文案跟随；勾选框对应 `ShowShellDragImage`（取消后 helper 完全不参与）。

| 测试 | 覆盖 |
| --- | --- |
| `ShellDataObjectTests`（17 条） | COM 往返、文本/文件格式编码、`fRelease` 接管与克隆、ISTREAM 介质（`DragContext`）、lindex 通配、`GetCanonicalFormatEtc`、Dispose 语义、枚举、WPF 视图 |
| `ShellDataObjectFactoryTests`（2 条） | 同目录文件暴露三种 Shell 格式；跨目录（桌面 PIDL）同样成功且 FileDrop 路径保持原样 |
| `DragImageTests`（3 条） | 1:1 渲染、预乘反算、PresentationSource DPI 缩放 |
| `DragImageWindowTests`（2 条） | 图像窗口创建/移动/隐藏/释放、退化输入返回空（光标由 WPF 系统光标提供，不在此测） |
| `ShellDragSourceTests`（2 条） | `InitializeFromBitmap` 写回 `DragImageBits`、WPF DataObject 桥接同一实例 |
| `ShellDropDescriptionTests`（4 条） | `DROPDESCRIPTION` 往返、效果→图标映射、清除语义、超长截断 259 |
| `ShellDropTargetTests`（4 条） | 构造不碰 `AllowDrop`、`IsSupported`、释放幂等、null 校验、修饰键效果推导（含不允许 → None）、DragLeave 会话保持判定（窗口内切换 vs 禁止放下松手） |
| `WindowShellDropImageTests`（1 条） | 内置落点默认开关、不改 `AllowDrop`、开关往返 |

手工：拖动示例卡片到资源管理器/桌面（图像与文件落位），到 Outlook
（`SHCreateDataObject` 来源的附件行为差异），混合 DPI 屏下图像尺寸，
以及**以管理员身份运行 Demo**：确认受 UIPI 影响时兜底图像窗口接管、
光标保持系统默认样式，取消勾选后无图像。
目标端：从资源管理器拖文件到落点示例窗（Shell 图像 + 中文描述，
插入文案蓝色高亮）；按住 Ctrl / Shift / Ctrl+Shift 应看到描述图标
（复制/移动/链接）与文案跟随；取消 `ShowDragImage` 后无图像
无描述，`Drop` 事件照常收到文件。禁止放下后松手：拖非 FileDrop 数据
（如桌面回收站/此电脑）到「文件拖放示例窗」（`DragOver` 置 `None`）
松手，图像消失无残留；局部拖放示例窗内同一接收区移动保持会话
（图像不重建），移到不接收区域或松手后图像消失。

## 安全边界

- 拖放数据由源进程提供，目标端读取即信任：本库不自动打开/执行被拖文件。
- 提权进程作为源拖到中完整性目标：数据对象跨完整性读取受 COM 代理与
  UIPI 约束，以实测为准；本库不承诺可用。
- `DragImageBits` 等格式是公开的 Shell 约定，不引入额外攻击面。

## 相关

- [file-drag-drop.md](file-drag-drop.md)：接收侧（`FileDropMode` / `AllowElevatedFileDrop`）
- [shell-drop-data.md](shell-drop-data.md)：Shell 拖放项解析（回收站/此电脑等虚拟项，`ShellDropData`）
