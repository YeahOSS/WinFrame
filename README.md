# WinFrame

Windows 窗口 chrome 库（WPF）：无边框、自定义标题栏、背景材质、全屏。

原生 WPF 要做出现代 Windows 窗口外观，得自己啃一批 Win32/DWM 细节：样式位组合与
重绘时机、非客户区命中接管、`WM_DROPFILES`、`DwmSetWindowAttribute` 的版本差异与
回退。WinFrame 把这些收敛成两个窗口基类加一组依赖属性——声明即生效，不用写 P/Invoke。

```xml
<wf:ChromeWindow ... DwmBackdropType="Mica" DwmCorner="Round" CloseOnEscape="True">
```

## 安装

```bash
dotnet add package WinFrame            # SDK 风格项目
Install-Package WinFrame               # Package Manager Console
```

包内含 `net8.0-windows`、`net6.0-windows`、`net30` 三档，由同一份源码编译，公开 API
与运行时行为一致——选哪档只取决于宿主应用的运行时，包按目标框架自动择档。能力是否
生效由**系统版本**在运行时判定（见支持矩阵），与所选 TFM 无关。包内不引入第三方依赖
（WPF 程序集由目标框架提供）。

## 两个窗口基类

两型共享 `WindowBase` 的全部能力：DWM 外观与材质、深浅主题、全屏、状态管线、
系统菜单、拖放、Alt+Tab、捕获保护。**不是能力分级**，差异只在标题栏由谁绘制、
以及系统原生菜单是否保留——`ChromeWindow` 的默认模板按原生标题栏观感取色，
不自定义视觉也能贴近原生。

```xml
<!-- 自绘 chrome：标题栏内可放任意 WPF 控件 -->
<wf:ChromeWindow x:Class="MyApp.MainWindow"
                 xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                 xmlns:wf="clr-namespace:WinFrame;assembly=WinFrame"
                 Title="My App" Width="900" Height="600"
                 DwmBackdropType="Mica" DwmCorner="Round">
    <Grid>
        <!-- 客户区内容；标题栏由默认模板提供（图标 + 标题 + 三键） -->
    </Grid>
</wf:ChromeWindow>

<!-- 系统 chrome：标题栏/边框/三键全部系统渲染，基座能力照常叠加 -->
<wf:SystemWindow x:Class="MyApp.LegacyWindow"
                 xmlns:wf="clr-namespace:WinFrame;assembly=WinFrame"
                 Title="My App" Width="900" Height="600"
                 DwmUseDarkMode="True" ShowHelpButton="True">
    <Grid />
</wf:SystemWindow>
```

纯代码等价：

```csharp
var window = new ChromeWindow { Title = "My App", DwmBackdropType = DwmBackdrop.Mica };
window.Show();
```

### 怎么选

```
要在标题栏里放自己的控件，或自己掌控标题栏高度与视觉？
├─ 是 → ChromeWindow
└─ 否 → SystemWindow（标题栏交给系统）
```

| 维度 | `ChromeWindow` | `SystemWindow` |
| --- | --- | --- |
| 标题栏绘制 | 库（默认模板按原生观感取色，可完全自定义） | 系统 |
| 标题栏内放 WPF 控件 | 支持（`TitleBar` 中区内容槽） | 不支持 |
| 标题栏高度与配色 | 完全可控 | 高度跟随系统；配色只有 `DwmCaptionColor` / `DwmTextColor` 可调 |
| `ShowIcon` / `ShowTitle` 落点 | 模板触发器（折叠元素） | Win32 绘制抑制（隐图标时标题前移） |
| Snap Layout 浮窗锚定 | 按钮坐标由库经 `WM_GETTITLEBARINFOEX` 汇报（Win11 24H2 起系统才采纳，低版本另有 Labs 兜底方案） | 系统自行锚定，无版本门槛 |
| 系统菜单：未定制时 | 原生菜单已移除（剥 `WS_SYSMENU`），弹出恒由库自建，弹系统同源文案的默认项菜单 | 弹系统原生菜单 |
| 系统菜单：定制与呈现 | 同一套 API：`SystemMenu` 聚合定制项，`UseWpfSystemMenu` / `SystemMenuStyle` 换 WPF 呈现 | 同左 |

