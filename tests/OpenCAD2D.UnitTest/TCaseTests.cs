using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TCASE, the Express Tools command: the case of texts, attributes and dimension words, by the rules of AutoCAD 2021's
    /// tcaseSup.lsp. Toggle turns every letter over, where AutoCAD's turns only A to Z down and everything else up.
    /// </summary>
    public class TCaseTests
    {
        private static DxfDBText Text(CadDocument document, string words)
        {
            var text = new DxfDBText
            {
                TextString = words,
                Position = new GeoPoint3(0, 0, 0),
                Height = 5.0,
            };
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, text));
            return text;
        }

        private static DxfMText MText(CadDocument document, string contents)
        {
            var text = new DxfMText { Contents = contents, Height = 5.0 };
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, text));
            return text;
        }

        [Theory]
        [InlineData("Upper", "hELLO wORLD. next one", "HELLO WORLD. NEXT ONE")]
        [InlineData("Lower", "HeLLo WORLD. Next", "hello world. next")]
        [InlineData("Sentence", "hELLO wORLD.  next ONE. 3.5mm", "Hello world.  Next one. 3.5mm")]
        [InlineData("Title", "hELLO wORLD (abc) x.y", "Hello World (abc) X.y")]
        [InlineData("G", "Hello World", "hELLO wORLD")]
        public void TCase_ChangesTextInEachCase(string option, string before, string after)
        {
            CadDocument document = Blank();
            DxfDBText text = Text(document, before);
            CadCommandSession session = Session(document);

            Run(session, "TCASE", new[] { text.Handle }, Enter, option);

            Assert.Equal(after, text.TextString);
        }

        // Vietnamese letters keep their marks in every direction.
        [Theory]
        [InlineData("Upper", "đường ống thoát nước", "ĐƯỜNG ỐNG THOÁT NƯỚC")]
        [InlineData("Lower", "ĐƯỜNG ỐNG", "đường ống")]
        [InlineData("Title", "ĐƯỜNG ỐNG", "Đường Ống")]
        [InlineData("G", "Đường", "đƯỜNG")]
        public void TCase_KeepsVietnameseMarks(string option, string before, string after)
        {
            CadDocument document = Blank();
            DxfDBText text = Text(document, before);

            Run(Session(document), "TCASE", new[] { text.Handle }, Enter, option);

            Assert.Equal(after, text.TextString);
        }

        [Theory]
        [InlineData("Upper", @"{\fArial|b0;ab\Pc\S1^x;d} \C1;e\~f", @"{\fArial|b0;AB\PC\S1^X;D} \C1;E\~F")]
        [InlineData("Title", @"\H2x;ONE\PTWO {\LTHREE}", @"\H2x;One\PTwo {\LThree}")]
        [InlineData("Sentence", @"ONE.\PTWO", @"One.\PTwo")]
        public void TCase_LeavesMTextCodes(string option, string before, string after)
        {
            CadDocument document = Blank();
            DxfMText text = MText(document, before);

            Run(Session(document), "TCASE", new[] { text.Handle }, Enter, option);

            Assert.Equal(after, text.Contents);
        }

        [Fact]
        public void TCase_LeavesTextControlCodes()
        {
            CadDocument document = Blank();
            DxfDBText text = Text(document, "%%uheading%%u %%c20 %%d");

            Run(Session(document), "TCASE", new[] { text.Handle }, Enter, "Title");

            Assert.Equal("%%uHeading%%u %%c20 %%d", text.TextString);
        }

        [Fact]
        public void TCase_ChangesDimensionWordsKeepingTheMeasurement()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMALIGNED", P(0, 0), P(100, 0), P(50, 20));
            var dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            document.ApplyEdit("words", null, _ => dimension.DimensionText = @"total <> mm\Xclear");

            Run(session, "TCASE", new[] { dimension.Handle }, Enter, "Upper");

            Assert.DoesNotContain(session.History, h => h.Contains("rror"));

            var now = (DxfDimension)document.FindEntity(dimension.Handle);
            Assert.Equal(@"TOTAL <> MM\XCLEAR", now.DimensionText);
        }

        [Fact]
        public void TCase_ChangesAttributesAndDefinitions_TagsKept()
        {
            CadDocument document = Blank();
            var definition = new DxfAttributeDefinition
            {
                Tag = "NAME",
                Prompt = "the name",
                TextString = "abc",
                Height = 5.0,
            };
            var block = new DxfBlockTableRecord { Name = "B" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(definition);
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            var loose = (DxfAttributeDefinition)definition.Clone();
            document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, insert);
                var attribute = new DxfAttributeReference();
                attribute.SetAttributeFromBlock(definition, insert.BlockTransform);
                insert.AttributeCollection.AppendAttribute(attribute);
                s.Append(document.ModelSpace, loose);
            });

            Run(Session(document), "TCASE", new[] { insert.Handle, loose.Handle }, Enter, "Upper");

            Assert.Equal("ABC", insert.AttributeCollection.Cast<DxfAttributeReference>().Single().TextString);
            Assert.Equal("ABC", loose.TextString);
            Assert.Equal("THE NAME", loose.Prompt);
            Assert.Equal("NAME", loose.Tag);
            // The block's own definition is the block's, not the reference's.
            Assert.Equal("abc", definition.TextString);
            AssertReopens(document);
        }

        [Fact]
        public void TCase_IsOneUndoStep_DefaultsToTheCaseChosenLast_AndLeavesLockedLayers()
        {
            CadDocument document = Blank();
            DxfDBText a = Text(document, "one");
            DxfDBText b = Text(document, "two");
            DxfDBText locked = Text(document, "three");
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L" });
            document.ApplyEdit("lock", null, s =>
            {
                locked.Layer = "L";
                s.Database.LayerTable["L"].IsLocked = true;
            });
            CadCommandSession session = Session(document);

            Run(session, "TCASE", new[] { a.Handle }, Enter);
            Assert.Equal("Select case [Sentence/Lower/Upper/Title/toGgle] <Upper>:", session.PromptText);
            Run(session, "Title");
            Run(session, "-TCASE", new[] { b.Handle, locked.Handle }, Enter);
            Assert.Equal("Select case [Sentence/Lower/Upper/Title/toGgle] <Title>:", session.PromptText);
            Run(session, Enter);

            Assert.Equal("One", a.TextString);
            Assert.Equal("Two", b.TextString);
            Assert.Equal("three", locked.TextString);
            Assert.Contains("1 was on a locked layer.", session.History);

            document.Undo();
            Assert.Equal("two", ((DxfDBText)document.FindEntity(b.Handle)).TextString);
            Assert.Equal("One", ((DxfDBText)document.FindEntity(a.Handle)).TextString);
        }

        [Fact]
        public void TCase_EscAtTheCaseChangesNothing()
        {
            CadDocument document = Blank();
            DxfDBText a = Text(document, "one");

            Run(Session(document), "TCASE", new[] { a.Handle }, Enter, Esc);

            Assert.Equal("one", a.TextString);
        }

        [Fact]
        public void TCase_RunsFromAutoLisp()
        {
            CadDocument document = Blank();
            DxfDBText a = Text(document, "one");

            Run(Session(document), "(command \"TCASE\" \"all\" \"\" \"Upper\")");

            Assert.Equal("ONE", a.TextString);
        }
    }
}
