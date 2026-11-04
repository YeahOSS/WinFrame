# 窗口状态只读 DP

基座消息管线维护的只读状态，供模板/消费者绑定。外部只读，写入只来自消息。

| DP | 类型 | 驱动来源 | 用途 |
| --- | --- | --- | --- |
| `SizeMoveState` | `None`/`Moving`/`Resizing` | `WM_ENTER/EXITSIZEMOVE` | 拖拽期抑制动画、调整行为 |
| `IsWin32Enabled` | bool | `WM_ENABLE`（默认 true） | 禁用遮罩 |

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

## 禁用遮罩是呈现决策，库不做

原生 `EnableWindow(FALSE)`（模态对话框持有 owner）不会灰显 WPF 内容，
但遮罩的颜色/动画是主题相关的呈现决策——**库只给 `IsWin32Enabled` 状态，
遮罩由消费者实现**（模板 DataTrigger 或 Adorner 均可）。

Demo 主窗口演示了模板触发器姿势，两条经验：

| 行为 | 决策 | 原因 |
| --- | --- | --- |
| 进入 | 120ms 淡入 | 禁用瞬间窗口完整可见，突变色块刺眼 |
| 退出 | 瞬时摘除 | 用户已可交互，多留一帧都是障碍 |

## 验证

- `WindowStateTests`：合成 `WM_ENABLE` / `SC_SIZE`+`ENTERSIZEMOVE` / HT 码 + `ENTERSIZEMOVE` 断言状态迁移。
- Demo：拖动主窗口标题栏/边缘观察「拖拽状态」文本；点「模态对话框」观察遮罩淡入/摘除。
