using System.Runtime.CompilerServices;
using System.Windows;

// 默认样式查找链：DefaultStyleKey 指到本程序集的 Themes/Generic.xaml
//（SDK 未自动生成本特性，缺了它 WPF 找不到 generic.baml）
[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]

// 库 API 默认 internal；测试程序集需要触达 internal 层验证互操作行为
[assembly: InternalsVisibleTo("WinFrame.Tests")]
