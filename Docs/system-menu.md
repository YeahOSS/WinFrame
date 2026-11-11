# 系统菜单增强

窗口系统菜单的自定义接管：`SystemMenu`（聚合配置类）挂在
`WindowBase.SystemMenu` 上，**设置即接管、置 null 即还原**——纯 XAML 即可
定义完整菜单：

```xml
<wf:SystemWindow>
    <wf:SystemWindow.SystemMenu>
        <wf:SystemMenu>                       <!-- Items=完整菜单模型 -->
            <wf:SystemMenuItem Header="置顶(&amp;T)" Command="{Binding ToggleTopmostCommand}" />
            <Separator />
            <wf:SystemMenuItem Header="应用主题(&amp;H)">
                <wf:SystemMenuItem Header="浅色" IsRadioCheck="True" IsChecked="True" />
            </wf:SystemMenuItem>
        </wf:SystemMenu>
    </wf:SystemWindow.SystemMenu>
</wf:SystemWindow>
```

| 成员 | 类型 | 默认 | 语义 |
| --- | --- | --- | --- |
| `Items` | `ObservableCollection<object>` | 空 | 完整菜单模型：挂载时自动补齐原生七项（`IncludeNativeItems=true`）在声明项之前 |
| `DefaultCommand` | `SystemMenuCommand` | `Close` | 菜单默认项（加粗+图标双击执行），原生同款 |
| `IncludeNativeItems` | `bool` | `true` | Items 是否含原生项；false=零预填，原生项凭 `SystemCommand` 声明 |

呈现方式（原生 HMENU / WPF ContextMenu）是**窗口级独立开关**
（`UseWpfSystemMenu`/`SystemMenuStyle`，见[呈现切换](system-menu-presentation.md)），
与本聚合正交——只主题化不定制项也接管（弹纯默认项样式化菜单）。

**项模型启用信号=`SystemMenu != null`**：null（默认）=菜单模型零接触
（SystemWindow 原生行为逐字节不变；ChromeWindow 弹纯默认项菜单）；
赋值即接管（挂载补齐+句柄改造），置回 null=Revert 原生模板。单实例单窗口
（重复挂载抛异常），每窗口各自构造。

**总阀=`IsSystemMenuEnabled`**（DP，默认 true）：false=禁止一切系统菜单
弹出——接管入口不弹，SystemWindow 的原生入口（Alt+Space/图标单击/标题栏
右键）同样吞掉，任务栏路径（WM_GETSYSMENU）吞掉防 shell 自取句柄弹；
已挂载的句柄改造 Revert 回原生模板，回开重建。
图标区命中降级 Caption（保持可拖；双击图标=关窗不属「弹出」，保持原生放行），
翻转即时生效。与项模型信号正交：`SystemMenu` 决定「弹什么/管不管」，
总阀决定「让不让弹」。

## 弹出引擎分派（弹出归系统 / 交互归库）

弹出怎么弹分两态，判据 `CanDelegatePopupToDefWindowProc`（internal）：

| 弹出引擎 | 判据 | 弹出 | 下划线 cues | 定位 |
| --- | --- | --- | --- | --- |
| 放行系统 | HMENU 呈现 + 非全屏 + 句柄纯 Items（SystemWindow 常态） | 落 `DefWindowProc` 弹**句柄**（增强内容+原生模板），命令回传 `WM_SYSCOMMAND` 管线 | 原生同款：跟 Alt/F10 激活态（粘滞=系统常态） | 归系统（图标下方等原生位） |
| 拦截自建 | 任一不满足：WPF 呈现 / ChromeWindow / 全屏 / 句柄含按钮锚点 | 自建弹出（`TrackPopupMenu`/`ContextMenu`） | HMENU 跟 Win32 激活态；WPF ContextMenu 跟 WPF Alt 态（见「助记与下划线」） | 图标/键盘入口=标题栏锚点；右键=光标处；全屏=所在屏左上角 |

**句柄含锚点=拦截**（保「弹出菜单无锚点」契约）：`IncludeNativeItems=
false` 纯扩展项时句柄补按钮锚点四槽，弹出内容不纯→保留自建；Items
有可见声明的槽不补（锚点四槽全声明=不补=纯=放行）。

```mermaid
flowchart LR
    subgraph 触发入口
        A[图标单击 SC_MOUSEMENU] --> X[HandleSysCommandMenuPopup<br/>双入口统一分派]
        B[Alt+Space SC_KEYMENU] --> X
        C[标题栏右键/带内右键] --> X
    end
    X --> D{CanDelegatePopupToDefWindowProc}
    D -->|放行| E[DefWindowProc 弹句柄<br/>定位/cues/命令回传全原生]
    D -->|拦截| F[ShowSystemMenuAtAnchor<br/>锚点修正/全屏所在屏左上角]
    F --> G[TrackPopupMenu / ContextMenu]
```

