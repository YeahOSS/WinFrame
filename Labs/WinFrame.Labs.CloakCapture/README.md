# Cloak × 防截屏捕获矩阵

探针：DWM Cloak（`DWMWA_CLOAK`）与捕获亲和（`SetWindowDisplayAffinity`）
六种组合状态下，两条捕获路径（屏幕 BitBlt / PrintWindow 全内容）分别能拿到
什么。本 Lab 是主库两个属性的数据来源与回归探针：`IsDwmCloaked`（DWM 层
隐藏）与 `CaptureProtection`（防截屏）。

> 两个属性已迁入主库（`WindowBase`）。六状态实测矩阵、语义、版本门槛与全部
> 结论统一收敛在主库文档 [Docs/window-hiding.md](../../Docs/window-hiding.md)；
> 本 README 只保留探针自身：形态、判读、操作与限制。设置路径走主库属性
> （`IsDwmCloaked` / `CaptureProtection`），Lab 自身只保留读回与 GDI 抓取。

## 形态

目标窗（纯品红 + 50ms 走时时钟，可肉眼确认抓到的是实时帧还是旧表面缓存）
+ 亮绿背板（紧贴目标窗后方，透底时 BitBlt 看到的是它）+ 主控窗（状态开关、
手动抓取、自动矩阵）。

| 轴 | 取值 |
| --- | --- |
| 状态 | Normal / Cloak / Monitor / ExcludeFromCapture / Cloak + 两种 WDA |
| 捕获 | 屏幕 BitBlt（DWM 合成结果）/ PrintWindow(PW_RENDERFULLCONTENT，窗口表面) |

判读：抓回的像素里品红 ≥8% 记「含内容」；黑 ≥85% 记「黑块」；亮绿 ≥50%
记「透底（露出背板）」；其余「无目标内容（透底/空白）」。

## 实测结果

六状态 × 双捕获路径的矩阵与全部结论见主库文档
[Docs/window-hiding.md](../../Docs/window-hiding.md)（本 Lab 为数据来源）。

## 手工验证（系统截图工具）

1. 运行 Lab，目标窗在左上、亮绿背板垫在其后、主控窗自动避让（右或下）。
2. 选 `Monitor` → Win+Shift+S 框选目标窗 → 预期黑块；窗口外侧透明边框仍
   露出背景（非 100% 黑）。
3. 选 `ExcludeFromCapture` → 同样框选 → 预期窗口区域透出亮绿背板
   （Win10 2004+；旧系统由主库降级为 Monitor，观感同 `Monitor`）。
4. 勾选 `DWM Cloak` → 目标窗从屏幕消失，截图看到的是亮绿背板；悬停任务栏
   缩略图或按 Alt+Tab，预览仍显示走时时钟（实时内容）。
5. 取消全部开关，确认目标窗恢复可见。

## 运行

- 三档 TFM 全出 exe 到 Demo 的 bin（同 TFM 目录），主 Demo
  「Labs：Cloak × 防截屏捕获矩阵」按钮启动；也可直接运行
  `WinFrame.Labs.CloakCapture.exe`。
- 无人值守（写矩阵结果到文件后退出）：
  `WinFrame.Labs.CloakCapture.exe --auto [--out <路径>]`
  缺省输出 `%TEMP%\WinFrame.Labs.CloakCapture.result.txt`。

## 已知限制

| 项 | 说明 |
| --- | --- |
| 屏幕 BitBlt 受遮挡影响 | 矩阵运行期间目标窗置顶且勿被其他窗口覆盖，否则抓到的是遮挡物（透底时也可能挡在背板前） |
| PrintWindow 区分不出两种 WDA | 两者均为黑块 100%；差异看屏幕 BitBlt（Monitor 黑窗本体 / Exclude 透底） |
| 分层窗口未覆盖 | `AllowsTransparency=true` 的窗口在 Win10 2004 前不支持 EXCLUDE；目标窗为非分层 |
| 设置结果确认 | 界面状态栏显示 `GetWindowDisplayAffinity` / `DWMWA_CLOAKED` 读回值 |
