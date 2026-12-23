using System;
using System.Runtime.InteropServices;

namespace WinFrame.Labs.NativeFlash
{
    // 纯 Win32 对照窗（无 WPF 渲染参与）：复刻库场景的
    // 「创建（CW_USEDEFAULT 位置 + 系统默认尺寸）→ 修正到终位（含尺寸）→ 显示」
    // 链路，用于判定「打开时左上角闪一帧」是否 WPF 特有：
    //   - 原生支任意延迟都闪 → 系统/DWM 行为，与 WPF 无关；
    //   - 原生支短延迟闪、长延迟不闪 → 存在「修正→显示」最小间隔阈值；
    //   - 原生支从不闪 → WPF 渲染/合成管线特有。
    internal static class NativeFlashWindow
    {
        private const uint CW_USEDEFAULT = 0x80000000;
        private const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const int SW_SHOW = 5;
        private const uint WM_CLOSE = 0x0010;

        // 终位（主屏内固定点，远离 CW_USEDEFAULT 层叠位）与终尺寸（同 Demo 对话框）
        private const int TargetX = 650;
        private const int TargetY = 380;
        private const int TargetWidth = 575;
        private const int TargetHeight = 375;

        private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        // 实测：WNDCLASS 版注册返回原子成功、但 CreateWindowEx 报 1407
        //（CLASS_NOT_FOUND）——WNDCLASSEX + RegisterClassEx 正常，保持本写法
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEX
        {
            public uint cbSize;
            public uint style;
            public WndProcDelegate lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string lpszMenuName;
            public string lpszClassName;
            public IntPtr hIconSm;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName,
            uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", EntryPoint = "DefWindowProcW", ExactSpelling = true)]
        private static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetModuleHandle(string module);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateSolidBrush(int color);

        private const string ClassName = "WFLabNativeFlash";
        private static WndProcDelegate _proc;   // 防 GC：窗口过程委托须常驻

        private static void EnsureClass()
        {
            if (_proc != null) return;
            _proc = StaticWndProc;
            var wc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf(typeof(WNDCLASSEX)),
                lpfnWndProc = _proc,
                hInstance = GetModuleHandle(null),
                // 暗色底（COLORREF 0x00202020 → RGB(32,32,32)）：系统按类背景擦除，
                // 与 Demo 暗色观感一致——「未渲染内容」形态可直接比对
                hbrBackground = CreateSolidBrush(0x00202020),
                lpszClassName = ClassName,
            };
            RegisterClassEx(ref wc);
        }

        private static IntPtr StaticWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == WM_CLOSE)
            {
                DestroyWindow(hWnd);
                return IntPtr.Zero;
            }
            return DefWindowProc(hWnd, msg, wParam, lParam);
        }

        // 创建：CW_USEDEFAULT 位置 + 系统默认尺寸（同 WPF 创建行为），随后修正
        // 到终位（含尺寸变更，复刻 OnSourceInitialized 的启动定位修正）
        public static IntPtr Create()
        {
            EnsureClass();
            IntPtr h = CreateWindowEx(0, ClassName, "NativeFlash", WS_OVERLAPPEDWINDOW,
                unchecked((int)CW_USEDEFAULT), unchecked((int)CW_USEDEFAULT),
                unchecked((int)CW_USEDEFAULT), unchecked((int)CW_USEDEFAULT),
                IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
            if (h != IntPtr.Zero)
            {
                SetWindowPos(h, IntPtr.Zero, TargetX, TargetY, TargetWidth, TargetHeight,
                    SWP_NOZORDER | SWP_NOACTIVATE);
            }
            return h;
        }

        // 一步式：以终位 + 终尺寸直接创建（不经过「CW_USEDEFAULT → 修正」两段式）。
        // 多数程序即以目标几何直接创建窗口——若一支不闪而两段式闪，则闪现源于
        // 「创建位置与最终位置不一致」再被修正的路径本身
        public static IntPtr CreateAtTarget()
        {
            EnsureClass();
            return CreateWindowEx(0, ClassName, "NativeFlash", WS_OVERLAPPEDWINDOW,
                TargetX, TargetY, TargetWidth, TargetHeight,
                IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
        }

        public static void Show(IntPtr hWnd) => ShowWindow(hWnd, SW_SHOW);

        public static void Destroy(IntPtr hWnd) => DestroyWindow(hWnd);
    }
}
