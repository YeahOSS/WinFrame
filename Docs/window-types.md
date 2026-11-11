# 窗口类型

| 类型 | chrome | 定位 |
| --- | --- | --- |
| `WindowBase` | —（抽象基座） | 统一 WndProc 管线与初始化时序（见 `window-base-pipeline.md`），全部窗口类型的根；不对外开放继承（`private protected` 构造），消费者选 SystemWindow/ChromeWindow |
| `SystemWindow` | 系统原生 | 标题栏/边框/caption 按钮保持系统渲染，基座能力照常生效 |
| `ChromeWindow` | 自绘 | 原生标题栏由自绘标题栏替代，NC 命中/resize 帧经 WndProc 接管（不使用 WindowChrome）；原生 chrome 移除（绘制+空间）与标题栏按钮支持（HitTest 附加属性标注命中、值=公开枚举 `HitTestCode` 完整 Win32 HT* 码表/三键/拖拽）已落地（见 `chrome-window.md`），Snap Layout 与增强系统菜单已落地（见 `system-menu.md`），全屏为基座能力两类同享 |

DWM 外观（深色/圆角/三色/材质）对两种类型一体生效（见 `dwm-appearance.md`、
`system-theme.md`）。

## 系统菜单策略（双路径分派）

**移除**（ChromeWindow 恒剥 `WS_SYSMENU`）：原生系统菜单影响 Snap Layout
与标题栏材质（消费侧实测；启用时补位实测两者回归，故恒剥不补）。
**增强菜单接管**已落地（`SystemMenu` 聚合配置挂载即接管项模型，置 null
即还原），按类型分派：SystemWindow 走句柄改造（`GetSystemMenu`
返回增强菜单=DefWindowProc 弹出路径的菜单源）+触发入口自建弹出；
ChromeWindow 走自建路径（`SelfHostedSystemMenuPopup` 派生自
`HasNativeTitleBar`——无原生标题栏恒自建，触发拦截 + `TrackPopupMenu`
自建弹出，锚点=自绘标题栏底部；`GetSystemMenu` 恒 NULL，弹出全走自建）。
默认项读系统菜单本地化文案+系统位图图标（可覆盖/
隐藏，见模型表），扩展项 XAML 追加（勾选/单选/显隐/灰显/默认项）。
全量设计见 `system-menu.md`。
