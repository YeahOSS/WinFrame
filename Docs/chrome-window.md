# ChromeWindow

自绘 chrome 窗口。不使用 WindowChrome（System.Windows.Shell 自 .NET 4.5 起，
net30 目标没有），原生标题栏由自绘标题栏替代，非客户区命中与 resize 帧经
WndProc 接管。能力分批落地：原生 chrome 移除（含 NC 几何接管）→ 标题栏
按钮支持（命中分发/三键/拖拽）→ 图标字体化（三键字形）→ Snap 浮窗
热区 → DWM 框架与区域。NC 内缩双策略（IsResizeFrameInClient，
SystemWindow 同享）延后；全屏是基座能力，SystemWindow 同享。

## 系统菜单策略（移除 → 增强菜单接管）

**移除**（原生 chrome 移除批次，实测记录保留）：WTNCA_NOSYSMENU 与
NODRAWCAPTION/NODRAWICON 同一调用（见手段表），主题引擎不显示原生系统
菜单。实测（原生 WPF Window 探查，WinFrame.Labs.NativeChrome，
2026-11-05/06）：NOSYSMENU 只抑制图标单击菜单与双击默认命令，Alt+Space
与标题栏右键菜单不受影响（未耦合）；NODRAWICON 是纯绘制抑制，**单独设/
清该一位不触发重绘**（效果随重绘显形：单独设图标不消失，重设图标触发
重绘后消失、占位保留），须配合 NOSYSMENU 才隐图标且标题前移；两位**同设
同清（单次调用）自带触发重绘**（NOSYSMENU 动标题栏布局即重排），效果
立即显形。两位且须同设同清——分次清位有顺序黏滞（先清菜单位再清图标位
则图标空白不回绘）。原生系统菜单影响 Snap Layout 与标题栏材质（消费侧
实测）；WS_SYSMENU 样式位是更高优先级的开关：剥掉后图标+三键不绘制、
菜单全路径禁绝，但**标题栏区域与 caption 语义仍在**（空白标题栏可拖拽、
双击最大化还原，Alt+F4、Win+箭头与拖顶贴靠浮窗照常——只有悬停最大化按钮
浮窗失锚点，另需 WM_GETTITLEBARINFOEX 汇报按钮坐标）。**ChromeWindow 恒剥
WS_SYSMENU（不补）**：句柄就绪剥一次（系统菜单增强启用时也不补位——补位
实测 Snap 浮窗热区与半透明透出原生按钮双双回归，见 system-menu.md；WPF
的 WindowStyle 切换只动 WS_CAPTION 位组、不碰该位，实测），
WTNCA_NOSYSMENU 保留为主题层抑制。

**HTSYSMENU（HitTest=SystemMenu）与原生路径的限制**（消费侧实测，Win11）：
标注后走 DefWindowProc 原生路径时，单击热区限制在窗口可见范围左上角约
32×36 像素内（即原生标题栏图标范围），菜单弹出位置的纵坐标也恒为原生
标题栏底部——标注元素脱离原生图标位布局就呼不出或位置错乱；双击默认
命令也不随菜单移除消失（WS_SYSMENU 剥除后仍触发关窗，误触双击即关）。
这些限制是 DefWindowProc 的固有推断，**只约束原生路径**。

**增强菜单接管**（ChromeWindow 恒显——自建路径无「未启用」态；全量设计见
system-menu.md）：触发消息自吞自弹——TrackPopupMenu 自定坐标（锚点=自绘
标题栏底部，随标题栏高度走）、图标单双击计时分离（双击关窗不闪菜单）、
按住拖动转 HTCAPTION 系统拖拽，上述限制全部绕开。默认模板图标已标
HitTest=SystemMenu（单击弹菜单/双击关窗/拖动移动）——图标区恒弹
（未定制弹纯默认项菜单，与原生窗口观感对齐）；右键/Alt+Space 同款
恒弹。汇报侧槽位仍不填该元素（Snap Layout 浮窗锚点只报三键，见
Snap Layout）。

### ShowIcon 支持

标题栏图标显隐，`WindowBase.ShowIcon`（默认 true）两种落地：

- **SystemWindow**（Win32 绘制抑制）：隐藏图标采 WTNCA 路线——
  NODRAWICON+NOSYSMENU **同设同清**（单次调用 dwMask=0x6；两位分次
  清位有顺序黏滞，探查定稿），比仿 WinForms 方案（WS_EX_DLGMODALFRAME
  + 清 WM_SETICON 句柄 + 拦截更新）简洁直接；仿 WinForms 方案留
  Labs 对照（WinFrame.Labs.NativeChrome）。同设同清单次调用自带触发
  重绘，显隐立即见效（探查实测）。
- **ChromeWindow**（界面可见性）：自绘标题栏的图标元素直接绑定显隐
  （模板触发器），不动 WTNCA（原生 chrome 移除本来恒抑制）。

### ShowTitle 支持

标题文本显隐，`WindowBase.ShowTitle`（默认 true）两种落地：

- **SystemWindow**（Win32 绘制抑制）：`WTNCA_NODRAWCAPTION` 单独一位
  设/清——纯绘制抑制无连带（无占位/布局变化），与 NODRAWICON/
  NOSYSMENU 两位无关；不需重绘、即时生效。
- **ChromeWindow**（界面可见性）：自绘标题栏的中区内容槽直接绑定显隐
  （模板触发器，与 ShowIcon 同款），藏的是内容槽整体（自定义 Content
  同受控）。

验证：ShowTitleTests 4 条——默认值/两类窗口落地/初始值窗口显示前生效/
ChromeWindow 显隐跟随（91 全绿）。

### 图标源解析（EffectiveIcon）

自绘标题栏的图标显示源是只读属性 `EffectiveIcon`：`Icon` 非空即
`Icon` 本身；空则解析原生图标（与原生标题栏此时的图标对齐）。链序按
官方 WM_GETICON 文档 Remarks 推荐：

1. `WM_GETICON(ICON_SMALL2)`——**lParam 传被取图标的 DPI**（官方语义：
   查询方按目标 DPI 要图标，应答方可按 DPI 返不同图标），应答含
   DefWindowProc 对 WM_SETICON 图标的回落；