## 双路径分派（外部取菜单）

「外部取菜单」按窗口类型分派（`SelfHostedSystemMenuPopup`，派生自
`HasNativeTitleBar`——无原生标题栏的类型恒自建：WS_SYSMENU 恒剥 +
命中归自绘标注，DefWindowProc 无原生弹出路径可用；样式事实做单一
事实源，新窗口类型只覆写一处）：

| 路径 | 适用 | 弹出 | 外部取菜单 |
| --- | --- | --- | --- |
| 自动路径 | SystemWindow（原生 chrome） | 弹出引擎分派（常=放行系统）；未接管落 `DefWindowProc`（原生模板） | `GetSystemMenu` 即增强菜单（句柄改造），任务栏缩略图可用 |
| 自建路径 | ChromeWindow（`SelfHostedSystemMenuPopup=true`） | 恒拦截自建（未配置也弹纯默认项菜单） | 恒剥 `WS_SYSMENU`，壳层取不到（见下） |

## 任务栏菜单（WM_GETSYSMENU = 0x0313）

任务栏缩略图右键、Shift+右键任务栏按钮时，shell 向窗口发未文档化消息
`0x0313`：wParam 恒 0、**lParam=屏幕坐标**。语义是**命令不是查询**——
「应用在该坐标自行弹出系统菜单」（MFC 的默认处理即此；`DefWindowProc`
与 WPF 均不处理，收到即无菜单是 WPF 窗口的既有缺口）。接管即顺带补齐，
两型同享（ChromeWindow 无需 `WS_SYSMENU`）：

| 状态 | 行为 |
| --- | --- |
| 接管（挂载/呈现开关/自建路径） | 在 lParam 坐标处自弹（呈现分派：WPF ContextMenu / HMENU） |
| 总阀关 | 吞掉（应答已处理）——透传会让 shell 见无应答自取句柄弹原生菜单，总阀被绕过 |
| 未接管 | 透传——shell 取句柄弹原生菜单，逐字节原生行为 |

- **与 `GetSystemMenu` 通道正交**：后者是 user32 直读窗口数据（由
  `WS_SYSMENU` 决定），消息拦截不改变它——ChromeWindow 恒 NULL、
  SystemWindow 恒可达，与任务栏弹出能力无关。窗口内弹出（user32 内部
  直取句柄）不经该消息。
- 常规任务栏右键（Win7+ Jump List）由 shell 自建，**不发此消息**；
  仅 Shift+右键/缩略图路径走应用自弹协议。
- 任务栏弹出选中即分发（`TPM_RETURNCMD` / WPF 直挂），不经回传；
  图标双击判定/吞击闩不涉及（光标不在图标区）。

## 句柄改造（壳层取菜单 + 按钮交互锚点）

`GetSystemMenu` 返回的系统菜单句柄原地重建，两个消费者：

1. **壳层取菜单**（任务栏缩略图/右键）：句柄=增强菜单（Items 内容+
   按钮锚点），选中回传 `WM_SYSCOMMAND` 全归系统；
2. **标题栏按钮交互**：user32 按钮点击使能查询该句柄的 `SC_*` 槽位
   （缺槽=按钮失灵）——重建恒补**按钮锚点四槽**
   （还原/最小化/最大化/关闭，移动/大小无按钮不补；Items 有可见声明
   的槽不补），使能态同弹出灰显矩阵。

锚点纯度联动弹出引擎（见上节判据表）：默认 `IncludeNativeItems=true`
七项齐=纯=放行 DefWindowProc 弹句柄。

由此菜单内容与按钮显隐**解耦**：`IncludeNativeItems`/`Visibility`/
删除只影响菜单（弹出与图标双击在场闸），按钮显隐归 `ShowXxxButton`，
句柄改造不连坐按钮。

| API | 行为 |
| --- | --- |
| `GetSystemMenu(hwnd, false)` | HMENU 清空重建=Items 内容+按钮锚点（`DeleteMenu` 循环 + `FillSystemMenu`；`DeleteMenu` 连子菜单句柄一并销毁，免逐次弹出的句柄累积） |
| `GetSystemMenu(hwnd, true)` | Revert：恢复原生模板（`SystemMenu` 置 null 时调用，行为与挂载前一致） |
| `WM_INITMENUPOPUP`（wParam=被弹菜单句柄） | **弹出前重建的实际入口**：wParam=本窗口系统菜单句柄即重建，灰显/勾选/锚点随状态刷新；子菜单弹出的 wParam 是子菜单句柄（重建时新建，恒新鲜）不过闸 |
| `WM_INITMENU`（wParam=系统菜单句柄） | 同款重建，但该消息只随**菜单栏激活**送达——无菜单栏窗口（WPF 窗口）恒不触发，留作有菜单栏窗口的兜底 |

