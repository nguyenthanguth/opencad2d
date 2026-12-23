using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.TestSupport
{
    /// <summary>A DWG with one object that cannot be read, made in code: a byte of an AutoCAD 2000 file changed.</summary>
    internal static class DamagedDwg
    {
        /// <summary>The number of lines of the drawing before it is damaged.</summary>
        public const int Lines = 20;

        /// <summary>Writes the drawing to <paramref name="path"/>: it opens with one line fewer.</summary>
        public static void Write(string path)
        {
            var database = new DxfDatabase("AC1015");

            for (int i = 0; i < Lines; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, i * 10, 0), new GeoPoint3(100, i * 10, 0))
                );
            }

            DwgWriter.Write(database, path, "AC1015");
            byte[] bytes = File.ReadAllBytes(path);

            // From the middle on, where the objects are: the first byte whose change loses one line and nothing else.
            for (int i = bytes.Length / 4; i < bytes.Length; i++)
            {
                var changed = (byte[])bytes.Clone();
                changed[i] ^= 0x55;

                if (ModelSpaceCount(changed) == Lines - 1)
                {
                    File.WriteAllBytes(path, changed);
                    return;
                }
            }

            throw new InvalidDataException("No byte of the file loses one line alone.");
        }

        private static int ModelSpaceCount(byte[] file)
        {
            try
            {
                using (var stream = new MemoryStream(file))
                {
                    return DwgReader.Open(stream).ModelSpace.Count();
                }
            }
            catch (System.FormatException)
            {
                return -1;
            }
        }
    }
}