2. `GetClassLongPtr(GCLP_HICONSM)` → `GCLP_HICON`——窗口类图标；
3. `LoadIcon(IDI_APPLICATION)`——系统默认应用图标兜底，自绘标题栏
   总有图标可显示。

链上句柄均为共享/非拥有句柄（勿销毁），HICON 经
`Imaging.CreateBitmapSourceFromHIcon` 转冻结 BitmapSource。刷新时机：
句柄就绪、`Icon` 变更、`WM_DPICHANGED`（按新 DPI 重解析）。
验证：ShowIconTests 8 条——显隐默认值/两类窗口落地/显隐初始值窗口
显示前生效/生效图标优先级与回落/Icon 变更跟随/解析链与 DPI 查询两档
（全绿）。

### 标题栏按钮显隐（ShowMinimizeButton / ShowMaximizeButton / ShowCloseButton）

三键显隐属性（默认 true）。min/max 两键面向的设计=**保留大小调节
能力**（拖边框 resize）**但不放开最大化/最小化能力**——按钮不出、
双击标题栏也不放大（如尺寸随内容的工具面板、有合理大小范围的
设置窗）；关闭键独立（无能力位，见下）。与 ResizeMode 正交——
ResizeMode 裁剪能力（NoResize 去 min/max、CanMinimize 去最大化），
本组属性在**保留窗口大小调节能力**（WS_THICKFRAME 不动）的前提下
逐键裁剪：

- **原生侧**（Win32 样式/系统菜单，灰显与隐藏随系统渲染）：min/max 清
  `WS_MINIMIZEBOX`/`WS_MAXIMIZEBOX` 能力位——两位全无按钮组只剩关闭、
  缺一位则缺的灰显不消失（与原生按钮渲染规则同款，观感人工验证）；
  关闭按钮无样式位，走系统菜单 `SC_CLOSE` 使能态灰显（灰显随系统绘制，
  按钮不消失）。目标位=「WPF 按 ResizeMode 会设的位」与属性的与——
  **属性优先级低于 ResizeMode**（不推翻）：NoResize 下两属性置 true
  也不出按钮，CanMinimize 下 ShowMaximizeButton 同无效（最大化已随
  ResizeMode 裁掉）；ShowMinimizeButton 在 CanMinimize 下仍有效。WPF 的 ResizeMode
  变更会重算样式位冲掉属性写入（先设属性后改 ResizeMode 实测场景），故
  任何样式写入都在 **WM_STYLECHANGING** 按属性覆写（官方语义：可检查并
  修改提议样式）。
- **ChromeWindow**（模板可见性）：直接隐藏对应按钮（原生灰显不复刻）；
  与 ResizeMode/ToolWindow 触发器同值（Collapsed）叠加，任一命中即隐藏。
- **命令闸（两层）**：`MinimizeCommand`/`MaximizeRestoreCommand`/
  `CloseCommand` 按对应属性不动作（拦命令入口与未显示窗口的回落赋值）；
  **WM_SYSCOMMAND 管线**统一吞掉 `SC_MINIMIZE`/`SC_MAXIMIZE`/`SC_CLOSE`
  ——按钮灰显/菜单灰显只拦点击，Alt+F4（SC_CLOSE）、任务栏右键
  （SC_MINIMIZE/SC_MAXIMIZE）与直发同走命令管线，闸在此统一拦住。
  `SC_RESTORE` **分态**：最小化态恒放行（恢复路径——任务栏点击/双击
  还原已最小化窗口，拦了窗口卡死）；**最大化态且无最大化按钮=锁住**
  ——程序化最大化（WindowState 赋值）后双击/拖动标题栏不掉出，进出
  只走程序化途径（与 SC_MAXIMIZE 闸合成"最大化态交互全锁"，消掉
  单向门）。拖动的 drag-to-restore 不经 `SC_RESTORE`（系统在拖拽循环
  内还原+移动），故该态连 `WM_NCLBUTTONDOWN(HTCAPTION)` 一并吞掉
  （拖拽不开始；最大化窗口移动本无意义）。程序化途径 WindowState
  赋值/Close()/`WM_CLOSE`（系统关窗协议，关机/任务管理器同路径）不受
  属性约束。
  系统途径现象（不干预）：Win+上最大化随 WS_MAXIMIZEBOX 清除已被
  系统禁用；Win+下还原随 SC_RESTORE 闸自然被禁（连带）；Win+左右
  半屏 snap 不受影响；Snap Layout 浮窗无最大化按钮锚点不出现。

验证：CaptionButtonTests 11 条——默认值/样式位跟随与恢复/不推翻
ResizeMode/ResizeMode 变更不回冲（覆盖回归）/SC_CLOSE 灰显往返/
命令闸/命令管线拦截与 SC_RESTORE 分态（最大化锁定、最小化恢复）/
拖动标题栏锁定/程序化关闭放行/ChromeWindow 显隐与组合语义
（102 全绿）。

### 帮助按钮（ShowHelpButton）与帮助管线

标题栏帮助按钮（"?"）显隐，`WindowBase.ShowHelpButton`（默认 false）
两种落地；点击统一进**帮助模式**（问号光标，再点内容区控件求助、
ESC 取消），求助经帮助请求管线派发：

- **SystemWindow**（原生样式位）：`WS_EX_CONTEXTHELP` 扩展样式位
  （写入即重绘，无需 FRAMECHANGED 补偿）。Win32 渲染细节：只在
  min/max 按钮都**缺席**时才绘制"?"（帮助按钮与 min/max 互斥），
  且**工具窗框架不绘制**——`WindowStyle.ToolWindow` 或
  `ShowInAltTab=false` 时哪怕只剩关闭按钮、哪怕
  `ResizeMode=NoResize`，"?"也不出现；库不干预、不推翻。普通窗口
  需配合 ShowMinimizeButton=false / ShowMaximizeButton=false（或
  ResizeMode.NoResize）。点击走
  `SC_CONTEXTHELP`（WPF 吞该系统命令进不了系统帮助循环，基座
  手搓帮助循环代替）。
