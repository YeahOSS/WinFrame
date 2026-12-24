# CLAUDE.md

## TFM

net30;net6.0-windows;net8.0-windows。

- SDK 用 `Microsoft.NET.Sdk.WindowsDesktop` + `UseWPF`。
- 构建与测试走 VS 工具链，dotnet CLI 不混用（两套工具混写 obj 会互相破坏）：`MSBuild WinFrame.slnx -restore` 三档 TFM 一把过；测试用 `vstest.console.exe WinFrame.Tests\bin\Debug\net8.0-windows\WinFrame.Tests.dll`。
- 测试框架不支持 net30：net30 靠编译即验证（API 面不符直接编译失败）。

## 编码

- net30 不引 polyfill：缺的类型（无参 `Action`、`Func<>`）用自定义委托替代（见 `RelayCommand`）。
- 库内部分层 `Interop/`（P/Invoke）→ `Native/`（HWND 级，不引用 WPF 类型）→ `Wpf/`（WPF），单向依赖。
- 代码注释用中性表述：不写「本机」「开发机」等指代当前机器的字样，写实测平台与版本（如「Win10 19044 实测」）或「对照实测」「测试环境」。

## 测试

- 只测行为与契约。不加常量镜像（断言值就写在代码/模板里）、框架自身行为
  （WPF 属性往返、隐式 Style 合并）、无断言 smoke。
- 默认值仅在「非 CLR 零值且无行为测试兜底」时锚定；false/0/枚举零值不测。
- 外部真值锚定保留：Win32 结构布局、枚举值、实测反直觉行为。

## 文档
- 内容全面但不啰嗦，多用图表。

## 提交

- 一特性一提交 = 代码 + Demo 开关 + 测试 + 对应文档（`Docs/` 平铺，一篇一主题）。
- 每提交后暂停，人工审核通过再做下一个。
- 提交前：三档 TFM 编译全绿。
