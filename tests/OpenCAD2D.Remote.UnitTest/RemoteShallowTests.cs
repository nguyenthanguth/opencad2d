using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// Objects read by handle with their blocks left out (<see cref="CadRemoteDocument.GetObjectsByHandle"/>), the answer of an
    /// edit that does not bring the block of an INSERT back, and a block read a page at a time
    /// (<see cref="CadRemoteDocument.GetBlock"/>): the answer's size does not follow the size of the blocks.
    /// </summary>
    public class RemoteShallowTests
    {
        /// <summary>A drawing with a block of the given number of lines and one attribute definition, and an INSERT of it.</summary>
        private static CadDocument WithBlock(
            string name,
            int lines,
            out DxfBlockReference insert,
            DxfDatabase db = null
        )
        {
            db = db ?? new DxfDatabase("AC1027");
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
            insert = new DxfBlockReference(new GeoPoint3(10, 20, 0), block);
            db.ModelSpace.AppendEntity(insert);
            return CadDocument.From(db, "shallow.dxf");
        }

        private static (Harness harness, CadApplication app, CadRemoteDocument remote) Serve(CadDocument document)
        {
            var harness = new Harness();
            var host = new TestHost();
            host.Add(document);
            harness.Serve(host);
            CadApplication app = harness.Connect();
            return (harness, app, app.Documents.Single());
        }

        private static int Bytes(CadApplication app, CadRemoteDocument remote, string op, Action<JsonObject> fill)
        {
            var request = new JsonObject().Set("op", op).Set("doc", (long)remote.Id);
            fill(request);
            return RemoteJson.Write(app.Connection.Request(request)).Length;
        }

        private static int Others(DxfBlockTableRecord block) =>
            block.Count(e => !e.IsErased && !(e is DxfAttributeDefinition));

        [Fact]
        public void TheAnswerForAnInsert_HoldsTheAttributeDefinitionsOfItsBlock_AndNeverGrowsWithTheBlock()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument document = WithBlock("SMALL1", 20, out DxfBlockReference small, db);
            WithBlock("LARGE1", 2000, out DxfBlockReference large, db);
            var (harness, app, remote) = Serve(document);

            using (harness)
            {
                string[] handles = { small.Handle, large.Handle };
                IReadOnlyList<DxfEntity> read = remote.GetObjectsByHandle(handles);

                Assert.Equal(2, read.Count);
                var inserts = read.Cast<DxfBlockReference>().ToArray();
                Assert.Equal(new[] { "SMALL1", "LARGE1" }, inserts.Select(i => i.Name).ToArray());
                Assert.All(inserts, i => Assert.Equal(0, Others(i.BlockTableRecord)));
                Assert.All(inserts, i => Assert.Single(i.BlockTableRecord.OfType<DxfAttributeDefinition>()));
                Assert.Equal("TAG1", inserts[1].BlockTableRecord.OfType<DxfAttributeDefinition>().Single().Tag);
                Assert.Equal(new[] { small.Handle, large.Handle }, read.Select(remote.HandleOf).ToArray());

                int forSmall = Bytes(app, remote, RemoteOps.ObjectsShallow, r =>
                    r.Set("handles", new JsonArray(new object[] { small.Handle }))
                );
                int forLarge = Bytes(app, remote, RemoteOps.ObjectsShallow, r =>
                    r.Set("handles", new JsonArray(new object[] { large.Handle }))
                );
                int whole = Bytes(app, remote, RemoteOps.Get, r =>
                    r.Set("handles", new JsonArray(new object[] { large.Handle }))
                );

                Assert.True(
                    Math.Abs(forSmall - forLarge) < forSmall / 100.0,
                    "The answers are " + forSmall + " and " + forLarge + " bytes."
                );
                Assert.True(whole > 20 * forLarge, "The whole block is " + whole + " bytes against " + forLarge + ".");
            }
        }

        [Fact]
        public void GetObjectsByHandle_GivesWhatGetObjectGives_InTheOrderAsked_AndLeavesOutAHandleThereIsNone()
        {
            DxfDatabase db = BigDrawing.Make(BigDrawingSpec.Small);
            CadDocument document = CadDocument.From(db, "small.dxf");
            var (harness, app, remote) = Serve(document);

            using (harness)
            {
                List<string> handles = db.ModelSpace.Where(e => !e.IsErased).Select(e => e.Handle).ToList();
                var asked = new List<string> { "ZZZZZZ" };
                asked.AddRange(handles.AsEnumerable().Reverse());

                IReadOnlyList<DxfEntity> shallow = remote.GetObjectsByHandle(asked);

                Assert.Equal(handles.AsEnumerable().Reverse().ToArray(), shallow.Select(remote.HandleOf).ToArray());

                foreach (DxfEntity entity in shallow)
                {
                    DxfEntity whole = remote.GetObject(remote.HandleOf(entity));
                    Assert.Equal(whole.GetType(), entity.GetType());
                    Assert.Equal(whole.Layer, entity.Layer);
                    Assert.Equal(whole.ColorIndex, entity.ColorIndex);

                    if (whole is DxfLine line)
                    {
                        Assert.Equal(line.StartPoint, ((DxfLine)entity).StartPoint);
                        Assert.Equal(line.EndPoint, ((DxfLine)entity).EndPoint);
                    }
                    else if (whole is DxfBlockReference insert)
                    {
                        Assert.Equal(insert.Name, ((DxfBlockReference)entity).Name);
                        Assert.Equal(insert.Position, ((DxfBlockReference)entity).Position);
                    }
                    else if (whole is DxfDBText text)
                    {
                        Assert.Equal(text.TextString, ((DxfDBText)entity).TextString);
                    }
                    else if (whole is DxfMText mtext)
                    {
                        Assert.Equal(mtext.Contents, ((DxfMText)entity).Contents);
                    }
                    else if (whole is DxfDimension dimension)
                    {
                        Assert.Equal(dimension.Measurement, ((DxfDimension)entity).Measurement, 6);
                    }
                    else if (whole is DxfHatch hatch)
                    {
                        Assert.Equal(hatch.PatternName, ((DxfHatch)entity).PatternName);
                    }
                }
            }
        }

        [Fact]
        public void AViewportIsReadByItsHandle_AsAnObjectOfItsLayout_WhereTheOldReadLeftItOut()
        {
            DxfDatabase db = BigDrawing.Make(BigDrawingSpec.Small);
            CadDocument document = CadDocument.From(db, "small.dxf");
            DxfViewport viewport = document.Spaces.Single(s => s.Name == "Sheet1").Block.OfType<DxfViewport>().Last();
            var (harness, app, remote) = Serve(document);

            using (harness)
            {
                Assert.Null(remote.GetObject(viewport.Handle));

                DxfEntity read = Assert.Single(remote.GetObjectsByHandle(new[] { viewport.Handle }));
                var shown = Assert.IsType<DxfViewport>(read);

                Assert.Equal(viewport.Handle, remote.HandleOf(shown));
                Assert.Equal(viewport.Width, shown.Width, 6);
                Assert.Equal(viewport.Height, shown.Height, 6);
                Assert.Equal(viewport.ViewCenter, shown.ViewCenter);
                Assert.Equal(viewport.CustomScale, shown.CustomScale, 9);
            }
        }

        [Fact]
        public void MoreThanFiveHundredHandles_AreAskedFiveHundredAtATime_AndComeBackInOrder()
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < 1200; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 1, 0)));
            }

            var (harness, app, remote) = Serve(CadDocument.From(db, "lines.dxf"));

            using (harness)
            {
                string[] handles = db.ModelSpace.Select(e => e.Handle).ToArray();

                IReadOnlyList<DxfEntity> read = remote.GetObjectsByHandle(handles);

                Assert.Equal(1200, read.Count);
                Assert.Equal(handles, read.Select(remote.HandleOf).ToArray());
                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(
                        new JsonObject()
                            .Set("op", RemoteOps.ObjectsShallow)
                            .Set("doc", (long)remote.Id)
                            .Set("handles", new JsonArray(handles.Take(501).Cast<object>()))
                    )
                );
                Assert.Contains("500", refused.Message);
            }
        }

        [Fact]
        public void AnEditThatAsksForShallowAnswers_DoesNotBringTheBlockOfAnInsertBack_AndOneThatDoesNotAsksStillDoes()
        {
            CadDocument document = WithBlock("LARGE1", 2000, out DxfBlockReference insert);
            var (harness, app, remote) = Serve(document);

            using (harness)
            {
                DxfBlockReference whole = (DxfBlockReference)remote.GetObject(insert.Handle);
                DxfBlockReference moved = remote.Move(new[] { whole }, new GeoVector2(5, 0)).Single();

                Assert.Equal(2000, Others(moved.BlockTableRecord));

                remote.ShallowAnswers = true;
                DxfBlockReference again = (DxfBlockReference)
                    remote.GetObjectsByHandle(new[] { insert.Handle }).Single();
                DxfBlockReference movedAgain = remote.Move(new[] { again }, new GeoVector2(5, 0)).Single();

                Assert.Equal(0, Others(movedAgain.BlockTableRecord));
                Assert.Equal(20.0, movedAgain.Position.X, 6);
                Assert.Equal("LARGE1", movedAgain.Name);
            }
        }

        [Fact]
        public void AnInsertReadShallowAndChanged_IsWrittenBackWithoutTouchingTheBlockOfTheDrawing()
        {
            CadDocument document = WithBlock("LARGE1", 300, out DxfBlockReference insert);
            var (harness, app, remote) = Serve(document);

            using (harness)
            {
                DxfBlockReference read = (DxfBlockReference)remote.GetObjectsByHandle(new[] { insert.Handle }).Single();
                read.Layer = "Marked";
                remote.Modify(read);
                remote.CommitChanges();

                Assert.Equal(
                    "Marked",
                    document.Database.ModelSpace.OfType<DxfBlockReference>().Single(e => !e.IsErased).Layer
                );
                Assert.Equal(301, document.Database.BlockTable["LARGE1"].Count(e => !e.IsErased));
            }
        }

        [Fact]
        public void ABlockIsReadAPageAtATime_ItsAttributeDefinitionsAlwaysComeAndTheTotalIsTheOtherEntities()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument document = WithBlock("HUGE1", 100000, out _, db);
            var (harness, app, remote) = Serve(document);

            using (harness)
            {
                CadRemoteBlockPage first = remote.GetBlock("huge1", 0, 500);
                CadRemoteBlockPage last = remote.GetBlock("HUGE1", 99500, 500);
                CadRemoteBlockPage past = remote.GetBlock("HUGE1", 100000, 500);
                CadRemoteBlockPage none = remote.GetBlock("HUGE1", 0, 0);

                Assert.Equal("HUGE1", first.Block.Name);
                Assert.Equal(100000, first.Total);
                Assert.Equal(500, Others(first.Block));
                Assert.Equal(500, Others(last.Block));
                Assert.Equal(0, Others(past.Block));
                Assert.Equal(0, Others(none.Block));
                Assert.All(new[] { first, last, past, none }, page =>
                    Assert.Single(page.Block.OfType<DxfAttributeDefinition>())
                );
                Assert.Equal(100000, none.Total);

                var starts = first.Block.OfType<DxfLine>().Select(l => l.StartPoint.X).ToArray();
                Assert.Equal(Enumerable.Range(0, 500).Select(i => (double)(i % 100)).ToArray(), starts);
                Assert.Equal(
                    Enumerable.Range(99500, 500).Select(i => (double)(i % 100)).ToArray(),
                    last.Block.OfType<DxfLine>().Select(l => l.StartPoint.X).ToArray()
                );
                int bytes = Bytes(app, remote, RemoteOps.Block, r =>
                    r.Set("name", "HUGE1").Set("skip", 0L).Set("take", 500L)
                );
                Assert.True(bytes < 1_000_000, "A page of 500 lines is " + bytes + " bytes.");
            }
        }

        [Fact]
        public void ABlockThatHasNoSuchName_IsNull_AndALayoutOrAnAnonymousBlockIsNotAskedFor()
        {
            CadDocument document = WithBlock("LARGE1", 5, out _);
            var (harness, app, remote) = Serve(document);

            using (harness)
            {
                Assert.Null(remote.GetBlock("NOPE", 0, 10));
                Assert.Null(remote.GetBlock("*Model_Space", 0, 10));
                Assert.Null(remote.GetBlock("*D1", 0, 10));
                Assert.Throws<ArgumentNullException>(() => remote.GetBlock(null, 0, 10));
                Assert.Throws<ArgumentOutOfRangeException>(() => remote.GetBlock("LARGE1", -1, 10));
                Assert.Throws<ArgumentOutOfRangeException>(() => remote.GetBlock("LARGE1", 0, 501));
                Assert.Throws<ArgumentOutOfRangeException>(() => remote.GetBlock("LARGE1", 0, -1));
            }
        }

        [Fact]
        public void AnInsertInsideABlock_ComesWithTheNameOfItsBlockAndNothingMore()
        {
            DxfDatabase db = BigDrawing.Make(
                new BigDrawingSpec
                {
                    ModelEntities = 0,
                    Blocks = 2,
                    EntitiesPerBlock = 400,
                    NestingDepth = 1,
                    InsertsInModel = 0,
                }
            );
            var (harness, app, remote) = Serve(CadDocument.From(db, "nested.dxf"));

            using (harness)
            {
                CadRemoteBlockPage page = remote.GetBlock("B0000", 0, 500);

                Assert.Equal(401, page.Total);
                DxfBlockReference nested = page.Block.OfType<DxfBlockReference>().Single();
                Assert.Equal("B0001", nested.Name);
                Assert.Equal(0, Others(nested.BlockTableRecord));
            }
        }

        [Fact]
        public void TheAppAnnouncesTheTwoFeatures()
        {
            Assert.Contains("objectsShallow", RemoteFeatures.All);
            Assert.Contains("block", RemoteFeatures.All);
        }
    }
}