- **ChromeWindow**（模板可见性）：自绘帮助键（字形 U+F63F，标注
  `HitTestCode.Help`），默认 Collapsed、属性置 true 显示；**不复刻
  原生互斥**（自绘无 Win32 渲染约束，可与三键共存）；NC 点击走
  按下-释放同键判定后进帮助模式（与原生"?"同语义，不进命令管线）。

**帮助请求管线**（三个入口同一出口）：

| 入口 | 行为 |
| --- | --- |
| 原生"?"（SC_CONTEXTHELP）/ ChromeWindow 帮助键 | 进帮助模式：问号光标+捕获，下一次客户区点击=求助点（点击吞掉不落到控件），ESC 取消 |
| F1（`ApplicationCommands.Help` 命令绑定） | 对**键盘焦点**元素直接派发（不进模式） |
| `WM_HELP`（F1 未处理的后置翻译/菜单帮助项） | 按 `HELPINFO.MousePos` 屏幕坐标直接派发（OS 已解析求助点） |

派发路由（`DispatchHelpRequest`）：命中元素沿树向上最近的 `HelpTopic`
附加属性（Inherits）继承值为**共同参数**——`HelpRequested` 通知**恒触发**、
`HelpCommand` 绑定且 CanExecute 通过时**同次执行**（Button.Click+Command
同款双触发，互不压制，顺序先事件后命令）。F1 的命令绑定认领条件=
任一消费者在场（HelpCommand 或 HelpRequested）。

**语义取舍**：

- **不做命令闸**（区别于三键显隐）：三键都改变窗口状态（最小化/
  最大化/关闭），须闸住键盘路径（Alt+F4、任务栏右键）防绕过按钮；
  帮助是纯回调、**不影响任何状态**，无状态可守——F1/WM_HELP 是否
  派发由消费者决定（有 HelpCommand/HelpRequested 即认领），
  ShowHelpButton 只管按钮显隐。「无按钮但要 F1」由消费侧自建
  ApplicationCommands.Help 绑定实现（内部绑定让位）。
- **F1/WM_HELP 直接派发、不进帮助模式**：对齐原生对话框语义
  （F1=当前焦点的上下文帮助，上下文已知；"?"=鼠标指认求助点，
  需模式）。两条入口各对应一种上下文来源（键盘焦点 vs 鼠标指认）。
- **命令/事件双触发、不互斥兜底**：与 Button.Command+Click 一致
  ——互斥兜底会让事件在命令接管后被静默压制（订阅方无感知）。

验证：HelpButtonTests 10 条——显隐默认值/EXSTYLE 位往返/WM_HELP 路由
与坐标 topic 命中/命令+事件双触发（含命令拒绝仍通知）/F1 认领闸与
焦点 topic 解析/ChromeWindow 显隐与 HTHELP 命中/帮助模式端到端
（101 全绿）。

## 原生 chrome 移除

| 手段 | 作用 |
| --- | --- |
| SetWindowThemeAttribute(WTA_NONCLIENT, NODRAWCAPTION/NODRAWICON/NOSYSMENU) | 主题引擎不画原生标题栏内容（文字/图标）且不显示原生系统菜单 |
| 吞 WM_NCPAINT（Win10）/ WM_NCUAHDRAWCAPTION / WM_NCUAHDRAWFRAME | 主题/DWM 在 NC 带的残余绘制不落屏（Win11 NCPAINT 不动，默认路径无害） |
| WM_NCACTIVATE lParam=-1 转 DefWindowProc | 防激活切换画经典蓝框/Classic 标题栏（Win10 实测 lParam=0 会闪）；`KeepActiveVisuals` 时由基座先拦，同样以 lParam=-1 转发（wParam 固定 1，见 `dwm-appearance.md`「失活观感」） |
| Win10：剥 WS_DLGFRAME | 消白头条/对话框粗边框（保留 WS_BORDER）；Win11 DWM 不看这套样式，不动。**样式位变更后必须重剥**——WPF 的 WindowStyle/ResizeMode 变更重算样式位会把位加回来，Win10 的 DWM 随即重按 WS_CAPTION 合成原生 chrome（消费侧实测：切 WindowStyle=None 再还原后出现白色厚边框，焦点变化触发 NC 重绘时呈 Classic 样式；本机 19044 复测：顶带已收至 1px，露出顶 1px 白线 + 框架隐形边距消失/边框变粗）。落点见下节「样式重剥」 |
| Win10：NoResize 补 WS_THICKFRAME | DWM 阴影依据（Win10 只为带 thickframe 的窗口画阴影） |
| WM_NCCALCSIZE 四边内缩（恒接管，不走 DefWindowProc） | 标题栏**空间**移除：默认处理按 WS_CAPTION 留顶带，接管后客户区顶到窗口顶（Win11）/顶 1px（Win10）；左右底内缩出隐形 resize 边框（系统边框+padding 厚度**减 1**，DPI 感知；减 1 的由来见「NC 几何细节」）。返回 0 不用 WVR_\*（防主题/解锁切换整窗重绘致内容瞬移一帧，消费侧实测） |
| WM_GETMINMAXINFO 改写 ptMaxSize/ptMaxPosition（恒接管，**不吞**） | 最大化矩形统一为「工作区外扩一圈系统边框」。系统按窗口样式推导最大化矩形：带头样式（WS_CAPTION+WS_THICKFRAME）的可调整大小窗口=工作区外扩；Win10 剥 WS_DLGFRAME（失 WS_CAPTION 语义）或 NoResize（无 WS_THICKFRAME）时=**显示器矩形外扩**——窗口盖住任务栏区域（shell 视作全屏收起任务栏）、客户区外溢出屏、内容四周被裁（本机对照实测：同一窗口剥/不剥 WS_DLGFRAME，最大化矩形底边 1159 ↔ 1209）。改写后矩形只跟工作区走，normal 态与 Snap 半屏不受影响；不吞消息（WPF 的 Min/MaxWidth 约束照常）。ptMaxPosition 按**相对显示器原点**的偏移给——系统换算时内部再叠显示器原点，给虚拟屏幕绝对坐标会叠两次，副屏原点为负时窗口甩出屏外（实测副屏在左时左移到 -4809、屏上只剩窄条） |

主题属性抑制只挡绘制、不动框架合成，Win10 残留的框架合成由样式修正处理；
标题栏空间由 NCCALCSIZE 收掉（绘制+空间合起来才是完整的 chrome 移除）。

