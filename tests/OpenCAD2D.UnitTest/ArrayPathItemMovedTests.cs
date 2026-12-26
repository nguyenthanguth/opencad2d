using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// ARRAYEDIT of a path array with items moved by themselves, as AutoCAD 2021 makes it (measured with the items moved by
    /// AssocArray.TransformItemBy): each item stays off its new place by the same amount in the frame of the array, not turned
    /// with the path.
    /// </summary>
    public class ArrayPathItemMovedTests
    {
        // Circles 5 apart along a path of 50 east then 50 north; items 8 (at 40,0) and 14 (at 50,20) moved by (1, 6). Divided
        // into 10, item 8 stands on the northward leg, at (50, 38.889) moved by (1, 6).
        [Fact]
        public void ArrayEdit_KeepsAMovedItemOffItsNewPlaceInTheFrameOfTheArray() =>
            With(
                (moved, array) =>
                {
                    Run(Session(moved), "ARRAYEDIT", new[] { array }, "Method", "Divide", "Items", "10", "eXit");

                    Assert.Equal(
                        new[]
                        {
                            "0,0",
                            "11.111,0",
                            "22.222,0",
                            "33.333,0",
                            "44.444,0",
                            "50,16.667",
                            "50,27.778",
                            "50,5.556",
                            "50,50",
                            "51,44.889",
                        },
                        Items(moved)
                    );
                }
            );

        [Fact]
        public void MovingThePath_TakesAMovedItemAlongWithItsOffset() =>
            With(
                (moved, array) =>
                {
                    string path = All<DxfPolyline>(moved.ModelSpace).Single().Handle;
                    Run(Session(moved), "MOVE", new[] { path }, Enter, P(0, 0), P(0, 10));

                    Assert.Contains("41,16", Items(moved));
                    Assert.Contains("51,36", Items(moved));
                }
            );

        private static void With(Action<CadDocument, string> then)
        {
            string folder = Directory
                .CreateDirectory(Path.Combine(Path.GetTempPath(), "moved-" + Guid.NewGuid().ToString("N")))
                .FullName;

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "PLINE", P(0, 0), P(50, 0), P(50, 50), Enter);
                string path = All<DxfPolyline>(document.ModelSpace).Single().Handle;
                Run(session, "CIRCLE", P(0, 0), "2");
                string circle = All<DxfCircle>(document.ModelSpace).Single().Handle;
                Run(session, "ARRAYPATH", new[] { circle }, Enter, new[] { path }, "M", "M", "I", "5", "20", "X");

                DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
                string file = Path.Combine(folder, "moved.dxf");
                document.SaveAs(file, "AC1032", null);
                var lines = File.ReadAllLines(file).ToList();

                foreach ((double x, double y) in new[] { (40.0, 0.0), (50.0, 20.0) })
                {
                    Move(lines, insert, x, y);
                }

                File.WriteAllLines(file, lines);
                CadDocument moved = CadDocument.Open(file);
                string array = Assert.Single(All<DxfBlockReference>(moved.ModelSpace)).Handle;
                Assert.NotNull(CadArrays.TryRead(moved, array));
                then(moved, array);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // A polar array with an item moved on its own keeps it the same way off its new place, not turned about the centre: of
        // 16 lines round (0, 0) from 50 out, item 8 moved by (1, 6), then 20 items (AutoCAD 2021: (-43.496, 38.328)).
        [Fact]
        public void ArrayEdit_KeepsAMovedItemOfAPolarArray()
        {
            string folder = Directory
                .CreateDirectory(Path.Combine(Path.GetTempPath(), "moved-" + Guid.NewGuid().ToString("N")))
                .FullName;

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "CIRCLE", P(55, 0), "2");
                string circle = All<DxfCircle>(document.ModelSpace).Single().Handle;
                Run(session, "ARRAYPOLAR", new[] { circle }, Enter, P(0, 0), "I", "16", "X");

                DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
                string file = Path.Combine(folder, "moved.dxf");
                document.SaveAs(file, "AC1032", null);
                var lines = File.ReadAllLines(file).ToList();
                Move(lines, insert, -55, 0);
                File.WriteAllLines(file, lines);

                CadDocument moved = CadDocument.Open(file);
                string array = Assert.Single(All<DxfBlockReference>(moved.ModelSpace)).Handle;
                Run(Session(moved), "ARRAYEDIT", new[] { array }, "Items", "20", "", "eXit");

                Assert.Contains("-43.496,38.328", Items(moved));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // Flags 32 + 2 more (moved), as AutoCAD 2021 writes an item it has just moved, and the matrix of a move by (1, 6) on
        // the item drawn at (x, y), its INSERT moved with it.
        private static void Move(List<string> lines, DxfBlockReference insert, double x, double y)
        {
            DxfBlockReference item = insert
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Single(r => Math.Abs(r.Position.X - x) < 1e-6 && Math.Abs(r.Position.Y - y) < 1e-6);
            int owner = Find(lines, new[] { "330", item.Handle, "100", "AcDbAssocArrayItem" }, 0);

            // The flags are the fifth value of the item's record.
            int flags = lines.FindLastIndex(owner, l => l.Trim() == "AcDbAssocArrayItem") + 10;
            lines[flags] = (int.Parse(lines[flags], System.Globalization.CultureInfo.InvariantCulture) + 34).ToString(
                System.Globalization.CultureInfo.InvariantCulture
            );
            var own = new List<string>();

            foreach (int value in new[] { 1, 0, 0, 1, 0, 1, 0, 6, 0, 0, 1, 0, 0, 0, 0, 1 })
            {
                own.Add(" 40");
                own.Add(value + ".0");
            }

            lines.InsertRange(owner, own);
            int drawn = Find(lines, new[] { "0", "INSERT", "5", item.Handle }, 0);
            int px = Find(lines, new[] { "10" }, drawn);
            lines[px + 1] = (x + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            int py = Find(lines, new[] { "20" }, drawn);
            lines[py + 1] = (y + 6).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static int Find(List<string> lines, string[] wanted, int from)
        {
            for (int i = from; i + wanted.Length <= lines.Count; i++)
            {
                if (wanted.Select((w, k) => lines[i + k].Trim() == w).All(same => same))
                {
                    return i;
                }
            }

            throw new InvalidOperationException("Not found: " + string.Join(" ", wanted));
        }

        private static string[] Items(CadDocument document) =>
            Assert
                .Single(All<DxfBlockReference>(document.ModelSpace))
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Where(r => !r.IsErased)
                .Select(r =>
                    Math.Round(r.Position.X, 3).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + ","
                    + Math.Round(r.Position.Y, 3).ToString(System.Globalization.CultureInfo.InvariantCulture)
                )
                .OrderBy(t => t, StringComparer.Ordinal)
                .ToArray();
    }
}
