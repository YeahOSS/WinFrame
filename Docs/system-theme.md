# 响应系统深浅主题

WinFrame 的边界：只做**窗口域**的深色——DWM 非客户区（attr 19/20）与系统
菜单（uxtheme 窗口级）。主题本体（资源/样式/颜色体系）与应用级感知不属
窗口库。

`DwmUseDarkMode` 一个开关一体驱动：

1. DWM 标题栏/边框沉浸式深色（见 `dwm-appearance.md`）
2. **系统菜单深色**：标题栏右键、Alt+Space、任务栏右键弹的都是 Win32
   原生菜单，由 uxtheme 绘制，WPF 自绘覆盖不到——ChromeWindow 剥了原生
   标题栏后自弹系统菜单，同样绕不开。

## uxtheme 配方（未公开接口，Win10 1809 起）

1. **进程闸门**（每次随开关设置）：1903+（build 18362）
   `SetPreferredAppMode` 深=`ForceDark(2)`、浅=`ForceLight(3)`——**强制
   档**：`ShouldAppsUseDarkMode()`（菜单绘制的深色判定源）不读系统状态，
   浅色系统下勾深色菜单也能变深。`AllowDark` 档不行（实测）：浅色系统
   下判定源恒 false，补什么都不深。1809–1903 走同一 ordinal 的旧语义
   `AllowDarkModeForApp(dark)`，无强制档，深浅跟随系统（浅色系统下深色
   无效 = 能力边界）。枚举值为社区逆向语义，未做读回验证
2. **窗口级**：`AllowDarkModeForWindow(hwnd, dark)`，可运行时来回切换
3. **刷新**：`FlushMenuThemes()` 让菜单重取主题

库只在 `DwmUseDarkMode` 值**变化**时调用（Flush 是全局刷新，无谓反复
调用有开销）；未设置 = 跟随系统默认，值一经变化即强制深/浅。1809 之前
无此能力，静默跳过。

**闸门是进程级**：多窗混合深浅时以最后调用为准（单窗口是设计目标，
混合场景未实测）。

## 感知（不进库）

系统深浅变更通知的正确形态是**进程级静态事件**（无窗口也要能收），
挂窗口实例的消息泵是错误形态，与窗口库无关。可选方式：

| 方式 | 形态 | 说明 |
| --- | --- | --- |
| **SystemEvents.UserPreferenceChanged**（BCL，Demo 采用） | 静态事件 | 系统代建隐藏广播窗口 + 分派，免自建窗口；回调在订阅线程（须有泵）。通知粒度粗（深浅走 General 类别），重读注册表比对过滤 |
| ComponentDispatcher.ThreadFilterMessage（WPF 专属） | 线程级静态消息钩 | 收线程泵全部消息（含广播的 WM_SETTINGCHANGE）；前提是线程已有窗口在跑，纯零窗口场景不满足 |
| 自建隐藏顶层窗口 | 手工 | SystemEvents 的手写版；message-only（HWND_MESSAGE）**收不到广播**，必须是顶层 |
| UISettings.ColorValuesChanged（WinRT，官方） | COM 事件 | 唯一公开 API 且免窗口；回调在后台线程，net6/net8 走 CsWinRT 容易、net30 手写激活成本高 |
| RegNotifyChangeKeyValue | 注册表监听 | 免窗口；一次性 API，触发后须重读 + 重新注册，需常驻等待线程 |
| WM_DWMCOLORIZATIONCOLORCHANGED | 消息 | 只反映 accent 色，与深浅不一一对应，不可靠 |

读值：注册表 `HKCU\...\Themes\Personalize` 的 `AppsUseLightTheme`
（0 = 深）——窗口 chrome 跟「应用模式」而非「Windows 模式」
（`SystemUsesLightTheme`）；uxtheme 未公开 `ShouldAppsUseDarkMode`
（ord 132，1903+）是 API 等价物。

**无效路线**：WPF `SystemColors`/`SystemParameters` 动态资源——深浅切换
不改经典 syscolor，不触发资源更新（这也是 WPF 应用不自动跟随深浅的
根因）。

Demo 的 `SystemThemeWatcher` 可整文件拷走。应用内主题（叠层色）不属
窗口库，Demo 演示最小做法：应用主题三态（浅色/深色/跟随系统，
`ApplyAppTheme`：窗口深色 + 叠层色联动）。

## 验证

- `UxThemeWindowTests`：smoke——调用路径健康（菜单深浅无读回 API，
  效果靠人工验证）
- Demo：勾「深色窗口」后右键标题栏，系统菜单应变深——**浅色系统下同样
  应变深**（强制档需求，本次改动的验证点）；取消勾选应变浅。「跟随系统
  主题」在系统设置切深浅，标题栏/系统菜单/叠层色跟随
