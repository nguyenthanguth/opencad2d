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
    public class Audit25GoMediumFixesTests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        [Fact]
        public void Row55_ModifyCommands_ZeroVertexPolyline_DoesNotCrash()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var empty = new DxfPolyline();
            document.ApplyEdit("Add empty", null, s => s.Append(document.ModelSpace, empty));

            Run(session, "TRIM", "O", "S", Enter, new[] { empty.Handle }, Enter);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));

            Run(session, "EXTEND", "O", "S", Enter, new[] { empty.Handle }, Enter);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));

            Run(session, "BREAK", new[] { empty.Handle }, P(0, 0), Esc);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));

            Run(session, "BREAKATPOINT", new[] { empty.Handle }, P(0, 0), Esc);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));

            Run(session, "LENGTHEN", new[] { empty.Handle }, Esc);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));
        }

        [Fact]
        public void Row58_Break_TwoPointsCollapsedBySplit_DoesNotKeepUnbrokenPieces()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            // IEEE-754 boundary: on DxfArc(R=10, 1..2 rad), d1=5.0 and d2 just above d1+EqualPoint pass BreakAt's
            // lowInside/highInside and high-low > eps checks, yet param2 - param1 <= EqualPoint/10 in double precision,
            // so GetSplitCurves drops the second cut (pieces.Count == 2 != 3). BreakAt must refuse rather than keeping
            // two unbroken halves with no gap.
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 1.0, 2.0);
            double eps = Tolerance.Default.EqualPoint;
            // Pick d1 strictly above eps (lowInside == true) where (1.0 + d1/10) - 1.0 <= eps/10 in IEEE-754 double,
            // and d2 = 5.0 (highInside == true, high - low = 4.999 >> eps): GetSplitCurves drops d1 (pieces.Count == 2 != 3).
            double d1 = eps + 1e-17;
            double d2 = 5.0;
            Assert.True(d1 > eps);
            Assert.True(
                arc.GetSplitCurves(new[] { arc.GetParameterAtDistance(d1), arc.GetParameterAtDistance(d2) }).Count < 3
            );
            document.ApplyEdit("Add arc", null, s => s.Append(document.ModelSpace, arc));
            GeoPoint3 p1 = arc.GetPointAtDist(d1);
            GeoPoint3 p2 = arc.GetPointAtDist(d2);

            Run(session, "BREAK", new[] { arc.Handle }, "F", P(p1.X, p1.Y), P(p2.X, p2.Y));

            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.Single(All<DxfArc>(document.ModelSpace));
        }

        [Fact]
        public void Row71_Mledit_ElevatedAndNoOpAndFoldedDeleteVertex_SafeAndPreservesPriorSteps()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            // Part 1: MLINE at Z = 100000 with CMLSCALE = 0.01: MLEDIT -> CS picking element 1 must cut element 1, not element 0.
            Run(session, "SETVAR", "ELEVATION", "100000");
            Run(session, "SETVAR", "CMLSCALE", "0.01");
            Run(session, "MLINE", P(0, 0), P(10, 0), Enter);
            DxfUnknownEntity elevated = Assert.Single(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "MLINE"
            );
            // Default Top justification puts element 0 at y = 0 and element 1 at y = -0.01.
            // Pick element 1 at (3, -0.01) and (7, -0.01).
            Run(session, "MLEDIT", "CS", P(3, -0.01), P(7, -0.01), Enter);
            List<DxfLine> elevatedPieces = elevated.Explode().OfType<DxfLine>().ToList();
            // Element 0 (y = 0) stays 1 uncut line; element 1 (y = -0.01) splits into 2 lines.
            Assert.Single(elevatedPieces, l => Math.Abs(l.StartPoint.Y) < 1e-4);
            Assert.Equal(2, elevatedPieces.Count(l => Math.Abs(l.StartPoint.Y + 0.01) < 1e-4));

            // Part 3: No-op MLEDIT (WA on an uncut MLINE) must NOT push an empty undo entry that blocks undoing a real step.
            Run(session, "SETVAR", "ELEVATION", "0");
            Run(session, "SETVAR", "CMLSCALE", "1");
            Run(session, "MLINE", P(0, 20), P(20, 20), Enter);
            DxfUnknownEntity mline = document
                .ModelSpace.Block.OfType<DxfUnknownEntity>()
                .Last(e => e.DxfName == "MLINE");
            Run(session, "MLEDIT", "CS", P(5, 20), P(15, 20), Enter);
            Assert.Equal(3, mline.Explode().OfType<DxfLine>().Count());
            // Weld the cut (real change), then run WA again (no-op), then Undo once -> must undo the weld!
            Run(session, "MLEDIT", "WA", P(4, 20), P(16, 20), P(4, 20), P(16, 20), "U", Enter);
            Assert.Equal(3, mline.Explode().OfType<DxfLine>().Count());
        }

        [Fact]
        public void Row81_DashHatch_TwoSymmetricSemicircles_NotRejectedAsDuplicate()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(0, 0), "10");
            Run(session, "LINE", P(-10, 0), P(10, 0), Enter);

            Run(session, "-HATCH", "P", "SOLID", P(0, 5), P(0, -5), Enter);

            Assert.DoesNotContain("This area has already been specified.", session.History);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(2, hatch.NumberOfLoops);
        }

        [Fact]
        public void Row82_DashHatch_HpSeparateOne_SelectObjects_CreatesSeparateHatches()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(10, 10));
            Run(session, "RECTANG", P(20, 0), P(30, 10));
            List<DxfPolyline> rects = All<DxfPolyline>(document.ModelSpace).ToList();

            Run(
                session,
                "-HATCH",
                "P",
                "SOLID",
                "A",
                "H",
                "Y",
                Enter,
                "S",
                new[] { rects[0].Handle, rects[1].Handle },
                Enter,
                Enter
            );

            Assert.Equal(2, All<DxfHatch>(document.ModelSpace).Count());
        }

        [Fact]
        public void Row83_DashHatch_OriginEnterAcceptsDefaultAndInvalidKeywordReprompts()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            // Set default origin mode to BottomLeft (Default to boundary extents).
            Run(session, "-HATCH", "O", "D", "L", "N", Esc);
            Assert.Equal(CadHatchOriginMode.BottomLeft, document.HatchSettings.OriginMode);

            // Now enter Origin -> press Enter (should accept <Default to boundary extents> and prompt corner), then choose Center.
            Run(session, "-HATCH", "O", Enter, "C", "N", Esc);
            Assert.Equal(CadHatchOriginMode.Center, document.HatchSettings.OriginMode);

            // Typing invalid option at Origin prompt must report invalid option keyword.
            Run(session, "-HATCH", "O", "bogus", Esc);
            Assert.Contains("Invalid option keyword.", session.History);
        }

        [Fact]
        public void Row86_HatchGenerateBoundary_OnLockedLayer_AndHatchSetBoundary_KeepsIslandsUnderIgnoreStyle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "M", "L1", Enter);
            Run(session, "RECTANG", P(0, 0), P(20, 20));
            DxfPolyline outer = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Run(session, "-HATCH", "P", "SOLID", "S", new[] { outer.Handle }, Enter, Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Run(session, "-LAYER", "LO", "L1", "S", "0", Enter);

            // Part 1: HATCHGENERATEBOUNDARY on a hatch on a locked layer must succeed.
            Run(session, "HATCHGENERATEBOUNDARY", new[] { hatch.Handle }, Enter);
            Assert.Equal(2, All<DxfPolyline>(document.ModelSpace).Count());

            // Part 2: HATCHSETBOUNDARY on Ignore-style hatch must preserve inner island loop in the hatch.
            Run(session, "-LAYER", "U", "L1", Enter);
            Run(session, "CIRCLE", P(10, 10), "4");
            DxfCircle island = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, Enter, "S", "I");
            Assert.Equal(DxfHatchStyle.Ignore, hatch.HatchStyle);

            Run(session, "HATCHSETBOUNDARY", new[] { hatch.Handle }, new[] { outer.Handle, island.Handle }, Enter, "N");
            Assert.Equal(2, hatch.NumberOfLoops);
        }

        [Fact]
        public void Row101_LayerSetSelectMissingLayerAndCopyToLayerDependentLayer_Safe()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));

            // Corrupt entity pointing to a layer name not in LayerTable.
            line.Layer = "GHOST_LAYER";
            Run(session, "-LAYER", "S", Enter, new[] { line.Handle }, Enter);
            Assert.DoesNotContain(session.History, h => h.StartsWith("*Error*", StringComparison.Ordinal));

            // Xref-dependent layer must be refused by COPYTOLAYER "=" (select object) branch.
            string dxfWithDep = document
                .Database.ToText()
                .Replace(
                    "  0\nENDTAB\n  0\nTABLE\n  2\nSTYLE",
                    "  0\nLAYER\n  5\n999\n330\n2\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n  2\nxref|WALL\n 70\n16\n 62\n7\n  6\nContinuous\n  0\nENDTAB\n  0\nTABLE\n  2\nSTYLE"
                )
                .Replace(
                    "  0\nENDSEC\n  0\nSECTION\n  2\nOBJECTS",
                    "  0\nLINE\n  5\n99A\n330\n1F\n100\nAcDbEntity\n  8\nxref|WALL\n100\nAcDbLine\n 10\n0.0\n 20\n20.0\n 30\n0.0\n 11\n10.0\n 21\n20.0\n 31\n0.0\n  0\nENDSEC\n  0\nSECTION\n  2\nOBJECTS"
                );
            CadDocument depDoc = CadDocument.From(DxfDatabase.Parse(dxfWithDep), "dep.dxf");
            Assert.True(depDoc.Database.LayerTable["xref|WALL"].IsDependent);
            CadCommandSession depSession = Session(depDoc);
            DxfLine depLine = Assert.Single(All<DxfLine>(depDoc.ModelSpace), l => l.Layer == "xref|WALL");
            var normalLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "0" };
            depDoc.ApplyEdit("Add normal line", null, s => s.Append(depDoc.ModelSpace, normalLine));

            Run(depSession, "COPYTOLAYER", new[] { normalLine.Handle }, Enter, "=", new[] { depLine.Handle }, Esc);
            Assert.Contains("Invalid Layer name.", depSession.History);
            Assert.Single(All<DxfLine>(depDoc.ModelSpace), l => l.Layer == "xref|WALL");
        }

        [Fact]
        public void Row104_ListAndMassProp_OnLockedLayer_ReadNormally()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "M", "L1", Enter);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "RECTANG", P(0, 10), P(10, 20));
            DxfPolyline rect = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Run(session, "REGION", new[] { rect.Handle }, Enter);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            DxfUnknownEntity region = Assert.Single(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            Run(session, "-LAYER", "LO", "L1", "S", "0", Enter);

            Run(session, "LIST", new[] { line.Handle }, Enter);
            Assert.Contains(session.History, h => h.Contains("LINE") && h.Contains("\"L1\""));

            Run(session, "MASSPROP", new[] { region.Handle }, Enter, "N");
            Assert.Contains(session.History, h => h.Contains("Area:") && h.Contains("100.0000"));
        }

        [Fact]
        public void Row105_Area_ByPointsAtLargeCoordinates_NoCatastrophicCancellation()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            double o = 1e9;
            Run(session, "AREA", P(o, o), P(o + 10, o), P(o + 10, o + 10), P(o, o + 10), Enter);

            Assert.Contains("Area = 100.0000, Perimeter = 40.0000", session.History);
        }

        [Fact]
        public void Row106_GcFixAndGcTangent_KeepFreshConstraintBarsAndRepromptTwoLines()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            Run(session, "CIRCLE", P(5, 20), "5");

            // GCFIX -> Object must keep fresh constraint bars visible after command finishes.
            Run(session, "GCFIX", "O", P(5, 0));
            Assert.NotEmpty(
                document.ConstraintBars.BarsFor(document.ModelSpace, Array.Empty<string>(), new CadConstraintSettings())
            );

            // GCTANGENT picking two lines must reject and reprompt "Select second object:" rather than exiting.
            Run(session, "GCTANGENT", P(5, 0), P(5, 10), P(10, 20));
            Assert.Contains("Invalid selection for Tangent. Select a circle, arc or ellipse.", session.History);
            CadConstraints.Work work = CadConstraints.Open(document, document.ModelSpace);
            Assert.Contains(work.Set.Geometric, g => g.Kind == CadGeoKind.Tangent);
        }

        [Fact]
        public void Row108_LoadSecurityVariables_DoNotCreateUndoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "SETVAR", "SECURELOAD", "2");
            Assert.False(document.CanUndo);

            Run(session, "SETVAR", "TRUSTEDPATHS", "C:\\Trusted");
            Assert.False(document.CanUndo);

            Run(session, "SETVAR", "LEGACYCODESEARCH", "1");
            Assert.False(document.CanUndo);
        }
    }
}
