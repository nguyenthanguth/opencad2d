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
    /// BLOCK, -BLOCK, WBLOCK and ATTREDEF in a UCS that is not the world's. In its axes the block is defined as AutoCAD 2021
    /// defines it (checked in accoreconsole, probes a7 and b1 to b3 of the P2 batch): a line drawn along the UCS X axis is stored
    /// along the block's X axis; the INSERT that Convert to block leaves, and one put later in the same UCS at rotation 0, is
    /// turned by the UCS so the objects stand where they were; a file written by WBLOCK holds its objects in the UCS axes with the
    /// base point at its origin. The base point of a block is AutoCAD's: (0, 0, 0), the objects relative to the chosen one and
    /// turned back to the UCS axes (probe b1: a moved and turned UCS, base point 5,0, gave the block's base point (0, 0, 0) and the
    /// line from (0, 0) to (10, 0)); a UCS that only moves the origin stores it the same way.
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
        public void ABlockMadeInAMovedAndTurnedUcs_StoresABasePointOfNought_AndTheObjectsInTheUcsAxesFromTheBasePoint()
        {
            CadDocument document = WithLine(new GeoPoint3(100, 55, 0), new GeoPoint3(100, 65, 0));
            CadCommandSession session = Start(document);
            TurnedUcs(session);

            Run(session, "-BLOCK", "BB", "5,0", Handles(document), Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["BB"];
            Near(new GeoPoint3(0, 0, 0), block.Origin);
            DxfLine line = Assert.Single(block.OfType<DxfLine>());
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(10, 0, 0), line.EndPoint);

            Run(session, "-INSERT", "BB", "5,0", "1", "1", "0");

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Near(new GeoPoint3(100, 55, 0), insert.Position);
            Assert.Equal(Quarter, insert.Rotation, 9);
            Near(new GeoPoint3(100, 65, 0), insert.BlockTransform.Transform(new GeoPoint3(10, 0, 0)));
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
            Near(new GeoPoint3(10, 0, 0), line.EndPoint);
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
            Near(new GeoPoint3(10, 0, 0), line.EndPoint);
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
            Near(new GeoPoint3(0, 3, 0), stored.Position);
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
                Near(new GeoPoint3(10, 0, 0), line.EndPoint);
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
        public void AUcsThatOnlyMovesTheOrigin_StoresTheBlockFromNoughtLikeTheWorldUcs()
        {
            CadDocument document = WithLine(new GeoPoint3(105, 50, 0), new GeoPoint3(115, 50, 0));
            CadCommandSession session = Start(document);
            Run(session, "UCS", P(100, 50), Enter);

            Run(session, "-BLOCK", "BB", "5,0", Handles(document), Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["BB"];
            Near(new GeoPoint3(0, 0, 0), block.Origin);
            DxfLine line = Assert.Single(block.OfType<DxfLine>());
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(10, 0, 0), line.EndPoint);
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

        /// <summary>A metric drawing with one line and a 3DSOLID, which the library keeps as the file has it and cannot move.</summary>
        private static CadDocument WithLineAndSolid()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 10, 0)));
            string text = database.ToText();
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            int end = text.IndexOf(
                "ENDSEC",
                text.IndexOf("ENTITIES", StringComparison.Ordinal),
                StringComparison.Ordinal
            );
            int insertAt = text.LastIndexOf("  0", end, StringComparison.Ordinal);
            string solid = string.Join(
                newline,
                "  0",
                "3DSOLID",
                "  5",
                "FFF1",
                "100",
                "AcDbEntity",
                "  8",
                "0",
                "100",
                "AcDbModelerGeometry",
                " 70",
                "     1",
                "  1",
                "SOLID-DATA",
                string.Empty
            );
            DxfDatabase parsed = DxfDatabase.Parse(text.Insert(insertAt, solid));
            Assert.Equal("3DSOLID", Assert.Single(parsed.ModelSpace.OfType<DxfUnknownEntity>()).DxfName);
            return CadDocument.From(parsed, "solid.dxf");
        }

        [Fact]
        public void ABlockOfALineAndA3DSolid_InATurnedUcs_IsDefinedInTheWorldAxes_AndSaysSo()
        {
            CadDocument document = WithLineAndSolid();
            CadCommandSession session = Start(document);
            Run(session, "UCS", "Z", "90");

            Run(session, "-BLOCK", "BB", "0,0", Handles(document), Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["BB"];
            DxfLine line = Assert.Single(block.OfType<DxfLine>());
            Near(new GeoPoint3(0, 10, 0), line.EndPoint);
            Assert.Equal("3DSOLID", Assert.Single(block.OfType<DxfUnknownEntity>()).DxfName);
            Assert.Empty(document.ModelSpace.Block);
            Assert.Contains(session.History, l => l.Contains("world axes"));
        }

        /// <summary>
        /// A metric drawing with one line and a REGION whose ACIS data the library cannot read (a junk SAT), which it then cannot
        /// move.
        /// </summary>
        private static CadDocument WithLineAndUnreadableRegion()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 10, 0)));
            string text = database.ToText();
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            int end = text.IndexOf(
                "ENDSEC",
                text.IndexOf("ENTITIES", StringComparison.Ordinal),
                StringComparison.Ordinal
            );
            int insertAt = text.LastIndexOf("  0", end, StringComparison.Ordinal);
            string region = string.Join(
                newline,
                "  0",
                "REGION",
                "  5",
                "FFF3",
                "100",
                "AcDbEntity",
                "  8",
                "0",
                "100",
                "AcDbModelerGeometry",
                " 70",
                "     1",
                "  1",
                "NOT-A-SAT-FILE",
                string.Empty
            );
            DxfDatabase parsed = DxfDatabase.Parse(text.Insert(insertAt, region));
            DxfUnknownEntity entity = Assert.Single(parsed.ModelSpace.OfType<DxfUnknownEntity>());
            Assert.Equal("REGION", entity.DxfName);
            Assert.Null(entity.GetRegionShape());
            return CadDocument.From(parsed, "region.dxf");
        }

        /// <summary>A metric drawing with one line and an MLINE drawn by a style (NOSUCH) the drawing has not.</summary>
        private static CadDocument WithLineAndMlineOfMissingStyle()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 10, 0)));
            CadDocument drawn = CadDocument.From(database, "mline.dxf");
            CadCommandSession session = Start(drawn);
            Run(session, "MLINE", P(20, 0), P(40, 0), Enter);
            string[] lines = drawn.Database.ToText().Split('\n');
            int at = Array.FindIndex(lines, l => l.Trim() == "MLINE");
            Assert.True(at > 0);

            for (int i = at + 1; i + 1 < lines.Length && lines[i].Trim() != "0"; i += 2)
            {
                string code = lines[i].Trim();

                if (code == "2")
                {
                    lines[i + 1] =
                        "NOSUCH" + (lines[i + 1].EndsWith("\r", StringComparison.Ordinal) ? "\r" : string.Empty);
                }
                else if (code == "340")
                {
                    lines[i + 1] =
                        "FFF0" + (lines[i + 1].EndsWith("\r", StringComparison.Ordinal) ? "\r" : string.Empty);
                }
            }

            DxfDatabase parsed = DxfDatabase.Parse(string.Join("\n", lines));
            DxfUnknownEntity mline = Assert.Single(parsed.ModelSpace.OfType<DxfUnknownEntity>());
            Assert.Equal("MLINE", mline.DxfName);
            Assert.Throws<InvalidOperationException>(() =>
                mline.TransformBy(GeoTransform3.Translation(new GeoVector3(1, 0, 0)))
            );
            return CadDocument.From(parsed, "mline-missing.dxf");
        }

        [Fact]
        public void ABlockOfALineAndARegionTheLibraryCannotRead_InATurnedUcs_IsDefinedInTheWorldAxes_AndSaysSo()
        {
            CadDocument document = WithLineAndUnreadableRegion();
            CadCommandSession session = Start(document);
            Run(session, "UCS", "Z", "90");

            Run(session, "-BLOCK", "BB", "0,0", Handles(document), Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["BB"];
            Near(new GeoPoint3(0, 10, 0), Assert.Single(block.OfType<DxfLine>()).EndPoint);
            Assert.Equal("REGION", Assert.Single(block.OfType<DxfUnknownEntity>()).DxfName);
            Assert.Empty(document.ModelSpace.Block);
            Assert.Contains(session.History, l => l.Contains("A REGION cannot be turned") && l.Contains("world axes"));
        }

        [Fact]
        public void ABlockOfALineAndAnMlineOfAStyleTheDrawingHasNot_InATurnedUcs_IsDefinedInTheWorldAxes_AndSaysSo()
        {
            CadDocument document = WithLineAndMlineOfMissingStyle();
            CadCommandSession session = Start(document);
            Run(session, "UCS", "Z", "90");

            Run(session, "-BLOCK", "BB", "0,0", Handles(document), Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["BB"];
            Near(new GeoPoint3(0, 10, 0), Assert.Single(block.OfType<DxfLine>()).EndPoint);
            Assert.Equal("MLINE", Assert.Single(block.OfType<DxfUnknownEntity>()).DxfName);
            Assert.Empty(document.ModelSpace.Block);
            Assert.Contains(session.History, l => l.Contains("An MLINE cannot be turned") && l.Contains("world axes"));
        }

        [Fact]
        public void ConvertToBlockOfA3DSolid_InATurnedUcs_LeavesAnInsertNotTurned_ForTheBlockIsInTheWorldAxes()
        {
            CadDocument document = WithLineAndSolid();
            CadCommandSession session = Start(document);
            Run(session, "UCS", "Z", "90");

            Run(session, "-BLOCK", "BB", "mOde", "Convert to block", "0,0", Handles(document), Enter);

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(0.0, insert.Rotation, 9);
            Near(new GeoPoint3(0, 10, 0), insert.BlockTransform.Transform(new GeoPoint3(0, 10, 0)));
        }

        [Fact]
        public void ABlockOfALineAndA3DSolid_InTheWorldUcs_WithABasePointOffTheOrigin_KeepsTheBasePointAsItsOrigin_AndMovesNothing()
        {
            // The library cannot move the 3DSOLID, so the objects stay as they stand and the base point stays in the record, as
            // before; nothing is said, for the axes are the world's.
            CadDocument document = WithLineAndSolid();
            CadCommandSession session = Start(document);

            Run(session, "-BLOCK", "BB", "mOde", "Convert to block", "5,5", Handles(document), Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["BB"];
            Near(new GeoPoint3(5, 5, 0), block.Origin);
            Near(new GeoPoint3(0, 10, 0), Assert.Single(block.OfType<DxfLine>()).EndPoint);
            Assert.Single(block.OfType<DxfUnknownEntity>());
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Near(new GeoPoint3(5, 5, 0), insert.Position);
            Near(new GeoPoint3(0, 10, 0), insert.BlockTransform.Transform(new GeoPoint3(0, 10, 0)));
            Assert.DoesNotContain(session.History, l => l.Contains("world axes"));
        }

        [Fact]
        public void WriteBlockOfALineAndA3DSolid_InATurnedUcs_WritesTheFileInTheWorldAxes_AndSaysSo()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-p2-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = WithLineAndSolid();
                CadCommandSession session = Start(document);
                Run(session, "UCS", "Z", "90");
                string file = Path.Combine(folder, "w2.dxf");

                Run(session, "-WBLOCK", file, Enter, "0,0", Handles(document), Enter);

                DxfDatabase written = DxfDatabase.Open(file);
                Near(new GeoPoint3(0, 10, 0), Assert.Single(written.ModelSpace.OfType<DxfLine>()).EndPoint);
                Assert.Single(written.ModelSpace.OfType<DxfUnknownEntity>());
                Assert.Contains(session.History, l => l.Contains("world axes"));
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
        public void WriteBlockOfABlockHoldingA3DSolid_WithABaseOffTheOrigin_WritesTheFileWithThatInsbase()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-p2-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = WithLineAndSolid();
                CadCommandSession session = Start(document);
                Run(session, "-BLOCK", "BB", "5,5", Handles(document), Enter);
                Near(new GeoPoint3(5, 5, 0), document.Database.BlockTable["BB"].Origin);
                string file = Path.Combine(folder, "w8.dxf");

                Run(session, "-WBLOCK", file, "BB");

                Assert.DoesNotContain(session.History, l => l.StartsWith("Cannot write", StringComparison.Ordinal));
                DxfDatabase written = DxfDatabase.Open(file);
                Near(new GeoPoint3(5, 5, 0), written.Insbase);
                Near(new GeoPoint3(0, 10, 0), Assert.Single(written.ModelSpace.OfType<DxfLine>()).EndPoint);
                Assert.Single(written.ModelSpace.OfType<DxfUnknownEntity>());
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
        public void WriteBlockOfALineAndA3DSolid_InATurnedUcs_WithABasePointOffTheOrigin_WritesTheFileWithThatInsbase()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-p2-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = WithLineAndSolid();
                CadCommandSession session = Start(document);
                Run(session, "UCS", "Z", "90");
                string file = Path.Combine(folder, "w5.dxf");

                Run(session, "-WBLOCK", file, Enter, "5,5", Handles(document), Enter);

                Assert.DoesNotContain(session.History, l => l.StartsWith("Cannot write", StringComparison.Ordinal));
                Assert.Single(session.History, l => l.Contains("world axes"));
                DxfDatabase written = DxfDatabase.Open(file);

                // The base point is typed in the UCS, turned a quarter: its (5, 5) is the world (-5, 5); the file keeps it as INSBASE.
                Near(new GeoPoint3(-5, 5, 0), written.Insbase);
                Near(new GeoPoint3(0, 10, 0), Assert.Single(written.ModelSpace.OfType<DxfLine>()).EndPoint);
                Assert.Single(written.ModelSpace.OfType<DxfUnknownEntity>());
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
        public void WriteBlockOfA3DSolid_InTheWorldUcs_WithABasePointOffTheOrigin_WritesTheFileWithThatInsbase()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-p2-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = WithLineAndSolid();
                CadCommandSession session = Start(document);
                string file = Path.Combine(folder, "w6.dxf");

                Run(session, "-WBLOCK", file, Enter, "5,5", Handles(document), Enter);

                Assert.DoesNotContain(session.History, l => l.StartsWith("Cannot write", StringComparison.Ordinal));
                Assert.DoesNotContain(session.History, l => l.Contains("cannot be"));
                DxfDatabase written = DxfDatabase.Open(file);
                Near(new GeoPoint3(5, 5, 0), written.Insbase);
                Near(new GeoPoint3(0, 10, 0), Assert.Single(written.ModelSpace.OfType<DxfLine>()).EndPoint);
                Assert.Single(written.ModelSpace.OfType<DxfUnknownEntity>());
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
        public void WriteBlockWithConvertToBlock_OfALineAndA3DSolid_InATurnedUcs_SaysTheWorldAxesOnce()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-p2-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = WithLineAndSolid();
                CadCommandSession session = Start(document);
                Run(session, "UCS", "Z", "90");
                string file = Path.Combine(folder, "w7.dxf");
                string[] objects = Handles(document);
                session.UiRequested += (sender, e) =>
                {
                    if (e.Name == "WBLOCK")
                    {
                        var request = (CadWriteBlockRequest)e.Payload;
                        request.Source = CadWriteBlockSource.Objects;
                        request.Objects = objects;
                        request.BasePoint = new GeoPoint3(5, 5, 0);
                        request.ObjectAction = CadBlockObjectAction.ConvertToBlock;
                        request.FileName = file;
                        request.Action = CadDialogAction.Ok;
                        e.Handled = true;
                    }
                };

                Run(session, "WBLOCK");

                Assert.DoesNotContain(session.History, l => l.StartsWith("Cannot write", StringComparison.Ordinal));
                Assert.Single(session.History, l => l.Contains("world axes"));
                Near(new GeoPoint3(5, 5, 0), DxfDatabase.Open(file).Insbase);
                DxfBlockTableRecord block = document.Database.BlockTable["w7"];
                Near(new GeoPoint3(5, 5, 0), block.Origin);
                Near(new GeoPoint3(0, 10, 0), Assert.Single(block.OfType<DxfLine>()).EndPoint);
                Assert.Single(All<DxfBlockReference>(document.ModelSpace));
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
