using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public class Audit9CurvesFixesTests
    {
        [Fact]
        public void Revcloud_ExcessiveArcCountOrTinyStep_RefusesAsInvalidShape()
        {
            // AutoCAD 2021: 110x110 with arc length 0.01 (440 / 0.00667 = 66,000 > 65,535) refuses with "Invalid shape to create revision cloud."
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REVCLOUD", "A", "0.01", "R", P(0, 0), P(110, 110));

            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
            Assert.Contains("Invalid shape to create revision cloud.", session.History);

            // Huge rectangle and ULP-stagnant tiny arc length both finish immediately without creating a cloud.
            Run(session, "REVCLOUD", "A", "0.0001", "R", P(0, 0), P(100000, 100000));
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));

            Run(session, "REVCLOUD", "A", "1e-15", "R", P(0, 0), P(100, 100));
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
        }

        [Fact]
        public void Revcloud_ObjectOnTooLargeCircle_PrintsTooLargeMessage()
        {
            // AutoCAD 2021 probe13: CIRCLE 0,0 100, REVCLOUD A 0.01 O <circle> writes
            // "Unable to convert object, object is too large for the cloud's arcs."
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(0, 0), "100");
            Run(session, "REVCLOUD", "A", "0.01", "O", P(100, 0), Esc);

            Assert.Contains("Unable to convert object, object is too large for the cloud's arcs.", session.History);
            Assert.DoesNotContain(
                "Unable to convert object, object is too small for the cloud's arcs.",
                session.History
            );
            Assert.Single(All<DxfCircle>(document.ModelSpace));
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
        }

        [Fact]
        public void Revcloud_ModifyOnElevatedCloud_SucceedsAndKeepsElevation()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "ELEVATION", "10");
            Run(session, "REVCLOUDARCVARIANCE", "0", "REVCLOUD", "A", "10", "R", P(0, 0), P(100, 100));

            DxfPolyline before = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(10.0, before.Elevation, 9);

            Run(session, "REVCLOUD", "M", P(30, 0), P(30, -50), P(70, -50), P(70, 0), P(50, 0), "N");

            Assert.False(session.IsRunning);
            DxfPolyline after = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.NotEqual(before.Handle, after.Handle);
            Assert.Equal(10.0, after.Elevation, 9);
            Assert.True(after.Closed);
        }

        [Fact]
        public void Splinedit_FitDataDelete_RefusesAtMinimumForClosedAndOpenSplines()
        {
            // Closed 3-point fit spline (4 knot-fit entries with repeated seam): AutoCAD 2021 prints "Cannot delete beyond this."
            CadDocument closedDoc = Blank();
            CadCommandSession closedSession = Session(closedDoc);
            Run(closedSession, "SPLINE", P(0, 0), P(10, 0), P(5, 10), "C", Enter);
            DxfSpline closedSpline = Assert.Single(All<DxfSpline>(closedDoc.ModelSpace));
            int beforeClosed3 = closedSpline.NumFitPoints;

            Run(closedSession, "SPLINEDIT", new[] { closedSpline.Handle }, "F", "D");

            Assert.Contains("Cannot delete beyond this.", closedSession.History);
            Assert.StartsWith("Enter a fit data option", closedSession.PromptText);
            Assert.Equal(beforeClosed3, closedSpline.NumFitPoints);

            // Closed 4-point fit spline: deletes one down to 3 distinct points, then prints "Cannot delete beyond this."
            CadDocument closed4Doc = Blank();
            CadCommandSession closed4Session = Session(closed4Doc);
            Run(closed4Session, "SPLINE", P(0, 0), P(10, 0), P(5, 10), P(0, 10), "C", Enter);
            DxfSpline closed4Spline = Assert.Single(All<DxfSpline>(closed4Doc.ModelSpace));
            int beforeClosed4 = closed4Spline.NumFitPoints;

            Run(closed4Session, "SPLINEDIT", new[] { closed4Spline.Handle }, "F", "D", P(5, 10));

            Assert.Contains("Cannot delete beyond this.", closed4Session.History);
            Assert.StartsWith("Enter a fit data option", closed4Session.PromptText);
            Assert.Equal(beforeClosed4 - 1, closed4Spline.NumFitPoints);

            // Open 2-point fit spline: AutoCAD 2021 prints "Cannot delete beyond this." and returns to fit data prompt.
            CadDocument openDoc = Blank();
            CadCommandSession openSession = Session(openDoc);
            Run(openSession, "SPLINE", P(0, 0), P(10, 0), Enter);
            DxfSpline openSpline = Assert.Single(All<DxfSpline>(openDoc.ModelSpace));

            Run(openSession, "SPLINEDIT", new[] { openSpline.Handle }, "F", "D");

            Assert.Contains("Cannot delete beyond this.", openSession.History);
            Assert.StartsWith("Enter a fit data option", openSession.PromptText);
            Assert.Equal(2, openSpline.NumFitPoints);
        }

        [Fact]
        public void Splinedit_FitDataAddAndMove_CoincidentPointDoesNotCrash()
        {
            CadDocument doc1 = Blank();
            CadCommandSession s1 = Session(doc1);
            Run(s1, "SPLINE", P(0, 0), P(10, 0), P(20, 10), Enter);
            DxfSpline sp1 = Assert.Single(All<DxfSpline>(doc1.ModelSpace));

            // Add coincident point after fit point 0: AutoCAD 2021 silently keeps 3 fit points.
            Run(s1, "SPLINEDIT", new[] { sp1.Handle }, "F", "A", P(0, 0), "A", P(0, 0), Enter, Enter, "X", "X");
            Assert.False(s1.IsRunning);
            Assert.Equal(3, sp1.NumFitPoints);

            // Move fit point 0 onto fit point 1 on 3-point spline: AutoCAD 2021 collapses to 2 fit points without crashing.
            CadDocument doc2 = Blank();
            CadCommandSession s2 = Session(doc2);
            Run(s2, "SPLINE", P(0, 0), P(10, 0), P(20, 10), Enter);
            DxfSpline sp2 = Assert.Single(All<DxfSpline>(doc2.ModelSpace));

            Run(s2, "SPLINEDIT", new[] { sp2.Handle }, "F", "M", P(10, 0), "X", "X", "X");
            Assert.False(s2.IsRunning);
            Assert.Equal(2, sp2.NumFitPoints);
            Assert.True(sp2.GetFitPointAt(0).IsEqualTo(new GeoPoint3(10, 0, 0), Tolerance.Default));
            Assert.True(sp2.GetFitPointAt(1).IsEqualTo(new GeoPoint3(20, 10, 0), Tolerance.Default));

            // Move fit point 0 onto fit point 1 on 2-point spline: AutoCAD 2021 prints "Cannot reduce to a point."
            CadDocument doc3 = Blank();
            CadCommandSession s3 = Session(doc3);
            Run(s3, "SPLINE", P(0, 0), P(10, 0), Enter);
            DxfSpline sp3 = Assert.Single(All<DxfSpline>(doc3.ModelSpace));

            Run(s3, "SPLINEDIT", new[] { sp3.Handle }, "F", "M", P(10, 0), "X", "X", "X");
            Assert.False(s3.IsRunning);
            Assert.Contains("Cannot reduce to a point.", s3.History);
            Assert.Equal(2, sp3.NumFitPoints);
            Assert.True(sp3.GetFitPointAt(0).IsEqualTo(new GeoPoint3(0, 0, 0), Tolerance.Default));
        }

        [Fact]
        public void Splinedit_FitDataMove_ClosedSplineStartPointOntoItself_LeavesSplineUnchanged()
        {
            // AutoCAD 2021: SPLINE 0,0 10,0 5,10 0,10 C, then SPLINEDIT F M 0,0 X X X leaves the spline unchanged (N73=7).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SPLINE", P(0, 0), P(10, 0), P(5, 10), P(0, 10), "C", Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            int fitBefore = spline.NumFitPoints;
            int cvBefore = spline.NumControlPoints;

            Run(session, "SPLINEDIT", new[] { spline.Handle }, "F", "M", P(0, 0), "P", P(0, 0), "X", "X", "X");

            Assert.False(session.IsRunning);
            Assert.Equal(fitBefore, spline.NumFitPoints);
            Assert.Equal(cvBefore, spline.NumControlPoints);
            Assert.True(spline.GetFitPointAt(0).IsEqualTo(new GeoPoint3(0, 0, 0), Tolerance.Default));
        }

        [Fact]
        public void Mline_ScaleSubDisplayRoundingChange_UpdatesCmlscale()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "CMLSCALE", "1.0");
            Run(session, "MLINE", "S", "1.004", Esc);
            Assert.Equal(1.004, document.Database.Cmlscale, 9);

            Run(session, "SETVAR", "CMLSCALE", "0");
            Run(session, "MLINE", "S", "0.001", Esc);
            Assert.Equal(0.001, document.Database.Cmlscale, 9);
        }

        [Fact]
        public void Setvar_CmlstyleStandardOnBlankDrawing_Succeeds()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "CMLSTYLE", "STANDARD");

            Assert.DoesNotContain(session.History, h =>
                h.StartsWith("Cannot find multiline style", StringComparison.Ordinal)
            );
            Assert.Equal("STANDARD", CadCommands.MlineStyleCurrentName(document.Database));

            // Also verify setting by dictionary key when the key differs from the MLINESTYLE record's Name (e.g. read DXF).
            var rawDb = new DxfDatabase("AC1027");
            rawDb.AddMlineStyle("WALLREC", new DxfMlineStyleSettings());
            string dxf = rawDb.ToText().Replace("\r\n", "\n");
            string patched = dxf.Replace("\n  3\nWALLREC\n", "\n  3\nWALLKEY\n");
            Assert.NotEqual(dxf, patched);
            using (var stream = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(patched)))
            {
                CadDocument mismatched = CadDocument.From(DxfDatabase.Open(stream), "mismatched.dxf");
                CadCommandSession mismatchedSession = Session(mismatched);
                Run(mismatchedSession, "SETVAR", "CMLSTYLE", "WALLKEY");

                DxfMlineStyle active = Assert.IsType<DxfMlineStyle>(mismatched.Database.CmlstyleID);
                Assert.Equal("WALLREC", active.Name);
            }
        }

        [Fact]
        public void Mlstyle_TypedSaveAndDialogLoadAndSave_ShareDrawingFolder()
        {
            string folder = TestRun.Folder("a9crv-mln-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(folder);
            string drawing = System.IO.Path.Combine(folder, "plan.dxf");

            CadDocument source = Blank();
            source.SaveAs(drawing);
            CadCommandSession first = Session(source);
            Run(first, "MLSTYLE", "N", "WALL", "D", "Shared wall", Enter, "S", "WALL", "custom.mln", Enter);
            Assert.True(System.IO.File.Exists(System.IO.Path.Combine(folder, "custom.mln")));

            CadDocument target = CadDocument.Open(drawing);
            CadCommandSession second = Session(target);
            string loadRefusal = "not-called";
            string[] listed = null;
            second.UiRequested += (sender, e) =>
            {
                if (e.Name == "MLSTYLE")
                {
                    var req = (CadMlineStyleRequest)e.Payload;
                    listed = req.NamesInFile("custom.mln", out loadRefusal).ToArray();
                    if (loadRefusal == null)
                    {
                        loadRefusal = req.Load("custom.mln", "WALL");
                    }

                    // Also verify dialog Save with a relative name writes beside the drawing, not CWD.
                    if (loadRefusal == null)
                    {
                        loadRefusal = req.Save("WALL", "dialog-saved.mln");
                    }

                    e.Handled = true;
                }
            };

            Run(second, "MLSTYLE");

            Assert.Null(loadRefusal);
            Assert.Equal(new[] { "WALL" }, listed);
            Assert.True(target.Database.MLStyleDictionary.Contains("WALL"));
            Assert.True(System.IO.File.Exists(System.IO.Path.Combine(folder, "dialog-saved.mln")));
        }

        [Fact]
        public void Splinedit_FitDataKinkNearEndParam_ClampsOffsetInsideDomain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SPLINE", P(0, 0), P(10, 0), P(20, 10), Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            double nearEnd = spline.EndParam - 5E-9;
            spline.InsertKnot(nearEnd);
            GeoPoint3 target = spline.GetPointAtParameter(nearEnd);
            int knotsBefore = spline.Knots.Count;

            Run(session, "SPLINEDIT", new[] { spline.Handle }, "F", "K", P(target.X, target.Y), Enter, "X", "X");

            Assert.False(session.IsRunning);
            Assert.Equal(knotsBefore + 3, spline.Knots.Count);
        }

        [Fact]
        public void Spline_Undo_ResetsLastPointForRelativeCoordinates()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SPLINE", P(0, 0), P(10, 0), "U", "@5,0", Enter);

            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.Equal(2, spline.NumFitPoints);
            Assert.True(spline.GetFitPointAt(0).IsEqualTo(new GeoPoint3(0, 0, 0), Tolerance.Default));
            Assert.True(spline.GetFitPointAt(1).IsEqualTo(new GeoPoint3(5, 0, 0), Tolerance.Default));
        }

        [Fact]
        public void Sketch_RespectsElevationInAllThreeModes_AndTinyIncrementDoesNotCrashSpline()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "ELEVATION", "10");

            // Lines mode
            Run(session, "SKETCH", "T", "L", "I", "1", P(0, 0));
            session.Feed(P(2, 0));
            Run(session, Enter, Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal(10.0, line.StartPoint.Z, 9);
            Assert.Equal(10.0, line.EndPoint.Z, 9);

            // Polyline mode
            Run(session, "SKETCH", "T", "P", P(0, 10));
            session.Feed(P(2, 10));
            Run(session, Enter, Enter);
            DxfPolyline polyline = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(10.0, polyline.Elevation, 9);

            // Spline mode
            Run(session, "SKETCH", "T", "S", P(0, 20));
            session.Feed(P(2, 20));
            session.Feed(P(4, 21));
            Run(session, Enter, Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.Equal(10.0, spline.GetFitPointAt(0).Z, 9);

            // Tiny increment <= EqualPoint in Spline mode does not throw an uncaught exception and reports SPLINE's failure message.
            Run(session, "SKETCH", "T", "S", "I", "1e-12", P(0, 30));
            session.Feed(P(1e-11, 30));
            Run(session, Enter, Enter);
            Assert.False(session.IsRunning);
            Assert.Contains("*Invalid* The spline cannot be made through those points.", session.History);
            Assert.Single(All<DxfSpline>(document.ModelSpace));
        }

        [Fact]
        public void Sketch_LinesMode_SmallIncrementBelowTolerance_HonoursIncrement()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "SKETCH", "T", "L", "I", "0.0005", P(0, 0));
            session.Feed(P(0.0006, 0));
            session.Feed(P(0.0012, 0));
            Run(session, Enter, Enter);

            Assert.False(session.IsRunning);
            DxfLine[] lines = All<DxfLine>(document.ModelSpace).ToArray();
            Assert.Equal(2, lines.Length);
            Assert.Equal(0.0, lines[0].StartPoint.X, 9);
            Assert.Equal(0.0006, lines[0].EndPoint.X, 9);
            Assert.Equal(0.0006, lines[1].StartPoint.X, 9);
            Assert.Equal(0.0012, lines[1].EndPoint.X, 9);
        }

        [Fact]
        public void Revcloud_RectangularUnderRotatedUcs_AlignsToUcsAxes()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "45");
            Run(session, "REVCLOUDARCVARIANCE", "0", "REVCLOUD", "A", "20", "R", "0,0", "100,60");

            DxfPolyline cloud = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            // AutoCAD 2021 probe2: second vertex steps along UCS +Y = (-0.7071, +0.7071) * 20 = (-14.1421, 14.1421).
            GeoPoint2 second = cloud.GetPoint2dAt(1);
            double expected = 20.0 / Math.Sqrt(2.0);
            Assert.Equal(-expected, second.X, 4);
            Assert.Equal(expected, second.Y, 4);
        }
    }
}