> 无菜单栏窗口的弹出（标题栏右键/Alt+Space/图标单击/任务栏缩略图）全走
> `TrackPopupMenu` 家族，系统发的是 `WM_INITMENUPOPUP` 而非 `WM_INITMENU`
> ——放行 `DefWindowProc` 弹句柄的刷新归此。缺它即句柄停留挂载快照：
> 勾选/默认项加粗等**库写入的项属性**不随状态变化（灰显仍会跟随，
> 因为使能位由 user32 在绘制时自行校正）。

> 弹出菜单（`BuildSystemMenu` 自建句柄）恒为纯 Items 语义（不含锚点）
> ——锚点只进句柄，不进任何弹出入口的菜单内容。

**ChromeWindow 恒剥 `WS_SYSMENU`**（Snap 浮窗热区与半透明修复优先，见
chrome-window.md）：补回该位会致 Snap 浮窗热区与半透明透出原生按钮回归
（样式位一旦存在系统即重推原生按钮位置/绘制），故恒剥不补——
`GetSystemMenu` 对 ChromeWindow 恒返回 NULL。弹出
全走自建路径（`BuildSystemMenu` 自建句柄，不依赖该样式位）。

## 弹出入口

| 触发 | 消息路径 | 分派 | 弹出位置 |
| --- | --- | --- | --- |
| 图标单击 | `WM_SYSCOMMAND`（SC_MOUSEMENU） | 弹出引擎分派；未接管放行 | 放行=原生（图标下方）；拦截=标题栏锚点 |
| Alt+Space | `WM_SYSCOMMAND`（SC_KEYMENU，lParam=' '） | 弹出引擎分派 | 同上 |
| Alt 单独松开 | `WM_SYSCOMMAND`（SC_KEYMENU，lParam=0） | HMENU 呈现=放行置态+进菜单循环（cues 载体）；WPF 呈现=吞掉（防菜单循环劫持图标单击） | — |
| 标题栏右键 | `WM_NCRBUTTONUP`（HTCAPTION/HTSYSMENU） | 弹出引擎分派；未接管放行 | 放行=原生光标处；拦截=光标处 |
| 右键（NC 后置翻译） | `WM_CONTEXTMENU`（坐标） | 同上 | 标题栏带内→光标处 |
| 任务栏缩略图右键 / Shift+右键任务栏按钮 | `WM_GETSYSMENU`（0x0313，未文档化，lParam=坐标） | 接管=坐标处自弹（呈现分派）；总阀关吞掉；未接管透传 | lParam 坐标 |
| Alt+字母（scan code） | `WM_SYSCOMMAND`（SC_KEYMENU） | 放行原生（不弹窗口菜单） | — |

菜单键 / Shift+F10（`WM_CONTEXTMENU`，lParam=(-1,-1)）**不作系统菜单
入口**：该消息是客户区上下文菜单语义（消费者 `ContextMenu` 的常规来源），
一律放行不拦。

- **SC_MOUSEMENU 接管才分派**：图标单击的默认翻译是 `WM_SYSCOMMAND
  wParam=SC_MOUSEMENU|hit码`（如 0xF093），真实输入下由 DefWindowProc
  处理 `HTSYSMENU` 按下时自发（带坐标）——接管态进弹出
  引擎分派（放行=落回 DefWindowProc 默认弹出，原生位置=图标下方，
  弹出内容=增强句柄；拦截=自建弹出）；未接管态一律放行，逐字节原生。
- **SC_KEYMENU 分派**（lParam 语义：`' '`=Alt+Space、0=Alt 松开、坐标=
  鼠标唤起、scan code=Alt+字母）：Alt+Space 进弹出引擎分派（键盘唯一
  入口）；lParam=0=置「菜单键盘激活态」**并进系统菜单菜单循环**（cues
  粘滞载体；循环内单击图标由 USER32 直弹句柄，不走常规分派点）——
  HMENU 呈现（放行/TrackPopupMenu 自建）cues 查此态，放行置态；
  WPF 呈现 cues 归 AccessText（WPF Alt 态）不查此态，吞掉不进循环，
  图标单击走正常弹出引擎分派；鼠标坐标形态（防御性判据）进弹出引擎
  分派；scan code 放行不弹窗口菜单。
