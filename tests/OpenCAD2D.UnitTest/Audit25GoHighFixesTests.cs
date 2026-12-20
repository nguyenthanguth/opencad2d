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
    public class Audit25GoHighFixesTests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        private sealed class FuncGate : ICadEditGate
        {
            private readonly Func<CadEditRecord, string> _check;

            public FuncGate(Func<CadEditRecord, string> check) => _check = check;

            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                reason = _check(record);
                return reason == null;
            }
        }

        private sealed class KeepAliveOwner : ICadEntityOwner
        {
            public string Name => "Test.KeepAlive";

            public CadEditRule GetEditRule(DxfEntity entity) => CadEditRule.Edit;

            public bool TryApply(CadDocument document, CadEdit edit) => true;
        }

        [Fact]
        public void Row07_Trim_QuickFence_CrossingLineTwice_KeepsFirstSegmentAndErasesThird()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(30, 0), Enter);
            Run(session, "LINE", P(10, -5), P(10, 5), Enter);
            Run(session, "LINE", P(20, -5), P(20, 5), Enter);

            Run(session, "TRIM", "F", P(15, -2), P(15, 2), P(25, 2), P(25, -2), Enter, Enter);

            List<DxfLine> lines = All<DxfLine>(document.ModelSpace).ToList();
            Assert.Contains(lines, l =>
                l.StartPoint.IsEqualTo(new GeoPoint3(0, 0, 0), Tol)
                && l.EndPoint.IsEqualTo(new GeoPoint3(10, 0, 0), Tol)
            );
            Assert.DoesNotContain(lines, l =>
                l.StartPoint.IsEqualTo(new GeoPoint3(20, 0, 0), Tol)
                && l.EndPoint.IsEqualTo(new GeoPoint3(30, 0, 0), Tol)
            );
        }

        [Fact]
        public void Row08_Trim_FenceAndCrossing_AtNonZeroElevation_TrimsElevatedLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "ELEVATION", "10");
            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            Run(session, "LINE", P(10, -10), P(10, 10), Enter);

            Run(session, "TRIM", "F", P(15, -5), P(15, 5), Enter, Enter);

            DxfLine trimmed = Assert.Single(All<DxfLine>(document.ModelSpace), l =>
                Math.Abs(l.StartPoint.Y) < 1e-6 && Math.Abs(l.EndPoint.Y) < 1e-6
            );
            Assert.True(trimmed.StartPoint.IsEqualTo(new GeoPoint3(0, 0, 10), Tol));
            Assert.True(trimmed.EndPoint.IsEqualTo(new GeoPoint3(10, 0, 10), Tol));
        }

        [Fact]
        public void Row09_Join_MultiSelectInRefEdit_RefusesOutsideWorkingSet()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(5, 0), Enter);
            DxfLine inside = Assert.Single(All<DxfLine>(document.ModelSpace));
            Run(session, "-BLOCK", "BLK", P(0, 0), new[] { inside.Handle }, Enter);
            Run(session, "-INSERT", "BLK", P(0, 50), "1", "1", "0");

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(10, 0), P(20, 0), Enter);
            List<DxfLine> outside = All<DxfLine>(document.ModelSpace).ToList();
            Assert.Equal(2, outside.Count);

            Run(session, "-REFEDIT", P(2, 50), "O", "A", "N");
            Assert.NotNull(document.RefEdit);

            Run(session, "JOIN", new[] { outside[0].Handle, outside[1].Handle }, Enter);

            // Both lines outside the working set must stay untouched.
            Assert.NotNull(document.FindEntity(outside[0].Handle));
            Assert.NotNull(document.FindEntity(outside[1].Handle));
        }

        [Fact]
        public void Row09_Join_SourceWithNoJoinableOthers_LeavesAStepOfNoEdits()
        {
            var db = new DxfDatabase("AC1027");
            var line1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var line2 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            db.ModelSpace.AppendEntity(line1);
            db.ModelSpace.AppendEntity(line2);
            CadDocument document = CadDocument.From(db, "join-noop.dxf");
            CadCommandSession session = Session(document);

            Run(session, "JOIN", new[] { line1.Handle }, Enter, new[] { line2.Handle }, Enter);

            UndoSteps.AssertNoEdit(document);
            Assert.False(document.IsModified);
        }

        [Fact]
        public void Row10_Trim_Mline_StandardSelectAllWithExtendEdge_AndQuickModeIgnoresExtendEdge()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "CMLSCALE", "20");
            Run(session, "MLINE", P(0, 0), P(100, 0), Enter);
            Run(session, "LINE", P(50, 50), P(50, 100), Enter);

            // Standard mode, <select all>, Edge = Extend MUST trim the mline at x = 50.
            Run(session, "TRIM", "O", "S", "E", "E", P(80, 0), Enter);
            DxfUnknownEntity mline = Assert.Single(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "MLINE"
            );
            var builder = new DxfMlineBuilder(mline);
            Assert.True(builder.Points.Last().IsEqualTo(new GeoPoint3(50, 0, 0), Tol));

            // Undo, then Quick mode with a line whose box overlaps MlineBox but does not intersect Mline must NOT extend the edge.
            Run(session, "U");
            Run(session, "LINE", P(50, 10), P(50, 50), Enter);
            Run(session, "TRIM", "O", "Q", P(80, 0), Enter);
            // Quick mode erases the mline because no edge intersects it (ignoring Edge=Extend).
            Assert.DoesNotContain(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e => e.DxfName == "MLINE");
        }

        [Fact]
        public void Row11_Trim_ClosedMline_FirstCutAcrossClosingSegment_MatchesAutoCad2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "CMLSCALE", "20");
            Run(session, "MLINE", "J", "Z", P(0, 0), P(100, 0), P(100, 100), P(0, 100), "C");
            Run(session, "LINE", P(-30, -13), P(50, 27), Enter);
            Run(session, "LINE", P(60, 50), P(140, 50), Enter);

            Run(session, "TRIM", "O", "S", P(10, 80), Enter);

            DxfUnknownEntity mline = Assert.Single(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "MLINE"
            );
            var builder = new DxfMlineBuilder(mline);
            Assert.False(builder.IsClosed);
            // Verified in AutoCAD 2021 (probe7): (16,0) (100,0) (100,100) (0,100) (0,-3) -> 5 vertices.
            Assert.Equal(5, builder.Points.Count);
            Assert.True(builder.Points[0].IsEqualTo(new GeoPoint3(16, 0, 0), Tol));
            Assert.True(builder.Points[4].IsEqualTo(new GeoPoint3(0, -3, 0), Tol));
        }

        [Fact]
        public void Row17_Mline_SnapBackToStartThenClose_CreatesClosedMline()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "MLINE", P(0, 0), P(10, 0), P(10, 10), P(0, 0), "C");

            DxfUnknownEntity mline = Assert.Single(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "MLINE"
            );
            var builder = new DxfMlineBuilder(mline);
            Assert.True(builder.IsClosed);
            Assert.Equal(3, builder.Points.Count);
        }

        [Fact]
        public void Row18_Mledit_OnLockedLayer_RefusesEdit()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "M", "WALLS", Enter);
            Run(session, "MLINE", P(0, 0), P(20, 0), Enter);
            Run(session, "MLINE", P(10, -10), P(10, 10), Enter);
            Run(session, "-LAYER", "LO", "WALLS", "S", "0", Enter);

            List<DxfUnknownEntity> mlines = document
                .ModelSpace.Block.OfType<DxfUnknownEntity>()
                .Where(e => e.DxfName == "MLINE")
                .ToList();
            string before0 = string.Join("|", mlines[0].Groups.Select(g => g.TypeCode + "=" + g.Value));

            Run(session, "MLEDIT", "OC", P(5, 0), P(10, 5), Esc);

            string after0 = string.Join("|", mlines[0].Groups.Select(g => g.TypeCode + "=" + g.Value));
            Assert.Equal(before0, after0);
            Assert.Contains("The object is on a locked layer.", session.History);
        }

        [Fact]
        public void Row19_Mlstyle_TypedModify_EnterAcceptsCurrentStyle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "MLSTYLE", "N", "WALL", Enter, "C", "WALL", Enter);

            Run(session, "MLSTYLE", "M", Enter, "D", "Updated wall", Enter, Enter);

            var wall = (DxfMlineStyle)document.Database.MLStyleDictionary.GetAt("WALL");
            Assert.Equal("Updated wall", wall.Description);
        }

        [Fact]
        public void Row20_Mlstyle_FailedLoadWithMissingLinetype_KeepsPriorEditsInSameSession()
        {
            string folder = TestRun.Folder("a25go-row20-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string mlnPath = Path.Combine(folder, "custom.mln");
            File.WriteAllText(
                mlnPath,
                "MLSTYLE\r\n2\r\nDASHWALL\r\n70\r\n0\r\n3\r\n\r\n62\r\n256\r\n51\r\n90.0\r\n52\r\n90.0\r\n71\r\n2\r\n49\r\n0.5\r\n62\r\n256\r\n6\r\nNO_SUCH_LTYPE\r\n49\r\n-0.5\r\n62\r\n256\r\n6\r\nBYLAYER\r\n"
            );

            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "MLSTYLE", "N", "WALL1", Enter, "L", mlnPath, "DASHWALL", "N", "WALL2", Enter, Enter);

            Assert.True(document.Database.MLStyleDictionary.Contains("WALL1"));
            Assert.True(document.Database.MLStyleDictionary.Contains("WALL2"));
            Assert.False(document.Database.MLStyleDictionary.Contains("DASHWALL"));
        }

        [Fact]
        public void Row21_MlstyleDialog_DeleteRefusesPendingCurrentStyle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            string why = null;
            string deleted = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "MLSTYLE")
                {
                    var req = (CadMlineStyleRequest)e.Payload;
                    Assert.Null(req.Add("WALL", new DxfMlineStyleSettings()));
                    req.Current = "WALL";
                    why = req.WhyNotDeleted("WALL");
                    deleted = req.Delete("WALL");
                    req.IsAccepted = true;
                    e.Handled = true;
                }
            };

            Run(session, "MLSTYLE");

            Assert.NotNull(why);
            Assert.NotNull(deleted);
            Assert.True(document.Database.MLStyleDictionary.Contains("WALL"));
        }

        [Fact]
        public void Row23_Oops_AfterZeroErasedAndPartialErase_PreservesOldOopsAndDoesNotDuplicateSurvivor()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace).ToList();

            // First erase line 0 (now stored for OOPS).
            Run(session, "ERASE", new[] { lines[0].Handle }, Enter);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count());

            // Refuse erasing line 2 via EditGate.
            document.EditGate = new FuncGate(r => r.Handle == lines[2].Handle ? "Kept" : null);
            Run(session, "ERASE", new[] { lines[2].Handle }, Enter);
            // Zero objects were erased -> previous OOPS (line 0) must still be preserved!
            Run(session, "OOPS");
            Assert.Equal(3, All<DxfLine>(document.ModelSpace).Count());

            // Partial erase: owner lets line 1 erase, but keeps line 2 alive -> OOPS must not duplicate line 2.
            document.EditGate = null;
            new CadOwnerTag("Test.KeepAlive", "L2").WriteTo(lines[2]);
            document.Owners.Register(new KeepAliveOwner());
            Run(session, "ERASE", new[] { lines[1].Handle, lines[2].Handle }, Enter);
            Assert.Null(document.FindEntity(lines[1].Handle));
            Assert.NotNull(document.FindEntity(lines[2].Handle));

            Run(session, "OOPS");
            Assert.Single(All<DxfLine>(document.ModelSpace), l => Math.Abs(l.StartPoint.Y - 20.0) < 1e-6);
        }

        [Fact]
        public void Row24_Mirror3D_ZaxisTinyVectorAndZeroVertexPolyline_AndGripMirrorTinyVector_DoNotCrash()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));

            // Tiny vector (1e-5) in MIRROR3D Zaxis must not throw InvalidOperationException.
            Run(session, "MIRROR3D", new[] { line.Handle }, Enter, "Z", P(0, 0), P(1e-5, 0), Esc);
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));

            // 0-vertex DxfPolyline picked for MIRROR3D Object must not throw InvalidOperationException.
            var emptyPoly = new DxfPolyline();
            document.ApplyEdit("Add empty", null, s => s.Append(document.ModelSpace, emptyPoly));
            Run(session, "MIRROR3D", new[] { line.Handle }, Enter, "O", new[] { emptyPoly.Handle }, Esc);
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));

            // Grip MIRROR with tiny vector (1e-5) must not throw InvalidOperationException.
            document.Selection.Set(new[] { line.Handle });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line.Handle, 0) }));
            Run(session, " ", " ", " ", " ", P(1e-5, 0), Esc);
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));
        }

        [Fact]
        public void Row25_GripEdit_Mirror_RespectsMirrtextZero()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "MIRRTEXT", "0");
            var text = new DxfDBText
            {
                TextString = "HELLO",
                Position = new GeoPoint3(5, 0, 0),
                Height = 2.5,
            };
            document.ApplyEdit("Add text", null, s => s.Append(document.ModelSpace, text));

            document.Selection.Set(new[] { text.Handle });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(text.Handle, 0) }));
            // Cycle 4 times: Stretch -> Move -> Rotate -> Scale -> Mirror; base point (0,0), mirror across Y axis (0,10).
            Run(session, " ", " ", " ", " ", "B", P(0, 0), P(0, 10));

            Assert.Equal(GeoVector3.ZAxis, text.Normal);
            Assert.False(text.IsMirroredInX);
        }

        [Fact]
        public void Row26_GripEdit_ScaleReference_OverflowRatioRefused()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));

            document.Selection.Set(new[] { line.Handle });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line.Handle, 0) }));
            // Cycle 3 times: Stretch -> Move -> Rotate -> Scale -> Reference 1e-10 -> a one and 305 noughts (1e305 typed has an exponent past 99)
            Run(session, " ", " ", " ", "R", "1e-10", "1" + new string('0', 305), Esc);

            Assert.Contains("Value must be positive and nonzero.", session.History);
            Assert.True(line.EndPoint.IsEqualTo(new GeoPoint3(10, 0, 0), Tol));
        }

        [Fact]
        public void Row27_GripMenu_HatchAngle_UnderRotatedUcs_AppliesUcsToWorld()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(10, 10));
            DxfPolyline rect = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", "S", new[] { rect.Handle }, Enter, Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));

            // Rotate UCS by 30 degrees.
            Run(session, "UCS", "Z", "30");

            // Invoke Grip HatchAngle and enter 0 (0 deg in UCS = 30 deg in WCS).
            Assert.True(session.StartGripAction(hatch.Handle, 0, CadGripAction.HatchAngle));
            Run(session, "0");

            Assert.Equal(Math.PI / 6.0, hatch.PatternAngle, 6);
        }

        [Fact]
        public void Row36_Hatchedit_RemoveBoundaries_NonExternalLoops_RemovesOnlyPickedLoop()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                DxfHatchLoopTypes.Polyline,
                new[] { P(0, 0), P(10, 0), P(10, 10), P(0, 10) },
                new[] { 0.0, 0.0, 0.0, 0.0 }
            );
            hatch.AppendLoop(
                DxfHatchLoopTypes.Polyline,
                new[] { P(20, 0), P(30, 0), P(30, 10), P(20, 10) },
                new[] { 0.0, 0.0, 0.0, 0.0 }
            );

            var poly0 = new DxfPolyline();
            poly0.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            poly0.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            poly0.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            poly0.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
            poly0.Closed = true;

            document.ApplyEdit("Add hatch", null, s =>
            {
                s.Append(document.ModelSpace, poly0);
                s.Append(document.ModelSpace, hatch);
            });

            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "R", new[] { poly0.Handle }, Enter);

            Assert.Equal(1, hatch.NumberOfLoops);
        }

        [Fact]
        public void Row42_Purge_Regapps_WithSurrogatePairEmoji_DoesNotCrash()
        {
            int order = CadCommands.CompareRegAppNames("APP_\uD83D\uDE00", "APP_PLAIN");
            Assert.NotEqual(0, order);
        }

        [Fact]
        public void Row47_GcCoincident_SecondPointObjectThenEnter_ExitsCleanly()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Run(session, "GCCOINCIDENT", P(0, 0), Enter, Enter);

            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row48_GcHorizontal_OnLockedLayer_RefusedAndDoesNotMoveLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "M", "L1", Enter);
            Run(session, "LINE", P(0, 0), P(10, 5), Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Run(session, "-LAYER", "LO", "L1", "S", "0", Enter);

            Run(session, "GCHORIZONTAL", P(5, 2.5), Esc);

            Assert.True(line.EndPoint.IsEqualTo(new GeoPoint3(10, 5, 0), Tol));
            Assert.Contains("Object is on a locked layer and cannot be constrained.", session.History);
        }

        [Fact]
        public void Row49_GcFix_Object_OnAlreadyHorizontalLine_FixesTheLineOnce()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Run(session, "GCHORIZONTAL", P(5, 0));
            Run(session, "GCFIX", "O", P(5, 0));

            Assert.DoesNotContain(session.History, h => h.Contains("over-constrain"));
            CadConstraints.Work work = CadConstraints.Open(document, document.ModelSpace);
            // AutoCAD 2021 fixes the line as one object (audit62 H5), not its two ends.
            CadGeoConstraint fix = Assert.Single(work.Set.Geometric, g => g.Kind == CadGeoKind.Fix);
            Assert.False(fix.Refs[0].IsPoint);
        }

        [Fact]
        public void Row52_PathHandling_GoCommands_InvalidCharsAndDottedNamesAndQuotes_HandledSafely()
        {
            string folder = TestRun.Folder("a25go-row52-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string drawing = Path.Combine(folder, "plan.dxf");
            CadDocument document = Blank();
            document.SaveAs(drawing);
            CadCommandSession session = Session(document);

            // Invalid path chars on net48 must not throw ArgumentException in -LAYOUT Template / SaveAs / -LINETYPE Create / MLSTYLE Load.
            Run(session, "-LAYOUT", "T", "bad<name>");
            Assert.False(session.IsRunning);
            Run(session, "-LAYOUT", "SA", "Layout1", "bad<name>");
            Assert.False(session.IsRunning);
            Run(session, "-LINETYPE", "C", "MYLT", "bad<name>", Esc);
            Assert.False(session.IsRunning);
            Run(session, "MLSTYLE", "L", "bad<name>", Enter);
            Assert.False(session.IsRunning);

            // Dotted stem in -LAYOUT Template and MLSTYLE Save appends the default extension (.dwt / .mln) cleanly.
            Run(session, "-LAYOUT", "SA", "Layout1", "plan.v2.dwt");
            Assert.True(File.Exists(Path.Combine(folder, "plan.v2.dwt")));
            Run(session, "-LAYOUT", "T", "plan.v2", "Layout1");
            Assert.False(session.IsRunning);
            Assert.Contains(document.Spaces, s => s.Name.Contains("-Layout1"));

            Run(session, "MLSTYLE", "S", Enter, "style.v2", Enter);
            Assert.True(File.Exists(Path.Combine(folder, "style.v2.mln")));

            // MASSPROP with quoted relative path must strip quotes and resolve relative to DrawingFolder.
            Run(session, "RECTANG", P(0, 0), P(10, 10));
            DxfPolyline rect = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Run(session, "REGION", new[] { rect.Handle }, Enter);
            DxfUnknownEntity region = Assert.Single(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            Run(session, "MASSPROP", new[] { region.Handle }, Enter, "Y", "\"out.mpr\"");
            Assert.True(File.Exists(Path.Combine(folder, "out.mpr")));
        }

        [Fact]
        public void Row52_LinetypeAndMlineStyle_AlwaysAppendDefaultExtension_MatchingAutoCad2021()
        {
            string folder = TestRun.Folder("a25go-row52-ext-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string drawing = Path.Combine(folder, "plan.dxf");
            CadDocument document = Blank();
            document.SaveAs(drawing);
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (probe lt1): -LINETYPE Load with existing lines.dat is refused ("lines.dat.lin": Can't find file.),
            // while lt.v2 loads from lt.v2.lin and Create with user.dat writes user.dat.lin.
            string linesDat = Path.Combine(folder, "lines.dat");
            File.WriteAllText(linesDat, "*DASHX,Dash X\r\nA,0.5,-0.25\r\n");
            string ltV2 = Path.Combine(folder, "lt.v2.lin");
            File.WriteAllText(ltV2, "*DASHV,Dash V\r\nA,0.5,-0.25\r\n");

            Run(session, "-LINETYPE", "L", "DASHX", linesDat, Enter);
            Assert.False(document.Database.LinetypeTable.Has("DASHX"));

            Run(session, "-LINETYPE", "L", "DASHV", Path.Combine(folder, "lt.v2"), Enter);
            Assert.True(document.Database.LinetypeTable.Has("DASHV"));

            Run(session, "-LINETYPE", "C", "USERX", Path.Combine(folder, "user.dat"), "User X", "0.5,-0.25", Enter);
            Assert.True(File.Exists(Path.Combine(folder, "user.dat.lin")));
            Assert.False(File.Exists(Path.Combine(folder, "user.dat")));

            // Typed MLSTYLE Load follows the same rule: existing style.dat is refused while style.v2 loads style.v2.mln.
            string styleDat = Path.Combine(folder, "style.dat");
            File.WriteAllText(
                styleDat,
                "MLSTYLE\r\n2\r\nWALLDAT\r\n70\r\n0\r\n3\r\n\r\n62\r\n256\r\n51\r\n90.0\r\n52\r\n90.0\r\n71\r\n2\r\n49\r\n0.5\r\n62\r\n256\r\n6\r\nBYLAYER\r\n49\r\n-0.5\r\n62\r\n256\r\n6\r\nBYLAYER\r\n"
            );
            string styleV2 = Path.Combine(folder, "style.v2.mln");
            File.WriteAllText(
                styleV2,
                "MLSTYLE\r\n2\r\nWALLV2\r\n70\r\n0\r\n3\r\n\r\n62\r\n256\r\n51\r\n90.0\r\n52\r\n90.0\r\n71\r\n2\r\n49\r\n0.5\r\n62\r\n256\r\n6\r\nBYLAYER\r\n49\r\n-0.5\r\n62\r\n256\r\n6\r\nBYLAYER\r\n"
            );

            Run(session, "MLSTYLE", "L", styleDat, "WALLDAT", Enter);
            Assert.False(document.Database.MLStyleDictionary?.Contains("WALLDAT") == true);

            Run(session, "MLSTYLE", "L", Path.Combine(folder, "style.v2"), "WALLV2", Enter);
            Assert.True(document.Database.MLStyleDictionary.Contains("WALLV2"));

            // Dialog MLSTYLE Save must always append .mln even when x.dat already exists (matching typed MLSTYLE Save).
            string xDat = Path.Combine(folder, "x.dat");
            File.WriteAllText(xDat, "keep-me");
            string saveError = "not-run";
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "MLSTYLE")
                {
                    var req = (CadMlineStyleRequest)e.Payload;
                    saveError = req.Save("STANDARD", xDat);
                    req.IsAccepted = false;
                    e.Handled = true;
                }
            };
            Run(session, "MLSTYLE");
            Assert.Null(saveError);
            Assert.True(File.Exists(Path.Combine(folder, "x.dat.mln")));
            Assert.Equal("keep-me", File.ReadAllText(xDat));
        }
    }
}
