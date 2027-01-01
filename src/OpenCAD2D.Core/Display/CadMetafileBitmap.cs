using System;
using System.Runtime.InteropServices;

namespace OpenCAD2D
{
    /// <summary>
    /// A Windows metafile or enhanced metafile played into a bitmap, for the OLE frames whose picture is one: the sheet of
    /// Excel AutoCAD 2021 shows as the raster of the presentation its application left, and a metafile pasted. Windows only: it
    /// goes through gdi32 (<c>SetWinMetaFileBits</c> turns a metafile into an enhanced one, <c>PlayEnhMetaFile</c> draws it into
    /// a 32-bit DIB section over white), so that the text comes out in the fonts of the system, Korean included, as GDI picks
    /// them. Elsewhere, or when GDI refuses, it gives no bitmap and says why.
    /// </summary>
    internal static class CadMetafileBitmap
    {
        /// <summary>The resolution a picture is drawn at, in dots an inch: a row of Excel 161 millimetres across is 956 pixels, its 9 point text 19 pixels high.</summary>
        internal const double DotsPerInch = 150.0;

        /// <summary>The most pixels a side of the bitmap has: a picture 8 inches across stays at 1 200, and one 20 inches across is drawn at 2 048 and no more.</summary>
        internal const int LongestSide = 2048;

        /// <summary>The start of the <see cref="DisplayImage2.PictureKey"/> of a metafile, which tells the renderer's cache to play it into a bitmap before it decodes it.</summary>
        internal const string KeyPrefix = "olemf:";

        private const double HimetricPerInch = 2540.0;
        private const uint PlaceableKey = 0x9AC6CDD7;
        private const int Anisotropic = 8;
        private const int Whiteness = 0x00FF0062;

        /// <summary>
        /// Draws a metafile into pixels of 32 bits, white where the metafile draws nothing, at <see cref="DotsPerInch"/>
        /// and no more than <see cref="LongestSide"/> pixels on its longer side, the picture's shape kept: a metafile 16 193 by
        /// 503 hundredths of a millimetre (161.9 by 5.0 mm) is 956 by 30 pixels.
        /// </summary>
        /// <param name="metafile">The bytes of a placeable metafile (the key 0x9AC6CDD7, its box and units an inch, then the
        /// metafile), or of an enhanced metafile (anything else, which GDI reads or refuses).</param>
        /// <param name="reuse">An array to draw the pixels into where it is long enough, so that a caller playing many metafiles
        /// makes no array of 4 MB for each; null for a new one.</param>
        /// <param name="width">The pixels across.</param>
        /// <param name="height">The pixels down.</param>
        /// <param name="why">Why there is no bitmap; null where there is one.</param>
        /// <param name="longestSide">The most pixels the longer side may have, at most <see cref="LongestSide"/> as well: a caller that
        /// shows the picture 300 pixels across asks for 300, and gets 300 where the picture at <see cref="DotsPerInch"/> is larger, or the
        /// picture's own size where it is smaller.</param>
        /// <param name="beyondNatural">True for a plot, which asks for the pixels the sheet will hold: the picture is drawn at
        /// <paramref name="longestSide"/> whatever its own size at <see cref="DotsPerInch"/> is, so that a metafile of 40 millimetres
        /// plotted 40 millimetres across at 288 dots an inch is 453 pixels, not its 236; still at most <see cref="LongestSide"/>
        /// (2 048 pixels, 16 MB, a frame of 180 millimetres at 288 dots an inch). False draws it no larger than its own size.</param>
        /// <returns>The array of the pixels, blue, green, red and 255 each, the top row first, the first <c>width * height * 4</c> bytes of it; null
        /// where the platform is not Windows or GDI refuses the metafile.</returns>
        internal static byte[] ToPixels(
            byte[] metafile,
            byte[] reuse,
            out int width,
            out int height,
            out string why,
            int longestSide = LongestSide,
            bool beyondNatural = false
        )
        {
            why = null;
            width = 0;
            height = 0;

            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                why = CadTexts.Get("cmd.metafile-bitmap.a-metafile-is-drawn-through-gdi");
                return null;
            }

            try
            {
                return Draw(metafile, reuse, longestSide, beyondNatural, out width, out height, out why);
            }
            catch (Exception exception)
                when (exception is DllNotFoundException
                    || exception is EntryPointNotFoundException
                    || exception is SEHException
                    || exception is MarshalDirectiveException
                )
            {
                why = CadTexts.Format("cmd.metafile-bitmap.gdi-failed", exception.Message);
                return null;
            }
        }