- **拦截态的定位接管**（锚点修正/全屏左上角）只在自建弹出生效；放行
  态定位归系统（默认处理弹句柄，原生同款）。
- **全屏可弹**（不拦，与 chrome 收起解耦）且**全屏补位**：全屏=拦截
  判据之一（DefWindowProc 的弹出定位落标题栏高度、灰显随窗口态（移动/
  最大化亮），不符全屏惯例），未接管也拦截自建弹出（纯默认项菜单）
  ——补位统一定位所在屏左上角+锁几何灰显。客户区右键与菜单键不抢
  （照旧留给消费者 ContextMenu）；SystemWindow 未配置（`SystemMenu=
  null`）非全屏入口逐字节保持原生行为。

### 助记与下划线

助记功能两路径恒保留：HMENU 路径文本恒留 `&`（助记键系统原生匹配，
弹出后按字母键执行）；WPF 呈现恒转 `_`（WPF 访问键语法——剥了字母
键导航就用不了，见[呈现切换](system-menu-presentation.md)）。

下划线显隐**不归库**：除 `&`→`_` 语义转换外不做任何特殊处理。
HMENU 菜单（DefWindowProc 弹句柄 / 自建 TrackPopupMenu）按「菜单
键盘激活态」渲染 cues——Alt/F10 置位（SC_KEYMENU(0) 默认处理，
[消息管线](window-base-pipeline.md)），粘滞=系统常态；WPF
`AccessText` 跟 WPF 自家 Alt 态（不查 Win32 置态——WPF 呈现吞
SC_KEYMENU(0) 不进菜单循环即源于此，两态 cues 载体独立）。

### 自建弹出锚点（拦截态专用；放行态定位归系统）

`ShowSystemMenuAtAnchor`：标题栏矩形（`TryGetTitleBarScreenRect`，两型
各自实现）左下，x 取 `max(标题栏左缘, 客户区左缘)`——`GetWindowRect`
含不可见 resize 边距，直接用会向左溢出可视区；全屏→所在显示器左上角。

| 窗口类型 | 锚点实现 | 菜单纵坐标 |
| --- | --- | --- |
| SystemWindow | 原生标题栏带（窗口顶→客户区顶） | 原生标题栏底部 |
| ChromeWindow | 自绘 TitleBar 元素屏幕矩形 | 自绘标题栏底部（高度可变） |

## 图标交互

单击弹菜单、双击执行默认项共用弹出（原生观感：双击先弹菜单、一闪即关）：

```
NCLBUTTONDOWN(HTSYSMENU)
  ├ 拦截态（WPF 呈现/ChromeWindow/全屏/含锚点）：吞击命中→吞掉整击
  │    └ 未吞 → SetCapture 吞入状态机
  │         ├ 释放在标题栏带内 → 立即弹菜单（无延迟，呈现分派）
  │         └ 拖动超 SM_CXDRAG → 转 HTCAPTION 系统拖拽（还原/吸附照常）
  └ 放行态：双击判定（阈值内第二击=执行默认项）→ 记时间戳放行
       → DefWindowProc 弹句柄（弹出归系统）

收起侧（收起于图标点击=左键键态+光标 HTSYSMENU）
  ├ 自建：TrackPopupMenu 返回 0 / WPF Closed
  │    ├ 打吞击闩（重发点击只收起不重弹，对齐原生）
  │    └ 距弹出时刻 ≤ GetDoubleClickTime → ExecuteDefaultMenuItem
  └ 放行：WM_EXITMENULOOP（菜单循环退出）
       ├ 打吞击闩（同款）
       └ 距第一击 ≤ GetDoubleClickTime → ExecuteDefaultMenuItem
```

- **再单击=只收起**（各收起侧共用，对齐原生）：菜单开着再单击图标
  （双击窗内外同款），收起菜单后重发到窗口的点击被吞击闩吞掉——
  不会收起又重弹。吞击双闩盖两段派发时序（弹出期间穿透点击=弹出闸；
  收起重发=时间闩，打点随收起于图标点击，界=`GetDoubleClickTime`），
  一击即消费，随后正常再击照常弹出；吞击不参与双击判定（默认项执行
  归收起侧）。自动路径的图标捕获/拖拽交互不动（时间戳双击判定照旧）。
- **按下即弹 vs 弹起才弹**：原生按下图标即弹菜单；拦截态释放才弹——
  换图标按住拖拽=移动窗口的支持（拖拽释放不弹菜单），保留该增强。
  放行态归系统（按下即弹，原生同款）。

