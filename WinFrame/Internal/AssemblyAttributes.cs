using System.Runtime.CompilerServices;

// 库 API 默认 internal；测试程序集需要触达 internal 层验证互操作行为
[assembly: InternalsVisibleTo("WinFrame.Tests")]
