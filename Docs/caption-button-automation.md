# 标题栏按钮的 UIA 自动化面

自绘标题栏（ChromeWindow）四个按钮在 UIA 上暴露什么、语义名与
AutomationId 从哪来、与原生标题栏按钮的逐项差距。

## 原生 vs 自绘（实测对照，Win11 26100）

| 属性 | 原生标题栏按钮 | 自绘（补齐后） |
| --- | --- | --- |
| 是否暴露 | ✅ Button | ✅ Button |
| ControlType / LocalizedControlType | Button / 按钮 | 同（WPF 一并本地化） |
| TogglePattern | 无（纯 Button） | 无（最大化键也是 TitleBarButton） |
| Name | 本地化：最小化 / 最大化 / 关闭 / 上下文帮助 | **同源本地化** ✅ |
| AutomationId | `Minimize` / `Maximize` / `Restore` / `Close` / `Help` | 同 ✅ |
| HelpText / AcceleratorKey / ItemStatus | **空** | 空（原生本就为空，不填） |
| 标题栏容器 | `ControlType.TitleBar` | 同 |
| 图标节点 | 不进 UIA 树 | 不进（载体为 Shape） |
| **Invoke（可操作性）** | 系统处理 | ✅（帮助键经命令通道，见末节） |

原生侧用一条带原生 chrome 的窗口查 UIA 树取得；自绘侧在补齐前 Name
是图标字形（私用区字符 `U+F02B7` 一类），屏幕阅读器读不出，且
AutomationId 是模板 x:Name（`MinimizeButton`）。

## 语义名从哪来：oleaccrc.dll 字符串表

原生按钮的本地化名由系统给，来源是 **MSAA 的资源 DLL `oleaccrc.dll`**
的字符串表——二进制扫描 System32 的 MUI 后唯一命中，且与 UIA 实测输出的
按钮名逐字一致：

| 资源 id | 142 | 143 | 144 | 145 | 146 |
| --- | --- | --- | --- | --- | --- |
| 值（中文系统） | 最小化 | 最大化 | **上下文帮助** | 关闭 | 还原 |

取用（`Native/CaptionButtonTexts.cs`，进程级一次）：

```
LoadLibraryEx(@"%SystemRoot%\System32\oleaccrc.dll", 0, LOAD_LIBRARY_AS_DATAFILE)
LoadString(module, 144, ...)   →  "上下文帮助"（跟随系统 MUI 语言）
FreeLibrary(module)
```

oleaccrc.dll 默认不在进程里（oleacc 按需加载），故自行按数据文件加载；
`LOAD_LIBRARY_AS_DATAFILE` 下 MUI 重定向照常生效（直接加载 System32 主
DLL 即得中文）。读不到（资源被裁剪的系统）**回落英文内建**
（Minimize / Maximize / Context Help / Close / Restore），不抛——该路径
在窗口模板应用链上，静态构造抛异常会连带窗口起不来。

**被否掉的两条来源**：

| 来源 | 为什么不用 |
| --- | --- |
| 系统菜单文案（`GetSystemMenu` + `GetMenuString`，库内已有机制） | 文案带助记符与快捷键（`最小化(&N)`、`关闭(&C)\tAlt+F4`），且**没有帮助项**（实测恒 7 项：还原/移动/大小/最小化/最大化/分隔/关闭） |
| 「原生按钮剥离前读 UIA」 | 对 ChromeWindow 不成立：它从头到尾没有原生帮助按钮；原生「?」按钮与 min/max 互斥（Win32 渲染规则） |

user32 字符串表 900–905 也可取（最小化/最大化/向上还原/向下还原/帮助/
关闭），但帮助名少「上下文」前缀、还原名是旧式双箭头语义，不取。

## 最大化键：名与 id 都随状态切

实测原生：最大化态 Name=`还原`、AutomationId=`Restore`，还原后切回
`最大化` / `Maximize`。自绘同款——默认模板的 `WindowState=Maximized`
触发器同时切字形（最大化 ↔ 还原）、`AutomationProperties.Name` 与
`AutomationId`，触发撤销即回落常规值（同一处 DataTrigger，各管一侧）。

## 图标不进 UIA 树

