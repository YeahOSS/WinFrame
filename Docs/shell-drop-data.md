# Shell 拖放项解析（ShellDropData）

> **定位 · 库的 Shell 集成面**：接收侧解析辅助，**只读**——不打开/执行任何
> 项，不改 `AllowDrop` / `Effects` / `Drop` 事件语义，也不新增窗口事件；
> 是否接收仍由调用方在 `DragOver` 里决定。虚拟项没有文件系统路径，库不把
> 它们伪装成 `FileDrop`。与 [shell-drag-image.md](shell-drag-image.md) 同一
> 口径：目标端天然是窗口行为；源端 `DoDragDropFiles` 生成的
> `Shell IDList Array`，目标端在这里补上读取，形成闭环。

WPF 的拖放只认 `FileDrop`（`CF_HDROP`）。桌面**回收站 / 此电脑**、开始
菜单磁贴（控制面板、运行…）这类 Shell 命名空间项根本没有文件系统路径，
拖放数据里只有 **`Shell IDList Array`**（CIDA：一串 PIDL）——WPF 的
`GetDataPresent(FileDrop)` 为 `false`，默认处理会直接拒绝放下。本库提供
`ShellDropData.Read`：从 OLE 数据对象解析出被拖项（显示名、Shell 解析名、
文件系统路径），由调用方决定怎么用。

| 成员 | 说明 |
| --- | --- |
| `ShellDropData.Read(IDataObject)` | 解析拖放数据对象里的被拖项（仅 Ole 路径：需要拖放事件的 `IDataObject`）；无可用格式 / 畸形 / 非 COM → 空数组，不抛 |
| `ShellDropItem.DisplayName` | 系统本地化显示名（「回收站」「此电脑」；文件项为文件名） |
| `ShellDropItem.ParsingName` | 权威标识（Shell 解析名）：`::{645FF040-...}` 或完整路径 |
| `ShellDropItem.FileSystemPath` | 文件系统路径；**虚拟项为 null** |

```csharp
window.AllowDrop = true;
window.DragOver += (s, e) =>
{
    bool fileDrop = e.Data.GetDataPresent(DataFormats.FileDrop);
    bool shellItem = ShellDropData.Read(e.Data).Length > 0;
    // 目标效果必须落在源端允许范围内（回收站/此电脑只允许 Move|Link）
    e.Effects = fileDrop || shellItem
        ? ShellDropTarget.GetKeyStateEffect(e.KeyStates, e.AllowedEffects)
        : DragDropEffects.None;
    e.Handled = true;
};
window.Drop += (s, e) =>
{
    foreach (ShellDropItem item in ShellDropData.Read(e.Data))
    {
        // item.DisplayName / item.ParsingName / item.FileSystemPath（虚拟项 null）
    }
};
```

## 实测：各拖动源的数据（Win11 26100）

| 拖动源 | `FileDrop` | 数据格式要点 | CIDA 解析结果 |
| --- | --- | --- | --- |
| 桌面「回收站」 | 否 | Shell IDList Array、Preferred DropEffect(=4 Link)、DragImageBits 等 11 个 | 显示名「回收站」；解析名 `::{645FF040-5081-101B-9F08-00AA002F954E}`；文件系统路径取不到（`SIGDN_FILESYSPATH` → `0x80070057`） |
| 桌面「此电脑」 | 否 | Shell IDList Array、Preferred DropEffect 等 6 个 | 显示名「此电脑」；解析名 `::{20D04FE0-3AEA-1069-A2D8-08002B30309D}`；无路径 |
| 开始菜单磁贴「运行...」 | 否 | Shell IDList Array、UsingDefaultDragImage 等 6 个 | 显示名「Run...」；解析名 `::{2559A1F3-21D7-11D4-BDAF-00C04F60B9F0}`；无路径 |

三者都没有 `FileDrop`，也没有 `FileNameW`；`Shell IDList Array` 是唯一
出现项身份的地方（注意格式名是 `Shell IDList Array`，`IDList` 连写）。
Explorer 的 CIDA 形如：父 PIDL = 空 PIDL（桌面根），子 PIDL = 绝对
PIDL（`0x14 00 1F ...`）。

## Win32 路径（`FileDropMode.Win32`）没有 Shell 数据对象