- **默认项执行**：`SystemMenuItem.IsDefault` 扩展项优先（递归子菜单），
  否则 `SystemMenu.DefaultCommand`（默认=`Close`，可改）。默认命令在菜单
  中可见在场才执行（删/隐藏时图标双击无动作，对齐原生「默认项由菜单
  查询」语义）。灰显/命令闸照常。执行后双击判定状态一并消费（防重入）。
- `WM_NCLBUTTONDBLCLK` 兜底（窗口类带 CS_DBLCLKS 时），同语义。
- 放行态 NCLBUTTONDOWN 附带时间戳双击判定（直发/回放消息兜底）。
- **为什么不用 WPF 双击事件**（MouseLeftButtonDown×2）：① 自动路径图标
  在 NC 区，命中不走 WPF 路由事件；② 两路径的第二击都被模态菜单循环
  吞掉（第一击弹出 `TrackPopupMenu` 后进入菜单模态，第二击=收起菜单，
  到不了元素）——三信号判定是该交互形态下的唯一可行解。

## 菜单结构与命令 ID

```
还原(&R)          ← SC_RESTORE   HBMMENU_POPUP_RESTORE
移动(&M)          ← SC_MOVE
大小(&S)          ← SC_SIZE
最小化(&N)        ← SC_MINIMIZE  HBMMENU_POPUP_MINIMIZE
最大化(&X)        ← SC_MAXIMIZE  HBMMENU_POPUP_MAXIMIZE
────────────      ← 补齐分隔线（可删）
关闭(&C)  Alt+F4  ← SC_CLOSE     HBMMENU_POPUP_CLOSE（DefaultCommand 默认=Close=加粗）
────────────      ← 默认区→扩展区交界自动补（仅一次；紧邻显式分隔线不重复）
…扩展项…         ← 0x8000 + n×16
```

| ID 段 | 归属 | 说明 |
| --- | --- | --- |
| `SC_*`（0xF000+） | 原生项 | 回 `WM_SYSCOMMAND` 管线（StateChanging 可取消、能力闸语义不变） |
| `[0x8000, 0xF000)` 对齐 16 | 扩展项 | `SC_SIZE=0xF000` 上界——SC_* 全 16 对齐会被步长校验误领，必须夹住 |
| 16 步长 | — | `WM_SYSCOMMAND` 低 4 位系统占用，掩码后仍须对齐 |

壳层弹出（任务栏等取句柄弹出）与放行弹出（DefWindowProc 弹句柄）
点选扩展项都经 `WM_SYSCOMMAND` 回窗，同一分发器认领；自建弹出
（`TPM_RETURNCMD`）选中即分发，不经回传。

## 原生项（挂载补齐 / 声明式）

挂载（`SystemMenu` 赋值）时补齐缺失的原生槽位，按原生序穿插插入——
已声明的同命令槽（`SystemCommand` 匹配）锚定后续插入位不重复；补齐项
与声明项在 `Items` 里无差别，直接改即定制：

| 定制 | 写法 | 语义 |
| --- | --- | --- |
| 改文案 | `Header = "退出(&X)"` | null=系统本地化文案（两呈现路径同）；赋值即覆盖 |
| 改图标 | `Icon = <任意 object>` | null=系统位图（HMENU）/图标字体字形（WPF）；仅 WPF 呈现生效（HMENU 恒系统位图不透传，自绘位图 DPI 糟糕） |
| 隐藏 | `Visibility = Collapsed/Hidden` | 该命令槽从菜单消失（两路径同步；按钮不连坐，见句柄改造） |
| 灰显 | `IsEnabled = false` | 与状态/能力闸**合取**（用户闸再收紧） |
| 删除 | `Items.Remove(item)` | 同隐藏（要回来=重新声明同 `SystemCommand` 项或置 null 重挂） |
| 声明原生项 | `<wf:SystemMenuItem SystemCommand="Close" Header="退出(&X)" />` | 原生项判定=`SystemCommand != None`，不限库补齐实例——插在 Items 任意位置，补齐按它锚定 |
| 整体还原 | `SystemMenu = null` | Revert 原生模板+接管信号清除；对象保留可重挂（Items 不动，重挂不重复补齐） |

- **`IncludeNativeItems=false`**：零预填——菜单内容完全由 `Items` 声明
  （纯自定义菜单或挑原生项声明）。运行时切换：true→补缺失槽位；
  false→摘库补齐的项（**用户声明的 `SystemCommand` 项不动**）。往返幂等。
  按钮锚点只进句柄不进菜单（弹出菜单无原生项，标题栏按钮照常可点）。