表外能力两型共用同一实现：DWM 外观与材质、深浅主题、全屏、状态管线、拖放、
Alt+Tab、捕获保护，以及 `WindowChrome` 一律不用（`System.Windows.Shell` 自
.NET 4.5 起才有，三档 TFM 走同一实现）。

### 自定义标题栏中区

`TitleBar` 是 `ContentControl`，中区内容槽默认绑定窗口 `Title`：

```xml
<!-- 姿势一：整块替换中区内容。交互控件必须标 HitTest="Client"，
     否则中区继承的 Caption 拖拽标注会吃掉点击 -->
<wf:ChromeWindow.Resources>
    <Style TargetType="{x:Type wf:TitleBar}">
        <Setter Property="Content">
            <Setter.Value>
                <StackPanel Orientation="Horizontal"
                            wf:ChromeWindow.HitTest="Client">
                    <TextBlock Text="{Binding Title,
                               RelativeSource={RelativeSource AncestorType=wf:WindowBase}}" />
                    <Button Content="设置" />
                </StackPanel>
            </Setter.Value>
        </Setter>
    </Style>
</wf:ChromeWindow.Resources>

<!-- 姿势二：保留标题，附加控件。用 ContentTemplate，Content 保持默认的
     Title 绑定（Setter 里放字面控件会被多窗口共享同一实例） -->
<Style TargetType="{x:Type wf:TitleBar}">
    <Setter Property="ContentTemplate">
        <Setter.Value>
            <DataTemplate>
                <StackPanel Orientation="Horizontal">
                    <TextBlock Text="{Binding}" />
                    <wf:TitleBarButton Content="?" wf:ChromeWindow.HitTest="Client" />
                </StackPanel>
            </DataTemplate>
        </Setter.Value>
    </Setter>
</Style>
```

要动固定件顺序（图标 / 内容槽 / 三键）则整体重写 `ChromeWindow` 的
`ControlTemplate`。`TitleBarButton`、`TitleBarToggleButton` 是只负责交互呈现的
纯壳，图标字形自备。

## 能力总览

除特别标注外，以下成员都定义在 `WindowBase` 上、两型通用；标注「落点」差异的
只是实现路径不同，行为一致。

### 外观与材质

| 属性 | 默认 | 说明 |
| --- | --- | --- |
| `DwmBackdropType` | `Auto` | 背景材质：`Auto`/`None`/`Mica`/`Acrylic`/`MicaAlt` |
| `IsBackdropActive` | 只读 | 材质档是否实际生效（读回系统值） |
| `DwmExtendFrameToClient` | `true` | 材质档是否把玻璃帧扩到全窗；关掉则仅标题栏有材质，纯色档恒不扩展 |
| `DwmCorner` | `Default` | 圆角：`Default`/`DoNotRound`/`Round`/`RoundSmall` |
| `DwmBorderColor` | — | 窗口边框色，`DwmColor.None` = 不画；XAML 可直接写颜色字符串 |
| `DwmCaptionColor` / `DwmTextColor` | — | 原生标题栏的标题栏色/文字色；仅对原生标题栏窗口有效，自绘标题栏不联动 |
| `DwmUseDarkMode` | `false` | 一体驱动 DWM 深色与系统菜单深色（uxtheme） |
| `KeepActiveVisuals` | `false` | 失活时保持激活渲染（材质不转暗淡）；自绘标题栏不参与 |
| `EraseBackgroundBrush` | `null` | 启动/擦除期填充刷；null 时用 `Window.Background`，半透明刷不干预 |
| `CaptureProtection` | `None` | 捕获保护：`None`/`Monitor`/`ExcludeFromCapture` |
| `IsDwmCloaked` | `false` | DWM 合成隐藏：屏幕不可见但窗口仍在（可见位/焦点/Z 序/任务栏/Alt+Tab 均不变，缩略图与 `PrintWindow` 仍取实时内容） |

### 标题栏与状态

