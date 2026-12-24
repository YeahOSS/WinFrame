# DWM 外观

句柄就绪时统一经 `ApplyDwmAppearance` 应用一次，属性运行时变更即时重设；
DWM 合成状态异常变化后异步重放一次（见末节）。

## 深色标题栏

`DwmUseDarkMode`（bool，默认 false）：DWM 非客户区（标题栏/边框）按沉浸式
深色渲染，同时驱动系统菜单深色（uxtheme，见 `system-theme.md`）。句柄
就绪时应用一次，运行时切换即时生效。

启用后不止标题栏/边框变深——DWM 投影同步变化：窗口阴影颜色变深、扩散
半径变大（浅色窗口阴影淡而收，深色窗口阴影浓而放，Demo 开关对比即可见）。
此效果为 Win11 实测，Win10 上阴影无变化。同为仅 Win11 的阴影差异：
`WindowStyle=ToolWindow`（工具窗口）的阴影颜色与半径天然更弱。

`SingleBorderWindow` 与 `ThreeDBorderWindow` 在 Win10/Win11 上
区别已不大，观感仅剩可 resize 窗口的边框稍厚（实测）；
ChromeWindow 不复刻这个细节。

## 版本矩阵

| 系统 | 属性值 | NC 刷新补偿 |
| --- | --- | --- |
| Win11+ | `DWMWA_USE_IMMERSIVE_DARK_MODE` = 20 | 不需要（自动重绘） |
| Win10 20H1–21H2 | `DWMWA_USE_IMMERSIVE_DARK_MODE` = 20 | 需要（21H2 实测仍不重绘） |
| Win10 1809–1909 | 旧值 19 | 需要 |
| Win10 1809 之前 | 无此能力，跳过 | — |

版本判定走 `RtlGetVersion`（manifest 无关），不给「认识 19 的旧系统」误发 20。

> 官方文档（DWMWINDOWATTRIBUTE）对 attr 20 仅标注「Windows 11 Build 22000
> 起」，未覆盖 Win10 历史档位；上表按实测行为划分——Win10 19041+ 走 20
>（21H2 实测生效，需刷新补偿）。

> 实测 Win10 21H2（build 19044，值 20 路径）设置后仍不自动重绘标题栏，
> 「自动重绘」的确切起始版本未严格测定，暂按 Win11（build 22000）划线。

## Win10 的刷新补偿

Win10 设置属性后**不自动重绘标题栏**。补偿做法：`WM_NCACTIVATE` 按当前
激活态翻转一次（先发反态再发正态），骗标题栏重画；激活态取
`GetActiveWindow`（线程活动窗口，本窗口视角）而非 `GetForegroundWindow`
（全局前台，操作瞬间被其他窗口抢走会误判）。比
`SetWindowPos(SWP_FRAMECHANGED)` 轻——后者触发整个非客户区重算。

补偿只在 `HasNativeTitleBar` 为 true 时执行：无原生 chrome 的窗口类型
（自定义标题栏）覆写为 false，补偿对其无意义。

补偿发的翻转消息在 `KeepActiveVisuals` 开启时同样要被默认处理——基座的
`KeepActiveVisuals` 拦截把 wParam 固定成 1，状态不翻转默认处理就不重绘
（运行时切 `DwmUseDarkMode` 标题栏不更新）。补偿期间置位内部标志放行原样
转发，且序列固定 `0→1` 结束在激活态（窗口恒呈激活观感，按真实激活态发
`1→0` 会在真实失活时把失活观感画上标题栏）；见「失活观感」。

## 验证

- `DwmAppearanceTests`：`DwmGetWindowAttribute` 读回 20/19 属性值，断言启动
  应用与运行时切换（Win11 走 20 路径、自动重绘不触发补偿）。Win10 19044
  实测：直接设属性不重绘（标题栏带亮度不变）、翻转后重绘；
  `Keep_active_visuals_dark_mode_toggle_repaints_title_bar` 本机真实走补偿
  路径通过。
