# LayeredBackdrop：分层窗口 × DWM 材质兼容性

## 问题

DWM 系统材质（attr 38）能否配合 WPF 分层透明窗口（`AllowsTransparency=true`，
WS_EX_LAYERED）显示？主线文档记「预期冲突，未验证」——本实验坐实。
分层窗口的内容不走标准 redirection surface，而是整窗 premultiplied 位图
直接交 DWM 合成，与 backdrop 管线（玻璃帧 + attr 38）疑似不配套。

## 方法

纯分层路线，不引用主线库（P/Invoke 自带，变量自控）：

- `WindowStyle=None + AllowsTransparency + Background=Transparent`
- 内容圆角半透明卡片内缩 16px——四周/四角透出桌面即分层证据
- 变量：attr 38 五档下拉（设置后读回验证）、`DwmExtendFrameIntoClientArea`
  -1/0 开关、attr 20 深色开关；状态行实时显示 HRESULT 与读回值

## 观察点

1. 材质是否出现在客户区：正常材质 / 黑块 / 无变化
2. attr 38 设置与读回是否被系统接受（hr、值一致性）
3. 扩帧 -1 对分层窗口的行为
4. attr 20 对无原生非客户区的分层窗口是否有效果

## 结论（实测 Win11 build 26100）

- **分层窗口也能用材质，且不依赖玻璃帧扩展**：attr 38 设置与读回均被
  系统接受，材质直接铺满窗口矩形；`DwmExtendFrameIntoClientArea` -1/0
  无任何变化（分层窗口不走玻璃帧管线）
- 材质以窗口矩形为界（四边直角）：圆角内容的透明外角不开材质时透出
  桌面（分层正常），开材质后被材质填充；内容半透明区同样透出材质
- 内容范围外的材质**可见但不可交互**——命中测试仍按分层 alpha，
  鼠标穿透
- 适用性：**纯直角贴边的无边框窗口表现正常**（材质即窗口底）；
  自绘圆角/内缩边距的窗口才有「材质直角化 + 命中不一致」的视觉破损
- AllowsTransparency 路线的实际代价：强绑定 WindowStyle=None（无边框）、
  分层渲染性能较差
- 后续实验：DwmExtendFrameIntoClientArea 与 AllowsTransparency 两种
  透明路线的对比（渲染路径/性能/命中行为）

对主线的影响：`Docs/dwm-appearance.md` 已按本结论回填。
