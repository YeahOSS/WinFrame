# WinFrame

Windows 窗口 chrome 库（WPF）：无边框、自定义标题栏、背景材质、全屏。

| 目录 | 说明 |
| --- | --- |
| `WinFrame/` | 库（net30 / net6.0-windows / net8.0-windows） |
| `WinFrame.Demo/` | 演示项目：每个特性一个开关页 |
| `WinFrame.Tests/` | 单元测试 |
| `Labs/` | 独立实验、探针与版本相关特性测试 |
| `Docs/` | 文档（平铺，一篇一主题） |

```bash
MSBuild WinFrame.slnx -restore    # 构建（需 VS MSBuild：net30 参考程序集只有它能解析）
vstest.console WinFrame.Tests\bin\Debug\net8.0-windows\WinFrame.Tests.dll
```
