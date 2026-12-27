using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A HELIX in the app, against AutoCAD 2021's console: the helix is the one its HELIX command makes about (0, 0) with a
    /// base radius of 30, a top radius of 10, 3 turns and a height of 40 (flat: a height of nought).
    /// </summary>
    public class HelixTests
    {
        private static DxfHelix Add(CadDocument document, double height = 40.0)
        {
            var helix = new DxfHelix(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(30, 0, 0),
                new GeoVector3(0, 0, 1),
                10.0,
                3.0,
                height / 3.0
            );
            document.Database.ModelSpace.AppendEntity(helix);
            return helix;
        }

        private static CadCommandSession Made(out CadDocument document, out string handle, double height = 40.0)
        {
            document = Blank();
            handle = Add(document, height).Handle;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.SnapAperture = 1.0;
            Run(session, "ZOOM", "C", "0,0", "80");
            Run(
                session,
                "(progn (vl-load-com) (setq h (handent \""
                    + handle
                    + "\")) (setvar \"OSMODE\" 0) (setvar \"TRIMEXTENDMODE\" 0) (princ))"
            );
            return session;
        }

        private static string Eval(CadCommandSession session, string form) => Run(session, form).History.Last().Trim();

        private static double[] Point(CadCommandSession session, string form)
        {
            string line = Eval(session, form);
            return line == "nil"
                ? null
                : line.Trim('(', ')')
                    .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(p => double.Parse(p, CultureInfo.InvariantCulture))
                    .ToArray();
        }

        private static void AssertAt(double[] actual, double x, double y, double z, double within = 2E-3)
        {
            Assert.NotNull(actual);
            Assert.InRange(actual[0], x - within, x + within);
            Assert.InRange(actual[1], y - within, y + within);
            Assert.InRange(actual[2], z - within, z + within);
        }

        private static List<string> Types(CadDocument document) =>
            document
                .Database.ModelSpace.Select(e => e.GetType().Name.Substring(3).ToUpperInvariant())
                .OrderBy(t => t, StringComparer.Ordinal)
                .ToList();

        private static DxfHelix Helix(CadDocument document, string handle) => (DxfHelix)document.FindEntity(handle);

        [Fact]
        public void ItsSnapsAreAutoCads()
        {
            CadCommandSession session = Made(out _, out _);
            string near =
                "(vlax-curve-getPointAtDist h (* 0.3 (vlax-curve-getDistAtParam h (vlax-curve-getEndParam h))))";

            AssertAt(Point(session, "(osnap '(30.0 0.1 0.0) \"end\")"), 30, 0, 0);
            AssertAt(Point(session, "(osnap '(10.0 0.1 40.0) \"end\")"), 10, 0, 40);
            AssertAt(Point(session, "(osnap " + near + " \"mid\")"), 13.0521, 18.1169, 15.3418, 2E-2);
            AssertAt(Point(session, "(osnap " + near + " \"cen\")"), 0, 0, 0);
            Assert.Null(Point(session, "(osnap " + near + " \"qua\")"));
            Assert.Null(Point(session, "(osnap '(0.0 0.0 0.0) \"cen\")"));
        }

        [Fact]
        public void ItHasTwoGripsAndAGripDragsItAsStretchDoes()
        {
            CadCommandSession session = Made(out CadDocument document, out string handle);
            IReadOnlyList<CadGrip> grips = CadGrips.Of(document.FindEntity(handle));

            Assert.Equal(2, grips.Count);
            Near(P(30, 0), grips[0].Point, 1E-9);
            Near(P(10, 0), grips[1].Point, 1E-9);
            Assert.True(CadGrips.Drag(document, handle, 0, P(35, 7)).Succeeded);
            Assert.Equal(35.69, Helix(document, handle).BaseRadius, 2);
            Assert.Equal(11.898, Helix(document, handle).TopRadius, 3);

            Run(session, "U");
            Assert.Equal(30.0, Helix(document, handle).BaseRadius, 9);
            Run(session, "REDO");
            Assert.Equal(35.69, Helix(document, handle).BaseRadius, 2);
        }

        [Theory]
        [InlineData("-50,-50", "50,50", 35.693, 19.102)]
        [InlineData("5,-5", "15,5", 30.0, 16.553)]
        [InlineData("-5,-5", "5,5", 30.0, 10.0)]
        public void StretchTakesItByItsTwoEnds(string first, string second, double baseRadius, double top)
        {
            CadCommandSession session = Made(out CadDocument document, out string handle);

            Run(session, "(command \"_.STRETCH\" \"_C\" \"" + first + "\" \"" + second + "\" \"\" \"0,0\" \"5,7\")");

            Assert.Equal(baseRadius, Helix(document, handle).BaseRadius, 3);
            Assert.Equal(top, Helix(document, handle).TopRadius, 3);
            Near(new GeoPoint3(0, 0, 0), Helix(document, handle).AxisBasePoint, 1E-9);
        }

        [Theory]
        [InlineData("(command \"_.MOVE\" h \"\" \"0,0\" \"5,7\")")]
        [InlineData("(command \"_.ROTATE\" h \"\" \"0,0\" \"90\")")]
        [InlineData("(command \"_.SCALE\" h \"\" \"0,0\" \"2\")")]
        [InlineData("(command \"_.MIRROR\" h \"\" \"40,0\" \"40,10\" \"_N\")")]
        [InlineData("(command \"_.COPY\" h \"\" \"0,0\" \"100,0\")")]
        [InlineData("(command \"_.-ARRAY\" h \"\" \"_R\" 2 2 100.0 100.0)")]
        public void MovedAndCopiedItStaysAHelixThroughUndoRedoAndSaving(string command)
        {
            CadCommandSession session = Made(out CadDocument document, out _);

            Run(session, command);

            List<string> made = Types(document);
            Assert.All(made, type => Assert.Equal("HELIX", type));
            Run(session, "U");
            Assert.Equal(new[] { "HELIX" }, Types(document));
            Run(session, "REDO");
            Assert.Equal(made, Types(document));
            AssertReopens(document);
        }

        [Theory]
        [InlineData(40.0)]
        [InlineData(0.0)]
        public void ExplodedItIsItsSpline(double height)
        {
            CadCommandSession session = Made(out CadDocument document, out _, height);

            Run(session, "(command \"_.EXPLODE\" h)");

            var spline = Assert.IsType<DxfSpline>(Assert.Single(document.Database.ModelSpace));
            Near(new GeoPoint3(10, 0, height), spline.EndPoint, 1E-4);
            Run(session, "U");
            Assert.Equal(new[] { "HELIX" }, Types(document));
        }

        [Theory]
        [InlineData(40.0, "(command \"_.BREAK\" h \"30,0\" \"0,20\")", "This helix cannot be broken.")]
        [InlineData(0.0, "(command \"_.BREAKATPOINT\" h \"30,0\")", "This helix cannot be broken.")]
        [InlineData(
            40.0,
            "(command \"_.LENGTHEN\" \"_DE\" 5.0 (list h '(30.0 0.0 0.0)) \"\")",
            "Cannot LENGTHEN this object."
        )]
        [InlineData(
            40.0,
            "(command \"_.OFFSET\" 2.0 (list h '(30.0 0.0 0.0)) '(100.0 0.0 0.0) \"\")",
            "Cannot offset that object."
        )]
        [InlineData(40.0, "(command \"_.REVERSE\" h \"\")", "A helix cannot be reversed here.")]
        [InlineData(0.0, "(command \"_.FILLET\" (list h '(30.0 0.0 0.0)))", "Unable to fillet curves.")]
        [InlineData(
            0.0,
            "(command \"_.CHAMFER\" (list h '(30.0 0.0 0.0)))",
            "Cannot chamfer between these two entities."
        )]
        [InlineData(0.0, "(command \"_.SPLINEDIT\" h)", "Object selected is not a spline.")]
        public void WhatCannotBeDoneIsSaidAndNothingIsChanged(double height, string command, string words)
        {
            CadCommandSession session = Made(out CadDocument document, out string handle, height);
            string before = Groups(session);

            Run(session, command, Esc);

            Assert.True(session.History.Any(l => l.Contains(words)), string.Join("\n", session.History));
            Assert.Equal(new[] { "HELIX" }, Types(document));
            Assert.Equal(before, Groups(session));
        }

        private static string Groups(CadCommandSession session) =>
            Eval(session, "(cdr (assoc 100 (entget h)))") + Eval(session, "(entget h)");

        [Fact]
        public void TrimAndExtendLeaveItAndCutAndReachByIt()
        {
            CadCommandSession session = Made(out CadDocument document, out string handle, 0.0);
            string before = Groups(session);
            Run(session, "(progn (command \"_.LINE\" \"0,0\" \"0,50\" \"\") (setq m (entlast)) (princ))");
            var line = (DxfLine)document.Database.ModelSpace.Last();

            // The line run on from the middle is trimmed at the helix's outermost crossing of it, (0, 28.333): the radius a quarter turn in. AutoCAD 2021, whose own spline lies 0.025 off, says 28.309.
            Run(session, "(command \"_.TRIM\" h \"\" (list m '(0.0 45.0 0.0)) \"\")");
            Near(new GeoPoint3(0, 28.3333, 0), line.EndPoint, 2E-3);

            Run(session, "(command \"_.TRIM\" m \"\" (list h '(30.0 0.0 0.0)) \"\")");
            Assert.Contains(session.History, l => l.Contains("Cannot TRIM this object."));

            Run(session, "(progn (command \"_.LINE\" \"50,0\" \"35,0\" \"\") (setq n (entlast)) (princ))");
            var reach = (DxfLine)document.Database.ModelSpace.Last();
            Run(session, "(command \"_.EXTEND\" h \"\" (list n '(36.0 0.0 0.0)) \"\")");
            Near(new GeoPoint3(30, 0, 0), reach.EndPoint, 2E-3);

            Run(session, "(command \"_.EXTEND\" n \"\" (list h '(10.0 0.0 0.0)) \"\")");
            Assert.Contains(session.History, l => l.Contains("Cannot EXTEND this object."));
            Assert.Equal(before, Groups(session));
        }

        [Fact]
        public void AFlatOneIsOffsetAsASpline()
        {
            CadCommandSession session = Made(out CadDocument document, out string handle, 0.0);

            Run(session, "(command \"_.OFFSET\" 2.0 (list h '(30.0 0.0 0.0)) '(100.0 0.0 0.0) \"\")");

            var offset = Assert.Single(document.Database.ModelSpace.OfType<DxfSpline>());
            Near(new GeoPoint3(31.9988, 0.0707, 0), offset.StartPoint, 2E-2);
            Assert.NotNull(document.FindEntity(handle));
            Run(session, "U");
            Assert.Equal(new[] { "HELIX" }, Types(document));
            Run(session, "REDO");
            Assert.Equal(new[] { "HELIX", "SPLINE" }, Types(document));
            AssertReopens(document);
        }

        [Fact]
        public void BlendJoinsItToALine()
        {
            CadCommandSession session = Made(out CadDocument document, out _, 0.0);
            Run(session, "(progn (command \"_.LINE\" \"40,30\" \"40,60\" \"\") (setq m (entlast)) (princ))");

            Run(session, "(command \"_.BLEND\" (list h '(10.0 0.0 0.0)) (list m '(40.0 31.0 0.0)))");

            var spline = Assert.Single(document.Database.ModelSpace.OfType<DxfSpline>());
            Near(new GeoPoint3(10, 0, 0), spline.StartPoint, 1E-4);
            Near(new GeoPoint3(40, 30, 0), spline.EndPoint, 1E-4);
        }

        [Fact]
        public void PropertiesShowsItsRowsAndSetsThem()
        {
            CadCommandSession session = Made(out CadDocument document, out string handle);
            string[] handles = { handle };
            Dictionary<string, CadPropertyRow> rows = CadProperties
                .Describe(document, null, handles)
                .Groups.First(g => g.Title == "Geometry")
                .Rows.ToDictionary(r => r.Label);

            Assert.Equal("Helix", CadProperties.KindOf(document.FindEntity(handle)));
            Assert.Equal("3.0000", rows["Turns"].Value);
            Assert.Equal("40.0000", rows["Height"].Value);
            Assert.Equal("13.3333", rows["Turn Height"].Value);
            Assert.Equal("30.0000", rows["Base Radius"].Value);
            Assert.Equal("10.0000", rows["Top Radius"].Value);
            Assert.Equal("Yes", rows["Counterclockwise"].Value);
            Assert.Equal("Turns", rows["Constrain"].Value);
            Assert.True(rows["Turn Slope"].IsReadOnly);
            Assert.True(rows["Total length"].IsReadOnly);
            Assert.True(rows["Start X"].IsReadOnly);

            Assert.True(CadPropertyEditor.Set(document, handles, "Turns", "5").Succeeded);
            Assert.Equal(40.0, Helix(document, handle).Height, 9);
            Assert.True(CadPropertyEditor.Set(document, handles, "Top Radius", "20").Succeeded);
            Assert.True(CadPropertyEditor.Set(document, handles, "Constrain", "Turn Height").Succeeded);
            Assert.True(CadPropertyEditor.Set(document, handles, "Height", "80").Succeeded);
            Assert.Equal(10.0, Helix(document, handle).Turns, 9);
            Assert.True(CadPropertyEditor.Set(document, handles, "Counterclockwise", "No").Succeeded);
            Assert.False(Helix(document, handle).CounterClockwise);
            Assert.True(CadPropertyEditor.Set(document, handles, "Position X", "5").Succeeded);
            Near(new GeoPoint3(35, 0, 0), Helix(document, handle).StartPoint, 1E-9);
            Assert.False(CadPropertyEditor.Set(document, handles, "Turns", "501").Succeeded);
            Assert.False(CadPropertyEditor.Set(document, handles, "Base Radius", "-1").Succeeded);

            AssertReopens(document);
            Run(session, "U", "U", "U", "U", "U", "U");
            Assert.Equal(3.0, Helix(document, handle).Turns, 9);
            Assert.Equal(10.0, Helix(document, handle).TopRadius, 9);
        }

        [Fact]
        public void LispReadsAndSetsItsProperties()
        {
            CadCommandSession session = Made(out CadDocument document, out string handle);

            Assert.Equal("\"AcDbHelix\"", Eval(session, "(vla-get-ObjectName (vlax-ename->vla-object h))"));
            Assert.Equal("30.0", Eval(session, "(getpropertyvalue h \"BaseRadius\")"));
            Assert.Equal("1", Eval(session, "(ispropertyreadonly h \"TurnSlope\")"));
            Assert.Equal("1", Eval(session, "(ispropertyreadonly h \"TotalLength\")"));
            Assert.Equal("0", Eval(session, "(ispropertyreadonly h \"Turns\")"));
            Run(session, "(setpropertyvalue h \"Turns\" 5.0)");
            Assert.Equal(8.0, Helix(document, handle).TurnHeight, 9);
            Run(session, "(setpropertyvalue h \"Height\" -5.0)");
            Assert.Equal(5.0, Helix(document, handle).Height, 9);
        }

        [Fact]
        public void EntmodStoresWhatItIsGivenAndLeavesTheSpline()
        {
            CadCommandSession session = Made(out CadDocument document, out string handle);

            Run(
                session,
                "(progn (setq d (entget h) on nil d (mapcar (function (lambda (g) (if (equal g '(100 . \"AcDbHelix\")) (setq on T)) (if (and on (= (car g) 41)) (cons 41 5.0) g))) d)) (entmod d) (princ))"
            );

            Assert.Equal(5.0, Helix(document, handle).Turns, 9);
            Near(new GeoPoint3(10, 0, 40), Helix(document, handle).EndPoint, 1E-6);
            Assert.Equal(379.889, Helix(document, handle).GetDistanceAtParameter(Helix(document, handle).EndParam), 2);
        }

        [Fact]
        public void ADashedOneIsDashedAlongItsLength()
        {
            CadDocument document = Blank();
            var pattern = new DxfLinetypeTableRecord { Name = "DASH" };
            pattern.PatternLength = 6.0;
            pattern.NumDashes = 2;
            pattern.SetDashLengthAt(0, 4.0);
            pattern.SetDashLengthAt(1, -2.0);
            document.Database.LinetypeTable.Add(pattern);
            DxfHelix helix = Add(document, 0.0);
            helix.Linetype = "DASH";
            DxfSpline spline = helix.Spline;
            spline.TransformBy(GeoTransform3.Translation(new GeoVector3(100, 0, 0)));
            document.Database.ModelSpace.AppendEntity(spline);

            DisplayList2 list = new DisplayBuilder(document.Database).Build(document.Database.ModelSpace, true);

            Assert.Equal(
                list.Items.Count(i => i.Handle == spline.Handle),
                list.Items.Count(i => i.Handle == helix.Handle)
            );
        }

        [Fact]
        public void AHeightBelowNoughtTurnsTheAxisRound()
        {
            CadCommandSession session = Made(out CadDocument document, out string handle);

            // AutoCAD 2021: -5 makes it 5 high down the Z axis, -7 then 7 high up it again, 9 keeps it up.
            Run(session, "(setpropertyvalue h \"Height\" -5.0)");
            Assert.Equal(-1.0, Helix(document, handle).AxisVector.Z, 9);
            Assert.Equal(5.0, Helix(document, handle).Height, 9);
            Assert.Equal(-5.0, Helix(document, handle).EndPoint.Z, 4);
            Run(session, "(setpropertyvalue h \"Height\" -7.0)");
            Assert.Equal(1.0, Helix(document, handle).AxisVector.Z, 9);
            Assert.Equal(7.0, Helix(document, handle).EndPoint.Z, 4);
            Run(session, "(setpropertyvalue h \"Height\" 9.0)");
            Assert.Equal(9.0, Helix(document, handle).EndPoint.Z, 4);
            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Height", "-4").Succeeded);
            Assert.Equal(-4.0, Helix(document, handle).EndPoint.Z, 4);
        }

        [Fact]
        public void AnAxisIsKeptOfLengthOneAndTheStartInThePlaneOfTheBase()
        {
            CadCommandSession session = Made(out CadDocument document, out string handle);

            // AutoCAD 2021 keeps (1, 1, 1) as (0.5774, 0.5774, 0.5774); the helix it makes again then starts at (20, -10, -10).
            Run(session, "(setpropertyvalue h \"AxisVector\" (list 1.0 1.0 1.0))");
            DxfHelix helix = Helix(document, handle);
            Assert.Equal(1.0, helix.AxisVector.Length, 9);
            AssertAt(new[] { helix.StartPoint.X, helix.StartPoint.Y, helix.StartPoint.Z }, 20, -10, -10);
            AssertAt(new[] { helix.EndPoint.X, helix.EndPoint.Y, helix.EndPoint.Z }, 31.259, 19.0115, 19.0115);
            Assert.Equal(24.4949, helix.BaseRadius, 4);
        }

        [Theory]
        [InlineData(0.0, true)]
        [InlineData(40.0, false)]
        public void AreaTakesAFlatOneAsAutoCadDoes(double height, bool has)
        {
            CadCommandSession session = Made(out _, out string handle, height);

            Run(session, "AREA", "O", new[] { handle }, Enter);
            session.Escape();

            // A spiral from 30 to 10 in 3 turns holds pi times 1300, 4084.07 (AutoCAD 2021 says 4080.55, of its spline).
            Assert.Equal(has, session.History.Any(line => line.Contains("Area = 4084.0")));
            Assert.Equal(!has, session.History.Any(line => line.Contains("does not have an area")));
            string said = Eval(session, "(vlax-curve-getArea h)");
            Assert.InRange(
                said == "nil" ? 0.0 : double.Parse(said, CultureInfo.InvariantCulture),
                has ? 4084.0 : 0.0,
                has ? 4084.1 : 0.0
            );
        }

        [Fact]
        public void OneWithNoDataIsPassedOver()
        {
            CadDocument made = Blank();
            Add(made);
            string text = made.Database.ToText();
            int from = text.IndexOf("AcDbSpline", StringComparison.Ordinal);
            int to = text.IndexOf("\n  0\n", from, StringComparison.Ordinal);
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(text.Remove(from, to - from).Insert(from, "AcDbSpline")),
                "no.dxf"
            );
            DxfHelix helix = Assert.Single(document.Database.ModelSpace.OfType<DxfHelix>());
            CadCommandSession session = Session(document);

            document.GetDisplay(document.ModelSpace);
            Assert.Empty(CadGrips.Of(helix));
            Run(session, "(progn (command \"_.STRETCH\" \"_C\" \"-50,-50\" \"50,50\" \"\" \"0,0\" \"5,7\") (princ))");
            Assert.DoesNotContain(session.History, line => line.Contains("error"));
            string handle = helix.Handle;

            // Nothing to leave in its place: it stays as it is.
            Run(session, "EXPLODE", new[] { handle }, Enter);
            Run(session, "OFFSET", "2", new[] { handle }, P(50, 0), Enter);
            Assert.Equal(handle, Assert.Single(document.Database.ModelSpace).Handle);
        }

        [Fact]
        public void TheDrawingAsJsonNamesIt()
        {
            Made(out CadDocument document, out _);

            string json = CadDrawingJson.Write(document, null);

            Assert.Contains("\"kind\":\"HELIX\"", json);
            Assert.Contains("\"turns\":3", json);
            Assert.Contains("\"baseRadius\":30", json);
        }
    }
}
