# 窗口类型

| 类型 | chrome | 定位 |
| --- | --- | --- |
| `WindowBase` | —（抽象基座） | 统一 WndProc 管线与初始化时序（见 `window-base-pipeline.md`），全部窗口类型的根；不对外开放继承（`private protected` 构造），消费者选 SystemWindow/ChromeWindow |
| `SystemWindow` | 系统原生 | 标题栏/边框/caption 按钮保持系统渲染，基座能力照常生效 |
| `ChromeWindow` | 自绘 | 原生标题栏由自绘标题栏替代，NC 命中/resize 帧经 WndProc 接管（不使用 WindowChrome）；原生 chrome 移除（绘制+空间）与标题栏按钮支持（HitTest 附加属性标注命中、值=公开枚举 `HitTestCode` 完整 Win32 HT* 码表/三键/拖拽）已落地（见 `chrome-window.md`），Snap Layout/系统菜单随各自包落地，全屏为基座能力两类同享 |

DWM 外观（深色/圆角/三色/材质）对两种类型一体生效（见 `dwm-appearance.md`、
`system-theme.md`）。

## ChromeWindow 系统菜单策略（未做，随 Snap Layout 落地）

**移除**（剥 `WS_SYSMENU`）：原生系统菜单影响 Snap Layout 与标题栏材质
（消费侧实测）。后续计划支持菜单自定义——获取原生菜单文本与命令、插入
新菜单项、由调用方主题自绘，届时不走原生菜单渲染。