`ShellDropData.Read` 只在 **Ole** 路径可用：Win32 模式撤销 OLE 目标后只收
`WM_DROPFILES`（HDROP 路径列表），没有 `IDataObject`、也没有拖放 hover
事件——`e.Data` 不存在（与 `ShowShellDragImage` 只在 Ole 路径生效同一原因，
见 [file-drag-drop.md](file-drag-drop.md)）。

实测（Win11 26100，Demo 文件拖放示例窗切到 Win32 模式）：

| 拖动源 | 结果 |
| --- | --- |
| 桌面文件 | `WM_DROPFILES` 到达 → `[Win32] C:\...\file.xlsx`（路径列表，走 `FileDropEventArgs.Files`） |
| 桌面「回收站」 | **无 `WM_DROPFILES`、无日志**——Shell 默认拖放目标不给没有文件系统路径的虚拟项生成 HDROP |
| 「此电脑」/开始菜单磁贴 | 同理（只有 `Shell IDList Array`，无 HDROP，不投递） |

所以对文件用 Win32 路径本就有 `FileDrop` 路径列表，不需要 `ShellDropData`；
虚拟项在 Win32 路径收不到。要拿 CIDA 只能注册 OLE 目标（即 Ole 路径），
而提权进程下 OLE 跨完整性被 COM 代理拦截（实测，见
[file-drag-drop.md](file-drag-drop.md)）——**提权窗口用 Win32 只能收文件、
无法支持虚拟项；非提权窗口用默认 Ole 路径 + `ShellDropData`**。

## 格式优先级

```
ShellDropData.Read(e.Data)
  ├─ FileDrop（WPF 标准）              → string[] → 每项：路径 / 文件名
  └─ 非 COM 数据对象 → 空数组
     ShellItemList.TryRead(ComDataObject)
       ├─ Shell IDList Array（CIDA）    → ParseCida（PIDL 解析）
       ├─ FileNameW（UTF-16 多字符串）   → ParseNameList
       └─ 都没有 → 空数组
```

**CIDA 必须排在 FileNameW 之前**：`SHCreateDataObject` 产出的同目录两文件
集，`FileNameW` 实测只带首个名字（只有 `a.txt` 一项），CIDA 的 `cidl=2`
才是完整列表；先读 `FileNameW` 会静默丢第二项。未提供 CIDA 的源回退
`FileNameW`；`FileName`（ANSI）不解析（老格式，主流源给 CIDA 或
`FileNameW`；且 .NET Core 的 `Encoding.Default` 是 UTF-8，跨 TFM 语义不一致）。

`FileNameW` 的每个名字：`IsPathRooted` 为真才给 `FileSystemPath`；裸文件名
按虚拟/相对项处理（`FileSystemPath = null`），不伪造路径。

## CIDA 与 PIDL

```
cidl (UINT)
aoffset[cidl + 1] (UINT[])   aoffset[0] = 父 PIDL 偏移；[1..cidl] = 子 PIDL 偏移
PIDL 数据区                  偏移相对 CIDA 起点
```

每个子项取 `ILCombine(parent, child)` 得到绝对 PIDL，再用
`SHGetNameFromIDList` 读三种名称形态：

| SIGDN | 用途 | 失败时 |
| --- | --- | --- |
| `NORMALDISPLAY`（0） | 本地化显示名 | 用解析名/文件名回退 |
| `DESKTOPABSOLUTEPARSING`（0x80028000） | 解析名（`::{GUID}` 或完整路径） | 用路径/显示名回退 |
| `FILESYSPATH`（0x80058000） | 文件系统路径 | HRESULT 失败 → 虚拟项，`FileSystemPath = null` |

**相对子 PIDL 的坑**：CIDA 的子 PIDL 可以只是相对父 PIDL 的末项片段
（本库 `ShellDataObjectFactory` 同目录文件集就是这样）。直接对 child 调
`SHGetNameFromIDList` **不报错**，但会被当成桌面下的项——实测把
`D:\...\Docs\rtl.md` 的相对项静默解析成 `C:\Users\<user>\Desktop\rtl.md`；
`ILCombine(parent, child)` 才得到正确的 `D:\...\Docs\rtl.md`。父为空 PIDL
（2 字节 `0x0000`）表示桌面根，`ILCombine` 直接返回子项；父非空又合并
失败时**跳过该项**（不能回退到直接解析 child）。偏移越界、`cidl` 非法、
数据截断一律返回空数组。

