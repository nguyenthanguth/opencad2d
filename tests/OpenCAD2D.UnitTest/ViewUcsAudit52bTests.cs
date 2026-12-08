using System;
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
    /// Parity tests for audit52 package vw52b (rows 5, 6, 8, 9, 10, 11, 12 and UCS/view variables from row 14),
    /// verified against headless AutoCAD 2021 (accoreconsole.exe).
    /// </summary>
    public sealed class ViewUcsAudit52bTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-4, 1e-4);

        private static string RunLisp(CadCommandSession session, string expr)
        {
            int before = session.History.Count;
            session.Feed(expr);
            return session.History.Skip(before).LastOrDefault() ?? string.Empty;
        }

        [Fact]
        public void Row05_UcsOriginKeywordAndThreeDimensionalZPreserved()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);

            // AutoCAD 2021 (04-ucs.utf8.txt:48-50): UCS _O 100,50,0 moves origin without refusing _O.
            Run(session, "UCS", "_O", "100,50,0");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Point or option keyword required.", session.History);
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(100, 50, 0), Tol));

            // AutoCAD 2021 (06-final.utf8.txt:25-34): UCS _O 10,20,30 keeps Z=30.
            Run(session, "UCS", "_W");
            Run(session, "UCS", "_O", "10,20,30");
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(10, 20, 30), Tol));

            // AutoCAD 2021 (probe1.utf8.txt:139-145): 2D point 5,0 in Z=30 UCS keeps Z=30.
            Run(session, "UCS", "_O", "5,0");
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(15, 20, 30), Tol));

            // AutoCAD 2021 (05-followups.utf8.txt:584-595): direct 3D origin keeps Z=30.
            Run(session, "UCS", "_W");
            Run(session, "UCS", "10,20,30", Enter);
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(10, 20, 30), Tol));

            // AutoCAD 2021 (07-locked-and-xline.utf8.txt:115-146; probe1.utf8.txt:81-103):
            // In UCS ORG=(10,20,30), Z=45 deg: LINE 0,0,5 -> 10,0,5 is at WCS (10,20,35)->(17.0711,27.0711,35);
            // LINE 0,0 -> 10,0 is at WCS Z=30; LINE 0,0,5 -> @10,0,2 is at WCS (10,20,35)->(17.0711,27.0711,37).
            Run(session, "UCS", "_Z", "45");
            Run(session, "LINE", "0,0,5", "10,0,5", Enter);
            Run(session, "LINE", "0,0", "10,0", Enter);
            Run(session, "LINE", "0,0,5", "@10,0,2", Enter);

            var lines = All<DxfLine>(doc.ModelSpace);
            Assert.Equal(3, lines.Count);
            double s = 10.0 * Math.Sqrt(0.5);
            Assert.True(lines[0].StartPoint.IsEqualTo(new GeoPoint3(10, 20, 35), Tol));
            Assert.True(lines[0].EndPoint.IsEqualTo(new GeoPoint3(10 + s, 20 + s, 35), Tol));
            Assert.True(lines[1].StartPoint.IsEqualTo(new GeoPoint3(10, 20, 30), Tol));
            Assert.True(lines[1].EndPoint.IsEqualTo(new GeoPoint3(10 + s, 20 + s, 30), Tol));
            Assert.True(lines[2].StartPoint.IsEqualTo(new GeoPoint3(10, 20, 35), Tol));
            Assert.True(lines[2].EndPoint.IsEqualTo(new GeoPoint3(10 + s, 20 + s, 37), Tol));

            // AutoCAD 2021 (probe3.utf8.txt:41, 56, 64): typed 2D *x,y in an elevated UCS lands at world Z=0
            // even when ELEVATION is non-zero, and ID *0,0 reports Z=-30.0000 in UCS ORG=(0,0,30).
            Run(session, "UCS", "_W");
            Run(session, "UCS", "_O", "0,0,30");
            Run(session, "LINE", "*0,0", "*10,0", Enter);
            Run(session, "SETVAR", "ELEVATION", "5");
            Run(session, "LINE", "*0,0", "*10,0", Enter);
            Run(session, "SETVAR", "ELEVATION", "0");
            var allLines = All<DxfLine>(doc.ModelSpace);
            Assert.Equal(5, allLines.Count);
            Assert.True(allLines[3].StartPoint.IsEqualTo(new GeoPoint3(0, 0, 0), Tol));
            Assert.True(allLines[3].EndPoint.IsEqualTo(new GeoPoint3(10, 0, 0), Tol));
            Assert.True(allLines[4].StartPoint.IsEqualTo(new GeoPoint3(0, 0, 0), Tol));
            Assert.True(allLines[4].EndPoint.IsEqualTo(new GeoPoint3(10, 0, 0), Tol));
            Run(session, "ID", "*0,0");
            Assert.Equal(" X = 0.0000     Y = 0.0000     Z = -30.0000", session.History.Last());
            Assert.Equal("(0.0 0.0 -30.0)", RunLisp(session, "(getvar \"LASTPOINT\")"));
        }

        [Fact]
        public void Row06_ViewSavesAndRestoresUcsAndSettingsUcsUpdatesUcsView()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);

            // AutoCAD 2021 (02-view-viewres-regen.utf8.txt:56-87): UCSVIEW=1 saves UCS with view and restores it.
            Assert.Equal("1", RunLisp(session, "(getvar \"UCSVIEW\")"));
            Run(session, "UCS", "_O", "10,20,0");
            Run(session, "UCS", "_Z", "30");
            Run(session, "-VIEW", "S", "V1");
            Assert.Contains("UCSVIEW = 1  UCS will be saved with view", session.History);

            // Check DXF groups 72, 110..112, 79, 146 round-trip through DXF save/reopen.
            string folder = Path.Combine(Path.GetTempPath(), "opencad2d-vw52b-viewucs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "viewucs.dxf");
                doc.SaveAs(path);
                string dxfText = File.ReadAllText(path).Replace("\r\n", "\n");
                int viewIdx = dxfText.IndexOf("\nV1\n", StringComparison.Ordinal);
                Assert.True(viewIdx >= 0);
                string viewRec = dxfText.Substring(viewIdx, Math.Min(600, dxfText.Length - viewIdx));
                Assert.Contains(" 72\n", viewRec);
                Assert.Contains("110\n10.0\n", viewRec);
                Assert.Contains("120\n20.0\n", viewRec);
                Assert.Contains(" 79\n0\n", viewRec);
                Assert.Contains("146\n0.0\n", viewRec);

                CadDocument reopened = CadDocument.Open(path);
                CadCommandSession reopenedSession = Session(reopened);
                Run(reopenedSession, "UCS", "_W");
                Assert.True(reopened.Ucs.Current.IsWorld);
                Run(reopenedSession, "-VIEW", "R", "V1");
                Assert.True(reopened.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(10, 20, 0), Tol));
                Assert.True(
                    reopened.Ucs.Current.XAxis.IsEqualTo(
                        new GeoVector3(Math.Cos(Math.PI / 6.0), Math.Sin(Math.PI / 6.0), 0),
                        Tol
                    )
                );

                // AutoCAD 2021 (probe1.utf8.txt:310-325): U undoes both view and restored UCS in one step.
                Run(reopenedSession, "U");
                Assert.True(reopened.Ucs.Current.IsWorld);
            }
            finally
            {
                Directory.Delete(folder, true);
            }

            // AutoCAD 2021 (02b:47-67): -VIEW E U _N sets UCSVIEW=0, then -VIEW S V2 saves 72=0.
            Run(session, "-VIEW", "E", "U", "_N", Enter, Enter);
            Assert.False(session.IsRunning);
            Assert.Contains(session.History, l => l.Contains("Save current UCS with named views?[Yes/No]<Yes>:"));
            Assert.Equal("0", RunLisp(session, "(getvar \"UCSVIEW\")"));

            int beforeV2 = session.History.Count;
            Run(session, "-VIEW", "S", "V2");
            Assert.DoesNotContain(session.History.Skip(beforeV2), l => l.Contains("UCSVIEW = 1"));
            Run(session, "UCS", "_W");
            Run(session, "-VIEW", "R", "V2");
            Assert.True(doc.Ucs.Current.IsWorld);

            // AutoCAD 2021 (probe1.utf8.txt:289-299): even with UCSVIEW=0, -VIEW R V1 still restores V1's saved UCS.
            Run(session, "-VIEW", "R", "V1");
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(10, 20, 0), Tol));

            // Named UCS saved with a view writes DXF group 345 (UCS table record handle) on save and restores by name on reopen.
            CadDocument namedDoc = Blank();
            CadCommandSession namedSession = Session(namedDoc);
            Run(namedSession, "UCS", "_O", "10,20,0");
            Run(namedSession, "UCS", "_Z", "30");
            Run(namedSession, "UCS", "_NA", "_S", "U1");
            Run(namedSession, "-VIEW", "S", "VNAMED");
            string namedFolder = Path.Combine(
                Path.GetTempPath(),
                "opencad2d-vw52b-nameducs-" + Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(namedFolder);
            try
            {
                string namedPath = Path.Combine(namedFolder, "nameducs.dxf");
                namedDoc.SaveAs(namedPath);
                string u1Handle = namedDoc.Database.UcsTable["U1"].Handle;
                Assert.False(string.IsNullOrEmpty(u1Handle));

                string dxfText = File.ReadAllText(namedPath).Replace("\r\n", "\n");
                int viewIdx = dxfText.IndexOf("\nVNAMED\n", StringComparison.Ordinal);
                Assert.True(viewIdx >= 0);
                string viewRec = dxfText.Substring(viewIdx, Math.Min(700, dxfText.Length - viewIdx));
                Assert.Contains("345\n" + u1Handle + "\n", viewRec);

                CadDocument reopenedNamed = CadDocument.Open(namedPath);
                CadCommandSession reopenedNamedSession = Session(reopenedNamed);
                Run(reopenedNamedSession, "UCS", "_W");
                Assert.True(reopenedNamed.Ucs.Current.IsWorld);
                Run(reopenedNamedSession, "-VIEW", "R", "VNAMED");
                Assert.Equal("U1", reopenedNamed.Ucs.Current.Name);
                Assert.True(reopenedNamed.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(10, 20, 0), Tol));
                Assert.True(
                    reopenedNamed.Ucs.Current.XAxis.IsEqualTo(
                        new GeoVector3(Math.Cos(Math.PI / 6.0), Math.Sin(Math.PI / 6.0), 0),
                        Tol
                    )
                );
            }
            finally
            {
                Directory.Delete(namedFolder, true);
            }
        }

        [Fact]
        public void Row08_ListUsesCurrentUcsForFallbackEntitiesAndIdPreservesZ()
        {
            CadDocument doc = Blank();
            DxfDatabase db = doc.Database;
            var block = new DxfBlockTableRecord { Name = "B1", Origin = GeoPoint3.Origin };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)));

            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 120, 0),
                Height = 5,
                Rotation = Math.PI / 6.0,
                TextString = "HELLO",
            };
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(10, 120, 0),
                TextHeight = 2.5,
                Rotation = Math.PI / 6.0,
                Contents = "HELLO MTEXT",
            };
            var insert = new DxfBlockReference(new GeoPoint3(10, 120, 0), block) { Rotation = Math.PI / 6.0 };
            var xline = new DxfXline
            {
                BasePoint = new GeoPoint3(200, 200, 0),
                UnitDir = new GeoVector3(Math.Sqrt(0.5), Math.Sqrt(0.5), 0),
            };
            db.ModelSpace.AppendEntity(text);
            db.ModelSpace.AppendEntity(mtext);
            db.ModelSpace.AppendEntity(insert);
            db.ModelSpace.AppendEntity(xline);
            doc.Regen();

            CadCommandSession session = Session(doc);
            Run(session, "UCS", "100,50", Enter);
            Run(session, "UCS", "Z", "90");

            // AutoCAD 2021 (04b:662-675): TEXT at WCS (10,120) rot 30 -> UCS (70,90,0) rot 300.
            int beforeText = session.History.Count;
            Run(session, "LIST", new[] { text.Handle }, Enter);
            string[] textLines = session.History.Skip(beforeText).ToArray();
            // LIST writes the point and the angle in AutoCAD's own format, in the current UCS.
            Assert.Contains(textLines, l => l.Contains("X=") && l.Contains("70.0000") && l.Contains("90.0000"));
            Assert.Contains(textLines, l =>
                l.IndexOf("rotation", StringComparison.OrdinalIgnoreCase) >= 0 && l.Contains("300")
            );

            // AutoCAD 2021 (probe1:581-595): MTEXT at WCS (10,120) rot 30 -> UCS (70,90,0) rot 300.
            int beforeMText = session.History.Count;
            Run(session, "LIST", new[] { mtext.Handle }, Enter);
            string[] mtextLines = session.History.Skip(beforeMText).ToArray();
            // LIST writes the point and the angle in AutoCAD's own format, in the current UCS.
            Assert.Contains(mtextLines, l => l.Contains("X=") && l.Contains("70.0000") && l.Contains("90.0000"));
            Assert.Contains(mtextLines, l =>
                l.IndexOf("rotation", StringComparison.OrdinalIgnoreCase) >= 0 && l.Contains("300")
            );

            // AutoCAD 2021 (probe2:331-345): INSERT at WCS (10,120) rot 30 -> UCS (70,90,0) rot 300.
            int beforeInsert = session.History.Count;
            Run(session, "LIST", new[] { insert.Handle }, Enter);
            string[] insertLines = session.History.Skip(beforeInsert).ToArray();
            // LIST writes the point and the angle in AutoCAD's own format, in the current UCS.
            Assert.Contains(insertLines, l => l.Contains("X=") && l.Contains("70.0000") && l.Contains("90.0000"));
            Assert.Contains(insertLines, l =>
                l.IndexOf("rotation", StringComparison.OrdinalIgnoreCase) >= 0 && l.Contains("300")
            );

            // AutoCAD 2021 (probe1:605-612): XLINE base (200,200) dir (0.7071,0.7071) -> UCS (150,-100,0) dir (0.7071,-0.7071,0).
            int beforeXline = session.History.Count;
            Run(session, "LIST", new[] { xline.Handle }, Enter);
            string[] xlineLines = session.History.Skip(beforeXline).ToArray();
            Assert.Contains(xlineLines, l => l.Contains("150.0000") && l.Contains("-100.0000"));
            Assert.Contains(xlineLines, l => l.Contains("0.7071") && l.Contains("-0.7071"));

            // AutoCAD 2021 (06-final:37-44): ID 0,0,5 in UCS ORG=(10,20,30) prints Z=5.0000 and sets LASTPOINT=(0 0 5).
            Run(session, "UCS", "_W");
            Run(session, "UCS", "_O", "10,20,30");
            Run(session, "ID", "0,0,5");
            Assert.Equal(" X = 0.0000     Y = 0.0000     Z = 5.0000", session.History.Last());
            Assert.Equal("(0.0 0.0 5.0)", RunLisp(session, "(getvar \"LASTPOINT\")"));

            // AutoCAD 2021 (probe3.utf8.txt:84-127): LASTPOINT via (setvar) and SETVAR preserves Z in shifted/rotated UCS.
            Assert.Equal("(1.0 2.0 3.0)", RunLisp(session, "(setvar \"LASTPOINT\" '(1.0 2.0 3.0))"));
            Assert.Equal("(1.0 2.0 3.0)", RunLisp(session, "(getvar \"LASTPOINT\")"));
            Run(session, "SETVAR", "LASTPOINT", "4,5,6");
            Assert.Equal("(4.0 5.0 6.0)", RunLisp(session, "(getvar \"LASTPOINT\")"));
            Run(session, "SETVAR", "LASTPOINT", "*10,20,35");
            Assert.Equal("(0.0 0.0 5.0)", RunLisp(session, "(getvar \"LASTPOINT\")"));
            Run(session, "U");
            Assert.Equal("(4.0 5.0 6.0)", RunLisp(session, "(getvar \"LASTPOINT\")"));
            Run(session, "UCS", "_Z", "90");
            Run(session, "SETVAR", "LASTPOINT", "1,2,3");
            Assert.Equal("(1.0 2.0 3.0)", RunLisp(session, "(getvar \"LASTPOINT\")"));

            // Degenerate-knot spline (degree 3, 4 control points, knots all 0) lists cleanly without *Error* and does not abort LIST.
            var badSpline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(20, 10, 0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 },
                new[] { 1.0, 1.0, 1.0, 1.0 },
                1e-7,
                1e-7
            );
            db.ModelSpace.AppendEntity(badSpline);
            doc.Regen();
            int beforeSpline = session.History.Count;
            Run(session, "LIST", new[] { badSpline.Handle, text.Handle }, Enter);
            string[] splineLines = session.History.Skip(beforeSpline).ToArray();
            Assert.DoesNotContain(splineLines, l => l.Contains("*Error*"));
            Assert.Contains(splineLines, l => l.Contains("SPLINE"));
            Assert.Contains(splineLines, l => l.Contains("Length = "));
            Assert.Contains(splineLines, l => l.Contains("TEXT"));
        }

        [Fact]
        public void Row09_UcsObjectHandlesPolylinePickedVertexDimensionAndRejectionWording()
        {
            CadDocument doc = Blank();
            DxfDatabase db = doc.Database;
            var pl = new DxfPolyline();
            pl.AddVertexAt(0, new GeoPoint2(0, 80), 0, 0, 0);
            pl.AddVertexAt(1, new GeoPoint2(20, 80), 0, 0, 0);
            pl.AddVertexAt(2, new GeoPoint2(30, 100), 0, 0, 0);
            pl.AddVertexAt(3, new GeoPoint2(50, 100), 0, 0, 0);
            db.ModelSpace.AppendEntity(pl);

            var xline = new DxfXline
            {
                BasePoint = new GeoPoint3(200, 200, 0),
                UnitDir = new GeoVector3(Math.Sqrt(0.5), Math.Sqrt(0.5), 0),
            };
            db.ModelSpace.AppendEntity(xline);
            doc.Regen();

            CadCommandSession session = Session(doc);
            Run(session, "DIMLINEAR", "10,20", "30,20", "20,10");
            Run(session, "ZOOM", "W", "-10,-10", "250,250");

            // AutoCAD 2021 (06-final:130-158; probe1:351-451): pick (29,98) -> ORG=(30,100,0) X=(-0.447214,-0.894427,0).
            Run(session, "UCS", "_OB", P(29, 98));
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(30, 100, 0), Tol));
            var dir21 = new GeoVector3(-10, -20, 0);
            Assert.True(doc.Ucs.Current.XAxis.IsEqualTo(dir21 / dir21.Length, Tol));

            // Pick (45,100) -> ORG=(50,100,0) X=(-1,0,0).
            Run(session, "UCS", "_W");
            Run(session, "UCS", "_OB", P(45, 100));
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(new GeoPoint3(50, 100, 0), Tol));
            Assert.True(doc.Ucs.Current.XAxis.IsEqualTo(new GeoVector3(-1, 0, 0), Tol));

            // AutoCAD 2021 (04b:405-415; probe1:484, 515): dimension defines UCS at TextPosition.
            DxfDimension createdDim = All<DxfDimension>(doc.ModelSpace).Single();
            Run(session, "UCS", "_W");
            Run(session, "UCS", "_OB", P(20, 10));
            Assert.True(doc.Ucs.Current.Origin.IsEqualTo(createdDim.TextPosition, Tol));
            Assert.True(doc.Ucs.Current.XAxis.IsEqualTo(GeoVector3.XAxis, Tol));

            // AutoCAD 2021 (04b:372): XLINE rejected with exact AutoCAD wording.
            Run(session, "UCS", "_W");
            Run(session, "UCS", "_OB", P(205, 205));
            Assert.Contains("This object does not define a coordinate system", session.History);
        }

        [Fact]
        public void Row10_PlanWorksHeadlessRePromptsUnknownUcsAndUcsFollowUpdatesPlan()
        {
            CadDocument doc = Blank();
            doc.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));
            doc.Regen();
            CadCommandSession session = Session(doc);
            Assert.Null(session.View);

            // Zoom tightly, then PLAN W headless must zoom to extents and write "Regenerating model.".
            Run(session, "ZOOM", "W", "0,0", "10,10");
            double tightHeight = session.CommandView.VisibleBox.Height;
            int beforePlan = session.History.Count;
            Run(session, "PLAN", "_W");
            Assert.True(session.CommandView.VisibleBox.Height > tightHeight * 3.0);
            Assert.Contains("Regenerating model.", session.History.Skip(beforePlan));

            // AutoCAD 2021 (04b:483-491): PLAN U NOEXIST quotes name and re-prompts.
            Run(session, "PLAN", "_U", "NOEXIST");
            Assert.True(session.IsRunning);
            Assert.Contains("Cannot find UCS \"NOEXIST\".", session.History);
            Assert.Equal("Enter name of UCS or [?]:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // AutoCAD 2021 (04b:508-549): UCSFOLLOW=1 zooms to extents and regenerates on UCS change.
            Run(session, "SETVAR", "UCSFOLLOW", "1");
            Run(session, "ZOOM", "W", "0,0", "10,10");
            double beforeFollow = session.CommandView.VisibleBox.Height;
            int beforeUcs = session.History.Count;
            Run(session, "UCS", "_O", "100,50,0");
            Assert.True(session.CommandView.VisibleBox.Height > beforeFollow * 3.0);
            Assert.Contains("Regenerating model.", session.History.Skip(beforeUcs));
        }

        [Fact]
        public void Row11_ViewPromptFlowRestoreSettingsOverwriteAndOrthographicTop()
        {
            CadDocument doc = Blank();
            doc.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));
            doc.Regen();
            CadCommandSession session = Session(doc);
            Run(session, "-VIEW", "S", "V1");

            // (a) -VIEW R NOEXIST re-prompts.
            Run(session, "-VIEW", "R", "NOEXIST");
            Assert.True(session.IsRunning);
            Assert.Contains("Cannot find view \"NOEXIST\".", session.History);
            Assert.Equal("Enter view name to restore:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // (b) -VIEW E L V1 _D loops back to sEttings, Enter returns to -VIEW outer menu, Enter exits.
            Run(session, "-VIEW", "E", "L", "V1", "_D");
            Assert.True(session.IsRunning);
            Assert.Contains("Layer snapshot", session.PromptText);
            Run(session, Enter);
            Assert.True(session.IsRunning);
            Assert.Contains("sEttings", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // (c) -VIEW S V1 overwrite wording (probe2.utf8.txt:34).
            Run(session, "-VIEW", "S", "V1");
            Assert.True(session.IsRunning);
            Assert.Equal("View \"V1\" already exists.  Replace it? <N>", session.PromptText);
            Run(session, "_N");
            Assert.False(session.IsRunning);

            // (d) -VIEW O offers Top/Bottom/Front/BAck/Left/Right and Top succeeds (02b:83-90).
            Run(session, "-VIEW", "O");
            Assert.True(session.IsRunning);
            Assert.Equal("Enter an option [Top/Bottom/Front/BAck/Left/Right]<Top>:", session.PromptText);
            int beforeTop = session.History.Count;
            Run(session, "_T");
            Assert.False(session.IsRunning);
            Assert.Contains("Regenerating model.", session.History.Skip(beforeTop));
        }

        [Fact]
        public void Row12_UcsThreePointNamedQuestionAndUcsIconAllParity()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);

            // (a) UCS _3 prompts, colinear re-prompt, and coincident re-prompt (04-ucs:158-203; probe1:169-185).
            Run(session, "UCS", "_3", "0,0,0");
            Assert.Equal("Specify point on positive portion of X-axis <1.0000,0.0000,0.0000>:", session.PromptText);
            Run(session, "0,0,0");
            Assert.Contains("Coincident with first point", session.History);
            Assert.Equal("Specify point on positive portion of X-axis <1.0000,0.0000,0.0000>:", session.PromptText);
            Run(session, "10,0,0");
            Assert.Equal(
                "Specify point on positive-Y portion of the UCS XY plane <0.0000,1.0000,0.0000>:",
                session.PromptText
            );
            Run(session, "20,0,0");
            Assert.Contains("Points are colinear", session.History);
            Assert.Equal(
                "Specify point on positive-Y portion of the UCS XY plane <0.0000,1.0000,0.0000>:",
                session.PromptText
            );
            Run(session, "0,10,0");
            Assert.False(session.IsRunning);

            // (b) UCS NA ? formatting & loop (04-ucs:271-283).
            Run(session, "UCS", "_O", "10,20,0");
            Run(session, "UCS", "_NA", "_S", "U1");
            int beforeList = session.History.Count;
            Run(session, "UCS", "_NA", "?", "*");
            Assert.True(session.IsRunning);
            Assert.Equal("Enter an option [Restore/Save/Delete/?]:", session.PromptText);
            string[] listLines = session.History.Skip(beforeList).ToArray();
            Assert.Contains("Current ucs name: \"U1\"", listLines);
            Assert.Contains(listLines, l => l.StartsWith("     Origin = ", StringComparison.Ordinal));
            Assert.Contains(listLines, l => l.StartsWith("     Y Axis = ", StringComparison.Ordinal));
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // (c) UCS NA R NOEXIST quotes name and re-prompts (04-ucs:310-326).
            Run(session, "UCS", "_NA", "_R", "NOEXIST");
            Assert.True(session.IsRunning);
            Assert.Contains("Cannot find UCS \"NOEXIST\".", session.History);
            Assert.Equal("Enter name of UCS to restore or [?]:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // (e) UCS NA S U1 overwrite wording (04-ucs:253).
            Run(session, "UCS", "_NA", "_S", "U1");
            Assert.Equal("UCS \"U1\" already exists.  Replace it? <N>", session.PromptText);
            Run(session, "_N");
            Assert.False(session.IsRunning);

            // (d) UCS NA D counts and no-match wording (06-final:72, 91; 04-ucs:336).
            Run(session, "UCS", "_NA", "_S", "U2");
            Run(session, "UCS", "_NA", "_S", "U3");
            Run(session, "UCS", "_NA", "_D", "NOEXIST");
            Assert.Equal("  No matching UCS names found.", session.History.Last());
            Run(session, "UCS", "_NA", "_D", "U1");
            Assert.Equal("Deleted 1 UCS name.", session.History.Last());
            Run(session, "UCS", "_NA", "_D", "U2,U3");
            Assert.Equal("Deleted 2 UCS names.", session.History.Last());

            // (f) UCSICON All offers Selectable and Properties (04b:80).
            Run(session, "UCSICON", "_A");
            Assert.Equal("Enter an option [ON/OFF/Noorigin/ORigin/Selectable/Properties] <ON>:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row14_UcsAndViewSystemVariablesMatchAutoCad2021()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);

            // WORLDUCS: 1 in WCS, 0 in shifted UCS, read-only.
            Assert.Equal("1", RunLisp(session, "(getvar \"WORLDUCS\")"));
            Run(session, "SETVAR", "WORLDUCS");
            Assert.Equal("WORLDUCS = 1 (read only)", session.History.Last());
            Run(session, "UCS", "_O", "10,0,0");
            Assert.Equal("0", RunLisp(session, "(getvar \"WORLDUCS\")"));
            Run(session, "UCS", "_W");
            Assert.Equal("1", RunLisp(session, "(getvar \"WORLDUCS\")"));

            // UCSVIEW: 0..1, default 1, refuses out-of-range.
            Assert.Equal("1", RunLisp(session, "(getvar \"UCSVIEW\")"));
            Run(session, "SETVAR", "UCSVIEW", "2");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Run(session, "0");
            Assert.Equal("0", RunLisp(session, "(getvar \"UCSVIEW\")"));
            Run(session, "SETVAR", "UCSVIEW", "1");

            // VIEWDIR & VIEWTWIST: read-only.
            Assert.Equal("(0.0 0.0 1.0)", RunLisp(session, "(getvar \"VIEWDIR\")"));
            Run(session, "SETVAR", "VIEWDIR");
            Assert.Equal("VIEWDIR = 0.0000,0.0000,1.0000 (read only)", session.History.Last());
            Assert.Equal("0.0", RunLisp(session, "(getvar \"VIEWTWIST\")"));
            Run(session, "SETVAR", "VIEWTWIST");
            Assert.Equal("VIEWTWIST = 0 (read only)", session.History.Last());

            // SCREENSIZE: 2D point in LISP and SETVAR (probe1:27, 33).
            Assert.Equal("(942.0 534.0)", RunLisp(session, "(getvar \"SCREENSIZE\")"));
            Run(session, "SETVAR", "SCREENSIZE");
            Assert.Equal("SCREENSIZE = 942.0000,534.0000 (read only)", session.History.Last());

            // VSMIN / VSMAX: concrete visible-area corners in WCS and rotated UCS (presenter has no separate virtual screen).
            session.View = new CadView(1000, 500);
            Run(session, "ZOOM", "W", "0,0", "100,50");
            double[] vsminWcs = session.Registry.FindVariable("VSMIN").GetNumbers(session);
            double[] vsmaxWcs = session.Registry.FindVariable("VSMAX").GetNumbers(session);
            Assert.True(new GeoPoint3(vsminWcs[0], vsminWcs[1], vsminWcs[2]).IsEqualTo(new GeoPoint3(0, 0, 0), Tol));
            Assert.True(new GeoPoint3(vsmaxWcs[0], vsmaxWcs[1], vsmaxWcs[2]).IsEqualTo(new GeoPoint3(100, 50, 0), Tol));

            Run(session, "UCS", "_O", "100,50,0");
            Run(session, "UCS", "_Z", "90");
            double[] vsmin = session.Registry.FindVariable("VSMIN").GetNumbers(session);
            double[] vsmax = session.Registry.FindVariable("VSMAX").GetNumbers(session);
            Assert.True(new GeoPoint3(vsmin[0], vsmin[1], vsmin[2]).IsEqualTo(new GeoPoint3(-50, 100, 0), Tol));
            Assert.True(new GeoPoint3(vsmax[0], vsmax[1], vsmax[2]).IsEqualTo(new GeoPoint3(0, 0, 0), Tol));

            foreach (
                string name in new[] { "WORLDUCS", "UCSVIEW", "VIEWTWIST", "VIEWDIR", "SCREENSIZE", "VSMIN", "VSMAX" }
            )
            {
                Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of(name)), name);
            }
        }
    }
}