NC 几何细节（system 模式恒定，双策略延后）：

- Resize：四边内缩隐形边框；顶带=normal 态 Win11 0px / Win10 1px。
  **内缩量 = 系统边框+padding 厚度 − 1**（2026-11-30 实测修订，原为整厚度）：
  DWM 在窗口可见边缘画「边框线 + 内侧 1px 白色高光」两像素，客户区按整
  厚度内缩就把这 2px 全留成框架带，而 resize 的增量重绘只补边框线、
  漏掉高光像素——拖拽放大后新增的那段呈「白线/黑块」断续残留（黑块＝
  高光位未绘制），纵横向对称（拖底边→左右两侧、拖左右→底部），
  `RedrawWindow(RDW_FRAME|RDW_UPDATENOW)` 与 `SWP_FRAMECHANGED` 均
  无法补救（实测）。少缩 1px 让客户区盖住高光位，框架带恰剩 1px 边框线
  ——对照 `SystemWindow`：其框架带本就 1px（客户区 9px vs DWM 框架
  8px），故从无此现象；Cwin 原先客户区 9px vs 框架 7px 露了 2px。
  顶带不受影响（Win11 仍 0px，实测顶部留 0 与留 1 表现一致）。
  **这条 2px 框架带也是常态下「左右两侧边框短细线」的来源**——系统开
  「在标题栏和窗口边框上显示强调色」时框架线取强调色（默认蓝），未开时
  为暗灰线 + 1px 白色高光；收成 1px 后只剩一条框架线，与 `SystemWindow`
  的边缘结构逐像素一致（同一次运行实拍，窗口左缘由外向内：
  `0A0A0A×7 | 353535 | FF0000…`，两窗口完全相同）。故该项修订一并解决
  「拖拽时的黑线残留」与「两侧短细线」两个症状（消费侧 Win11 实测：
  两处同时消失）。
  **最大化例外**：客户区直接取所在显示器工作区，不按窗口矩形内缩——
  外悬量=系统边框度量，按矩形内缩等于赌外悬量（Win10 曾按「矩形即工作区」
  零内缩，实测矩形是显示器外扩，客户区因此外溢）。最大化矩形本身由
  WM_GETMINMAXINFO 统一为「工作区外扩一圈边框」（见手段表），外悬带的
  视觉收口在「DWM 框架与区域」包（zoomed 区域裁剪）处理。
- NoResize：顶 1px 锚（Win10 四边 1px）——DWM 阴影/圆角锚定带，带内
  绘制由 NC 绘制吞掉兜底。
- `SizeToContent`：触发一次真正的重新测量，让 WPF 把它缓存的 NC 换成实测值
  ——那个缓存取自窗口创建时（原生标题栏样式尚未剥除），会把窗口撑高一个系统
  标题栏；自己按实际 NC 算返回值反而破坏「窗口尺寸 = 客户区 + 缓存 NC」的
  不变量、把渲染区算小（内容底部被边框盖住），见
  [size-to-content.md](size-to-content.md)。

### 样式重剥

句柄就绪时剥的样式位（WS_SYSMENU 恒剥、Win10 的 WS_DLGFRAME）**活不过一次
WindowStyle/ResizeMode 变更**：WPF 变更时重算样式位，把剥掉的位按新样式加回来
（实测切 None 再还原后，GWL_STYLE 又带上 WS_CAPTION|WS_DLGFRAME，而 Win11 上
DWM 不看这套样式位、复现不出症状）。Win10 的 DWM 随即重按 WS_CAPTION 合成原生
chrome——消费侧看到的就是「白色厚边框」，焦点变化触发 NC 重绘后呈 Classic
样式（本机 19044 复测：NC 顶带已被 NCCALCSIZE 收至 1px，露出的是顶 1px 白线 +
框架隐形边距消失/边框变粗）。

落点是 WindowBase 在 WM_STYLECHANGING 调的钩子 `EnforceChromeStyles`（官方
钦定入口，可修改**提议**样式）：ChromeWindow 在此重剥 WS_SYSMENU，Win10 另剥
WS_DLGFRAME、NoResize 补 WS_THICKFRAME。走提议修正而非写入后再剥，避免
「加了又剥」的中间态闪烁。

### 拖拽内容抖动防护

拖动窗口时内容抖动/闪烁是无边框窗口经典坑（dotnet/wpf#3193，
`WindowChrome` 同源缺陷：拖动中位置在两个 NCCALCSIZE 结果间振荡，
观感=内容朝左上抖后还原）。解决方法三条，都是 NC 几何纪律：

1. **保留非客户区锚**：完全零内缩（客户区=窗口矩形）时系统把窗口按
   纯客户区处理，移动走「BitBlt 滚动客户区」而非整窗移动，拖动即闪
   （实测零内缩方案会回归拖拽闪烁/resize 残影，勿用）。Win10 顶 1px
   锚保留此职能；Win11 零顶锚不踩此坑——顶带命中由顶边 HTTOP 补偿带
   +标题栏命中分发接管，光标不会「瞬间落入客户区」触发误分类重算
   （即 #3193 里 1px 顶锚措施的等效职能）。
2. **NCCALCSIZE 双分支一致**（#3193 核心）：`wParam=TRUE`（命中测试）
   与 `wParam=FALSE`（WPF 布局查询）必须返回同一客户矩形——不一致则
   窗口原点在两种计算结果间来回跳（位置振荡）。两分支同走
   ApplyNonClientInsets（rgrc0 同址）是实现基线，改几何时勿让两分支
   分叉。
3. **NC 残余绘制不进客户区**：拖动/resize 时主题边框画进客户区、画了
   又被 WPF 覆盖，来回交替也是抖动来源——NC 绘制消息吞掉（见上表）。
4. **UseLayoutRounding 的小幅抖动**（WPF 渲染层，与本节 Win32 原生的
   大幅抖动无关）：前三条是 NC 几何层的内容大幅振荡（瞬移级）；
   UseLayoutRounding 引起的是像素级取整跳变，量级与层次都不同。该
   属性 `Inherits`，设任意祖先即全树生效；Window 级全局开在 125% 缩放
   下 resize 抖动（取整随窗口尺寸亚像素连续跳变，挪到根 Content 也不
   消除——继承等价，实测）。需要它的是浮层/边框类模板根（125% 下缺它
   文字子像素发虚），就地局部开。

