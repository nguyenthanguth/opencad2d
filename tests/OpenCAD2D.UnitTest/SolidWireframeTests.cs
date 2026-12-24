using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// 3DSOLIDs are drawn, selected, snapped and measured by their wires as AutoCAD 2021 does in 2D Wireframe: edges and
    /// isolines are drawn and picked, the edges are snapped to, and the faces between the wires are not picked. The
    /// shapes are <see cref="SolidDrawings"/>.
    /// </summary>
    public class SolidWireframeTests : IDisposable
    {
        private const string Box = "157";
        private const string Cylinder = "15B";
        private const string Sphere = "15F";
        private const string Scaled = "184";

        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Open(DxfDatabase database = null)
        {
            var stream = new System.IO.MemoryStream(
                System.Text.Encoding.ASCII.GetBytes(database?.ToText() ?? SolidDrawings.Text())
            );
            CadCommandSession session = Session(CadDocument.Open(stream, "solids.dxf"));
            session.SnapAperture = 1.0;
            Run(session, "ZOOM", "C", "200,10", "534");
            return session;
        }

        private static List<DisplayItem2> Items(CadCommandSession session, string handle) =>
            session
                .Document.GetDisplay(session.Document.ModelSpace)
                .Items.Where(i => string.Equals(i.Handle, handle, StringComparison.OrdinalIgnoreCase))
                .ToList();

        private static string Lisp(CadCommandSession session, string form) => LispEntityTests.Value(session, form);

        // What OSNAP gives at a point, the view 53.4 high about it, as the aperture is then 1 unit.
        private static string Snap(CadCommandSession session, string x, string y, string mode)
        {
            Run(session, "ZOOM", "C", x + "," + y, "53.4");
            return Lisp(session, "(osnap '(" + x + " " + y + ") \"_" + mode + "\")");
        }

        private static double[] Numbers(string list) =>
            list.Trim('(', ')', ' ')
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(n => double.Parse(n, CultureInfo.InvariantCulture))
                .ToArray();

        private static void Near(string actual, double x, double y)
        {
            Assert.NotEqual("nil", actual);
            Assert.Equal(x, Numbers(actual)[0], 3);
            Assert.Equal(y, Numbers(actual)[1], 3);
        }

        // The extents of the drawing as ZOOM Extents leaves them in EXTMIN and EXTMAX.
        private static double[] Extents(CadCommandSession session)
        {
            Run(session, "ZOOM", "E");
            double[] min = Numbers(Lisp(session, "(getvar \"EXTMIN\")"));
            double[] max = Numbers(Lisp(session, "(getvar \"EXTMAX\")"));
            return new[] { min[0], min[1], max[0], max[1] };
        }

        [Fact]
        public void EverySolidOfAnOpenedDrawingIsDrawn_AndADxfWithoutIsolinesTakesEight()
        {
            CadCommandSession session = Open();

            Assert.Equal(8, session.Document.Database.Isolines);
            Assert.Equal("8", Lisp(session, "(getvar \"ISOLINES\")"));
            Assert.Empty(session.Document.ReadLosses);
            foreach (string handle in new[] { Box, Cylinder, Sphere, "163", "167", "16B", "174", "175", Scaled })
            {
                Assert.NotEmpty(Items(session, handle));
            }

            Assert.Equal(12, Items(session, Box).Count);
        }

        [Fact]
        public void IsolinesIsKeptInTheDrawing_AndTheWiresFollowItAtRegen()
        {
            CadCommandSession session = Open();
            int at8 = Items(session, Cylinder).Count;

            Run(session, "ISOLINES", "0");

            Assert.Equal(0, session.Document.Database.Isolines);
            Run(session, "REGEN");
            Assert.Equal(2, Items(session, Cylinder).Count);
            Assert.True(at8 > 2);
            Assert.Equal("0", Lisp(session, "(getvar \"ISOLINES\")"));
            Assert.Contains("ISOLINES", DxfDatabase.Parse(session.Document.Database.ToText()).ToText());
            Assert.Equal(0, DxfDatabase.Parse(session.Document.Database.ToText()).Isolines);

            Run(session, "ISOLINES", "3000");
            Run(session, Esc);
            Assert.Equal(0, session.Document.Database.Isolines);
        }

        [Fact]
        public void ASphereWithNoIsolineStillCountsInTheExtents()
        {
            CadCommandSession session = Open();
            Run(
                session,
                "ERASE",
                session.Document.Database.ModelSpace.Select(e => e.Handle).Where(h => h != Sphere).ToArray(),
                Enter
            );
            Run(session, "ISOLINES", "0", "REGEN");

            double[] box = Extents(session);

            Assert.Equal(85.0, box[0], 6);
            Assert.Equal(-5.0, box[1], 6);
            Assert.Equal(115.0, box[2], 6);
            Assert.Equal(25.0, box[3], 6);
        }

        [Fact]
        public void TheExtentsTakeInEverySolid()
        {
            double[] box = Extents(Open());

            Assert.Equal(0.0, box[0], 3);
            Assert.Equal(-15.412, box[1], 3);
            Assert.Equal(420.0, box[2], 3);
            Assert.Equal(35.0, box[3], 3);
        }

        [Theory]
        // An edge of the box, the rim of the cylinder, and a meridian of the sphere picked; inside a face nothing is.
        [InlineData("'(15 0)", "157")]
        [InlineData("'(50 10)", "15B")]
        [InlineData("'(100 20)", "15F")]
        [InlineData("'(15 6)", null)]
        [InlineData("'(63 13)", null)]
        public void APickTakesASolidByItsWiresOnly(string at, string handle)
        {
            CadCommandSession session = Open();

            string taken = Lisp(session, "(cdr (assoc 5 (entget (ssname (ssget " + at + ") 0))))");

            if (handle == null)
            {
                Assert.DoesNotContain("\"", taken);
            }
            else
            {
                Assert.Equal("\"" + handle + "\"", taken);
            }
        }

        [Fact]
        public void AWindowAndACrossingTakeSolids_ACrossingInsideAFaceDoesNot()
        {
            CadCommandSession session = Open();

            Assert.Equal("2", Lisp(session, "(sslength (ssget \"_W\" '(-1 -16) '(75 36)))"));
            Assert.Equal("1", Lisp(session, "(sslength (ssget \"_C\" '(25 5) '(40 8)))"));
            Assert.Equal("nil", Lisp(session, "(ssget \"_C\" '(4 4) '(8 8))"));
        }

        [Fact]
        public void TheEdgesAreSnappedTo()
        {
            CadCommandSession session = Open();

            Near(Snap(session, "30.2", "20.2", "end"), 30, 20);
            Near(Snap(session, "15", "0.2", "mid"), 15, 0);
            Near(Snap(session, "70", "10.2", "qua"), 70, 10);
            Near(Snap(session, "67", "17", "cen"), 60, 10);
        }

        [Fact]
        public void TheIsolinesAreNotSnappedTo()
        {
            CadCommandSession session = Open();

            // A sphere has isolines only: in the top view its outline is one of them.
            Assert.Equal("nil", Snap(session, "115", "10", "nea"));
            Assert.Equal("nil", Snap(session, "100", "18", "nea"));
            Assert.Equal("nil", Snap(session, "100", "10", "int"));
        }

        [Fact]
        public void AMovedSolidIsDrawnWhereItGoes_AndUndoBringsItBack()
        {
            CadCommandSession session = Open();
            Assert.Equal("nil", Lisp(session, "(ssget '(15 100))"));

            Run(session, "MOVE", new[] { Box, Cylinder }, Enter, "0,0", "0,100");

            Near(Snap(session, "30.2", "120.2", "end"), 30, 120);
            Near(Snap(session, "67", "117", "cen"), 60, 110);
            Assert.Equal(120.0, Extents(session)[3], 3);

            // The zooms of the snaps are steps of undo too.
            while (session.Document.NextUndo.Name == "ZOOM")
            {
                session.Document.Undo();
            }

            session.Document.Undo();
            Near(Snap(session, "30.2", "20.2", "end"), 30, 20);
        }

        [Fact]
        public void CopiedAndTurnedSolidsAreDrawnThere()
        {
            CadCommandSession session = Open();

            Run(session, "COPY", new[] { Box }, Enter, "0,0", "0,100", Enter);
            Near(Snap(session, "30.2", "120.2", "end"), 30, 120);
            Near(Snap(session, "30.2", "20.2", "end"), 30, 20);

            Run(session, "ROTATE", new[] { Box }, Enter, "0,0", "90");
            Near(Snap(session, "-20.2", "30.2", "end"), -20, 30);
            Assert.Equal("nil", Snap(session, "30.2", "20.2", "end"));
        }

        [Fact]
        public void StretchMovesASolidThatIsWhollyInTheWindow()
        {
            CadCommandSession session = Open();

            Run(session, "STRETCH", "C", "35,25", "-5,-5", Enter, "0,0", "0,100");

            Near(Snap(session, "30.2", "120.2", "end"), 30, 120);
        }

        [Theory]
        // AutoCAD 2021's GetGripPoints: the vertices of a box, the two centres of a cylinder, the centre of a sphere, the
        // centre of the base and the apex of a cone, the vertices and hole centres of a box with a hole.
        [InlineData("157", 4)]
        [InlineData("15B", 1)]
        [InlineData("15F", 1)]
        [InlineData("16B", 5)]
        [InlineData("174", 4)]
        public void ASolidHasTheGripsOfItsPoints_OneForThoseThatLieOnOneAnotherInPlan(string handle, int grips)
        {
            CadCommandSession session = Open();

            Assert.Equal(grips, CadGrips.ShownAt(session.Document, session.Document.FindEntity(handle), 0.0).Count);
        }

        [Fact]
        public void ABlockOfASolidScaledUnevenlyIsDrawnAndMeasured()
        {
            CadCommandSession session = Open();

            Assert.NotEmpty(Items(session, Scaled));
            Assert.Equal("\"184\"", Lisp(session, "(cdr (assoc 5 (entget (ssname (ssget '(420 10)) 0))))"));
        }

        [Fact]
        public void ListAndPropertiesSayWhatIsKnown()
        {
            CadCommandSession session = Open();

            Run(session, "LIST", new[] { Box }, Enter);
            Run(session, Esc);

            string said = string.Join("\n", session.History);
            Assert.Contains("History = None", said);
            Assert.Contains("Bounding Box", said);
            Assert.Contains(
                CadProperties
                    .Describe(session.Document, session.Document.ModelSpace, new[] { Box })
                    .Groups.SelectMany(g => g.Rows),
                r => r.Label == "Maximum X" && r.Value == "30.0000"
            );
        }

        [Fact]
        public void ASurfaceThatIsNotReadWholeIsSaidWhenTheDrawingOpens()
        {
            // The face of the box's top and bottom renamed to a kind of surface no reader knows.
            string text = SolidDrawings.Text().Replace(Encoded("plane-surface"), Encoded("blobb-surface"));

            var stream = new System.IO.MemoryStream(System.Text.Encoding.ASCII.GetBytes(text));
            CadDocument document = CadDocument.Open(stream, "solids.dxf");

            string lost = Assert.Single(document.ReadLosses);
            Assert.Contains("cannot be drawn whole", lost);
        }

        [Fact]
        public void IsolinesSetIsDrawnAtTheNextRegenAsInAutoCad()
        {
            CadCommandSession session = Open();
            int at8 = Items(session, Cylinder).Count;

            Run(session, "ISOLINES", "0");

            Assert.Equal(at8, Items(session, Cylinder).Count);
        }

        // SAT in a DXF is written with each character c above the space as 159 - c.
        private static string Encoded(string sat) =>
            new string(sat.Select(c => c <= ' ' ? c : (char)(159 - c)).ToArray());
    }
}
