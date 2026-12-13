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
    /// A dynamic block read from an app (<see cref="CadRemoteDocument.GetBlock"/> gives it whole in <see cref="CadRemoteBlockPage.Dynamic"/>)
    /// and written into one as a record (<see cref="CadRemoteDocument.AddRecords"/>): its parameters and actions, and the block
    /// references of it, stay as the block they were made as.
    /// </summary>
    public class RemoteDynamicBlockTests
    {
        /// <summary>DOOR, a frame 900 by 50 whose Width takes 600 to 1 200 in steps of 100 and stretches the right edge, the bottom and the top, with an INSERT of it at the origin.</summary>
        private static DxfDatabase Door(out string insert)
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            DxfLine[] lines =
            {
                new DxfLine(new GeoPoint3(900, 0, 0), new GeoPoint3(900, 50, 0)),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(900, 50, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0)),
            };

            foreach (DxfLine line in lines)
            {
                block.AppendEntity(line);
            }

            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "Door width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(900, 0, 0),
                -60,
                DxfBlockParameterValueSet.Increments(600, 1200, 100)
            );
            block.AddStretchAction(width, new GeoPoint2(850, -10), new GeoPoint2(950, 60), lines.Take(3));
            var placed = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(placed);
            insert = placed.Handle;
            return database;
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

        private static double Width(DxfBlockReference insert) =>
            (double)insert.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value;

        [Fact]
        public void ADynamicBlockIsReadWhole_WithItsParametersAndItsActions_WhateverThePage()
        {
            CadDocument document = CadDocument.From(Door(out _), "door.dxf");
            var (harness, app, _) = Serve(document);

            using (harness)
            {
                CadRemoteDocument remote = app.Documents.Single();

                foreach (int take in new[] { 500, 1, 2 })
                {
                    CadRemoteBlockPage page = remote.GetBlock("door", 0, take);

                    Assert.Equal(Math.Min(take, 4), page.Block.Count(e => !e.IsErased));
                    Assert.NotNull(page.Dynamic);
                    Assert.Equal("DOOR", page.Dynamic.Name);
                    Assert.Equal(4, page.Dynamic.Count(e => !e.IsErased));
                    CadDynamicBlockInfo info = CadDynamicBlocks.Describe(page.Dynamic);
                    Assert.Equal("Linear parameter", Assert.Single(info.Parameters).Kind);
                    Assert.Equal("Stretch action", Assert.Single(info.Actions).Kind);
                    Assert.Equal(3, info.Actions[0].Entities);
                }

                CadRemoteBlockPage later = remote.GetBlock("DOOR", 3, 500);
                Assert.Equal(1, later.Block.Count(e => !e.IsErased));
                Assert.NotNull(later.Dynamic);
            }
        }

        [Fact]
        public void ADefinitionAloneAndAPlainBlock_HaveNoDynamicBlock()
        {
            DxfDatabase database = Door(out _);
            var plain = new DxfBlockTableRecord { Name = "PLAIN", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(plain);
            plain.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            var (harness, app, _) = Serve(CadDocument.From(database, "door.dxf"));

            using (harness)
            {
                CadRemoteDocument remote = app.Documents.Single();

                Assert.Null(remote.GetBlock("DOOR", 0, 0).Dynamic);
                Assert.Null(remote.GetBlock("PLAIN", 0, 500).Dynamic);
                Assert.Single(remote.GetBlock("PLAIN", 0, 500).Block, e => !e.IsErased);
            }
        }

        [Fact]
        public void ADynamicBlockGivenAsARecord_IsDynamicInTheApp_AndItsInsertsTakeAWidth()
        {
            DxfDatabase records = Door(out string recordInsert);
            records.ModelSpace.First(e => e.Handle == recordInsert).Erase();
            CadDocument target = CadDocument.From(new DxfDatabase("AC1032"), "target.dxf");
            var (harness, app, _) = Serve(target);

            using (harness)
            {
                CadRemoteDocument remote = app.Documents.Single();
                remote.AddRecords(records);
                remote.Insert(
                    new DxfBlockReference(new GeoPoint3(2000, 0, 0), records.BlockTable["DOOR"]) { Layer = "0" }
                );
                IReadOnlyList<string> handles = remote.CommitChanges();

                CadDynamicBlockInfo info = CadDynamicBlocks.Describe(target, "DOOR");
                Assert.NotNull(info);
                Assert.Equal("Linear parameter", Assert.Single(info.Parameters).Kind);
                Assert.True(
                    CadDynamicBlocks.SetProperty(target, new[] { handles.Single() }, "Width", "1130").Succeeded
                );
                Assert.Equal(
                    1100.0,
                    Width(target.Database.ModelSpace.OfType<DxfBlockReference>().Single(e => !e.IsErased)),
                    6
                );
                Assert.Equal(4, target.Database.BlockTable["DOOR"].Count(e => !e.IsErased));
            }
        }

        [Fact]
        public void ADynamicBlockReadFromOneAppAndWrittenIntoAnother_KeepsItsParametersAndItsValues()
        {
            CadDocument source = CadDocument.From(Door(out string insert), "source.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(source, new[] { insert }, "Width", "800").Succeeded);
            CadDocument target = CadDocument.From(new DxfDatabase("AC1032"), "target.dxf");
            var (harness, app, _) = Serve(source, target);

            using (harness)
            {
                CadRemoteDocument from = app.Documents.First(d => d.Name == "source.dxf");
                CadRemoteDocument to = app.Documents.First(d => d.Name == "target.dxf");
                DxfEntity read = from.GetObjectsByHandle(new[] { insert }).Single();

                to.Insert(read);
                to.CommitChanges();

                DxfBlockReference copy = target
                    .Database.ModelSpace.OfType<DxfBlockReference>()
                    .Single(e => !e.IsErased);
                Assert.Equal(800.0, Width(copy), 6);
                Assert.NotNull(CadDynamicBlocks.Describe(target, "DOOR"));
                Assert.True(CadDynamicBlocks.SetProperty(target, new[] { copy.Handle }, "Width", "1130").Succeeded);
                Assert.Equal(
                    1100.0,
                    Width(target.Database.ModelSpace.OfType<DxfBlockReference>().Single(e => !e.IsErased)),
                    6
                );
            }
        }
    }
}