主题/解锁瞬移是另一条线（WVR 重绘强制所致，见上表 NCCALCSIZE 行的
「返回 0」），与拖拽抖动机理不同，勿混归因。region 纪律（交互 resize
期间不动区域，防左缘 resize 振荡）随「DWM 框架与区域」包落地。

验证：ChromeWindowTests 11 条——WTNCA 设置成功（属性只写，uxtheme 无
GetWindowThemeAttribute 导出，不可读回）、NC 绘制消息吞 smoke、分 OS 样式
断言、`KeepActiveVisuals` 的 NCACTIVATE 重绘守卫（判据见
[dwm-appearance.md](dwm-appearance.md)「验证」）、NCCALCSIZE 几何契约（标题栏
空间移除/NoResize 顶锚/最大化客户区=工作区）、最大化矩形契约（Resizable/
NoResize/剥 WS_DLGFRAME 模拟 Win10 样式三例逐值一致，另按相对显示器原点报
位置）、客户区内缩恰留 1px 框架带、样式重剥（SYSMENU/DLGFRAME 各自剥净），
全绿。

### 失活顶边线（Win10，已知缺陷）

Win10 上 ChromeWindow 失活后**四边里唯独顶边没有线**：DWM 只在激活态为顶边
出线，失活态顶带是无绘制的 1px（透出窗口背后；本机 19044 复测：绿底垫窗在
背后时顶行 = 纯绿 `#00FF00`）；侧/右/底线两态都有（本机桌面底实测 `#A5A5A5`，
与窗口**自身**内容无关——白底/绿底两窗同值；但随**背后**内容混合：绿底垫窗
背后实测 `#2BAA2B` ≈ 33% 黑叠加）。库不自绘边框，线由 DWM
出，故顶界只剩窗口阴影的暗环提供对比——**关掉系统窗口阴影时顶界直接消失**。

几何与剖面（本机 Win10 19044 / 96dpi / 浅色主题实测；偏移以窗口矩形为 0，
取样=屏幕 DC `GetPixel`）：

| 层 | 左/右/底 | 顶 |
| --- | --- | --- |
| 窗口矩形 → 可见窗（`EXTENDED_FRAME_BOUNDS`） | 6px 隐形 resize 边距（不参与合成） | 0 |
| 可见窗 → 客户区 | 1px 框架带（原生线所在） | 1px 框架带 |

```
失活 左缘（自外向内）： 桌面 #EEEEEE | 阴影渐变 #EAEAEA…#D8D8D8 ×6 | #A5A5A5 原生线 | 客户区
失活 顶缘（自上而下）： 桌面 #DFDFDF | +0 #F5F5F5（透出背后） | 客户区 ← 无任何原生绘制
激活 顶缘/左缘（同点）： #F0F0F0（白底内容窗）/ #E7E7E7（浅灰桌面背景下）——≈6% 黑叠加，肉眼近乎不可辨
```

即**缺的只有"失活 × 顶边"这一格**；激活态四边都有线但极淡，浓淡随主题/accent
（本机浅色主题 ≈6% 黑叠加）。现成变通是 `KeepActiveVisuals`（失活按激活态
渲染 → 顶边线随之出现），收益与代价见
[dwm-appearance.md](dwm-appearance.md)「失活观感」。

干净的修法是在 WPF 层自绘这条失活顶线（未做），落地要点：

- 落点只有一处：**客户区外缘 1px**（NC 带画不进——WPF 不渲染该带、GDI 直写
  窗口 DC 不落屏、子窗口被裁到父窗口客户区）；
- **只画顶边**：侧/底线已有原生线，四边都画会在失活态与原生线相邻叠成 2px
  双线（实测：四边自绘环的左/右/底 = 原生线 + 自绘线各 1px 并列）；
- 颜色按**半透明**对齐原生失活线（实测 ≈33% 黑叠加：桌面底得 `#A5A5A5`、
  绿底垫窗背后得 `#2BAA2B`）；不要取不透明固定灰——原生线随背后内容混合，
  固定灰在非桌面背景下会走样；
- 显隐判据：Win10 且失活且非最大化/全屏（最大化客户区=工作区、全屏盖满整窗，
  两态都无顶带）；与 `KeepActiveVisuals` **择一**——同开则顶边两条线（DWM 按
  激活画的淡线 + 自绘线）浓淡不一。

## 标题栏按钮支持

### 命中分发（NCHITTEST 接管）

- **HitTest 附加属性**（可继承）标注元素的 NC 命中，值=公开枚举
  **`HitTestCode`**（完整 Win32 HT* 码表——HTERROR 为 DefWindowProc
  错误哨兵、不作标注值收录，值一致、方向命名同 WindowChrome 体系，
  内外共用）：默认 `Client`（未标注=客户区路由，
  覆盖在标题栏上的客户区元素不被误判可拖）；标题栏模板整体标注
  `Caption`（整条可拖），显式 `Nowhere`=按区域默认（标题栏内
  Caption）。标注值透传系统——NC 消息消费与命中分发共用同一套码，
  无映射层。窗口矩形内其余点一律 `HTCLIENT` 兜底，不让 DefWindowProc
  按样式分类（NoResize 补的 WS_THICKFRAME 会把边缘判成系统 resize）。
- **resize 热区**：窗口矩形与客户区矩形之间的带做矩形比较（纯函数可单测）；
  **顶边补偿带**——顶锚只有 0/1px 时顶带几乎不存在，命中带自窗口顶向下
  延伸一个系统边框厚度（Windows Terminal 同款），角区给斜向命中，三键
  按钮上方让位不抢（这补上顶边不可 resize 的缺口）。
