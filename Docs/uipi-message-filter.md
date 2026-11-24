# UIPI 消息放行（WindowMessageFilter / ProcessElevation）

提权进程的窗口默认收不到中/低完整性进程（Explorer、任务栏等）发来的窗口消息——
UIPI（用户界面特权隔离）按发送方完整性级别过滤。逐条放行后，提权窗口才能
收到 Snap 浮窗锚点查询、文件拖放等消息。

| 类型 | 作用 |
| --- | --- |
| `Native.WindowMessageFilter.Allow(hwnd, message)` | 放行单条窗口消息（版本分档，见下） |
| `Native.WindowMessageFilter.AllowAll(hwnd, messages)` | 逐条放行，全部成功才返回 `true` |
| `Native.WindowMessageFilter.Revoke(hwnd, message)` | 按消息撤销放行（版本分档） |
| `Native.WindowMessageFilter.RevokeAll(hwnd, messages)` | 逐条撤销，全部成功才返回 `true` |
| `Native.WindowMessageFilter.GetPolicy(build)` | 纯函数：按 build 号给出策略 |
| `Native.ProcessElevation.IsElevated` | 当前进程令牌是否提权（首次查询后缓存；内部，放行决策用） |

## 版本分档

| 系统 | build | 策略 | 实际 API | 影响范围 |
| --- | --- | --- | --- | --- |
| XP | < 6000 | `Skip` | 无（无 UIPI） | — |
| Vista | 6000–7599 | `ProcessGlobal` | `ChangeWindowMessageFilter` | **本进程所有窗口** |
| Win7+ | ≥ 7600 | `PerWindow` | `ChangeWindowMessageFilterEx` | 仅指定 `hwnd` |

- build 分界统一由 `Native/OsInfo` 提供（常量 + `IsXxxOrNewer` 语义属性），
  本表只列与消息放行相关的项。
- Win7+ 优先窗口级 Ex；Vista 只有进程级旧 API，`hwnd` 参数被忽略。
- **Win7+ 的 Ex 失败不回退进程级旧 API**：旧 API 影响本进程所有窗口，
  会把「单窗口放行」静默扩大为「全进程放行」并掩盖失败原因；句柄就绪后
  Ex 几乎不会失败，真失败应由调用方诊断（需要时可在调用方显式降级）。
- 导出缺失（`EntryPointNotFoundException`）与调用失败均返回 `false`，不抛出。
- **撤销按消息进行**：`Revoke` 用 `MSGFLT_DISALLOW`（不是 `MSGFLT_RESET` 的整窗
  清零），只移除该消息的放行位。系统对放行位按「窗口 × 消息」共享、**无调用方
  引用计数**：同窗口同消息若还有别的放行者（应用自身、其他组件），其放行也会被
  一并移除。误伤方向是功能退化（消息重新被 UIPI 过滤），不会产生新的安全放松。
- 窗口销毁时系统自动清理放行位，通常无需显式撤销；Win32 文件拖放路径
  接管后，`AllowElevatedFileDrop` 置 `false` 会撤销拖放三消息（见
  [file-drag-drop.md](file-drag-drop.md)）。

## 提权判定：TokenElevation 而非 IsUserAnAdmin

| 判定方式 | 语义 | 问题 |
| --- | --- | --- |
| `IsUserAnAdmin`（shell32） | 当前用户是否为管理员组成员 | UAC 关闭时普通启动也返回 `true`；不是「当前令牌是否提权」；API 已废弃 |
| `TokenElevation`（`GetTokenInformation`） | 当前令牌是否已提升 | Vista+；本库采用 |

`ProcessElevation` 用 `OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY)` +
`GetTokenInformation(TokenElevation=20)` 查询，`finally` 关闭令牌句柄；
Vista 以下恒 `false`，任何失败均返回 `false`。该判定只服务于库内部放行决策，
不公开 API——提权是进程级事实，既不挂窗口，也不需要调用方感知。

## 使用场景

### Snap 浮窗锚点（ChromeWindow）

`ChromeWindow.OnHandleReady` 对 `WM_GETTITLEBARINFOEX` 放行：提权运行时
Shell 的标题栏按钮几何查询跨不过完整性边界，悬停最大化按钮的 Snap 浮窗
会失去锚点：

```csharp
_ = WindowMessageFilter.Allow(Handle, WM_GETTITLEBARINFOEX);
```

### 提权文件拖放

Win32 路径（`WM_DROPFILES`）的提权接收需放行三条（见
[file-drag-drop.md](file-drag-drop.md)）；Ole 路径不放行——OLE 跨完整性
卡在 `IDropTarget` 远程代理，消息放行无效，实测放行后仍收不到。

| 消息 | 值 | 用途 |
| --- | --- | --- |
| `WM_DROPFILES` | 0x0233 | Shell 向 `DragAcceptFiles` 窗口投递 HDROP |
| `WM_COPYGLOBALDATA` | 0x0049 | OLE 拖放跨完整性传递全局内存（未公开消息） |
| `WM_COPYDATA` | 0x004A | Shell/拖放组件传递数据块 |

## 安全边界

- 放行**只影响窗口消息投递**，不改变 COM 激活、文件系统 ACL、令牌权限。
- `WM_COPYDATA`/`WM_COPYGLOBALDATA` 可携带任意载荷：接收方必须自行校验，
  绝不因「消息来自 shell」就信任其中路径或内容。
- 只应对确实需要的窗口放行；`AllowElevatedFileDrop` 默认开启是为了 Win32
  路径开箱可用，敏感窗口可显式关闭（见 file-drag-drop.md）。
- Vista 的进程级放行/撤销影响所有窗口，属系统限制。

## 验证

| 测试 | 覆盖 |
| --- | --- |
| `WindowMessageFilterTests.Policy_follows_build_number` | 三档分界（5999/6000/7599/7600） |
| `WindowMessageFilterTests.Allow_succeeds_on_real_window` | 当前系统真实窗口放行 |
| `WindowMessageFilterTests.Revoke_succeeds_after_allow` | 放行后撤销调用路径 |
| `ProcessElevationTests.Cached_value_matches_direct_query` | 缓存与实时查询一致 |
| `SnapLayoutTests.Message_filter_exemption_call_succeeds` | ChromeWindow 同路径回归 |

手工：以两种权限启动 Demo（普通 / 管理员），对比 Win32 示例窗在
`AllowElevatedFileDrop` 勾/不勾下的接收情况（见
[file-drag-drop.md](file-drag-drop.md)：管理员启动实测 Ole 收不到、
Win32 可接收）。Snap 浮窗锚点在两种启动方式下均应正常。
