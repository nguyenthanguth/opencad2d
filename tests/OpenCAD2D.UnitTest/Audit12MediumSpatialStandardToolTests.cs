using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;
using OpenCAD2D.SheetSets;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Red-first verification tests for audit12 MEDIUM findings in Spatial, Standards, SheetSetExamples and ToolPalettes
    /// (rows 60-74).
    /// </summary>
    public sealed class Audit12MediumSpatialStandardToolTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.001, 1E-5);

        [Fact]
        public void Row60_TextFrameWithInfiniteHeightSpan_IsNotUsableAndDoesNotCrashCadMeasure()
        {
            var huge = new CadTextFrame
            {
                X = 0,
                Y = 0,
                Cos = 1,
                Sin = 0,
                X0 = 0,
                X1 = 10,
                Y0 = -1E308,
                Y1 = 1E308,
            };

            Assert.False(huge.IsUsable);

            CadDocument document = Blank();
            var text = new DxfMText
            {
                Contents = "A\\PB",
                Location = GeoPoint3.Origin,
                TextHeight = 1E308,
            };
            CadMeasurement measured = CadMeasure.Of(document, text);
            Assert.NotNull(measured);
        }

        [Fact]
        public void Row61_SpatialFits_HandlesRotatedTextWithMarginAndCollapsedFrameInsideHatchHole()
        {
            // Sub-case 1: rotated 45-degree text at exact clearance 10.0 from candidate [0,10]x[0,5] with Margin=10.0.
            CadDocument doc1 = Blank();
            var turned = new DxfDBText
            {
                TextString = "HELLO",
                Position = new GeoPoint3(20.0, 0.0, 0.0),
                Height = 5.0,
                Rotation = Math.PI / 4.0,
            };
            doc1.Database.ModelSpace.AppendEntity(turned);
            CadTextFrame turnedFrame = CadSpatialIndex.Of(doc1.GetDisplay(doc1.ModelSpace)).Frames[0];
            DisplayBox turnedBox = turnedFrame.Box();
            // Shift text so its leftmost corner is at exact x = 20.0 (exact distance 10.0 from candidate's right edge x = 10.0).
            turned.Position = new GeoPoint3(turned.Position.X + (20.0 - turnedBox.MinX), 0.0, 0.0);
            doc1 = CadDocument.From(doc1.Database, "row61a.dxf");

            CadFrame candidate1 = new CadFrame(0, 0, 10, 5, 0);
            bool fits1 = CadSpatial.Fits(
                doc1,
                doc1.ModelSpace,
                candidate1,
                new CadFreeSpaceOptions { Margin = 10.0 },
                Tol
            );
            Assert.True(fits1);

            // Sub-case 2: hollow hatch [-10,10]^2 with hole [0,2]^2, candidate [0.5,1.5]^2 inside hole, tol = 5.0.
            CadDocument doc2 = Blank();
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[]
                {
                    new GeoPoint2(-10, -10),
                    new GeoPoint2(10, -10),
                    new GeoPoint2(10, 10),
                    new GeoPoint2(-10, 10),
                },
                new[] { 0.0, 0.0, 0.0, 0.0 }
            );
            hatch.AppendLoop(
                DxfHatchLoopTypes.Default,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(2, 0), new GeoPoint2(2, 2), new GeoPoint2(0, 2) },
                new[] { 0.0, 0.0, 0.0, 0.0 }
            );
            doc2.Database.ModelSpace.AppendEntity(hatch);

            CadFrame candidate2 = new CadFrame(0.5, 0.5, 1.0, 1.0, 0.0);
            bool fits2 = CadSpatial.Fits(doc2, doc2.ModelSpace, candidate2, null, new Tolerance(5.0, 1E-5));
            Assert.True(fits2);
        }

        [Fact]
        public void Row62_SpatialIndexKindsOf_IsThreadSafeUnderConcurrentCalls()
        {
            CadDocument document = Blank();

            for (int i = 0; i < 50; i++)
            {
                document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
            }

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            CadSpatialIndex index = CadSpatialIndex.Of(list);
            string[][] results = new string[8][];
            Parallel.For(0, results.Length, i => results[i] = index.KindsOf(document));

            Assert.All(results, r => Assert.Equal(50, r.Length));
            Assert.All(results, r => Assert.Same(results[0], r));
        }

        [Fact]
        public void Row63_XClippedOutTextInBlock_IsExcludedFromSpatialLeavesAndOverlaps()
        {
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "HIDDEN",
                    Position = new GeoPoint3(100, 0, 0),
                    Height = 5.0,
                }
            );
            DisplayText2 hidden = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().First();
            var clip = new DisplayClip2(new double[] { 0, 0, 50, 0, 50, 50, 0, 50 }, new double[] { 0, 0, 0, 0 });
            hidden.BlockClip = new DisplayClipRegion(clip, null);

            Assert.True(hidden.VisibleBounds.IsEmpty);
            CadSpatialIndex index = CadSpatialIndex.OfLoose(new DisplayItem2[] { hidden });
            Assert.Equal(0, index.LeafCount);
        }

        [Fact]
        public void Row65_FontKey_DoesNotTruncateTrueTypeFontNamesContainingDots()
        {
            CadDocument document = Blank();
            var style = new DxfTextStyleTableRecord
            {
                Name = "GOST",
                Font = new DxfFontDescriptor("GOST 2.304 type B", false, false, 0, 0),
            };
            document.Database.TextStyleTable.Add(style);
            var text = new DxfDBText
            {
                TextString = "ABC",
                Position = GeoPoint3.Origin,
                Height = 5.0,
                TextStyleName = "GOST",
            };
            document.Database.ModelSpace.AppendEntity(text);

            CadStandard standard = CadStandard.Parse(
                "{\"schema\":\"opencad2d.standard\",\"version\":1,\"textStyles\":[{\"name\":\"GOST\",\"font\":\"GOST 2.304 type A\"}]}"
            );
            CadStandardResult result = CadStandards.Check(document, standard, 1.0, Tol);

            Assert.Single(result.Violations, v => v.Rule == "text-font");
        }

        [Fact]
        public void Row66_DimChainWithZeroStandardTolerance_UsesCheckToleranceForRotatedEndpoints()
        {
            CadDocument document = Blank();
            double angle = Math.PI / 6.0;
            double ux = Math.Cos(angle);
            double uy = Math.Sin(angle);
            double nx = -uy;
            double ny = ux;
            // Two consecutive 30-degree aligned dimensions whose shared endpoint differs by 1e-12 and dim lines are 3 mm apart.
            CadCommandSession session = Session(document);
            Run(session, "DIMALIGNED", P(0, 0), P(100 * ux, 100 * uy), P(50 * ux + 10 * nx, 50 * uy + 10 * ny));
            Run(
                session,
                "DIMALIGNED",
                P(100 * ux + 1E-12, 100 * uy),
                P(200 * ux, 200 * uy),
                P(150 * ux + 13 * nx, 150 * uy + 13 * ny)
            );

            CadStandard standard = CadStandard.Parse(
                "{\"schema\":\"opencad2d.standard\",\"version\":1,\"dimensionChains\":{\"tolerance\":0,\"reach\":10}}"
            );
            CadStandardResult result = CadStandards.Check(document, standard, 1.0, Tol);

            Assert.Single(result.Violations, v => v.Rule == "dim-chain");
        }

        [Fact]
        public void Row67_StandardDistanceInsideAndFrameSegment_RejectNaNCoordinates()
        {
            double[] corners = { 0, 0, 10, 0, 10, 5, 0, 5 };

            Assert.False(CadStandardDistance.Inside(corners, double.NaN, 2.0));
            CadNearest nearest = CadStandardDistance.FrameSegment(corners, double.NaN, 0.0, 10.0, 0.0);
            Assert.True(double.IsPositiveInfinity(nearest.Distance));
        }

        [Fact]
        public void Row68_EntityQueryTextParts_HandlesMLeaderWithNullMTextWithoutThrowing()
        {
            var mleader = new DxfMLeader { ContentType = DxfContentType.MTextContent, MText = null };

            List<CadTextPart> parts = CadEntityQuery.TextParts(mleader).ToList();

            Assert.Empty(parts);
        }

        [Fact]
        public void Row69_ShippedSheetSetTemplate_MatchesCreateTemplateUnitsAndScaleList()
        {
            string path = Path.Combine(CadSheetSetExamples.ShippedFolder, CadSheetSetExamples.TemplateFileName);
            DxfDatabase shipped = CadDrawingFile.Open(path);

            DxfLayout model = shipped.Layouts.Single(l => l.LayoutName == "Model");
            Assert.Equal(DxfPlotPaperUnit.Millimeters, model.PlotPaperUnits);
            Assert.True(shipped.NamedObjectsDictionary.Contains("ACAD_SCALELIST"));
        }

        [Fact]
        public void Row70_ToolRunRestore_SkipsPurgedLinetypeAndStillRestoresLineweight()
        {
            CadDocument document = Plan();
            document.Database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASHED" });
            document.Database.Celtype = "DASHED";
            document.Database.Celweight = DxfLineWeight.LineWeight025;

            var registry = CadCommandRegistry.CreateDefault();
            registry.Add(new CadCommand("PURGECELTYPE", c =>
                {
                    c.Database.LinetypeTable["DASHED"].Erase();
                    return Enumerable.Empty<CadPrompt>();
                }));

            var session = new CadCommandSession(document, registry);
            CadTool tool = CadTool.ForCommand("Purge", "PURGECELTYPE");
            tool.Linetype = "ByLayer";
            tool.LineWeight = 50;

            Assert.True(session.StartTool(tool));
            Assert.False(session.IsRunning);
            Assert.Equal(DxfLineWeight.LineWeight025, document.Database.Celweight);
        }

        [Fact]
        public void Row71_ToolPalettesPaste_ClampsNegativeAndMaxValueIndexPreservingOrder()
        {
            var set = new CadToolPalettes();
            CadToolPalette p = set.Add("P");
            p.Add(CadTool.ForCommand("A", "LINE"));
            p.Add(CadTool.ForCommand("B", "CIRCLE"));
            set.Copy(
                new[]
                {
                    CadTool.ForCommand("T1", "LINE"),
                    CadTool.ForCommand("T2", "LINE"),
                    CadTool.ForCommand("T3", "LINE"),
                }
            );

            set.Paste(p, -5);
            Assert.Equal(new[] { "T1", "T2", "T3", "A", "B" }, p.Tools.Select(t => t.Name));

            set.Paste(p, int.MaxValue);
            Assert.Equal(new[] { "T1", "T2", "T3", "A", "B", "T1", "T2", "T3" }, p.Tools.Select(t => t.Name));
        }

        [Fact]
        public void Row72_ToolPalettesSaveToDriveRoot_DoesNotThrowArgumentNullException()
        {
            var set = new CadToolPalettes();
            Exception ex = Record.Exception(() => set.Save(@"C:\"));

            Assert.NotNull(ex);
            Assert.False(ex is ArgumentNullException, "Expected IO/UnauthorizedAccess, got: " + ex);
        }

        [Fact]
        public void Row73_ToolPalettesTryParse_RejectsOutOfRangeLineWeightInsteadOfOverflowingToIntMin()
        {
            string json =
                "{\"format\":\"OpenCAD2D.ToolPalettes\",\"version\":1,\"active\":0,\"palettes\":["
                + "{\"name\":\"P\",\"tools\":[{\"kind\":\"command\",\"name\":\"L\",\"command\":\"LINE\",\"lineWeight\":1e30}]}]}";

            Assert.True(CadToolPalettes.TryParse(json, out CadToolPalettes set, out _));
            Assert.Null(set.Palettes[0].Tools[0].LineWeight);
        }

        [Fact]
        public void Row74_TransparentToolWithSpaceAfterApostropheAndUnderscore_DoesNotWriteUnknownCommand()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0));

            Assert.False(session.StartTool(CadTool.ForCommand("T", "' _LINE")));
            Assert.Contains("** That command may not be invoked transparently **", session.History);
            Assert.DoesNotContain(session.History, line =>
                line.IndexOf("Unknown command", StringComparison.OrdinalIgnoreCase) >= 0
            );
        }
    }
}