- **resize 手柄**：默认模板右下角原生 `ResizeGrip` 控件（观感随系统
  主题），`ResizeMode=CanResizeWithGrip` 显示、最大化/全屏隐藏，标注
  `BottomRight`——拖拽即右下角 resize。客户区内显式标注（方向码等）
  由此生效透传；`Caption`/`SystemMenu`/三键属于标题栏分支，客户区里
  显式标注这三类码不参与命中（与缓存入选条件一致）；方向码在
  NoResize/最大化下忽略。
  SystemWindow 默认模板同样补回该控件（模板替换掉 WPF 默认 Window
  模板后默认手柄随之丢失）；WPF Window 的 grip 特判（ResizeGrip
  自注册，NCHITTEST 在手柄区返回 HTBOTTOMRIGHT/RTL 左下角）随基类
  自动生效，无需库内命中标注。
- **RTL**（`FlowDirection=RightToLeft`）：WPF 会给 HWND 置
  `WS_EX_LAYOUTRTL`，客户区坐标原点跑到**右上角**——凡直接经
  `ClientToScreen` 换算客户区几何处都会拿到倒装矩形，命中整条退化成
  `HTLEFT`（三键点不动）。元素屏幕矩形与 resize 热区按两极归一还原；
  标注里的方向码随视觉左右互换（模板 `HorizontalAlignment="Right"` 的
  手柄在 RTL 下视觉在左下，命中码同步为 `BottomLeft`）；详见
  [rtl.md](rtl.md)。
- **全屏命中**（`IsFullScreen`）：resize 全禁（矩形带与手柄标注同禁），
  caption/最大化钮降级 `Client`、min/close/help 保持可用（自定义模板保留
  标题栏时的兜底，默认模板已折叠）——详见 [full-screen.md](full-screen.md)。

### NC 交互与三键命令

- `IsNonClientHovered`/`IsNonClientPressed` 只读附加属性回写，供样式
  触发器呈现悬停/按压（如 Close 悬停变红）；WM_NCMOUSELEAVE 跟踪离开
  即清态——带误报复查（消费侧实测：ToolTip 显示时按下左键 OS 会误发
  leave 而鼠标并未离开按钮 / Snap 浮窗弹出时），光标仍命中三键则按
  当前光标切换 hover——不重注册跟踪（按住时系统约 1ms 一次误报，重注册
  会放大成风暴）。hover 只由 `NCMOUSEMOVE`/`NCMOUSELEAVE` 驱动，
  `NCHITTEST` 只返回命中码。客户区上下文（`Client` 宿主）里鼠标走
  客户区路由，样式里 IsMouseOver/IsPressed 触发器互补（NC 按钮不走该
  路径）。
- 三键命令 `MinimizeCommand`/`MaximizeRestoreCommand`/`CloseCommand`
  在 WindowBase 公开（自定义按钮可绑定）：**按下捕获-释放判定**——按下
  回写 pressed 并 SetCapture（释放通知必达，拖出按钮/窗口外也能收口），
  **释放与按下同键才执行命令**（按住拖到别处释放=取消，原生按钮语义）；
  捕获期鼠标消息以客户区形式进来、重查命中刷新 hover（按住拖过按钮高亮
  切换、拖出弹起、拖回恢复，pressed 归属保留到释放判定）。拖拽区双击
  最大化/还原，三键双击不放大窗口。命令经 `WM_SYSCOMMAND`
  （SC_MINIMIZE/SC_MAXIMIZE/SC_RESTORE/SC_CLOSE）走系统命令管线——
  与原生标题栏按钮/系统菜单同路径，`StateChanging` 事前事件可取消、
  系统动画与守卫一致；句柄未就绪回落程序化赋值。验证：同键判定/捕获
  释放/取消路径/拖动高亮/leave 复查 6 条（69 全绿）。

### 控件与模板

- `TitleBar : ContentControl`：中区为内容槽——`Content` 默认经样式绑定
  窗口 `Title`（显示标题文本），设为任意内容即自定义标题栏中区；
  模板固定件=图标+内容槽+三键（固定件顺序不开放，要动顺序走全量
  重写）。中区自定义两种姿势：纯内容直接设 `Content`（**交互控件
  须标 `HitTest="Client"`**——中区继承 Caption 拖拽标注，不标收不到
  点击）；保标题+附加控件（帮助/设置等，贴按钮组左缘）用隐式 Style
  只设 `ContentTemplate`——`Content` 保持默认 Title 绑定，模板里
  `{Binding}` 即标题文本，DataTemplate 每窗实例化一棵树（Style
  Setter 放字面控件有多窗口共享实例坑）。附加按钮用 `TitleBarButton`
  纯壳：客户区路由下 IsMouseOver/IsPressed 互补触发器接管交互呈现
  （限定 `HitTest=Client`；NC 按钮只走 `IsNonClientHovered`——NC 区域
  WPF 收不到鼠标移动），图标由使用方自备（库图标字体是裁剪子集，
  仅供库模板内部使用）。
- `TitleBarButton : Button` / `TitleBarToggleButton : ToggleButton`：
  纯壳，不带图标特性、默认模板 Content 留空，只承担标题栏背景/前景的
  交互呈现（悬停灰/按下深/关闭红/失活灰；关闭红只由 NC 状态驱动——
  Close 标注 × IsMouseOver/IsPressed 的客户区触发器已移除，客户区
  自绘 Close 按钮请用自定义 Style）。
  默认模板四键均为 `TitleBarButton`（最大化也是普通按钮：原生标题栏
  按钮无 Toggle 语义，UIA 上无 TogglePattern）；字形由模板触发器跟随
  WindowState 切换。`TitleBarToggleButton` 保留给使用方做自定义双态按钮。
  图标字形由使用方经 Content 提供（三键字形在 TitleBar 模板中局部定义）。
- ChromeWindow 默认模板（`Themes/Generic.xaml`）=TitleBar+ContentPresenter
  +resize 手柄（原生 ResizeGrip，右下角浮层，CanResizeWithGrip）。
  默认样式走 DefaultStyleKey→generic.xaml 查找链，**程序集须带
  `ThemeInfoAttribute`**（SDK 未自动生成，缺了找不到 generic.baml）。
