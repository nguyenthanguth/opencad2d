using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// NCOPY, FLATTEN, TCOUNT, TORIENT, BLOCKREPLACE, COPYM and BCOUNT, with the prompts and results measured in
    /// AutoCAD 2021's accoreconsole where its Express Tools run there. BLOCKREPLACE after its first prompt and BCOUNT's list
    /// are our own reading, not measured.
    /// </summary>
    public partial class ExpressToolsTests
    {
        private static T Add<T>(CadDocument document, T entity)
            where T : DxfEntity
        {
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, entity));
            return entity;
        }

        private static DxfLine Line(double x1, double y1, double x2, double y2, double z1 = 0, double z2 = 0) =>
            new DxfLine(new GeoPoint3(x1, y1, z1), new GeoPoint3(x2, y2, z2));

        private static DxfBlockTableRecord Block(CadDocument document, string name, params DxfEntity[] entities)
        {
            var block = new DxfBlockTableRecord { Name = name };
            document.Database.BlockTable.Add(block);

            foreach (DxfEntity entity in entities)
            {
                block.AppendEntity(entity);
            }

            return block;
        }

        private static DxfDBText Text(string words, double x, double y, double rotation = 0.0) =>
            new DxfDBText
            {
                TextString = words,
                Position = new GeoPoint3(x, y, 0),
                Height = 5.0,
                Rotation = rotation,
            };

        private static void Lock(CadDocument document, string layer, DxfEntity entity)
        {
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = layer });
            document.ApplyEdit("lock", null, s =>
            {
                entity.Layer = layer;
                s.Database.LayerTable[layer].IsLocked = true;
            });
        }

        private static List<DxfLine> Lines(CadDocument document) => All<DxfLine>(document.ModelSpace);

        // NCOPY ------------------------------------------------------------------------------------------------------

        // A line of the block IN, held by the block OUT: it stands from (105, 105) to (125, 105) in the drawing.
        private static CadDocument Nested(out DxfBlockReference top)
        {
            CadDocument document = Blank();
            DxfLine line = Line(0, 0, 10, 0);
            line.Color = DxfColor.ByBlock;
            DxfBlockTableRecord inner = Block(document, "IN", line);
            var held = new DxfBlockReference(new GeoPoint3(5, 5, 0), inner) { ScaleFactors = new GeoVector3(2, 2, 2) };
            var circle = new DxfCircle(new GeoPoint3(30, 0, 0), new GeoVector3(0, 0, 1), 3.0);
            DxfBlockTableRecord outer = Block(document, "OUT", held, circle);
            top = Add(document, new DxfBlockReference(new GeoPoint3(100, 100, 0), outer));
            return document;
        }

        [Fact]
        public void NCopy_CopiesNestedObjectsAsTheyStandAndMovesTheCopies()
        {
            CadDocument document = Nested(out _);
            CadCommandSession session = Session(document);

            Run(session, "NCOPY");
            Assert.Contains("Current setting: Insert", session.History);
            Assert.Equal("Select nested objects to copy or [Settings]:", session.PromptText);
            Run(session, P(110, 105), P(133, 100), Enter);
            Assert.Contains("1 found, 2 total", session.History);
            Assert.Contains("2 object(s) copied.", session.History);
            Assert.Equal("Specify base point or [Displacement/Multiple] <Displacement>:", session.PromptText);
            Run(session, "0,0", "0,50");

            Assert.False(session.IsRunning);
            DxfLine line = Assert.Single(Lines(document));
            Near(new GeoPoint3(105, 155, 0), line.StartPoint);
            Near(new GeoPoint3(125, 155, 0), line.EndPoint);
            Assert.True(line.Color.IsByBlock);
            Assert.Equal("0", line.Layer);
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Near(new GeoPoint3(130, 150, 0), circle.Center);
            AssertReopens(document);

            Assert.Equal("NCOPY", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Empty(Lines(document));
            Assert.Empty(All<DxfCircle>(document.ModelSpace));
        }

        [Fact]
        public void NCopy_MultipleAndDisplacement_AsCopyAsksThem()
        {
            CadDocument document = Nested(out _);
            CadCommandSession session = Session(document);

            Run(session, "NCOPY", P(110, 105), Enter, "M");
            Assert.Equal("Specify base point or [Displacement] <Displacement>:", session.PromptText);
            Run(session, "0,0", "0,10", "0,20", Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(2, Lines(document).Count);

            Run(session, "NCOPY", P(110, 105), Enter, "D", "0,30");
            Assert.False(session.IsRunning);
            Assert.Equal(3, Lines(document).Count);
            Assert.Contains(Lines(document), l => Math.Abs(l.StartPoint.Y - 135) < 1E-9);
        }

        [Fact]
        public void NCopy_TakesNothingFromASpaceAndNoSelectionMadeBefore()
        {
            CadDocument document = Nested(out DxfBlockReference top);
            Add(document, Line(0, 0, 50, 0));
            document.Selection.Set(new[] { top.Handle });
            CadCommandSession session = Session(document);

            Run(session, "NCOPY", P(25, 0), Enter);

            Assert.False(session.IsRunning);
            Assert.Contains("No valid objects selected for NCOPY.", session.History);
            Assert.Single(Lines(document));
        }

        [Fact]
        public void NCopy_TakesFromABlockOnALockedLayer()
        {
            CadDocument document = Nested(out DxfBlockReference top);
            Lock(document, "REF", top);
            CadCommandSession session = Session(document);

            Run(session, "NCOPY", P(110, 105), Enter, "0,0", "0,50");

            Assert.Single(Lines(document));
        }

        [Fact]
        public void NCopy_RunByARoutine_AndSettingsBindKept()
        {
            CadDocument document = Nested(out _);
            CadCommandSession session = Session(document);

            Run(session, "NCOPY", "S");
            Assert.Equal("Enter setting for copying nested objects [Insert/Bind] <Insert>:", session.PromptText);
            Run(session, "B", Enter, "NCOPY");
            Assert.Contains("Current setting: Bind", session.History);
        }

        // Both settings of NCOPY for an external reference: AutoCAD 2021 names a layer XL of the reference ref plain
        // under Insert and ref$0$XL under Bind.
        [Theory]
        [InlineData("I", "XL")]
        [InlineData("B", "ref$0$XL")]
        public void NCopy_FromAnExternalReference_NamesItsLayersAsTheSettingSays(string setting, string layer)
        {
            string folder = Path.Combine(Path.GetTempPath(), "ncopy-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                DxfDatabase source = CadTemplate.CreateMetric();
                source.LayerTable.Add(new DxfLayerTableRecord { Name = "XL" });
                source.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "XL" }
                );
                File.WriteAllText(Path.Combine(folder, "ref.dxf"), source.ToText());
                string host = Path.Combine(folder, "host.dxf");
                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), host, true);
                DxfBlockTableRecord xref = document.Database.AttachXref("ref.dxf", "ref");
                var reference = new DxfBlockReference(new GeoPoint3(100, 100, 0), xref);
                document.ApplyEdit("attach", null, s => s.Append(document.ModelSpace, reference));
                CadCommandSession session = Session(document);

                Run(session, "NCOPY", "S", setting, P(105, 100), Enter, "0,0", "0,50");

                DxfLine line = Assert.Single(Lines(document));
                Near(new GeoPoint3(100, 150, 0), line.StartPoint);
                Assert.Equal(layer, line.Layer);
                Assert.True(document.Database.LayerTable.Has(layer));
                AssertReopens(document);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // FLATTEN ----------------------------------------------------------------------------------------------------

        [Fact]
        public void Flatten_PutsLinesCirclesAndPointsOnThePlane_InOneStep()
        {
            CadDocument document = Blank();
            DxfLine line = Add(document, Line(0, 0, 10, 0, 3, 8));
            DxfCircle circle = Add(document, new DxfCircle(new GeoPoint3(30, 0, 7), new GeoVector3(0, 0, 1), 3.0));
            DxfDBPoint point = Add(document, new DxfDBPoint { Position = new GeoPoint3(5, 90, 6) });
            CadCommandSession session = Session(document);

            Run(session, "FLATTEN");
            Assert.Contains("Select objects to convert to 2d...", session.History);
            Run(session, new[] { line.Handle, circle.Handle, point.Handle }, Enter);
            Assert.Equal("Remove hidden lines? [Yes/No] <No>:", session.PromptText);
            Run(session, Enter);

            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(10, 0, 0), line.EndPoint);
            Near(new GeoPoint3(30, 0, 0), circle.Center);
            Near(new GeoPoint3(5, 90, 0), point.Position);
            AssertReopens(document);
            Assert.Equal("FLATTEN", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(8.0, Lines(document).Single().EndPoint.Z, 9);
        }

        // AutoCAD 2021: the circle of radius 10 at (0, 50) of the normal (0, 0.6, 0.8) is the ellipse about (0, -40) of
        // major radius 10 and ratio 0.8; the text at (30, 80) of that normal stands at (-30, -64), 4 high, turned by half a
        // turn, 1.25 times as wide.
        [Fact]
        public void Flatten_ProjectsTiltedCirclesAndTexts()
        {
            CadDocument document = Blank();
            var normal = new GeoVector3(0, 0.6, 0.8);
            var circle = new DxfCircle(new GeoPoint3(0, -40, 30), normal, 10.0);
            Add(document, circle);
            var text = new DxfDBText
            {
                TextString = "TILT",
                Height = 5.0,
                Normal = normal,
            };
            text.Position = new GeoPoint3(-30, -64, 48);
            Add(document, text);
            CadCommandSession session = Session(document);

            Run(session, "FLATTEN", new[] { circle.Handle, text.Handle }, Enter, Enter);

            DxfEllipse ellipse = Assert.Single(All<DxfEllipse>(document.ModelSpace));
            Near(new GeoPoint3(0, -40, 0), ellipse.Center, 1E-9);
            Assert.Equal(10.0, ellipse.MajorAxis.Length, 9);
            Assert.Equal(0.8, ellipse.RadiusRatio, 9);
            Assert.Equal(1.0, ellipse.Normal.Z, 9);
            DxfDBText flat = All<DxfDBText>(document.ModelSpace).Single();
            Near(new GeoPoint3(-30, -64, 0), flat.Position, 1E-9);
            Assert.Equal(4.0, flat.Height, 9);
            Assert.Equal(1.25, flat.WidthFactor, 9);
            Assert.Equal(Math.PI, flat.Rotation, 9);
            Assert.Equal(1.0, flat.Normal.Z, 9);
            AssertReopens(document);
        }

        // Every point of a tilted arc, seen from above, is on what it becomes.
        [Theory]
        [InlineData(0.6, 0.0, 0.8)]
        [InlineData(0.0, 0.6, -0.8)]
        [InlineData(1.0, 0.0, 0.0)]
        public void Flatten_KeepsWhatATiltedArcShowsFromAbove(double x, double y, double z)
        {
            CadDocument document = Blank();
            var arc = new DxfArc(new GeoPoint3(70, 50, 4), 10.0, 0.3, 2.9) { Normal = new GeoVector3(x, y, z) };
            Add(document, arc);
            GeoPoint3[] seen = Enumerable.Range(0, 9).Select(i => arc.GetPointAtDist(arc.Length * i / 8.0)).ToArray();
            CadCommandSession session = Session(document);

            Run(session, "FLATTEN", new[] { arc.Handle }, Enter, Enter);

            var flat = (DxfCurve)document.ModelSpace.Block.Single();

            foreach (GeoPoint3 point in seen)
            {
                var down = new GeoPoint3(point.X, point.Y, 0);
                Assert.True(
                    flat.GetClosestPointTo(down, false).DistanceTo(down) < 1E-6,
                    flat.GetType().Name + " " + down
                );
            }
        }

        [Fact]
        public void Flatten_DrawsABlockThatIsNotFlatByAFlatCopy_AndASecondRunChangesNothing()
        {
            CadDocument document = Blank();
            DxfBlockTableRecord block = Block(document, "D3", Line(0, 0, 10, 0, 0, 5));
            var insert = Add(document, new DxfBlockReference(new GeoPoint3(100, 60, 2), block));
            var mirrored = Add(document, new DxfBlockReference(new GeoPoint3(100, 100, 0), block));
            document.ApplyEdit("turn", null, s => mirrored.Normal = new GeoVector3(0, 0, -1));
            var poly = new DxfPolyline { Elevation = 4.0 };
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 1.0, 0, 0);
            poly.AddVertexAt(1, new GeoPoint2(20, 0), 0.0, 0, 0);
            poly.Normal = new GeoVector3(0, 0.6, 0.8);
            Add(document, poly);
            var words = Add(
                document,
                new DxfMText
                {
                    Contents = "m",
                    TextHeight = 5.0,
                    Location = new GeoPoint3(0, 20, 4),
                }
            );
            string[] handles = { insert.Handle, mirrored.Handle, poly.Handle, words.Handle };
            CadCommandSession session = Session(document);

            Run(session, "FLATTEN", handles, Enter, Enter);

            Assert.Equal("D3-flat-1", insert.Name);
            Assert.Equal("D3-flat-1", mirrored.Name);
            Near(new GeoPoint3(100, 60, 0), insert.Position, 1E-9);
            Near(new GeoPoint3(-100, 100, 0), mirrored.Position, 1E-9);
            Assert.Equal(1.0, mirrored.Normal.Z, 9);
            DxfLine held = document.Database.BlockTable["D3-flat-1"].OfType<DxfLine>().Single();
            Assert.Equal(0.0, held.EndPoint.Z, 9);
            Assert.Equal(5.0, block.OfType<DxfLine>().Single().EndPoint.Z, 9);
            Assert.Equal(0.0, words.Location.Z, 9);
            DxfPolyline flat = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(0.0, flat.Elevation, 9);
            Assert.Equal(1.0, flat.Normal.Z, 9);
            AssertReopens(document);

            string before = document.Database.ToText();
            string undo = document.NextUndo.Name;
            Run(session, "FLATTEN", All<DxfEntity>(document.ModelSpace).Select(e => e.Handle).ToArray(), Enter, Enter);
            Assert.Equal(before, document.Database.ToText());
            Assert.Equal(undo, document.NextUndo.Name);
        }

        [Fact]
        public void Flatten_TakesASelectionMadeBefore_LeavesLockedLayers_AndNeedsObjects()
        {
            CadDocument document = Blank();
            DxfLine free = Add(document, Line(0, 0, 10, 0, 3, 3));
            DxfLine locked = Add(document, Line(0, 5, 10, 5, 3, 3));
            Lock(document, "REF", locked);
            document.Selection.Set(new[] { free.Handle, locked.Handle });
            CadCommandSession session = Session(document);

            Run(session, "FLATTEN", Enter);

            Assert.Equal(0.0, free.StartPoint.Z, 9);
            Assert.Equal(3.0, locked.StartPoint.Z, 9);
            Assert.Contains("1 was on a locked layer.", session.History);

            Run(session, "FLATTEN", Enter);
            Assert.False(session.IsRunning);
        }

        // TCOUNT -----------------------------------------------------------------------------------------------------

        private static CadDocument Countable(out DxfDBText[] texts, out DxfMText words)
        {
            CadDocument document = Blank();
            texts = new[]
            {
                Add(document, Text("c", 0, 80)),
                Add(document, Text("a", 50, 90)),
                Add(document, Text("b", 20, 40)),
            };
            words = Add(
                document,
                new DxfMText
                {
                    Contents = "{\\C1;red} plain\\Ptwo",
                    TextHeight = 5.0,
                    Location = new GeoPoint3(80, 20, 0),
                }
            );
            return document;
        }

        private static string[] Handles(DxfEntity[] texts, DxfEntity words) =>
            texts.Concat(new[] { words }).Select(e => e.Handle).ToArray();

        [Fact]
        public void TCount_AsksAndOverwritesByY_EachParagraphTakingANumber()
        {
            CadDocument document = Countable(out DxfDBText[] texts, out DxfMText words);
            CadCommandSession session = Session(document);

            Run(session, "TCOUNT", Handles(texts, words), Enter);
            Assert.Equal("Sort selected objects by [X/Y/Select-order] <Select-order>:", session.PromptText);
            Run(session, "Y");
            Assert.Equal("Specify starting number and increment (Start,increment) <1,1>:", session.PromptText);
            Run(session, "1,1");
            Assert.Equal(
                "Placement of numbers in text [Overwrite/Prefix/Suffix/Find&replace] <Prefix>:",
                session.PromptText
            );
            Run(session, "O");

            Assert.Equal(new[] { "2", "1", "3" }, texts.Select(t => t.TextString).ToArray());
            Assert.Equal("4\\P5", words.Contents);
            Assert.Contains("4 objects modified.", session.History);
            Assert.Equal("TCOUNT", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal("c", All<DxfDBText>(document.ModelSpace)[0].TextString);
        }

        [Fact]
        public void TCount_PrefixByX_AndSuffixKeepTheFormatting()
        {
            CadDocument document = Countable(out DxfDBText[] texts, out DxfMText words);
            CadCommandSession session = Session(document);

            Run(session, "TCOUNT", Handles(texts, words), Enter, "X", "05,5", "P");

            Assert.Equal(new[] { "5 c", "15 a", "10 b" }, texts.Select(t => t.TextString).ToArray());
            Assert.Equal("20 {\\C1;red} plain\\P25 two", words.Contents);

            Run(session, "TCOUNT", new[] { words.Handle }, Enter, Enter, "7", "S");
            Assert.Equal("20 {\\C1;red} plain 7\\P25 two 12", words.Contents);
        }

        [Fact]
        public void TCount_FindAndReplace_CountsEveryObjectAndChangesTheOnesThatMatch()
        {
            CadDocument document = Countable(out DxfDBText[] texts, out DxfMText words);
            document.Selection.Set(new[] { texts[0].Handle, texts[1].Handle, texts[2].Handle });
            CadCommandSession session = Session(document);

            Run(session, "TCOUNT", "X", "1,1", "F", "a");

            // By X: c is 1, b 2, a 3.
            Assert.Equal(new[] { "c", "3", "b" }, texts.Select(t => t.TextString).ToArray());
            Assert.Contains("1 objects modified.", session.History);
        }

        [Fact]
        public void TCount_LeavesLockedLayersAndEndsWithNothingSelected()
        {
            CadDocument document = Countable(out DxfDBText[] texts, out _);
            Lock(document, "REF", texts[0]);
            CadCommandSession session = Session(document);

            Run(session, "TCOUNT", Enter);
            Assert.False(session.IsRunning);

            Run(session, "TCOUNT", new[] { texts[0].Handle, texts[1].Handle }, Enter, Enter, Enter, "O");

            Assert.Equal("c", texts[0].TextString);
            Assert.Equal("1", texts[1].TextString);
        }

        // TORIENT ----------------------------------------------------------------------------------------------------

        [Fact]
        public void TOrient_MostReadable_TurnsWhatReadsUpsideDown()
        {
            CadDocument document = Blank();
            DxfDBText over = Add(document, Text("Hello", 0, 0, Math.PI));
            DxfDBText upright = Add(document, Text("Ninety", 50, 0, Math.PI / 2));
            DxfDBText down = Add(document, Text("Down", 80, 0, 1.5 * Math.PI));
            CadCommandSession session = Session(document);

            Run(session, "TORIENT");
            Assert.Contains("Select TEXT, MTEXT, ATTDEF, or BLOCK inserts w/attributes...", session.History);
            Run(session, new[] { over.Handle, upright.Handle, down.Handle }, Enter);
            Assert.Equal("New absolute rotation <Most Readable>:", session.PromptText);
            Run(session, Enter);

            Assert.Equal(0.0, Math.IEEERemainder(over.Rotation, 2 * Math.PI), 9);
            Assert.Equal(Math.PI / 2, upright.Rotation, 9);
            Assert.Equal(Math.PI / 2, down.Rotation, 9);
            Assert.Contains("2 objects modified.", session.History);
            Assert.Equal("TORIENT", document.NextUndo.Name);
            Assert.True(document.Undo());
        }

        [Fact]
        public void TOrient_ToAnAngle_TurnsTheAttributesOfAReferenceNotTheReference()
        {
            CadDocument document = Blank();
            var definition = new DxfAttributeDefinition(new GeoPoint3(0, 5, 0), "X", "TAG", "Tag", null);
            DxfBlockTableRecord block = Block(document, "A", definition);
            var insert = new DxfBlockReference(new GeoPoint3(10, 10, 0), block);
            var attribute = new DxfAttributeReference();
            attribute.SetAttributeFromBlock(definition, GeoTransform3.Translation(new GeoVector3(10, 10, 0)));
            Add(document, insert);
            document.ApplyEdit("attribute", null, s => insert.AttributeCollection.AppendAttribute(attribute));
            DxfDBText locked = Add(document, Text("Locked", 40, 40, 1.0));
            Lock(document, "REF", locked);
            document.Selection.Set(new[] { insert.Handle, locked.Handle });
            CadCommandSession session = Session(document);

            Run(session, "TORIENT", "30");

            Assert.Equal(Math.PI / 6, insert.AttributeCollection.Cast<DxfAttributeReference>().Single().Rotation, 9);
            Assert.Equal(0.0, insert.Rotation, 9);
            Assert.Equal(1.0, locked.Rotation, 9);
            Assert.Contains("1 objects modified.", session.History);
        }

        [Fact]
        public void TOrient_WithNothingSelectedEnds()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "TORIENT", Enter);
            Assert.False(session.IsRunning);
        }

        // BLOCKREPLACE -----------------------------------------------------------------------------------------------

        private static CadDocument TwoBlocks(out DxfBlockReference first, out DxfBlockReference locked)
        {
            CadDocument document = Blank();
            DxfBlockTableRecord old = Block(document, "OLD", Line(0, 0, 10, 0));
            Block(document, "NEW", Line(0, 0, 0, 10));
            first = Add(document, new DxfBlockReference(new GeoPoint3(10, 10, 0), old) { Rotation = 0.5 });
            locked = Add(document, new DxfBlockReference(new GeoPoint3(50, 10, 0), old));
            Lock(document, "REF", locked);
            return document;
        }

        [Theory]
        [InlineData("BLOCKREPLACE")]
        [InlineData("-BLOCKREPLACE")]
        public void BlockReplace_ReplacesEveryReference_WhereItStands(string command)
        {
            CadDocument document = TwoBlocks(out DxfBlockReference first, out DxfBlockReference locked);
            CadCommandSession session = Session(document);

            Run(session, command);
            Assert.Equal("Select the block to be replaced or [?/= (select object)]:", session.PromptText);
            Run(session, "OLD");
            Assert.Equal("Select a block to replace OLD or [?/= (select object)]:", session.PromptText);
            Run(session, "NEW");
            Assert.Equal("Purge unused blocks? [Yes/No] <No>:", session.PromptText);
            Run(session, Enter);

            Assert.Equal("NEW", first.Name);
            Assert.Equal(0.5, first.Rotation, 9);
            Near(new GeoPoint3(10, 10, 0), first.Position);
            Assert.Equal("OLD", locked.Name);
            Assert.Contains("1 block reference(s) replaced.", session.History);
            AssertReopens(document);
            Assert.True(document.Undo());
            Assert.All(All<DxfBlockReference>(document.ModelSpace), r => Assert.Equal("OLD", r.Name));
        }

        [Fact]
        public void BlockReplace_ByPickAndList_PurgesAndRefusesItself()
        {
            CadDocument document = Blank();
            DxfBlockTableRecord old = Block(document, "OLD", Line(0, 0, 10, 0));
            DxfBlockTableRecord fresh = Block(document, "NEW", Line(0, 0, 0, 10));
            Add(document, new DxfBlockReference(new GeoPoint3(10, 10, 0), old));
            Add(document, new DxfBlockReference(new GeoPoint3(50, 50, 0), fresh));
            CadCommandSession session = Session(document);

            Run(session, "BLOCKREPLACE", "?", "=");
            Assert.Contains("NEW", session.History);
            Run(session, P(15, 10), "OLD");
            Assert.Contains("Block OLD references itself.", session.History);

            Run(session, "BLOCKREPLACE", "OLD", "NEW", "Y");
            Assert.False(document.Database.BlockTable.Has("OLD"));
        }

        [Fact]
        public void BlockReplace_EndsOnEnter()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "BLOCKREPLACE", Enter);
            Assert.False(session.IsRunning);
        }

        // COPYM ------------------------------------------------------------------------------------------------------

        private static double[] Heights(CadDocument document) =>
            Lines(document).Select(l => Math.Round(l.StartPoint.Y, 9)).OrderBy(y => y).ToArray();

        private static double[] Across(CadDocument document) =>
            Lines(document).Select(l => Math.Round(l.StartPoint.X, 9)).OrderBy(x => x).ToArray();

        // AutoCAD 2021: points at 10 and 20 from the base, Repeat twice, Undo once.
        [Fact]
        public void CopyM_PlacesRepeatsAndUndoes_AsOneStep()
        {
            CadDocument document = Blank();
            DxfLine line = Add(document, Line(0, 0, 10, 0));
            CadCommandSession session = Session(document);

            Run(session, "COPYM", new[] { line.Handle }, Enter);
            Assert.Equal("Base point:", session.PromptText);
            Run(session, "0,0");
            Assert.Equal("Second point or [Repeat/Divide/Measure/Undo] <exit>:", session.PromptText);
            Run(session, "0,10", "R", "R", "U", Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(new[] { 0.0, 10.0, 20.0 }, Heights(document));
            Assert.Equal("COPYM", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Single(Lines(document));
        }

        // AutoCAD 2021: Divide 30 into 3 gives 10, 20, 30; Measure 40 every 15 gives 15 and 30.
        [Theory]
        [InlineData("D", "30,0", "3", new[] { 0.0, 10.0, 20.0, 30.0 })]
        [InlineData("M", "40,0", "15", new[] { 0.0, 15.0, 30.0 })]
        public void CopyM_DividesAndMeasures(string option, string end, string number, double[] expected)
        {
            CadDocument document = Blank();
            DxfLine line = Add(document, Line(0, 0, 10, 0));
            document.Selection.Set(new[] { line.Handle });
            CadCommandSession session = Session(document);

            Run(session, "COPYM", "0,0", option, end, number, Enter);

            Assert.Equal(expected, Across(document));
        }

        [Fact]
        public void CopyM_LeavesLockedObjectsAndEndsWithNothing()
        {
            CadDocument document = Blank();
            DxfLine locked = Add(document, Line(0, 0, 10, 0));
            Lock(document, "REF", locked);
            CadCommandSession session = Session(document);

            Run(session, "COPYM", new[] { locked.Handle }, Enter);

            Assert.False(session.IsRunning);
            Assert.Single(Lines(document));
        }

        // BCOUNT -----------------------------------------------------------------------------------------------------

        [Fact]
        public void BCount_CountsTheReferencesSelectedOrAll()
        {
            CadDocument document = TwoBlocks(out DxfBlockReference first, out _);
            Add(document, new DxfBlockReference(new GeoPoint3(0, 0, 0), document.Database.BlockTable["NEW"]));
            CadCommandSession session = Session(document);

            Run(session, "BCOUNT");
            Assert.Contains("Press Enter to select all or...", session.History);
            Run(session, Enter);
            Assert.Contains("NEW.....1", session.History);
            Assert.Contains("OLD.....2", session.History);

            document.Selection.Set(new[] { first.Handle });
            string before = document.Database.ToText();
            Run(session, "BCOUNT");
            Assert.False(session.IsRunning);
            Assert.Contains("OLD.....1", session.History);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void BCount_SaysWhenThereIsNoBlock()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "BCOUNT", Enter);
            Assert.Contains("No blocks found.", session.History);
        }

        // AutoLISP and the block editor -------------------------------------------------------------------------------

        [Fact]
        public void EachCommandRunsFromAutoLisp()
        {
            CadDocument nested = Nested(out _);
            Run(Session(nested), "(command \"NCOPY\" \"110,105\" \"\" \"0,0\" \"0,50\")");
            Assert.Single(Lines(nested));

            CadDocument flat = Blank();
            DxfLine high = Add(flat, Line(0, 0, 10, 0, 3, 8));
            Run(Session(flat), "(command \"FLATTEN\" \"all\" \"\" \"\")");
            Assert.Equal(0.0, high.EndPoint.Z, 9);

            CadDocument counted = Countable(out DxfDBText[] texts, out _);
            Run(Session(counted), "(command \"TCOUNT\" \"all\" \"\" \"X\" \"1,1\" \"O\")");
            Assert.Equal(new[] { "1", "3", "2" }, texts.Select(t => t.TextString).ToArray());

            CadDocument turned = Blank();
            DxfDBText over = Add(turned, Text("Hello", 0, 0, Math.PI));
            Run(Session(turned), "(command \"TORIENT\" \"all\" \"\" \"\")");
            Assert.Equal(0.0, Math.IEEERemainder(over.Rotation, 2 * Math.PI), 9);

            CadDocument replaced = TwoBlocks(out DxfBlockReference first, out _);
            Run(Session(replaced), "(command \"-BLOCKREPLACE\" \"OLD\" \"NEW\" \"N\")");
            Assert.Equal("NEW", first.Name);

            CadDocument copied = Blank();
            Add(copied, Line(0, 0, 10, 0));
            Run(Session(copied), "(command \"COPYM\" \"all\" \"\" \"0,0\" \"0,10\" \"0,20\" \"\")");
            Assert.Equal(new[] { 0.0, 10.0, 20.0 }, Heights(copied));

            CadCommandSession counting = Session(TwoBlocks(out _, out _));
            Run(counting, "(command \"BCOUNT\" \"all\" \"\")");
            Assert.Contains("OLD.....2", counting.History);
            Assert.False(counting.IsRunning);
        }

        [Fact]
        public void TheCommandsWorkInTheBlockEditor()
        {
            CadDocument document = Blank();
            DxfBlockTableRecord block = Block(document, "B", Line(0, 0, 10, 0, 3, 3), Text("a", 0, 20, Math.PI));
            Add(document, new DxfBlockReference(new GeoPoint3(100, 100, 0), block));
            CadCommandSession session = Session(document);

            Run(session, "-BEDIT", "B");
            Run(session, "(command \"FLATTEN\" \"all\" \"\" \"\")");
            Run(session, "(command \"TORIENT\" \"all\" \"\" \"\")");
            Run(session, "(command \"TCOUNT\" \"all\" \"\" \"X\" \"1,1\" \"O\")");
            Run(session, "(command \"COPYM\" \"5,0\" \"\" \"0,0\" \"0,7\" \"\")");
            Run(session, "BCLOSE", "S");

            DxfBlockTableRecord saved = document.Database.BlockTable["B"];
            Assert.Equal(
                new[] { 0.0, 7.0 },
                saved
                    .OfType<DxfLine>()
                    .Where(l => !l.IsErased)
                    .Select(l => Math.Round(l.StartPoint.Y, 9))
                    .OrderBy(y => y)
            );
            Assert.All(saved.OfType<DxfLine>(), l => Assert.Equal(0.0, l.StartPoint.Z, 9));
            DxfDBText text = saved.OfType<DxfDBText>().Single();
            Assert.Equal("1", text.TextString);
            Assert.Equal(0.0, Math.IEEERemainder(text.Rotation, 2 * Math.PI), 9);
        }
    }
}
