using System.Runtime.InteropServices;
using Tottepeta.Core.Localization;
using Tottepeta.Core.Platform;
using Tottepeta.Windows.Interop;

namespace Tottepeta.Windows.Shell;

/// <summary>
/// ファイル参照を CF_HDROP でクリップボードへ入れる。エクスプローラ・Teams・Outlook へそのまま貼り付けられる形式。
/// </summary>
public sealed class ClipboardFileWriter : IClipboardFileWriter
{
    private const int DROPEFFECT_COPY = 1;

    public void CopyFile(string path)
    {
        string full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new FileNotFoundException(Strings.Clipboard_FileNotFound, full);

        nint hDrop = CreateHDrop(full);
        nint hEffect = CreateDword(DROPEFFECT_COPY);
        try
        {
            OpenWithRetry();
            try
            {
                if (!Native.EmptyClipboard()) throw new InvalidOperationException(Strings.Clipboard_EmptyFailed);
                if (Native.SetClipboardData(Native.CF_HDROP, hDrop) == 0) throw new InvalidOperationException(Strings.Clipboard_SetFailed);
                hDrop = 0; // 所有権はクリップボードへ移った
                // 貼り付け先が「移動」ではなく「コピー」として扱うように。
                uint effectFormat = Native.RegisterClipboardFormatW("Preferred DropEffect");
                if (Native.SetClipboardData(effectFormat, hEffect) != 0) hEffect = 0;
            }
            finally
            {
                Native.CloseClipboard();
            }
        }
        finally
        {
            if (hDrop != 0) Native.GlobalFree(hDrop);
            if (hEffect != 0) Native.GlobalFree(hEffect);
        }
    }

    private static void OpenWithRetry()
    {
        // 他プロセスが一時的に開いていることがあるため、短く再試行する。
        for (int i = 0; i < 10; i++)
        {
            if (Native.OpenClipboard(0)) return;
            Thread.Sleep(30);
        }
        throw new InvalidOperationException(Strings.Clipboard_Busy);
    }

    /// <summary>DROPFILES 構造体 + ダブルヌル終端のワイド文字列リスト。</summary>
    private static nint CreateHDrop(string path)
    {
        const int dropFilesSize = 20; // DWORD pFiles; POINT pt; BOOL fNC; BOOL fWide;
        byte[] chars = System.Text.Encoding.Unicode.GetBytes(path + "\0\0");
        nint mem = Native.GlobalAlloc(Native.GMEM_MOVEABLE | Native.GMEM_ZEROINIT, (nuint)(dropFilesSize + chars.Length));
        if (mem == 0) throw new OutOfMemoryException();

        nint p = Native.GlobalLock(mem);
        try
        {
            Marshal.WriteInt32(p, 0, dropFilesSize); // pFiles
            Marshal.WriteInt32(p, 16, 1);            // fWide
            Marshal.Copy(chars, 0, p + dropFilesSize, chars.Length);
        }
        finally
        {
            Native.GlobalUnlock(mem);
        }
        return mem;
    }

    private static nint CreateDword(int value)
    {
        nint mem = Native.GlobalAlloc(Native.GMEM_MOVEABLE | Native.GMEM_ZEROINIT, 4);
        if (mem == 0) throw new OutOfMemoryException();
        Marshal.WriteInt32(Native.GlobalLock(mem), value);
        Native.GlobalUnlock(mem);
        return mem;
    }
}