- Demo：勾选「深色窗口（DwmUseDarkMode）」标题栏变深、阴影变浓变大；运行时
  切换即时重绘。

## 窗口圆角

`DwmCorner`（`DwmCornerPreference`，默认 `Default`）：Win11+ 窗口圆角偏好。

| 档位 | 值 | 效果 |
| --- | --- | --- |
| Default | 0 | 交给系统策略（按窗口类型/系统设置） |
| DoNotRound | 1 | 强制直角 |
| Round | 2 | 强制圆角（约 8px，随 DPI 缩放） |
| RoundSmall | 3 | 强制小圆角（约 4px，随 DPI 缩放） |

Win11 之前系统无此属性（attr 33），`DwmSetWindowAttribute` 拒绝后静默跳过，
不报错。注意 `Default` 不等于「圆角」，也常被用来显式回退系统给无 chrome
窗口的默认圆角。

圆角档位还会改变 DWM 阴影：`RoundSmall` 与 `Round` 一样影响阴影颜色深度
与半径（Win11 实测），Demo 下拉切换时对照窗口外缘即可见。

### 验证

- `DwmCornerTests`：读回 attr 33 断言启动应用与运行时切换（Win11）；非
  Win11 上读回失败即走静默跳过分支。
- Demo：下拉四档切换，圆角变化即时可见（Win11）。

## 边框 / 标题栏 / 文字颜色

`DwmBorderColor` / `DwmCaptionColor` / `DwmTextColor`（`DwmColor`，默认
`Default`）：Win11+ 的三个 DWM 颜色属性（attr 34/35/36），Win10 上静默无效。
`DwmCaptionColor`/`DwmTextColor` 为原生标题栏窗口专属——ChromeWindow 无
原生标题栏可着色，设置无视觉效果（自绘标题栏色彩走 TitleBar token，
见 `chrome-window.md`）；`DwmBorderColor` 对两类窗口均有效（边框均由
DWM 画）。

`DwmColor` 三态，XAML 可直接写字符串：

| 态 | XAML | 语义 |
| --- | --- | --- |
| Default | `"Default"` | 恢复系统默认色 |
| None | `"None"` | 不绘制（边框/标题栏；文字色官方未定义此态，按 Default 处理） |
| 自定义 | `"Red"`、`"#FF3366"` | COLORREF，`DwmColor.FromColor` 构造；无 alpha 通道，透明色不支持（A 位丢弃拍平，ToString 输出 `#RRGGBB`） |

与深色模式的互动（原生标题栏窗口）：自定义标题栏色会覆盖深色模式的标题栏观感（背景以
CaptionColor 为准），标题文字在深背景下须显式给 `DwmTextColor` 浅色。

### 验证

- `DwmColorTests`：三态原始值映射（DEFAULT/NONE/COLORREF 位序）、相等
  语义、转换器解析、三属性读回断言（Win11）；非 Win11 上读回失败即走
  静默跳过分支。
- Demo：边框/标题栏/文字三组预设下拉切换，即时生效（Win11）。

## 背景材质

`DwmBackdropType`（`DwmBackdrop`，默认 `Auto`）：Win11 22H2（build 22621）+
有效，更早系统静默无效（清屏色不动，白底照常）。版本出处：官方文档
DWMWINDOWATTRIBUTE 对 DWMWA_SYSTEMBACKDROP_TYPE 标注
「This value is supported starting with Windows 11 Build 22621」
（同页圆角/三色为 22000）。

| 档 | 材质 | 特性 |
| --- | --- | --- |
| Auto | 系统策略 | 通常无材质 |
| None | 无 | 纯色底 |
| Mica | Mica 主窗口 | 取自桌面壁纸，静态、低功耗 |
| Acrylic | Acrylic 临时窗口 | 实时模糊背后内容，开销较高 |
| MicaAlt | Mica Alt 标签窗口 | 壁纸变体色调 |

