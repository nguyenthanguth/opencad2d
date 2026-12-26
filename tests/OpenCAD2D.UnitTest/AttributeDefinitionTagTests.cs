using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An attribute definition of a space is drawn by its tag, as AutoCAD 2021's (probed in its console): a constant, an
    /// invisible, an empty one and one that holds a field too, the tag's text codes read.
    /// </summary>
    public class AttributeDefinitionTagTests
    {
        private static DxfAttributeDefinition Definition(
            string tag,
            string value,
            double y = 0,
            bool constant = false
        ) =>
            new DxfAttributeDefinition
            {
                Tag = tag,
                Prompt = "p",
                TextString = value,
                Position = new GeoPoint3(0, y, 0),
                Height = 10,
                Constant = constant,
            };

        private static CadDocument With(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "attdef.dxf");
        }

        private static string[] Words(CadDocument document, CadSpace space = null) =>
            document
                .GetDisplay(space ?? document.ModelSpace)
                .Items.OfType<DisplayText2>()
                .Select(t => t.Text)
                .ToArray();

        [Theory]
        [InlineData("TAG", "val", false, false)]
        [InlineData("TAG", "", false, false)]
        [InlineData("TAG", "val", true, false)]
        [InlineData("TAG", "val", false, true)]
        [InlineData("lowTag", "val", false, false)]
        public void ADefinitionOfModelSpace_IsDrawnByItsTag(string tag, string value, bool constant, bool invisible)
        {
            DxfAttributeDefinition definition = Definition(tag, value, constant: constant);
            definition.Invisible = invisible;
            CadDocument document = With(definition);

            Assert.Equal(new[] { tag }, Words(document));
        }

        [Fact]
        public void TheTagsTextCodesAreRead() =>
            Assert.Equal(new[] { "\u2205AB" }, Words(With(Definition("%%cAB", "v"))));

        [Fact]
        public void TwoDefinitionsOfOneDefaultAndTwoTags_EachShowsItsOwn() =>
            Assert.Equal(
                new[] { "ONE", "TWO" },
                Words(With(Definition("ONE", "val"), Definition("TWO", "val", 20))).OrderBy(w => w).ToArray()
            );

        [Fact]
        public void ADefinitionOfPaperSpace_AndOneSeenThroughAViewport_AreDrawnByTheirTags()
        {
            CadDocument document = With(Definition("MODELTAG", "val"));
            CadSpace paper = document.Spaces.First(s => !s.IsModel);
            paper.Block.AppendEntity(Definition("PAPERTAG", "val", 40));

            // The layout's own viewport first, then one that looks at model space.
            paper.Block.AppendEntity(
                new DxfViewport
                {
                    CenterPoint = new GeoPoint3(100, 100, 0),
                    Width = 400,
                    Height = 400,
                }
            );
            paper.Block.AppendEntity(
                new DxfViewport
                {
                    CenterPoint = new GeoPoint3(100, 100, 0),
                    Width = 200,
                    Height = 200,
                    ViewCenter = new GeoPoint2(0, 0),
                    ViewHeight = 200,
                }
            );
            paper.Block.OfType<DxfViewport>().Last().On = true;

            string[] words = Words(document, paper);

            Assert.Contains("PAPERTAG", words);
            // Model space is drawn inside the viewport's own list.
            string[] seen = document
                .GetDisplay(paper)
                .Items.OfType<DisplayViewport2>()
                .SelectMany(v => v.Model.Items.OfType<DisplayText2>())
                .Select(t => t.Text)
                .ToArray();
            Assert.Equal(new[] { "MODELTAG" }, seen);
            Assert.DoesNotContain("val", words);
        }

        [Fact]
        public void AnInsert_ShowsAConstantDefinitionByItsValue_AndNoOther()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(Definition("CONSTTAG", "fixed", constant: true));
            block.AppendEntity(Definition("VARTAG", "val", 20));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            CadDocument document = CadDocument.From(database, "b.dxf");

            Assert.Equal(new[] { "fixed" }, Words(document));
        }

        [Fact]
        public void TheBlockEditor_ShowsTheDefinitionsByTheirTags()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(Definition("CONSTTAG", "fixed", constant: true));
            block.AppendEntity(Definition("VARTAG", "val", 20));
            CadDocument document = CadDocument.From(database, "b.dxf");

            Assert.True(document.OpenBlockEditor("B").Succeeded);

            Assert.Equal(
                new[] { "CONSTTAG", "VARTAG" },
                Words(document, document.CurrentSpace).OrderBy(w => w).ToArray()
            );
        }

        [Fact]
        public void RefEditWithTheDefinitionsDisplayed_ShowsThemByTheirTags()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(Definition("VARTAG", "val"));
            var insert = new DxfBlockReference(new GeoPoint3(100, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(database, "b.dxf");
            document.RefEditAttributeDefinitions = true;

            Assert.True(document.OpenRefEdit(new[] { insert.Handle }, null).Succeeded);

            Assert.Equal(new[] { "VARTAG" }, Words(document));
        }

        [Fact]
        public void ADefinitionThatHoldsAField_IsDrawnByItsTag()
        {
            CadDocument document = With(Definition("TAG", "x"));
            CadCommandSession session = Session(document);
            string handle = document.ModelSpace.Block.First().Handle;
            document.ModelSpace.Block.OfType<DxfAttributeDefinition>().First().Invisible = false;
            Run(session, "ERASE", new[] { handle }, Enter);
            Run(session, "-ATTDEF", Enter, "FTAG", "p", "%<\\AcExpr 12345+1>%", "0,0", "10", "0");

            Assert.Equal(new[] { "FTAG" }, Words(document));
        }

        /// <summary>How often the mark AutoCAD draws a definition's tag by stands in the drawing's DXF, with its value.</summary>
        private static int Marks(CadDocument document)
        {
            using (var stream = new MemoryStream())
            {
                document.Database.Save(stream);
                string[] lines = Encoding.UTF8.GetString(stream.ToArray()).Split('\n').Select(l => l.Trim()).ToArray();
                return Enumerable
                    .Range(0, lines.Length - 8)
                    .Count(i =>
                        lines[i] == "6"
                        && lines[i + 1] == "ACFD_FIELDTEXT_ATTDEF"
                        && lines[i + 4] == "90"
                        && lines[i + 5] == "1"
                        && lines[i + 6] == "91"
                        && lines[i + 7] == "1"
                        && Array.IndexOf(lines, "ACFD_FIELDTEXT_CHECKSUM", i) > i
                    );
            }
        }

        [Fact]
        public void ADefinitionThatTakesAField_IsMarkedAsAutoCADsAndStaysSoThroughAnUpdateAndTheFiles()
        {
            CadDocument document = With(new DxfDBText { TextString = "SEED", Height = 10 });
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "FTAG", "p", "%<\\AcExpr 12345+1>%", "0,0", "10", "0");
            DxfAttributeDefinition definition = document.ModelSpace.Block.OfType<DxfAttributeDefinition>().Single();

            Assert.Equal("12346", definition.TextString);
            Assert.Equal(1, Marks(document));
            Run(session, "UPDATEFIELD", new[] { definition.Handle }, Enter);
            Assert.Equal(1, Marks(document));

            foreach (string extension in new[] { ".dxf", ".dwg" })
            {
                string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + extension);

                try
                {
                    document.SaveAs(path);
                    CadDocument read = CadDocument.Open(path);
                    Assert.Equal(1, Marks(read));
                    Assert.Contains("FTAG", Words(read));
                }
                finally
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public void ADefinitionWhoseFieldHasNoMark_IsDrawnByItsValue()
        {
            CadDocument document = With(Definition("FTAG", "12346"));
            DxfAttributeDefinition definition = document.ModelSpace.Block.OfType<DxfAttributeDefinition>().Single();
            definition.SetField(new DxfField("%<\\AcExpr 12345+1>%", true));

            Assert.Equal(new[] { "12346" }, Words(document));
            Run(Session(document), "UPDATEFIELD", new[] { definition.Handle }, Enter);
            Assert.Equal(0, Marks(document));
            Assert.Equal(new[] { "12346" }, Words(document));
        }

        [Fact]
        public void ADefinitionOfSeveralLines_IsDrawnAndMeasuredByItsTagOnOne()
        {
            CadDocument document = With(new DxfDBText { TextString = "MLTAG", Height = 10 });
            Run(Session(document), "-ATTDEF", "M", Enter, "MLTAG", "p", "first", "second", Enter, "0,0", "100,-30");
            DxfAttributeDefinition definition = document.ModelSpace.Block.OfType<DxfAttributeDefinition>().Single();

            Assert.True(definition.IsMTextAttributeDefinition);
            Assert.Equal(new[] { "MLTAG", "MLTAG" }, Words(document));
            double tag = document.TextWidth(document.ModelSpace.Block.OfType<DxfDBText>().First());
            Assert.Equal(tag * definition.Height / 10.0, document.TextWidth(definition), 6);
        }

        [Fact]
        public void AnEmptyDefault_IsPickedByTheTagsBox()
        {
            CadDocument document = With(Definition("WWWWWWWW", ""));
            DxfEntity definition = document.ModelSpace.Block.First();

            Assert.True(CadBoundaryFinder.CoarseTextBox(definition, out DisplayBox box));
            Assert.True(box.MaxX > 40);
        }

        [Fact]
        public void TheWidthOfADefinition_IsThatOfItsTag()
        {
            CadDocument document = With(
                Definition("WWWWWWWW", "i"),
                new DxfDBText { TextString = "WWWWWWWW", Height = 10 }
            );
            DxfDBText[] texts = document.ModelSpace.Block.OfType<DxfDBText>().ToArray();

            Assert.Equal(document.TextWidth(texts[1]), document.TextWidth(texts[0]), 9);
        }

        [Fact]
        public void JustifyTextFit_PutsADefinitionsSecondPointAtTheEndOfItsTag()
        {
            var text = new DxfDBText
            {
                TextString = "WWWWWWWW",
                Height = 10,
                Position = new GeoPoint3(0, 40, 0),
            };
            CadDocument document = With(Definition("WWWWWWWW", "i"), text);
            CadCommandSession session = Session(document);
            string[] handles = document.ModelSpace.Block.OfType<DxfDBText>().Select(t => t.Handle).ToArray();

            Run(session, "JUSTIFYTEXT", handles, Enter, "Fit");

            DxfDBText[] texts = document.ModelSpace.Block.OfType<DxfDBText>().ToArray();
            Assert.Equal(texts[1].AlignmentPoint.X, texts[0].AlignmentPoint.X, 6);
            Assert.Equal(texts[1].WidthFactor, texts[0].WidthFactor, 6);
            Assert.Equal("i", texts[0].TextString);
        }

        // A drawing whose Standard is the shipped opencad2d.shx, so that the library measures and fits its words.
        private static CadDocument InShx(bool fontPathSet = false, params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable["Standard"].FileName = "opencad2d.shx";

            if (fontPathSet)
            {
                database.FontSearchPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fonts");
            }

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "shx.dxf");
        }

        private static DxfAttributeDefinition Made(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfAttributeDefinition>().Single();

        // -ATTDEF, the tag WWWWWWWW and the default i, 10 high, Fit or Align from (0, 0) to (200, 0).
        private static CadDocument Spanned(string justify, bool fontPathSet = false)
        {
            CadDocument document = InShx(fontPathSet);
            string[] tail = justify == "F" ? new[] { "0,0", "200,0", "10" } : new[] { "0,0", "200,0" };
            var typed = new object[] { "-ATTDEF", Enter, "WWWWWWWW", "p", "i", "J", justify }
                .Concat(tail)
                .ToArray();
            Run(Session(document), typed);
            return document;
        }

        // Numbers as AutoCAD 2021 fits the tag in opencad2d.shx (accoreconsole).
        [Theory]
        [InlineData("F", false, 10.0, 2.2989)]
        [InlineData("A", false, 22.9885, 1.0)]
        [InlineData("F", true, 10.0, 2.2989)]
        [InlineData("A", true, 22.9885, 1.0)]
        public void AnAlignedOrFittedDefinition_IsFittedByItsTag_AndOnce(
            string justify,
            bool fontPathSet,
            double height,
            double widthFactor
        )
        {
            CadDocument document = Spanned(justify, fontPathSet);
            DxfAttributeDefinition definition = Made(document);
            Assert.Equal(height, definition.Height, 4);
            Assert.Equal(widthFactor, definition.WidthFactor, 4);
            Assert.Equal("i", definition.TextString);
            string written = document.Database.ToText();

            CadCommands.RealignMade(document, definition);
            CadCommands.RealignMade(document, definition);

            Assert.Equal(written, document.Database.ToText());
        }

        [Theory]
        [InlineData(DxfAttachmentPoint.BaseFit)]
        [InlineData(DxfAttachmentPoint.BaseAlign)]
        public void ADefinitionNoFontMeasures_IsFittedByTheDisplaysWidthOfItsTag_AndOnce(DxfAttachmentPoint justify)
        {
            DxfAttributeDefinition definition = Definition("WWWWWWWW", "i");
            CadDocument document = With(definition);
            EditingDrawings.NoFont(document);
            definition.Justify = justify;
            definition.Position = new GeoPoint3(0, 0, 0);
            definition.AlignmentPoint = new GeoPoint3(200, 0, 0);

            CadCommands.RealignMade(document, definition);
            CadCommands.RealignMade(document, definition);

            // 8 letters, 0.6 of the height each: 48 wide at 10 high, to fill 200.
            bool fit = justify == DxfAttachmentPoint.BaseFit;
            Assert.Equal(fit ? 200.0 / 48.0 : 1.0, definition.WidthFactor, 6);
            Assert.Equal(fit ? 10.0 : 10.0 * 200.0 / 48.0, definition.Height, 6);
        }

        [Fact]
        public void AVerticalShxDefinitionSetToFit_KeepsItsWidthFactorWhenChanged()
        {
            using var folder = new FontFolder();
            folder.Write("vert.shx", VerticalFont());
            var database = new DxfDatabase("AC1032") { FontSearchPath = folder.FullPath };
            database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "V",
                    FileName = "vert.shx",
                    IsVertical = true,
                }
            );
            DxfAttributeDefinition definition = Definition("AA", "A");
            definition.TextStyleName = "V";
            database.ModelSpace.AppendEntity(definition);
            CadDocument document = CadDocument.From(database, "v.dxf");
            document.Fonts = new CadFonts(new[] { folder.FullPath }, null, null, f => f == "Arial");
            definition.Justify = DxfAttachmentPoint.BaseFit;
            definition.AlignmentPoint = new GeoPoint3(100, 0, 0);

            // The library does not fit a vertical text, and its column is no shorter for a width factor: a change leaves it.
            definition.WidthFactor = 2.0;
            CadCommands.RealignMade(document, definition);
            CadCommands.RealignMade(document, definition);

            Assert.Equal(2.0, definition.WidthFactor, 6);
            Assert.Equal(10.0, definition.Height, 6);
        }

        // A unifont of two orientations, 6 above and 2 below, its A two strokes 4 wide and 6 high.
        private static byte[] VerticalFont()
        {
            var bytes = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 unifont 1.0\r\n\x1A"));

            void Word(int value)
            {
                bytes.Add((byte)(value & 0xFF));
                bytes.Add((byte)(value >> 8));
            }

            byte[] info = Encoding.ASCII.GetBytes("VERT\0").Concat(new byte[] { 6, 2, 2, 0, 0, 0 }).ToArray();
            byte[] record =
            {
                (byte)'n',
                0,
                2,
                14,
                8,
                0xFE,
                0xFA,
                1,
                8,
                0,
                2,
                8,
                2,
                4,
                8,
                2,
                0xFC,
                8,
                0,
                0xFE,
                2,
                8,
                2,
                0,
                14,
                8,
                0xFC,
                0xFD,
                0,
            };
            Word(2);
            Word(0);
            Word(info.Length);
            bytes.AddRange(info);
            Word('A');
            Word(record.Length);
            bytes.AddRange(record);
            return bytes.ToArray();
        }

        [Fact]
        public void PuttingTheDefaultByActiveX_LeavesAFittedDefinitionFittedToItsTag()
        {
            CadDocument document = Spanned("F");
            CadCommandSession session = Session(document);
            LispEntityTests.Value(session, "(vl-load-com)");
            LispEntityTests.Value(session, "(setq o (vlax-ename->vla-object (entlast)))");

            Assert.Equal("nil", LispEntityTests.Value(session, "(vla-put-TextString o \"ii\")"));

            Assert.Equal("ii", Made(document).TextString);
            Assert.Equal(2.2989, Made(document).WidthFactor, 4);

            LispEntityTests.Value(session, "(vla-put-Height o 20.0)");

            Assert.Equal(20.0, Made(document).Height, 6);
            Assert.Equal(1.1494, Made(document).WidthFactor, 4);
        }

        // Group 1 "a^Jb" is read with a line break, which the setter of the words refuses: it cannot be put back once the tag is in.
        [Theory]
        [InlineData("F", "0,0", "200,0", "10")]
        [InlineData("MC", "0,0", "10", "0")]
        public void ADefaultReadWithALineBreak_IsKeptWhenTheHeightIsPut(string justify, params string[] tail)
        {
            CadDocument made = InShx();
            Run(
                Session(made),
                new object[] { "-ATTDEF", Enter, "WWWWWWWW", "p", "QZQ", "J", justify }
                    .Concat(tail)
                    .ToArray()
            );
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(made.Database.ToText().Replace("QZQ", "a^Jb")),
                "break.dxf"
            );
            string value = Made(document).TextString;
            Assert.Contains("\n", value);
            CadCommandSession session = Session(document);
            LispEntityTests.Value(session, "(vl-load-com)");

            Assert.Equal(
                "nil",
                LispEntityTests.Value(session, "(vla-put-Height (vlax-ename->vla-object (entlast)) 20.0)")
            );

            Assert.Equal(20.0, Made(document).Height, 6);
            Assert.Equal(value, Made(document).TextString);
        }

        // vla-put-TextString, vla-put-Height and entmod on a definition held by its middle: it stays where its tag puts it.
        [Theory]
        [InlineData("(vla-put-TextString (vlax-ename->vla-object (entlast)) \"ii\")")]
        [InlineData("(vla-put-Height (vlax-ename->vla-object (entlast)) 20.0)")]
        [InlineData("(entmod (subst (cons 1 \"ii\") (assoc 1 (entget (entlast))) (entget (entlast))))")]
        public void AChangeByLisp_LeavesACentredDefinitionAboutItsTag(string form)
        {
            CadDocument document = InShx();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "WWWWWWWW", "p", "i", "J", "MC", "0,0", "10", "0");
            LispEntityTests.Value(session, "(vl-load-com)");
            double before = Made(document).Position.X;
            double height = Made(document).Height;

            LispEntityTests.Value(session, form);

            // 87 wide at 10 high, so that it starts 43.7 left of the point it is held by.
            Assert.Equal(before * Made(document).Height / height, Made(document).Position.X, 3);
            Assert.True(before < -40.0, "made at " + before);
        }

        [Fact]
        public void TheDraggedPictureOfABlock_ShowsAConstantDefinitionByItsValue()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(Definition("CONSTTAG", "fixed", constant: true));
            block.AppendEntity(Definition("VARTAG", "val", 20));
            CadDocument document = CadDocument.From(database, "b.dxf");

            string[] words = CadBlockDrag.ItemsOf(document, "B").OfType<DisplayText2>().Select(t => t.Text).ToArray();

            Assert.Equal(new[] { "fixed" }, words);
        }

        [Fact]
        public void AnOffLayerConstantDefinitionInAnInsert_IsBoundedByItsValue()
        {
            var database = new DxfDatabase("AC1027")
            {
                FontSearchPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fonts"),
            };
            database.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "OFF" });
            database.LayerTable["OFF"].IsOff = true;
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            DxfAttributeDefinition definition = Definition(new string('W', 30), "abc", constant: true);
            definition.Layer = "OFF";
            block.AppendEntity(definition);
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            CadDocument document = CadDocument.From(database, "off.dxf");

            DisplayBox box = CadZoom.ObjectsExtents(document, document.ModelSpace);

            Assert.True(box.MaxX > 5.0 && box.MaxX < 40.0, "reaches " + box.MaxX);
        }

        [Fact]
        public void ATagChanged_ShowsAndFitsTheNewOne_AndUndoAndRedoGoWithIt()
        {
            CadDocument document = Spanned("F");
            CadCommandSession session = Session(document);
            string handle = Made(document).Handle;

            Run(session, "CHANGE", new[] { handle }, Enter, Enter, Enter, Enter, Enter, "WWWW", Enter, Enter, Enter);

            Assert.Equal(new[] { "WWWW" }, Words(document));
            double changed = Made(document).WidthFactor;
            Assert.Equal(2.0, changed / 2.2989, 1);

            Assert.True(document.Undo());
            Assert.Equal(new[] { "WWWWWWWW" }, Words(document));
            Assert.Equal(2.2989, Made(document).WidthFactor, 4);

            Assert.True(document.Redo());
            Assert.Equal(new[] { "WWWW" }, Words(document));
            Assert.Equal(changed, Made(document).WidthFactor, 6);
        }

        [Fact]
        public void LispTextBoxAndBoundingBox_MeasureTheTag()
        {
            CadDocument document = With(
                Definition("WWWWWWWW", "i"),
                new DxfDBText { TextString = "WWWWWWWW", Height = 10 }
            );
            var results = new List<double>();

            foreach (DxfDBText text in document.ModelSpace.Block.OfType<DxfDBText>())
            {
                Assert.True(
                    Lisp.LispActiveX.TryMeasureTextLocalBox(document, text, out GeoAabb3 box, out _, out _, out _)
                );
                results.Add(box.Max.X - box.Min.X);
            }

            Assert.Equal(results[1], results[0], 9);
        }
    }
}
