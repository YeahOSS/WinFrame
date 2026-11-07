# WindowBase 管线与时序契约

`WindowBase` 是所有窗口类型的基座，负责统一 WndProc 管线与初始化时序。

## 初始化时序

```mermaid
flowchart LR
    A[OnSourceInitialized] --> B[取 HWND / AddHook]
    B --> C[OnHandleReady<br/>子类初始化]
    C --> D[采集 DWM 状态]
```

时序契约（子类依赖项）：

| 时点 | 保证 | 不保证 |
| --- | --- | --- |
| `OnHandleReady` 内 | `Handle` 有效 | `IsDwmEnabled`（恒 false，**分支不得依赖**） |
| `OnHandleReady` 之后 | `IsDwmEnabled` 已采集 | — |

> 窗口刚创建时 DWM 框架状态未就绪，先采集会让子类拿半成品状态做分支，故采集在 `OnHandleReady` 之后。

## WndProc 管线

基座消费九条消息，其余转交子类 `OnWndProc(msg, wParam, lParam, ref handled)`；
`handled = true` 时返回值即消息结果。

| 消息 | 基座行为 |
| --- | --- |
| `WM_ENTERSIZEMOVE` | `SizeMoveState` → Moving/Resizing（类型由 WM_SYSCOMMAND 的 SC_MOVE/SC_SIZE 或 WM_NCLBUTTONDOWN 的 HT 码预记） |
| `WM_EXITSIZEMOVE` | `SizeMoveState` → None |
| `WM_ENABLE` | `IsWin32Enabled` 翻转（模态对话框持有/释放） |
| `WM_SYSCOMMAND` | SC_MOVE/SC_SIZE 预记移动/调整类型；SC_CONTEXTHELP 进帮助模式（原生"?"按钮，WPF 吞该命令、基座手搓帮助循环代替）；三键能力闸（SC_MIN/MAX/CLOSE 按显隐属性吞，SC_RESTORE 分态——最大化态无最大化按钮时吞、最小化态放行）；SC_MAXIMIZE/MINIMIZE/RESTORE 触发 `StateChanging`（可取消，取消即吞命令） |
| `WM_NCLBUTTONDOWN` | HT 码补移动/调整类型（鼠标拖边框不经 WM_SYSCOMMAND）；最大化态锁定（无最大化按钮）时吞 HTCAPTION（拦 drag-to-restore） |
| `WM_NCACTIVATE` | `KeepActiveVisuals`：wParam 固定 1 转 DefWindowProc（失活保持激活观感） |
| `WM_HELP` | 帮助请求按 `HELPINFO.MousePos` 坐标派发（F1 未处理的后置翻译/菜单帮助项；F1 命令绑定派发后的重复 WM_HELP 以吞标志消噪） |
| `WM_KEYDOWN` | 帮助模式下 ESC=取消（非帮助模式透传子类） |
| `WM_LBUTTONDOWN` | 帮助模式下点击=求助点派发（吞点击；非帮助模式透传子类） |

## API 面

| 成员 | 可见性 | 说明 |
| --- | --- | --- |
| `Handle` | `protected internal` | HWND；`OnHandleReady` 前为 0 |
| `IsDwmEnabled` | `protected internal` | DWM 合成状态 |
| `OnHandleReady()` | `protected virtual` | HWND 就绪通知，子类做样式/DWM 初始化 |
| `OnWndProc(...)` | `protected virtual` | 子类消息钩子 |

> 可见性取 `protected internal` 而非 `private protected`：后者会挡住跨程序集派生
> （Demo、窗口类型的消费者都在库外）。
