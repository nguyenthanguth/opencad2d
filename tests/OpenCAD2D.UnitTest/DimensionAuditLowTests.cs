using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for the LOW findings of audit7 in the dimension command files (rows #68-#81).
    /// </summary>
    public class DimensionAuditLowTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void Row68_TryDimObject_MirroredPolylineSelectedByHandle_UsesWcsVertexNotOcs()
        {
            CadDocument document = Blank();
            // Normal = (0, 0, -1): OCS (x, y) maps to WCS (-x, y).
            // OCS vertices: (100,0)->(0,0)->(-20,0)->(-100,0)
            // WCS vertices: (-100,0)->(0,0)->(20,0)->(100,0)
            // Segment 0 in WCS is (-100,0)->(0,0) (length 100); segment 2 is (20,0)->(100,0) (length 80).
            // OCS vertex 0 is (100,0), which lies on WCS segment 2 (length 80) instead of WCS segment 0 (length 100).
            var poly = new DxfPolyline { Normal = new GeoVector3(0, 0, -1) };
            poly.AddVertexAt(0, new GeoPoint2(100, 0), 0, 0, 0);
            poly.AddVertexAt(1, new GeoPoint2(0, 0), 0, 0, 0);
            poly.AddVertexAt(2, new GeoPoint2(-20, 0), 0, 0, 0);
            poly.AddVertexAt(3, new GeoPoint2(-100, 0), 0, 0, 0);
            document.ModelSpace.Block.AppendEntity(poly);

            CadCommandSession session = Start(document, "DLI", Enter, new[] { poly.Handle }, P(0, 80));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(100.0, dim.Measurement, 6);
        }

        [Fact]
        public void Row70_BreakSize_NonFiniteOrNullXData_FallsBackToDefaultInsteadOfErasingLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "DLI",
                P(0, 0),
                P(100, 0),
                P(50, 20),
                "LINE",
                P(30, 0),
                P(30, 30),
                Enter
            );
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            dim.DimensionStyle.XData = new[]
            {
                new DxfTypedValue(1001, "ACAD_DSTYLE_DIMBREAK"),
                new DxfTypedValue(1070, "391"),
                new DxfTypedValue(1040, "Infinity"),
            };

            Run(session, "DIMBREAK", new[] { dim.Handle }, "Auto");

            List<DxfLine> onDimLine = Entity<DxfRotatedDimension>(document, dim.Handle)
                .DimBlock.OfType<DxfLine>()
                .Where(l =>
                    !l.IsErased && Math.Abs(l.StartPoint.Y - 20.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 20.0) < 1E-6
                )
                .ToList();
            Assert.True(onDimLine.Count >= 2, $"Expected broken segments to remain, got {onDimLine.Count}");
        }

        [Fact]
        public void Row71_DiametricWithZeroDimaszAndOutsideArrows_DoesNotEmitZeroLengthLines()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimasz = 0.0;
            style.Dimtxt = 2.5;
            style.Dimtofl = false;
            style.Dimatfit = 0;
            StandardCurrent(document.Database);

            CadCommandSession session = Start(document, "CIRCLE", P(0, 0), "2");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Run(session, "DIMDIAMETER", new[] { circle.Handle }, P(10, 0));

            DxfDiametricDimension dim = Assert.Single(All<DxfDiametricDimension>(document.ModelSpace));
            Assert.DoesNotContain(dim.DimBlock.OfType<DxfLine>(), l =>
                !l.IsErased && l.StartPoint.DistanceTo(l.EndPoint) <= 1E-12
            );
        }

        [Fact]
        public void Row72_MoveJogged_DragGripOntoCenter_KeepsPreviousRadialDirection()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CIRCLE", P(0, 0), "50");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Run(session, "DIMJOGGED", new[] { circle.Handle }, P(10, 0), P(35, 35), P(25, 25));
            DxfRadialDimensionLarge jogged = Assert.Single(All<DxfRadialDimensionLarge>(document.ModelSpace));
            double beforeAngle = Math.Atan2(jogged.ChordPoint.Y, jogged.ChordPoint.X);
            Assert.True(Math.Abs(beforeAngle) > 0.1, $"Expected non-zero initial angle, got {beforeAngle}");

            CadCommands.MoveJogged(jogged, 0, GeoPoint2.Origin);
            double afterAngle = Math.Atan2(jogged.ChordPoint.Y, jogged.ChordPoint.X);
            Assert.Equal(beforeAngle, afterAngle, 6);
        }

        [Fact]
        public void Row73_DimTEditHome_OnRadialDimensionWithLeader_ResetsLeaderLengthToZero()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CIRCLE", P(0, 0), "20");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Run(session, "QDIM", new[] { circle.Handle }, Enter, "Radius", P(40, 0));
            DxfRadialDimension rad = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            // QDIM Radius writes LeaderLength = 0.0 as AutoCAD 2021 does; give the dimension a nonzero leader to test DIMTEDIT Home.
            rad.LeaderLength = 5.0;

            Run(session, "DIMTEDIT", new[] { rad.Handle }, "Home");
            DxfRadialDimension updated = Entity<DxfRadialDimension>(document, rad.Handle);
            Assert.Equal(0.0, updated.LeaderLength, 9);
            Assert.True(updated.UsingDefaultTextPosition);
        }

        [Fact]
        public void Row74_DimBreakManual_ZeroLengthLineInDimBlock_IsIgnoredSoRealLineStillBreaks()
        {
            // Jogged dim falls back to BreakAt(manual != null); a zero-length line near the pick point must not hijack the break.
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CIRCLE", P(0, 0), "50");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Run(session, "DIMJOGGED", new[] { circle.Handle }, P(10, 0), P(40, 0), P(25, 0));
            DxfRadialDimensionLarge jogged = Assert.Single(All<DxfRadialDimensionLarge>(document.ModelSpace));
            DxfLine realLine = jogged
                .DimBlock.OfType<DxfLine>()
                .First(l => !l.IsErased && l.StartPoint.DistanceTo(l.EndPoint) > 5.0);
            GeoPoint3 mid = new GeoPoint3(
                (realLine.StartPoint.X + realLine.EndPoint.X) / 2.0,
                (realLine.StartPoint.Y + realLine.EndPoint.Y) / 2.0,
                0.0
            );
            GeoVector3 span = realLine.EndPoint - realLine.StartPoint;
            GeoVector3 unit = span / span.Length;
            int beforeCount = jogged.DimBlock.OfType<DxfLine>().Count(l => !l.IsErased);
            // Put a zero-length line 0.05 off the midpoint, and pick 0.05 off the line so zero-length is closer than realLine!
            GeoPoint3 offset = new GeoPoint3(mid.X - unit.Y * 0.05, mid.Y + unit.X * 0.05, 0.0);
            jogged.DimBlock.AppendEntity(new DxfLine(offset, offset));

            Run(
                session,
                "DIMBREAK",
                new[] { jogged.Handle },
                "Manual",
                P(offset.X - unit.X * 1.0, offset.Y - unit.Y * 1.0),
                P(offset.X + unit.X * 1.0, offset.Y + unit.Y * 1.0)
            );

            List<DxfLine> after = Entity<DxfRadialDimensionLarge>(document, jogged.Handle)
                .DimBlock.OfType<DxfLine>()
                .Where(l => !l.IsErased)
                .ToList();
            Assert.All(after, l =>
            {
                Assert.False(double.IsNaN(l.StartPoint.X) || double.IsNaN(l.StartPoint.Y));
                Assert.False(double.IsNaN(l.EndPoint.X) || double.IsNaN(l.EndPoint.Y));
            });
            // Real line was split into 2 pieces (+1 net live line over beforeCount, plus the untouched zero-length line = beforeCount + 2).
            Assert.Equal(beforeCount + 2, after.Count);
        }

        [Fact]
        public void Row75_QDim_SettingsPriority_RemembersIntersectionAcrossRuns()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", P(0, 0), P(50, 0), Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));

            Run(session, "QDIM", new[] { line.Handle }, Enter, "T", "Intersection", "T");
            Assert.Equal("Associative dimension priority [Endpoint/Intersection] <Intersection>:", session.PromptText);
            session.Escape();

            Run(session, "QDIM", new[] { line.Handle }, Enter);
            Assert.Contains("Associative dimension priority = Intersection", session.History);
            session.Escape();
        }

        [Fact]
        public void Row76_DimReassociate_SkipsNoOpApplyWhenAllNext_AndSortsPointReferencesByIndex()
        {
            // Part 1: Pressing Enter (<next>) at every prompt creates no undo step.
            CadDocument doc1 = Blank();
            doc1.Database.DimAssoc = 2;
            CadCommandSession s1 = Start(doc1, "LINE", P(0, 0), P(100, 0), Enter);
            DxfLine line1 = Assert.Single(All<DxfLine>(doc1.ModelSpace));
            Run(s1, "DLI", Enter, new[] { line1.Handle }, P(50, 20));
            DxfRotatedDimension d1 = Assert.Single(All<DxfRotatedDimension>(doc1.ModelSpace));
            Assert.NotNull(d1.DimAssoc);
            int changes = 0;
            doc1.Changed += (_, __) => changes++;

            Run(s1, "DIMREASSOCIATE", new[] { d1.Handle }, Enter, Enter, Enter);
            Assert.Equal(0, changes);

            // Part 2: Tie point 1 first, then tie point 0 -> PointReferences sorted by PointIndex [0, 1].
            CadDocument doc2 = Blank();
            doc2.Database.DimAssoc = 1;
            CadCommandSession s2 = Start(doc2, "LINE", P(0, 0), P(100, 0), Enter);
            DxfLine line2 = Assert.Single(All<DxfLine>(doc2.ModelSpace));
            Run(s2, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension d2 = Assert.Single(All<DxfRotatedDimension>(doc2.ModelSpace));
            doc2.Database.DimAssoc = 2;

            var snaps = new ObjectSnap(Tolerance.Default) { Modes = CadSnapModes.Endpoint };
            // Tie point 1 only first.
            Run(s2, "DIMREASSOCIATE", new[] { d2.Handle }, Enter, Enter);
            CadSnapResult end2 = snaps.Snap(doc2.GetPickIndex(doc2.ModelSpace), P(99.5, 0.2), 2.0);
            Assert.Equal(CadSnapKind.Endpoint, end2.Kind);
            Assert.True(s2.Feed(end2, false));
            // Now tie point 0.
            Run(s2, "DIMREASSOCIATE", new[] { d2.Handle }, Enter);
            CadSnapResult end1 = snaps.Snap(doc2.GetPickIndex(doc2.ModelSpace), P(0.5, 0.2), 2.0);
            Assert.Equal(CadSnapKind.Endpoint, end1.Kind);
            Assert.True(s2.Feed(end1, false));
            Run(s2, Enter);

            DxfRotatedDimension d2After = Entity<DxfRotatedDimension>(doc2, d2.Handle);
            Assert.NotNull(d2After.DimAssoc);
            int[] indices = d2After.DimAssoc.PointReferences.Select(r => r.PointIndex).ToArray();
            Assert.Equal(new[] { 0, 1 }, indices);
        }

        [Fact]
        public void Row77_PutOnConstraintLayer_WorksWhenEntityOmitsGroupCode8()
        {
            // Minimal DXF with a LINE omitting group code 8 (defaults to layer "0").
            DxfDatabase database = DxfDatabase.Parse(
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1015\n  0\nENDSEC\n"
                    + "  0\nSECTION\n  2\nENTITIES\n"
                    + "  0\nLINE\n  5\n100\n 10\n0\n 20\n0\n 30\n0\n 11\n10\n 21\n0\n 31\n0\n"
                    + "  0\nENDSEC\n  0\nEOF\n"
            );
            DxfLine line = database.ModelSpace.OfType<DxfLine>().Single();
            Assert.Equal("0", line.Layer);

            CadCommands.PutOnConstraintLayer(line);
            Assert.Equal(CadConstraintStore.DynamicLayer, line.Layer);
        }

        [Fact]
        public void Row78_DimOverride_DuplicateVariable_LastTypedValueAlwaysWins()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            // Enter DIMASZ=2 (code 41), DIMASZ=5 (code 41), DIMSCALE=1 (code 40): IntroSort median-of-three swaps index 0 and 2!
            Run(
                session,
                "DIMOVERRIDE",
                "DIMASZ",
                "2",
                "DIMASZ",
                "5",
                "DIMSCALE",
                "1",
                Enter,
                new[] { dim.Handle },
                Enter
            );

            DxfRotatedDimension updated = Entity<DxfRotatedDimension>(document, dim.Handle);
            Assert.Equal(5.0, updated.Dimasz, 9);
        }

        [Fact]
        public void Row79_DimInspectUi_ShowLabelTrueWithNullLabel_DoesNotThrow()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "DIMINSPECT")
                {
                    var request = (CadDimInspectRequest)e.Payload;
                    request.Shape = CadInspectionShape.Round;
                    request.ShowLabel = true;
                    request.Label = null;
                    request.Rate = "100%";
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };

            Run(session, "DIMINSPECT", new[] { dim.Handle }, Enter);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));
            CadDimInspection read = CadDimInspection.Read(Entity<DxfRotatedDimension>(document, dim.Handle));
            Assert.NotNull(read);
            Assert.False(read.ShowLabel);
        }

        [Fact]
        public void Row80_NewerHandle_NormalizesHexCaseAndLeadingZeros()
        {
            CadDocument document = Blank();
            Start(document, "DLI", P(0, 0), P(100, 0), P(50, 20));
            // Parse a DXF with four crossing lines having unused handles "100a" (0x100A), "100B" (0x100B), "02000" (0x2000), "3000" (0x3000).
            string dxf = document.Database.ToText();
            int entitiesStart = dxf.IndexOf("ENTITIES", StringComparison.Ordinal);
            int entitiesEnd = dxf.IndexOf("ENDSEC", entitiesStart, StringComparison.Ordinal);
            string extraLines =
                "  0\nLINE\n  5\n100a\n100\nAcDbEntity\n  8\n0\n100\nAcDbLine\n 10\n20\n 20\n0\n 30\n0\n 11\n20\n 21\n30\n 31\n0\n"
                + "  0\nLINE\n  5\n100B\n100\nAcDbEntity\n  8\n0\n100\nAcDbLine\n 10\n40\n 20\n0\n 30\n0\n 11\n40\n 21\n30\n 31\n0\n"
                + "  0\nLINE\n  5\n02000\n100\nAcDbEntity\n  8\n0\n100\nAcDbLine\n 10\n60\n 20\n0\n 30\n0\n 11\n60\n 21\n30\n 31\n0\n"
                + "  0\nLINE\n  5\n3000\n100\nAcDbEntity\n  8\n0\n100\nAcDbLine\n 10\n80\n 20\n0\n 30\n0\n 11\n80\n 21\n30\n 31\n0\n";
            int insertAt = dxf.LastIndexOf("  0", entitiesEnd, StringComparison.Ordinal);
            string modified = dxf.Substring(0, insertAt) + extraLines + dxf.Substring(insertAt);
            CadDocument loaded = CadDocument.From(DxfDatabase.Parse(modified), "handles.dxf");
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(loaded.ModelSpace));
            CadCommandSession s2 = Session(loaded);
            s2.Tolerance = Tolerance.Default;

            Run(s2, "DIMBREAK", new[] { dim.Handle }, "Auto");

            // Read 331 cutter handles in BREAKDATA from DXF text: newest must come first: 3000, 02000, 100B, 100a.
            string outDxf = loaded.Database.ToText();
            string[] rawLines = outDxf.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            var handles = new List<string>();
            bool inBreak = false;

            for (int i = 0; i + 1 < rawLines.Length; i += 2)
            {
                string code = rawLines[i].Trim();
                string val = rawLines[i + 1].Trim();

                if (code == "0")
                {
                    inBreak = val == "BREAKDATA";
                    continue;
                }

                if (inBreak && code == "331")
                {
                    handles.Add(val);
                }
            }

            Assert.Equal(new[] { "3000", "02000", "100B", "100a" }, handles);
        }

        [Fact]
        public void Row81_DimJogAngRangeAndUserArrowNoOpUndo()
        {
            // Part 1: DIMJOGANG enforces [5 deg, 90 deg] matching AutoCAD 2021.
            CadDocument doc1 = Blank();
            CadCommandSession s1 = Start(doc1, "DIMJOGANG", "4");
            Assert.Contains("Cannot set DIMJOGANG to that value.", s1.History);
            Run(s1, "DIMJOGANG", "91");
            Assert.Contains("Cannot set DIMJOGANG to that value.", s1.History);
            Run(s1, "DIMJOGANG", "180");
            Run(s1, "DIMJOGANG", "0");
            Assert.Equal(45.0 * Math.PI / 180.0, doc1.Database.GetDimstyleData().Dimjogang, 6);
            Run(s1, "DIMJOGANG", "30");
            Assert.Equal(30.0 * Math.PI / 180.0, doc1.Database.GetDimstyleData().Dimjogang, 6);

            // Part 2: Re-setting custom arrow block "_MyArrow" to its current value must NOT push a no-op undo step.
            CadDocument doc2 = Blank();
            var custom = new DxfBlockTableRecord { Name = "_MyArrow" };
            doc2.Database.BlockTable.Add(custom);
            custom.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(-1, 0, 0)));
            CadCommandSession s2 = Start(doc2, "DIMBLK", "_MyArrow");
            string current = doc2.Database.GetDimstyleData().Dimblk?.Name;
            Assert.Equal("_MyArrow", current);
            int changes = 0;
            doc2.Changed += (_, __) => changes++;

            Run(s2, "DIMBLK", "_MyArrow");
            Assert.Equal(0, changes);
        }

        [Fact]
        public void Row70_WordsAndFormatted_UseSameDegreeFallbackOnAngularDimension()
        {
            // Both creation (Words) and redraw (Formatted) share FormatDimensionWords and agree on normal and fallback degrees.
            var dim = new DxfPoint3AngularDimension(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(20, 0, 0),
                new GeoPoint3(0, 20, 0),
                new GeoPoint3(10, 10, 0),
                "A=<>",
                null
            );
            Assert.Equal(
                "A=90°",
                CadCommands.FormatDimensionWords(dim, Math.PI / 2.0, dim.DimensionText, string.Empty)
            );

            // When SetDimstyleData throws (e.g., an invalid stored DIMLWD in a loaded style record), fallback formats degrees ("90"), not radians ("1.57").
            var styleDb = new DxfDatabase("AC1027");
            styleDb.DimStyleTable["Standard"].Dimlwd = DxfLineWeight.LineWeight025;
            string badDxf = styleDb.ToText().Replace("\n371\n25\n", "\n371\n7\n");
            DxfDimStyleTableRecord badStyle = DxfDatabase.Parse(badDxf).DimStyleTable["Standard"];
            Assert.Throws<ArgumentOutOfRangeException>(() => ((DxfDimension)dim.Clone()).SetDimstyleData(badStyle));
            Assert.Equal(
                "A=90",
                CadCommands.FormatDimensionWords(dim, Math.PI / 2.0, dim.DimensionText, string.Empty, badStyle)
            );
        }
    }
}
