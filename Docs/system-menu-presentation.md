# 系统菜单呈现切换（WPF 样式化）

窗口级开关 `UseWpfSystemMenu`（bool，默认 false）把系统菜单的弹出呈现
切成两态：**原生 HMENU**（缺省，uxtheme 绘制随 `DwmUseDarkMode`）与
**WPF ContextMenu**（可主题化，观感归使用方）。命令管线、灰显语义、
双击判定、菜单模型（补齐默认项+扩展项）两态完全共用（见
[system-menu](system-menu.md)），差异只在「怎么画」。

```mermaid
flowchart LR
    A[弹出入口<br/>图标/Alt+Space/右键<br/>Alt 松开（置态不弹；WPF 呈现吞掉）] --> P{UseWpfSystemMenu<br/>或 SystemMenuStyle 挂载}
    P -->|false 缺省| D{CanDelegatePopupToDefWindowProc}
    D -->|放行| Q[DefWindowProc 弹句柄<br/>增强内容+原生定位/cues]
    D -->|拦截| T[BuildSystemMenu<br/>HMENU + TrackPopupMenu]
    P -->|true| R[BuildWpfSystemMenu<br/>ContextMenu 弹出]
    Q --> S[ExecuteSystemMenuCommand<br/>回 WM_SYSCOMMAND 管线]
    T --> S
    R --> S
```

缺省 HMENU 态下弹出引擎再分派（见 [system-menu](system-menu.md)）：
常=放行 `DefWindowProc` 弹句柄（增强内容+原生定位/cues 原生同款）；
WPF 呈现/全屏/含锚点句柄才拦截自建（`TrackPopupMenu`）。

## 样式面（窗口级属性，与 SystemMenu 挂载正交）

| 属性（都在 `WindowBase` 上） | 类型 | 缺省 | 语义 |
| --- | --- | --- | --- |
| `UseWpfSystemMenu` | `bool` | `false` | WPF 呈现开关（false=原生 HMENU） |
| `SystemMenuStyle` | `Style` | `null` | 显式挂 `TargetType=ContextMenu` 样式；**赋值即隐含 WPF 呈现**（原生 HMENU 无法主题化） |

**两轴正交**：呈现开关（怎么画）与 `SystemMenu` 聚合（画什么）互不
依赖——只开 `UseWpfSystemMenu` 不挂聚合=接管弹出但弹**纯默认项七槽**
样式化菜单（主题化与菜单定制解耦）；只挂聚合不开呈现=增强菜单按原生
HMENU 画；两者都开=扩展项也入 WPF 树。`SystemMenu=null` 且呈现开关
全关（默认）=原生行为逐字节不变；ChromeWindow 恒显（自建路径与呈现
开关无关，默认也弹）。呈现开关自身即接管信号：窗口内弹出与任务栏
（`WM_GETSYSMENU`）弹出全部改弹 WPF 菜单；句柄改造只跟 `SystemMenu`
挂载走（纯呈现接管不动句柄）。

**库不内置样式**：WPF 呈现下 `ContextMenu`/`MenuItem`/`Separator` 走 WPF
默认样式或主题的全局隐式样式（`TargetType=ContextMenu` 的资源弹出即生效），
观感归使用方；`SystemMenuStyle` 仅作显式定制入口（null=不设 Style，隐式
样式/主题才有机会生效）。使用方姿势：

```xml
<!-- 全局隐式样式（主题姿势）：WPF 呈现的系统菜单弹出即套用 -->
<Application.Resources>
    <Style TargetType="ContextMenu">…</Style>
    <Style TargetType="MenuItem">…</Style>
</Application.Resources>
```

Demo 观感来自 `WinFrame.Demo/App.xaml` 的演示用全局隐式样式（菜单项
红色前景）——正是上述「全局隐式样式」姿势的最小演示，不是库内置观感；
真实观感（配色/圆角/阴影/布局）改这份资源即可。

## WPF 菜单树构建

