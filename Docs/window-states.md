# 窗口状态只读 DP

基座消息管线维护的只读状态，供模板/消费者绑定。外部只读，写入只来自消息。

| DP | 类型 | 驱动来源 | 用途 |
| --- | --- | --- | --- |
| `SizeMoveState` | `None`/`Moving`/`Resizing` | `WM_ENTER/EXITSIZEMOVE` | 拖拽期抑制动画、调整行为 |
| `IsWin32Enabled` | bool | `WM_ENABLE`（默认 true） | 禁用遮罩（`DisableMaskBrush` 承接） |

> 命名：`IsWin32Enabled` 的 Win32 前缀划清层级（原生窗口层状态）；不能用 `new`
> 隐藏基类 `IsEnabled`——基类是**可写** DP，只读隐藏会让 `window.IsEnabled = false`
> 编译失败。取正极性与 `IsEnabled` 对偶，避免 `IsXxxDisabled=false` 式双否定。

## SizeMoveState 类型推定

`WM_ENTERSIZEMOVE` 本身不带类型，需先行消息推定（`_pendingSizeMove`）：

| 入口 | 推定 |
| --- | --- |
| `WM_SYSCOMMAND` `SC_MOVE` / `SC_SIZE` | 键盘/系统菜单发起 |
| `WM_NCLBUTTONDOWN` `HTCAPTION` | 标题栏拖动 → `Moving` |
| `WM_NCLBUTTONDOWN` `HTLEFT..HTBOTTOMRIGHT` | 边框拖动 → `Resizing` |

> 鼠标拖边框**不经** `WM_SYSCOMMAND`，只靠 SC 码会把边框拖拽误报为 Moving——HT 码补判定。

程序化移动（`SetWindowPos`、吸附）不进 size-move 循环，保持 `None`。

## StateChanging 事前事件

`StateChanged`/`SizeChanged` 都是事后通知。最大化/最小化/还原经
`WM_SYSCOMMAND` 在动作发生前到达——此时触发 `StateChanging`，消费者可
预处理（如关闭过渡动画）或置 `Cancel = true` 吞掉命令。

| 场景 | 入口 |
| --- | --- |
| 状态切换前预处理/取消（系统命令路径） | `StateChanging` 事件 |
| 状态切换后反应 | WPF 内建 `StateChanged` / `SizeChanged` |
| 交互式拖拽过程 | `SizeMoveState` DP |

边界：只覆盖系统命令路径（标题栏按钮/系统菜单/双击标题栏/任务栏右键菜单）。
程序化切换（`WindowState = ...`、外部 `ShowWindow(SW_MAXIMIZE)` 等）不经
`WM_SYSCOMMAND`，拦不到也不应拦——那是调用方自己的决定；这类路径只能在
事后用 `StateChanged`/`SizeChanged` 感知。

例外是全屏（`IsFullScreen`）的最大化禁令：命令闸吞 `SC_MAXIMIZE` + 状态
守卫拨回 Normal，均先于/外于 `StateChanging`（不惊动消费者）——见
[full-screen.md](full-screen.md)。

## 禁用遮罩（`DisableMaskBrush`）

原生 `EnableWindow(FALSE)`（模态对话框持有 owner）不会灰显 WPF 内容。
库提供 `DisableMaskBrush`（`WindowBase`，`Brush`，默认 35% 黑
`#59000000`）：`IsWin32Enabled=false` 期间窗口叠加该刷子的遮罩层，置
null 即关闭。半透明遮罩通行做法是纯黑不带色相（对任意内容色成立），强度
分档：全屏强模态 40-50%、窗口级禁用 30-35%（Material 3 scrim 32%、
Ant Design 45%）——禁用属轻场景取 35%。覆盖范围随窗口类型：
SystemWindow=客户区（原生标题栏是系统渲染层，遮不到），ChromeWindow=全窗
（含自绘标题栏）。

动画固化在共享样式 `WindowBase.DisabledMask`（Generic.xaml）：

| 行为 | 决策 | 原因 |
| --- | --- | --- |
| 进入 | 120ms 淡入 | 禁用瞬间窗口完整可见，突变色块刺眼 |
| 退出 | 100ms 渐隐后摘除 | 观感平滑；终局 Collapsed 退出视觉树——遮罩不悬在顶层，VS 调试点选不被常驻遮罩干扰 |

Visibility 进出都由动画持有（keyframe 值压过 Style Setter 的立即撤销，
HoldEnd 收口与 Setter 一致）——仅 Setter 管不了渐隐期：撤销即 Collapsed
=瞬时出，不撤销=常驻顶层，动画持有是两全解。

自定义模板：在内容顶层放 `Style="{StaticResource WindowBase.DisabledMask}"`、
`Background="{TemplateBinding DisableMaskBrush}"` 的 Border 即承接遮罩
（默认模板同款姿势）。

## 验证

- `WindowStateTests`：合成 `WM_ENABLE` / `SC_SIZE`+`ENTERSIZEMOVE` / HT 码 + `ENTERSIZEMOVE` 断言状态迁移；`WM_ENABLE` 断言禁用遮罩显隐。
- Demo：拖动主窗口标题栏/边缘观察「拖拽状态」文本；点「模态对话框」观察遮罩淡入/摘除。
