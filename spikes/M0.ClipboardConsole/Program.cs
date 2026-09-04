using System.Runtime.InteropServices;
using System.Text;

namespace M0.ClipboardConsole;

// M0 スパイク: CF_HDROP でのクリップボードファイルコピー検証。
// 原仕様書 §5.4「クリップボードへは CF_HDROP 形式でファイル参照を入れる。
// Teams・Outlook・エクスプローラで貼付できること」の技術検証。
//
// WPF/WinForms の Clipboard クラスを使わず生の Win32 で確認しているのは、
// 本実装 (IClipboardFileWriter) を Tottepeta.Windows に置く際に
// UI フレームワーク依存を持ち込まずに済むかを見るため。
internal static class Program
{
    // 使い方: M0.ClipboardConsole.exe [コピーしたいファイルのパス]
    // 引数省略時は隣に検証用のテキストファイルを作ってそれをコピーする。
    [STAThread]
    private static int Main(string[] args)
    {
        Console.WriteLine("=== M0 spike: CF_HDROP clipboard file copy ===");

        string path;
        if (args.Length > 0)
        {
            path = Path.GetFullPath(args[0]);
            if (!File.Exists(path))
            {
                Console.Error.WriteLine($"File not found: {path}");
                return 1;
            }
        }
        else
        {
            path = Path.Combine(AppContext.BaseDirectory, "clipboard-spike-sample.txt");
            File.WriteAllText(path, $"Tottepeta CF_HDROP spike / {DateTime.Now:O}{Environment.NewLine}");
            Console.WriteLine("No argument given. Created a sample file to copy.");
        }

        Console.WriteLine($"Target: {path}");

        SetClipboardFiles(new[] { path });
        Console.WriteLine("SetClipboardData(CF_HDROP) + Preferred DropEffect(Copy) succeeded.");

        // 書き込んだ内容を読み戻して自己検証する。
        // (手作業の貼付確認より前に、フォーマット自体が壊れていないことを機械的に確かめる)
        Console.WriteLine();
        Console.WriteLine("--- Read back from clipboard ---");
        foreach (string readBack in ReadClipboardFiles())
        {
            Console.WriteLine($"  DragQueryFile: {readBack}");
        }

        Console.WriteLine();
        Console.WriteLine("Verify manually (the clipboard content survives this process exiting):");
        Console.WriteLine("  1. Explorer: Ctrl+V in another folder -> the file is duplicated");
        Console.WriteLine("  2. Teams: paste into a chat message input -> shows up as an attachment");
        Console.WriteLine("  3. Outlook: paste into a mail body -> becomes an attachment");
        return 0;
    }

    private static void SetClipboardFiles(IReadOnlyList<string> paths)
    {
        OpenClipboardWithRetry();
        try
        {
            if (!EmptyClipboard())
            {
                throw new InvalidOperationException(
                    $"EmptyClipboard failed. Win32Error={Marshal.GetLastWin32Error()}");
            }

            // SetClipboardData に成功した HGLOBAL の所有権はクリップボード側へ移る。
            // 呼び出し側で GlobalFree してはいけない。失敗した場合のみ自分で解放する。
            // 所有権が移るため、このプロセスが終了してもクリップボードの内容は残る。
            SetClipboardHandle(CF_HDROP, BuildDropFiles(paths));
            SetClipboardHandle(GetPreferredDropEffectFormat(), BuildPreferredDropEffect());
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static IReadOnlyList<string> ReadClipboardFiles()
    {
        var result = new List<string>();

        OpenClipboardWithRetry();
        try
        {
            IntPtr handle = GetClipboardData(CF_HDROP);
            if (handle == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    $"GetClipboardData(CF_HDROP) returned NULL. Win32Error={Marshal.GetLastWin32Error()}");
            }

            uint count = DragQueryFile(handle, 0xFFFFFFFF, null, 0);
            var buffer = new StringBuilder(260);
            for (uint i = 0; i < count; i++)
            {
                buffer.Clear();
                buffer.EnsureCapacity((int)DragQueryFile(handle, i, null, 0) + 1);
                DragQueryFile(handle, i, buffer, (uint)buffer.Capacity);
                result.Add(buffer.ToString());
            }
        }
        finally
        {
            CloseClipboard();
        }

        return result;
    }

    // クリップボードは他プロセスが握っていると開けないことがあるため数回リトライする。
    // (Explorer や Office が一瞬握るケースが実際にある)
    private static void OpenClipboardWithRetry()
    {
        const int retryCount = 10;
        for (int attempt = 1; ; attempt++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                return;
            }

            if (attempt >= retryCount)
            {
                throw new InvalidOperationException(
                    $"OpenClipboard failed after {retryCount} attempts. " +
                    $"Win32Error={Marshal.GetLastWin32Error()}");
            }

            Thread.Sleep(50);
        }
    }

