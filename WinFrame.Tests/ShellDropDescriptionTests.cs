using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// 拖放描述写入：DROPDESCRIPTION 结构往返（图标类型/主文案/插入
    /// 文案）、效果映射、清除语义、超长截断。
    /// </summary>
    public class ShellDropDescriptionTests
    {
        [Fact]
        public void Set_and_read_back_drop_description()
        {
            using (var data = new ShellDataObject())
            {
                Assert.True(ShellDropTarget.SetDropDescription(data,
                    System.Windows.DragDropEffects.Copy,
                    "复制到 %1", "WinFrame"));

                DROPDESCRIPTION description = Read(data);
                Assert.Equal(NativeConstants.DROPIMAGE_COPY, description.type);
                Assert.Equal("复制到 %1", description.szMessage);
                Assert.Equal("WinFrame", description.szInsert);
            }
        }

        [Fact]
        public void Effect_maps_to_image_type()
        {
            using (var data = new ShellDataObject())
            {
                ShellDropTarget.SetDropDescription(data,
                    System.Windows.DragDropEffects.Move, "移动", null);
                Assert.Equal(NativeConstants.DROPIMAGE_MOVE, Read(data).type);

                ShellDropTarget.SetDropDescription(data,
                    System.Windows.DragDropEffects.Link, "链接", null);
                Assert.Equal(NativeConstants.DROPIMAGE_LINK, Read(data).type);
            }
        }

        [Fact]
        public void Clear_writes_invalid_type()
        {
            using (var data = new ShellDataObject())
            {
                ShellDropTarget.SetDropDescription(data,
                    System.Windows.DragDropEffects.Copy, "复制", null);
                ShellDropTarget.ClearDropDescription(data);

                DROPDESCRIPTION description = Read(data);
                Assert.Equal(NativeConstants.DROPIMAGE_INVALID, description.type);
                Assert.Equal(string.Empty, description.szMessage);
            }
        }

        [Fact]
        public void Long_text_truncates_to_max_length()
        {
            using (var data = new ShellDataObject())
            {
                string message = new string('长', 300);
                ShellDropTarget.SetDropDescription(data,
                    System.Windows.DragDropEffects.Copy, message, null);

                DROPDESCRIPTION description = Read(data);
                Assert.Equal(ShellDropDescription.MaxTextLength,
                    description.szMessage.Length);
                Assert.Equal(
                    message.Substring(0, ShellDropDescription.MaxTextLength),
                    description.szMessage);
            }
        }

        private static DROPDESCRIPTION Read(ShellDataObject data)
        {
            FORMATETC format = ComFormats.Create(
                NativeConstants.CFSTR_DROPDESCRIPTION, TYMED.TYMED_HGLOBAL);
            ((IDataObject)data).GetData(ref format, out STGMEDIUM medium);
            try
            {
                byte[] bytes = ComMedium.GetBytes(ref medium);
                Assert.NotNull(bytes);
                GCHandle pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                try
                {
                    return (DROPDESCRIPTION)Marshal.PtrToStructure(
                        pinned.AddrOfPinnedObject(), typeof(DROPDESCRIPTION));
                }
                finally
                {
                    pinned.Free();
                }
            }
            finally
            {
                ComMedium.Release(ref medium);
            }
        }
    }
}
