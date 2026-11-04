# DWM 外观

句柄就绪时统一经 `ApplyDwmAppearance` 应用一次，属性运行时变更即时重设。

## 深色标题栏

`DwmUseDarkMode`（bool，默认 false）：DWM 非客户区（标题栏/边框）按沉浸式
深色渲染。句柄就绪时应用一次，运行时切换即时生效。

启用后不止标题栏/边框变深——DWM 投影同步变化：窗口阴影颜色变深、扩散
半径变大（浅色窗口阴影淡而收，深色窗口阴影浓而放，Demo 开关对比即可见）。
此效果为 Win11 实测，Win10 上阴影无变化。

## 版本矩阵

| 系统 | 属性值 | NC 刷新补偿 |
| --- | --- | --- |
| Win11+ | `DWMWA_USE_IMMERSIVE_DARK_MODE` = 20 | 不需要（自动重绘） |
| Win10 20H1–21H2 | `DWMWA_USE_IMMERSIVE_DARK_MODE` = 20 | 需要（21H2 实测仍不重绘） |
| Win10 1809–1909 | 旧值 19 | 需要 |
| Win10 1809 之前 | 无此能力，跳过 | — |

版本判定走 `RtlGetVersion`（manifest 无关），不给「认识 19 的旧系统」误发 20。

> 实测 Win10 21H2（build 19044，值 20 路径）设置后仍不自动重绘标题栏，
> 「自动重绘」的确切起始版本未严格测定，暂按 Win11（build 22000）划线。

## Win10 的刷新补偿

Win10 设置属性后**不自动重绘标题栏**。补偿做法：`WM_NCACTIVATE` 按当前
激活态翻转一次（先发反态再发正态），骗标题栏重画；激活态取
`GetActiveWindow`（线程活动窗口，本窗口视角）而非 `GetForegroundWindow`
（全局前台，操作瞬间被其他窗口抢走会误判）。比
`SetWindowPos(SWP_FRAMECHANGED)` 轻——后者触发整个非客户区重算。

补偿只在 `HasNativeTitleBar` 为 true 时执行：无原生 chrome 的窗口类型
（自定义标题栏）覆写为 false，补偿对其无意义。

诊断开关 `LegacyNcRefresh`（internal，默认开）：Demo 里可关，供老系统
对比「补偿与否」的实际差异；Win11 上无视觉效果差异。

## 验证

- `DwmAppearanceTests`：`DwmGetWindowAttribute` 读回 20/19 属性值，断言启动
  应用与运行时切换（本机 Win11 走 20 路径，不触发补偿）。
- Demo：勾选「深色标题栏」标题栏变深、阴影变浓变大；「Win10 NC 刷新补偿」
  开关在老系统（Win10）上对比验证。

## 窗口圆角

`DwmCorner`（`DwmCornerPreference`，默认 `Default`）：Win11+ 窗口圆角偏好。

| 档位 | 值 | 效果 |
| --- | --- | --- |
| Default | 0 | 交给系统策略（按窗口类型/系统设置） |
| DoNotRound | 1 | 强制直角 |
| Round | 2 | 强制圆角（约 8px，随 DPI 缩放） |
| RoundSmall | 3 | 强制小圆角（约 4px，随 DPI 缩放） |

Win11 之前系统无此属性（attr 33），`DwmSetWindowAttribute` 拒绝后静默跳过，
不报错。注意 `Default` 不等于「圆角」，也常被用来显式回退系统给无 chrome
窗口的默认圆角。

圆角档位还会改变 DWM 阴影：`RoundSmall` 与 `Round` 一样影响阴影颜色深度
与半径（Win11 实测），Demo 下拉切换时对照窗口外缘即可见。

### 验证

- `DwmCornerTests`：读回 attr 33 断言启动应用与运行时切换（Win11）；非
  Win11 上读回失败即走静默跳过分支。
- Demo：下拉四档切换，圆角变化即时可见（Win11）。

## 边框 / 标题栏 / 文字颜色

`DwmBorderColor` / `DwmCaptionColor` / `DwmTextColor`（`DwmColor`，默认
`Default`）：Win11+ 的三个 DWM 颜色属性（attr 34/35/36），Win10 上静默无效。

`DwmColor` 三态，XAML 可直接写字符串：

| 态 | XAML | 语义 |
| --- | --- | --- |
| Default | `"Default"` | 恢复系统默认色 |
| None | `"None"` | 不绘制（边框/标题栏；文字色官方未定义此态，按 Default 处理） |
| 自定义 | `"Red"`、`"#FF3366"` | COLORREF，`DwmColor.FromColor` 构造；无 alpha 通道，透明色不支持（A 位丢弃拍平，ToString 输出 `#RRGGBB`） |

与深色模式的互动：自定义标题栏色会覆盖深色模式的标题栏观感（背景以
CaptionColor 为准），标题文字在深背景下须显式给 `DwmTextColor` 浅色。

### 验证

- `DwmColorTests`：三态原始值映射（DEFAULT/NONE/COLORREF 位序）、相等
  语义、转换器解析、三属性读回断言（Win11）；非 Win11 上读回失败即走
  静默跳过分支。
- Demo：边框/标题栏/文字三组预设下拉切换，即时生效（Win11）。