- **原生项判定**：`SystemCommand` 非 `None`（值=Win32 `SC_*`）——库补齐
  的项与用户构造的项同一标准。
- **加粗**：`SetMenuDefaultItem` 随 `SystemMenu.DefaultCommand` 走；扩展项
  置默认用 `IsDefault=true`（覆盖默认区，双击同款优先级）。
- **图标**：HMENU 呈现=`HBMMENU_POPUP_*` 系统位图（user32 按 DPI 渲染，
  与原生系统菜单像素同款；移动/大小无图标同原生；`Icon` 不透传）；
  WPF 呈现=图标字体字形（见呈现文档），`Icon` 赋值即覆盖。图标只覆盖
  原生命令项（系统能力镜像）；扩展项图标归使用方。
- **状态矩阵**（弹出时计算=天然新鲜，每次弹出重建）：灰显=窗口状态不适用
  **或** 能力闸不满足（与三键按钮显隐、`WM_SYSCOMMAND` 命令闸同一套语义，
  不出现「菜单点不动但快捷键能执行」的分裂）。规则取自原生系统菜单
  （最小化态「最大化」亮=可从最小化直接最大化）；全屏锁几何（Chromium
  同款）：移动/大小/最大化灰、还原仅最小化恢复态亮（命令闸拦同款集合，
  `SC_RESTORE` 放行=最小化回全屏路径），最小化/关闭不受限。

## 扩展项（Items 声明）

`SystemCommand=None` 的 `SystemMenuItem` / WPF 原类 `MenuItem` /
`Separator` 都可作扩展项，追加在原生项之后；默认区→扩展区交界自动补
分隔线（只补一次，紧邻显式分隔线不重复）。

**模型原则：无特殊属性直接用 WPF 原类**——`SystemMenuItem` 继承
`System.Windows.Controls.MenuItem`，只补默认项绑定与 HMENU 渲染特有项；
分隔线用原类 `Separator`。属性全部原生语义：

| 模型 | 语义 |
| --- | --- |
| `SystemMenuItem`（: MenuItem） | 无子元素=命令项（`Command`+`CommandParameter`）；`Items` 带子元素=子菜单（`MF_POPUP`） |
| `SystemCommand`（特有） | 非 `None`=默认项（接管对应 `SC_*`，见上表） |
| `Separator`（WPF 原类） | 分隔线（`MF_SEPARATOR`） |
| `Header` | 文本（`&` 助记、`\t` 快捷键写法同原生） |
| `IsDefault`（特有） | 默认项（加粗；图标双击执行），递归子菜单可标 |
| `IsRadioCheck`（特有） | HMENU 路径=系统圆点替代对勾（`MFT_RADIOCHECK`）；WPF 呈现无系统单选，观感归使用方 |
| `IsChecked` | 勾选（`MF_CHECKED`） |
| `Visibility` | 显隐（Collapsed/Hidden 不入菜单，不挤占命令 ID） |
| `IsEnabled` | 灰显（默认项=与状态/能力闸合取；扩展项与 `Command.CanExecute` 合取） |

## 命令管线

默认项点击=`SendMessage(WM_SYSCOMMAND, SC_*)`——与标题栏按钮/原生菜单
同管线：`StateChanging` 事前事件可取消、三键能力闸/全屏闸语义不变。
扩展项点击=`Command.Execute(CommandParameter)`（CanExecute 再查一次）。

## 实现要点

- **挂载回连**：窗口在 `SystemMenu` DP 变更回调里 Attach/Detach——记
  宿主（单挂载校验）+订阅配置变更（属性/集合变更→重建句柄菜单；弹出前
  `WM_INITMENUPOPUP` 另有兜底，项属性变化无需即时信号）。补齐在订阅前
  （构造期插入不触发刷新，末尾统一 Apply）。
- **文案读取双保险**：user32 系统菜单模板全窗口同款本地化文案（含 `&`
  助记与 `\t` 快捷键），进程级缓存，读取失败回落英文写法（免维护
  国际化）。两个必读时点——① ChromeWindow 剥 `WS_SYSMENU` **前**抢读
  （`OnHandleReady`；剥位后 `GetSystemMenu` 返回 NULL，实测）；② 句柄
  改造**清空前**抢读：重建中读到的是库刚写入的文本（miss 项=英文回落），
  会被固化进进程级缓存。改造后的菜单标记
  「读取源脏」不再作文案来源，Revert 还原模板后复位。
- **空菜单不弹**：清空定制（`IncludeNativeItems=false` 且无声明项）的
  窗口弹空菜单只会闪现+连带双击判定误触默认项——`TrackPopupMenu` 前
  `GetMenuItemCount==0` 直接返回。