`IsBackdropActive`（只读）：读回 attr 38 实际生效值，材质档为 true。

`DwmExtendFrameToClient`（bool，默认 true）：材质档是否把玻璃帧扩至全窗。
关掉则仅原生标题栏有材质（客户区照常不透明）。

### 失活观感

失活时 DWM 整体转 inactive 渲染：材质变暗淡、标题栏前景/背景变灰、
阴影变淡变收、边框变灰。

**Win10 的缺口：无标题栏窗口失活后顶边线缺失**——DWM 只在激活态为顶边
出线，失活顶带 1px 无任何原生绘制、透出窗口背后（实测：顶带像素 = 窗口
背后内容本身——白底内容窗取到背后终端的 `#FFFFFF`、绿底内容窗取到桌面
`#F5F5F5`；本机 19044 复测：绿底垫窗在背后时顶行 = 垫窗纯绿 `#00FF00`）。
侧/右/底线不受影响，有原生线（本机桌面底实测 `#A5A5A5`，与窗口**自身**内容
无关——白底/绿底两窗同值；但随**背后**内容混合：绿底垫窗背后实测 `#2BAA2B`
≈33% 黑叠加，`#A5A5A5` ≈ 33% 黑叠 `#F5F5F5` 桌面）。又因激活线本身极淡（本机
浅色主题实测：白底 `#F0F0F0` ≈6% 黑叠加、浅灰桌面背景下 `#E7E7E7`），浅色
背景下"失活顶界"只剩窗口阴影的暗环可辨——**关掉系统窗口阴影即彻底消失**
（库不自绘边框，线由 DWM 出）。详见 [chrome-window.md](chrome-window.md)
「失活顶边线」。

`KeepActiveVisuals`（bool，默认 false）拦 `WM_NCACTIVATE` 按激活态
（wParam=1）转发默认处理：属性初衷是背景特效（失活时材质保持亮暗），
SystemWindow 上拦掉的是整个 inactive 渲染（标题栏前景/背景、阴影、边框
一并不变——副作用而非目标）；ChromeWindow 不复刻自绘标题栏（失活转灰走
`TitleBar.InactiveForeground` 触发器，背景默认透明不随激活变化——原生无
材质两态同色），但边框/阴影同为 DWM 帧，随转发一并保持激活观感。**它是
顶边线缺失的现成变通，不是正解**：

- 拦的是**整个** inactive 渲染，不是只留一条顶边线——SystemWindow 失活反馈
  全丢；ChromeWindow 自绘标题栏仍转灰而 DWM 边框保持激活，两套观感不同步；
- **收益随主题、代价不对称**：恢复出的顶线 = 激活线浓淡（本机浅色主题下仅
  ≈6% 黑），同时把失活态原本可辨的侧/底线（`#A5A5A5`）一并拉淡——顶淡侧
  深，四边不再同调；
- 手法未文档化（`WM_NCACTIVATE` 假报 wParam=1），随系统实现变动风险自担。

干净的修法是在 WPF 层自绘失活顶线（未做；落点与颜色约束见
[chrome-window.md](chrome-window.md)「失活顶边线」）。观感保持不与系统版本
耦合（Win10 同样生效），材质亮暗为 Win11 能力。

转发参数：wParam 恒 1，lParam 按 `HasNativeTitleBar` 分岔：

| 窗口类型 | lParam | 理由 |
| --- | --- | --- |
| 有原生标题栏（SystemWindow） | 原样转发 | 默认处理的重绘是 NC 观感兜底（Win10 深色刷新补偿发的也是这组消息） |
| 无原生标题栏（ChromeWindow） | 恒 `-1` | 默认处理会按经典主题重绘 NC 带，而这类窗口的 NC 带已被接管（客户区顶到窗口顶）——重绘落在标题栏位置上就是闪现一条 Classic 标题栏（Win10 实测：顶部约 20 余像素带被整块重绘）；`-1` 的「跳过重绘、按 wParam 走的激活态处理照常」语义 MSDN 未文档化（称 lParam 未使用），与 WPF `WindowChromeWorker` 同款手法 |