- 色彩走 token 资源键，generic.xaml 存**一套**默认值（浅色假设）：
  `TitleBar.Background`（默认透明=透出窗口背景：原生无材质标题栏就是
  窗口背景的延伸——DefWindowProc 用窗口类背景刷画标题栏，实测 Win10
  与 Win11 两态同为窗口背景色、不随激活变化；曾按猜灰叠加「对齐
  原生底色」，实测原生就是纯白后回归透明）/`Foreground`/
  `InactiveForeground`（失活可辨性=前景变灰，原生同款）/
  `HoverBackground`/`PressedBackground`/
  `CloseHoverBackground`/`ClosePressedBackground`（关闭键通知色）。
  样式内经 **StaticResource** 解析期绑定——主题字典（generic.xaml）键
  不在运行时资源链上，`DynamicResource` 解析不到（实测曾致 hover/pressed
  /前景 token 全未生效、视觉反馈无变化），使用方运行时覆盖键无效；
  深色主题=隐式 Style 覆盖属性/触发器色，或整体换样式。与
  `DwmUseDarkMode` **完全解耦**——库不写窗口 Resources，Demo 也不做
  联动（避免误解）。`DwmCaptionColor`/`DwmTextColor` 是原生标题栏窗口
  专属，自绘标题栏不联动。
- 定制谱系四层（前两层=属性值优先级，后两层=模板机制，不设注入属性）：
  实例本地值（改单键颜色）> 使用方隐式 Style Setter（与 theme style
  **合并**而非替换，未设属性回落库默认，实测）> 库默认样式
  （StaticResource token）> **完全重定义**。重定义走两条路：① 窗口
  Resources 放 `TargetType=TitleBar` 的隐式 Style 重写 `Template`——
  Setter 与默认样式合并，Content 绑定/HitTest 标注/默认高度自动保留；
  模板内触发器（三键显隐/最大化双态/图标塌陷）随重写由使用方接管，
  失活压暗/变灰在 Style.Triggers 不受影响；模板放 ContentPresenter
  即中区。
  ② 重写 ChromeWindow 模板整换标题栏元素——库的查找全按 HitTest
  标注、命令按绑定，名字无关，自定义元素标注+命令即接通。不设
  TitleBarTemplate 类注入属性：与隐式 Style 等价，无增量。
  失活触发器的优先级边界：使用方在 TitleBar 上设 `Background`
  （实例本地值或隐式 Style Setter，均高于主题 Style 的 DataTrigger）
  会压住背景的失活 Setter——定制激活底色时需在自己的 Style 里成对
  写失活触发器。
- 默认视觉 30 高（对齐原生标题栏高度实测值：NC 顶 38 物理 @120DPI
  = 30.4 DIP；触摸 48 由使用方换 Style）；激活标题栏为半透明灰
  叠加（无材质白底≈#F3F3F3，与客户区分开；材质透出轻压暗），失活时
  背景再深一档（白底≈#ECECEC）、标题变灰、按钮前景转灰（图标不额外
  减淡）。间距：图标左距=TitleBar 默认
  `Padding` 8（图标塌掉时标题起点仍=Padding，经属性可调）、
  图标↔标题 8、三键贴右缘。
- ResizeMode/WindowStyle/WindowState/Icon 驱动按钮显隐（ToolWindow
  只留关闭键）与最大化↔还原字形切换；WindowStyle=None 隐藏整个标题栏。
- 窄窗（缩到系统最小宽度）的右优先让位见下节「窄窗让位（最小宽度）」。
- Demo：主窗=总控制台（WindowStyle/ResizeMode+DWM 全套），示例窗
  （SystemWindow/ChromeWindow）代码构造、全量 OneWay 绑定实时跟随——
  同一配置在原生/自绘两类窗口的对照。材质扩展时示例窗底转半透明
  （透约一半材质）透出 Mica/Acrylic。

### 窄窗让位（最小宽度）

`TitleBar` 默认模板的分配面板 `TitleBarPanel` 是**右优先**的：按钮逐个贴右
占自然宽度，放不下的按钮、图标、内容槽依次让位（移出可视区，由面板自裁——
WPF 元素不裁剪子内容、显式 Width 的元素也不服从零宽 slot，故让位只能「移出」
而不能「压零」）。触发条件是系统最小宽度小于标题栏自然宽度：

| 量 | 值 |
| --- | --- |
| 标题栏自然宽度 | 176 DIP（Padding 8 + 图标 16 + 间距 8 + 三键 3×48） |
| 系统最小跟踪宽度 `SM_CXMINTRACK` | 170 物理 @125% DPI = **136 DIP**（随 DPI 缩放，各档折算同为 136 DIP；窗口拖不到更窄——实测 SetWindowPos 压到 100 物理被系统拒绝） |
| 该宽度下的客户区 | 123.2 DIP（框架带占 12.8） |

136 DIP 窗口下的实测对照（自绘 vs 原生标题栏）：

| 元素 | 自绘（TitleBarPanel） | 原生（本机实测） |
| --- | --- | --- |
| 关闭键 | 完整贴右 | 完整贴右（60 物理 px） |
| 最大化键 | 完整 | 完整（59 物理 px） |
| 最小化键 | **整键让位**（不显示） | 压窄到 43 物理 px，字形仍居中可见 |
| 图标 | 让位（不显示） | 被按钮挤掉（残片可见） |
| 标题 | 0 宽（不显示） | 不显示 |

自绘侧做不到「压窄最左键」：按钮宽度是样式显式值（`TitleBarButton` 默认
`Width=48`，触摸场景使用方换 Style 拉宽），而显式 `Width`/`MinWidth` 都会让
元素不服从更窄的 arrange slot——实测给 19.2 DIP 的槽，按钮仍按 48 渲染并压
到右邻按钮上（Min x=8 w=48 与 Max x=27.2 w=48 重叠）。要压窄只能由面板改写
子元素宽度（属性侵入 + 原始值缓存），不值得；故放不下的按钮整键让位，
**关闭键恒完整**是这套机制的首要目标。业务上若要求三键在最窄宽度都可见，
只能抬窗口最小宽度（约 176 DIP）或收窄按钮常态宽度。

角色分类复用既有命中标注（`ChromeWindow.HitTest`）：`SystemMenu`=图标、
`Minimize`/`Maximize`/`Help`/`Close`=按钮、其余（继承 `Caption`）=内容槽——
模板不设第二套标注；使用方自定义模板时按同一套标注接入（自定义按钮标对应
命中码即可）。RTL 无需特殊处理：`FlowDirection` 的镜像变换在渲染层应用，
面板的逻辑坐标分配镜像后即「按钮贴视觉右缘」，两端对称。

