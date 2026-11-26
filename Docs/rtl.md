# RTL 布局（从右到左）

窗口设 `FlowDirection="RightToLeft"` 即整体从右到左。布局本身由 WPF 完成——
库要补的是 WPF 管不到的两块：**Win32 客户区坐标语义**与**自绘件的内容翻转**。

## 前提：WPF 会给 HWND 置 WS_EX_LAYOUTRTL

RTL 窗口的扩展样式实测为 `0x00440100`（含 `WS_EX_LAYOUTRTL`）。该位让客户区
坐标原点跑到**右上角**、x 轴向左增长：

```
LTR                                  RTL
ClientToScreen(0,0) = 客户区左上      ClientToScreen(0,0) = 客户区右上
┌────────────────────────┐           ┌────────────────────────┐
│(0,0)                   │           │                   (0,0)│
│        x →             │           │             ← x        │
└────────────────────────┘           └────────────────────────┘
```

**受影响的只有直接经 Win32 换算客户区几何的代码**——WPF 自己的
`PointToScreen` / `PointFromScreen` / `InputHitTest` 已做补偿，可以照用。
库内三处「假定 LTR 单调映射」的写法因此要适配：

| 位置 | RTL 下的症状 |
| --- | --- |
| `GetElementScreenRect`（元素屏幕矩形） | 局部 `(0,0)`→屏幕右缘、`(W,H)`→左缘，得到 `left > right` 的**倒矩形** |
| `GetResizeHitTest`（resize 热区） | 客户区矩形倒装（实测 `inner=[651,160 169,476]`、`outer=[160,660]`），窗口左侧整条被判成 `HTLEFT` |
| `ShowSystemMenuAtAnchor`（菜单锚点） | `ClientToScreen(0,0)` 给的是客户区**右**缘，夹取方向反了 |

前两处的合并后果最显眼：**RTL 下标题栏整条命中退化成 `HTLEFT`，三键点不动、
标题栏拖不动**（实测三键与图标均返回 10）。修法是两极取小/取大还原矩形，
锚点按读向取侧。

## 模板：位置免费，位图要复位

标题栏模板无需为 RTL 改动——WPF 的镜像已经给出正确布局：

```
RTL 下自绘标题栏（实测）
┌────────────────────────────────────────────────────┐
│ [×][□][—]        标题文本              [图标]      │
└────────────────────────────────────────────────────┘
   ← 按钮组在最左，内部次序为 关闭 → 最大化 → 最小化
                                         图标在最右 →
```

`Padding` 同样镜像（`Padding="8,0,0,0"` 的 8 落在右边距）。

要处理的是**位图内容跟着一起翻转**（带方向语义的图标会左右反）。模板给图标
局部复位 `FlowDirection="LeftToRight"` 抵消该次翻转——元素位置由父级排布决定，
不受自身 `FlowDirection` 影响（实测复位前后屏幕矩形一致）。

## 命中标注：方向码随视觉互换

`HorizontalAlignment` 也会被镜像：模板里 `HorizontalAlignment="Right"` 的
resize 手柄在 RTL 下跑到**左下角**，而 `HitTest="BottomRight"` 是写死的语义码。

```
LTR：手柄视觉在右下 + 命中 HTBOTTOMRIGHT   ✓ 一致
RTL：手柄视觉在左下 + 命中 HTBOTTOMRIGHT   ✗ 拖拽改的是屏幕右侧
```

库在标注解析处对方向码做左右互换（`ChromeWindow.MirrorDirectionForRtl`）：
使用方按 LTR 直觉标注即可，RTL 自动适配。屏幕坐标直接判断的 resize 热区
（`GetTopEdgeResizeHitTest` / `GetResizeHitTest` 的矩形比较）不受影响——
屏幕左就是屏幕左。

## 系统菜单

| 路径 | 处理 |
| --- | --- |
| 原生 HMENU（缺省） | `TrackPopupMenu` 加 `TPM_LAYOUTRTL`（该 API 不看窗口 `FlowDirection`，只看本标志） |
| WPF ContextMenu | 挂在独立 Popup 上、不在窗口视觉树内，无从继承，显式传 `FlowDirection` |

