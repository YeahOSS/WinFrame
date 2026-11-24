using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using WinFrame.Interop;
using WinFrame.Native;
using Xunit;

namespace WinFrame.Tests
{
    /// <summary>
    /// Shell 拖放状态格式探测：缺失格式必须先经 QueryGetData 判定，
    /// 不能直接 GetData——原生 Shell 数据对象（SHCreateDataObject 的
    /// RCW）对缺失格式的 GetData 抛 COMException，而 GiveFeedback 每帧
    /// 都探测 DragWindow/IsShowingLayered，会让调试器「首次异常」刷屏。
    /// </summary>
    public class ShellDragDropTests
    {
        [Fact]
        public void Missing_format_is_probed_without_getdata()
        {
            var data = new MissingFormatDataObject();

            Assert.False(ShellDragDrop.TryGetFormatBoolean(data, "IsShowingLayered"));
            Assert.False(ShellDragDrop.TryGetIntFormat(data, "DragWindow", out _));

            Assert.Equal(2, data.QueryGetDataCalls);
            Assert.Equal(0, data.GetDataCalls);
        }

        private sealed class MissingFormatDataObject : IDataObject
        {
            public int QueryGetDataCalls;
            public int GetDataCalls;

            public int QueryGetData(ref FORMATETC format)
            {
                QueryGetDataCalls++;
                return NativeConstants.DV_E_FORMATETC;
            }

            public void GetData(ref FORMATETC format, out STGMEDIUM medium)
            {
                GetDataCalls++;
                throw new COMException("DV_E_FORMATETC",
                    NativeConstants.DV_E_FORMATETC);
            }

            public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium)
            {
            }

            public int GetCanonicalFormatEtc(ref FORMATETC formatIn,
                out FORMATETC formatOut)
            {
                formatOut = formatIn;
                formatOut.ptd = System.IntPtr.Zero;
                return NativeConstants.DATA_S_SAMEFORMATETC;
            }

            public void SetData(ref FORMATETC formatIn, ref STGMEDIUM medium,
                bool release)
            {
            }

            public IEnumFORMATETC EnumFormatEtc(DATADIR direction)
            {
                return null;
            }

            public int DAdvise(ref FORMATETC pFormatetc, ADVF advf,
                IAdviseSink adviseSink, out int connection)
            {
                connection = 0;
                return NativeConstants.OLE_E_ADVISENOTSUPPORTED;
            }

            public void DUnadvise(int connection)
            {
            }

            public int EnumDAdvise(out IEnumSTATDATA enumAdvise)
            {
                enumAdvise = null;
                return NativeConstants.OLE_E_ADVISENOTSUPPORTED;
            }
        }
    }
}