- **菜单深色**：自建 HMENU 走 uxtheme 绘制，随 `DwmUseDarkMode` 的菜单
  深浅配方（`FlushMenuThemes` 路径）。
- **弹前置前台**：`SetForegroundWindow`（MSDN 经典坑，否则点击外部不收起）。
- **双击判定防误判**：ESC 收起 vs 点击收起靠左键键态区分（见图标交互），
  与「弹出→收起」时间窗、光标 hit 三信号合取。
- **放行收起侧**（`WM_EXITMENULOOP`）：菜单循环退出=DefWindowProc
  弹出收起，收起于图标点击在此打吞击闩+双击阈值判定（距第一击
  时间戳）；自建弹出的同消息在 `TrackPopupMenu` 模态内发出（弹出闸
  置位），收起侧归其返回逻辑不重复。
- **菜单项属性**（`MENUITEMINFO`）在 `Interop/NativeTypes.cs`（struct 集中
  惯例），P/Invoke 声明在 `Interop/NativeMethods.cs`。

## 踩坑记录

| 坑 | 症状 | 修法 |
| --- | --- | --- |
| `WM_INITMENU` 误值 0x0110 | 真值 0x0116，误值下 handler 从未命中、弹出灰显不刷新 | 常量改真值 |
| 刷新入口只挂 `WM_INITMENU` | 该消息限**菜单栏激活**，WPF 窗口无菜单栏 → 弹出前的重建从未发生：句柄停留挂载快照，菜单项**勾选**（主题单选/置顶对勾）切主题/置顶后不跟随。灰显不见异常是 user32 绘制时自校正使能位造成的假象 | 增挂 `WM_INITMENUPOPUP`（`TrackPopupMenu` 家族的实际通知，wParam=被弹菜单句柄）；重建循环 `RemoveMenu` 改 `DeleteMenu`（重建成为每次弹出的常态，子菜单句柄必须随项销毁） |
| 「Alt 松开默认弹菜单」误读 | 探针 `ENTERMENULOOP→…→EXITMENULOOP` 置态流被读作弹出，据此吞 SC_KEYMENU(0)——置态丢，拦截自建场景 Alt 松开后单击弹出无下划线 | 放行置态（HMENU 场景；WPF 呈现后改吞，见下行） |
| `SC_KEYMENU(0)` 进菜单循环 | Alt 松开后单击图标弹 Win32 菜单：默认处理不只置态、还进系统菜单菜单循环，循环内单击图标 USER32 直弹句柄（不走常规分派点，吞按下/改 SC_* 判定均拦不到） | WPF 呈现吞 SC_KEYMENU(0) 不进循环（cues 归 AccessText 无损）；HMENU 呈现保持置态（cues 载体） |
| WH_MOUSE 钩子委托被 GC | `CallbackOnCollectedDelegate`：切换弹出覆盖钩子句柄，旧委托被 GC 后原生仍回调 | 切换弹出/窗口关闭兜底摘钩子，Unhook 成功才放委托 |
| 句柄缺按钮锚点槽 | 标题栏三键失灵（使能查询缺槽） | 重建恒补四槽 |
| 句柄改造中抢读文案 | 文案缓存英文固化（除关闭外全英文） | 清空前抢读+读取源脏标记 |
| 双击判定哨兵回绕 | 窗口近屏幕原点时单击图标误执行默认项（`int.MinValue` 回绕恒命中） | 哨兵前置判定 |

## 验证

