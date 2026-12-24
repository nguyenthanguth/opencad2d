using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// The points of solids that are no end of an edge (apexes, centres of spheres and tori), and solids in references that are
    /// tilted or seen through a viewport with a 3D view, as AutoCAD 2021 gives them. The shapes are <see cref="SolidDrawings"/>.
    /// </summary>
    public class SolidPointsAndViewsTests : IDisposable
    {
        private const string LyingCone = "157";
        private const string TwoSpheres = "15B";
        private const string HalfTorus = "163";
        private const string Lemon = "168";
        private const string Surface = "16D";

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Open(string text)
        {
            CadCommandSession session = Session(
                CadDocument.Open(new MemoryStream(Encoding.ASCII.GetBytes(text)), "solids.dxf")
            );
            session.SnapAperture = 1.0;
            return session;
        }

        private static CadCommandSession Rounds() => Open(SolidDrawings.RoundsText());

        private static CadCommandSession Shapes() => Open(SolidDrawings.Text());

        // What OSNAP gives at a point, the view 53.4 high about it, as the aperture is then 1 unit.
        private static string Snap(CadCommandSession session, string x, string y, string mode)
        {
            Run(session, "ZOOM", "C", x + "," + y, "53.4");
            return LispEntityTests.Value(session, "(osnap '(" + x + " " + y + ") \"_" + mode + "\")");
        }

        private static void Near(string actual, double x, double y)
        {
            Assert.NotEqual("nil", actual);
            double[] at = actual
                .Trim('(', ')', ' ')
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(n => double.Parse(n, CultureInfo.InvariantCulture))
                .ToArray();
            Assert.Equal(x, at[0], 3);
            Assert.Equal(y, at[1], 3);
        }

        private static List<DisplayItem2> Items(DisplayList2 list, string handle) =>
            list.Items.Where(i => string.Equals(i.Handle, handle, StringComparison.OrdinalIgnoreCase)).ToList();

        // The boxes of what is drawn, which are the same whatever a curve is drawn by, sorted.
        private static string[] Drawn(IEnumerable<DisplayItem2> items) =>
            items
                .Select(i =>
                    string.Join(
                        " ",
                        new[] { i.Bounds.MinX, i.Bounds.MinY, i.Bounds.MaxX, i.Bounds.MaxY }.Select(v =>
                            (Math.Round(v, 3) + 0.0).ToString("0.000", CultureInfo.InvariantCulture)
                        )
                    )
                )
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToArray();

        [Theory]
        // AutoCAD 2021's GetGripPoints: centre and apex of a cone, each sphere of a solid of two, the two ring ends of half a
        // torus, the two tips of a lemon, and the centre of the box of a surface.
        [InlineData(LyingCone, "0,-30 0,0")]
        [InlineData(TwoSpheres, "50,0 90,0")]
        [InlineData(HalfTorus, "150,-20 150,20")]
        [InlineData(Lemon, "220,-14.142 220,14.142")]
        [InlineData(Surface, "270,5")]
        public void TheGripsAreThoseOfAutoCad(string handle, string points)
        {
            CadCommandSession session = Rounds();

            string[] at = CadGrips
                .ShownAt(session.Document, session.Document.FindEntity(handle), 0.0)
                .Select(g =>
                    (Math.Round(g.Point.X, 3) + 0.0).ToString(CultureInfo.InvariantCulture)
                    + ","
                    + (Math.Round(g.Point.Y, 3) + 0.0).ToString(CultureInfo.InvariantCulture)
                )
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(points.Split(' ').OrderBy(s => s, StringComparer.Ordinal), at);
        }

        [Theory]
        [InlineData("8")]
        [InlineData("0")]
        public void AnApexIsAnEndpoint_AtAnyIsolines(string isolines)
        {
            CadCommandSession session = Rounds();
            Run(session, "ISOLINES", isolines, "REGEN");

            Near(Snap(session, "0.3", "-30.2", "end"), 0, -30);
            Near(Snap(session, "0.3", "-30.2", "nea"), 0, -30);
            Near(Snap(session, "220.2", "14.3", "end"), 220, 14.142);
            Assert.Equal("nil", Snap(session, "0.3", "-30.2", "int"));
            Assert.Equal("nil", Snap(session, "0.3", "-30.2", "cen"));
            Assert.Equal("nil", Snap(session, "0.3", "-30.2", "mid"));

            // The apex is a point to snap to: no plot has a dot of it.
            Assert.All(
                Items(session.Document.GetDisplay(session.Document.ModelSpace), Lemon)
                    .Where(i => !i.IsIsoline && i.Bounds.Width + i.Bounds.Height == 0.0),
                i => Assert.True(i.IsNotPlotted)
            );
        }

        [Fact]
        public void ThePoleOfASphereIsNoEndpoint()
        {
            Assert.Equal("nil", Snap(Shapes(), "100", "10", "end"));
            Assert.Equal("nil", Snap(Rounds(), "50", "0", "end"));
        }

        [Fact]
        public void TheIsolinesOfASphereAndATorusGiveTheirCentre_ThoseOfAConeAndACylinderNone()
        {
            CadCommandSession shapes = Shapes();
            CadCommandSession rounds = Rounds();

            Near(Snap(shapes, "115", "10", "cen"), 100, 10);
            Near(Snap(shapes, "215", "10", "cen"), 190, 10);
            Near(Snap(rounds, "60", "0", "cen"), 50, 0);
            Near(Snap(rounds, "100", "0", "cen"), 90, 0);
            Assert.Equal("nil", Snap(rounds, "0.1", "-15", "cen"));

            Run(shapes, "ISOLINES", "0", "REGEN");
            Assert.Equal("nil", Snap(shapes, "115", "10", "cen"));
        }

        [Theory]
        // One corner of the box, and the apex alone of the lying cone, take the whole; an edge with no point in the window, none.
        [InlineData(false, "35,25", "25,15", "30.2", "120.2", "30", "120")]
        [InlineData(false, "20,5", "10,-5", "30.2", "20.2", "30", "20")]
        [InlineData(true, "5,-25", "-5,-35", "0.3", "70.2", "0", "70")]
        public void StretchMovesTheWholeSolidByAnyPointInTheWindow(
            bool rounds,
            string first,
            string second,
            string nearX,
            string nearY,
            string x,
            string y
        )
        {
            CadCommandSession session = rounds ? Rounds() : Shapes();

            Run(session, "STRETCH", "C", first, second, Enter, "0,0", "0,100");

            Near(
                Snap(session, nearX, nearY, "end"),
                double.Parse(x, CultureInfo.InvariantCulture),
                double.Parse(y, CultureInfo.InvariantCulture)
            );
        }

        // A drawing whose CYL block, a cylinder, is placed by a reference moved so, beside a copy of the cylinder moved so.
        private static DxfDatabase Placed(GeoTransform3 by, out string reference, out string solid)
        {
            DxfDatabase database = SolidDrawings.Database();
            foreach (DxfEntity entity in database.ModelSpace.ToList())
            {
                entity.Erase();
            }

            var insert = new DxfBlockReference(GeoPoint3.Origin, database.BlockTable["CYL"]);
            database.ModelSpace.AppendEntity(insert);
            insert.TransformBy(by);
            DxfEntity copy = database.BlockTable["CYL"].Single().GetTransformedCopy(by);
            database.ModelSpace.AppendEntity(copy);
            reference = insert.Handle;
            solid = copy.Handle;
            return database;
        }

        [Fact]
        public void ASolidInATiltedReferenceIsDrawnAsTheSolidTilted()
        {
            GeoTransform3 by =
                GeoTransform3.Translation(new GeoVector3(40, 25, 3))
                * GeoTransform3.RotationZ(0.4)
                * GeoTransform3.RotationX(0.9);
            CadDocument document = CadDocument.From(Placed(by, out string reference, out string solid), "tilt.dxf");
            DisplayList2 shown = document.GetDisplay(document.ModelSpace);

            Assert.NotEmpty(Items(shown, solid));
            Assert.Equal(Drawn(Items(shown, solid)), Drawn(Items(shown, reference)));
        }

        [Fact]
        public void ASolidInABlockIsSeenInA3DViewAsTheSolidIs()
        {
            DxfDatabase database = Placed(
                GeoTransform3.Translation(new GeoVector3(10, 5, 0)),
                out string reference,
                out string solid
            );
            DxfLayout sheet = database.Layouts.First(l => l.LayoutName == "Layout1");
            sheet.Initialize();
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(150, 100, 0),
                Width = 200,
                Height = 150,
                ViewHeight = 300,
                ViewCenter = new GeoPoint2(0, 0),
            };
            sheet.BlockTableRecord.AppendEntity(viewport);
            viewport.On = true;
            viewport.ViewDirection = new GeoVector3(1, -1, 1);
            CadDocument document = CadDocument.From(database, "iso.dxf");

            DisplayList2 seen = document
                .GetDisplay(document.Spaces.First(s => !s.IsModel))
                .Items.OfType<DisplayViewport2>()
                .Single(v => v.Handle != null)
                .Model;

            Assert.NotEmpty(Items(seen, solid));
            Assert.Equal(Drawn(Items(seen, solid)), Drawn(Items(seen, reference)));
        }

        [Fact]
        public void TheDashesOfAnEdgeAreLaidOutAsThoseOfALine()
        {
            CadCommandSession session = Shapes();
            DxfDatabase database = session.Document.Database;
            var dashed = new DxfLinetypeTableRecord { Name = "DASHED" };
            dashed.NumDashes = 2;
            dashed.SetDashLengthAt(0, 6.0);
            dashed.SetDashLengthAt(1, -4.0);
            database.LinetypeTable.Add(dashed);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0)) { Linetype = "DASHED" };
            database.ModelSpace.AppendEntity(line);
            session.Document.FindEntity("157").Linetype = "DASHED";
            Run(session, "REGEN");
            DisplayList2 shown = session.Document.GetDisplay(session.Document.ModelSpace);

            DisplayStyle Style(string handle) =>
                Items(shown, handle).First(i => i.Bounds.MaxY < 0.001 && i.Bounds.MaxX - i.Bounds.MinX > 29.0).Style;

            Assert.NotNull(Style(line.Handle).Dashes);
            Assert.True(Style(line.Handle).DashPhase > 0.0 || Style(line.Handle).DashExtendStart > 0.0);
            Assert.Equal(Style(line.Handle).Dashes, Style("157").Dashes);
            Assert.Equal(Style(line.Handle).DashPhase, Style("157").DashPhase, 9);
            Assert.Equal(Style(line.Handle).DashExtendStart, Style("157").DashExtendStart, 9);
        }

        [Fact]
        public void RefEditPicksASolidInAReferenceScaledUnevenly()
        {
            CadDocument document = Shapes().Document;

            // CYL is drawn 40 by 20 about (400, 10).
            Assert.NotNull(document.FindRefEditObject(new[] { "184" }, new GeoPoint2(415, 12), 1.0));
            Assert.Null(document.FindRefEditObject(new[] { "184" }, new GeoPoint2(425, 12), 1.0));
            Assert.Single(document.FindRefEditObjects(new[] { "184" }, new GeoPoint2(375, -5), new GeoPoint2(425, 25)));
        }

        [Fact]
        public void ACopyOfASphereIsHeldByTheCornerOfItsBox_AndAnArraySpacedByIt()
        {
            CadCommandSession session = Shapes();
            session.Clipboard = new CadMemoryClipboard();

            Run(session, "COPYCLIP", new[] { "15F" }, Enter);
            Run(session, "PASTECLIP", "500,500");
            DisplayBox pasted = session.Document.GetDisplay(session.Document.ModelSpace).Bounds;
            Assert.Equal(530.0, pasted.MaxX, 6);
            Assert.Equal(530.0, pasted.MaxY, 6);

            // Half as much again as the sphere is wide, 30, as AutoCAD spaces the columns.
            Run(session, "ARRAYRECT", new[] { "15F" }, Enter, "COU", "2", "1", "X");
            DxfEntity second = session.Document.Database.ModelSpace.Last();
            Assert.Equal(130.0, CadSolids.ExtentsOf(second).Min.X, 6);
        }

        [Fact]
        public void TheBoxOfASolidInABlockIsWrittenInTheJson()
        {
            CadDocument document = CadDocument.From(
                Placed(GeoTransform3.Translation(new GeoVector3(100, 50, 0)), out _, out _),
                "json.dxf"
            );

            string json = CadDrawingJson.Write(document, null).Replace(" ", "").Replace("\n", "").Replace("\r", "");

            Assert.Contains("\"box\":[90,40,110,60]", json);
            Assert.DoesNotContain("\"box\":null", json);
        }
    }
}
