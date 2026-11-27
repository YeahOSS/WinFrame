# 几何与定位管线

自绘 chrome 窗口的几何计算密集分布在 NC 命中的热路径上——鼠标移动每帧走
`WM_NCHITTEST`、拖动/缩放每帧走 `WM_NCCALCSIZE` 与 `WM_GETMINMAXINFO`。
本页收口这些「量矩形、换坐标、算边框」的实现，并记录实测开销。

## 单一入口

| 入口（`WindowBase.Geometry.cs`） | 内容 |
| --- | --- |
| `TryGetWindowScreenRect(out RECT)` | 窗口矩形（屏幕物理像素） |
| `TryGetClientScreenRect(out RECT)` | 客户区矩形（屏幕物理像素，**RTL 两极归一**） |
| `ClientToScreenPoint(nint lParam)` | NC 消息/捕获期客户区消息坐标 → 屏幕点 |

`ClientToScreenPoint` 原先在 `ChromeWindow.HitTest` 与 `WindowBase.SystemMenu`
各有一份同实现，已收口到基座（`private protected`）。纯 Win32 语义的
`MakeLParam`（与 `NativeMethods.GetXLParam`/`GetYLParam` 互逆的坐标打包）归
Interop 层，见 `NativeMethods.MakeLParam`；测试注入同样直接使用该入口，
不再各留私有副本。

客户区矩形必须按两极取小/取大：RTL 下 `WS_EX_LAYOUTRTL` 让客户区坐标原点
跑到右上角，直接当 `left/top` 用会得到倒装矩形（详见 [rtl.md](rtl.md)）。

## 缓存

| 值 | 位置 | 失效条件 | 理由 |
| --- | --- | --- | --- |
| 隐形 resize 边框厚度 | `ChromeWindow` 实例（按 DPI） | `OnDpiChanged`（DPI 复查在 `WM_WINDOWPOSCHANGED`，见 [window-base-pipeline.md](window-base-pipeline.md)）；`WM_SETTINGCHANGE`/`WM_THEMECHANGED`（同 DPI 下的高对比度/主题/`SPI_SETBORDER`/DWM 合成变化） | 原每次现算 3 次 P/Invoke（`GetDpiForWindow` + `GetSystemMetricsForDpi` ×2），而 NCCALCSIZE / GETMINMAXINFO / NCHITTEST 三处都会调 |
| 客户区标注元素 | `ChromeWindow` 实例 | 任何 `HitTest` 标注写入（全局版本号）；可见性实时读 `IsVisible` | 见下节 |

边框厚度按**窗口实例**而非静态缓存：多显示器不同 DPI 下各窗口互不干扰。

## 客户区标注短路

客户区 NCHITTEST 原每次都跑 `InputHitTest` 遍历整棵内容树（为支持客户区里
标注了 NC 语义的元素，如默认模板的 resize 手柄）。成本随内容规模增长——
实测 2000 元素内容 68 µs/次，而鼠标移动每帧都会进来。

现在维护「客户区标注元素」缓存（只收**方向码等**：`Caption`/`SystemMenu`/
三键属于标题栏分支，不入缓存——客户区里显式标注这三类码不会透传，
这是相对逐帧 `InputHitTest` 的已知限制）：

- **构建**：标注写入时全局版本号 +1，窗口在下次命中时重建（遍历一次视觉树）；
  典型用法（XAML/模板里静态标注）只建一次
- **判定**：逐个读 `IsVisible`（O(1)）。默认模板的 resize 手柄常驻视觉树、
  按 `ResizeMode` 切换 Collapsed/Visible——Collapsed 的不算数
- **为空**：直接按 `Client` 返回，跳过 `InputHitTest`
- **非空**：照原路径精判，方向码等标注意义与 `InputHitTest` 一致（不做
  矩形近似的保守短路）

## NCHITTEST 的取值纪律

单次命中里窗口矩形与 resize 资格只取一次（原先 resize 两段与兜底各取
`GetWindowRect` 一次、`IsResizable`/`WindowState` 各判一次）；顶边补偿带先
用窗口矩形粗判 `y` 早退，再换算边框厚度。

`TME_LEAVE` 由 `WM_NCMOUSEMOVE` 每帧续订（系统在标题栏区域每帧发送，
含 Snap 浮窗接管 NCHITTEST 期间；原每个 NCHITTEST 都订一次）。误报的
`NCMOUSELEAVE` 复查光标命中三键时按**当前光标**切换 hover，不重注册——
按住时系统约 1ms 一次误报，重注册会放大成风暴。hover 只由
`NCMOUSEMOVE`/`NCMOUSELEAVE` 驱动，`NCHITTEST` 只返回命中码（系统会用
旧坐标重复探测，不能在此改写 hover）。`TRACKMOUSEEVENT` 的结构大小改为
静态缓存（原每次 `Marshal.SizeOf` 反射）。

`WM_GETTITLEBARINFOEX` 从标题栏子树开始收集四键并在四槽集齐时提前停止
（原从窗口根遍历整棵内容树；系统悬停最大化按钮时高频发本消息，2000 元素
内容实测 223µs/次 → 32.5µs）。

## 实测（µs/次，含约 5 µs 的 SendMessage 派发基线）

| 路径 | 优化前 | 优化后 |
| --- | --- | --- |
| NCHITTEST 客户区（1 元素内容） | 10.9 | 6.0 |
| NCHITTEST 客户区（200 元素内容） | 32.7 | 4.6 |
| NCHITTEST 客户区（2000 元素内容） | **68.2** | **4.6** |
| NCHITTEST 标题栏 | 9.6 ~ 20.9 | 9.6 ~ 18.0 |
| WM_NCCALCSIZE | 3.5 ~ 4.9 | 2.7 ~ 3.2 |
| WM_GETMINMAXINFO | 4.4 ~ 6.4 | 4.4 ~ 4.9 |

客户区命中不再随内容规模增长；其余路径的收益主要来自边框度量缓存。

## 不在本页范围

| 面 | 原因 |
| --- | --- |
| 启动定位（`WindowBase.Geometry.cs` 的启动定位段） | 一次性操作（显示时 + SizeToContent 重测后一次），不在热路径 |
| 全屏/最大化几何 | 状态切换时各算一次，已由 `WM_GETMINMAXINFO` / `WM_WINDOWPOSCHANGING` 兜住 |
| 菜单弹出定位 | 用户动作触发（单击/右键），频率远低于鼠标移动 |
