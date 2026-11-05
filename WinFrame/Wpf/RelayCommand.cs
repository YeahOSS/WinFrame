using System;
using System.Windows.Input;

namespace WinFrame
{
    // net30 缺无参 Action 与 Func<>（.NET 3.5 引入）：自定义委托替代，三种 TFM 通用
    internal delegate void ExecuteCallback();
    internal delegate bool CanExecuteCallback();

    // 轻量 ICommand：窗口三键命令用，委托包装无状态
    internal sealed class RelayCommand : ICommand
    {
        private readonly ExecuteCallback _execute;
        private readonly CanExecuteCallback _canExecute;

        public RelayCommand(ExecuteCallback execute, CanExecuteCallback canExecute = null)
        {
            _execute = execute;
            _canExecute = canExecute;
        }

        public event EventHandler CanExecuteChanged
        {
            add { CommandManager.RequerySuggested += value; }
            remove { CommandManager.RequerySuggested -= value; }
        }

        public bool CanExecute(object parameter)
            => _canExecute == null || _canExecute();

        public void Execute(object parameter) => _execute();
    }
}
