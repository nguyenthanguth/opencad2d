using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for the audit21 findings in <c>src/OpenCAD2D.Core/Styles/</c> and
    /// <c>src/OpenCAD2D.Core/Linetypes/</c>, each verified red before its fix.
    /// </summary>
    public sealed class Audit21StylesLinetypesTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        private static void Near(double expected, double actual, double tolerance = 1E-6)
        {
            Assert.True(
                Math.Abs(expected - actual) <= tolerance,
                "Expected " + expected + ", got " + actual + " (diff " + Math.Abs(expected - actual) + ")."
            );
        }

        // Row 7: MLeader Make and LandWords must not add DoglegLength when EnableDogleg is false (or IncludeLanding is false in Sample).
        [Fact]
        public void Row07_MLeaderMakeAndLandWords_WithoutDogleg_DoNotAddDoglegOffsetToMText()
        {
            CadDocument document = Blank();
            Assert.True(CadMLeaderStyleEditor.AddStandard(document).Succeeded);
            CadMLeaderStyleSettings settings = CadMLeaderStyleSettings.Of(
                CadMLeaderStyleEditor.Find(document.Database, "Standard")
            );
            settings.IncludeLanding = true;
            settings.SetLandingDistance = false;
            settings.LandingDistance = 8.0;
            settings.LandingGap = 2.0;
            settings.Scale = 1.0;
            settings.TextHeight = 0.18;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Standard", settings).Succeeded);

            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            DxfMLeader made = CadMLeaderStyleEditor.Make(
                style,
                1.0,
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(15.0, 10.0, 0.0),
                "HI"
            );
            Near(17.0, made.MText.Location.X);

            document.Database.ModelSpace.AppendEntity(made);
            made.SetFromStyle();
            CadMLeaderStyleEditor.LandWords(
                made,
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(15.0, 10.0, 0.0),
                document.Database
            );
            Near(17.0, made.MText.Location.X);

            // Sample with IncludeLanding = false (even when SetLandingDistance = true) also omits dogleg offset.
            settings.IncludeLanding = false;
            settings.SetLandingDistance = true;
            DxfDatabase sample = CadMLeaderStyleEditor.Sample(document.Database, settings);
            DxfMLeader sampleLeader = Assert.Single(sample.ModelSpace.OfType<DxfMLeader>());
            double expectedX = 6.0 * settings.TextHeight + settings.LandingGap;
            Near(expectedX, sampleLeader.MText.Location.X);
        }

        // Row 8: CadDimStyleEditor.Add and Rename must reject invalid AutoCAD symbol characters/control chars, and Rename to exact same name must be a no-op.
        [Fact]
        public void Row08_DimStyleAddAndRename_RejectInvalidNamesAndNoOpOnSameName()
        {
            CadDocument document = Blank();

            Assert.True(CadDimStyleEditor.Add(document, "A\nB", "Standard", null).Refused);
            Assert.False(document.Database.DimStyleTable.Has("A\nB"));
            Assert.True(CadDimStyleEditor.Add(document, "A*B", "Standard", null).Refused);
            Assert.False(document.Database.DimStyleTable.Has("A*B"));
            Assert.True(CadDimStyleEditor.Add(document, "A:B", "Standard", null).Refused);
            Assert.False(document.Database.DimStyleTable.Has("A:B"));

            document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "CustomDim" });
            Assert.False(document.CanUndo);
            Assert.True(CadDimStyleEditor.Rename(document, "CustomDim", "A\rB").Refused);
            Assert.True(CadDimStyleEditor.Rename(document, "CustomDim", "A<B").Refused);

            CadEditResult same = CadDimStyleEditor.Rename(document, "CustomDim", "CustomDim");
            Assert.True(same.Succeeded);
            Assert.Empty(same.Records);
            Assert.False(document.CanUndo);
        }

        // Row 9: CadDimStyleEditor CountUses counts leader/tolerance child uses ($7); Delete refuses while child styles exist (matching AutoCAD 2021 -PURGE).
        [Fact]
        public void Row09_DimStyleChildStyles_AreCountedAndBlockParentDelete()
        {
            CadDocument document = Blank();
            Assert.True(CadDimStyleEditor.Add(document, "CustomDim", "Standard", null).Succeeded);
            document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "CustomDim$0" });
            document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "CustomDim$7" });

            var leader = new DxfLeader { DimensionStyleName = "CustomDim$7" };
            leader.AppendVertex(new GeoPoint3(0.0, 0.0, 0.0));
            leader.AppendVertex(new GeoPoint3(10.0, 10.0, 0.0));
            document.Database.ModelSpace.AppendEntity(leader);

            Assert.Equal(1, CadDimStyleEditor.CountUses(document, "CustomDim"));
            Assert.True(CadDimStyleEditor.Delete(document, "CustomDim").Refused);
            Assert.True(document.Database.DimStyleTable.Has("CustomDim"));

            // Removing the leader leaves unused child styles; AutoCAD 2021 still keeps the parent while children exist.
            leader.Erase();
            Assert.Equal(0, CadDimStyleEditor.CountUses(document, "CustomDim"));
            Assert.True(CadDimStyleEditor.Delete(document, "CustomDim").Refused);
            Assert.True(document.Database.DimStyleTable.Has("CustomDim"));

            // Once child styles are removed, Delete succeeds (matching AutoCAD 2021 -PURGE).
            document.Database.DimStyleTable["CustomDim$0"].Erase();
            document.Database.DimStyleTable["CustomDim$7"].Erase();
            Assert.True(CadDimStyleEditor.Delete(document, "CustomDim").Succeeded);
            Assert.False(document.Database.DimStyleTable.Has("CustomDim"));
        }

        // Row 10: CadTextStyleEditor.Delete must refuse styles referenced by complex linetypes, MLeader entity overrides, or Dimension XDATA DIMTXSTY overrides.
        [Fact]
        public void Row10_TextStyleDelete_RefusesStylesUsedByLinetypeMLeaderOrDimOverride()
        {
            CadDocument document = Blank();
            Assert.True(CadTextStyleEditor.Add(document, "GasText", null).Succeeded);
            Assert.True(CadTextStyleEditor.Add(document, "MldText", null).Succeeded);
            Assert.True(CadTextStyleEditor.Add(document, "DimOvText", null).Succeeded);

            // 1. Complex linetype referencing GasText
            CadLinetypeDefinition gasDef = CadLinetypeFile.ParsePattern(
                "MYGAS",
                "Gas",
                "A,10,-5,[\"G\",GasText,S=1],-5"
            );
            CadLinetypes.Add(document.Database, gasDef);
            Assert.Equal(1, CadTextStyleEditor.CountUses(document.Database, "GasText"));
            Assert.True(CadTextStyleEditor.Delete(document, "GasText").Refused);
            Assert.True(document.Database.TextStyleTable.Has("GasText"));

            // 2. Entity-level text style override on DxfMLeader
            Assert.True(CadMLeaderStyleEditor.AddStandard(document).Succeeded);
            DxfMLeaderStyle mls = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            DxfMLeader mleader = CadMLeaderStyleEditor.Make(
                mls,
                1.0,
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(10.0, 10.0, 0.0),
                "NOTE"
            );
            document.Database.ModelSpace.AppendEntity(mleader);
            mleader.SetFromStyle();
            DxfMText mt = mleader.MText;
            mt.TextStyleName = "MldText";
            mleader.MText = mt;
            Assert.Equal(1, CadTextStyleEditor.CountUses(document.Database, "MldText"));
            Assert.True(CadTextStyleEditor.Delete(document, "MldText").Refused);
            Assert.True(document.Database.TextStyleTable.Has("MldText"));

            // 3. Entity-level XDATA DIMTXSTY override on DxfDimension whose DimBlock has no MText
            var emptyDimBlock = new DxfBlockTableRecord { Name = "EMPTYDIM" };
            document.Database.BlockTable.Add(emptyDimBlock);
            var dim = new DxfRotatedDimension
            {
                XLine1Point = new GeoPoint3(0.0, 0.0, 0.0),
                XLine2Point = new GeoPoint3(10.0, 0.0, 0.0),
                DimLinePoint = new GeoPoint3(5.0, 5.0, 0.0),
                DimensionStyleName = "Standard",
                DimBlock = emptyDimBlock,
            };
            document.Database.ModelSpace.AppendEntity(dim);
            dim.TextStyle = document.Database.TextStyleTable["DimOvText"];
            Assert.Equal(1, CadTextStyleEditor.CountUses(document.Database, "DimOvText"));
            Assert.True(CadTextStyleEditor.Delete(document, "DimOvText").Refused);
            Assert.True(document.Database.TextStyleTable.Has("DimOvText"));
        }

        // Row 10 (Round 3): Dimensions, tolerances and multileaders that only inherit a text style through their
        // dimension/multileader style must not be counted again — only the style record references count.
        [Fact]
        public void Row10_CountUses_DoesNotCountInheritedDimensionsAndMLeadersAgain()
        {
            CadDocument document = Blank();
            Assert.True(CadMLeaderStyleEditor.AddStandard(document).Succeeded);
            int standardBefore = CadTextStyleEditor.CountUses(document.Database, "Standard");
            Assert.True(standardBefore > 0);
            Assert.True(CadTextStyleEditor.IsUsed(document.Database, "Standard"));

            var emptyDimBlock = new DxfBlockTableRecord { Name = "EMPTYDIM_INHERIT" };
            document.Database.BlockTable.Add(emptyDimBlock);
            DxfMLeaderStyle stdMls = CadMLeaderStyleEditor.Find(document.Database, "Standard");

            for (int i = 0; i < 20; i++)
            {
                var dim = new DxfRotatedDimension
                {
                    XLine1Point = new GeoPoint3(i, 0.0, 0.0),
                    XLine2Point = new GeoPoint3(i + 10.0, 0.0, 0.0),
                    DimLinePoint = new GeoPoint3(i + 5.0, 5.0, 0.0),
                    DimensionStyleName = "Standard",
                    DimBlock = emptyDimBlock,
                };
                document.Database.ModelSpace.AppendEntity(dim);
            }

            for (int i = 0; i < 10; i++)
            {
                DxfMLeader ml = CadMLeaderStyleEditor.Make(
                    stdMls,
                    1.0,
                    new GeoPoint3(i, 0.0, 0.0),
                    new GeoPoint3(i + 10.0, 10.0, 0.0),
                    "INHERITED"
                );
                document.Database.ModelSpace.AppendEntity(ml);
                ml.SetFromStyle();
            }

            for (int i = 0; i < 5; i++)
            {
                var tol = new DxfTolerance { Location = new GeoPoint3(i, 20.0, 0.0), Text = "A" };
                document.Database.ModelSpace.AppendEntity(tol);
            }

            // Inheriting entities do not hold their own text style reference; the count stays at the style-record refs.
            Assert.Equal(standardBefore, CadTextStyleEditor.CountUses(document.Database, "Standard"));

            // Same check with a dedicated custom text style referenced by 1 dimstyle + 1 mleaderstyle and inherited by entities.
            Assert.True(CadTextStyleEditor.Add(document, "InheritedOnly", null).Succeeded);
            Assert.Equal(0, CadTextStyleEditor.CountUses(document.Database, "InheritedOnly"));
            Assert.False(CadTextStyleEditor.IsUsed(document.Database, "InheritedOnly"));

            Assert.True(CadDimStyleEditor.Add(document, "DimUsingCustom", "Standard", null).Succeeded);
            document.Database.DimStyleTable["DimUsingCustom"].Dimtxsty = document.Database.TextStyleTable[
                "InheritedOnly"
            ];

            Assert.True(CadMLeaderStyleEditor.Add(document, "MlsUsingCustom", "Standard").Succeeded);
            DxfMLeaderStyle customMls = CadMLeaderStyleEditor.Find(document.Database, "MlsUsingCustom");
            customMls.TextStyle = document.Database.TextStyleTable["InheritedOnly"];

            for (int i = 0; i < 5; i++)
            {
                var dim = new DxfRotatedDimension
                {
                    XLine1Point = new GeoPoint3(i, 30.0, 0.0),
                    XLine2Point = new GeoPoint3(i + 10.0, 30.0, 0.0),
                    DimLinePoint = new GeoPoint3(i + 5.0, 35.0, 0.0),
                    DimensionStyleName = "DimUsingCustom",
                    DimBlock = emptyDimBlock,
                };
                document.Database.ModelSpace.AppendEntity(dim);

                DxfMLeader ml = CadMLeaderStyleEditor.Make(
                    customMls,
                    1.0,
                    new GeoPoint3(i, 40.0, 0.0),
                    new GeoPoint3(i + 10.0, 50.0, 0.0),
                    "CUSTOM"
                );
                document.Database.ModelSpace.AppendEntity(ml);
                ml.MLeaderStyle = "MlsUsingCustom";
                ml.SetFromStyle();
            }

            Assert.Equal(2, CadTextStyleEditor.CountUses(document.Database, "InheritedOnly"));
            Assert.True(CadTextStyleEditor.IsUsed(document.Database, "InheritedOnly"));
            Assert.True(CadTextStyleEditor.Delete(document, "InheritedOnly").Refused);
        }

        // Row 10 (Round 3): Per-entity text style overrides on dimensions, tolerances and multileaders are counted
        // by CountUses/IsUsed and refused by Delete, and stop counting once cleared with SetFromStyle.
        [Fact]
        public void Row10_CountUsesAndDelete_CountPerEntityOverridesOnDimensionToleranceAndMLeader()
        {
            CadDocument document = Blank();
            Assert.True(CadMLeaderStyleEditor.AddStandard(document).Succeeded);
            Assert.True(CadTextStyleEditor.Add(document, "DimOv", null).Succeeded);
            Assert.True(CadTextStyleEditor.Add(document, "TolOv", null).Succeeded);
            Assert.True(CadTextStyleEditor.Add(document, "MldOv", null).Succeeded);
            Assert.True(CadTextStyleEditor.Add(document, "Unused", null).Succeeded);

            var emptyDimBlock = new DxfBlockTableRecord { Name = "EMPTYDIM_OV" };
            document.Database.BlockTable.Add(emptyDimBlock);

            // Dimension per-entity DIMTXSTY override
            var dim = new DxfRotatedDimension
            {
                XLine1Point = new GeoPoint3(0.0, 0.0, 0.0),
                XLine2Point = new GeoPoint3(10.0, 0.0, 0.0),
                DimLinePoint = new GeoPoint3(5.0, 5.0, 0.0),
                DimensionStyleName = "Standard",
                DimBlock = emptyDimBlock,
            };
            document.Database.ModelSpace.AppendEntity(dim);
            Assert.Equal(0, CadTextStyleEditor.CountUses(document.Database, "DimOv"));
            Assert.False(CadTextStyleEditor.IsUsed(document.Database, "DimOv"));

            dim.TextStyle = document.Database.TextStyleTable["DimOv"];
            Assert.Equal(1, CadTextStyleEditor.CountUses(document.Database, "DimOv"));
            Assert.True(CadTextStyleEditor.IsUsed(document.Database, "DimOv"));
            Assert.True(CadTextStyleEditor.Delete(document, "DimOv").Refused);

            dim.SetFromStyle();
            Assert.Equal(0, CadTextStyleEditor.CountUses(document.Database, "DimOv"));
            Assert.False(CadTextStyleEditor.IsUsed(document.Database, "DimOv"));
            Assert.True(CadTextStyleEditor.Delete(document, "DimOv").Succeeded);

            // Tolerance per-entity XDATA DSTYLE 340 override
            var tol = new DxfTolerance { Location = new GeoPoint3(0.0, 20.0, 0.0), Text = "A" };
            document.Database.ModelSpace.AppendEntity(tol);
            string tolStyleHandle = document.Database.TextStyleTable["TolOv"].Handle;
            tol.XData = new[]
            {
                new DxfTypedValue(1001, "ACAD"),
                new DxfTypedValue(1000, "DSTYLE"),
                new DxfTypedValue(1002, "{"),
                new DxfTypedValue(1070, "340"),
                new DxfTypedValue(1005, tolStyleHandle),
                new DxfTypedValue(1002, "}"),
            };
            Assert.Equal(1, CadTextStyleEditor.CountUses(document.Database, "TolOv"));
            Assert.True(CadTextStyleEditor.IsUsed(document.Database, "TolOv"));
            Assert.True(CadTextStyleEditor.Delete(document, "TolOv").Refused);

            // MLeader per-entity text style override
            DxfMLeaderStyle stdMls = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            DxfMLeader ml = CadMLeaderStyleEditor.Make(
                stdMls,
                1.0,
                new GeoPoint3(0.0, 30.0, 0.0),
                new GeoPoint3(10.0, 40.0, 0.0),
                "OV"
            );
            document.Database.ModelSpace.AppendEntity(ml);
            ml.SetFromStyle();
            Assert.Equal(0, CadTextStyleEditor.CountUses(document.Database, "MldOv"));
            Assert.False(CadTextStyleEditor.IsUsed(document.Database, "MldOv"));

            DxfMText mt = ml.MText;
            mt.TextStyleName = "MldOv";
            ml.MText = mt;
            Assert.Equal(1, CadTextStyleEditor.CountUses(document.Database, "MldOv"));
            Assert.True(CadTextStyleEditor.IsUsed(document.Database, "MldOv"));
            Assert.True(CadTextStyleEditor.Delete(document, "MldOv").Refused);

            ml.SetFromStyle();
            Assert.Equal(0, CadTextStyleEditor.CountUses(document.Database, "MldOv"));
            Assert.False(CadTextStyleEditor.IsUsed(document.Database, "MldOv"));
            Assert.True(CadTextStyleEditor.Delete(document, "MldOv").Succeeded);

            Assert.Equal(0, CadTextStyleEditor.CountUses(document.Database, "Unused"));
            Assert.False(CadTextStyleEditor.IsUsed(document.Database, "Unused"));

            // Live $DIMTXSTY header mutation is reflected immediately without stale cache hits.
            DxfTextStyleTableRecord oldHeader = document.Database.Dimtxsty;
            document.Database.Dimtxsty = document.Database.TextStyleTable["Unused"];
            Assert.Equal(1, CadTextStyleEditor.CountUses(document.Database, "Unused"));
            Assert.True(CadTextStyleEditor.IsUsed(document.Database, "Unused"));
            document.Database.Dimtxsty = oldHeader;
            Assert.Equal(0, CadTextStyleEditor.CountUses(document.Database, "Unused"));
            Assert.False(CadTextStyleEditor.IsUsed(document.Database, "Unused"));
        }

        // Row 11: MLeaderStyle and TableStyle Standard/Add must not throw when text style "Standard" has been renamed.
        [Fact]
        public void Row11_MLeaderAndTableStyleAddStandard_SucceedWhenStandardTextStyleWasRenamed()
        {
            CadDocument document = Blank();
            Assert.True(CadTextStyleEditor.Rename(document, "Standard", "Body", standardToo: true).Succeeded);
            Assert.False(document.Database.TextStyleTable.Has("Standard"));

            CadEditResult mleaderAdd = CadMLeaderStyleEditor.AddStandard(document);
            Assert.True(mleaderAdd.Succeeded, mleaderAdd.Message);
            DxfMLeaderStyle mls = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            Assert.NotNull(mls);
            Assert.Equal("Body", mls.TextStyle?.Name);

            CadEditResult tableStandard = CadTableStyleEditor.AddStandard(document);
            Assert.True(tableStandard.Succeeded, tableStandard.Message);
            Assert.NotNull(CadTableStyleEditor.Find(document.Database, "Standard"));

            CadEditResult tableCustom = CadTableStyleEditor.Add(document, "MyTable", null);
            Assert.True(tableCustom.Succeeded, tableCustom.Message);
            Assert.NotNull(CadTableStyleEditor.Find(document.Database, "MyTable"));
        }

        // Row 12: RedrawAnnotative must not erase or overwrite a named (non-anonymous) user block referenced by an annotative context.
        [Fact]
        public void Row12_RedrawAnnotative_DoesNotEraseNamedUserBlockInContext()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            Assert.Null(CadCommands.MakeDimensionAnnotative(document.Database, dim, true));
            DxfAnnotationScale second =
                document.Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES").GetContext("1:2")
                as DxfAnnotationScale;
            if (second == null)
            {
                second = new DxfAnnotationScale
                {
                    Name = "1:2",
                    PaperUnits = 1.0,
                    DrawingUnits = 2.0,
                };
                document.Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES").AddContext(second);
            }
            CadCommands.AddDimensionScale(document.Database, dim, second);

            // Create a named user block and point the secondary annotative context to it via DXF round-trip.
            var titleBlock = new DxfBlockTableRecord { Name = "TITLEBLOCK" };
            document.Database.BlockTable.Add(titleBlock);
            var marker = new DxfCircle(new GeoPoint3(500.0, 500.0, 0.0), GeoVector3.ZAxis, 25.0);
            titleBlock.AppendEntity(marker);

            DxfBlockTableRecord secondaryBlock = document.Database.BlockTable.Single(b =>
                b.Name.StartsWith("*D", StringComparison.Ordinal) && b.Name != dim.DimBlock.Name
            );
            string secondaryName = secondaryBlock.Name;

            string dxf;
            using (var ms = new MemoryStream())
            {
                document.Database.Save(ms);
                dxf = Encoding.UTF8.GetString(ms.ToArray());
            }

            // Replace the secondary context's block name (group 2 inside OBJECTS) with TITLEBLOCK.
            string normalized = dxf.Replace("\r\n", "\n");
            int objectsStart = normalized.IndexOf("\nOBJECTS\n", StringComparison.Ordinal);
            Assert.True(objectsStart > 0);
            string needle = "\n  2\n" + secondaryName + "\n";
            int foundAt = normalized.IndexOf(needle, objectsStart, StringComparison.Ordinal);
            Assert.True(foundAt > 0, "Expected secondary context block name " + secondaryName + " in OBJECTS.");
            string patched =
                normalized.Substring(0, foundAt)
                + "\n  2\nTITLEBLOCK\n"
                + normalized.Substring(foundAt + needle.Length);

            DxfDatabase reloaded;
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(patched)))
            {
                reloaded = DxfDatabase.Open(ms);
            }

            DxfRotatedDimension reloadedDim = Assert.Single(reloaded.ModelSpace.OfType<DxfRotatedDimension>());
            DxfBlockTableRecord reloadedTitle = reloaded.BlockTable["TITLEBLOCK"];
            Assert.Single(reloadedTitle.OfType<DxfCircle>());

            bool redrawn = CadCommands.Redraw(reloadedDim, reloaded);
            Assert.False(redrawn);
            Assert.Single(reloadedTitle.OfType<DxfCircle>());
        }

        // Row 38: CadDimStyleEditor.Override with non-empty non-dimension handles must not mutate global $DIM*, and duplicate handles are deduplicated.
        [Fact]
        public void Row38_DimStyleOverride_NonDimensionHandlesDoNotMutateHeaderAndDuplicatesDedup()
        {
            CadDocument document = Blank();
            double beforeAsz = document.Database.GetDimstyleData().Dimasz;
            var line = new DxfLine(new GeoPoint3(0.0, 0.0, 0.0), new GeoPoint3(10.0, 0.0, 0.0));
            document.Database.ModelSpace.AppendEntity(line);

            CadEditResult nonDim = CadDimStyleEditor.Override(
                document,
                new[] { line.Handle },
                new Dictionary<string, object> { ["Dimasz"] = 10.0 }
            );
            Assert.True(nonDim.Succeeded);
            Assert.Empty(nonDim.Records);
            Near(beforeAsz, document.Database.GetDimstyleData().Dimasz);

            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            CadEditResult dup = CadDimStyleEditor.Override(
                document,
                new[] { dim.Handle, dim.Handle },
                new Dictionary<string, object> { ["Dimasz"] = 7.5 }
            );
            Assert.True(dup.Succeeded);
            Assert.Single(dup.Records);
        }

        // Row 39: CadDimStyleEditor / CadArrowheads.Ensure must not allow layout blocks (*Model_Space, *Paper_Space) as arrowheads.
        [Fact]
        public void Row39_DimStyleArrowhead_RejectsLayoutBlocks()
        {
            CadDocument document = Blank();

            Assert.Null(CadArrowheads.Ensure(document.Database, "*Model_Space"));
            Assert.Null(CadArrowheads.Ensure(document.Database, "*Paper_Space"));

            CadDimStyleEditor.Apply(
                document,
                "Standard",
                new Dictionary<string, object> { ["Dimblk"] = "*Model_Space" }
            );
            Assert.Null(document.Database.DimStyleTable["Standard"].Dimblk);
        }

        // Row 40: CadDimStyleEditor.Measures for DIMCEN# with negative DIMCEN formats positive magnitude.
        [Fact]
        public void Row40_DimStyleMeasures_NegativeDimcenFormatsUnsignedMagnitude()
        {
            CadDocument document = Blank();
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(
                document.Database.DimStyleTable["Standard"]
            );
            values["Dimcen"] = -2.5;

            CadStyleSample sample = CadDimStyleEditor.Sample(
                document.Database,
                values,
                CadDimSampleKind.SymbolsAndArrows
            );
            IReadOnlyList<CadStyleMeasure> measures = CadDimStyleEditor.Measures(sample, values, "DIMCEN#");
            CadStyleMeasure measure = Assert.Single(measures);
            Assert.Equal("DIMCEN = 2.5", measure.Label);
        }

        // Row 41: -STYLE with lowercase TrueType name uses canonical family name, and ".ttf" is refused as Font not available.
        [Fact]
        public void Row41_TypedStyleCommand_UsesInstalledCaseForTrueTypeAndRefusesBareExtension()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-STYLE", "Notes", "arial", "0", "1", "0", "N", "N");
            Assert.True(document.Database.TextStyleTable.Has("Notes"));
            DxfTextStyleTableRecord notes = document.Database.TextStyleTable["Notes"];
            Assert.Equal("Arial", notes.Font.TypeFace);

            int beforeHistory = session.History.Count;
            Run(session, "-STYLE", "DotTtf", ".ttf");
            Assert.False(document.Database.TextStyleTable.Has("DotTtf"));
            Assert.Contains(session.History.Skip(beforeHistory), h => h.Contains("Font not available."));
        }

        // Row 42: CadTextStyleEditor.Current falls back to existing style when Standard is renamed; SetCurrent is a no-op when already current.
        [Fact]
        public void Row42_TextStyleCurrentFallbackAndSetCurrentNoOp()
        {
            CadDocument document = Blank();
            Assert.True(CadTextStyleEditor.Rename(document, "Standard", "Body", standardToo: true).Succeeded);
            Assert.True(CadTextStyleEditor.SetCurrent(document, "Body").Succeeded);

            // Clear $TEXTSTYLE in a fresh clone or check fallback when header names missing style:
            string dxf;
            using (var ms = new MemoryStream())
            {
                document.Database.Save(ms);
                dxf = Encoding.UTF8.GetString(ms.ToArray());
            }

            string broken = dxf.Replace("\r\n", "\n").Replace("$TEXTSTYLE\n  7\nBody\n", "$TEXTSTYLE\n  7\n\n");
            DxfDatabase reloaded;
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(broken)))
            {
                reloaded = DxfDatabase.Open(ms);
            }

            Assert.Equal("Body", CadTextStyleEditor.Current(reloaded));

            // SetCurrent when already current creates no undo step.
            var fresh = CadDocument.From(reloaded);
            Assert.False(fresh.CanUndo);
            CadEditResult noop = CadTextStyleEditor.SetCurrent(fresh, "Body");
            Assert.True(noop.Succeeded);
            Assert.Empty(noop.Records);
            Assert.False(fresh.CanUndo);
        }

        // Row 43: CadMLeaderStyleEditor.Restyle preserves entity-level overrides on TextStyle, attachments, TextAngleType, BlockColor/Scale/Connection.
        [Fact]
        public void Row43_MLeaderStyleApply_PreservesExtendedEntityOverrides()
        {
            CadDocument document = Blank();
            Assert.True(CadTextStyleEditor.Add(document, "Notes", null).Succeeded);
            Assert.True(CadMLeaderStyleEditor.AddStandard(document).Succeeded);
            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, "Standard");

            DxfMLeader mleader = CadMLeaderStyleEditor.Make(
                style,
                1.0,
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(15.0, 10.0, 0.0),
                "OVERRIDE"
            );
            document.Database.ModelSpace.AppendEntity(mleader);
            mleader.SetFromStyle();
            CadMLeaderStyleEditor.LandWords(
                mleader,
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(15.0, 10.0, 0.0),
                document.Database
            );

            // Apply entity-level overrides
            DxfMText words = mleader.MText;
            words.TextStyleName = "Notes";
            mleader.MText = words;
            mleader.TextAngleType = DxfTextAngleType.HorizontalAngle;
            mleader.SetTextAttachmentType(DxfTextAttachmentType.AttachmentTopOfTop, DxfLeaderDirectionType.LeftLeader);
            mleader.BlockColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            mleader.BlockScale = new GeoVector3(2.5, 2.5, 2.5);
            mleader.BlockConnectionType = DxfBlockConnectionType.ConnectBase;

            // Change an unrelated style setting (TextHeight)
            CadMLeaderStyleSettings updated = CadMLeaderStyleSettings.Of(style);
            updated.TextHeight = 5.0;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Standard", updated).Succeeded);

            Assert.Equal("Notes", mleader.MText.TextStyleName);
            Assert.Equal(DxfTextAngleType.HorizontalAngle, mleader.TextAngleType);
            Assert.Equal(
                DxfTextAttachmentType.AttachmentTopOfTop,
                mleader.GetTextAttachmentType(DxfLeaderDirectionType.LeftLeader)
            );
            Assert.Equal(1, mleader.BlockColor.ColorIndex);
            Near(2.5, mleader.BlockScale.X);
            Assert.Equal(DxfBlockConnectionType.ConnectBase, mleader.BlockConnectionType);
        }

        // Row 44: TryReadSfntFaceNames skips non-Unicode Windows encodings (encodingID 2..6) and trims family/face names.
        [Fact]
        public void Row44_TryReadSfntFaceNames_SkipsLegacyEncodingAndTrimsNames()
        {
            // Build a minimal SFNT name table with:
            // Record 0: platform 3, encoding 2 (ShiftJIS), lang 0x0411, id 1, raw ShiftJIS bytes (not UTF-16BE)
            // Record 1: platform 3, encoding 1 (Unicode BMP), lang 0x0409, id 1, "MyFont " (trailing space)
            // Record 2: platform 3, encoding 1 (Unicode BMP), lang 0x0409, id 2, " Regular "
            byte[] shiftJisBytes = new byte[] { 0x82, 0xA0, 0x82, 0xA2 };
            byte[] familyBytes = Encoding.BigEndianUnicode.GetBytes("MyFont ");
            byte[] faceBytes = Encoding.BigEndianUnicode.GetBytes(" Regular ");

            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                void WriteBig16(int v)
                {
                    bw.Write((byte)((v >> 8) & 0xFF));
                    bw.Write((byte)(v & 0xFF));
                }

                // Header: format=0, count=3, stringOffset=6 + 3*12 = 42
                WriteBig16(0);
                WriteBig16(3);
                WriteBig16(42);

                // Record 0: platform=3, encoding=2 (ShiftJIS), lang=0x0411, id=1
                WriteBig16(3);
                WriteBig16(2);
                WriteBig16(0x0411);
                WriteBig16(1);
                WriteBig16(shiftJisBytes.Length);
                WriteBig16(0);

                // Record 1: platform=3, encoding=1 (Unicode BMP), lang=0x0409, id=1
                WriteBig16(3);
                WriteBig16(1);
                WriteBig16(0x0409);
                WriteBig16(1);
                WriteBig16(familyBytes.Length);
                WriteBig16(shiftJisBytes.Length);

                // Record 2: platform=3, encoding=1 (Unicode BMP), lang=0x0409, id=2
                WriteBig16(3);
                WriteBig16(1);
                WriteBig16(0x0409);
                WriteBig16(2);
                WriteBig16(faceBytes.Length);
                WriteBig16(shiftJisBytes.Length + familyBytes.Length);

                bw.Write(shiftJisBytes);
                bw.Write(familyBytes);
                bw.Write(faceBytes);
                bw.Flush();

                ms.Position = 0;
                using (var br = new BinaryReader(ms))
                {
                    bool ok = CadTrueTypeFonts.TryReadSfntFaceNames(
                        ms,
                        br,
                        0,
                        out string family,
                        out string face,
                        out List<KeyValuePair<int, string>> named
                    );
                    Assert.True(ok);
                    Assert.Equal("MyFont", family);
                    Assert.Equal("Regular", face);
                    Assert.Single(named);
                    Assert.Equal("MyFont", named[0].Value);
                }
            }
        }

        // Row 45: Dimscale = +Infinity must fall back to 1.0 in PositiveScale and Measures.
        [Fact]
        public void Row45_DimscalePositiveInfinity_FallsBackToOne()
        {
            CadDocument document = Blank();
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(
                document.Database.DimStyleTable["Standard"]
            );

            CadStyleSample sample = CadDimStyleEditor.Sample(document.Database, values, CadDimSampleKind.Lines);
            values["Dimscale"] = double.PositiveInfinity;

            IReadOnlyList<CadStyleMeasure> measures = CadDimStyleEditor.Measures(sample, values, "DIMEXE");
            CadStyleMeasure measure = Assert.Single(measures);
            Assert.True(IsFinite(measure.To.X) && IsFinite(measure.To.Y));
            Near(1.0, CadCommands.PositiveScale(double.PositiveInfinity));
        }

        // Row 46: Foot and LinearPicture guard against overflow to Infinity on huge coordinates with near-parallel oblique lines.
        [Fact]
        public void Row46_DimensionFoot_GuardsOverflowToNonFinite()
        {
            var point = new GeoPoint2(1E305, 1E305);
            var onLine = new GeoPoint2(0.0, 0.0);
            var along = new GeoVector2(1.0, 0.0);
            // Cross(slant, along) = -sin(2e-9) ≈ -2e-9, magnitude > 1e-9, so 1e305 / 2e-9 overflows double.
            GeoPoint2 foot = CadCommands.Foot(point, onLine, along, 2E-9);
            Assert.True(IsFinite(foot.X) && IsFinite(foot.Y));
        }

        // Row 47: CadDimStyleEditor.Current(null) throws ArgumentNullException (not NullReferenceException).
        [Fact]
        public void Row47_DimStyleCurrent_NullDatabaseThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => CadDimStyleEditor.Current(null));
        }

        // Row 48: CadSupportFiles.Find skips malformed support folder paths and deduplicates trailing slashes.
        [Fact]
        public void Row48_SupportFiles_MalformedFolderDoesNotAbortSearchAndTrailingSlashDedup()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "a21sty-sf-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                string filePath = Path.Combine(tempDir, "mine.lin");
                File.WriteAllText(filePath, "*MINE,test\nA,10,-5\n");

                CadDocument document = Blank();
                document.SupportFolders = new[] { @"C:\bad|dir", tempDir + "\\", tempDir };

                // Trailing slash deduplication: tempDir\ and tempDir collapse to one entry.
                Assert.Equal(2, document.SupportFolders.Count);

                // Malformed folder C:\bad|dir must not abort search of tempDir.
                string found = CadSupportFiles.Find(document, "mine.lin");
                Assert.NotNull(found);
                Assert.Equal(Path.GetFullPath(filePath), found, StringComparer.OrdinalIgnoreCase);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        // Row 49: CadLinetypes.Rename, Add, and Load reject AutoCAD reserved names (ByLayer, ByBlock, Continuous) even on minimal DXF without those records.
        [Fact]
        public void Row49_Linetypes_RejectReservedNamesEvenWhenAbsentFromTable()
        {
            string minimalR12 =
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1009\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nTABLES\n  0\nTABLE\n  2\nLTYPE\n 70\n1\n"
                + "  0\nLTYPE\n  2\nDASHED\n 70\n0\n  3\nDashed\n 72\n65\n 73\n2\n 40\n15.0\n 49\n10.0\n 49\n-5.0\n"
                + "  0\nENDTAB\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n  0\nEOF\n";

            DxfDatabase db;
            using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(minimalR12)))
            {
                db = DxfDatabase.Open(ms);
            }

            Assert.False(db.LinetypeTable.Has("Continuous"));
            CadDocument document = CadDocument.From(db);

            Assert.True(CadLinetypes.Rename(document, "DASHED", "Continuous").Refused);
            Assert.True(CadLinetypes.Rename(document, "DASHED", "ByLayer").Refused);
            Assert.True(CadLinetypes.Rename(document, "DASHED", "ByBlock").Refused);

            CadLinetypeDefinition fakeCont = CadLinetypeFile.ParsePattern("Continuous", "Fake", "A,10,-5");
            Assert.Throws<ArgumentException>(() => CadLinetypes.Add(db, fakeCont));
        }

        // Row 50: CadLinetypeFile.Parse rejects negative first element, zero total pattern length, and non-finite total length.
        [Fact]
        public void Row50_LinetypeFileParse_RejectsNegativeFirstZeroTotalAndOverflowLength()
        {
            CadLinetypeDefinition neg = CadLinetypeFile.Parse("*NEG\nA,-5,10\n").Single();
            Assert.NotNull(neg.Fault);

            CadLinetypeDefinition zero = CadLinetypeFile.Parse("*ZERO\nA,0\n").Single();
            Assert.NotNull(zero.Fault);

            CadLinetypeDefinition inf = CadLinetypeFile.Parse("*INF\nA,1e308,-1e308\n").Single();
            Assert.NotNull(inf.Fault);

            // Dot followed by gap (A,0,-5) is valid in AutoCAD 2021.
            CadLinetypeDefinition dotGap = CadLinetypeFile.Parse("*DOTGAP\nA,0,-5\n").Single();
            Assert.Null(dotGap.Fault);
        }

        // Row 51: CadLinetypeFile.Parse rejects malformed quoted text strings in complex elements.
        [Fact]
        public void Row51_LinetypeFileParse_RejectsMalformedQuotedTextInComplexElement()
        {
            CadLinetypeDefinition trailing = CadLinetypeFile
                .Parse("*T1\nA,10,-5,[\"GAS\"junk,STANDARD,S=1],-5\n")
                .Single();
            Assert.NotNull(trailing.Fault);

            CadLinetypeDefinition internalQuote = CadLinetypeFile
                .Parse("*T2\nA,10,-5,[\"A\" \"B\",STANDARD,S=1],-5\n")
                .Single();
            Assert.NotNull(internalQuote.Fault);
        }

        // Row 67: Apply checks SameAs before validation, SameAs normalizes FileName/Arrowhead, and MLeader Sample copies ObliquingAngle.
        [Fact]
        public void Row67_StyleApplyChecksSameAsFirstAndMLeaderSampleCopiesObliquingAngle()
        {
            CadDocument document = Blank();

            // 1. TextStyle with out-of-range oblique angle (86 deg) from an imported DXF: unchanged Apply must succeed as no-op.
            string dxf;
            using (var ms = new MemoryStream())
            {
                document.Database.Save(ms);
                dxf = Encoding.UTF8.GetString(ms.ToArray());
            }

            string normalized = dxf.Replace("\r\n", "\n");
            int stylePos = normalized.IndexOf("\n  0\nSTYLE\n", StringComparison.Ordinal);
            Assert.True(stylePos > 0);
            int slantPos = normalized.IndexOf("\n 50\n", stylePos, StringComparison.Ordinal);
            Assert.True(slantPos > 0);
            int slantEnd = normalized.IndexOf('\n', slantPos + 5);
            Assert.True(slantEnd > slantPos);
            string patched = normalized.Substring(0, slantPos + 5) + "86.0" + normalized.Substring(slantEnd);
            DxfDatabase imported;
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(patched)))
            {
                imported = DxfDatabase.Open(ms);
            }

            CadDocument importedDoc = CadDocument.From(imported);
            DxfTextStyleTableRecord stdText = importedDoc.Database.TextStyleTable["Standard"];
            CadTextStyleSettings unchangedText = CadTextStyleSettings.Of(stdText);
            CadEditResult textNoop = CadTextStyleEditor.Apply(importedDoc, "Standard", unchangedText);
            Assert.True(textNoop.Succeeded, textNoop.Message);
            Assert.Empty(textNoop.Records);

            // 2. CadTextStyleSettings.SameAs treats null and "" FileName equally; CadMLeaderStyleSettings.SameAs treats "" and "Closed filled" equally.
            var tsA = new CadTextStyleSettings { FileName = null };
            var tsB = new CadTextStyleSettings { FileName = string.Empty };
            Assert.True(tsA.SameAs(tsB));

            var mlA = new CadMLeaderStyleSettings { Arrowhead = string.Empty };
            var mlB = new CadMLeaderStyleSettings { Arrowhead = CadArrowheads.ClosedFilled };
            Assert.True(mlA.SameAs(mlB));

            // 3. MLeaderStyleEditor.Sample copies ObliquingAngle from source text style.
            document.Database.TextStyleTable["Standard"].ObliquingAngle = 15.0 * Math.PI / 180.0;
            DxfDatabase mlSample = CadMLeaderStyleEditor.Sample(document.Database, new CadMLeaderStyleSettings());
            Near(15.0 * Math.PI / 180.0, mlSample.TextStyleTable["Standard"].ObliquingAngle);
        }

        // Row 68: CadFontMetrics handles NotSupportedException paths, signed negative sCapHeight, and platform 0 cmap.
        [Fact]
        public void Row68_FontMetrics_HandlesBadColonPathSignedCapHeightAndPlatform0Cmap()
        {
            // 1. Path with ':' on net48 throws NotSupportedException unless caught.
            Assert.Null(CadFontMetrics.Of(@"C:\dir\a:b.ttf"));

            // 2. Minimal synthetic TTF with OS/2 v2 sCapHeight = -1 (0xFFFF) and cmap platform 0 (Unicode BMP, format 4).
            string tempFile = Path.Combine(Path.GetTempPath(), "a21sty-fm-" + Guid.NewGuid().ToString("N") + ".ttf");

            try
            {
                byte[] ttf = BuildMinimalTtfWithSignedCapAndPlatform0Cmap();
                File.WriteAllBytes(tempFile, ttf);

                CadFontMetrics metrics = CadFontMetrics.Of(tempFile);
                Assert.NotNull(metrics);
                Near(0.0, metrics.CapHeight);
                // 'A' maps to glyph 1 with advance 600 / 1000 = 0.6 (not glyph 0 .notdef with advance 200 / 1000 = 0.2).
                Near(0.6, metrics.Width("A"));
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
        }

        // Row 69: Non-finite guards in CadDimensionWords & MLeader Preview, char in DimStyle Parts.Number, and CadTableRecords layout block + paramName.
        [Fact]
        public void Row69_StyleEdgeCases_NonFiniteMeasureCharNumberAndTableRecordsValidation()
        {
            CadDocument document = Blank();

            // 1. CadDimensionWords.TryMeasure rejects +Infinity height.
            Assert.False(
                CadDimensionWords.TryMeasure(
                    document.Database.TextStyleTable["Standard"],
                    "ABC",
                    double.PositiveInfinity,
                    out _,
                    out _
                )
            );

            // 2. DimStyleEditor.Measures must not throw InvalidCastException when a char (like Dimdsep) is read as a number,
            //    and MLeader Preview.Measures must guard non-finite sizes.
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(
                document.Database.DimStyleTable["Standard"]
            );
            values["Dimexe"] = '.'; // char, like Dimdsep
            CadStyleSample dimSample = CadDimStyleEditor.Sample(
                document.Database,
                CadDimStyleEditor.Read(document.Database.DimStyleTable["Standard"]),
                CadDimSampleKind.Lines
            );
            IReadOnlyList<CadStyleMeasure> dimMeasures = CadDimStyleEditor.Measures(dimSample, values, "DIMEXE");
            Assert.NotNull(dimMeasures);

            var badMl = new CadMLeaderStyleSettings { ArrowSize = double.PositiveInfinity };
            CadStyleSample mlSample = CadMLeaderStyleEditor.PreviewSample(
                document.Database,
                new CadMLeaderStyleSettings()
            );
            Assert.Empty(CadMLeaderStyleEditor.Measures(mlSample, badMl, "ArrowSize"));

            // 3. CadTableRecords.Add reports accurate ParamName and rejects layout blocks (*Model_Space).
            var source = new DxfDatabase("AC1027");
            ArgumentNullException nullEx = Assert.Throws<ArgumentNullException>(() =>
                CadTableRecords.Add(
                    document.Database,
                    source,
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    null,
                    Array.Empty<string>()
                )
            );
            Assert.Equal("blocks", nullEx.ParamName);

            Assert.Throws<ArgumentException>(() =>
                CadTableRecords.Add(
                    document.Database,
                    source,
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    new[] { "*Model_Space" },
                    Array.Empty<string>()
                )
            );
        }

        // Row 70: CadLinetypes.Load deduplicates Present and does not put a name in both Refused and Loaded; CadLinetypeFile.ReadText handles UTF-16 BOM.
        [Fact]
        public void Row70_LinetypeLoadDeduplicatesAndReadTextHandlesUtf16Bom()
        {
            CadDocument document = Blank();
            CadLinetypes.Add(document.Database, CadLinetypeFile.ParsePattern("DASHED", "Dashed", "A,10,-5"));

            IReadOnlyList<CadLinetypeDefinition> defs = CadLinetypeFile.Parse(
                "*DASHED,d1\nA,10,-5\n" + "*DASHED,d2\nA,10,-5\n" + "*MIXED,bad\nA,-5,10\n" + "*MIXED,good\nA,10,-5\n"
            );

            CadLinetypeLoad load = CadLinetypes.Load(document, defs, CadLinetypeFile.BuiltInName);
            Assert.Single(load.Present);
            Assert.Equal("DASHED", load.Present[0]);
            Assert.Single(load.Refused);
            Assert.Empty(load.Loaded);

            string tempLin = Path.Combine(Path.GetTempPath(), "a21sty-u16-" + Guid.NewGuid().ToString("N") + ".lin");

            try
            {
                File.WriteAllText(tempLin, "*U16DASH,UTF16\r\nA,10,-5\r\n", Encoding.Unicode);
                IReadOnlyList<CadLinetypeDefinition> read = CadLinetypeFile.Read(tempLin);
                CadLinetypeDefinition u16 = Assert.Single(read);
                Assert.Equal("U16DASH", u16.Name);
                Assert.Null(u16.Fault);
            }
            finally
            {
                if (File.Exists(tempLin))
                {
                    File.Delete(tempLin);
                }
            }
        }

        private static byte[] BuildMinimalTtfWithSignedCapAndPlatform0Cmap()
        {
            void WriteBig16(BinaryWriter bw, int v)
            {
                bw.Write((byte)((v >> 8) & 0xFF));
                bw.Write((byte)(v & 0xFF));
            }

            void WriteBig32(BinaryWriter bw, uint v)
            {
                bw.Write((byte)((v >> 24) & 0xFF));
                bw.Write((byte)((v >> 16) & 0xFF));
                bw.Write((byte)((v >> 8) & 0xFF));
                bw.Write((byte)(v & 0xFF));
            }

            byte[] MakeTable(Action<BinaryWriter> fill)
            {
                using (var ms = new MemoryStream())
                using (var bw = new BinaryWriter(ms))
                {
                    fill(bw);
                    bw.Flush();
                    return ms.ToArray();
                }
            }

            // head (54 bytes): unitsPerEm = 1000 at offset 18
            byte[] head = MakeTable(bw =>
            {
                bw.Write(new byte[18]);
                WriteBig16(bw, 1000);
                bw.Write(new byte[34]);
            });

            // hhea (36 bytes): numberOfHMetrics = 2 at offset 34
            byte[] hhea = MakeTable(bw =>
            {
                bw.Write(new byte[34]);
                WriteBig16(bw, 2);
            });

            // OS/2 v2 (96 bytes): version=2 at 0, usWinAscent=900 at 74, usWinDescent=200 at 76, sCapHeight=-1 (0xFFFF) at 88
            byte[] os2 = MakeTable(bw =>
            {
                WriteBig16(bw, 2);
                bw.Write(new byte[72]);
                WriteBig16(bw, 900);
                WriteBig16(bw, 200);
                bw.Write(new byte[10]);
                WriteBig16(bw, 0xFFFF);
                bw.Write(new byte[6]);
            });

            // hmtx (8 bytes): glyph 0 (.notdef) advance=200, glyph 1 ('A') advance=600
            byte[] hmtx = MakeTable(bw =>
            {
                WriteBig16(bw, 200);
                WriteBig16(bw, 0);
                WriteBig16(bw, 600);
                WriteBig16(bw, 0);
            });

            // cmap: 1 subtable, platform=0 (Unicode), encoding=3 (BMP), format=4 mapping 'A' (65) -> glyph 1
            byte[] cmap = MakeTable(bw =>
            {
                WriteBig16(bw, 0); // version
                WriteBig16(bw, 1); // numTables
                WriteBig16(bw, 0); // platformID = 0 (Unicode)
                WriteBig16(bw, 3); // encodingID = 3 (BMP)
                WriteBig32(bw, 12); // offset = 12
                // Format 4 subtable (2 segments: 'A'..'A' and 0xFFFF..0xFFFF) -> length = 14 + 2*2 + 2 + 2*2 + 2*2 + 2*2 = 32
                WriteBig16(bw, 4); // format
                WriteBig16(bw, 32); // length
                WriteBig16(bw, 0); // language
                WriteBig16(bw, 4); // segCountX2 = 2 * 2
                WriteBig16(bw, 4); // searchRange
                WriteBig16(bw, 1); // entrySelector
                WriteBig16(bw, 0); // rangeShift
                WriteBig16(bw, 65); // endCode[0] = 'A'
                WriteBig16(bw, 0xFFFF); // endCode[1]
                WriteBig16(bw, 0); // reservedPad
                WriteBig16(bw, 65); // startCode[0] = 'A'
                WriteBig16(bw, 0xFFFF); // startCode[1]
                WriteBig16(bw, (1 - 65) & 0xFFFF); // idDelta[0] => 65 + delta = 1
                WriteBig16(bw, 1); // idDelta[1]
                WriteBig16(bw, 0); // idRangeOffset[0]
                WriteBig16(bw, 0); // idRangeOffset[1]
            });

            var tables = new[]
            {
                new KeyValuePair<string, byte[]>("OS/2", os2),
                new KeyValuePair<string, byte[]>("cmap", cmap),
                new KeyValuePair<string, byte[]>("head", head),
                new KeyValuePair<string, byte[]>("hhea", hhea),
                new KeyValuePair<string, byte[]>("hmtx", hmtx),
            };

            return MakeTable(bw =>
            {
                WriteBig32(bw, 0x00010000); // sfntVersion
                WriteBig16(bw, tables.Length);
                WriteBig16(bw, 64);
                WriteBig16(bw, 2);
                WriteBig16(bw, 16);

                uint offset = (uint)(12 + 16 * tables.Length);

                foreach (KeyValuePair<string, byte[]> t in tables)
                {
                    bw.Write(Encoding.ASCII.GetBytes(t.Key));
                    WriteBig32(bw, 0); // checksum
                    WriteBig32(bw, offset);
                    WriteBig32(bw, (uint)t.Value.Length);
                    offset += (uint)t.Value.Length;
                }

                foreach (KeyValuePair<string, byte[]> t in tables)
                {
                    bw.Write(t.Value);
                }
            });
        }
    }

    /// <summary>
    /// Timing test for <see cref="CadTextStyleEditor.IsUsed"/> across many unused styles (follow-up from a21sty REVIEW-3):
    /// checking every style cold must build the use index once instead of walking the whole drawing for each unused style.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class TextStyleUseIndexSpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void IsUsed_ManyUnusedStylesCold_ReusesBuiltUseIndexWithinCountUsesCost()
        {
            CadDocument document = Blank();
            Assert.True(CadMLeaderStyleEditor.AddStandard(document).Succeeded);

            var allNames = new List<string> { "Standard" };

            for (int i = 1; i <= 12; i++)
            {
                string name = "S" + i;
                Assert.True(CadTextStyleEditor.Add(document, name, null).Succeeded);
                allNames.Add(name);
            }

            for (int i = 1; i <= 40; i++)
            {
                string name = "U" + i;
                Assert.True(CadTextStyleEditor.Add(document, name, null).Succeeded);
                allNames.Add(name);
            }

            DxfDBText probeText = null;

            for (int i = 0; i < 4000; i++)
            {
                var text = new DxfDBText
                {
                    TextString = "T" + i,
                    Position = new GeoPoint3(i % 100 * 10.0, i / 100 * 10.0, 0.0),
                    Height = 2.5,
                    TextStyleName = "S" + (1 + i % 12),
                };
                document.Database.ModelSpace.AppendEntity(text);

                if (probeText == null)
                {
                    probeText = text;
                }
            }

            var emptyDimBlock = new DxfBlockTableRecord { Name = "EMPTYDIM_SPEED" };
            document.Database.BlockTable.Add(emptyDimBlock);

            for (int i = 0; i < 4000; i++)
            {
                var dim = new DxfRotatedDimension
                {
                    XLine1Point = new GeoPoint3(i, 0.0, 0.0),
                    XLine2Point = new GeoPoint3(i + 10.0, 0.0, 0.0),
                    DimLinePoint = new GeoPoint3(i + 5.0, 5.0, 0.0),
                    DimensionStyleName = "Standard",
                    DimBlock = emptyDimBlock,
                };
                document.Database.ModelSpace.AppendEntity(dim);
            }

            DxfMLeaderStyle stdMls = CadMLeaderStyleEditor.Find(document.Database, "Standard");

            for (int i = 0; i < 400; i++)
            {
                DxfMLeader ml = CadMLeaderStyleEditor.Make(
                    stdMls,
                    1.0,
                    new GeoPoint3(i, 20.0, 0.0),
                    new GeoPoint3(i + 10.0, 30.0, 0.0),
                    "ML"
                );
                document.Database.ModelSpace.AppendEntity(ml);
                ml.SetFromStyle();
            }

            var countTimes = new List<double>();
            var isUsedTimes = new List<double>();

            for (int run = 0; run < 7; run++)
            {
                probeText.TextString = "C" + run;
                var sw = Stopwatch.StartNew();
                int usedByCount = 0;

                foreach (string name in allNames)
                {
                    if (CadTextStyleEditor.CountUses(document.Database, name) > 0)
                    {
                        usedByCount++;
                    }
                }

                sw.Stop();
                Assert.Equal(13, usedByCount);

                if (run >= 2)
                {
                    countTimes.Add(sw.Elapsed.TotalMilliseconds);
                }

                probeText.TextString = "U" + run;
                sw.Restart();
                int usedByIsUsed = 0;

                foreach (string name in allNames)
                {
                    if (CadTextStyleEditor.IsUsed(document.Database, name))
                    {
                        usedByIsUsed++;
                    }
                }

                sw.Stop();
                Assert.Equal(13, usedByIsUsed);

                if (run >= 2)
                {
                    isUsedTimes.Add(sw.Elapsed.TotalMilliseconds);
                }
            }

            countTimes.Sort();
            isUsedTimes.Sort();
            double countMedian = countTimes[countTimes.Count / 2];
            double isUsedMedian = isUsedTimes[isUsedTimes.Count / 2];

            Assert.True(
                isUsedMedian <= countMedian * 2.5 + 15.0,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "IsUsed across {0} styles took {1:F1} ms cold vs CountUses {2:F1} ms (limit {3:F1} ms).",
                    allNames.Count,
                    isUsedMedian,
                    countMedian,
                    countMedian * 2.5 + 15.0
                )
            );
        }
    }
}