模板里的图标原先用 `Image`，它自带 `ImageAutomationPeer`，会在 UIA 树里
留一个**无名节点**，且其 `LocalizedControlType` 未本地化（屏幕阅读器读作
英文 `image`）——原生标题栏图标根本不进 UIA 树。改用
`Rectangle` + `ImageBrush` 承载（`Stretch` 显式补 `Uniform` 对齐 Image
默认缩放）：**Shape 系列不创建 peer**，元素从所有 UIA 视图消失。

> WPF 侧没有 `AutomationProperties.AccessibilityView` 也没有
> `IsControlElement` / `IsContentElement`（.NET 8 实测均不存在），
> 「按视图摘除」这条路走不通，只能从载体类型上解决。

按钮 `ContentPresenter` 生成的字形 `TextBlock` 子节点保留：自绘按钮的
通行形态（ControlzEx 的标题栏按钮 Content 同为字符串，同样多这一层），
按钮自身的 Name 已承载语义，不影响可访问性。

## 帮助键的命令通道（UIA Invoke 与鼠标点击同出口）

自绘按钮有两条点击路径，只有接到了同一个出口的才两路等价：

```
鼠标点标题栏按钮（NC 命中）
  WM_NCLBUTTONDOWN → ReleaseNcButton
      ├─ Minimize/Maximize/Close → XxxCommand.Execute()   ← 与下路同一 Command
      └─ Help                    → EnterHelpMode()          ← 与下路同一模式

UIA 客户端 Invoke（或全屏降级后的客户区路由）
  ButtonAutomationPeer.Invoke → Button.OnClick → Click 事件 + Command
      ├─ 三键 → 同一个 XxxCommand                          ← 与上路汇合
      └─ Help → EnterHelpModeCommand → EnterHelpMode()     ← 与上路汇合
```

三键靠绑定同一个 `RelayCommand` 汇合（实测 UIA Invoke 最小化键 →
`StateChanging=Minimized`、`WindowState=Minimized`）；帮助键原先两条路
不汇合（UIA Invoke 后光标与鼠标捕获均无变化，即空转），补齐方式是给它
补一条命令通道：`WindowBase.EnterHelpModeCommand`（与三键命令并列的
public 命令，只进求助模式、不派发请求——区别于 `HelpCommand` 那个携带
HelpTopic 的请求出口），默认模板把它绑到帮助键。于是：

- UIA Invoke → `Button.OnClick` → Command → 进入帮助模式（问号光标 +
  鼠标捕获）；
- 全屏降级（标题栏走客户区路由）时鼠标点帮助键同样经 Command 进入，
  顺带补上此前那条也不可用的缺口；
- NC 命中路径不经过 WPF 路由（`WM_NCLBUTTONDOWN` 由 WndProc 消费），
  不会双触发。

**为什么不用 `AddHandler(ButtonBase.ClickEvent, ...)` 在窗口层过滤**：
那会把窗口内所有按钮（含内容区用户按钮）的 Click 都带进来过一遍判断；
命令绑定只作用于帮助键本身，且把「帮助键点击 = 进入帮助模式」的语义
声明在模板里。

对照 **ControlzEx**：它给 NC 区自绘按钮标
`NonClientControlProperties.HitTestResult` + `ClickStrategy`，
`AutomationPeer` 策略下 NC 鼠标点击**本身**就经
`IInvokeProvider.Invoke()` 派发（`NonClientControlManager.cs`），鼠标与
UIA 天然同出口。我们的两路各自独立、靠同一个命令/模式汇合——**不采用**
它那种「NC 释放经 UIA Invoke」的写法：会动到 `_ncPressed`／按住拖离取消／
hover 回写的状态机，风险远超收益。

## 实现位置

| 关注点 | 位置 |
| --- | --- |
| 名/id 赋值、状态驱动 | `Themes/Generic.xaml`（四键声明赋值 + `WindowState=Maximized` 触发器） |
| XAML 取值 | `{x:Static wfnative:CaptionButtonTexts.*}`——字段 public 供模板引用，类 internal，不增公开 API |
| 系统文案读取与回落 | `Native/CaptionButtonTexts.cs` + `Interop/NativeMethods.cs`（LoadString/LoadLibraryEx/FreeLibrary） |
| 图标装饰件载体 | `Themes/Generic.xaml`（Rectangle + ImageBrush） |
| 帮助键命令通道 | `Wpf/WindowBase.Help.cs`（`EnterHelpModeCommand`，构造里初始化） |
| 测试 | `WinFrame.Tests/CaptionButtonAutomationTests.cs` |
