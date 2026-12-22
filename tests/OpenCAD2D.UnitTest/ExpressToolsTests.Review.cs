using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public partial class ExpressToolsTests
    {
        private static CadDocument Metric() => CadDocument.From(CadTemplate.CreateMetric(), "m.dxf");

        private static DxfPolyline Outline(bool closed, params double[] xy)
        {
            var polyline = new DxfPolyline { Closed = closed };

            for (int i = 0; i < xy.Length; i += 2)
            {
                polyline.AddVertexAt(i / 2, new GeoPoint2(xy[i], xy[i + 1]), 0.0, 0.0, 0.0);
            }

            return polyline;
        }

        private static string Ends(DxfLine line) =>
            FormattableString.Invariant(
                $"{Math.Round(line.StartPoint.X, 3)},{Math.Round(line.StartPoint.Y, 3)} {Math.Round(line.EndPoint.X, 3)},{Math.Round(line.EndPoint.Y, 3)}"
            );

        private static string[] AllEnds(CadDocument document) =>
            Lines(document).Select(Ends).OrderBy(s => s, StringComparer.Ordinal).ToArray();

        // FLATTEN --------------------------------------------------------------------------------------------------------

        [Fact]
        public void Flatten_TakesApartABlockSeenEdgeOn()
        {
            CadDocument document = Blank();
            DxfBlockTableRecord block = Block(document, "E", Line(0, 0, 10, 0), Line(0, 0, 0, 20));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Normal = new GeoVector3(0, -1, 0) };
            insert.Position = new GeoPoint3(300, 200, 50);
            Add(document, insert);
            CadCommandSession session = Session(document);

            Run(session, "FLATTEN", new[] { insert.Handle }, Enter, Enter);

            Assert.Equal(new[] { "300,200 300,200", "300,200 310,200" }, AllEnds(document));
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            Assert.DoesNotContain(session.History, h => h.Contains("could not"));
            AssertReopens(document);
        }

        [Fact]
        public void Flatten_KeepsThePictureOfATiltedReferenceToASolidBlock()
        {
            CadDocument document = Blank();
            DxfBlockTableRecord block = Block(document, "D", Line(0, 0, 10, 0, 0, 0), Line(0, 0, 0, 0, 0, 30));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Normal = new GeoVector3(0, 0.6, 0.8) };
            Add(document, insert);
            string[] seen = insert
                .Explode()
                .Cast<DxfLine>()
                .Select(l => Ends(new DxfLine(l.StartPoint, l.EndPoint)))
                .OrderBy(t => t, StringComparer.Ordinal)
                .ToArray();

            Run(Session(document), "FLATTEN", new[] { insert.Handle }, Enter, Enter);

            Assert.Equal(seen, AllEnds(document));
            Assert.All(Lines(document), l => Assert.Equal(0.0, l.EndPoint.Z, 9));
        }

        [Fact]
        public void Flatten_GoesOnPastATable()
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            Run(session, "-TABLE", "2", "2", "0,0");
            DxfLine line = Add(document, Line(0, 0, 10, 0, 3, 3));

            Run(session, "FLATTEN", document.ModelSpace.Block.Select(e => e.Handle).ToArray(), Enter, Enter);

            Assert.Equal(0.0, line.StartPoint.Z, 9);
        }

        [Fact]
        public void Flatten_FlattensOrCountsEveryObject_AndChangesNoneHalfway()
        {
            CadDocument document = Blank();
            DxfBlockTableRecord solid = Block(document, "S", Line(0, 0, 10, 0, 0, 5));
            var many = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), solid, 2, 1, 50.0, 0.0);
            Add(document, many);
            var unnamed = new DxfBlockTableRecord { Name = "*U" };
            document.Database.BlockTable.Add(unnamed);
            unnamed.AppendEntity(Line(0, 0, 10, 0, 0, 5));
            var dynamic = new DxfBlockReference(new GeoPoint3(100, 0, 4), unnamed);
            Add(document, dynamic);
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(0, 100, 0));
            leader.AppendVertex(new GeoPoint3(10, 110, 0));
            Add(document, leader);
            document.ApplyEdit("tilt", null, s =>
                leader.TransformBy(GeoTransform3.RotationAxis(GeoPoint3.Origin, new GeoVector3(1, 0, 0), 0.5))
            );
            var wipeout = new DxfWipeout();
            wipeout.SetFrom(
                new[] { new GeoPoint2(0, 0), new GeoPoint2(10, 0), new GeoPoint2(10, 10), new GeoPoint2(0, 0) },
                new GeoVector3(0, 0.6, 0.8)
            );
            Add(document, wipeout);
            CadCommandSession session = Session(document);
            string unnamedBefore = dynamic.Position.ToString();

            Run(session, "FLATTEN", document.ModelSpace.Block.Select(e => e.Handle).ToArray(), Enter, Enter);

            // The unnamed block is not FLATTEN's to change: the reference stays as it was, and is counted.
            Assert.Contains("1 object(s) could not be flattened.", session.History);
            Assert.Equal(unnamedBefore, dynamic.Position.ToString());
            Assert.Equal(0.0, leader.VertexAt(1).Z, 9);
            Assert.Equal(1.0, leader.Normal.Z, 9);
            Assert.All(wipeout.GetVertices(), v => Assert.Equal(0.0, v.Z, 9));
            Assert.Equal(0.0, many.BlockTableRecord.OfType<DxfLine>().Single().EndPoint.Z, 9);
            Assert.Equal(2, many.Columns);
            AssertReopens(document);
        }

        // NCOPY ----------------------------------------------------------------------------------------------------------

        private static CadDocument ScaledCircle()
        {
            CadDocument document = Blank();
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0);
            DxfBlockTableRecord block = Block(document, "C", circle);
            Add(
                document,
                new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { ScaleFactors = new GeoVector3(2, 1, 1) }
            );
            return document;
        }

        // AutoCAD 2021: a circle of radius 5 of a block scaled (2, 1, 1) comes as an ellipse of major radius 10 and ratio 0.5.
        [Fact]
        public void NCopy_CopiesACircleOfAnUnevenlyScaledBlockAsAnEllipse()
        {
            CadDocument document = ScaledCircle();

            Run(Session(document), "NCOPY", P(0, 5), Enter, "0,0", "500,0");

            DxfEllipse ellipse = Assert.Single(All<DxfEllipse>(document.ModelSpace));
            Near(new GeoPoint3(500, 0, 0), ellipse.Center, 1E-9);
            Assert.Equal(10.0, ellipse.MajorAxis.Length, 9);
            Assert.Equal(0.5, ellipse.RadiusRatio, 9);
        }

        [Fact]
        public void NCopy_CopiesACircleOfAnUnevenlyScaledReferenceFromAnXref()
        {
            WithXref(
                source =>
                {
                    DxfBlockTableRecord block = Block(
                        source,
                        "C",
                        new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0)
                    );
                    Add(
                        source,
                        new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { ScaleFactors = new GeoVector3(2, 1, 1) }
                    );
                },
                (document, session) =>
                {
                    Run(session, "NCOPY", P(100, 105), Enter, "0,0", "500,0");

                    DxfEllipse ellipse = Assert.Single(All<DxfEllipse>(document.ModelSpace));
                    Near(new GeoPoint3(600, 100, 0), ellipse.Center, 1E-9);
                    Assert.Equal(0.5, ellipse.RadiusRatio, 9);
                }
            );
        }

        // A drawing attached at (100, 100) as the external reference "ref", what draw puts in it.
        private static void WithXref(Action<CadDocument> draw, Action<CadDocument, CadCommandSession> then)
        {
            string folder = Path.Combine(Path.GetTempPath(), "ncopy-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument source = Metric();
                draw(source);
                File.WriteAllText(Path.Combine(folder, "ref.dxf"), source.Database.ToText());
                CadDocument document = CadDocument.From(
                    CadTemplate.CreateMetric(),
                    Path.Combine(folder, "host.dxf"),
                    true
                );
                DxfBlockTableRecord xref = document.Database.AttachXref("ref.dxf", "ref");
                var reference = new DxfBlockReference(new GeoPoint3(100, 100, 0), xref);
                document.ApplyEdit("attach", null, s => s.Append(document.ModelSpace, reference));
                then(document, Session(document));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // AutoCAD 2021: a pick anywhere on a MINSERT's cells copies the object where the first cell has it.
        [Fact]
        public void NCopy_TakesFromAnyCellOfAMinsert_TheCopyInTheFirst()
        {
            CadDocument document = Metric();
            Block(document, "M", Line(0, 0, 10, 0));
            CadCommandSession session = Session(document);
            Run(session, "MINSERT", "M", "0,0", "1", "1", "0", "3", "2", "30", "40");

            Run(session, "NCOPY", P(45, 60), Enter, "0,0", "0,500");

            // The block is inserted 25.4 as large, its units being inches.
            Assert.Equal(new[] { "0,500 254,500" }, AllEnds(document));
        }

        [Fact]
        public void NCopy_TakesTheNearestObject_NotTheSmallestBox()
        {
            CadDocument document = Blank();
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 100.0);
            DxfBlockTableRecord block = Block(document, "B", circle, Line(60, 60, 80, 95));
            Add(document, new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            double at = 100 * Math.Sqrt(0.5);

            Run(Session(document), "NCOPY", P(at, at), Enter, "0,0", "500,0");

            Assert.Single(All<DxfCircle>(document.ModelSpace));
            Assert.Empty(Lines(document));
        }

        // AutoCAD 2021, Bind: the dimension style DS of the reference comes as ref$0$DS and its arrow block NB as $0$NB.
        [Fact]
        public void NCopy_BindNamesTheDimensionStyleAndItsArrowBlock()
        {
            WithXref(
                source =>
                {
                    Block(source, "NB", Line(0, 0, 1, 1));
                    Run(
                        Session(source),
                        "DIMBLK",
                        "NB",
                        "-DIMSTYLE",
                        "S",
                        "DS",
                        "DIMLINEAR",
                        P(0, 20),
                        P(40, 20),
                        P(20, 30)
                    );
                },
                (document, session) =>
                {
                    Run(session, "NCOPY", "S", "B", P(120, 130), Enter, "0,0", "0,500");

                    DxfDimension copy = Assert.Single(All<DxfDimension>(document.ModelSpace));
                    Assert.Equal("ref$0$DS", copy.DimensionStyleName);
                    Assert.True(document.Database.BlockTable.Has("$0$NB"));
                    AssertReopens(document);
                }
            );
        }

        // AutoCAD 2021 prints "1 objects were invalid for COPY" before the count for an attribute picked.
        [Fact]
        public void NCopy_SaysWhatItLeavesOut()
        {
            CadDocument document = Metric();
            var definition = new DxfAttributeDefinition(new GeoPoint3(0, 20, 0), "X", "TAG", "Tag", null);
            DxfBlockTableRecord block = Block(document, "A", definition, Line(0, 0, 10, 0));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            Add(document, insert);
            var attribute = new DxfAttributeReference();
            attribute.SetAttributeFromBlock(definition, insert.BlockTransform);
            document.ApplyEdit("attribute", null, s => insert.AttributeCollection.AppendAttribute(attribute));
            CadCommandSession session = Session(document);

            Run(session, "NCOPY", P(5, 0), P(0, 20), Enter);

            Assert.True(session.History.Contains("1 objects were invalid for COPY"), string.Join("|", session.History));
            Assert.Contains("1 object(s) copied.", session.History);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NCopy_TakesNothingFromAFrozenOrOffLayer(bool frozen)
        {
            CadDocument document = Nested(out _);
            var layer = new DxfLayerTableRecord { Name = "HID" };
            document.Database.LayerTable.Add(layer);
            document.ApplyEdit("hide", null, s =>
            {
                document.Database.BlockTable["IN"].OfType<DxfLine>().Single().Layer = "HID";
                layer.IsFrozen = frozen;
                layer.IsOff = !frozen;
            });
            CadCommandSession session = Session(document);

            Run(session, "NCOPY", P(110, 105), Enter);

            Assert.Contains("No valid objects selected for NCOPY.", session.History);
            Assert.Empty(Lines(document));
        }

        [Fact]
        public void NCopy_TakesOnlyWhatAClipShows()
        {
            CadDocument document = Blank();
            DxfBlockTableRecord block = Block(document, "B", Line(0, 0, 10, 0), Line(50, 0, 60, 0));
            var insert = Add(document, new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            CadCommandSession session = Session(document);
            Run(session, "XCLIP", new[] { insert.Handle }, Enter, "N", "R", P(-5, -5), P(20, 5));

            Run(session, "NCOPY", P(55, 0), Enter);
            Assert.Contains("No valid objects selected for NCOPY.", session.History);

            Run(session, "NCOPY", P(5, 0), Enter, "0,0", "0,50");
            Assert.Equal(new[] { "0,50 10,50" }, AllEnds(document));
        }

        // BLOCKREPLACE ---------------------------------------------------------------------------------------------------

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BlockReplace_ReplacesAChangedDynamicReference(bool byPick)
        {
            CadDocument document = CadDocument.From(DynamicBlockDrawings.Door(out string handle), "door.dxf");
            CadMake.Run(
                document,
                "set_dynamic_property",
                new CadMakeArgs().Set("handles", new[] { handle }).Set("name", "Width").Set("value", "1100")
            );
            Block(document, "NEW", Line(0, 0, 0, 10));
            var insert = (DxfBlockReference)document.FindEntity(handle);
            Assert.StartsWith("*", insert.Name);
            CadCommandSession session = Session(document);

            if (byPick)
            {
                Run(session, "BLOCKREPLACE", "=", P(insert.Position.X + 500, insert.Position.Y));
                Assert.StartsWith("Select a block to replace DOOR", session.PromptText);
                Run(session, "NEW", "N");
            }
            else
            {
                Run(session, "BLOCKREPLACE", "DOOR", "NEW", "N");
            }

            Assert.Equal("NEW", insert.Name);
            Assert.Contains("1 block reference(s) replaced.", session.History);
            AssertReopens(document);
        }

        [Fact]
        public void BlockReplace_PurgesThoughNoReferenceIsFound()
        {
            CadDocument document = Blank();
            Block(document, "OLD", Line(0, 0, 10, 0));
            Block(document, "NEW", Line(0, 0, 0, 10));

            Run(Session(document), "BLOCKREPLACE", "OLD", "NEW", "Y");

            Assert.False(document.Database.BlockTable.Has("OLD"));
        }

        [Fact]
        public void BlockReplace_InTheBlockEditor()
        {
            CadDocument document = Blank();
            DxfBlockTableRecord old = Block(document, "OLD", Line(0, 0, 10, 0));
            Block(document, "NEW", Line(0, 0, 0, 10));
            Block(document, "HOST", new DxfBlockReference(new GeoPoint3(5, 5, 0), old));
            CadCommandSession session = Session(document);

            Run(session, "-BEDIT", "HOST", "BLOCKREPLACE", "OLD", "NEW", "N", "BCLOSE", "S");

            DxfBlockReference held = document
                .Database.BlockTable["HOST"]
                .OfType<DxfBlockReference>()
                .Single(r => !r.IsErased);
            Assert.Equal("NEW", held.Name);
        }

        // TCOUNT ---------------------------------------------------------------------------------------------------------

        [Fact]
        public void TCount_SelectOrder_KeepsThePicksAmongOtherObjects()
        {
            CadDocument document = Countable(out DxfDBText[] texts, out _);
            DxfLine line = Add(document, Line(0, 0, 10, 0));
            CadCommandSession session = Session(document);

            Run(session, "TCOUNT", new[] { texts[2].Handle }, new[] { line.Handle }, new[] { texts[0].Handle });
            Run(session, new[] { texts[1].Handle }, Enter, "S", "1,1", "O");

            Assert.Equal(new[] { "2", "3", "1" }, texts.Select(t => t.TextString).ToArray());
        }

        [Fact]
        public void TCount_SelectOrder_KeepsTheOrderOfASelectionMadeBefore()
        {
            CadDocument document = Countable(out DxfDBText[] texts, out _);
            document.Selection.Add(new[] { texts[2].Handle });
            document.Selection.Add(new[] { texts[0].Handle });
            document.Selection.Add(new[] { texts[1].Handle });

            Run(Session(document), "TCOUNT", "S", "1,1", "O");

            Assert.Equal(new[] { "2", "3", "1" }, texts.Select(t => t.TextString).ToArray());
        }

        [Fact]
        public void TCount_NumbersPastTwoThousandMillion()
        {
            CadDocument document = Countable(out DxfDBText[] texts, out _);

            Run(Session(document), "TCOUNT", texts.Select(t => t.Handle).ToArray(), Enter, "S", "2147483647,1", "O");

            Assert.Equal(new[] { "2147483647", "2147483648", "2147483649" }, texts.Select(t => t.TextString).ToArray());
        }

        // TORIENT --------------------------------------------------------------------------------------------------------

        // AutoCAD 2021: a text of the normal (0, 0, -1) is "1 object was not parallel to the current UCS." and stays.
        [Fact]
        public void TOrient_LeavesATextSeenFromBehind()
        {
            CadDocument document = Blank();
            DxfDBText behind = Text("Hello", 0, 0);
            behind.Normal = new GeoVector3(0, 0, -1);
            Add(document, behind);
            CadCommandSession session = Session(document);

            Run(session, "TORIENT", new[] { behind.Handle }, Enter);

            Assert.Contains("1 object was not parallel to the current UCS.", session.History);
            Assert.Contains("No valid objects selected.", session.History);
            Assert.False(session.IsRunning);
            Assert.Equal(0.0, behind.Rotation, 9);
        }

        // "Hello" 5 high turned over at (0, 0) turns about the middle of its words to stand about 16 to the left and 5 down.
        [Fact]
        public void TOrient_TurnsAboutTheMiddleOfTheWordsAsTheFontsDrawThem()
        {
            CadDocument document = Metric();
            DxfDBText over = Add(document, Text("Hello", 0, 0, Math.PI));

            Run(Session(document), "TORIENT", new[] { over.Handle }, Enter, Enter);

            Assert.InRange(over.Position.X, -25.0, -10.0);
            Assert.InRange(over.Position.Y, -6.0, -4.0);
        }

        // COPYM ----------------------------------------------------------------------------------------------------------

        [Fact]
        public void CopyM_DivideMakesTheNumberTyped()
        {
            CadDocument document = Blank();
            DxfLine line = Add(document, Line(0, 0, 10, 0));

            Run(Session(document), "COPYM", new[] { line.Handle }, Enter, "0,0", "D", "1,0", "20000", Enter);

            Assert.Equal(20001, Lines(document).Count);
        }
    }

    /// <summary>BLOCKREPLACE's look for a block that would hold itself, timed: it meets each block once.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class BlockReplaceSpeedTests
    {
        // 27 blocks, each placing the next twice: 134 million ways down and 27 blocks.
        [Fact]
        [Trait("Category", "Timing")]
        public void BlockReplace_MeetsEachNestedBlockOnce()
        {
            CadDocument document = Blank();
            var next = new DxfBlockTableRecord { Name = "L0" };
            document.Database.BlockTable.Add(next);
            next.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)));

            for (int i = 1; i <= 26; i++)
            {
                var block = new DxfBlockTableRecord { Name = "L" + i };
                document.Database.BlockTable.Add(block);
                block.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), next));
                block.AppendEntity(new DxfBlockReference(new GeoPoint3(1, 0, 0), next));
                next = block;
            }

            var other = new DxfBlockTableRecord { Name = "OTHER" };
            document.Database.BlockTable.Add(other);
            CadCommandSession session = Session(document);
            var clock = Stopwatch.StartNew();

            Run(session, "BLOCKREPLACE", "OTHER", "L26", "N");

            Assert.True(clock.ElapsedMilliseconds < 2000, clock.ElapsedMilliseconds + " ms");
        }
    }
}
