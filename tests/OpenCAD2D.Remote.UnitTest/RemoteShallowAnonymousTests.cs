using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// What a shallow read leaves out when an INSERT places an anonymous block (an associative array, a dynamic block's *U): the
    /// named blocks that block inserts come with their attribute definitions only, so the answer does not grow with them; a dynamic
    /// INSERT stays dynamic when it is written back; and an INSERT read shallow is not written into a drawing that lacks its block.
    /// </summary>
    public class RemoteShallowAnonymousTests
    {
        private static DxfBlockTableRecord Block(DxfDatabase db, string name, int lines)
        {
            var block = new DxfBlockTableRecord { Name = name };
            db.BlockTable.Add(block);

            for (int i = 0; i < lines; i++)
            {
                block.AppendEntity(
                    new DxfLine(new GeoPoint3(i % 100, i / 100, 0), new GeoPoint3(i % 100 + 0.5, i / 100 + 0.5, 0))
                );
            }

            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(0, -5, 0), "NONE", "TAG1", "Tag one", null) { Height = 2.5 }
            );
            return block;
        }

        /// <summary>
        /// OC_PANEL, a dynamic block: a rectangle 100 by 50 whose Width (100, 150 or 200) stretches the right edge, and an INSERT of
        /// a block of <paramref name="lines"/> lines at (0, 100); an INSERT of it at (1 000, 500) given Width 150, which places a
        /// *U block, and one at (2 000, 500) left as it is.
        /// </summary>
        private static CadDocument Panel(int lines, out string dynamicInsert, out string plainInsert, int ownLines = 0)
        {
            var db = new DxfDatabase("AC1032");
            DxfBlockTableRecord big = Block(db, "BIGONE", lines);
            var panel = new DxfBlockTableRecord { Name = "OC_PANEL", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(panel);
            DxfLine[] edges =
            {
                new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0)),
            };

            foreach (DxfLine edge in edges)
            {
                panel.AppendEntity(edge);
            }

            panel.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 100, 0), big));
            for (int i = 0; i < ownLines; i++)
            {
                panel.AppendEntity(new DxfLine(new GeoPoint3(i, 200, 0), new GeoPoint3(i, 201, 0)));
            }
            DxfBlockLinearParameter width = panel.AddLinearParameter(
                "Width",
                "Overall width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                DxfBlockParameterValueSet.List(new[] { 100.0, 150, 200 })
            );
            panel.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 60), edges.Take(3));
            var dynamic = new DxfBlockReference(new GeoPoint3(1000, 500, 0), panel);
            db.ModelSpace.AppendEntity(dynamic);
            var plain = new DxfBlockReference(new GeoPoint3(2000, 500, 0), panel);
            db.ModelSpace.AppendEntity(plain);
            dynamicInsert = dynamic.Handle;
            plainInsert = plain.Handle;
            CadDocument document = CadDocument.From(db, "panel.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { dynamicInsert }, "Width", "150").Succeeded);
            return document;
        }

        private static (Harness harness, CadApplication app, TestHost host) Serve(params CadDocument[] documents)
        {
            var harness = new Harness();
            var host = new TestHost();

            foreach (CadDocument document in documents)
            {
                host.Add(document);
            }

            harness.Serve(host);
            return (harness, harness.Connect(), host);
        }

        private static int Bytes(CadApplication app, CadRemoteDocument remote, string op, string handle) =>
            RemoteJson
                .Write(
                    app.Connection.Request(
                        new JsonObject()
                            .Set("op", op)
                            .Set("doc", (long)remote.Id)
                            .Set("handles", new JsonArray(new object[] { handle }))
                    )
                )
                .Length;

        private static double Width(DxfBlockReference insert) =>
            (double)insert.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value;

        private static DxfBlockReference TheArrayOf(string block, int lines, out CadDocument document)
        {
            var db = new DxfDatabase("AC1027");
            var source = new DxfBlockReference(new GeoPoint3(10, 10, 0), Block(db, block, lines));
            db.ModelSpace.AppendEntity(source);
            document = CadDocument.From(db, "array.dxf");
            CadCommandSession session = new CadCommandSession(document)
            {
                PickAperture = 1.0,
                Tolerance = Tolerance.Default,
            };
            session.Feed("ARRAYRECT");
            session.FeedSelection(new[] { source.Handle });
            session.Enter();

            foreach (string word in new[] { "AS", "Y", "COU", "3", "4", "S", "200", "300", "X" })
            {
                session.Feed(word);
            }

            return document.Database.ModelSpace.OfType<DxfBlockReference>().Single(e => !e.IsErased);
        }

        [Fact]
        public void TheAnswerForAnAssociativeArray_DoesNotGrowWithTheBlockItArrays()
        {
            DxfBlockReference small = TheArrayOf("SMALLONE", 20, out CadDocument smallDocument);
            DxfBlockReference large = TheArrayOf("LARGEONE", 2000, out CadDocument largeDocument);
            Assert.StartsWith("*U", small.Name, StringComparison.Ordinal);
            Assert.StartsWith("*U", large.Name, StringComparison.Ordinal);
            var (smallHarness, smallApp, _) = Serve(smallDocument);
            var (largeHarness, largeApp, _) = Serve(largeDocument);

            using (smallHarness)
            using (largeHarness)
            {
                int forSmall = Bytes(smallApp, smallApp.Documents.Single(), RemoteOps.ObjectsShallow, small.Handle);
                int forLarge = Bytes(largeApp, largeApp.Documents.Single(), RemoteOps.ObjectsShallow, large.Handle);
                DxfBlockReference read = (DxfBlockReference)
                    largeApp.Documents.Single().GetObjectsByHandle(new[] { large.Handle }).Single();

                Assert.True(
                    Math.Abs(forSmall - forLarge) < forSmall / 100.0,
                    "The answers are " + forSmall + " and " + forLarge + " bytes."
                );
                Assert.Equal(12, read.BlockTableRecord.OfType<DxfBlockReference>().Count());
                Assert.All(read.BlockTableRecord.OfType<DxfBlockReference>(), item =>
                {
                    // Each item places the anonymous block of the source, which holds the INSERT of the named block.
                    Assert.StartsWith("*U", item.Name, StringComparison.Ordinal);
                    DxfBlockReference source = Assert.Single(item.BlockTableRecord.OfType<DxfBlockReference>());
                    Assert.Equal("LARGEONE", source.Name);
                    Assert.Equal(0, source.BlockTableRecord.Count(e => !e.IsErased && !(e is DxfAttributeDefinition)));
                });
            }
        }

        [Fact]
        public void TheAnswerForADynamicInsert_DoesNotGrowWithTheBlocksItsBlockInserts()
        {
            CadDocument smallDocument = Panel(20, out string smallDynamic, out _);
            CadDocument largeDocument = Panel(2000, out string largeDynamic, out _);
            var (smallHarness, smallApp, _) = Serve(smallDocument);
            var (largeHarness, largeApp, _) = Serve(largeDocument);

            using (smallHarness)
            using (largeHarness)
            {
                int forSmall = Bytes(smallApp, smallApp.Documents.Single(), RemoteOps.ObjectsShallow, smallDynamic);
                int forLarge = Bytes(largeApp, largeApp.Documents.Single(), RemoteOps.ObjectsShallow, largeDynamic);

                Assert.True(
                    Math.Abs(forSmall - forLarge) < forSmall / 100.0,
                    "The answers are " + forSmall + " and " + forLarge + " bytes."
                );
                Assert.True(forLarge < 150000, "A dynamic INSERT answers " + forLarge + " bytes.");
            }
        }

        [Fact]
        public void ADynamicInsertAndAPlainInsertOfItsBlock_ReadTogetherAndChanged_LeaveTheDynamicOneDynamic()
        {
            CadDocument document = Panel(300, out string dynamicHandle, out string plainHandle);
            var (harness, app, _) = Serve(document);

            using (harness)
            {
                CadRemoteDocument remote = app.Documents.Single();
                List<DxfEntity> read = remote.GetObjectsByHandle(new[] { plainHandle, dynamicHandle }).ToList();
                Assert.Equal(2, read.Count);

                foreach (DxfEntity entity in read)
                {
                    entity.Layer = "Marked";
                    remote.Modify(entity);
                }

                remote.CommitChanges();

                DxfBlockReference[] inserts = document
                    .Database.ModelSpace.OfType<DxfBlockReference>()
                    .Where(e => !e.IsErased)
                    .ToArray();
                DxfBlockReference dynamic = Assert.Single(inserts, e =>
                    e.Name.StartsWith("*U", StringComparison.Ordinal)
                );
                Assert.All(inserts, e => Assert.Equal("Marked", e.Layer));
                Assert.Equal(150.0, Width(dynamic), 6);
                Assert.Equal("OC_PANEL", inserts.Single(e => !ReferenceEquals(e, dynamic)).Name);
                Assert.Equal(301, document.Database.BlockTable["BIGONE"].Count(e => !e.IsErased));
                Assert.Equal(5, document.Database.BlockTable["OC_PANEL"].Count(e => !e.IsErased));
            }
        }

        [Fact]
        public void AnInsertReadShallow_IsRefusedByADrawingThatHasNoBlockOfThatName_AndTakenByOneThatHas()
        {
            var first = new DxfDatabase("AC1027");
            var insert = new DxfBlockReference(new GeoPoint3(1, 2, 0), Block(first, "NOTTHERE", 500));
            first.ModelSpace.AppendEntity(insert);
            CadDocument source = CadDocument.From(first, "first.dxf");
            var second = new DxfDatabase("AC1027");
            CadDocument other = CadDocument.From(second, "second.dxf");
            var third = new DxfDatabase("AC1027");
            Block(third, "NOTTHERE", 3);
            CadDocument has = CadDocument.From(third, "third.dxf");
            var (harness, app, _) = Serve(source, other, has);

            using (harness)
            {
                CadRemoteDocument from = app.Documents.First(d => d.Name == "first.dxf");
                CadRemoteDocument without = app.Documents.First(d => d.Name == "second.dxf");
                CadRemoteDocument with = app.Documents.First(d => d.Name == "third.dxf");
                DxfEntity shallow = from.GetObjectsByHandle(new[] { insert.Handle }).Single();

                without.Insert(shallow);
                CadRemoteException refused = Assert.Throws<CadRemoteException>(() => without.CommitChanges());

                Assert.Contains("NOTTHERE", refused.Message);
                Assert.Contains("GetObject", refused.Message);
                Assert.DoesNotContain(other.Database.ModelSpace, e => !e.IsErased);
                Assert.False(other.Database.BlockTable.Has("NOTTHERE"));

                with.Insert(shallow);
                with.CommitChanges();

                Assert.Single(third.ModelSpace, e => !e.IsErased);
                Assert.Equal(4, third.BlockTable["NOTTHERE"].Count(e => !e.IsErased));

                // What GetObject reads brings the whole block, and is taken as it always was.
                without.Insert(from.GetObject(insert.Handle));
                without.CommitChanges();

                Assert.Equal(501, other.Database.BlockTable["NOTTHERE"].Count(e => !e.IsErased));
            }
        }

        [Fact]
        public void ADynamicInsertWhoseBlockHoldsMoreEntitiesThanTheLimit_IsRefusedBeforeTheAnswerIsBuilt()
        {
            CadDocument document = Panel(5, out string dynamicHandle, out _, 100001);
            var (harness, app, _) = Serve(document);

            using (harness)
            {
                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.Documents.Single().GetObjectsByHandle(new[] { dynamicHandle })
                );

                Assert.Contains("100 000", refused.Message);
            }
        }
    }
}
