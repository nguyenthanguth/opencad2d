using System;
using System.Drawing;
using System.IO;

namespace OpenCAD2D.DatabaseServices
{
    // The preview picture the drawing's file holds.
    public sealed partial class Database
    {
        /// <summary>
        /// Gets the preview picture of the file the drawing was read from; null where it has none, as a drawing made in code.
        /// A picture cannot be given to a drawing.
        /// </summary>
        public Bitmap ThumbnailBitmap
        {
            get
            {
                byte[] picture = Drawing.ThumbnailBitmap;

                if (picture == null || picture.Length < 40)
                {
                    return null;
                }

                // A bitmap of Windows without the file's header: the header says where the dots begin, after the colours.
                int header = BitConverter.ToInt32(picture, 0);
                int bits = BitConverter.ToInt16(picture, 14);
                int colours = BitConverter.ToInt32(picture, 32);
                colours =
                    colours != 0 ? colours
                    : bits <= 8 ? 1 << bits
                    : 0;
                long dots = 14L + header + (4L * colours);

                if (header < 40 || dots < 0 || dots > 14L + picture.Length)
                {
                    return null;
                }

                var file = new MemoryStream();
                using (var writer = new BinaryWriter(file, System.Text.Encoding.ASCII, true))
                {
                    writer.Write((short)0x4D42);
                    writer.Write(14 + picture.Length);
                    writer.Write(0);
                    writer.Write((int)dots);
                    writer.Write(picture);
                }

                file.Position = 0;

                try
                {
                    // A copy, so that the picture does not hold the stream it was read from.
                    using var read = new Bitmap(file);
                    return new Bitmap(read);
                }
                catch (ArgumentException)
                {
                    return null;
                }
            }
        }
    }
}
