# net30 工具链

## 决策 1：构建/测试走 VS 工具链，不用 dotnet CLI

**net30 参考程序集解析**：`Microsoft.NETFramework.ReferenceAssemblies` 不覆盖 net30；v3.0 是老布局（`Reference Assemblies\Microsoft\Framework\v3.0`，不在 `.NETFramework` 子目录）。dotnet SDK 报 MSB3644，VS MSBuild 能解析。`FrameworkPathOverride` 绕行实测无效（MSB3644 在校验阶段即失败，不咨询该属性）。

**两套工具不混用**：dotnet SDK 与 VS MSBuild 对同一 `obj/` 的中间产物互不兼容，交替构建会互相覆写、触发文件列表与 props 解析错误（实测 MSB3541 / MSB4024）。因此：

| 操作 | 工具 |
| --- | --- |
| 构建（三档 TFM 一把过） | `MSBuild.exe WinFrame.slnx -restore` |
| 测试 | `vstest.console.exe <测试dll>`（VS 自带） |
| dotnet CLI | **不用于构建与测试** |

## 决策 2：net30 档零 polyfill 依赖

net30 缺的是 .NET 3.5 起进入 BCL 的类型：无参 `Action`、`Func<>` 等。库内不引 polyfill 包，按需自定义委托替代（如 `RelayCommand` 的 `ExecuteCallback`/`CanExecuteCallback`）；net30 原生已有 `Action<T>`、`Predicate<T>` 等 2.0 类型，可直接使用。

**边界**：依赖新运行时指令/结构的（Span、System.Memory）net30 同样没有，仍禁。
