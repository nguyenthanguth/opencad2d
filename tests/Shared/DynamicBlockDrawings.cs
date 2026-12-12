using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D
{
    /// <summary>
    /// Four dynamic blocks made in code, the way AutoCAD saves them, each in a drawing of R2018 with an INSERT of it at the origin:
    /// DOOR, SIGN, NEEDLE and PANEL.
    /// </summary>
    internal static class DynamicBlockDrawings
    {
        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static DxfBlockTableRecord Block(DxfDatabase database, string name, params DxfEntity[] entities)
        {
            var block = new DxfBlockTableRecord { Name = name, Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);

            foreach (DxfEntity entity in entities)
            {
                block.AppendEntity(entity);
            }

            return block;
        }

        private static string InsertAtOrigin(DxfDatabase database, DxfBlockTableRecord block)
        {
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            return insert.Handle;
        }

        /// <summary>
        /// DOOR, a frame 900 by 50 (a right edge from (900, 0) to (900, 50), a bottom, a top and a left edge) whose linear
        /// parameter Width, from (0, 0) to (900, 0), takes 600 to 1 200 in steps of 100 and is followed by a stretch of the right
        /// edge, the bottom and the top (a frame from (850, -10) to (950, 60)).
        /// </summary>
        public static DxfDatabase Door(out string insert)
        {
            var database = new DxfDatabase("AC1032");
            DxfLine[] lines = { Line(900, 0, 900, 50), Line(0, 0, 900, 0), Line(0, 50, 900, 50), Line(0, 50, 0, 0) };
            DxfBlockTableRecord block = Block(database, "DOOR", lines);
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "Door width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(900, 0, 0),
                -60,
                DxfBlockParameterValueSet.Increments(600, 1200, 100)
            );
            block.AddStretchAction(width, new GeoPoint2(850, -10), new GeoPoint2(950, 60), lines.Take(3));
            insert = InsertAtOrigin(database, block);
            return database;
        }

        /// <summary>SIGN, a frame, a cross and a tick whose visibility parameter Visibility1 takes the states Cross (the cross) and Tick (the tick); in <paramref name="into"/> where one is given.</summary>
        public static DxfDatabase Sign(out string insert, DxfDatabase into = null)
        {
            DxfDatabase database = into ?? new DxfDatabase("AC1032");
            DxfLine[] lines = { Line(0, 0, 40, 0), Line(0, 0, 40, 40), Line(10, 20, 20, 10) };
            DxfBlockTableRecord block = Block(database, "SIGN", lines);
            block.AddVisibilityParameter(
                "Visibility1",
                "What the sign shows",
                new GeoPoint3(20, -10, 0),
                new[]
                {
                    new DxfBlockVisibilityState("Cross", new DxfEntity[] { lines[1] }),
                    new DxfBlockVisibilityState("Tick", new DxfEntity[] { lines[2] }),
                }
            );
            insert = InsertAtOrigin(database, block);
            return database;
        }

        /// <summary>NEEDLE, a line from (50, 25) to (80, 25) that a rotation parameter Angle1 about (50, 25) turns, with a rotate action; in <paramref name="into"/> where one is given.</summary>
        public static DxfDatabase Needle(out string insert, DxfDatabase into = null)
        {
            DxfDatabase database = into ?? new DxfDatabase("AC1032");
            DxfLine line = Line(50, 25, 80, 25);
            DxfBlockTableRecord block = Block(database, "NEEDLE", line);
            DxfBlockRotationParameter angle = block.AddRotationParameter(
                "Angle1",
                "Turn of the needle",
                new GeoPoint3(50, 25, 0),
                30,
                0
            );
            block.AddRotateAction(angle, new[] { line });
            insert = InsertAtOrigin(database, block);
            return database;
        }

        /// <summary>
        /// PANEL, a frame 100 by 50 with a linear parameter Width and one Height, each stretching its edges, and a lookup
        /// parameter Size of two rows, Small (Width 100, Height 50) and Large (200, 80).
        /// </summary>
        public static DxfDatabase Panel(out string insert)
        {
            var database = new DxfDatabase("AC1032");
            DxfLine[] lines = { Line(100, 0, 100, 50), Line(0, 0, 100, 0), Line(0, 50, 100, 50), Line(0, 50, 0, 0) };
            DxfBlockTableRecord block = Block(database, "PANEL", lines);
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "w",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                null
            );
            block.AddStretchAction(
                width,
                new GeoPoint2(90, -10),
                new GeoPoint2(110, 60),
                new[] { lines[0], lines[1], lines[2] }
            );
            DxfBlockLinearParameter height = block.AddLinearParameter(
                "Height",
                "h",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(0, 50, 0),
                -20,
                null
            );
            block.AddStretchAction(
                height,
                new GeoPoint2(-10, 40),
                new GeoPoint2(110, 60),
                new[] { lines[0], lines[2], lines[3] }
            );
            block.AddLookupParameter(
                "Size",
                "Panel size",
                new GeoPoint3(50, -40, 0),
                new[] { DxfBlockLookupInput.Distance(width), DxfBlockLookupInput.Distance(height) },
                new[] { new DxfBlockLookupRow("Small", 100, 50), new DxfBlockLookupRow("Large", 200, 80) }
            );
            insert = InsertAtOrigin(database, block);
            return database;
        }

        /// <summary>
        /// Takes the reverse lookup away from the lookup column of a DXF file made of <see cref="Panel"/> (its group 281 of 1 becomes
        /// 0), so that the property Size is read only, as AutoCAD keeps a lookup that cannot be looked up backwards.
        /// </summary>
        public static void MakeLookupReadOnly(string dxfPath)
        {
            string text = File.ReadAllText(dxfPath);
            var pattern = new Regex(@"(281\r?\n\s*)1(\r?\n\s*304\r?\n\s*lookupString)");
            Assert.Matches(pattern, text);
            File.WriteAllText(dxfPath, pattern.Replace(text, m => m.Groups[1].Value + "0" + m.Groups[2].Value));
        }
    }
}
