using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// BLOCK, -BLOCK, WBLOCK and ATTREDEF in a UCS that is not the world's, as AutoCAD 2021 does them (checked in accoreconsole,
    /// probes a7 and b1 to b3 of the P2 batch): the block is defined in the axes of the UCS, so a line drawn along the UCS X axis
    /// is stored along the block's X axis; the INSERT that Convert to block leaves, and one put later in the same UCS at rotation
    /// 0, is turned by the UCS so the objects stand where they were; a file written by WBLOCK holds its objects in the UCS axes
    /// with the base point at its origin. A UCS that only moves the origin changes nothing in how a block is stored.
    /// </summary>
    public class BlockInUcsTests
    {
        private static readonly double Quarter = Math.PI / 2.0;

        /// <summary>A metric drawing with one line.</summary>
        private static CadDocument WithLine(GeoPoint3 from, GeoPoint3 to)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(from, to));
            return CadDocument.From(database, "ucs.dxf");
        }

        private static CadCommandSession Start(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static string[] Handles(CadDocument document) =>
            document.ModelSpace.Block.Select(e => e.Handle).ToArray();

        /// <summary>The UCS moved to (100, 50) and turned a quarter about Z: its (5, 0) is the world (100, 55).</summary>
        private static void TurnedUcs(CadCommandSession session) =>
            Run(session, "UCS", P(100, 50), Enter, "UCS", "Z", "90");

        [Fact]
        public void ABlockMadeInAUcsTurnedAQuarter_HoldsAUcsXLineAlongItsX_AndAnInsertInThatUcsStandsTurned()
        {
            CadDocument document = WithLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 10, 0));
            CadCommandSession session = Start(document);
            Run(session, "UCS", "Z", "90");

            Run(session, "-BLOCK", "BB", "0,0", Handles(document), Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["BB"];
            Near(new GeoPoint3(0, 0, 0), block.Origin);
            DxfLine line = Assert.Single(block.OfType<DxfLine>());
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(10, 0, 0), line.EndPoint);
            Assert.Empty(document.ModelSpace.Block);

            Run(session, "-INSERT", "BB", "0,0", "1", "1", "0");

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(Quarter, insert.Rotation, 9);
            Near(new GeoPoint3(0, 0, 0), insert.Position);
            Near(new GeoPoint3(0, 10, 0), insert.BlockTransform.Transform(new GeoPoint3(10, 0, 0)));
        }

        [Fact]
        public void ABlockMadeInAMovedAndTurnedUcs_KeepsItsBasePointInTheWorld_AndTurnsItsObjectsAboutIt()
        {
            CadDocument document = WithLine(new GeoPoint3(100, 55, 0), new GeoPoint3(100, 65, 0));
            CadCommandSession session = Start(document);
            TurnedUcs(session);

            Run(session, "-BLOCK", "BB", "5,0", Handles(document), Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["BB"];
            Near(new GeoPoint3(100, 55, 0), block.Origin);
            DxfLine line = Assert.Single(block.OfType<DxfLine>());
            Near(new GeoPoint3(100, 55, 0), line.StartPoint);
            Near(new GeoPoint3(110, 55, 0), line.EndPoint);

            Run(session, "-INSERT", "BB", "5,0", "1", "1", "0");

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Near(new GeoPoint3(100, 55, 0), insert.Position);
            Assert.Equal(Quarter, insert.Rotation, 9);
            Near(new GeoPoint3(100, 65, 0), insert.BlockTransform.Transform(new GeoPoint3(110, 55, 0)));
        }

        [Fact]
        public void ConvertToBlock_InATurnedUcs_LeavesAnInsertTurnedByTheUcs_SoTheDrawingLooksUnchanged()
        {
            CadDocument document = WithLine(new GeoPoint3(100, 55, 0), new GeoPoint3(100, 65, 0));
            CadCommandSession session = Start(document);
            TurnedUcs(session);

            Run(session, "-BLOCK", "BB", "mOde", "Convert to block", "5,0", Handles(document), Enter);

            Assert.False(session.IsRunning);
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Single(document.ModelSpace.Block);
            Near(new GeoPoint3(100, 55, 0), insert.Position);
            Assert.Equal(Quarter, insert.Rotation, 9);
            Assert.Equal(1.0, insert.Normal.Z, 9);
            DxfLine line = Assert.Single(document.Database.BlockTable["BB"].OfType<DxfLine>());
            Near(new GeoPoint3(100, 55, 0), insert.BlockTransform.Transform(line.StartPoint));
            Near(new GeoPoint3(100, 65, 0), insert.BlockTransform.Transform(line.EndPoint));
        }

        [Fact]
        public void RetainInATurnedUcs_KeepsTheObjects_AndDefinesTheBlockInTheUcsAxes()
        {
            CadDocument document = WithLine(new GeoPoint3(100, 55, 0), new GeoPoint3(100, 65, 0));
            CadCommandSession session = Start(document);
            TurnedUcs(session);

            Run(session, "-BLOCK", "BB", "mOde", "Retain", "5,0", Handles(document), Enter);

            DxfLine kept = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(100, 65, 0), kept.EndPoint);
            DxfLine line = Assert.Single(document.Database.BlockTable["BB"].OfType<DxfLine>());
            Near(new GeoPoint3(110, 55, 0), line.EndPoint);
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
        }

        [Fact]
        public void TheBlockDialogInATurnedUcs_DefinesTheBlockInTheUcsAxes_AndConvertsToATurnedInsert()
        {
            CadDocument document = WithLine(new GeoPoint3(100, 55, 0), new GeoPoint3(100, 65, 0));
            CadCommandSession session = Start(document);
            TurnedUcs(session);
            string[] objects = Handles(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "BLOCK")
                {
                    var request = (CadBlockDefinitionRequest)e.Payload;
                    request.Name = "BB";
                    request.Objects = objects;
                    request.BasePoint = new GeoPoint3(100, 55, 0);
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };

            Run(session, "BLOCK");

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(Quarter, insert.Rotation, 9);
            DxfLine line = Assert.Single(document.Database.BlockTable["BB"].OfType<DxfLine>());
            Near(new GeoPoint3(110, 55, 0), line.EndPoint);
        }

        [Fact]
        public void AnAttributeInABlockMadeInATurnedUcs_IsStoredInTheUcsAxes_AndItsReferenceStandsWhereTheDefinitionWas()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 55, 0), new GeoPoint3(100, 65, 0)));
            var definition = new DxfAttributeDefinition(new GeoPoint3(97, 55, 0), "DV", "TG", "PR", null)
            {
                Rotation = Quarter,
            };
            database.ModelSpace.AppendEntity(definition);
            CadDocument document = CadDocument.From(database, "ucs.dxf");
            CadCommandSession session = Start(document);
            TurnedUcs(session);

            Run(session, "-BLOCK", "BB", "mOde", "Convert to block", "5,0", Handles(document), Enter);

            DxfAttributeDefinition stored = Assert.Single(
                document.Database.BlockTable["BB"].OfType<DxfAttributeDefinition>()
            );
            Near(new GeoPoint3(100, 58, 0), stored.Position);
            Assert.Equal(0.0, Math.Atan2(Math.Sin(stored.Rotation), Math.Cos(stored.Rotation)), 9);
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            DxfAttributeReference attribute = Assert.Single(insert.AttributeCollection);
            Near(new GeoPoint3(97, 55, 0), attribute.Position);
            Assert.Equal(Quarter, attribute.Rotation, 9);
        }

        [Fact]
        public void WriteBlockOfObjectsInATurnedUcs_WritesThemInTheUcsAxesFromTheBasePoint_SoAnInsertInTheWorldShowsThemAsDrawnInTheUcs()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-p2-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = WithLine(new GeoPoint3(100, 55, 0), new GeoPoint3(100, 65, 0));
                CadCommandSession session = Start(document);
                TurnedUcs(session);
                string file = Path.Combine(folder, "w1.dxf");

                Run(session, "-WBLOCK", file, Enter, "5,0", Handles(document), Enter);

                DxfDatabase written = DxfDatabase.Open(file);
                DxfLine line = Assert.Single(written.ModelSpace.OfType<DxfLine>());
                Near(new GeoPoint3(0, 0, 0), line.StartPoint);
                Near(new GeoPoint3(10, 0, 0), line.EndPoint);

                Run(session, "UCS", "W");
                CadDocument other = WithLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0));
                CadCommandSession placing = Start(other);
                placing.UiRequested += (sender, e) =>
                {
                    if (e.Name == "INSERT")
                    {
                        var request = (CadInsertRequest)e.Payload;
                        request.FileName = file;
                        request.Name = string.Empty;
                        request.SpecifyPointOnScreen = false;
                        request.Point = new GeoPoint3(10, 10, 0);
                        request.Action = CadDialogAction.Ok;
                        e.Handled = true;
                    }
                };
                Run(placing, "INSERT");

                DxfBlockReference insert = All<DxfBlockReference>(other.ModelSpace).Last();
                Assert.Equal(0.0, insert.Rotation, 9);
                Near(new GeoPoint3(20, 10, 0), insert.BlockTransform.Transform(line.EndPoint));
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void WriteBlockWithConvertToBlock_InATurnedUcs_WritesTheFileAndMakesTheBlockInTheUcsAxes()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-p2-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = WithLine(new GeoPoint3(100, 55, 0), new GeoPoint3(100, 65, 0));
                CadCommandSession session = Start(document);
                TurnedUcs(session);
                string file = Path.Combine(folder, "w2.dxf");
                string[] objects = Handles(document);
                session.UiRequested += (sender, e) =>
                {
                    if (e.Name == "WBLOCK")
                    {
                        var request = (CadWriteBlockRequest)e.Payload;
                        request.Source = CadWriteBlockSource.Objects;
                        request.Objects = objects;
                        request.BasePoint = new GeoPoint3(100, 55, 0);
                        request.ObjectAction = CadBlockObjectAction.ConvertToBlock;
                        request.FileName = file;
                        request.Action = CadDialogAction.Ok;
                        e.Handled = true;
                    }
                };

                Run(session, "WBLOCK");

                DxfLine written = Assert.Single(DxfDatabase.Open(file).ModelSpace.OfType<DxfLine>());
                Near(new GeoPoint3(10, 0, 0), written.EndPoint);
                DxfLine line = Assert.Single(document.Database.BlockTable["w2"].OfType<DxfLine>());
                Near(new GeoPoint3(110, 55, 0), line.EndPoint);
                DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
                Assert.Equal(Quarter, insert.Rotation, 9);
                Near(new GeoPoint3(100, 65, 0), insert.BlockTransform.Transform(line.EndPoint));
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void AUcsThatOnlyMovesTheOrigin_ChangesNothingInHowTheBlockIsStored()
        {
            CadDocument document = WithLine(new GeoPoint3(105, 50, 0), new GeoPoint3(115, 50, 0));
            CadCommandSession session = Start(document);
            Run(session, "UCS", P(100, 50), Enter);

            Run(session, "-BLOCK", "BB", "5,0", Handles(document), Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["BB"];
            Near(new GeoPoint3(105, 50, 0), block.Origin);
            DxfLine line = Assert.Single(block.OfType<DxfLine>());
            Near(new GeoPoint3(105, 50, 0), line.StartPoint);
            Near(new GeoPoint3(115, 50, 0), line.EndPoint);
        }

        [Fact]
        public void AttRedefInATurnedUcs_DefinesTheBlockInTheUcsAxes_AndPutsEachReferenceAnewAtItsOwnRotation()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "TB", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            block.AppendEntity(new DxfAttributeDefinition(new GeoPoint3(0, 5, 0), "d1", "TAG1", "One", null));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(50, 50, 0), block));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 30, 0)));
            database.ModelSpace.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(-5, 0, 0), "n1", "TAG1", "One", null) { Rotation = Quarter }
            );
            CadDocument document = CadDocument.From(DxfDatabase.Parse(database.ToText()), "ucs.dxf");
            CadCommandSession session = Start(document);
            Run(session, "UCS", "Z", "90");
            string[] objects = document
                .ModelSpace.Block.Where(e => !(e is DxfBlockReference))
                .Select(e => e.Handle)
                .ToArray();

            Run(session, "ATTREDEF", "TB", objects, Enter, P(0, 0));

            DxfBlockTableRecord made = document.Database.BlockTable["TB"];
            DxfLine line = Assert.Single(made.OfType<DxfLine>());
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(30, 0, 0), line.EndPoint);
            DxfAttributeDefinition definition = Assert.Single(made.OfType<DxfAttributeDefinition>());
            Near(new GeoPoint3(0, 5, 0), definition.Position);
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(0.0, insert.Rotation, 9);
            Near(new GeoPoint3(50, 50, 0), insert.Position);
        }

        [Fact]
        public void TheAxesOfAUcsTiltedAboutX_TakeABlockHeldInThemToTheWorld_AsAutoCadPlacesIt()
        {
            // AutoCAD 2021 (probe b2): UCS X 90 gives the X axis (1, 0, 0), the Y axis (0, 0, 1) and the Z axis (0, -1, 0); a line drawn
            // from (0, 0) to (10, 5) in it is stored from (0, 0, 0) to (10, 5, 0), and an INSERT at its (0, 0) has the normal (0, -1, 0).
            var ucs = new CadUcs(new GeoPoint3(0, 0, 0), new GeoVector3(1, 0, 0), new GeoVector3(0, 0, 1));
            GeoTransform3 placing = CadCommands.UcsPlacing(ucs, new GeoPoint3(0, 0, 0), Tolerance.Default);

            Assert.NotNull(placing);
            Near(new GeoPoint3(10, 0, 5), placing.Transform(new GeoPoint3(10, 5, 0)));

            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "BB", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { BlockTransform = placing };
            database.ModelSpace.AppendEntity(insert);
            Near(new GeoPoint3(0, -1, 0), new GeoPoint3(insert.Normal.X, insert.Normal.Y, insert.Normal.Z), 1E-9);
            Near(new GeoPoint3(10, 0, 5), insert.BlockTransform.Transform(new GeoPoint3(10, 5, 0)));
        }

        [Fact]
        public void TheWorldUcsAndOneThatOnlyMovesTheOrigin_NeedNoPlacing()
        {
            Assert.Null(CadCommands.UcsPlacing(CadUcs.World, new GeoPoint3(5, 5, 0), Tolerance.Default));
            Assert.Null(
                CadCommands.UcsPlacing(
                    CadUcs.InPlane(new GeoPoint2(100, 50), 0.0),
                    new GeoPoint3(5, 5, 0),
                    Tolerance.Default
                )
            );
        }
    }
}