| 成员 | 说明 |
| --- | --- |
| `ShowIcon` / `ShowTitle` | 图标 / 标题显隐，落点随基类不同（见上表） |
| `ShowMinimizeButton` / `ShowMaximizeButton` / `ShowCloseButton` / `ShowHelpButton` | 各键显隐 |
| `HelpTopic`（附加、可继承） / `HelpCommand` / `EnterHelpModeCommand` / `HelpRequested` | 上下文帮助：主题令牌沿元素树继承，一次请求同时走事件与命令 |
| `IsFullScreen` + `ToggleFullScreenCommand` / `ExitFullScreenCommand` | 全屏（覆盖显示器全矩形、chrome 收起、退出恢复原状态）；命令不带默认手势，F11/Esc 由使用方挂 `InputBinding` |
| `CloseOnEscape` | `Esc` 关闭窗口 |
| `IsModal` / `IsWin32Enabled` / `SizeMoveState` / `StateChanging` | 状态管线；状态切换可经事件取消 |
| `ShowInAltTab` | Alt+Tab 条目与任务栏按钮显隐（二者共用同一组 Shell 过滤位，无法只藏其一） |

### 拖放

| 成员 | 说明 |
| --- | --- |
| `FileDropMode` | `Ole`（默认，WPF 原生路径）或 `Win32`（`WM_DROPFILES`，可收提权进程拖放） |
| `FileDrop` 事件 | 两种模式统一回调 |
| `FileDropZone` | 元素级文件拖放热区（窗口的 `WM_DROPFILES` 路由到目标元素，与 OLE 拖放共存），自带 `Drop` 事件与 `AllowElevatedFileDrop` |
| `ShellDropTarget` | Shell 数据对象拖放目标，`DropDescriptionRequested` 驱动落点提示文案 |
| `ShellDropItem` / `ShellDropData` | 解析回收站、此电脑等虚拟项 |
| `ShowShellDragImage` | 接收拖放时显示 Shell 图像与「复制/移动到…」描述（默认 `true`）；库不自动设 `AllowDrop`，是否接收仍归使用方 |

### 系统菜单

两型共用同一套 API（定义在 `WindowBase`），差异只在未定制时的默认弹出行为
（见上表）。

| 成员 | 说明 |
| --- | --- |
| `SystemMenu` / `SystemMenuItem` | 菜单树：子菜单、单选勾选、命令与默认项混排 |
| `IsSystemMenuEnabled` | 总阀（默认 `true`）；关掉则两型均不接管（`ChromeWindow` 图标区降级为可拖 Caption） |
| `UseWpfSystemMenu` / `SystemMenuStyle` | 弹出改用 WPF `ContextMenu` 呈现（可主题化）；`SystemMenuStyle` 赋值即隐含 WPF 呈现 |
| `SystemMenuCommand` | 内建命令：`Restore`/`Move`/`Size`/`Minimize`/`Maximize`/`Close` 等 |

图标单击、标题栏右键、`Alt+Space` 三处入口两型一致：`ChromeWindow` 弹库自建的
默认项菜单（系统同源本地化文案）——图标单击弹菜单、双击关窗、按住拖动转系统拖拽；
`SystemWindow` 这三处仍弹系统原生菜单，挂上 `SystemMenu` 或开 `UseWpfSystemMenu`
后同样交由库接管。

## 主题与样式

默认样式走 `Themes/Generic.xaml`，色彩走资源键（`TitleBar.Background` /
`Foreground` / `InactiveForeground` / `HoverBackground` / `PressedBackground` /
`CloseHoverBackground` / `ClosePressedBackground`）。库内只存一套浅色假设的默认值，
深色主题由使用方覆盖同名键或替换 `TitleBar` / `TitleBarButton` 样式。

> 键在样式解析期绑定（`StaticResource`），运行时换资源字典不追改已实例化的元素；
> 主题切换请替换样式或重建窗口。

## 支持矩阵

| 能力 | 最低系统 | 不满足时 |
| --- | --- | --- |
| 深色标题栏与深色系统菜单 `DwmUseDarkMode` | Win10 1809 | 静默跳过 |
| `DwmCorner` / `DwmBorderColor` / `DwmCaptionColor` / `DwmTextColor` | Win11 22000 | 静默无效 |
| `DwmBackdropType`（材质档） | Win11 22H2（22621） | 静默无效，清屏色不动 |
| `CaptureProtection` = `ExcludeFromCapture` | Win10 2004（19041） | 库显式降级为 `Monitor` |
| `IsDwmCloaked` | Win8 | 静默无效 |
| 标题栏 Snap Layout 浮窗锚点 | Win11 24H2 起系统才查询 | 浮窗不按汇报坐标锚定 |

