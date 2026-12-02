using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Entities found in the app (<see cref="CadRemoteDocument.Find"/>): counted, grouped and read a page at a time with their
    /// objects and boxes, the page of the boxes of a space (<see cref="CadRemoteDocument.GetBounds(string, int, int)"/>), and the
    /// refusals of a request that cannot be answered. The rules are <see cref="CadEntityQuery"/>'s, which the file backend runs too.
    /// </summary>
    public class RemoteFindTests
    {
        private static (Harness harness, CadDocument document, CadRemoteDocument remote) Serve()
        {
            CadDocument document = CadDocument.From(BigDrawing.Make(BigDrawingSpec.Small), "find.dxf");
            var harness = new Harness();
            var host = new TestHost();
            host.Add(document);
            harness.Serve(host);
            return (harness, document, harness.Connect().Documents.Single());
        }

        private static string[] ModelHandles(CadDocument document) =>
            document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        [Fact]
        public void TheAppAnnouncesFind()
        {
            Assert.Contains("find", RemoteFeatures.All);
        }

        [Fact]
        public void Find_CountsTheRowsAndGroupsThemInOrderOfKey_WithNoRowsInTheAnswer()
        {
            var (harness, document, remote) = Serve();

            using (harness)
            {
                CadRemoteFindResult found = remote.Find(new CadRemoteFindRequest { GroupBy = "kind" });

                Assert.Equal(ModelHandles(document).Length, found.Total);
                Assert.Equal("Model", found.Layout);
                Assert.Empty(found.Rows);
                Assert.Equal(found.Total, found.Groups.Sum(g => g.Count));
                Assert.Equal(
                    found.Groups.Select(g => g.Key).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray(),
                    found.Groups.Select(g => g.Key).ToArray()
                );
                Assert.Equal(20, found.Groups.Single(g => g.Key == "INSERT").Count);
            }
        }

        [Fact]
        public void Find_PagesInTheOrderTheLayoutDraws_AndThePagesAddUp()
        {
            var (harness, document, remote) = Serve();

            using (harness)
            {
                string[] all = ModelHandles(document);
                var seen = new List<string>();

                for (int skip = 0; skip < all.Length; skip += 70)
                {
                    CadRemoteFindResult page = remote.Find(new CadRemoteFindRequest { Skip = skip, Take = 70 });

                    Assert.Equal(all.Length, page.Total);
                    seen.AddRange(page.Rows.Select(r => r.Handle));
                }

                Assert.Equal(all, seen);
            }
        }

        [Fact]
        public void Find_FiltersByKindAndLayer_AndGivesObjectsAndBoxesOfThePage()
        {
            var (harness, document, remote) = Serve();

            using (harness)
            {
                CadRemoteFindResult found = remote.Find(
                    new CadRemoteFindRequest
                    {
                        Kinds = new[] { "line", "INSERT" },
                        Layers = new[] { "l001", "L002" },
                        Take = 6,
                        WithObjects = true,
                        WithBoxes = true,
                    }
                );
                string[] expected = document
                    .ModelSpace.Block.Where(e =>
                        !e.IsErased
                        && (e.DxfName == "LINE" || e.DxfName == "INSERT")
                        && (e.Layer == "L001" || e.Layer == "L002")
                    )
                    .Select(e => e.Handle)
                    .ToArray();
                CadBoundsTable boxes = CadSpatial.Bounds(document, found.Rows.Select(r => r.Handle).ToArray());

                Assert.Equal(expected.Length, found.Total);
                Assert.Equal(expected.Take(6), found.Rows.Select(r => r.Handle));
                Assert.All(found.Rows, r => Assert.Equal(r.Handle, remote.HandleOf(r.Object)));
                Assert.Equal(boxes.Handles, found.Rows.Select(r => r.Handle).ToArray());

                for (int i = 0; i < boxes.Count; i++)
                {
                    Assert.Equal(
                        new[]
                        {
                            boxes.Boxes[4 * i],
                            boxes.Boxes[4 * i + 1],
                            boxes.Boxes[4 * i + 2],
                            boxes.Boxes[4 * i + 3],
                        },
                        found.Rows[i].Box
                    );
                }

                // An INSERT comes with a block of its name that holds no more than its attribute definitions.
                CadRemoteFindResult inserts = remote.Find(
                    new CadRemoteFindRequest
                    {
                        Kinds = new[] { "INSERT" },
                        Take = 3,
                        WithObjects = true,
                    }
                );
                DxfBlockReference insert = inserts.Rows.Select(r => r.Object).OfType<DxfBlockReference>().First();

                Assert.Equal(3, inserts.Rows.Count);
                Assert.All(insert.BlockTableRecord, e => Assert.IsType<DxfAttributeDefinition>(e));
            }
        }

        [Fact]
        public void Find_GivesTheExtentsOfTheLayoutWhateverTheFilters()
        {
            var (harness, document, remote) = Serve();

            using (harness)
            {
                CadBoundsTable all = CadSpatial.Bounds(document, document.ModelSpace);
                DisplayBox union = all.BoxOf(0);

                for (int i = 1; i < all.Count; i++)
                {
                    union = union.Union(all.BoxOf(i));
                }

                CadRemoteFindResult found = remote.Find(
                    new CadRemoteFindRequest { Kinds = new[] { "CIRCLE" }, WithExtents = true }
                );

                Assert.Equal(new[] { union.MinX, union.MinY, union.MaxX, union.MaxY }, found.Extents);
            }
        }

        [Fact]
        public void Find_AddsUpTheLengthsOfTheGroups_AndCountsWhatHasNoLengthAsSkipped()
        {
            var (harness, document, remote) = Serve();

            using (harness)
            {
                CadRemoteFindResult found = remote.Find(
                    new CadRemoteFindRequest { GroupBy = "kind", Measure = "length" }
                );
                double lines = document.ModelSpace.Block.OfType<DxfLine>().Where(e => !e.IsErased).Sum(l => l.Length);
                CadRemoteFindGroup line = found.Groups.Single(g => g.Key == "LINE");
                CadRemoteFindGroup text = found.Groups.Single(g => g.Key == "TEXT");

                Assert.Equal(lines, line.Sum, 6);
                Assert.Equal(0, line.Skipped);
                Assert.Equal(0, text.Count);
                Assert.True(text.Skipped > 0);
            }
        }

        [Fact]
        public void Find_OfTextsGivesARowForEachAttribute_WithItsNumberAmongTheEntitysRows()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "TITLE" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "A", "TAGA", "a", null) { Height = 2 }
            );
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, 5, 0), "B", "TAGB", "b", null) { Height = 2 }
            );
            var insert = new DxfBlockReference(new GeoPoint3(100, 100, 0), block);
            db.ModelSpace.AppendEntity(insert);

            foreach (DxfAttributeDefinition definition in block.OfType<DxfAttributeDefinition>())
            {
                var attribute = new DxfAttributeReference();
                attribute.SetAttributeFromBlock(definition, insert.BlockTransform);
                attribute.TextString = "value " + definition.Tag;
                insert.AttributeCollection.AppendAttribute(attribute);
            }

            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "PLATE",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 5,
                }
            );
            CadDocument document = CadDocument.From(db, "texts.dxf");
            var harness = new Harness();
            var host = new TestHost();
            host.Add(document);
            harness.Serve(host);

            using (harness)
            {
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                CadRemoteFindResult found = remote.Find(
                    new CadRemoteFindRequest
                    {
                        Rows = "texts",
                        Take = 10,
                        WithObjects = true,
                    }
                );

                // The insert's attributes have the values the block's definitions gave; the text is one row.
                Assert.Equal(found.Rows.Count, found.Total);
                Assert.Equal(
                    new[] { 0, 1 },
                    found.Rows.Where(r => r.Handle == insert.Handle).Select(r => r.RowIndex).ToArray()
                );
                Assert.Equal(1, found.Rows.Count(r => r.Handle != insert.Handle));

                CadRemoteFindResult only = remote.Find(
                    new CadRemoteFindRequest
                    {
                        Rows = "texts",
                        Contains = "plate",
                        Take = 10,
                    }
                );

                Assert.Equal(1, only.Total);
            }
        }

        [Fact]
        public void Find_OfDimensionsKeepsTheTypesAndStylesAsked()
        {
            var (harness, document, remote) = Serve();

            using (harness)
            {
                int all = document.ModelSpace.Block.OfType<DxfDimension>().Count(d => !d.IsErased);
                int rotated = document.ModelSpace.Block.OfType<DxfRotatedDimension>().Count(d => !d.IsErased);

                Assert.Equal(all, remote.Find(new CadRemoteFindRequest { Rows = "dimensions" }).Total);
                Assert.Equal(
                    rotated,
                    remote.Find(new CadRemoteFindRequest { Rows = "dimensions", Types = new[] { "rotated" } }).Total
                );
                Assert.Equal(
                    0,
                    remote
                        .Find(new CadRemoteFindRequest { Rows = "dimensions", Styles = new[] { "No such style" } })
                        .Total
                );
            }
        }

        [Fact]
        public void Find_RefusesARequestItCannotAnswer_InWords()
        {
            var (harness, _, remote) = Serve();

            using (harness)
            {
                Assert.Contains(
                    "take is from 0 to 500",
                    Assert
                        .Throws<CadRemoteException>(() => remote.Find(new CadRemoteFindRequest { Take = 501 }))
                        .Message
                );
                Assert.Contains(
                    "no layout named Nowhere",
                    Assert
                        .Throws<CadRemoteException>(() => remote.Find(new CadRemoteFindRequest { Layout = "Nowhere" }))
                        .Message
                );
                Assert.Contains(
                    "groupBy is kind, layer, block, color",
                    Assert
                        .Throws<CadRemoteException>(() => remote.Find(new CadRemoteFindRequest { GroupBy = "size" }))
                        .Message
                );
                Assert.Contains(
                    "box is [minX, minY, maxX, maxY], four numbers",
                    Assert
                        .Throws<CadRemoteException>(() =>
                            remote.Find(new CadRemoteFindRequest { Box = new[] { 1.0, 2.0 } })
                        )
                        .Message
                );
                Assert.Throws<ArgumentNullException>(() => remote.Find(null));
            }
        }

        [Fact]
        public void TheBoundsOfAPage_AreTheRowsOfTheWholeTableFromTheSkip_WithTheTotal()
        {
            var (harness, _, remote) = Serve();

            using (harness)
            {
                CadRemoteBounds whole = remote.GetBounds(null);
                CadRemoteBounds page = remote.GetBounds(null, 30, 12);
                CadRemoteBounds past = remote.GetBounds(null, whole.Count + 5, 12);

                Assert.Equal(whole.Count, page.Total);
                Assert.Equal(whole.Handles.Skip(30).Take(12), page.Handles);
                Assert.Equal(whole.Boxes.Skip(120).Take(48), page.Boxes);
                Assert.Empty(past.Handles);
                Assert.Equal(whole.Count, past.Total);
                Assert.Equal(whole.Count, whole.Total);
                Assert.Throws<ArgumentOutOfRangeException>(() => remote.GetBounds(null, -1, 5));
                Assert.Throws<ArgumentOutOfRangeException>(() => remote.GetBounds(null, 0, 501));
            }
        }
    }
}
