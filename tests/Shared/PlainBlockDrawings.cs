using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The four blocks of <see cref="DynamicBlockDrawings"/> as plain blocks, with no parameter and no action, each in a drawing of
    /// R2018 with an INSERT of it at the origin, and the specs <c>make_dynamic</c> turns each into the dynamic block: DOOR, SIGN,
    /// NEEDLE and PANEL. The specs are written with single quotes, which <see cref="Json"/> turns to JSON.
    /// </summary>
    internal static class PlainBlockDrawings
    {
        /// <summary>DOOR: a Width from (0, 0) to (900, 0) of 600 to 1 200 in steps of 100, and a stretch of the right edge, the bottom and the top.</summary>
        public const string DoorSpec =
            "{'parameters': [{'kind': 'linear', 'label': 'Width', 'from': [0, 0], 'to': [900, 0],"
            + " 'valueSet': {'minimum': 600, 'maximum': 1200, 'increment': 100}}],"
            + " 'actions': [{'kind': 'stretch', 'parameter': 'Width', 'entities': [0, 1, 2], 'frame': [850, -10, 950, 60]}]}";

        /// <summary>SIGN: a visibility parameter Visibility1 with the states Cross (the cross) and Tick (the tick).</summary>
        public const string SignSpec =
            "{'parameters': [{'kind': 'visibility', 'label': 'Visibility1', 'at': [20, -10], 'states': ["
            + "{'name': 'Cross', 'entities': [1]}, {'name': 'Tick', 'entities': [2]}]}]}";

        /// <summary>NEEDLE: a rotation Angle1 about (50, 25) with its grip 30 away, and a rotate of the line.</summary>
        public const string NeedleSpec =
            "{'parameters': [{'kind': 'rotation', 'label': 'Angle1', 'at': [50, 25], 'radius': 30, 'angle': 0}],"
            + " 'actions': [{'kind': 'rotate', 'parameter': 'Angle1', 'entities': [0]}]}";

        /// <summary>PANEL: a Width and a Height each stretching its edges, and a lookup Size of Small (100 by 50) and Large (200 by 80).</summary>
        public const string PanelSpec =
            "{'parameters': ["
            + "{'kind': 'linear', 'label': 'Width', 'from': [0, 0], 'to': [100, 0]},"
            + " {'kind': 'linear', 'label': 'Height', 'from': [0, 0], 'to': [0, 50]},"
            + " {'kind': 'lookup', 'label': 'Size', 'at': [50, -40], 'inputs': ['Width', 'Height'], 'rows': ["
            + "{'label': 'Small', 'values': [100, 50]}, {'label': 'Large', 'values': [200, 80]}]}],"
            + " 'actions': ["
            + "{'kind': 'stretch', 'parameter': 'Width', 'entities': [0, 1, 2], 'frame': [90, -10, 110, 60]},"
            + " {'kind': 'stretch', 'parameter': 'Height', 'entities': [0, 2, 3], 'frame': [-10, 40, 110, 60]}]}";

        /// <summary>Turns a spec written with single quotes into JSON.</summary>
        public static string Json(string spec) => spec.Replace('\'', '"');

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static string Block(DxfDatabase database, string name, params DxfEntity[] entities)
        {
            var block = new DxfBlockTableRecord { Name = name, Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);

            foreach (DxfEntity entity in entities)
            {
                block.AppendEntity(entity);
            }

            return Insert(database, block);
        }

        private static string Insert(DxfDatabase database, DxfBlockTableRecord block)
        {
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            return insert.Handle;
        }

        /// <summary>A drawing of the given version with DOOR, a frame 900 by 50 of a right edge, a bottom, a top and a left edge (the entities 0 to 3), and an INSERT of it.</summary>
        public static DxfDatabase Door(out string insert, string version = "AC1032")
        {
            var database = new DxfDatabase(version);
            insert = Block(
                database,
                "DOOR",
                Line(900, 0, 900, 50),
                Line(0, 0, 900, 0),
                Line(0, 50, 900, 50),
                Line(0, 50, 0, 0)
            );
            return database;
        }

        /// <summary>SIGN: a frame, a cross and a tick (the entities 0 to 2), and an INSERT of it.</summary>
        public static DxfDatabase Sign(out string insert)
        {
            var database = new DxfDatabase("AC1032");
            insert = Block(database, "SIGN", Line(0, 0, 40, 0), Line(0, 0, 40, 40), Line(10, 20, 20, 10));
            return database;
        }

        /// <summary>NEEDLE: a line from (50, 25) to (80, 25), and an INSERT of it.</summary>
        public static DxfDatabase Needle(out string insert)
        {
            var database = new DxfDatabase("AC1032");
            insert = Block(database, "NEEDLE", Line(50, 25, 80, 25));
            return database;
        }

        /// <summary>PANEL: a frame 100 by 50 of a right edge, a bottom, a top and a left edge (the entities 0 to 3), and an INSERT of it.</summary>
        public static DxfDatabase Panel(out string insert)
        {
            var database = new DxfDatabase("AC1032");
            insert = Block(
                database,
                "PANEL",
                Line(100, 0, 100, 50),
                Line(0, 0, 100, 0),
                Line(0, 50, 100, 50),
                Line(0, 50, 0, 0)
            );
            return database;
        }
    }
}
