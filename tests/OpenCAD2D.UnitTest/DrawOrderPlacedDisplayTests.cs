using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The display list after an edit that puts its new object just above the one it is made of (DRAWORDERCTL): the list is
    /// patched, the new runs in their places, and is the list a REGEN makes. Among 100,000 lines the space drawn again took
    /// 100 ms of a BREAK.
    /// </summary>
    public sealed class DrawOrderPlacedDisplayTests
    {
        private static GeoPoint3 P3(double x, double y) => new GeoPoint3(x, y, 0);

        /// <summary>Targets low in the drawing, so that the hundred lines and the circles after them lie over them.</summary>
        private static string Text(out Dictionary<string, string> handles)
        {
            CadDocument document = Blank();
            DxfBlockTableRecord space = document.Database.ModelSpace;
            var named = new Dictionary<string, DxfEntity>();

            void Add(string name, DxfEntity entity)
            {
                space.AppendEntity(entity);
                named[name] = entity;
            }

            Add("break", new DxfLine(P3(0, 0), P3(100, 0)));
            Add("circle", new DxfCircle(P3(200, 0), GeoVector3.ZAxis, 20));
            Add("trim", new DxfLine(P3(0, 100), P3(100, 100)));
            Add("edge1", new DxfLine(P3(40, 90), P3(40, 110)));
            Add("edge2", new DxfLine(P3(60, 90), P3(60, 110)));
            Add("offset", new DxfLine(P3(0, 200), P3(100, 200)));
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(0, 300), 0, 0, 0);
            polyline.AddVertexAt(1, P(50, 300), 0, 0, 0);
            polyline.AddVertexAt(2, P(50, 350), 0, 0, 0);
            Add("explode", polyline);
            Add("fillet1", new DxfLine(P3(0, 400), P3(50, 400)));
            Add("fillet2", new DxfLine(P3(60, 410), P3(60, 450)));
            Add("chamfer1", new DxfLine(P3(0, 500), P3(50, 500)));
            Add("chamfer2", new DxfLine(P3(60, 510), P3(60, 550)));
            var path = new DxfPolyline();
            path.AddVertexAt(0, P(0, 600), 0, 0, 0);
            path.AddVertexAt(1, P(100, 600), 0, 0, 0);
            path.AddVertexAt(2, P(100, 650), 0, 0, 0);
            Add("pline", path);

            for (int i = 0; i < 100; i++)
            {
                space.AppendEntity(new DxfLine(P3(i * 3, -60), P3(i * 3 + 2, 700)));
            }

            handles = named.ToDictionary(p => p.Key, p => p.Value.Handle);
            return document.Database.ToText();
        }

        private static CadDocument Open(string text) =>
            CadDocument.Open(new MemoryStream(new UTF8Encoding(false).GetBytes(text)), "placed.dxf");

        private static void Same(CadDocument patched, CadDocument whole, string step)
        {
            whole.Regen();
            List<string> expected = DisplayPatchTests.Describe(whole.GetDisplay(whole.ModelSpace));
            Assert.Equal(expected, DisplayPatchTests.Describe(patched.GetDisplay(patched.ModelSpace)));
            Assert.Equal(
                whole.GetDisplay(whole.ModelSpace).Bounds.ToString(),
                patched.GetDisplay(patched.ModelSpace).Bounds.ToString()
            );

            foreach (GeoPoint2 at in new[] { P(20, 0), P(80, 0), P(50, 100), P(30, 200), P(50, 320), P(60, 430) })
            {
                Assert.Equal(
                    whole.GetPickIndex(whole.ModelSpace).Pick(at.X, at.Y, 2.0),
                    patched.GetPickIndex(patched.ModelSpace).Pick(at.X, at.Y, 2.0)
                );
            }
        }

        [Theory]
        [InlineData("BREAK")]
        [InlineData("BREAK circle")]
        [InlineData("BREAK polyline")]
        [InlineData("TRIM")]
        [InlineData("OFFSET")]
        [InlineData("EXPLODE")]
        [InlineData("FILLET")]
        [InlineData("CHAMFER")]
        public void TheSpaceIsPatched_TheNewObjectInItsPlace(string command)
        {
            string text = Text(out Dictionary<string, string> handles);
            CadDocument patched = Open(text);
            CadDocument whole = Open(text);
            var sessions = new[] { Session(patched), Session(whole) };

            // Twice, so that the second finds the table the first has made.
            void Edit(Action<CadCommandSession> edit)
            {
                foreach (CadCommandSession session in sessions)
                {
                    edit(session);
                }
            }

            Edit(s => Run(s, "ZOOM", "C", P(150, 300), "900", "FILLET", "R", "5", Esc, "CHAMFER", "D", "5", "5", Esc));
            patched.GetDisplay(patched.ModelSpace);
            patched.GetPickIndex(patched.ModelSpace);

            switch (command)
            {
                case "BREAK":
                    Edit(s => Run(s, "BREAK", new[] { handles["break"] }, "F", P(40, 0), P(60, 0)));
                    break;
                case "BREAK circle":
                    Edit(s => Run(s, "BREAK", new[] { handles["circle"] }, "F", P(220, 0), P(200, 20)));
                    break;
                case "BREAK polyline":
                    Edit(s => Run(s, "BREAK", new[] { handles["pline"] }, "F", P(40, 600), P(60, 600)));
                    break;
                case "TRIM":
                    Edit(s =>
                    {
                        Run(s, "TRIM");
                        s.Feed(P(50, 100));
                        Run(s, Enter);
                    });
                    break;
                case "OFFSET":
                    Edit(s => Run(s, "OFFSET", "5", new[] { handles["offset"] }, P(10, 220), Enter));
                    break;
                case "EXPLODE":
                    Edit(s => Run(s, "EXPLODE", new[] { handles["explode"] }, Enter));
                    break;
                case "FILLET":
                    Edit(s =>
                    {
                        Run(s, "FILLET");
                        s.Feed(P(10, 400));
                        s.Feed(P(60, 430));
                    });
                    break;
                default:
                    Edit(s =>
                    {
                        Run(s, "CHAMFER");
                        s.Feed(P(10, 500));
                        s.Feed(P(60, 530));
                    });
                    break;
            }

            // A circle that becomes an arc and a polyline handed over to its first piece draw the space again, order or no order.
            Assert.Equal(
                command != "BREAK circle" && command != "BREAK polyline",
                patched.GetDisplay(patched.ModelSpace).PatchedInPlace
            );
            // A circle broken is the same object, an arc now: nothing new takes a place.
            Assert.Equal(command != "BREAK circle", patched.ModelSpace.Block.DrawOrderTable != null);
            Same(patched, whole, command);

            Edit(s => Run(s, "BREAK", new[] { handles["offset"] }, "F", P(70, 200), P(80, 200)));
            Assert.True(patched.GetDisplay(patched.ModelSpace).PatchedInPlace, "with a table");
            Same(patched, whole, "with a table");

            foreach (string step in new[] { "undo", "undo", "redo", "redo" })
            {
                Assert.True(step == "undo" ? patched.Undo() : patched.Redo());
                Assert.True(step == "undo" ? whole.Undo() : whole.Redo());
                Same(patched, whole, step);
            }
        }

        [Fact]
        public void AFileNotWrittenInTheOrderOfItsHandlesIsDrawnAsARegenDraws()
        {
            // With no table the space is drawn as it is written; a table orders by handle, which moves these two lines too.
            string text = Text(out Dictionary<string, string> handles);
            string first = "\n" + handles["edge1"] + "\n";
            string second = "\n" + handles["edge2"] + "\n";
            text = text.Replace("\r", string.Empty)
                .Replace(first, "\n@\n")
                .Replace(second, first)
                .Replace("\n@\n", second);
            CadDocument patched = Open(text);
            CadDocument whole = Open(text);
            patched.GetDisplay(patched.ModelSpace);

            foreach (CadDocument document in new[] { patched, whole })
            {
                Run(Session(document), "BREAK", new[] { handles["break"] }, "F", P(40, 0), P(60, 0));
            }

            Same(patched, whole, "break");
        }

        [Fact]
        public void TwoEditsBeforeTheListIsAskedFor_AreDrawnAsARegenDraws()
        {
            string text = Text(out Dictionary<string, string> handles);
            CadDocument patched = Open(text);
            CadDocument whole = Open(text);
            patched.GetDisplay(patched.ModelSpace);

            foreach (CadDocument document in new[] { patched, whole })
            {
                CadCommandSession session = Session(document);
                Run(session, "BREAK", new[] { handles["break"] }, "F", P(40, 0), P(60, 0));
                Run(session, "BREAK", new[] { handles["offset"] }, "F", P(70, 200), P(80, 200));
            }

            Same(patched, whole, "two breaks");
        }

        private static IReadOnlyList<DxfEntity> Order(CadSpace space) =>
            space.Block.DrawOrderTable?.GetFullDrawOrder() ?? (IReadOnlyList<DxfEntity>)space.Block.ToList();

        /// <summary>The model space as drawn, the back first: the height of each line's first end.</summary>
        private static string Heights(CadDocument document) =>
            string.Join(" ", Order(document.ModelSpace).OfType<DxfLine>().Select(l => l.StartPoint.Y));

        [Theory]
        // Whichever was selected first, the pieces of the one drawn first stay under those of the other.
        [InlineData(false)]
        [InlineData(true)]
        public void ExplodeOfTwoObjectsWithNothingOverThemKeepsTheirOrder(bool reversed)
        {
            CadDocument document = Blank();
            var handles = new List<string>();

            foreach (double y in new[] { 0.0, 10.0 })
            {
                var polyline = new DxfPolyline();
                polyline.AddVertexAt(0, P(0, y), 0, 0, 0);
                polyline.AddVertexAt(1, P(50, y), 0, 0, 0);
                polyline.AddVertexAt(2, P(90, y), 0, 0, 0);
                document.Database.ModelSpace.AppendEntity(polyline);
                handles.Add(polyline.Handle);
            }

            if (reversed)
            {
                handles.Reverse();
            }

            Run(Session(document), "EXPLODE", handles.ToArray(), Enter);

            Assert.Equal("0 0 10 10", Heights(document));
        }

        [Fact]
        public void APieceBrokenAgainAndAgainStaysUnderWhatWasOverItsLine()
        {
            CadDocument document = Blank();
            var line = new DxfLine(P3(0, 0), P3(100, 0));
            document.Database.ModelSpace.AppendEntity(line);
            var circle = new DxfCircle(P3(50, 0), GeoVector3.ZAxis, 80);
            document.Database.ModelSpace.AppendEntity(circle);
            CadCommandSession session = Session(document);
            Run(session, "ZOOM", "C", P(50, 0), "200");
            string next = line.Handle;

            for (int i = 0; i < 4; i++)
            {
                Run(session, "BREAK", new[] { next }, "F", P(20 * i + 10, 0), P(20 * i + 15, 0));
                next = document.ModelSpace.Block.Last().Handle;
                document.GetDisplay(document.ModelSpace);
            }

            Assert.Equal(
                new[] { "0", "15", "35", "55", "75", "circle" },
                Order(document.ModelSpace)
                    .Select(e => e is DxfLine piece ? Math.Round(piece.StartPoint.X).ToString() : "circle")
            );
        }

        [Fact]
        public void ABreakInTheBlockEditorKeepsThePlaceThroughTheSave()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "B" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(P3(0, 0), P3(100, 0)));
            block.AppendEntity(new DxfCircle(P3(50, 0), GeoVector3.ZAxis, 30));
            document.Database.ModelSpace.AppendEntity(new DxfBlockReference(P3(0, 0), block));
            CadCommandSession session = Session(document);

            Run(session, "-BEDIT", "B", "ZOOM", "C", P(50, 0), "200");
            string handle = document.CurrentSpace.Block.First(e => e is DxfLine).Handle;
            Run(session, "BREAK", new[] { handle }, "F", P(40, 0), P(60, 0));
            document.GetDisplay(document.CurrentSpace);
            Run(session, "BSAVE", "BCLOSE");

            Assert.Equal(
                new[] { "DxfLine", "DxfLine", "DxfCircle" },
                (block.DrawOrderTable?.GetFullDrawOrder() ?? (IEnumerable<DxfEntity>)block).Select(e =>
                    e.GetType().Name
                )
            );
        }
    }
}