每次弹出**重建整棵树**（集合驱动，与 HMENU 路径共用条目枚举/灰显
语义）——灰显/勾选随弹出时点取新值（无状态缓存；HMENU 路径由
`WM_INITMENUPOPUP` 在弹出前重建句柄达到同款新鲜度，见 system-menu.md）。
`UseWpfPresentation`
（`UseWpfSystemMenu` 或 `SystemMenuStyle` 挂载的合并判据）为真时
`ShowSystemMenuAt` 分派到 `ShowWpfSystemMenuAt`（物理像素→DIP 定位，
`AbsolutePoint`）。

**默认项槽位**（原生七项的镜像；`SystemMenu=null` 时取内置默认序列，
挂载时取 `Items`）：

| 槽位 | 库字形 | 说明 |
| --- | --- | --- |
| 还原 | U+EB95 | 灰显=Normal 态/能力闸 |
| 移动 | — | 原生 HBMMENU_* 同款无图标 |
| 大小 | — | 同上 |
| 最小化 | U+F02B7 | |
| 最大化 | U+F533 | |
| （分隔线） | | 补齐分隔线 |
| 关闭 | U+F369 | `DefaultCommand` 加粗 |

字形只覆盖原生命令项（系统能力镜像）；扩展项图标归使用方（`Icon`
自管）。

**默认项定制镜像**（`SystemCommand` 项的覆盖语义）：

| 源属性 | 镜像规则 |
| --- | --- |
| `Header` | null=系统文案（本地化）；赋值经文案归一后透传 |
| `Icon` | null=库字形；赋值即用户值优先（任意 object） |
| `InputGestureText` | 恒取系统文案的 `\t` 后缀（「Close\tAlt+F4」→ Header `_Close` + 手势 `Alt+F4`；Header 覆盖不影响手势） |
| `IsEnabled` | 与状态/能力闸**合取**（用户闸再收紧） |
| `Visibility` | 不入树（槽位顺移） |
| `IsChecked` | 勾选镜像（同扩展项） |

**扩展项镜像**（`SystemCommand=None` 项，与 HMENU 路径同语义）：

| 源属性 | 镜像规则 |
| --- | --- |
| `Header` | 文案归一后透传（见下） |
| `Command`/`CommandParameter` | 命令项直挂源命令；子菜单递归 |
| `IsChecked` | 只读呈现：`IsCheckable` 只对勾选项开（无标记项不占对勾槽位） |
| `IsRadioCheck` | WPF 呈现无镜像（原生 HMENU 是系统圆点 `MFT_RADIOCHECK`；WPF 菜单无系统单选呈现，观感归使用方 Icon） |
| `IsDefault` | `FontWeight=Bold` |
| `IsEnabled`/`Visibility` | 灰显透传 / 不入树 |

默认区→扩展区交界自动补分隔线（与 HMENU 路径共用条目枚举，同款）。

## 文案归一（`&`→`_` 助记恒转）

HMENU 用 `&` 标助记、WPF 用 `_`——`ParseNativeMenuText` 恒转 `_`
（WPF 访问键语法，助记功能保留——剥了字母键导航就用不了）；`&&`=
字面 `&` 不变（`&&Rocks`→`&Rocks`）。下划线显隐**不归库**：除 `&`→`_`
语义转换外不做任何特殊处理，显隐由 WPF `AccessText` 随系统 Alt 键态
自管（HMENU 路径同款，菜单自管）。构建只做语义转换：

| 输入 | Header | InputGestureText |
| --- | --- | --- |
| `&Close\tAlt+F4` | `_Close` | `Alt+F4` |
| `Move &Here` | `Move _Here` | — |
| `关闭(&X)` | `关闭(_X)` | — |
| `&&Rocks` | `&Rocks`（字面） | — |

## 图标字体

`Assets/Fonts/TitleBarIcons.ttf`（Fluent System Icons 五字形子集，MIT），
`Resource` 构建动作随库分发；第五字形 U+F63F 备用。两个实证坑：

