# WinFrame.Labs.NativeChrome

原生 chrome 显隐开关实验：普通 WPF Window（默认 chrome，不引主线库）上直连
三组 API，观察原生标题栏件（图标 / 标题文字 / 系统菜单 / 三键）的显隐行为。
Snap Layout 与 ShowIcon 支持的调研探针。

## 开关

| 组 | 开关 | 手段 |
| --- | --- | --- |
| WTNCA（主题属性） | NODRAWCAPTION / NODRAWICON / NOSYSMENU | `SetWindowThemeAttribute(WTA_NONCLIENT)`，单标志设 / 清可组合 |
| WTNCA 组合 | NODRAWICON+NOSYSMENU 合并 0x6 | 单次调用同设同清（ShowIcon 路线），勾 / 清与两个单项框互同步 |
| 窗口样式 | 移除 WS_SYSMENU | `SetWindowLong(GWL_STYLE)` + `SWP_FRAMECHANGED` |
| ShowIcon 对照 | 隐藏图标（仿 WinForms） | WS_EX_DLGMODALFRAME + 清 WM_SETICON 句柄 + WndProc 拦截更新 |

「重设 WPF Icon 属性」按钮触发 WM_SETICON：一验隐藏期间的拦截（新句柄留存、
恢复时取最新图标），二验 NODRAWICON 的重绘触发时机（见下）。

## 已实测结论

### WTNCA 三标志（主窗探查 2026-11-05 + 补充实测 2026-11-06）

- WTNCA_NOSYSMENU 只抑制**图标单击菜单**与**双击默认命令**；Alt+Space 与
  标题栏右键菜单不受影响（未耦合）。
- WTNCA_NODRAWCAPTION 单独生效：标题文字消失。
- WTNCA_NODRAWICON 是**纯绘制抑制**（作用于重绘路径，屏上内容不主动刷新，
  补充实测 2026-11-06）：
  - 单独勾选图标不消失——设位本身不触发重绘；
  - 点「重设 WPF Icon」（WM_SETICON 触发重绘）后图标消失，**占位保留**
    （标题不前移）；
  - 取消勾选图标不回（清位同样不触发重绘），再次点「重设 Icon」图标
    回绘；
  - 与 NOSYSMENU 同设才隐图标且标题前移（占位消失）。
- 顺序黏滞：同设后先清 NOSYSMENU 再清 NODRAWICON，图标位置空白不回绘——
  机理同上（占位恢复的那次重绘发生在 NODRAWICON 仍设期间被抑制，清位又无
  重绘触发）；先清 NODRAWICON 图标即回。**两位同设同清（单次调用
  dwMask=0x6）可逆稳定**——ShowIcon 支持采此路线（比仿 WinForms 方案简洁
  直接），仿 WinForms 方案留本实验对照。（推断，未实测：空白态点「重设
  Icon」触发回绘应可救回。）
- NODRAWICON + 仿 WinForms ShowIcon 组合（未设 NOSYSMENU）：图标消失但仍
  占位；占位处单击不出菜单；**双击仍触发菜单默认命令（默认关闭）**——
  清句柄不移图标位热区，双击照走默认命令。

### WS_SYSMENU 移除（主窗探查 2026-11-05 + 补充实测 2026-11-06）

- 总闸：图标、最大化 / 最小化 / 关闭按钮不绘制；快捷键（Alt+Space）与
  标题栏右键都不出菜单，全路径禁绝，优先级最高。
- **标题栏区域仍在**：哪怕勾了 NODRAWCAPTION（此时标题栏完全空白），仍可
  拖拽移动、双击最大化 / 还原（caption 语义不受影响）。
- **Snap Layout 路径分化**：拖到屏幕顶部的贴靠浮窗、Win+箭头键盘快捷键、
  Alt+F4 均照常（不受 WS_SYSMENU 影响）；受影响的只是悬停最大化按钮浮窗
  （原生按钮锚点消失）——需处理 WM_GETTITLEBARINFOEX 汇报自定义按钮坐标，
  浮窗才可正确定位（24H2 起支持；提权进程需 ChangeWindowMessageFilterEx
  放行；低版本系统全局钩子移浮窗方案另立 Labs）。

## 仿 WinForms ShowIcon 方案（对照组）

WinForms Form.ShowIcon 同源三件套：WS_EX_DLGMODALFRAME 防类图标回落绘制 +
WM_SETICON 设 0 清句柄（旧句柄存留待恢复）+ 拦截外部 WM_SETICON（隐藏期间
WPF Icon 属性更新被吞、句柄留存）。与 WTNCA 路线对比：

| 维度 | WTNCA（NODRAWICON+NOSYSMENU 合并） | 仿 WinForms |
| --- | --- | --- |
| 机制 | 绘制级（主题属性） | 数据级（图标句柄） |
| 可逆性 | 同设同清一次调用稳定 | 设置 / 恢复往返稳定 |
| 图标位热区 | 随 NOSYSMENU 抑制（单击菜单 / 双击默认命令均失效） | 热区保留（单击不出菜单，双击仍触发菜单默认命令） |
| 占位 | 与 NOSYSMENU 同设则标题前移 | 始终保留 |
| 顺序耦合 | 两位须同设同清（分次清位黏滞） | 无 |

## 观察点

三键随 WS_SYSMENU 全消但标题栏空白仍在（拖拽 / 双击 / Alt+F4 / Win+箭头 /
拖顶 Snap 照常）；图标消失与标题前移；图标位单击 / 双击行为；「重设 Icon」
触发重绘的显隐时机（NODRAWICON 绘制抑制验证）；ShowIcon 恢复后图标回位
（隐藏期间点「重设 Icon」再恢复，即见新图标被留存）；WTNCA 恢复顺序坑
（先清菜单位再清图标位 → 图标空白，合并设 / 清无此问题）。

悬停最大化按钮浮窗定位（WM_GETTITLEBARINFOEX）已毕业：rgrect 槽位
索引实测与完整方案归 `Docs/chrome-window.md`「Snap Layout」；
低版本全局钩子移浮窗方案（可用但 hack）留本 Lab 待做。
