using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A dynamic block whose property is named with a space at its end, as real drawings hold; also for the MCP tests.</summary>
    internal static class SpacedPropertyDrawing
    {
        /// <summary>
        /// A drawing with the block SLAT, a line along x 100 long that its "Width " stretches and a line along y 50 long that
        /// "Height" stretches, or "Width" without the space where <paramref name="both"/>, and an INSERT of it.
        /// </summary>
        internal static DxfDatabase Slat(bool both, out string handle)
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "SLAT", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var across = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var up = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 50, 0));
            block.AppendEntity(across);
            block.AppendEntity(up);
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width_",
                "",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                null
            );
            block.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 10), new[] { across });
            DxfBlockLinearParameter height = block.AddLinearParameter(
                both ? "Width" : "Height",
                "",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(0, 50, 0),
                20,
                null
            );
            block.AddStretchAction(height, new GeoPoint2(-10, 40), new GeoPoint2(10, 60), new[] { up });
            var insert = new DxfBlockReference(new GeoPoint3(1000, 500, 0), block);
            db.ModelSpace.AppendEntity(insert);
            handle = insert.Handle;

            // The library trims the names it is given: the space is put into the text written, as a file of AutoCAD holds it.
            return DxfDatabase.Parse(Regex.Replace(db.ToText(), "(?<=\n)Width_(?=\r?\n)", "Width "));
        }
    }
}
