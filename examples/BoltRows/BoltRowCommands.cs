using System;
using System.Globalization;
#if AUTOCAD
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
#else
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using AcApp = OpenCAD2D.ApplicationServices.Core.Application;
#endif

namespace BoltRows
{
    /// <summary>
    /// BOLTROWS: rows of bolts between two points, each bolt the block BOLT-M16 (or the diameter chosen) with its mark
    /// B1, B2, ... as an attribute.
    /// </summary>
    public sealed class BoltRowCommands
    {
        private double _diameter = 16;

        /// <summary>Asks for the two ends of a row, the bolts in it and the rows, and inserts them as one undo step.</summary>
        [CommandMethod("BOLTROWS")]
        public void Draw()
        {
            Document document = AcApp.DocumentManager.MdiActiveDocument;
            Editor editor = document.Editor;
            Point3d first;

            while (true)
            {
                var ask = new PromptPointOptions("\nFirst bolt or [Diameter]: ", "Diameter");
                PromptPointResult picked = editor.GetPoint(ask);

                if (picked.Status == PromptStatus.Keyword)
                {
                    var size = new PromptDoubleOptions("\nBolt diameter: ")
                    {
                        AllowNegative = false,
                        AllowZero = false,
                        DefaultValue = _diameter,
                        UseDefaultValue = true,
                    };
                    PromptDoubleResult given = editor.GetDouble(size);

                    if (given.Status != PromptStatus.OK)
                    {
                        return;
                    }

                    _diameter = given.Value;
                    continue;
                }

                if (picked.Status != PromptStatus.OK)
                {
                    return;
                }

                first = picked.Value;
                break;
            }

            PromptPointResult end = editor.GetPoint(
                new PromptPointOptions("\nLast bolt: ") { UseBasePoint = true, BasePoint = first }
            );

            if (end.Status != PromptStatus.OK || !Ask(editor, "\nBolts in a row", 4, out int bolts))
            {
                return;
            }

            if (!Ask(editor, "\nRows", 1, out int rows))
            {
                return;
            }

            double gauge = 0;

            if (rows > 1)
            {
                var between = new PromptDistanceOptions("\nDistance between rows: ")
                {
                    AllowNegative = false,
                    AllowZero = false,
                };
                PromptDoubleResult given = editor.GetDistance(between);

                if (given.Status != PromptStatus.OK)
                {
                    return;
                }

                gauge = given.Value;
            }

            // The points of the editor are of the current UCS; the drawing keeps world coordinates.
            Matrix3d ucs = editor.CurrentUserCoordinateSystem;
            Point3d start = first.TransformBy(ucs);
            Vector3d along = end.Value.TransformBy(ucs) - start;

            if (along.Length < 1e-6)
            {
                editor.WriteMessage("\nThe first and the last bolt are one point.");
                return;
            }

            Vector3d normal = ucs.CoordinateSystem3d.Zaxis;
            Vector3d across = normal.CrossProduct(along).GetNormal() * gauge;
            double angle = new Vector3d(1, 0, 0).GetAngleTo(along, Vector3d.ZAxis);
            Database database = document.Database;

            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                ObjectId block = BoltBlock(database, transaction, _diameter);
                var space = (BlockTableRecord)transaction.GetObject(database.CurrentSpaceId, OpenMode.ForWrite);
                int mark = 0;

                for (int row = 0; row < rows; row++)
                {
                    for (int i = 0; i < bolts; i++)
                    {
                        Point3d at = start + along * (bolts == 1 ? 0 : (double)i / (bolts - 1)) + across * row;
                        Insert(transaction, space, block, at, angle, "B" + (++mark));
                    }
                }

                transaction.Commit();
                editor.WriteMessage(
                    "\n"
                        + mark.ToString(CultureInfo.InvariantCulture)
                        + " bolts M"
                        + _diameter.ToString(CultureInfo.InvariantCulture)
                        + " inserted."
                );
            }
        }

        private static bool Ask(Editor editor, string message, int usual, out int count)
        {
            var options = new PromptIntegerOptions(message + ": ")
            {
                DefaultValue = usual,
                UseDefaultValue = true,
                AllowNegative = false,
                AllowZero = false,
                UpperLimit = 100,
                LowerLimit = 1,
            };
            PromptIntegerResult given = editor.GetInteger(options);
            count = given.Value;
            return given.Status == PromptStatus.OK;
        }

        // The block of a bolt seen from its head: the hole, the hexagon 1.5 diameters across its flats, two centre lines.
        private static ObjectId BoltBlock(Database database, Transaction transaction, double diameter)
        {
            string name = "BOLT-M" + diameter.ToString(CultureInfo.InvariantCulture).Replace('.', '_');
            var table = (BlockTable)transaction.GetObject(database.BlockTableId, OpenMode.ForRead);

            if (table.Has(name))
            {
                return table[name];
            }

            table.UpgradeOpen();
            var block = new BlockTableRecord { Name = name };
            ObjectId id = table.Add(block);
            transaction.AddNewlyCreatedDBObject(block, true);

            Add(transaction, block, new Circle(Point3d.Origin, Vector3d.ZAxis, diameter / 2));

            var head = new Polyline();
            double corner = 1.5 * diameter / Math.Sqrt(3);

            for (int i = 0; i < 6; i++)
            {
                double angle = i * Math.PI / 3;
                head.AddVertexAt(i, new Point2d(corner * Math.Cos(angle), corner * Math.Sin(angle)), 0, 0, 0);
            }

            head.Closed = true;
            Add(transaction, block, head);

            double reach = diameter;
            Add(transaction, block, new Line(new Point3d(-reach, 0, 0), new Point3d(reach, 0, 0)));
            Add(transaction, block, new Line(new Point3d(0, -reach, 0), new Point3d(0, reach, 0)));

            var mark = new AttributeDefinition(
                new Point3d(0, -1.6 * diameter, 0),
                "B1",
                "MARK",
                "Mark",
                database.Textstyle
            )
            {
                Height = diameter * 0.4,
            };
            Add(transaction, block, mark);
            return id;
        }

        private static void Add(Transaction transaction, BlockTableRecord owner, Entity entity)
        {
            owner.AppendEntity(entity);
            transaction.AddNewlyCreatedDBObject(entity, true);
        }

        private static void Insert(
            Transaction transaction,
            BlockTableRecord space,
            ObjectId block,
            Point3d at,
            double angle,
            string mark
        )
        {
            var reference = new BlockReference(at, block) { Rotation = angle };
            Add(transaction, space, reference);

            var record = (BlockTableRecord)transaction.GetObject(block, OpenMode.ForRead);

            foreach (ObjectId id in record)
            {
                if (transaction.GetObject(id, OpenMode.ForRead) is AttributeDefinition definition)
                {
                    var attribute = new AttributeReference();
                    attribute.SetAttributeFromBlock(definition, reference.BlockTransform);
                    attribute.TextString = mark;
                    reference.AttributeCollection.AppendAttribute(attribute);
                    transaction.AddNewlyCreatedDBObject(attribute, true);
                }
            }
        }
    }
}
