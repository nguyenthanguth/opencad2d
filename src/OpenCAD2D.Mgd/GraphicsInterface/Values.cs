using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.GraphicsInterface
{
    /// <summary>A pixel of four bytes, blue first, as AutoCAD's <c>PixelBGRA32</c>.</summary>
    public struct PixelBGRA32
    {
        /// <summary>Makes a pixel.</summary>
        /// <param name="blue">Blue.</param>
        /// <param name="green">Green.</param>
        /// <param name="red">Red.</param>
        /// <param name="alpha">Alpha: 255 solid.</param>
        public PixelBGRA32(byte blue, byte green, byte red, byte alpha)
        {
            Blue = blue;
            Green = green;
            Red = red;
            Alpha = alpha;
        }

        /// <summary>Makes a clear black pixel.</summary>
        public PixelBGRA32()
            : this(0, 0, 0, 0) { }

        /// <summary>Makes a pixel of one number, blue in its highest byte, as AutoCAD 2021 reads it: 0x04030201 is blue 4, alpha 1.</summary>
        /// <param name="bgra">The number.</param>
        public PixelBGRA32(uint bgra)
            : this((byte)(bgra >> 24), (byte)(bgra >> 16), (byte)(bgra >> 8), (byte)bgra) { }

        /// <summary>Gets or sets blue.</summary>
        public byte Blue { get; set; }

        /// <summary>Gets or sets green.</summary>
        public byte Green { get; set; }

        /// <summary>Gets or sets red.</summary>
        public byte Red { get; set; }

        /// <summary>Gets or sets alpha.</summary>
        public byte Alpha { get; set; }

        /// <summary>Makes the pixel clear black.</summary>
        public void init()
        {
            Blue = 0;
            Green = 0;
            Red = 0;
            Alpha = 0;
        }
    }

    /// <summary>
    /// A picture of plain pixels in the caller's memory, four bytes a pixel, blue first, the top row first, as AutoCAD's
    /// <c>ImageBGRA32</c>. The pixels are read when it is drawn, row by row from the bottom one up, each from the left.
    /// </summary>
    public class ImageBGRA32 : DisposableWrapper
    {
        /// <summary>Makes a picture of no pixels.</summary>
        public ImageBGRA32()
            : base(true) { }

        /// <summary>Makes a picture.</summary>
        /// <param name="width">Pixels across.</param>
        /// <param name="height">Pixels down.</param>
        /// <param name="imageData">The pixels.</param>
        public ImageBGRA32(uint width, uint height, IntPtr imageData)
            : base(true)
        {
            Width = width;
            Height = height;
            Image = imageData;
        }

        /// <summary>Gets or sets the pixels across.</summary>
        public uint Width { get; set; }

        /// <summary>Gets or sets the pixels down.</summary>
        public uint Height { get; set; }

        /// <summary>Gets or sets where the pixels are.</summary>
        public IntPtr Image { get; set; }

        // The pixels as a PNG file, which the display reads a picture from, and a key of its own for the same pixels; null
        // where there is no picture. A picture of more than 4096 by 4096 pixels is refused.
        internal (byte[] Png, string Key)? ToPng(TransparencyMode transparency)
        {
            if (Image == IntPtr.Zero || Width == 0 || Height == 0 || Width > 4096 || Height > 4096)
            {
                return null;
            }

            int across = (int)Width;
            var pixels = new byte[checked(across * (int)Height * 4)];
            Marshal.Copy(Image, pixels, 0, pixels.Length);
            var rows = new byte[(across * 4 + 1) * (int)Height];

            for (int y = 0; y < Height; y++)
            {
                int at = y * (across * 4 + 1);

                // The first row of the pixels is the bottom one (AutoCAD 2021, plotted), and a PNG begins at the top.
                int row = (int)Height - 1 - y;

                for (int x = 0; x < across; x++)
                {
                    int from = (row * across + x) * 4;
                    int to = at + 1 + x * 4;
                    rows[to] = pixels[from + 2];
                    rows[to + 1] = pixels[from + 1];
                    rows[to + 2] = pixels[from];
                    byte alpha = pixels[from + 3];
                    rows[to + 3] = transparency switch
                    {
                        TransparencyMode.TransparencyOff => (byte)255,
                        TransparencyMode.Transparency1Bit => alpha == 0 ? (byte)0 : (byte)255,
                        _ => alpha,
                    };
                }
            }

            byte[] png = Png(across, (int)Height, rows);
            return (png, "mgd:" + Convert.ToHexString(SHA256.HashData(png)));
        }

        private static byte[] Png(int width, int height, byte[] rows)
        {
            using var file = new MemoryStream();
            file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var header = new byte[13];
            Big(header, 0, (uint)width);
            Big(header, 4, (uint)height);
            header[8] = 8;
            header[9] = 6;
            Chunk(file, "IHDR", header);

            using (var packed = new MemoryStream())
            {
                using (var zlib = new ZLibStream(packed, CompressionLevel.Fastest, true))
                {
                    zlib.Write(rows);
                }

                Chunk(file, "IDAT", packed.ToArray());
            }

            Chunk(file, "IEND", Array.Empty<byte>());
            return file.ToArray();
        }

        private static void Big(byte[] into, int at, uint value)
        {
            into[at] = (byte)(value >> 24);
            into[at + 1] = (byte)(value >> 16);
            into[at + 2] = (byte)(value >> 8);
            into[at + 3] = (byte)value;
        }

        private static void Chunk(Stream file, string name, byte[] data)
        {
            var whole = new byte[data.Length + 12];
            Big(whole, 0, (uint)data.Length);

            for (int i = 0; i < 4; i++)
            {
                whole[4 + i] = (byte)name[i];
            }

            data.CopyTo(whole, 8);
            uint crc = 0xFFFFFFFF;

            for (int i = 4; i < data.Length + 8; i++)
            {
                crc ^= whole[i];

                for (int bit = 0; bit < 8; bit++)
                {
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
                }
            }

            Big(whole, data.Length + 8, ~crc);
            file.Write(whole);
        }
    }

    /// <summary>A ring that clips what is drawn after it, as AutoCAD's <c>ClipBoundary</c>.</summary>
    public sealed class ClipBoundary : DisposableWrapper
    {
        private Point2dCollection _points = new();

        /// <summary>Makes a boundary of no points.</summary>
        public ClipBoundary()
            : base(true)
        {
            TransformToClipSpace = Matrix3d.Identity;
            TransformInverseBlockRefXForm = Matrix3d.Identity;
        }

        /// <summary>Gets or sets the normal of the ring's plane.</summary>
        public Vector3d NormalVector { get; set; }

        /// <summary>Gets or sets a point of the ring's plane.</summary>
        public Point3d Point { get; set; }

        /// <summary>Gets or sets the transformation from the model to the plane of the points.</summary>
        public Matrix3d TransformToClipSpace { get; set; }

        /// <summary>Gets or sets the inverse of the transformation of the block reference clipped.</summary>
        public Matrix3d TransformInverseBlockRefXForm { get; set; }

        /// <summary>Gets or sets whether the front is clipped; a plan view shows no depth.</summary>
        public bool ClippingFront { get; set; }

        /// <summary>Gets or sets whether the back is clipped.</summary>
        public bool ClippingBack { get; set; }

        /// <summary>Gets or sets the Z of the front.</summary>
        public double FrontClipZ { get; set; }

        /// <summary>Gets or sets the Z of the back.</summary>
        public double BackClipZ { get; set; }

        /// <summary>Gets or sets whether the ring itself is drawn.</summary>
        public bool DrawBoundary { get; set; }

        /// <summary>Gives the ring's points; two are the corners of a rectangle.</summary>
        /// <returns>The points.</returns>
        public Point2dCollection GetAptPoints()
        {
            var copy = new Point2dCollection();

            foreach (Point2d point in _points)
            {
                copy.Add(point);
            }

            return copy;
        }

        /// <summary>Sets the ring's points: two are the corners of a rectangle.</summary>
        /// <param name="point">The points.</param>
        public void SetAptPoints(Point2dCollection point)
        {
            ArgumentNullException.ThrowIfNull(point);
            var copy = new Point2dCollection();

            foreach (Point2d one in point)
            {
                copy.Add(one);
            }

            _points = copy;
        }
    }
}
