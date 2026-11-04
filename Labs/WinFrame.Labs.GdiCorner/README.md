# GDI vs DWM 圆角比对

实验窗口经 **WindowChrome 剥非客户区**（`GlassFrameThickness="0"`，
`CaptionHeight="30"` 保留顶部 caption 行为），客户区自绘边框承载视觉；
同一窗口切换两种圆角实现，对照边缘质量与阴影：

| 实现 | 机制 | 边缘 | 阴影 | resize |
| --- | --- | --- | --- | --- |
| DWM Round/RoundSmall | attr 33，合成器渲染 | 抗锯齿，平滑 | 随档位变深浅与半径 | 免维护 |
| WindowChrome.CornerRadius | 内部 `CreateRoundRectRgn` + `SetWindowRgn` | 硬锯齿，无抗锯齿 | 随 rgn 形状，边缘生硬 | 由 WindowChrome 重建，拖拽可见跳动 |

## 原理

- **GDI 档直接驱动 `WindowChrome.CornerRadius`**（实验不再自建 rgn 封装）：
  .NET Reference Source 里 WindowChrome 在无玻璃路径下的圆角就是
  `CreateRoundRectRgn` + `SetWindowRgn` 裁剪，resize/最大化的区域重建也由
  它托管——这正是大量现存 WPF 圆角窗口的实际路径与边缘质量。
- **rgn 圆角必须先剥非客户区**：直接作用于带原生框架的窗口，DWM 会停用该
  窗口的现代帧绘制，退回经典蓝框。两条剥法：
  - **WindowChrome**（本实验采用）：WM_NCCALCSIZE 收缩客户区，保留系统
    阴影、resize 边框与 caption 行为——阴影对比才有意义。
  - **自定义模板**（`WindowStyle=None`）：彻底去框架，同时丢系统阴影/
    resize 行为，边缘呈现全靠自绘。
- 另有 `AllowsTransparency` 分层窗口自绘路线（per-pixel alpha 可平滑，
  代价是软件渲染）。Win11 前 DWM 不给应用窗口圆角，这些是当时仅有的
  选择，均不及合成器路径。

## 运行

- 实验需 WindowChrome（.NET 4 起），仅 net6.0-windows / net8.0-windows 两档；
  net30 档无对应 exe。
- 输出到 Demo 的 bin（同 TFM 目录），主 Demo「Labs」按钮按文件名启动；
  也可直接运行 `WinFrame.Labs.GdiCorner.exe`。
