using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenCAD2D.Wpf
{
    /// <summary>The mouse cursors the canvas needs that Windows has no stock one of.</summary>
    internal static class CadCursors
    {
        private const int Size = 32;
        private const int LensCentre = 13;

        private static Cursor _magnifier;

        /// <summary>
        /// The cursor of real-time zoom: a magnifying glass, a black lens and handle with a white edge, 32 by 32 pixels, its hot
        /// spot at the middle of the lens. Drawn once, on first use, and cut into the cursor file format in memory.
        /// </summary>
        internal static Cursor Magnifier => _magnifier ?? (_magnifier = MakeMagnifier());

        private static Cursor MakeMagnifier()
        {
            var visual = new DrawingVisual();
            RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);

            using (DrawingContext dc = visual.RenderOpen())
            {
                var lens = new Point(LensCentre, LensCentre);

                foreach (Pen pen in new[] { Stroke(Brushes.White, 4.0), Stroke(Brushes.Black, 2.0) })
                {
                    dc.DrawEllipse(null, pen, lens, 8.0, 8.0);
                    dc.DrawLine(pen, new Point(19.0, 19.0), new Point(28.0, 28.0));
                    dc.DrawLine(pen, new Point(LensCentre - 4.0, LensCentre), new Point(LensCentre + 4.0, LensCentre));
                    dc.DrawLine(pen, new Point(LensCentre, LensCentre - 4.0), new Point(LensCentre, LensCentre + 4.0));
                }
            }

            var target = new RenderTargetBitmap(Size, Size, 96.0, 96.0, PixelFormats.Pbgra32);
            target.Render(visual);
            var pixels = new byte[Size * Size * 4];
            target.CopyPixels(pixels, Size * 4, 0);

            using (var file = new MemoryStream())
            using (var writer = new BinaryWriter(file))
            {
                // The cursor file: a directory of one 32 by 32 image whose hot spot is the middle of the lens, then the image as a
                // bitmap with its height doubled for the mask, its pixels from the bottom row up, and a mask of nothing hidden.
                writer.Write((short)0);
                writer.Write((short)2);
                writer.Write((short)1);
                writer.Write((byte)Size);
                writer.Write((byte)Size);
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((short)LensCentre);
                writer.Write((short)LensCentre);
                writer.Write(40 + pixels.Length + Size * 4);
                writer.Write(22);
                writer.Write(40);
                writer.Write(Size);
                writer.Write(Size * 2);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(new byte[24]);

                for (int row = Size - 1; row >= 0; row--)
                {
                    writer.Write(pixels, row * Size * 4, Size * 4);
                }

                writer.Write(new byte[Size * 4]);
                writer.Flush();
                file.Position = 0;
                return new Cursor(file);
            }
        }

        private static Pen Stroke(Brush brush, double thickness)
        {
            var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
            pen.Freeze();
            return pen;
        }
    }
}