> Win10 深色刷新补偿发的翻转消息在补偿期间绕过拦截原样转发（否则
> wParam 被固定成 1、状态不翻转，运行时切 `DwmUseDarkMode` 标题栏不重绘
> ——深色属性已写入、读回为真，截帧仍是浅色）；`KeepActiveVisuals` 下
> 补偿序列固定 `0→1`，终态仍是激活观感。见「Win10 的刷新补偿」。

材质亮暗另受 `DwmUseDarkMode` 影响（深色模式渲染深材质、浅色模式渲染浅
材质），与激活态叠加决定最终观感。

### 透出的三个条件

材质只画在玻璃帧覆盖范围（默认仅原生标题栏）背后——只开背景透明的客户区
无材质、显示为黑。全窗透出缺一不可：

1. **玻璃帧扩至全窗**——库管理（`DwmExtendFrameToClient`，默认 true）：
   `DwmExtendFrameIntoClientArea` 四边距全 -1。
2. **清屏色**（`HwndSource.CompositionTarget.BackgroundColor`）——库管理：
   随扩展档透明，非扩展/纯色档还原白（无材质时透明像素合成出来是黑窗）；
   消费者不要另行修改。
3. **窗口 `Background`**——消费者决策：设 `Transparent` 才能让 WPF 层
   不遮挡材质。不透明背景时材质实际未显示（`IsBackdropActive` 仍可能为
   true——系统层已生效，只是被盖住）。

> 分层透明窗口（`AllowsTransparency`，WS_EX_LAYERED）**也能用材质**，
> 且不依赖也无视玻璃帧扩展（实测 Win11 build 26100，见
> `Labs/WinFrame.Labs.LayeredBackdrop`）：attr 38 直接生效。但材质以
> 窗口矩形为界（四边直角），内容范围外的材质**可见却不可交互**（命中
> 按分层 alpha，鼠标穿透）——自绘圆角/内缩边距的窗口会视觉破损，
> 纯直角贴边的无边框窗口表现正常。路线取舍：AllowsTransparency 强绑定
> 无边框且分层渲染较慢；需要自定义形状的窗口走「普通窗口 + 玻璃帧
> 扩展」（`DwmExtendFrameToClient`）。
>
> 将来的自绘 chrome 窗口（不走 WindowChrome）落地时仍须实测：剥框架
> 路线与全窗玻璃扩展的兼容。

### 应用顺序

`ApplyDwmAppearance` 统一入口，固定按「深色 → 圆角 → 颜色 → 材质」应用。
材质渲染深浅跟随色彩模式（深色模式渲染深材质，实测）；设置顺序的先后
是否影响首帧行为未实测，固定顺序只为行为可预期。

### 验证

- `DwmAppearanceTests.Keep_active_visuals_dark_mode_toggle_repaints_title_bar`：
  开 `KeepActiveVisuals` 的 SystemWindow 运行时切 `DwmUseDarkMode` 深/浅，
  PrintWindow 抓帧断言标题栏带平均亮度随之变暗/变亮（Win10 补偿失效时亮度
  不变；Win11 自动重绘同样通过）。
- `DwmBackdropTests`：默认值（含 `DwmExtendFrameToClient`/`KeepActiveVisuals`）、
  读回 attr 38 断言 Mica/None 切换与 `IsBackdropActive`（22H2+）；更早系统
  读回失败即走静默跳过分支。
- `ChromeWindowTests.Keep_active_visuals_deactivation_does_not_repaint_chrome`：
  开 `KeepActiveVisuals` 的 ChromeWindow 发 `WM_NCACTIVATE`（wParam=0）前后
  PrintWindow 全内容抓帧，标题栏带洋红哨兵占比 > 0.9（未被 Classic 标题栏
  重绘盖住）。**不逐字节比对**——并行测试的窗口开关会改真实激活态（DWM
  边框环/前景色变），但不碰标题栏带底色；无对照组用例。
