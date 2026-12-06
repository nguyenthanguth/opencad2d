using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Red-first verification tests for audit12 HIGH findings in ToolPalettes, Owners, Spatial and Standards
    /// (rows 11, 12, 16, 17, 18, 19).
    /// </summary>
    public sealed class Audit12HighTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.001, 1E-5);

        [Fact]
        public void Row11_CancelledToolWithOverrides_DoesNotBakeOverridesIntoUndoSnapshot()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            CadTool tool = CadTool.ForCommand("Wall", "LINE");
            tool.Layer = "Walls";
            tool.Color = "1";

            Assert.True(session.StartTool(tool));
            Run(session, P(0, 0), P(10, 0), Esc);

            Assert.Equal("0", document.Database.Clayer);
            Assert.True(document.Database.Cecolor.IsByLayer);

            // Draw another object, then UNDO: the snapshot of the cancelled tool must keep CLAYER="0" and CECOLOR=ByLayer.
            Run(session, "LINE", P(20, 0), P(30, 0), Enter);
            Assert.True(document.Undo());
            Assert.Equal("0", document.Database.Clayer);
            Assert.True(document.Database.Cecolor.IsByLayer);

            // UNDO and REDO the cancelled tool step itself must also keep CLAYER="0" and CECOLOR=ByLayer.
            Assert.True(document.Undo());
            Assert.True(document.Redo());
            Assert.Equal("0", document.Database.Clayer);
            Assert.True(document.Database.Cecolor.IsByLayer);
        }

        [Fact]
        public void Row12_ToolLayerWithLeadingOrTrailingSpaces_TrimsBeforeLookupAndAdd()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);

            // Case 1: layer does not exist yet (" NewLayer " -> creates "NewLayer" without throwing NRE).
            CadTool fresh = CadTool.ForCommand("Fresh", "LINE");
            fresh.Layer = " NewLayer ";
            Assert.True(session.StartTool(fresh));
            Assert.Equal("NewLayer", document.Database.Clayer);
            Run(session, P(0, 0), P(10, 0), Enter);
            Assert.Equal("0", document.Database.Clayer);

            // Case 2: layer already exists (" Steel " -> uses existing "Steel" instead of refusing).
            CadTool existing = CadTool.ForCommand("Existing", "LINE");
            existing.Layer = " Steel ";
            Assert.True(session.StartTool(existing));
            Assert.Equal("Steel", document.Database.Clayer);
            Run(session, Esc);
            Assert.Equal("0", document.Database.Clayer);
        }

        [Fact]
        public void Row15_SafePluginName_TrimsTrailingDotsAndEscapesWindowsReservedDeviceNames()
        {
            Assert.Equal("Acme_Inc", OpenCAD2D.Plugins.CadPluginManager.Safe("Acme Inc."));
            Assert.Equal("plugin", OpenCAD2D.Plugins.CadPluginManager.Safe("..."));
            Assert.Equal("_CON", OpenCAD2D.Plugins.CadPluginManager.Safe("CON"));
            Assert.Equal("_NUL", OpenCAD2D.Plugins.CadPluginManager.Safe("NUL"));
            Assert.Equal("_com1", OpenCAD2D.Plugins.CadPluginManager.Safe("com1"));
            Assert.Equal("_LPT9.extra", OpenCAD2D.Plugins.CadPluginManager.Safe("LPT9.extra"));
            Assert.Equal("NormalName", OpenCAD2D.Plugins.CadPluginManager.Safe("NormalName"));
        }

        [Fact]
        public void Row16_OwnerTagTryRead_ReturnsFalseWhenEscapedTextExceeds255Characters()
        {
            CadDocument document = Blank();
            var line = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            line.XData = new[]
            {
                new DxfTypedValue(1001, CadOwnerTag.ApplicationName),
                new DxfTypedValue(1000, new string('\\', 86)),
                new DxfTypedValue(1000, "obj1"),
            };

            bool read = CadOwnerTag.TryRead(line, out CadOwnerTag tag);

            Assert.False(read);
            Assert.Null(tag);
        }

        [Fact]
        public void Row17_SpatialOverlaps_DoesNotInvertNonWordBlockTextIntoWordsColumn()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            var block = new DxfBlockTableRecord { Name = "LABELED", Origin = GeoPoint3.Origin };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfDBText
                {
                    TextString = "BLK",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 5.0,
                }
            );
            block.AppendEntity(new DxfLine(new GeoPoint3(-2, 2.5, 0), new GeoPoint3(20, 2.5, 0)));

            // Entity 0 is INSERT (added first), Entity 1 is TEXT (added second).
            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);
            var text = new DxfDBText
            {
                TextString = "WORD",
                Position = new GeoPoint3(0, 0, 0),
                Height = 5.0,
            };
            db.ModelSpace.AppendEntity(text);

            CadOverlapTable table = CadSpatial.Overlaps(
                document,
                document.ModelSpace,
                new CadOverlapOptions { Words = new[] { "TEXT" }, Over = new[] { "INSERT" } },
                Tol
            );

            Assert.Equal(1, table.Count);
            Assert.Equal(text.Handle, table.Words[0]);
            Assert.Equal(insert.Handle, table.Others[0]);
        }

        [Fact]
        public void Row18_StandardGapsOfZero_ReportsStrictOverlapAndPassesCleanEdgeTouch()
        {
            CadStandard standard = CadStandard.Parse(
                "{\"schema\":\"opencad2d.standard\",\"version\":1,\"gaps\":{\"wordLine\":0,\"wordWord\":0}}"
            );
            CadDocument document = Blank();
            var t1 = new DxfDBText
            {
                TextString = "HELLO",
                Position = new GeoPoint3(10, 10, 0),
                Height = 5.0,
            };
            var t2 = new DxfDBText
            {
                TextString = "WORLD",
                Position = new GeoPoint3(11, 11, 0),
                Height = 5.0,
            };
            var through = new DxfLine(new GeoPoint3(5, 12.5, 0), new GeoPoint3(40, 12.5, 0));
            document.Database.ModelSpace.AppendEntity(t1);
            document.Database.ModelSpace.AppendEntity(t2);
            document.Database.ModelSpace.AppendEntity(through);

            CadStandardResult result = CadStandards.Check(document, standard, 1.0, Tol);

            Assert.Contains(result.Violations, v => v.Rule == "gap-word-line" && v.Other == through.Handle);
            Assert.Contains(result.Violations, v => v.Rule == "gap-word-word");
            Assert.True(result.ScoreOf("gap-word-line") < 1.0);
            Assert.True(result.ScoreOf("gap-word-word") < 1.0);
        }

        [Theory]
        [InlineData("\"byLayer\":true")]
        [InlineData("\"textHeights\":[2.5]")]
        [InlineData("\"dimensionChains\":true")]
        [InlineData("\"layers\":[]")]
        [InlineData("\"layers\":{\"allowed\":{}}")]
        [InlineData("\"layers\":{\"allowOthers\":\"no\"}")]
        [InlineData("\"layers\":{\"allowed\":[{\"name\":\"A\",\"linetype\":\"\"}]}")]
        [InlineData("\"textStyles\":{}")]
        [InlineData("\"textStyles\":[{\"name\":\"NOTE\",\"font\":\"\"}]")]
        [InlineData("\"dimStyles\":{}")]
        [InlineData("\"dimStyles\":[{\"name\":\"ISO\",\"font\":\"\"}]")]
        [InlineData("\"gaps\":1.0")]
        [InlineData("\"weights\":[]")]
        [InlineData("\"dimensionChains\":{\"reach\":0}")]
        [InlineData("\"textHeights\":{\"paper\":[1e309]}")]
        [InlineData("\"name\":123")]
        public void Row19_CadStandardParse_RefusesWrongTypedSectionsEmptyStringsZeroReachAndInfinity(string members)
        {
            string json = "{\"schema\":\"opencad2d.standard\",\"version\":1," + members + "}";
            Assert.Throws<ArgumentException>(() => CadStandard.Parse(json));
        }
    }
}
