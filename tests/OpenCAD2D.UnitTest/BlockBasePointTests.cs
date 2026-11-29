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
    /// Where a block keeps its base point, as AutoCAD 2021 stores it (probe a1 of the Q2b batch, accoreconsole): -BLOCK BB at the base
    /// point 105,50 of a line from (105, 50) to (115, 50) and a circle of radius 5 about (110, 60) stores the block's base point
    /// as (0, 0, 0), the line from (0, 0) to (10, 0) and the circle about (5, 10), and an INSERT of it at (105, 50) shows them where
    /// they were. A WBLOCK file of the same objects holds the same coordinates with a base point of nought. BLOCK, -BLOCK, WBLOCK
    /// with Convert to block and ATTREDEF all do it; an object the library cannot move keeps the base point in the record.
    /// </summary>
    public class BlockBasePointTests
    {
        private static readonly GeoPoint3 Base = new GeoPoint3(105, 50, 0);

        /// <summary>A metric drawing with a line from (105, 50) to (115, 50) and a circle of radius 5 about (110, 60).</summary>
        private static CadDocument LineAndCircle()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(105, 50, 0), new GeoPoint3(115, 50, 0)));
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(110, 60, 0), new GeoVector3(0, 0, 1), 5.0));
            return CadDocument.From(database, "base.dxf");
        }

        private static CadCommandSession Start(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static string[] Handles(CadDocument document) =>
            document.ModelSpace.Block.Select(e => e.Handle).ToArray();

        /// <summary>The block as AutoCAD stored it: base point nought, the line from (0, 0) to (10, 0), the circle about (5, 10).</summary>
        private static void AssertStoredFromTheBasePoint(DxfBlockTableRecord block)
        {
            Near(new GeoPoint3(0, 0, 0), block.Origin);
            DxfLine line = Assert.Single(block.OfType<DxfLine>());
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(10, 0, 0), line.EndPoint);
            Near(new GeoPoint3(5, 10, 0), Assert.Single(block.OfType<DxfCircle>()).Center);
        }

        /// <summary>The INSERT stands at the base point and carries the objects to where they were drawn.</summary>
        private static void AssertShownWhereTheyWere(DxfBlockReference insert)
        {
            Near(Base, insert.Position);
            Assert.Equal(0.0, insert.Rotation, 9);
            DxfBlockTableRecord block = insert.BlockTableRecord;
            DxfLine line = Assert.Single(block.OfType<DxfLine>());
            Near(new GeoPoint3(105, 50, 0), insert.BlockTransform.Transform(line.StartPoint));
            Near(new GeoPoint3(115, 50, 0), insert.BlockTransform.Transform(line.EndPoint));
            Near(
                new GeoPoint3(110, 60, 0),
                insert.BlockTransform.Transform(Assert.Single(block.OfType<DxfCircle>()).Center)
            );
        }

        [Fact]
        public void DashBlockAtTheBasePoint105x50_StoresABasePointOfNought_AndTheObjectsMovedByMinusTheBasePoint()
        {
            CadDocument document = LineAndCircle();
            string start = document.Database.ToText();
            CadCommandSession session = Start(document);

            Run(session, "-BLOCK", "BB", "105,50", Handles(document), Enter);

            AssertStoredFromTheBasePoint(document.Database.BlockTable["BB"]);
            Assert.Empty(document.ModelSpace.Block);

            Run(session, "-INSERT", "BB", "105,50", "1", "1", "0");

            AssertShownWhereTheyWere(Assert.Single(All<DxfBlockReference>(document.ModelSpace)));
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void DashBlockWithConvertToBlock_LeavesAnInsertAtTheBasePoint_SoTheDrawingLooksTheSame()
        {
            CadDocument document = LineAndCircle();
            string start = document.Database.ToText();
            CadCommandSession session = Start(document);

            Run(session, "-BLOCK", "BB", "mOde", "Convert to block", "105,50", Handles(document), Enter);

            Assert.False(session.IsRunning);
            AssertStoredFromTheBasePoint(document.Database.BlockTable["BB"]);
            AssertShownWhereTheyWere(Assert.Single(All<DxfBlockReference>(document.ModelSpace)));
            Assert.Single(document.ModelSpace.Block);
            Assert.True(document.Undo());
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void DashBlockWithRetain_StoresTheBlockFromTheBasePoint_AndLeavesTheObjectsWhereTheyAre()
        {
            CadDocument document = LineAndCircle();
            CadCommandSession session = Start(document);

            Run(session, "-BLOCK", "BB", "mOde", "Retain", "105,50", Handles(document), Enter);

            AssertStoredFromTheBasePoint(document.Database.BlockTable["BB"]);
            Near(new GeoPoint3(105, 50, 0), Assert.Single(All<DxfLine>(document.ModelSpace)).StartPoint);
            Near(new GeoPoint3(110, 60, 0), Assert.Single(All<DxfCircle>(document.ModelSpace)).Center);
        }

        [Fact]
        public void TheBlockDialog_StoresABasePointOfNought_AndConvertsToAnInsertAtTheBasePoint()
        {
            CadDocument document = LineAndCircle();
            string start = document.Database.ToText();
            string[] objects = Handles(document);
            CadCommandSession session = Start(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "BLOCK")
                {
                    var request = (CadBlockDefinitionRequest)e.Payload;
                    request.Name = "BB";
                    request.Objects = objects;
                    request.BasePoint = Base;
                    request.ObjectAction = CadBlockObjectAction.ConvertToBlock;
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };

            Run(session, "BLOCK");

            AssertStoredFromTheBasePoint(document.Database.BlockTable["BB"]);
            AssertShownWhereTheyWere(Assert.Single(All<DxfBlockReference>(document.ModelSpace)));
            Assert.True(document.Undo());
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void ABlockDefinedAgainAtTheBasePoint105x50_IsStoredFromNoughtToo()
        {
            CadDocument document = LineAndCircle();
            Run(Start(document), "-BLOCK", "BB", "0,0", Handles(document), Enter);
            DxfDatabase database = document.Database;
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(105, 50, 0), new GeoPoint3(115, 50, 0)));
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(110, 60, 0), new GeoVector3(0, 0, 1), 5.0));
            CadCommandSession session = Start(document);

            Run(session, "-BLOCK", "BB", "Yes", "105,50", Handles(document), Enter);

            Assert.Single(document.Database.BlockTable, b => b.Name == "BB");
            AssertStoredFromTheBasePoint(document.Database.BlockTable["BB"]);
        }

        [Fact]
        public void WriteBlockWithConvertToBlock_StoresTheBlockFromNought_PutsTheInsertAtTheBasePoint_AndWritesTheFileFromNought()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-q2b-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = LineAndCircle();
                string start = document.Database.ToText();
                CadCommandSession session = Start(document);
                string file = Path.Combine(folder, "w1.dxf");
                string[] objects = Handles(document);
                session.UiRequested += (sender, e) =>
                {
                    if (e.Name == "WBLOCK")
                    {
                        var request = (CadWriteBlockRequest)e.Payload;
                        request.Source = CadWriteBlockSource.Objects;
                        request.Objects = objects;
                        request.BasePoint = Base;
                        request.ObjectAction = CadBlockObjectAction.ConvertToBlock;
                        request.FileName = file;
                        request.Action = CadDialogAction.Ok;
                        e.Handled = true;
                    }
                };

                Run(session, "WBLOCK");

                AssertStoredFromTheBasePoint(document.Database.BlockTable["w1"]);
                AssertShownWhereTheyWere(Assert.Single(All<DxfBlockReference>(document.ModelSpace)));

                // The file, as AutoCAD 2021 writes it (probe a1): the base point nought, the objects moved by minus the base point.
                DxfDatabase written = DxfDatabase.Open(file);
                Near(new GeoPoint3(0, 0, 0), written.Insbase);
                DxfLine line = Assert.Single(written.ModelSpace.OfType<DxfLine>());
                Near(new GeoPoint3(0, 0, 0), line.StartPoint);
                Near(new GeoPoint3(10, 0, 0), line.EndPoint);
                Near(new GeoPoint3(5, 10, 0), Assert.Single(written.ModelSpace.OfType<DxfCircle>()).Center);

                Assert.True(document.Undo());
                Assert.Equal(start, document.Database.ToText());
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
        public void AttRedefAtTheBasePoint105x50_StoresTheNewBlockFromNought_AndEachReferenceStandsWhereItStood()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "TB", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            block.AppendEntity(new DxfAttributeDefinition(new GeoPoint3(0, 5, 0), "d1", "TAG1", "One", null));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(50, 50, 0), block));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(105, 50, 0), new GeoPoint3(115, 50, 0)));
            database.ModelSpace.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(110, 55, 0), "d1", "TAG1", "One", null)
            );
            CadDocument document = CadDocument.From(DxfDatabase.Parse(database.ToText()), "base.dxf");
            string[] objects = document
                .ModelSpace.Block.Where(e => !(e is DxfBlockReference))
                .Select(e => e.Handle)
                .ToArray();

            Run(Start(document), "ATTREDEF", "TB", objects, Enter, "105,50");

            DxfBlockTableRecord made = document.Database.BlockTable["TB"];
            Near(new GeoPoint3(0, 0, 0), made.Origin);
            DxfLine line = Assert.Single(made.OfType<DxfLine>());
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(10, 0, 0), line.EndPoint);
            Near(new GeoPoint3(5, 5, 0), Assert.Single(made.OfType<DxfAttributeDefinition>()).Position);
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace), r => !r.IsErased);
            Near(new GeoPoint3(50, 50, 0), insert.Position);
            Near(new GeoPoint3(60, 50, 0), insert.BlockTransform.Transform(line.EndPoint));
        }

        [Fact]
        public void ABlockMadeAtTheOrigin_IsStoredAsItWas()
        {
            CadDocument document = LineAndCircle();
            CadCommandSession session = Start(document);

            Run(session, "-BLOCK", "BB", "0,0", Handles(document), Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["BB"];
            Near(new GeoPoint3(0, 0, 0), block.Origin);
            Near(new GeoPoint3(105, 50, 0), Assert.Single(block.OfType<DxfLine>()).StartPoint);
            Near(new GeoPoint3(110, 60, 0), Assert.Single(block.OfType<DxfCircle>()).Center);
        }

        /// <summary>A metric drawing with a DIMLINEAR from (100, 0) to (160, 0) at (130, -20), drawn by the anonymous block of its own.</summary>
        private static CadDocument WithDimension()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "dim.dxf");
            Run(Start(document), "DIMLINEAR", P(100, 0), P(160, 0), P(130, -20));
            Assert.NotNull(Assert.Single(All<DxfDimension>(document.ModelSpace)).DimBlock);
            return document;
        }

        private static System.Collections.Generic.List<string> Drawn(CadDocument document) =>
            PreviewTests
                .Shapes(document.GetDisplay(document.ModelSpace).Items)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();

        [Theory]
        [InlineData("105,50", false)]
        [InlineData("37.3,-12.9", false)]
        [InlineData("105,50", true)]
        [InlineData("0,0", true)]
        public void ADimensionConvertedToABlock_IsDrawnWhereItWas_WhateverTheBasePoint_AlsoInATurnedUcs(
            string basePoint,
            bool turned
        )
        {
            CadDocument document = WithDimension();
            CadCommandSession session = Start(document);

            if (turned)
            {
                Run(session, "UCS", "Z", "90");
            }

            System.Collections.Generic.List<string> before = Drawn(document);

            Run(session, "-BLOCK", "BB", "mOde", "Convert to block", basePoint, Handles(document), Enter);

            Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(before, Drawn(document));
        }

        [Fact]
        public void ADimensionKeptByRetain_HasAPictureOfItsOwnInTheBlock_AndTheOriginalIsDrawnAsItWas()
        {
            CadDocument document = WithDimension();
            CadCommandSession session = Start(document);
            System.Collections.Generic.List<string> before = Drawn(document);

            Run(session, "-BLOCK", "BB", "mOde", "Retain", "105,50", Handles(document), Enter);

            DxfDimension original = Assert.Single(All<DxfDimension>(document.ModelSpace));
            DxfDimension copy = Assert.Single(document.Database.BlockTable["BB"].OfType<DxfDimension>());
            Assert.NotEqual(original.DimBlock.Name, copy.DimBlock.Name);
            Assert.Equal(before, Drawn(document));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void WriteBlockOfADimension_WritesItsPictureFromTheBasePoint_AlsoInATurnedUcs(bool turned)
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-q2b-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = WithDimension();
                CadCommandSession session = Start(document);
                string file = Path.Combine(folder, "d1.dxf");

                if (turned)
                {
                    Run(session, "UCS", "Z", "90");
                }

                System.Collections.Generic.List<string> drawn = Drawn(document);

                // The base point typed in the UCS: the world (105, 50) either way.
                Run(session, "-WBLOCK", file, Enter, turned ? "50,-105" : "105,50", Handles(document), Enter);

                // Inserted at the base point in the same UCS, the file shows the dimension where it was drawn.
                CadDocument other = CadDocument.From(CadTemplate.CreateMetric(), "other.dxf");
                CadCommandSession placing = Start(other);

                if (turned)
                {
                    Run(placing, "UCS", "Z", "90");
                }

                Run(placing, "-INSERT", "d1=" + file, turned ? "50,-105" : "105,50", "1", "1", "0");
                Assert.Single(All<DxfBlockReference>(other.ModelSpace));
                Assert.Equal(drawn, Drawn(other));
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }
    }
}