测试（SystemMenuTests）：挂载模型（补齐七槽在扩展项前/声明槽锚定不
重复/IncludeNativeItems 切换往返幂等/摘挂往返 Items 稳定/单实例单窗口/
未配置保持原生/挂载即启用 null 即停）、状态矩阵（三态×六命令）、能力闸
灰显、最大化锁死连带、剥前预读文案一致性、改造后文案不回退英文（回归
锁）、扩展项模型（勾选/单选/显隐/灰显/默认项，Hidden 与 Collapsed
同效）、句柄改造与置 null 还原、按钮锚点（纯自定义菜单句柄可查询/
隐藏删除不连坐按钮/声明槽不重复补/锚点使能随能力闸）、ChromeWindow
恒剥、WM_INITMENU/WM_INITMENUPOPUP 弹出前重建（含 wParam 非本窗口系统
菜单句柄不重建的负向锁）、DBLCLK 默认项、默认命令在场闸、
图标命中（ChromeWindow 恒 SystemMenu）、弹出路径分派契约（两型
SelfHosted 标记）、弹出引擎分派矩阵（放行/拦截判据：WPF 呈现/
全屏/ChromeWindow/含锚点拦截，默认挂载放行）、锚点纯度（纯扩展项
含锚点拦截、锚点四槽声明齐放行）、吞击闩（打点置位/一击消费复位）、
SC_KEYMENU(0) HMENU 放行置态（判据直查）、
任务栏 WM_GETSYSMENU（接管坐标处自弹/总阀关吞/未接管透传判据——
未接管只查判据不发消息，前台窗口下真发消息会阻塞在弹出菜单的模态循环）、
XAML/BAML 聚合语法。
WPF 呈现（SystemMenuWpfPresentationTests）：呈现缺省（开关 false/
Style=null）、显式 Style 挂载、启用信号（开关/Style 单独开即接管弹纯
默认项七槽、ChromeWindow 恒显）、默认项七槽（灰显/图标槽/无图标分布/
加粗）、默认项定制镜像（Header/Icon 覆盖/手势恒系统文案/用户闸合取/
Visibility 槽位顺移）、扩展项镜像（勾选槽/递归加粗/Visibility 过滤/
交界自动分隔线）、文案拆解边界（`&`/`&&`/`\t`/空串 × 键盘/鼠标两态、
树级两态）、SC_KEYMENU(0) 吞掉（防菜单循环劫持图标单击）。
三档 TFM 编译即验证 net30 API 面。

Demo 验证点：

1. 主窗勾「增强系统菜单」→ 挂载 XAML 声明的 SystemMenu（含扩展项）：
   右键标题栏/图标单击/Alt+Space 弹增强菜单（默认项加粗+系统图标），
   弹出定位=原生位（图标下方），Alt/F10 激活后的下划线 cues 粘滞
   与原生一致（放行 DefWindowProc 弹句柄）；取消勾选=置 null 回原生
   菜单照旧。
2. 勾「WPF 样式化菜单」（窗口级开关，与增强菜单正交）→ 弹 ContextMenu
   （App 隐式样式主题化）：仅勾本开关=纯默认项样式化菜单，与「增强
   系统菜单」叠加=扩展项也入树。
3. 「定制默认项」→ 隐藏「移动」+「关闭」改文案/图标，取消=还原改动
   （回库托管）。
4. 图标双击=执行默认项（默认关闭；置顶切换设 IsDefault 后双击=置顶）；
   按住图标拖动=移动窗口；弹出后 ESC 收起不触发默认项。
5. 全屏（F11）→ Alt+Space/图标单击，菜单弹所在屏左上角（拖到副屏
   验证不落主屏 (0,0)）、移动/最大化灰显；取消增强同款（全屏补位
   自建弹出）。
6. 最大化/最小化/取消三键勾选 → 灰显随状态与能力闸变化。
7. 扩展项：勾选「窗口置顶切换」对勾随状态（界面「窗口置顶」复选三方
   联动——窗口/菜单项对勾/界面复选恒一致）；主题子菜单（浅色/深色/跟随
   系统）圆点互斥、与界面 Radio 三态双向联动；「隐藏/灰显主题子菜单」
   勾选生效。**切换主题/置顶后再次弹出**（右键标题栏或 Alt+Space）→
   对勾/圆点已跟随当前状态（弹出前重建；HMENU 呈现靠
   `WM_INITMENUPOPUP`，勿只看首次弹出）。
8. ChromeWindow 示例窗（未配置）→ 图标单击/Alt+Space/标题栏右键弹
   纯默认项菜单（恒自建路径，与原生窗口观感对齐）。
9. 取消「系统菜单总阀」→ 一切入口禁弹（Alt+Space/图标单击/标题栏右键
   皆无响应；图标区仍可拖动、双击仍关窗）；回勾=即时恢复（已挂载
   的句柄改造重建）。示例窗经绑定同步主窗总阀。
10. Alt 单独按下松开 → **不弹**菜单；随后单击图标：勾增强（HMENU
    呈现）弹增强菜单带下划线（粘滞，对齐原生）；勾 WPF 样式弹
    ContextMenu（不进菜单循环，呈现不被绕过）。
11. 菜单开着再单击图标（超过双击时间同款）= 只收起不重弹——放行
    弹出（勾增强默认）、自建 HMENU 与 WPF 样式化菜单三收起侧一致。
12. 任务栏缩略图右键（或 Shift+右键任务栏按钮）→ 弹增强菜单（接管
    态；勾 WPF 主题=ContextMenu）；全不勾=原生菜单（shell 取句柄）；
    关总阀=无菜单（吞掉防 shell 回落）。