| 坑 | 症状 | 修法 |
| --- | --- | --- |
| `fsType` 非法嵌入标志 | WPF 按授权拒载字体→fallback `.notdef` 方框 | head 表 fsType 归 0（Installable，MIT 允许） |
| 单字符串 pack URI | .NET 8 WPF family 解析回退 Arial | `FontFamily(baseUri, "./File.ttf#Family")` 双参构造 |

字体构造须**延迟**（属性 getter）：pack scheme 由 `PackUriHelper` 静态构造
注册，静态字段初始化时机不可控（测试宿主里 `Uri` 构造即抛）；getter 内
先触碰 `PackUriHelper.UriSchemePack` 再构造。

## 双击判定（两路径挂点差异）

「第一击弹菜单、第二击收起在图标区=执行默认项」语义两态一致，挂点不同：

| | 原生 HMENU | WPF ContextMenu |
| --- | --- | --- |
| 收起信号 | `TrackPopupMenu` 返回 0 | `ContextMenu.Closed` |
| 键态观测 | 返回瞬间第二击仍按下（模态吸收） | Closed 异步派发、键已抬起——不可用 |
| 判定挂点 | `IsIconDoubleClkRelease`（键态+tick 窗+hit 三信号） | **WH_MOUSE 线程钩子**（消息出队时点） |

WPF 呈现的第二击被 Popup 吸收（挂点见表）——钩子随弹出挂、随收起摘
（线程级、只在菜单弹出期间存在），左键按下合取 tick 窗
（`GetDoubleClickTime`）与显式坐标 `WM_NCHITTEST == HTSYSMENU`，命中
置标记待 `Closed` 消费执行默认项（防重入同原生路径）；ESC/菜单点选
收起不触发标记。

## Demo 开关对照

| 开关 | 演示面 |
| --- | --- |
| 增强系统菜单 | 挂载 XAML 声明的 SystemMenu（默认项+扩展项增强菜单）；取消=置 null 回原生 |
| WPF 样式化菜单 | 窗口级 `UseWpfSystemMenu=true`（与上一开关正交——仅勾本开关弹纯默认项样式化菜单；示例窗经 DP 绑定跟随） |
| 定制默认项 | 补齐项定制演示（隐藏「移动」+「关闭」文案/图标覆盖）；取消=还原改动（回库托管） |
| 默认菜单项加粗 | 扩展项 `IsDefault` 接管双击命令 |

## 验证

测试（SystemMenuWpfPresentationTests）：呈现缺省（开关 false/Style=
null）、显式 Style 挂载、启用信号（开关/Style 单独开即接管弹纯默认项
七槽、ChromeWindow 恒显）、默认项七槽（灰显/图标槽/无图标分布/加粗）、
默认项定制镜像（Header/Icon 覆盖/手势恒系统文案/用户闸合取/Visibility
槽位顺移）、扩展项镜像（勾选槽/递归加粗/Visibility 过滤/交界自动分隔
线）、文案拆解边界（`&`/`&&`/`\t`/空串 × 键盘/鼠标两态、树级两态）、
弹出拦截与吞击统一（SC_KEYMENU 分派——Alt+Space 拦进/lParam=0 WPF
呈现吞掉防菜单循环劫持、弹出期间/收起重发的图标再击吞掉不重弹）。

实证矩阵（UI 注入+截图）：

| 验证点 | 结果 |
| --- | --- |
| 弹出（SC_MOUSEMENU 直发） | 菜单树默认七槽+扩展项齐 |
| Alt 松开 | 不弹菜单（WPF 呈现吞掉不进菜单循环；键盘入口仅 Alt+Space） |
| 全局隐式样式 | App 暗色资源生效（背景/前景/边框） |
| 图标字形 | 还原双窗/最小化横线/最大化方框/关闭 X 全渲染 |
| ESC 收起 | 不执行默认项（窗口存活） |
| 第二击在图标区（双击窗内） | 执行默认项关窗（钩子 tickDelta 265ms 命中） |
