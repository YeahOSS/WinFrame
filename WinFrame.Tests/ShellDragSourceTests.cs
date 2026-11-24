using System;
using System.Reflection;
using System.Runtime.InteropServices.ComTypes;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using System.Windows;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// Shell 拖放源端：IDragSourceHelper2 写入 DragImageBits、
    /// WPF DataObject 的 COM 数据对象桥接（内部构造）转发到同一实例。
    /// </summary>
    public class ShellDragSourceTests
    {
        [Fact]
        public void Drag_source_helper_writes_drag_image_bits()
        {
            StaTestRunner.Run(() =>
            {
                var data = new ShellDataObject();
                data.SetFileDrop(new[] { @"C:\a.txt" });

                IDragSourceHelper2 helper = ShellDragDrop.TryCreateDragSourceHelper();
                // helper 创建在临时 STA 线程上偶发失败（见 ShellDropTargetTests
                // 同款注释），失败时重跑即可
                Assert.True(helper != null,
                    "drag source helper 未创建；公寓=" + StaTestRunner.Apartment());

                nint hbmp = DragImageBitmap.Create(2, 2, new byte[16]);
                Assert.NotEqual(0, hbmp);

                bool transferred = false;
                try
                {
                    var info = new SHDRAGIMAGE
                    {
                        sizeDragImage = new SIZE { cx = 2, cy = 2 },
                        hbmpDragImage = hbmp,
                        crColorKey = unchecked((int)0xFFFFFFFF),
                    };
                    helper.SetFlags(NativeConstants.DSH_ALLOWDROPDESCRIPTIONTEXT);
                    int hr = helper.InitializeFromBitmap(ref info, data);
                    Assert.True(hr >= 0, "InitializeFromBitmap 失败：0x" + hr.ToString("X8"));
                    transferred = true;   // 成功后 HBITMAP 所有权转移给 helper
                }
                finally
                {
                    if (!transferred) NativeMethods.DeleteObject(hbmp);
                }

                FORMATETC fetc = ComFormats.Create(
                    NativeConstants.CFSTR_DRAGIMAGEBITS, TYMED.TYMED_HGLOBAL);
                Assert.Equal(NativeConstants.S_OK,
                    ((ComDataObject)data).QueryGetData(ref fetc));
            });
        }

        [Fact]
        public void Wpf_data_object_bridges_to_com_instance()
        {
            StaTestRunner.Run(() =>
            {
                var shell = new ShellDataObject();
                shell.SetFileDrop(new[] { @"C:\a.txt", @"C:\b.txt" });

                // WPF 把 COM 数据对象包成 WPF DataObject 的入口是 internal
                // 构造；生产代码（ShellDragSource）与测试依赖同一入口
                ConstructorInfo constructor = typeof(DataObject).GetConstructor(
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(ComDataObject) },
                    null);
                Assert.NotNull(constructor);

                var wpf = (DataObject)constructor.Invoke(new object[] { shell });
                Assert.True(wpf.GetDataPresent("FileDrop"));
                Assert.Equal(new[] { @"C:\a.txt", @"C:\b.txt" },
                    (string[])wpf.GetData("FileDrop"));
            });
        }
    }
}
