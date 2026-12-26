using System;
using System.IO;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.TestSupport
{
    /// <summary>
    /// A DWG that cannot be opened as it is, and whose objects a recovering finds: an AutoCAD 2000 file, made in code, with its
    /// object map zeroed.
    /// </summary>
    internal static class LostDwgMap
    {
        /// <summary>The number of lines of the drawing.</summary>
        public const int Lines = 20;

        /// <summary>Writes the damaged file to <paramref name="path"/>.</summary>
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

            // The section locators of AutoCAD 2000: their count at 0x15, then a number, a place and a size; 2 is the map.
            for (int i = 0; i < BitConverter.ToInt32(bytes, 0x15); i++)
            {
                int record = 0x19 + i * 9;

                if (bytes[record] == 2)
                {
                    int at = BitConverter.ToInt32(bytes, record + 1);
                    int size = BitConverter.ToInt32(bytes, record + 5);
                    Array.Clear(bytes, at, size);
                    File.WriteAllBytes(path, bytes);
                    return;
                }
            }

            throw new InvalidDataException("The file has no object map.");
        }
    }
}