- Demo：背景材质下拉切换 + 「材质扩展至客户区」勾选对比全窗/仅标题栏
  （窗口 `Background="Transparent"` 已配），建议同时勾选深色标题栏观察
  Mica 深/浅两种渲染；勾「失活保持激活观感」后点其他窗口对比失活观感。

## 合成状态变化与 DWM 不可用

Win8 起 DWM 合成恒开，官方文档称 `WM_DWMCOMPOSITIONCHANGED` 不再发送；
但 DWM 重启、会话切换、驱动 TDR 等异常态下消息仍会到达——WPF
`WindowChromeWorker._HandleDwmCompositionChanged → _ExtendGlassFrame`
的 0x80263001 崩溃即由此路径触发（Win10/Win11 用户报告常见）。

### 容错契约

| 环节 | 行为 |
| --- | --- |
| DWM API 失败 | 按 HRESULT 静默忽略，不升级为异常（对照 WindowChrome 的 COMException） |
| 消息到达 | 异步（Dispatcher Background）重放一次 `ApplyDwmAppearance`，给合成器恢复留时间；排队期间窗口销毁则跳过 |
| 扩帧失败 | 清屏色保持白（透明清屏色配不上材质会合成出黑窗），下轮消息再试 |
| `IsDwmEnabled` | 按 `DwmIsCompositionEnabled` 的真实状态查询；Win8+ 合成在设计上不可被应用禁用，但 DWM 重启等窗口期会翻 FALSE（实测见下），恢复时随消息重采 |

> `DwmIsCompositionEnabled` 的返回值与调用方清单无关（Win11 26100 实测：
> 无清单 / 仅声明 Vista+Win7 / 声明 Win8+ 三种变体结果一致）；流传的
> 「清单未声明 Win8 兼容会返回 FALSE」说法未能复现，不据其设计。

### 实测：DWM 重启窗口期（Win11 26100）

可见顶层探针窗口 + 200ms 轮询，中途结束 dwm.exe（系统会自动重启）：

| 相对时刻 | 观测 |
| --- | --- |
| 0 | 稳态：`DwmIsCompositionEnabled`=TRUE、扩帧 hr=0 |
| +5.2s | 结束 dwm.exe |
| +6.02s | 收到 `WM_DWMCOMPOSITIONCHANGED`——Win8+ 并非「不再发送」，DWM 异常态会到达 |
| +6.03s | `DwmIsCompositionEnabled` 翻 FALSE（与消息几乎同时，非「消息到了 API 不变」） |
| +6.15s | `DwmExtendFrameIntoClientArea` 失败：0xD0000701 → 0x80263001（即 WindowChrome 崩溃码） |
| +6.37s | DWM 重启完成后**再发一次** `WM_DWMCOMPOSITIONCHANGED`，API 回 TRUE |
| +7.39s | 扩帧恢复 hr=0，并收到 `WM_DWMCOLORIZATIONCOLORCHANGED` / `WM_DISPLAYCHANGE` |

读法：「设计上不可禁用」（`DwmEnableComposition` 无效）与「运行时瞬时不可用」
（API 真翻 FALSE）并存；恢复时系统必发第二次消息，这是异步重放能收尾的依据。

### 验证

- `DwmAppearanceTests`：向窗口发 `WM_DWMCOMPOSITIONCHANGED`，排空 Dispatcher
  后断言窗口存活、材质属性维持；先发消息再关窗，断言排队回调跳过不崩。
- Labs：`WinFrame.Labs.DwmProbe.exe 40 5` 复跑 DWM 重启窗口期（第 5 秒
  结束当前会话 dwm.exe，桌面会闪），观察消息/API/扩帧三项，输出样例见
  该 Lab 的 README。
