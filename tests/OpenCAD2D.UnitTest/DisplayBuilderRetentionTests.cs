using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.TestDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <see cref="DisplayBuilder"/> must release its per-build caches (<c>_orders</c>, <c>_sampled</c>, <c>_lastBlock</c>,
    /// <c>_lastContent</c>, <c>_patterns</c>) after <see cref="DisplayBuilder.Build"/>, <see cref="DisplayBuilder.Patch"/>,
    /// <see cref="DisplayBuilder.BuildLoose(System.Collections.Generic.IEnumerable{DxfEntity}, Affine2)"/>, and
    /// <see cref="DisplayBuilder.BuildTable"/> so block contents are neither retained in memory nor read stale after a block edit.
    /// </summary>
    public class DisplayBuilderRetentionTests
    {
        private static readonly BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

        private static DisplayBuilder BuilderOf(CadDocument document) =>
            (DisplayBuilder)typeof(CadDocument).GetField("_builder", PrivateInstance).GetValue(document);

        private static int CountOf(DisplayBuilder builder, string fieldName) =>
            ((ICollection)typeof(DisplayBuilder).GetField(fieldName, PrivateInstance).GetValue(builder)).Count;

        private static object FieldOf(DisplayBuilder builder, string fieldName) =>
            typeof(DisplayBuilder).GetField(fieldName, PrivateInstance).GetValue(builder);

        private static void AssertTransientCachesEmpty(DisplayBuilder builder)
        {
            Assert.Equal(0, CountOf(builder, "_orders"));
            Assert.Equal(0, CountOf(builder, "_sampled"));
            Assert.Equal(0, CountOf(builder, "_patterns"));
            Assert.Null(FieldOf(builder, "_lastBlock"));
            Assert.Null(FieldOf(builder, "_lastContent"));
        }

        private static DxfDatabase DrawingWithNonUniformBlockInsert()
        {
            string blocks =
                Block("B1", Line(0, 0, 10, 0), Circle(5, 5, 3)) + Block("B2", Line(0, 0, 20, 0), Arc(5, 5, 3, 0, 180));

            // Non-uniform X/Y scale (2, 1) causes the block's circle and arc to be sampled into _sampled.
            string insert1 = Entity(
                "INSERT",
                "0",
                256,
                "A1",
                "2",
                "B1",
                "10",
                0.0,
                "20",
                0.0,
                "30",
                0.0,
                "41",
                2.0,
                "42",
                1.0,
                "43",
                1.0
            );
            string insert2 = Entity(
                "INSERT",
                "0",
                256,
                "A2",
                "2",
                "B2",
                "10",
                50.0,
                "20",
                0.0,
                "30",
                0.0,
                "41",
                2.0,
                "42",
                1.0,
                "43",
                1.0
            );
            return Drawing(string.Empty, blocks, insert1, insert2);
        }

        [Fact]
        public void GetDisplay_ReleasesBlockOrdersSampledShapesAndLastBlockCaches()
        {
            CadDocument document = CadDocument.From(DrawingWithNonUniformBlockInsert(), "retain-build.dxf");

            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            Assert.True(list.Count >= 4);
            AssertTransientCachesEmpty(BuilderOf(document));
        }

        [Fact]
        public void BuildLooseAndBuildTable_ReleaseBlockOrdersSampledShapesAndLastBlockCaches()
        {
            CadDocument document = CadDocument.From(DrawingWithNonUniformBlockInsert(), "retain-loose.dxf");
            var builder = new DisplayBuilder(document.Database, document);
            var insert = new DxfBlockReference(GeoPoint3.Origin, document.Database.BlockTable["B1"])
            {
                ScaleFactors = new GeoVector3(2.0, 1.0, 1.0),
            };

            var looseItems = builder.BuildLoose(new DxfEntity[] { insert });
            Assert.True(looseItems.Count >= 2);
            AssertTransientCachesEmpty(builder);

            var table = new DxfTable(GeoPoint3.Origin, 1, 1, 10.0, 20.0);
            var tableItems = builder.BuildTable(table, new DxfEntity[] { insert });
            Assert.True(tableItems.Count >= 2);
            AssertTransientCachesEmpty(builder);
        }

        [Fact]
        public void BuildLooseOfInsertAfterBlockEdit_ReadsUpdatedBlockContent_BeforeNextGetDisplay()
        {
            DxfDatabase database = Drawing(
                string.Empty,
                Block("BOX", Line(0, 0, 10, 0)),
                Insert("BOX", 0, 0, handle: "A1")
            );
            CadDocument document = CadDocument.From(database, "stale-after-display.dxf");

            // Populate the document builder via GetDisplay, then edit the block without calling GetDisplay again.
            DisplayList2 before = document.GetDisplay(document.ModelSpace);
            Assert.Equal(1, before.Count);
            DxfBlockTableRecord box = document.Database.BlockTable["BOX"];
            var initial = document.BuildLoose(new DxfBlockReference(GeoPoint3.Origin, box));
            Assert.Single(initial);
            Assert.Equal(10.0, initial[0].Bounds.MaxX, 6);

            document.ApplyEdit("ADDLINE", new[] { new CadEditRecord(CadEditRecordKind.Added, null, "BOX") }, s =>
            {
                s.Database.BlockTable["BOX"]
                    .AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)) { Layer = "0" });
            });

            var updated = document.BuildLoose(new DxfBlockReference(GeoPoint3.Origin, box));
            Assert.Equal(2, updated.Count);
            Assert.Equal(50.0, updated.Max(i => i.Bounds.MaxX), 6);
        }

        [Fact]
        public void BuildLooseOfInsertTwiceWithBlockEditBetween_ReadsUpdatedBlockContent()
        {
            DxfDatabase database = Drawing(string.Empty, Block("BOX", Line(0, 0, 10, 0)));
            CadDocument document = CadDocument.From(database, "stale-after-loose.dxf");
            DxfBlockTableRecord box = document.Database.BlockTable["BOX"];

            var first = document.BuildLoose(new DxfBlockReference(GeoPoint3.Origin, box));
            Assert.Single(first);
            Assert.Equal(10.0, first[0].Bounds.MaxX, 6);

            document.ApplyEdit("ADDLINE", new[] { new CadEditRecord(CadEditRecordKind.Added, null, "BOX") }, s =>
            {
                s.Database.BlockTable["BOX"]
                    .AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(75, 0, 0)) { Layer = "0" });
            });

            var second = document.BuildLoose(new DxfBlockReference(GeoPoint3.Origin, box));
            Assert.Equal(2, second.Count);
            Assert.Equal(75.0, second.Max(i => i.Bounds.MaxX), 6);
        }

        [Fact]
        public void BuildOfManyBlocks_ReleasesBlockContentCacheAndKeepsNoEntries()
        {
            const int blockCount = 1000;
            string blocks = string.Concat(
                Enumerable
                    .Range(0, blockCount)
                    .Select(i =>
                        Block("B" + i.ToString(CultureInfo.InvariantCulture), Line(0, 0, 5, 0), Line(0, 1, 5, 1))
                    )
            );
            string[] inserts = Enumerable
                .Range(0, blockCount)
                .Select(i =>
                    Insert(
                        "B" + i.ToString(CultureInfo.InvariantCulture),
                        i * 10.0,
                        0.0,
                        handle: (0x100 + i).ToString("X", CultureInfo.InvariantCulture)
                    )
                )
                .ToArray();
            CadDocument document = CadDocument.From(Drawing(string.Empty, blocks, inserts), "many-blocks.dxf");

            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            Assert.Equal(blockCount * 2, list.Count);
            AssertTransientCachesEmpty(BuilderOf(document));
        }
    }
}
