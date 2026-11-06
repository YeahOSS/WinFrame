# WinFrame.Labs.SnapLayoutHack

Snap Layout 浮窗定位 hack 实验（pre-24H2 兜底）：`Docs/chrome-window.md`「Snap Layout」
脚注方案的 Labs 落地。24H2 之前 shell 不发 `WM_GETTITLEBARINFOEX` 查询，浮窗锚点按
系统对原生按钮位置的推断定位，高自绘标题栏下错位；本实验验证兜底 hack——捕获浮窗
创建/显示后手动移窗到正确锚点。hack 性质（全局钩子 + 未公开类名），不进主线库。

## 机理（三层）

1. **触发**：WndProc `WM_NCHITTEST` 按屏幕位置（物理像素）比对三按钮矩形，命中
   最大化按钮返回 `HTMAXBUTTON`——shell 视同原生标题栏按钮。命中即开启监控。
   三按钮是纯视觉件：鼠标命中全走 WndProc，WPF 元素收不到鼠标（hover 背景由
   WndProc 回写）。
2. **监控**：`SetWinEventHook(EVENT_OBJECT_CREATE..EVENT_OBJECT_HIDE,
   WINEVENT_OUTOFCONTEXT)` 全局捕获窗口创建/显示（Snap Layout 浮窗不在本进程，
   回调在本进程消息循环派发）。CREATE 期尺寸未定只记不移，SHOW 时补移。
3. **移窗**：按未公开类名 `XamlExplorerHostIslandWindow` 比对命中后 `SetWindowPos`
   （NOSIZE|NOZORDER|NOACTIVATE）：浮窗横坐标中心点=鼠标 X、顶边=标题栏底部；
   就近钳进鼠标所在屏矩形（极限位置：中心对准优先，触边即钳，浮窗不溢出屏幕）。

**停止监控三场景**（任一即 `UnhookWinEvent`，再悬停最大化按钮重新开启）：

| 场景 | 检测点 |
| --- | --- |
| 移出标题栏 | 命中离开三键与标题条（`WM_NCMOUSELEAVE` 兜底离开窗口） |
| 移出按钮 | 命中从三键滑到标题栏拖拽区（`HTCAPTION`） |
| 按下按钮 | `WM_NCLBUTTONDOWN` 三键（随后走 `WM_SYSCOMMAND` 执行命令） |

## 为什么是裸窗口

WindowStyle=None 无边框窗口、不引主线库、**不做 `WM_GETTITLEBARINFOEX` 相关处理**
（查询落 DefWindowProc，浮窗锚点=系统推断位置=错位状态）：按钮命中语义、浮窗触发
与错位、移窗纠正全链路在一个变量自控的最小环境里观察。按钮命令经 `WM_SYSCOMMAND`
系统命令管线（SC_MINIMIZE/MAXIMIZE/RESTORE/CLOSE），与原生按钮同路径。

## 已实测结论（2026-11-06，开发机 build 26100=24H2）

- 全链路验证通过：悬停最大化按钮触发浮窗弹出，监控捕获后移窗生效，浮窗
  出现在鼠标 X 中心点/标题栏底部。
- 浮窗类名 `XamlExplorerHostIslandWindow` 有效（比对/捕获成立）。
- 移窗后 shell 不会把浮窗推回（只移一次足够，无须持续纠正）。
- 窗口贴近屏幕边缘时浮窗部分溢出屏幕（极限位置钳制为此补上）。
- `GetClassNameW` 声明须 `CharSet = CharSet.Unicode`（实测踩坑）：DllImport
  的 CharSet 同时管 StringBuilder 封送编码——缺省时按 ANSI 封送，W 入口写的
  UTF-16 首字符高字节 0x00 即 ANSI 终止，类名只剩首字符（「X」）；且
  nMaxCount 语义错位（W=字符数、ANSI buffer=字节数），长类名会越界写。

## 仍待回填

- 极限位置钳制效果（本轮补上，未实测）
- 低版本 Win11（<24H2）行为：错位复现与移窗效果（开发机 26100=24H2，无法
  复现「shell 不发 WM_GETTITLEBARINFOEX 查询」的原生推断锚定场景）
- 已知简化：无边框窗口最大化铺满全屏（含任务栏），不影响移窗链路观察