自绘 chrome、非客户区命中接管、全屏、拖放、系统菜单等基座能力不依赖新系统 API；
本库的实测覆盖范围为 Win10 与 Win11。行为细节、实测记录与取舍见
[Docs](https://github.com/YeahOSS/WinFrame/tree/master/Docs)。

## 库内分层

```
WinFrame
├─ Interop/   P/Invoke 声明、Win32 结构体与常量
├─ Native/    HWND 级封装（不引用 WPF 类型）
├─ Wpf/       窗口基类、控件、附加属性
└─ Themes/    Generic.xaml 默认模板与色彩 token
```

依赖单向：`Wpf → Native → Interop`。`Native/` 与 `Interop/` 也可被非 WPF 宿主
单独取用（例如消息钩子与窗口句柄操作）。

## 文档

| 主题 | 文档 |
| --- | --- |
| 自绘 chrome 窗口 | [chrome-window.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/chrome-window.md) |
| DWM 外观与材质 | [dwm-appearance.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/dwm-appearance.md) |
| 全屏 | [full-screen.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/full-screen.md) |
| 系统菜单 | [system-menu.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/system-menu.md) |
| 文件拖放与热区 | [file-drag-drop.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/file-drag-drop.md) · [file-drop-zone.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/file-drop-zone.md) |
| Shell 拖放项解析 | [shell-drop-data.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/shell-drop-data.md) |
| 主题与深浅色 | [system-theme.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/system-theme.md) |
| 窗口状态 / 隐藏 / Alt+Tab | [window-states.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/window-states.md) · [window-hiding.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/window-hiding.md) · [show-in-alttab.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/show-in-alttab.md) |
| 启动定位与白闪 | [startup-positioning.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/startup-positioning.md) · [startup-white-flash.md](https://github.com/YeahOSS/WinFrame/blob/master/Docs/startup-white-flash.md) |
| 全部文档 | [Docs/](https://github.com/YeahOSS/WinFrame/tree/master/Docs) |

## 仓库结构

| 目录 | 说明 |
| --- | --- |
| `WinFrame/` | 库（net30 / net6.0-windows / net8.0-windows） |
| `WinFrame.Demo/` | 演示项目：每个特性一个开关页 |
| `WinFrame.Tests/` | 单元测试 |
| `Labs/` | 独立实验、探针与版本相关特性测试 |
| `Docs/` | 文档（平铺，一篇一主题） |

```bash
MSBuild WinFrame.slnx -restore    # 构建（需 VS MSBuild：net30 参考程序集只有它能解析）
vstest.console WinFrame.Tests\bin\Debug\net8.0-windows\WinFrame.Tests.dll
```

## 版本与发布

版本真值取 git tag（`v1.2.3` 形式），未打 tag 的构建产出
`0.0.0-alpha.0.<提交数>`；dll 的产品版本即包版本，不带提交哈希。

推送 `v*` tag 触发 GitHub Actions 发布（`.github/workflows/release.yml`）：凭证走
Trusted Publishing，由 CI 的 OIDC token 换一次性临时密钥，仓库不存长期密钥；policy
需与 workflow 文件名对齐，见该文件注释。手动发布（首次或 CI 不可用时）：

```bash
git tag v0.1.0 && git push origin v0.1.0                            # 定版本（CI 随后自动发布）
MSBuild WinFrame\WinFrame.csproj -t:Pack -p:Configuration=Release   # 手动打包 → artifacts\
dotnet nuget push artifacts\WinFrame.0.1.0.nupkg --source https://api.nuget.org/v3/index.json
# 手动推送的 key：-k <key> 或环境变量 NUGET_API_KEY
```

MIT，见 [LICENSE.txt](https://github.com/YeahOSS/WinFrame/blob/master/LICENSE.txt)。