**为什么不用 `SHCreateShellItemArrayFromDataObject`**：实测它对 WPF 拖放的
`e.Data` 与原生 `SHCreateDataObject` 产出的数据对象都返回
`E_NOINTERFACE (0x80004002)`（`IDataObject` 的 QI 已成功），不可靠；直接
解析 CIDA 字节 + `ILCombine` + `SHGetNameFromIDList` 实测可用，且相关 PIDL
P/Invoke 库内已有（`ILCreateFromPath` / `ILCombine` / `ILFree` 等）。

## 版本与降级

| 能力 | 门槛 | 缺失时 |
| --- | --- | --- |
| `Shell IDList Array` 解析（`SHGetNameFromIDList` / `ILCombine`） | Vista+ | CIDA 分支返回空，回退 `FileNameW`（若源提供） |
| `FileNameW` 多字符串解析 | 全版本（纯字节） | — |
| 异常兜底 | — | 畸形数据/越界/空/非 COM 数据对象 → 空数组，不抛 |

解析失败的原则与拖放图像一致：**解析能力缺失绝不影响拖放本身**。

## 安全边界

- 只读解析：不打开、不执行、不枚举任何项；只读名称（不加载 Shell 扩展）。
- 拖放数据由源进程提供，解析即信任：调用方拿到 `ParsingName` /
  `FileSystemPath` 后的行为自负。
- PIDL 偏移/长度全程做范围校验；`cidl` 上限 4096，越界项跳过。

## Demo 与验证

Demo「文件拖放示例窗」新增复选框「解析 Shell 虚拟项（ShellDropData；非
FileDrop 也可放下并记录解析结果）」（默认不勾）：

- 未勾选：拖桌面回收站/此电脑到窗上 → `DragOver` 置 `None`，松手无日志。
- 勾选：拖回收站 → 日志
  `[Ole·Shell] 回收站 | ::{645FF040-5081-101B-9F08-00AA002F954E} | (虚拟项，无文件系统路径)`；
  拖此电脑 → `[Ole·Shell] 此电脑 | ::{20D04FE0-3AEA-1069-A2D8-08002B30309D} | ...`。
- 目标效果用 `ShellDropTarget.GetKeyStateEffect(e.KeyStates, e.AllowedEffects)`：
  回收站/此电脑只允许 Move|Link，DragOver 里硬编码 `Copy` 会让源端视为
  无效——**松手不发 Drop**（实测光标仍显示可放置，但日志无条目）。

| 测试 | 覆盖 |
| --- | --- |
| `ShellDropDataTests.Virtual_folder_cida_resolves_shell_parsing_names` | 回收站/此电脑 PIDL 的 CIDA：解析名、`FileSystemPath = null`、显示名非空 |
| `ShellDropDataTests.Relative_child_pidl_combines_with_parent` | 相对子 PIDL 经 `ILCombine` 还原真实路径 |
| `ShellDropDataTests.Name_list_reads_utf16_multistring` | `FileNameW` 多字符串；裸文件名不伪造路径 |
| `ShellDropDataTests.Malformed_cida_returns_empty` | null/空/负 cidl/越界偏移 → 空数组 |
| `ShellDropDataTests.Factory_file_set_reads_through_shell_formats` | 真实 `SHCreateDataObject` 同目录两文件 → 两项（CIDA 优先，不丢第二项） |
| `ShellDropDataTests.Wpf_read_prefers_file_drop` | FileDrop 优先与字段映射 |
| `ShellDropDataTests.Wpf_read_parses_shell_id_list_array` | 仅 CIDA 的 COM 数据对象经 WPF 视图读取 |
| `ShellDropDataTests.Wpf_read_returns_empty_for_missing_or_unusable_data` | null / 空数据对象 → 空数组 |

手工：Demo 文件拖放示例窗勾选/取消复选框，分别拖桌面回收站、此电脑、
开始菜单磁贴；再拖普通文件确认 `[Ole]` 日志不变。

## 相关

- [file-drag-drop.md](file-drag-drop.md)：接收侧事件与 `FileDropMode`
- [file-drop-zone.md](file-drop-zone.md)：文件拖放热区（`FileDropZone`，只有 HDROP，不支持 Shell 虚拟项）
- [shell-drag-image.md](shell-drag-image.md)：Shell 拖放图像与描述（源端/目标端）
