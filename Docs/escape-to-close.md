# ESC 关闭模态窗（CloseOnEscape）

WPF 没有「ESC 直接关闭模态窗口」的原生行为——模态窗按 ESC 只在窗口内有
取消按钮时有效。`CloseOnEscape`（默认 false）补上缺口：`ShowDialog` 打开
的窗口按 ESC 等价「取消」（`DialogResult=false` 并关闭）。

## WPF 原生通道：ESC 是取消按钮的访问键

`Button.IsCancel=true` 会把 ESC 控制字符（`\x1B`）注册为该按钮的访问键
（`AccessKeyManager.Register`），按键时由 AccessKeyManager 在输入路由末端
激活按钮：

```
ESC 按下
  └─ WPF 输入路由（焦点元素 → 祖先；控件先处理并标记则到此为止）
       └─ PostProcessInput：AccessKeyManager 匹配 \x1B 访问键
            └─ IsCancel 按钮 Click → DialogCancelCommand
                 └─ if (以 ShowDialog 打开) DialogResult = false → 关闭
```

要点：

- **没有取消按钮 = 什么都不发生**（缺口所在，也是本开关的存在理由）。
- 匹配筛「启用且可见」的按钮；被控件吃掉的 ESC（下拉、编辑框）不会到按钮。
- 非模态窗口里按钮仍会被 ESC 激活，但 `DialogResult` 门控使窗口不关——
  是否关闭取决于按钮 Click 业务，非模态的 ESC 归内容层。

## 让位链

`CloseOnEscape` 的命令只在「没人更优先」时才动手，自外向内：

| 优先级 | 消费方 | 行为 |
| --- | --- | --- |
| 1 | 消费者自己的 ESC 绑定 | 照常执行（实例绑定先于库的类绑定匹配，天然优先） |
| 2 | 帮助模式 | ESC 先退帮助模式（库让路不吃键，消息落到 WndProc 帮助分支） |
| 3 | 窗口内启用的 IsCancel 按钮 | WPF 原生通道激活按钮，Click 业务与 DialogResult 均由原生路径完成 |
| 4 | `CloseOnEscape` 命令 | `DialogResult = false` 并关闭 |
| — | 非模态窗口 / 开关关闭 | 完全不介入，ESC 照常走其他手势（如全屏退出） |

上表第 1~3 级与「不介入」都是同一实现：命令 `CanExecute=false` +
`ContinueRouting=true`（不吃键、不阻断后续），仅「开关开启 + 模态 + 无取消
按钮」才接管。库绑定挂在**类**上（`RegisterClassInputBinding`，静态一次
注册，不占窗口实例集合），让位与开关语义全部由 CanExecute 表达。

> 让位必须用 `ContinueRouting`：命令手势一旦匹配，即便 `CanExecute=false`
> 输入也会被标记 Handled（命令系统语义），ESC 会被静默吞掉——命令不执行、
> 按钮也收不到，等于白按。

## 用法

```xml
<wf:SystemWindow CloseOnEscape="True" ... />
```

```csharp
var dialog = new SystemWindow { CloseOnEscape = true };
dialog.ShowDialog();   // ESC = 取消（返回 false）
```

- 绑定为类级静态注册（库窗口共享，不占实例集合）；开关只决定 CanExecute
  闸，关闭时不介入、连键都不吃。不依赖句柄，XAML 预设即生效。
- **有取消按钮的对话框首选原生方案**：`IsCancel="True"` 按钮已经是完整的
  ESC 取消通道，不需要本开关；本开关用于没有取消按钮的模态窗（消息框式）。
- Demo 对照：模态对话框内取消按钮演示按钮优先，内层模态（无按钮）演示兜底。

## 语义边界

- **仅模态**：非模态窗口不介入——ESC 在非模态窗口是内容层的地盘（全屏退出、
  取消编辑、收起下拉）。个别窗口（图片查看器之类）需要 ESC 关闭时，自行绑
  `SystemCommands.CloseWindowCommand` 一行即可。
- **与消费者 ESC 绑定**：手势匹配**实例绑定先于类绑定**——消费者自己的 ESC
  绑定天然优先、把键消费掉则库不动作；反过来，消费者绑定 `CanExecute=false`
  且未 ContinueRouting 时 ESC 会被它吞掉（手势语义如此）。别在同一窗口既开
  开关又自绑 ESC 关闭。
- **返回值**：ESC 关闭的窗口 `ShowDialog` 返回 false；WPF 对未设 DialogResult
  的模态窗也在关闭时收敛为 false——返回值区分不出「ESC 取消」与「点 X 关闭」，
  需要区分时自设标志位。

## 测试锚点

`CloseOnEscapeTests`（发键走真实输入路径：PostMessage 经 Dispatcher 泵，
`SendMessage` 直发不进 WPF 键盘路由）：

| 用例 | 锚定 |
| --- | --- |
| 无取消按钮 | ESC 关闭模态窗（库兜底） |
| 有取消按钮 | ESC 激活按钮（按钮优先让位） |
| 非模态 | ESC 不关窗且未被库吃键（消费者绑定照常执行） |
| 默认关闭 | 与 WPF 原生一致：不关窗 |
| 帮助模式 | 第一次 ESC 退帮助模式、第二次 ESC 关窗 |
