using System;
using System.Collections.Generic;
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
    /// What the app does with the library of G53 and AutoCAD 2021: the seam of a closed spline with unequal end spans, a
    /// fitted polyline as TRIM's implied edge, a vertex given twice at a polyline's end, and Esc and the percent in a copy
    /// under constraints and in XREF Bind.
    /// </summary>
    public sealed class LibraryG53C70Tests : IDisposable
    {
        private const int Lines = 3000;

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c70-" + Guid.NewGuid().ToString("N"));

        public LibraryG53C70Tests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose() => Directory.Delete(_folder, true);

        private static CadDocument Drawing(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1032");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "c70.dxf");
        }

        private static CadCommandSession Start(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        // The closed cubic of 8 control points whose last knot span is twice its first, its seam smooth.
        private static DxfSpline Unequal()
        {
            var spline = new DxfSpline();
            var points = new List<GeoPoint3>
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(3, 0, 0),
                new GeoPoint3(10, -8, 0),
                new GeoPoint3(5, -20, 0),
                new GeoPoint3(-12, -20, 0),
                new GeoPoint3(-16, -8, 0),
                new GeoPoint3(-6, 0, 0),
                new GeoPoint3(0, 0, 0),
            };
            spline.SetNurbsData(
                3,
                false,
                true,
                false,
                points,
                new List<double> { 0, 0, 0, 0, 1, 2, 3, 4, 6, 6, 6, 6 },
                null
            );
            return spline;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void APointBesideTheSeamOfUnequalSpans_TakesTheSeamByAutoCadsShare(bool splinedit)
        {
            DxfSpline spline = Unequal();
            CadDocument document = Drawing(spline);

            if (splinedit)
            {
                Run(Start(document), "SPLINEDIT", new[] { spline.Handle }, "E", "M", "N", P(3, 6), "X", "X", "X");
            }
            else
            {
                Assert.True(CadGrips.Drag(document, spline.Handle, 1, P(3, 6)).Succeeded);
            }

            // AutoCAD 2021: the seam goes where it keeps the derivative, (2 * (3, 6) + (-6, 0)) / 3.
            DxfSpline moved = Entity<DxfSpline>(document, spline.Handle);
            Near(new GeoPoint3(3, 6, 0), moved.GetControlPointAt(1));
            Near(new GeoPoint3(0, 4, 0), moved.GetControlPointAt(0));
            Near(new GeoPoint3(0, 4, 0), moved.GetControlPointAt(7));
        }

        [Theory]
        // AutoCAD 2021's console: a line at x = -25 trimmed below by a spline-fit and by a fit-curve polyline, Edge Extend.
        [InlineData("S", -39.045706)]
        [InlineData("F", -16.778786)]
        public void TrimOfALine_RunsEverySegmentOfAFittedEdgeOn(string fit, double cut)
        {
            CadDocument document = Drawing(new DxfLine(new GeoPoint3(-25, 60, 0), new GeoPoint3(-25, -60, 0)));
            DxfEntity line = document.ModelSpace.Block.First();
            CadCommandSession session = Start(document);
            Run(session, "PLINE", P(0, 0), P(10, 6), P(20, -2), P(30, 4), P(40, 12), Enter, "PEDIT", "L", fit, Enter);
            string edge = document.ModelSpace.Block.Last(e => !e.IsErased).Handle;

            Run(session, "TRIM", "O", "S", "T", new[] { edge }, Enter, "E", "E", P(-25, -50), Enter);

            DxfLine left = Entity<DxfLine>(document, line.Handle);
            Assert.Equal(cut, Math.Min(left.StartPoint.Y, left.EndPoint.Y), 5);
        }

        [Fact]
        public void ExtendToAFittedEdge_RunsItsEndSegmentsOnOnly()
        {
            // AutoCAD 2021's console: every segment run on would stop the line at y = 12.81.
            var line = new DxfLine(new GeoPoint3(-25, 60, 0), new GeoPoint3(-25, 40, 0));
            CadDocument document = Drawing(line);
            CadCommandSession session = Start(document);
            Run(session, "PLINE", P(0, 0), P(10, 6), P(20, -2), P(30, 4), P(40, 12), Enter, "PEDIT", "L", "S", Enter);
            string edge = document.ModelSpace.Block.Last(e => !e.IsErased).Handle;

            Run(session, "EXTEND", "O", "S", "B", new[] { edge }, Enter, "E", "E", P(-25, 40.5), Enter);

            DxfLine longer = Entity<DxfLine>(document, line.Handle);
            Assert.Equal(-12.818560, Math.Min(longer.StartPoint.Y, longer.EndPoint.Y), 5);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AVertexGivenTwiceAtAnEnd_CarriesNothingOn(bool atEnd)
        {
            var edge = new DxfPolyline();
            double[][] at = atEnd
                ? new[] { new double[] { 0, 0 }, new double[] { 20, 4 }, new double[] { 20, 4 } }
                : new[] { new double[] { 0, 0 }, new double[] { 0, 0 }, new double[] { 20, 4 } };

            for (int i = 0; i < at.Length; i++)
            {
                edge.AddVertexAt(i, new GeoPoint2(at[i][0], at[i][1]), 0, 0, 0);
            }

            double x = atEnd ? 38 : -6;
            var line = new DxfLine(new GeoPoint3(x, 60, 0), new GeoPoint3(x, -60, 0));
            CadDocument document = Drawing(edge, line);
            string before = document.Database.ToText();

            Run(Start(document), "TRIM", "O", "S", "T", new[] { edge.Handle }, Enter, "E", "E", P(x, -50), Enter);

            Assert.Equal(before, document.Database.ToText());
        }

        // A line from (0, 0) to (10, 0) with one from its end to (10, 8), joined, and one constraint more.
        private static CadDocument Corner(out string first, params object[] constraint)
        {
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            CadDocument document = Drawing(line, new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 8, 0)));
            first = line.Handle;
            CadCommandSession session = Start(document);
            session.PickAperture = 0.2;
            Run(session, "GCCOINCIDENT", P(9, 0), P(10, 1));
            Run(session, constraint);
            return document;
        }

        [Fact]
        public void MoveOfAHeldLine_KeepsTheHeldPoint()
        {
            CadDocument document = Corner(out string line, "GCFIX", P(1, 0));

            Run(Start(document), "MOVE", new[] { line }, Enter, "0,0", "7,12");

            // AutoCAD 2021's console: the start GCFIX holds stays, the end goes with the edit.
            DxfLine moved = Entity<DxfLine>(document, line);
            Near(new GeoPoint3(0, 0, 0), moved.StartPoint);
            Near(new GeoPoint3(17, 12, 0), moved.EndPoint);

            // Held there still by the next edit: the nodes are written where the solve left them.
            Run(Start(document), "MOVE", new[] { line }, Enter, "0,0", "1,1");
            Near(new GeoPoint3(0, 0, 0), Entity<DxfLine>(document, line).StartPoint);
            Near(new GeoPoint3(18, 13, 0), Entity<DxfLine>(document, line).EndPoint);
        }

        [Fact]
        public void RotateOfALevelLine_TurnsItAsAutoCad()
        {
            CadDocument document = Corner(out string line, "GCHORIZONTAL", P(3, 0));

            Run(Start(document), "ROTATE", new[] { line }, Enter, "0,0", "30");

            // AutoCAD 2021's console: level again about the end the line shares.
            DxfLine turned = Entity<DxfLine>(document, line);
            Near(new GeoPoint3(-1.339746, 5, 0), turned.StartPoint, 1E-4);
            Near(new GeoPoint3(8.660254, 5, 0), turned.EndPoint, 1E-4);
        }

        [Theory]
        [InlineData("MOVE")]
        [InlineData("LISP")]
        [InlineData("transaction")]
        public void AHeldCircleMovedByAnyWay_StaysWhereItIsHeld(string way)
        {
            var circle = new DxfCircle(new GeoPoint3(30, 20, 0), new GeoVector3(0, 0, 1), 5);
            CadDocument document = Drawing(circle);
            Run(Start(document), "GCFIX", P(35, 20));

            if (way == "MOVE")
            {
                Run(Start(document), "MOVE", new[] { circle.Handle }, Enter, "0,0", "7,12");
            }
            else if (way == "LISP")
            {
                Run(
                    Start(document),
                    "(vl-load-com)(vla-move (vlax-ename->vla-object (handent \""
                        + circle.Handle
                        + "\")) (vlax-3d-point '(0 0 0)) (vlax-3d-point '(7 12 0)))"
                );
            }
            else
            {
                CadDocument.CadOpenLevel level = document.OpenForEdit("Move");
                DxfEntity open = document.FindEntity(circle.Handle);
                document.OpenEdit.Changing(open);
                open.TransformBy(GeoTransform3.Translation(new GeoVector3(7, 12, 0)));
                level.Commit();
            }

            Near(new GeoPoint3(30, 20, 0), Entity<DxfCircle>(document, circle.Handle).Center);
        }

        private static DxfDatabase Many()
        {
            var database = new DxfDatabase("AC1032");

            for (int i = 0; i < Lines; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i + 0.5, 0)));
            }

            return database;
        }

        private static string[] All(CadDocument document) =>
            document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        // Esc goes down once a meter of the label shows a percent within the range; every percent shown is kept.
        private static CadCommandSession Watched(CadDocument document, int from, int to, List<int> seen)
        {
            CadCommandSession session = Session(document);
            int now = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () =>
            {
                CadProgressMeter meter = session.Progress.Shown;

                if (meter == null || meter.Percent < 0)
                {
                    return false;
                }

                seen.Add(meter.Percent);
                return meter.Percent >= from && meter.Percent <= to;
            };
            return session;
        }

        [Fact]
        public void CopyClipOfConstrainedObjects_TellsItsProgress_AndEscWithinItLeavesEverythingAsItWas()
        {
            CadDocument document = CadDocument.From(Many(), "many.dxf");
            Run(Session(document), "GCHORIZONTAL", P(5, 0.25));
            Assert.Contains("ACDBASSOC2DCONSTRAINTGROUP", document.Database.ToText());
            var seen = new List<int>();
            Run(Watched(document, 101, 101, seen), "COPYCLIP", All(document), Enter);
            Assert.Contains(seen, p => p > 0 && p < 30);

            string before = document.Database.ToText();
            int undo = document.UndoPosition;
            CadCommandSession session = Watched(document, 1, 20, new List<int>());
            Run(session, "COPYCLIP", All(document), Enter);

            Assert.Contains("*Cancel*", session.History);
            Assert.Null(session.Clipboard.GetData());
            Assert.Equal(before, document.Database.ToText());
            Assert.Equal(undo, document.UndoPosition);
        }

        [Fact]
        public void XrefBindOfOneReference_MovesTheMeterWithinIt_AndEscThereBindsNothing()
        {
            string path = Path.Combine(_folder, "ref.dxf");
            Many().Save(path);
            CadDocument host = CadDocument.From(new DxfDatabase("AC1032"), Path.Combine(_folder, "host.dxf"), true);
            Run(Session(host), "-XREF", "A", path, P(0, 0), Enter, Enter, Enter);
            string before = host.Database.ToText();

            CadCommandSession session = Watched(host, 1, 30, new List<int>());
            Run(session, "-XREF", "B", "ref");

            Assert.Contains("*Cancel*", session.History);
            Assert.Equal(before, host.Database.ToText());
        }
    }
}
