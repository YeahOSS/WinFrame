namespace WinFrame.Labs.WhiteFlash
{
    public partial class NativeDarkWindow
    {
        public NativeDarkWindow()
        {
            InitializeComponent();
            Latency.Attach(this);
        }
    }
}
