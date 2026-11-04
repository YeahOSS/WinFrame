# ChromeWindow

自绘 chrome 窗口。不使用 WindowChrome（System.Windows.Shell 自 .NET 4.5 起，
net30 目标没有），原生标题栏由自绘标题栏替代，非客户区命中与 resize 帧经
WndProc 接管。能力分批落地：原生 chrome 移除（含 NC 几何接管）→ 命中测试
→ DWM 框架与区域 → 自绘标题栏。NC 内缩双策略（IsResizeFrameInClient，
SystemWindow 同享）延后；全屏是基座能力，SystemWindow 同享。

## 系统菜单策略（已随原生 chrome 移除落地）

**移除**：WTNCA_NOSYSMENU 与 NODRAWCAPTION/NODRAWICON 同一调用（见
手段表），主题引擎不显示原生系统菜单（Alt+Space 等键盘路径未实测）。
原生系统菜单影响 Snap Layout 与标题栏材质（消费侧实测）。后续计划
支持菜单自定义——获取原生菜单文本与命令、插入新菜单项、由调用方
主题自绘，届时不走原生菜单渲染。

## 原生 chrome 移除

| 手段 | 作用 |
| --- | --- |
| SetWindowThemeAttribute(WTA_NONCLIENT, NODRAWCAPTION/NODRAWICON/NOSYSMENU) | 主题引擎不画原生标题栏内容（文字/图标）且不显示原生系统菜单 |
| 吞 WM_NCPAINT（Win10）/ WM_NCUAHDRAWCAPTION / WM_NCUAHDRAWFRAME | 主题/DWM 在 NC 带的残余绘制不落屏（Win11 NCPAINT 不动，默认路径无害） |
| WM_NCACTIVATE lParam=-1 转 DefWindowProc | 防激活切换画经典蓝框（Win10 实测 lParam=0 会闪） |
| Win10：剥 WS_DLGFRAME | 消白头条/对话框粗边框（保留 WS_BORDER）；Win11 DWM 不看这套样式，不动 |
| Win10：NoResize 补 WS_THICKFRAME | DWM 阴影依据（Win10 只为带 thickframe 的窗口画阴影） |
| WM_NCCALCSIZE 四边内缩（恒接管，不走 DefWindowProc） | 标题栏**空间**移除：默认处理按 WS_CAPTION 留顶带，接管后客户区顶到窗口顶（Win11）/顶 1px（Win10）；左右底内缩出隐形 resize 边框（系统边框+padding 厚度，DPI 感知）。返回 0 不用 WVR_\*（防主题/解锁切换整窗重绘致内容瞬移一帧，消费侧实测） |

主题属性抑制只挡绘制、不动框架合成，Win10 残留的框架白条由样式修正处理；
标题栏空间由 NCCALCSIZE 收掉（绘制+空间合起来才是完整的 chrome 移除）。

NC 几何细节（system 模式恒定，双策略延后）：

- Resize：四边内缩隐形边框；顶带=最大化 ? 系统边框高 :（Win11 ? 0 : 1px）。
  最大化矩形保持系统默认（外悬出屏幕一圈边框厚），内缩恰使客户区对齐
  工作区；Win10 最大化零内缩（矩形即工作区，内缩反而露白条）。外悬带的
  视觉收口在「DWM 框架与区域」包（zoomed 区域裁剪）处理。
- NoResize：顶 1px 锚（Win10 四边 1px）——DWM 阴影/圆角锚定带，带内
  绘制由 NC 绘制吞掉兜底。

### 拖拽内容抖动防护

拖动窗口时内容抖动/闪烁是无边框窗口经典坑（dotnet/wpf#3193，
`WindowChrome` 同源缺陷：拖动中位置在两个 NCCALCSIZE 结果间振荡，
观感=内容朝左上抖后还原）。解决方法三条，都是 NC 几何纪律：

1. **保留非客户区锚**：完全零内缩（客户区=窗口矩形）时系统把窗口按
   纯客户区处理，移动走「BitBlt 滚动客户区」而非整窗移动，拖动即闪
   （实测零内缩方案会回归拖拽闪烁/resize 残影，勿用）。Win10 顶 1px
   锚保留此职能；Win11 零顶锚不踩此坑——顶带命中由顶边 HTTOP 补偿带
   +标题栏命中分发接管，光标不会「瞬间落入客户区」触发误分类重算
   （即 #3193 里 1px 顶锚措施的等效职能）。
2. **NCCALCSIZE 双分支一致**（#3193 核心）：`wParam=TRUE`（命中测试）
   与 `wParam=FALSE`（WPF 布局查询）必须返回同一客户矩形——不一致则
   窗口原点在两种计算结果间来回跳（位置振荡）。两分支同走
   ApplyNonClientInsets（rgrc0 同址）是实现基线，改几何时勿让两分支
   分叉。
3. **NC 残余绘制不进客户区**：拖动/resize 时主题边框画进客户区、画了
   又被 WPF 覆盖，来回交替也是抖动来源——NC 绘制消息吞掉（见上表）。
4. **UseLayoutRounding 的小幅抖动**（WPF 渲染层，与本节 Win32 原生的
   大幅抖动无关）：前三条是 NC 几何层的内容大幅振荡（瞬移级）；
   UseLayoutRounding 引起的是像素级取整跳变，量级与层次都不同。该
   属性 `Inherits`，设任意祖先即全树生效；Window 级全局开在 125% 缩放
   下 resize 抖动（取整随窗口尺寸亚像素连续跳变，挪到根 Content 也不
   消除——继承等价，实测）。需要它的是浮层/边框类模板根（125% 下缺它
   文字子像素发虚），就地局部开。

主题/解锁瞬移是另一条线（WVR 重绘强制所致，见上表 NCCALCSIZE 行的
「返回 0」），与拖拽抖动机理不同，勿混归因。region 纪律（交互 resize
期间不动区域，防左缘 resize 振荡）随「DWM 框架与区域」包落地。

验证：ChromeWindowTests——WTNCA 设置成功（属性只写，uxtheme 无
GetWindowThemeAttribute 导出，不可读回）、NC 绘制消息吞 smoke、
分 OS 样式断言、NCCALCSIZE 三条几何契约（标题栏空间移除/NoResize 顶锚/
最大化客户区=工作区；Win10 分支待 Win10 环境实测），32 条全绿。
