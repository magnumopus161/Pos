using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Pos.Core;

namespace Pos.Data;

/// <summary>
/// Renders a receipt as a 1-bit ESC/POS raster (<c>GS v 0</c>) using Windows GDI so Vietnamese
/// diacritics print accurately on any thermal printer regardless of firmware ROM code pages.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsReceiptRasterizer
{
    private const int DotsPerBand = 240;
    private const int Width58Dots = 384;
    private const int Width80Dots = 576;

    internal static byte[] Build(
        ReceiptSnapshot snapshot,
        bool isReprint = false,
        int reprintCount = 0,
        bool feedAndCut = true,
        bool openDrawer = false)
    {
        var text = Receipt.Render(snapshot, isReprint, reprintCount);
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
                        .TrimEnd('\n')
                        .Split('\n');
        if (lines.Length == 0)
        {
            lines = [" "];
        }

        var is58 = snapshot.PaperWidth <= Receipt.Width58;
        var widthDots = is58 ? Width58Dots : Width80Dots;
        var columns = is58 ? Receipt.Width58 : Receipt.Width80;

        var (pixels, heightDots) = RenderMonochromeBitmap(lines, widthDots, columns);
        return EncodeEscPosRaster(pixels, widthDots, heightDots, feedAndCut, openDrawer);
    }

    internal static byte[] EncodeEscPosRaster(
        byte[] bgraPixels,
        int widthDots,
        int heightDots,
        bool feedAndCut,
        bool openDrawer)
    {
        var widthBytes = widthDots / 8;
        var xL = (byte)(widthBytes & 0xFF);
        var xH = (byte)((widthBytes >> 8) & 0xFF);

        var output = new List<byte>(EscPos.Init.Length + widthBytes * heightDots + 64);
        output.AddRange(EscPos.Init);

        for (var yStart = 0; yStart < heightDots; yStart += DotsPerBand)
        {
            var bandHeight = Math.Min(DotsPerBand, heightDots - yStart);
            output.Add(0x1D); // GS
            output.Add((byte)'v');
            output.Add((byte)'0');
            output.Add(0); // m = 0 normal mode
            output.Add(xL);
            output.Add(xH);
            output.Add((byte)(bandHeight & 0xFF));
            output.Add((byte)((bandHeight >> 8) & 0xFF));

            for (var row = 0; row < bandHeight; row++)
            {
                var y = yStart + row;
                var rowBase = y * widthDots * 4;
                for (var byteCol = 0; byteCol < widthBytes; byteCol++)
                {
                    byte packed = 0;
                    var xBase = byteCol * 8;
                    for (var bit = 0; bit < 8; bit++)
                    {
                        var px = rowBase + (xBase + bit) * 4;
                        // Weighted luminance < 185 (out of 255) burns a black thermal dot.
                        var lum = (29 * bgraPixels[px] + 150 * bgraPixels[px + 1] + 77 * bgraPixels[px + 2]) >> 8;
                        if (lum < 185)
                        {
                            packed |= (byte)(0x80 >> bit);
                        }
                    }

                    output.Add(packed);
                }
            }
        }

        if (feedAndCut)
        {
            output.AddRange(EscPos.Feed3);
            output.AddRange(EscPos.PartialCut);
        }

        if (CashDrawerFeature.Enabled && openDrawer)
        {
            output.AddRange(EscPos.OpenDrawer);
        }

        return [.. output];
    }

    private static (byte[] BgraPixels, int HeightDots) RenderMonochromeBitmap(
        string[] lines,
        int widthDots,
        int columns)
    {
        var hdc = NativeMethods.CreateCompatibleDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero)
        {
            throw new InvalidOperationException("CreateCompatibleDC failed.");
        }

        IntPtr hFont = IntPtr.Zero;
        IntPtr oldFont = IntPtr.Zero;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;

        try
        {
            var probeString = new string('M', columns);
            var fontHeight = 22;
            NativeMethods.SIZE measured = default;

            while (fontHeight >= 12)
            {
                var candidate = CreateMonospaceFont(fontHeight);
                var prev = NativeMethods.SelectObject(hdc, candidate);
                if (hFont != IntPtr.Zero)
                {
                    NativeMethods.DeleteObject(hFont);
                }
                else
                {
                    oldFont = prev;
                }

                hFont = candidate;
                NativeMethods.GetTextExtentPoint32W(hdc, probeString, probeString.Length, out measured);
                if (measured.cx <= widthDots)
                {
                    break;
                }

                fontHeight--;
            }

            var lineHeight = Math.Max(18, measured.cy + 4);
            const int topMargin = 8;
            const int bottomMargin = 16;
            var heightDots = topMargin + lines.Length * lineHeight + bottomMargin;

            var bmi = new NativeMethods.BITMAPINFO
            {
                bmiHeader = new NativeMethods.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
                    biWidth = widthDots,
                    biHeight = -heightDots, // negative = top-down DIB
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0 // BI_RGB
                }
            };

            hBitmap = NativeMethods.CreateDIBSection(hdc, ref bmi, 0, out var bitsPtr, IntPtr.Zero, 0);
            if (hBitmap == IntPtr.Zero || bitsPtr == IntPtr.Zero)
            {
                throw new InvalidOperationException("CreateDIBSection failed.");
            }

            oldBitmap = NativeMethods.SelectObject(hdc, hBitmap);
            var totalBytes = widthDots * heightDots * 4;
            var white = new byte[totalBytes];
            Array.Fill(white, (byte)0xFF);
            Marshal.Copy(white, 0, bitsPtr, totalBytes);

            NativeMethods.SetBkMode(hdc, NativeMethods.TRANSPARENT);
            NativeMethods.SetTextColor(hdc, 0x00000000);

            var y = topMargin;
            foreach (var line in lines)
            {
                if (!string.IsNullOrEmpty(line))
                {
                    NativeMethods.TextOutW(hdc, 0, y, line, line.Length);
                }

                y += lineHeight;
            }

            NativeMethods.GdiFlush();
            var pixels = new byte[totalBytes];
            Marshal.Copy(bitsPtr, pixels, 0, totalBytes);
            return (pixels, heightDots);
        }
        finally
        {
            if (oldBitmap != IntPtr.Zero)
            {
                NativeMethods.SelectObject(hdc, oldBitmap);
            }

            if (hBitmap != IntPtr.Zero)
            {
                NativeMethods.DeleteObject(hBitmap);
            }

            if (oldFont != IntPtr.Zero)
            {
                NativeMethods.SelectObject(hdc, oldFont);
            }

            if (hFont != IntPtr.Zero)
            {
                NativeMethods.DeleteObject(hFont);
            }

            NativeMethods.DeleteDC(hdc);
        }
    }

    private static IntPtr CreateMonospaceFont(int pixelHeight)
    {
        var font = NativeMethods.CreateFontW(
            nHeight: -pixelHeight,
            nWidth: 0,
            nEscapement: 0,
            nOrientation: 0,
            fnWeight: 600, // SemiBold for crisp thermal legibility
            fdwItalic: 0,
            fdwUnderline: 0,
            fdwStrikeOut: 0,
            fdwCharSet: 1, // DEFAULT_CHARSET
            fdwOutputPrecision: 0,
            fdwClipPrecision: 0,
            fdwQuality: 4, // ANTIALIASED_QUALITY preserves Vietnamese tone marks without color fringing
            fdwPitchAndFamily: 0x31, // FIXED_PITCH | FF_MODERN
            lpszFace: "Consolas");
        if (font == IntPtr.Zero)
        {
            throw new InvalidOperationException("CreateFontW failed.");
        }

        return font;
    }

    private static class NativeMethods
    {
        internal const int TRANSPARENT = 1;

        [StructLayout(LayoutKind.Sequential)]
        internal struct SIZE
        {
            public int cx;
            public int cy;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [DllImport("gdi32.dll", SetLastError = true)]
        internal static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        internal static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

        [DllImport("gdi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteObject(IntPtr ho);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr CreateFontW(
            int nHeight, int nWidth, int nEscapement, int nOrientation,
            int fnWeight, uint fdwItalic, uint fdwUnderline, uint fdwStrikeOut,
            uint fdwCharSet, uint fdwOutputPrecision, uint fdwClipPrecision,
            uint fdwQuality, uint fdwPitchAndFamily, string lpszFace);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetTextExtentPoint32W(IntPtr hdc, string lpString, int c, out SIZE psizl);

        [DllImport("gdi32.dll", SetLastError = true)]
        internal static extern IntPtr CreateDIBSection(
            IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

        [DllImport("gdi32.dll")]
        internal static extern int SetBkMode(IntPtr hdc, int mode);

        [DllImport("gdi32.dll")]
        internal static extern uint SetTextColor(IntPtr hdc, uint color);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TextOutW(IntPtr hdc, int x, int y, string lpString, int c);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GdiFlush();
    }
}