验证：`TitleBarPanelTests` 2 条（最小宽度下关闭/最大化键完整、最大化紧贴关闭
键左侧、最小化键与图标让位到面板可视区外、标题槽 0 宽且内容元素仍在树里；
宽窗布局与改动前一致——图标左距 8、三键贴标题栏右缘、标题在图标右侧）。

### 图标字体（TitleBarIcons.ttf）

三键图标用字体字形实现：`Assets/Fonts/TitleBarIcons.ttf` 是
[Fluent System Icons](https://github.com/microsoft/fluentui-system-icons)
（MIT）的五字形子集——微软 Fluent 体系图标，与 Win11 系统图标同款
样式（观感贴原生标题栏），用开源字体子集工具按码点裁剪（约 2 KB），
作为 `Resource` 嵌入，经 pack URI 加载：

```xml
<FontFamily x:Key="TitleBar.IconFont">pack://application:,,,/WinFrame;component/Assets/Fonts/TitleBarIcons.ttf#FluentSystemIcons-Regular</FontFamily>
```

| 字形 | Fluent 字形名 | 码点 |
| --- | --- | --- |
| 帮助 | `ic_fluent_question_circle_28_regular` | U+F63F |
| 最小化 | `ic_fluent_line_horizontal_1_16_regular` | U+F02B7 |
| 最大化 | `ic_fluent_maximize_16_regular` | U+F533 |
| 还原 | `ic_fluent_square_multiple_16_regular` | U+EB95 |
| 关闭 | `ic_fluent_dismiss_20_regular` | U+F369 |

用法：按钮 `Content` 直接赋字形字符（XAML 用 `&#x...;` 字符引用），
`FontFamily`/`FontSize` 在 TitleBar 模板中局部定义（控件不感知图标）。
字体是按库需求裁剪的子集、仅供库模板内部使用，**不作为公共资源**——
使用方自定义标题栏内容的图标自备字体/方案。C# 源中字形字符一律写
`\U0000xxxx` 转义序列。

验证：TitleBarTests 23 条 + HitTestCodeTests 2 条（57 全绿）——
命中分发（标注继承/热区/顶边补偿带/resize 手柄）、三键命令（系统
命令管线、StateChanging 取消）、双击语义、hover/pressed 回写、
模板与字形渲染（加载/出像素/显隐/双态/内容槽默认绑定 Title/
色彩与深色解耦、token 视觉经 StaticResource 落地、隐式 Style 与
theme style 合并）；HitTestCode 码表=Win32 值锚定+完整无缺。

## Snap Layout

Win11 悬停最大化按钮弹出的 Snap Layout 浮窗，自绘标题栏窗口的完整
图景=触发+锚点+低版本兜底三层。触发（命中分发返回 HTMAXBUTTON）
在标题栏不高于原生标题栏高度时已自然可用；热区与锚点是高标题栏的
根治：

- **触发**：命中分发对最大化按钮标注返回 `HTMAXBUTTON` 即可触发
  悬停浮窗——Win10 上与原生按钮一致只出系统 ToolTip，无浮窗。
- **高标题栏热区问题**（消费侧实测）：仅触发时浮窗热区按**原生标题栏
  高度**推算（实测 30.4 DIP，见上文默认视觉）：自绘标题栏 64 高仅
  上半（约原生标题栏高度内）触发，下半不触发且被浮窗遮挡、易误触
  浮窗而非最大化/还原。根因推测=原生标题栏按钮与系统菜单耦合深
  （推断，未实测）。
- **锚点根治**：剥 WS_SYSMENU（恒剥，见系统菜单策略）去掉系统对
  原生按钮位置的推断，按钮坐标改经 **WM_GETTITLEBARINFOEX**
  （0x033F）汇报——填 TITLEBARINFOEX 的 rgrect 各槽（屏幕物理
  像素，DPI 经 PointToScreen 转换），浮窗按汇报坐标定位，热区覆盖
  整个自绘按钮。槽位索引按 MSDN（WinForms 对照实测吻合）：

  | 槽 | 元素 |
  | --- | --- |
  | rgrect[0] | 保留（不填） |
  | rgrect[1] | 保留（不填） |
  | rgrect[2] | 最小化按钮 |
  | rgrect[3] | **最大化按钮** |
  | rgrect[4] | 帮助按钮 |
  | rgrect[5] | 关闭按钮 |

  库按 HitTestCode 标注填槽（Minimize/Maximize/Close/Help，槽 0/1
  保留不填），标注元素缺失（模板折叠/无标注）填 STATE_SYSTEM_INVISIBLE；
  返回 TRUE（与 DefWindowProc 一致），cbSize 不足不写。
- **UIPI**：提权进程收不到 shell 发来的 WM_GETTITLEBARINFOEX，
  句柄就绪时 ChangeWindowMessageFilterEx 放行（Vista+）。
- **版本限制**：24H2 起 shell 才发 WM_GETTITLEBARINFOEX 查询
  （消费侧结论）；低版本 Win11 浮窗不锚定汇报坐标（错位/不触发），
  全局钩子按浮窗类名（XamlExplorerHostIslandWindow，未公开、实测有效）
  移窗到标题栏以下的兜底方案（可用但 hack）另立 Labs：
  WinFrame.Labs.SnapLayoutHack（2026-11-06 全链路实测通过）。

剥 WS_SYSMENU 的连带收益（消费侧实测）：① 自绘标题栏半透明背景
不再透出原生标题栏按钮，背景特效可用；② 大范围拖拽（HitTest=Caption
仅 XAML 标注）无右键弹系统菜单困扰。代价=原生系统菜单整体移除——
Alt+Space/标题栏右键/图标单击由增强菜单自建接管（见系统菜单策略）。

验证：SnapLayoutTests 5 条（63 全绿）——消息往返三键几何（横向顺序/
关闭贴缘/无系统菜单与帮助槽）、64 高标题栏最大化矩形覆盖全高（DPI
换算）、折叠按钮 INVISIBLE（NoResize/CanMinimize）、WS_SYSMENU
剥除、放行调用成功；浮窗真实弹出与 24H2 锚定为人工验证
（自动测试不可及），效果待回填。