    private static void SetClipboardHandle(uint format, IntPtr handle)
    {
        if (SetClipboardData(format, handle) == IntPtr.Zero)
        {
            int error = Marshal.GetLastWin32Error();
            GlobalFree(handle);
            throw new InvalidOperationException($"SetClipboardData(format={format}) failed. Win32Error={error}");
        }
    }

    // DROPFILES 構造体 + ファイルパス列。
    // パス列は WCHAR で、各パスが null 終端、さらに全体の末尾にもう1つ null を置く
    // (ダブル null 終端)。ここを1つにすると貼付側が最後のパスを取りこぼす。
    private static IntPtr BuildDropFiles(IReadOnlyList<string> paths)
    {
        var pathBlock = new StringBuilder();
        foreach (string path in paths)
        {
            pathBlock.Append(path).Append('\0');
        }

        pathBlock.Append('\0');

        byte[] pathBytes = Encoding.Unicode.GetBytes(pathBlock.ToString());
        int structSize = Marshal.SizeOf<DROPFILES>();

        IntPtr handle = GlobalAllocChecked(structSize + pathBytes.Length, nameof(DROPFILES));
        IntPtr locked = GlobalLockChecked(handle, nameof(DROPFILES));
        try
        {
            var dropFiles = new DROPFILES
            {
                pFiles = (uint)structSize, // パス列の開始オフセット
                ptX = 0,
                ptY = 0,
                fNC = 0,
                fWide = 1, // Unicode パスであることの宣言。0 だと ANSI 扱いで文字化けする
            };
            Marshal.StructureToPtr(dropFiles, locked, false);
            Marshal.Copy(pathBytes, 0, locked + structSize, pathBytes.Length);
        }
        finally
        {
            GlobalUnlock(handle);
        }

        return handle;
    }

    // "Preferred DropEffect" = DROPEFFECT_COPY。
    // これを入れないと貼付先によっては「移動」と解釈され、元ファイル (= ユーザーの
    // 保存した録画ファイル) が消える危険がある。
    private static IntPtr BuildPreferredDropEffect()
    {
        IntPtr handle = GlobalAllocChecked(sizeof(uint), "Preferred DropEffect");
        IntPtr locked = GlobalLockChecked(handle, "Preferred DropEffect");
        try
        {
            Marshal.WriteInt32(locked, (int)DROPEFFECT_COPY);
        }
        finally
        {
            GlobalUnlock(handle);
        }

        return handle;
    }

    private static uint GetPreferredDropEffectFormat()
    {
        uint format = RegisterClipboardFormat("Preferred DropEffect");
        if (format == 0)
        {
            throw new InvalidOperationException(
                $"RegisterClipboardFormat failed. Win32Error={Marshal.GetLastWin32Error()}");
        }

        return format;
    }

    private static IntPtr GlobalAllocChecked(int size, string what)
    {
        IntPtr handle = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)size);
        if (handle == IntPtr.Zero)
        {
            throw new OutOfMemoryException($"GlobalAlloc failed for {what}.");
        }

        return handle;
    }

    private static IntPtr GlobalLockChecked(IntPtr handle, string what)
    {
        IntPtr locked = GlobalLock(handle);
        if (locked == IntPtr.Zero)
        {
            GlobalFree(handle);
            throw new InvalidOperationException($"GlobalLock failed for {what}.");
        }

        return locked;
    }

    private const uint CF_HDROP = 15;
    private const uint GMEM_MOVEABLE = 0x0002;
    private const uint DROPEFFECT_COPY = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DROPFILES
    {
        public uint pFiles;
        public int ptX;
        public int ptY;
        public int fNC;
        public int fWide;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint uFormat);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string lpszFormat);

    [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFile(IntPtr hDrop, uint iFile, StringBuilder? lpszFile, uint cch);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);
}