        private static byte[] Draw(
            byte[] metafile,
            byte[] reuse,
            int longestSide,
            bool beyondNatural,
            out int across,
            out int up,
            out string why
        )
        {
            why = null;
            across = 0;
            up = 0;
            IntPtr reference = CreateCompatibleDC(IntPtr.Zero);

            if (reference == IntPtr.Zero)
            {
                why = CadTexts.Get("cmd.metafile-bitmap.gdi-gave-no-device-context");
                return null;
            }

            IntPtr picture = IntPtr.Zero;
            IntPtr bitmap = IntPtr.Zero;

            try
            {
                if (metafile.Length < 40)
                {
                    why = CadTexts.Get("cmd.metafile-bitmap.the-metafile-is-too-short-to");
                    return null;
                }

                if (BitConverter.ToUInt32(metafile, 0) != PlaceableKey)
                {
                    picture = SetEnhMetaFileBits((uint)metafile.Length, metafile);
                }
                else
                {
                    // Its box in the units of the header, an inch each, as hundredths of a millimetre: what AutoCAD gives the frame.
                    int inch = BitConverter.ToUInt16(metafile, 14);
                    double units = HimetricPerInch / (inch == 0 ? 1440 : inch);
                    var extent = new MetafilePict
                    {
                        Mm = Anisotropic,
                        XExt = (int)
                            Math.Round(
                                Math.Abs(BitConverter.ToInt16(metafile, 10) - BitConverter.ToInt16(metafile, 6)) * units
                            ),
                        YExt = (int)
                            Math.Round(
                                Math.Abs(BitConverter.ToInt16(metafile, 12) - BitConverter.ToInt16(metafile, 8)) * units
                            ),
                    };
                    var body = new byte[metafile.Length - 22];
                    Array.Copy(metafile, 22, body, 0, body.Length);
                    picture = SetWinMetaFileBits((uint)body.Length, body, reference, ref extent);
                }

                if (picture == IntPtr.Zero)
                {
                    why = CadTexts.Get("cmd.metafile-bitmap.gdi-does-not-read-the-metafile");
                    return null;
                }

                var header = new byte[100];

                if (GetEnhMetaFileHeader(picture, (uint)header.Length, header) < 40)
                {
                    why = CadTexts.Get("cmd.metafile-bitmap.gdi-gives-no-header-of-the");
                    return null;
                }

                // The picture frame, in hundredths of a millimetre: left, top, right, bottom after the type, size and bounds.
                double width = Math.Abs((long)BitConverter.ToInt32(header, 32) - BitConverter.ToInt32(header, 24));
                double height = Math.Abs((long)BitConverter.ToInt32(header, 36) - BitConverter.ToInt32(header, 28));

                if (!(width > 0.0) || !(height > 0.0))
                {
                    why = CadTexts.Get("cmd.metafile-bitmap.the-metafile-has-no-size");
                    return null;
                }

                double fitted =
                    Math.Min(LongestSide, Math.Max(1, longestSide))
                    / (Math.Max(width, height) / HimetricPerInch * DotsPerInch);
                double scale = beyondNatural ? fitted : Math.Min(1.0, fitted);
                across = Math.Max(1, (int)Math.Round(width / HimetricPerInch * DotsPerInch * scale));
                up = Math.Max(1, (int)Math.Round(height / HimetricPerInch * DotsPerInch * scale));
                var info = new BitmapInfoHeader
                {
                    Size = 40,
                    Width = across,
                    Height = -up,
                    Planes = 1,
                    BitCount = 32,
                };
                bitmap = CreateDIBSection(reference, ref info, 0, out IntPtr bits, IntPtr.Zero, 0);

                if (bitmap == IntPtr.Zero || bits == IntPtr.Zero)
                {
                    why = CadTexts.Format("cmd.metafile-bitmap.gdi-gave-no-bitmap-of-by", across, up);
                    return null;
                }

                IntPtr previous = SelectObject(reference, bitmap);
                PatBlt(reference, 0, 0, across, up, Whiteness);
                var frame = new Rect
                {
                    Left = 0,
                    Top = 0,
                    Right = across,
                    Bottom = up,
                };
                bool played = PlayEnhMetaFile(reference, picture, ref frame);
                GdiFlush();
                SelectObject(reference, previous);

                if (!played)
                {
                    why = CadTexts.Get("cmd.metafile-bitmap.gdi-did-not-play-the-metafile");
                    return null;
                }

                int count = across * up * 4;
                byte[] pixels = reuse != null && reuse.Length >= count ? reuse : new byte[count];
                Marshal.Copy(bits, pixels, 0, count);

                // GDI leaves the fourth byte of each pixel nought: the picture is opaque.
                for (int i = 3; i < count; i += 4)
                {
                    pixels[i] = 255;
                }

                return pixels;
            }
            finally
            {
                if (bitmap != IntPtr.Zero)
                {
                    DeleteObject(bitmap);
                }

                if (picture != IntPtr.Zero)
                {
                    DeleteEnhMetaFile(picture);
                }

                DeleteDC(reference);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MetafilePict
        {
            public int Mm;
            public int XExt;
            public int YExt;
            public IntPtr Hmf;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfoHeader
        {
            public uint Size;
            public int Width;
            public int Height;
            public ushort Planes;
            public ushort BitCount;
            public uint Compression;
            public uint SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public uint ClrUsed;
            public uint ClrImportant;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SetEnhMetaFileBits(uint size, byte[] data);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SetWinMetaFileBits(
            uint size,
            byte[] data,
            IntPtr reference,
            ref MetafilePict picture
        );

        [DllImport("gdi32.dll")]
        private static extern uint GetEnhMetaFileHeader(IntPtr metafile, uint size, byte[] header);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteEnhMetaFile(IntPtr metafile);

        [DllImport("gdi32.dll")]
        private static extern bool PlayEnhMetaFile(IntPtr hdc, IntPtr metafile, ref Rect frame);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(
            IntPtr hdc,
            ref BitmapInfoHeader info,
            uint usage,
            out IntPtr bits,
            IntPtr section,
            uint offset
        );

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr item);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr item);

        [DllImport("gdi32.dll")]
        private static extern bool PatBlt(IntPtr hdc, int x, int y, int width, int height, int operation);

        [DllImport("gdi32.dll")]
        private static extern bool GdiFlush();
    }
}