弹出锚点：图标单击 / Alt+Space 的默认位置按读向取侧——LTR 锚标题栏左下、
RTL 锚右下（x 各自夹到客户区对应缘）。

## 文件拖放落点

`WM_DROPFILES` 的 `DragQueryPoint` 给的是客户区坐标，RTL 下自右缘起算，而
`FileDropEventArgs` 的落点是 WPF 客户区坐标（自左缘）。库做一次翻转
（`clientWidth - x`）。

## 文本排版：行首尾的中性字符会被镜像重排

RTL 段落里混排 LTR 文本时，**行首/行尾的中性字符**（Unicode bidi 类别
`ON`：括号、斜杠、引号等）取不到同向的相邻强字符，按规则落到段落方向
`R`，于是与前后 LTR 文本分属不同方向级别、被镜像并挪到段落起点。实测
（**普通 WPF `TextBlock`，与 WinFrame 无关**）：

| 段落方向 | 文本 | 渲染结果 |
| --- | --- | --- |
| LTR | `显示图标（ShowIcon）` | `显示图标（ShowIcon）` ✓ |
| RTL | `显示图标（ShowIcon）` | `（显示图标（ShowIcon` ✗ 行尾 `）` 镜像成 `(` 并挪到最前 |
| RTL | `Restore (&R)` | `(Restore (&R` ✗ 纯拉丁同样中招 |
| RTL | `مرحبا (ShowIcon)` | `(ShowIcon) مرحبا` ✓ RTL 语言自身正常 |

中文与拉丁字母**内部顺序不受影响**，出问题的只有那个孤立中性字符。系统
菜单（`HMENU`，走 GDI/Uniscribe）不受影响，所以「菜单里正常、控件里不对」
是预期内的差异。

规避手法实测：

| 手法 | 效果 |
| --- | --- |
| 该 `TextBlock` 局部 `FlowDirection="LeftToRight"`（整块按 LTR 排版） | ✓ |
| `LRM`（U+200E）垫在文本两端 | ✓ |
| `LRE…PDF`（U+202A / U+202C）包裹 | ✗ 无效 |
| `FSI…PDI`（U+2068 / U+2069）包裹 | ✗ 无效 |

按内容选：整块都是 LTR 内容（中文/拉丁标签）→ 局部复位 LTR 最省；块内
真需双向混排（RTL 语言里嵌 LTR 片段）→ 用 LRM 隔离。

**真做 RTL 界面时通常不必处理**：界面文案本就是 RTL 语言（阿拉伯语/
希伯来语，强 `R`），不会出现这种孤立中性字符；只有「RTL 窗口里塞 LTR
文案」才要按上表隔离。Demo 的控制面板属于后者，刻意不做隔离——勾选
RTL 开关即可看到上面这组现象。

库自身按此办理：标题栏图标位图局部复位 `FlowDirection`（见上节）。

## 不涉及的部分

| 面 | 原因 |
| --- | --- |
| 原生标题栏（`SystemWindow`） | 按钮位置由系统按 `WS_EX_LAYOUTRTL` 排布，库不干预 |
| `WM_NCCALCSIZE` / `WM_NCHITTEST` 的 lParam | 屏幕坐标，与该样式位无关 |
| 文本渲染 | WPF 文本引擎自处理 bidi，不会反字 |
| `WM_MOUSEMOVE` 等客户区消息的 lParam | 确为镜像坐标，但经 `ClientToScreen` 换回屏幕坐标时一并还原，语义自洽 |

## Demo

「基础样式」区的 **RTL 布局（FlowDirection=RightToLeft）** 开关：主窗即演示体，
示例窗经绑定跟随。勾选后可看原生标题栏按钮移到左侧（`SystemWindow` 主窗）、
`ChromeWindow` 示例窗的图标/三键换边、标题栏图标单击的系统菜单排版、
以及左下角的 resize 手柄。

## 测试

`WinFrame.Tests/RtlTests.cs`：标题栏布局换边、三键与图标的命中码、
标题栏矩形不倒装、图标位图不被翻转（像素取样）、resize 手柄方向码与
视觉一致、ContextMenu 的 `FlowDirection` 传递、`WS_EX_LAYOUTRTL` 位存在、
LTR 回归。
