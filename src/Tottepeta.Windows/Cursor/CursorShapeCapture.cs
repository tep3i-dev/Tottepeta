using System.Runtime.InteropServices;
using Tottepeta.Core.Capture;
using Tottepeta.Core.Cursor;
using Tottepeta.Windows.Interop;

namespace Tottepeta.Windows.Cursor;

/// <summary>
/// HCURSOR をストレートアルファの BGRA に変換する。
/// 黒地と白地の両方に描いた差分からアルファを求めるので、アルファ付きカラーカーソルと白黒カーソルの両方を扱える。
/// </summary>
public static class CursorShapeCapture
{
    [DllImport("user32.dll")] private static extern nint LoadCursorW(nint instance, nint name);

    /// <summary>標準の矢印カーソル（検証用）。</summary>
    public static CursorShape? CaptureStandardArrow() => Capture(LoadCursorW(0, 32512), 1);

    public static CursorShape? Capture(nint hCursor, int id)
    {
        if (hCursor == 0 || !Native.GetIconInfo(hCursor, out var ii)) return null;
        try
        {
            if (Native.GetObjectW(ii.hbmMask, Marshal.SizeOf<Native.BITMAP>(), out var mask) == 0) return null;
            int w = mask.bmWidth;
            // 白黒カーソルのマスクは AND と XOR を縦に重ねた2倍の高さ。
            int h = ii.hbmColor == 0 ? mask.bmHeight / 2 : mask.bmHeight;
            if (w <= 0 || h <= 0 || w > 256 || h > 256) return null;

            var onBlack = Render(hCursor, w, h, 0x00);
            var onWhite = Render(hCursor, w, h, 0xFF);
            if (onBlack is null || onWhite is null) return null;

            var px = new byte[w * h * 4];
            for (int i = 0; i < px.Length; i += 4)
            {
                int diff = 0;
                for (int c = 0; c < 3; c++) diff = Math.Max(diff, onWhite[i + c] - onBlack[i + c]);
                bool inverted = onWhite[i] < onBlack[i]; // 反転表示の画素（Iビームなど）
                int a = inverted ? 255 : 255 - diff;
                if (a <= 0) continue;
                for (int c = 0; c < 3; c++)
                    px[i + c] = inverted ? (byte)0x20 : (byte)Math.Min(255, onBlack[i + c] * 255 / a);
                px[i + 3] = (byte)a;
            }
            return new CursorShape(id, w, h, new PixelPoint(ii.xHotspot, ii.yHotspot), px);
        }
        finally
        {
            if (ii.hbmMask != 0) Native.DeleteObject(ii.hbmMask);
            if (ii.hbmColor != 0) Native.DeleteObject(ii.hbmColor);
        }
    }

    private static unsafe byte[]? Render(nint hCursor, int w, int h, byte background)
    {
        var header = new Native.BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<Native.BITMAPINFOHEADER>(),
            biWidth = w,
            biHeight = -h, // トップダウン
            biPlanes = 1,
            biBitCount = 32,
        };
        nint dc = Native.CreateCompatibleDC(0);
        nint bmp = Native.CreateDIBSection(dc, ref header, 0, out nint bits, 0, 0);
        if (bmp == 0) { Native.DeleteDC(dc); return null; }
        nint old = Native.SelectObject(dc, bmp);
        try
        {
            var span = new Span<byte>((void*)bits, w * h * 4);
            span.Fill(background);
            if (!Native.DrawIconEx(dc, 0, 0, hCursor, w, h, 0, 0, Native.DI_NORMAL)) return null;
            Native.GdiFlush();
            return span.ToArray();
        }
        finally
        {
            Native.SelectObject(dc, old);
            Native.DeleteObject(bmp);
            Native.DeleteDC(dc);
        }
    }
}
