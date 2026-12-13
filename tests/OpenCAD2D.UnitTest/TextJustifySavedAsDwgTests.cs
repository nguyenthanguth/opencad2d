using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A TEXT held by a point other than the start of its baseline, saved as a DWG (fix3-txt1): AutoCAD draws it from its first point
    /// (group 10) and does not work that point out again from the alignment point (group 11), so the file must carry the start of the
    /// baseline in group 10 and the point the words stand about in group 11, whichever way the text was made.
    /// </summary>
    public sealed class TextJustifySavedAsDwgTests : IDisposable
    {
        private static readonly string[] Codes =
        {
            "TL",
            "TC",
            "TR",
            "ML",
            "MC",
            "MR",
            "BL",
            "BC",
            "BR",
            "C",
            "R",
            "M",
        };

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "opencad2d-txt-justify-" + Guid.NewGuid().ToString("N")
        );

        public TextJustifySavedAsDwgTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static CadDocument WithFonts()
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            CadDocument document = CadDocument.From(db, "text.dxf");
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            return document;
        }

        private static IEnumerable<object[]> Documents() => new[] { new object[] { false }, new object[] { true } };

        public static IEnumerable<object[]> Cases() =>
            Documents().SelectMany(d => Codes.Select(c => new[] { d[0], c }));

        public static IEnumerable<object[]> CasesWithFonts() => Codes.Select(c => new object[] { true, c });

        /// <summary>
        /// Checks a text read back from the file: it is held by the point it stood about, and its first point is not that point but the
        /// start of its baseline, so that the words left on their baseline there take the box the held words take, give or take the gap
        /// after the last letter that the display leaves out of words held by their middle or their end.
        /// </summary>
        private static void AssertStartsItsBaseline(
            CadDocument document,
            DxfDBText live,
            DxfDBText saved,
            string label,
            bool fonts
        )
        {
            Assert.Equal(live.Justify, saved.Justify);
            Assert.Equal(live.AlignmentPoint.X, saved.AlignmentPoint.X, 6);
            Assert.Equal(live.AlignmentPoint.Y, saved.AlignmentPoint.Y, 6);
            // Where no font is found the letters have no depth below the baseline, so Bottom left is held at its own baseline.
            Assert.True(
                (!fonts && live.Justify == DxfAttachmentPoint.BottomLeft)
                    || Math.Abs(saved.Position.X - saved.AlignmentPoint.X)
                        + Math.Abs(saved.Position.Y - saved.AlignmentPoint.Y)
                        > 1.5,
                label + ": the first point is the point the words stand about"
            );

            // The same words left on their baseline at the first point, drawn in the same drawing as the held words are.
            DxfDBText left = (DxfDBText)live.Clone();
            left.Justify = DxfAttachmentPoint.BaseLeft;
            left.Position = saved.Position;
            document.Database.ModelSpace.AppendEntity(left);
            double[] a = DisplayBox(document, live);
            double[] b = DisplayBox(document, left);
            left.Erase();

            for (int k = 0; k < 4; k++)
            {
                Assert.True(
                    Math.Abs(a[k] - b[k]) < 3.01,
                    label
                        + ": from its first point the words take ["
                        + string.Join(", ", b)
                        + "], held they take ["
                        + string.Join(", ", a)
                        + "]"
                );
            }
        }

        private static double[] DisplayBox(CadDocument document, DxfEntity entity)
        {
            document.RefreshEntity(entity.Handle);
            DisplayBox box = document
                .GetDisplay(document.ModelSpace)
                .Items.Single(i => string.Equals(i.Handle, entity.Handle, StringComparison.OrdinalIgnoreCase))
                .Bounds;
            return new[] { box.MinX, box.MinY, box.MaxX, box.MaxY };
        }

        private static DxfDatabase Saved(CadDocument document, string folder, string name)
        {
            string path = Path.Combine(folder, name + ".dwg");
            document.SaveAs(path);

            using (FileStream stream = File.OpenRead(path))
            {
                return DwgReader.Open(stream);
            }
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void ATextMadeByTheTextCommandIsSavedWithTheStartOfItsBaselineAsItsFirstPoint(bool fonts, string code)
        {
            CadDocument document = fonts ? WithFonts() : Blank();
            CadCommandSession session = Session(document);

            // Another text first, so that the display of the space is made before the one under test comes into the drawing.
            Run(session, "-TEXT", P(0, 0), "5", "0", "Other", Enter);
            document.GetDisplay(document.ModelSpace);
            Run(session, "-TEXT", "J", code, P(100, 50), "10", "20", "Words", Enter, Esc);

            DxfDBText live = document.Database.ModelSpace.OfType<DxfDBText>().Single(t => t.TextString == "Words");
            DxfDBText saved = Saved(document, _folder, "text-" + fonts + code)
                .ModelSpace.OfType<DxfDBText>()
                .Single(t => t.TextString == "Words");
            AssertStartsItsBaseline(document, live, saved, "TEXT J " + code, fonts);
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void AnAttributeDefinitionMadeByTheAttdefCommandIsSavedWithTheStartOfItsBaselineAsItsFirstPoint(
            bool fonts,
            string code
        )
        {
            CadDocument document = fonts ? WithFonts() : Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "TAG", "Prompt", "Value", "Justify", code, P(100, 50), "10", "20");

            Assert.False(session.IsRunning);
            DxfAttributeDefinition live = document.Database.ModelSpace.OfType<DxfAttributeDefinition>().Single();
            DxfAttributeDefinition saved = Saved(document, _folder, "attdef-" + fonts + code)
                .ModelSpace.OfType<DxfAttributeDefinition>()
                .Single();
            AssertStartsItsBaseline(document, live, saved, "ATTDEF J " + code, fonts);
        }

        // Where no font is found entmake holds the first point at the point across, as AutoCAD does with a font it cannot measure
        // (LispTextAlignTests), so only the drawing with fonts is checked here.
        [Theory]
        [MemberData(nameof(CasesWithFonts))]
        public void ATextMadeByEntmakeIsSavedWithTheStartOfItsBaselineAsItsFirstPoint(bool fonts, string code)
        {
            if (!fonts)
            {
                return;
            }

            CadDocument document = fonts ? WithFonts() : Blank();
            CadCommandSession session = Session(document);
            int[] modes = Mode(code);
            LispEntityTests.Value(
                session,
                "(entmake '((0 . \"TEXT\") (10 100.0 50.0 0.0) (40 . 10.0) (1 . \"Words\") (72 . "
                    + modes[0]
                    + ") (73 . "
                    + modes[1]
                    + ") (11 100.0 50.0 0.0)))"
            );

            DxfDBText live = document.Database.ModelSpace.OfType<DxfDBText>().Single();
            DxfDBText saved = Saved(document, _folder, "entmake-" + fonts + code)
                .ModelSpace.OfType<DxfDBText>()
                .Single();
            AssertStartsItsBaseline(document, live, saved, "entmake " + code, fonts);
        }

        [Theory]
        [InlineData("Contents", "A much longer line of words")]
        [InlineData("Height", "20")]
        [InlineData("Rotation", "50")]
        public void ATextHeldByItsMiddleKeepsTheStartOfItsBaselineWhenPropertiesChangeIt(string label, string value)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-TEXT", "J", "MC", P(100, 50), "10", "0", "Words", Enter, Esc);
            DxfDBText live = document.Database.ModelSpace.OfType<DxfDBText>().Single();
            document.GetDisplay(document.ModelSpace);

            Assert.True(CadPropertyEditor.Set(document, new[] { live.Handle }, label, value).Succeeded);

            DxfDBText saved = Saved(document, _folder, "properties-" + label).ModelSpace.OfType<DxfDBText>().Single();
            AssertStartsItsBaseline(document, live, saved, "Properties " + label, true);
        }

        [Fact]
        public void ATextHeldByItsMiddleKeepsTheStartOfItsBaselineWhenTextEditChangesItsWords()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-TEXT", "J", "MC", P(100, 50), "10", "0", "Words", Enter, Esc);
            DxfDBText live = document.Database.ModelSpace.OfType<DxfDBText>().Single();
            document.GetDisplay(document.ModelSpace);

            Run(session, "TEXTEDIT", new[] { live.Handle });
            Run(session, "A much longer line of words");
            live = Entity<DxfDBText>(document, live.Handle);

            Assert.Equal("A much longer line of words", live.TextString);
            DxfDBText saved = Saved(document, _folder, "textedit").ModelSpace.OfType<DxfDBText>().Single();
            AssertStartsItsBaseline(document, live, saved, "TEXTEDIT", true);
        }

        [Theory]
        [InlineData("A", DxfAttachmentPoint.BaseAlign)]
        [InlineData("F", DxfAttachmentPoint.BaseFit)]
        public void AnAlignedOrFittedTextIsSavedWithItsTwoPoints(string code, DxfAttachmentPoint justify)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-TEXT", "J", code, P(100, 50), P(180, 70));
            Run(
                session,
                code == "F" ? new object[] { "10", "Words", Enter, Esc } : new object[] { "Words", Enter, Esc }
            );

            DxfDBText saved = Saved(document, _folder, "two-points-" + code).ModelSpace.OfType<DxfDBText>().Single();
            Assert.Equal(justify, saved.Justify);
            Assert.Equal(100.0, saved.Position.X, 6);
            Assert.Equal(50.0, saved.Position.Y, 6);
            Assert.Equal(180.0, saved.AlignmentPoint.X, 6);
            Assert.Equal(70.0, saved.AlignmentPoint.Y, 6);
        }

        /// <summary>The same check for a text the drawing's spaces do not draw (an attribute of an INSERT, an attribute definition in a block): measured as the drawing draws them.</summary>
        private static void AssertHeldTextStartsItsBaseline(CadDocument document, DxfDBText text, string label)
        {
            Assert.True(
                Math.Abs(text.Position.X - text.AlignmentPoint.X) + Math.Abs(text.Position.Y - text.AlignmentPoint.Y)
                    > 1.5,
                label + ": the first point is the point the words stand about"
            );
            DxfDBText left = (DxfDBText)text.Clone();
            left.Justify = DxfAttachmentPoint.BaseLeft;
            left.Position = text.Position;
            CadMeasurement held = CadMeasure.Of(document, text);
            CadMeasurement fromStart = CadMeasure.Of(document, left);
            double[] a = { held.Box.MinX, held.Box.MinY, held.Box.MaxX, held.Box.MaxY };
            double[] b = { fromStart.Box.MinX, fromStart.Box.MinY, fromStart.Box.MaxX, fromStart.Box.MaxY };

            for (int k = 0; k < 4; k++)
            {
                Assert.True(
                    Math.Abs(a[k] - b[k]) < 3.01,
                    label
                        + ": from its first point the words take ["
                        + string.Join(", ", b)
                        + "], held they take ["
                        + string.Join(", ", a)
                        + "]"
                );
            }
        }

        /// <summary>A block BUB of an attribute definition 10 high held by its middle, a drawing that draws it in the canvas font.</summary>
        private static CadDocument Bubble(out DxfAttributeDefinition definition)
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "BUB" };
            db.BlockTable.Add(block);
            definition = new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "?", "NAME", "Name", null)
            {
                Height = 10.0,
            };
            block.AppendEntity(definition);
            definition.Justify = DxfAttachmentPoint.MiddleCenter;
            definition.AlignmentPoint = new GeoPoint3(0, 0, 0);
            return CadDocument.From(db, "bubble.dxf");
        }

        private static DxfAttributeReference Inserted(CadDocument document, string value)
        {
            CadCommandSession session = Session(document);
            Run(session, "-INSERT", "BUB", P(200, 100), "1", "1", "0", value);
            return All<DxfBlockReference>(document.ModelSpace).Single().AttributeCollection.Single();
        }

        private static DxfAttributeReference TheAttribute(CadDocument document) =>
            All<DxfBlockReference>(document.ModelSpace).Single().AttributeCollection.Single();

        [Fact]
        public void AnAttributeInsertedWithAValueStartsItsBaselineWhereTheValueStands()
        {
            CadDocument document = Bubble(out _);
            AssertHeldTextStartsItsBaseline(document, Inserted(document, "A much longer value"), "-INSERT");
        }

        [Fact]
        public void AnAttributeWhoseValueGlobalAttEditChangesStartsItsBaselineWhereTheNewValueStands()
        {
            CadDocument document = Bubble(out _);
            Inserted(document, "Hi");
            CadCommandSession session = Session(document);
            Run(session, "-ATTEDIT", "N", "N", Enter, Enter, Enter, "Hi", "A much longer value");

            AssertHeldTextStartsItsBaseline(document, TheAttribute(document), "-ATTEDIT");
        }

        [Fact]
        public void AnAttributeWhoseValuePropertiesChangeStartsItsBaselineWhereTheNewValueStands()
        {
            CadDocument document = Bubble(out _);
            Inserted(document, "Hi");
            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Single();

            Assert.True(
                CadPropertyEditor.Set(document, new[] { insert.Handle }, "NAME", "A much longer value").Succeeded
            );

            AssertHeldTextStartsItsBaseline(document, TheAttribute(document), "Properties");
        }

        [Fact]
        public void AnAttributeDefinitionWhoseDefaultTheAttributeManagerChangesStartsItsBaselineWhereTheNewDefaultStands()
        {
            CadDocument document = Bubble(out DxfAttributeDefinition definition);
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "BATTMAN")
                {
                    var request = (CadAttributeManagerRequest)e.Payload;
                    request.Rows[0].Default = "A much longer default";
                    request.Apply();
                    request.Action = CadDialogAction.Cancel;
                    e.Handled = true;
                }
            };
            Run(session, "BATTMAN");

            Assert.Equal("A much longer default", definition.TextString);
            AssertHeldTextStartsItsBaseline(document, definition, "BATTMAN");
        }

        [Fact]
        public void AnAttributeTheAttributeManagerSynchronizesStartsItsBaselineWhereItsValueStandsAtTheNewHeight()
        {
            CadDocument document = Bubble(out _);
            double height = Inserted(document, "A much longer value").Height;
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "BATTMAN")
                {
                    var request = (CadAttributeManagerRequest)e.Payload;
                    request.Rows[0].Height = 20.0;
                    request.Apply();
                    request.Sync();
                    request.Action = CadDialogAction.Cancel;
                    e.Handled = true;
                }
            };
            Run(session, "BATTMAN");

            DxfAttributeReference attribute = TheAttribute(document);
            Assert.Equal(2.0 * height, attribute.Height, 6);
            AssertHeldTextStartsItsBaseline(document, attribute, "ATTSYNC");
        }

        [Fact]
        public void ATextHeldByItsMiddleKeepsTheStartOfItsBaselineWhenMatchPropertiesGivesItAnotherHeight()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-TEXT", "J", "MC", P(100, 50), "10", "0", "Words", Enter, Esc);
            Run(session, "-TEXT", P(300, 50), "20", "0", "Source", Enter, Esc);
            DxfDBText live = document.Database.ModelSpace.OfType<DxfDBText>().Single(t => t.TextString == "Words");
            DxfDBText source = document.Database.ModelSpace.OfType<DxfDBText>().Single(t => t.TextString == "Source");
            document.GetDisplay(document.ModelSpace);

            Run(session, "MATCHPROP", new[] { source.Handle }, new[] { live.Handle }, Enter);

            live = Entity<DxfDBText>(document, live.Handle);
            Assert.Equal(20.0, live.Height, 6);
            DxfDBText saved = Saved(document, _folder, "matchprop")
                .ModelSpace.OfType<DxfDBText>()
                .Single(t => t.TextString == "Words");
            AssertStartsItsBaseline(document, live, saved, "MATCHPROP", true);
        }

        [Fact]
        public void ATextWhoseWordsFindAndReplaceChangesStartsItsBaselineWhereTheNewWordsStand()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-TEXT", "J", "MC", P(100, 50), "10", "0", "Words", Enter, Esc);
            DxfDBText live = document.Database.ModelSpace.OfType<DxfDBText>().Single();
            document.GetDisplay(document.ModelSpace);
            IReadOnlyList<CadFindResult> found = CadFind.Find(
                document,
                "Words",
                new CadFindOptions(),
                CadFindScope.EntireDrawing
            );

            Assert.True(
                CadFind
                    .ReplaceAll(document, found, "Words", "A much longer line of words", new CadFindOptions())
                    .Succeeded
            );

            DxfDBText saved = Saved(document, _folder, "find").ModelSpace.OfType<DxfDBText>().Single();
            AssertStartsItsBaseline(document, live, saved, "Find and Replace", true);
        }

        [Fact]
        public void AnAttributeDefinitionWhoseDefaultFindAndReplaceChangesStartsItsBaselineWhereTheNewDefaultStands()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "TAG", "Prompt", "Value", "Justify", "MC", P(100, 50), "10", "0");
            DxfAttributeDefinition live = document.Database.ModelSpace.OfType<DxfAttributeDefinition>().Single();
            document.GetDisplay(document.ModelSpace);
            IReadOnlyList<CadFindResult> found = CadFind.Find(
                document,
                "Value",
                new CadFindOptions(),
                CadFindScope.EntireDrawing
            );

            Assert.True(
                CadFind.ReplaceAll(document, found, "Value", "A much longer default", new CadFindOptions()).Succeeded
            );

            Assert.Equal("A much longer default", live.TextString);
            DxfAttributeDefinition saved = Saved(document, _folder, "find-attdef")
                .ModelSpace.OfType<DxfAttributeDefinition>()
                .Single();
            AssertStartsItsBaseline(document, live, saved, "Find and Replace of an ATTDEF", true);
        }

        [Theory]
        [InlineData("Words", "A much longer line of words")]
        [InlineData("Height", "20")]
        public void ATextHeldByItsMiddleKeepsTheStartOfItsBaselineWhenChangeChangesIt(string what, string value)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-TEXT", "J", "MC", P(100, 50), "10", "0", "Words", Enter, Esc);
            DxfDBText live = document.Database.ModelSpace.OfType<DxfDBText>().Single();
            document.GetDisplay(document.ModelSpace);

            // The change point, the insertion point, the style, the height, the rotation and the words are asked in turn; Enter keeps each.
            Run(
                session,
                "CHANGE",
                new[] { live.Handle },
                Enter,
                Enter,
                Enter,
                Enter,
                what == "Height" ? (object)value : Enter,
                Enter,
                what == "Words" ? (object)value : Enter
            );
            live = Entity<DxfDBText>(document, live.Handle);
            Assert.Equal(what == "Height" ? 20.0 : 10.0, live.Height, 6);

            Assert.Equal(what == "Words" ? value : "Words", live.TextString);
            DxfDBText saved = Saved(document, _folder, "change-" + what).ModelSpace.OfType<DxfDBText>().Single();
            AssertStartsItsBaseline(document, live, saved, "CHANGE " + what, true);
        }

        /// <summary>The horizontal (72) and vertical (73) mode a justification code stands for.</summary>
        private static int[] Mode(string code)
        {
            switch (code)
            {
                case "C":
                    return new[] { 1, 0 };
                case "R":
                    return new[] { 2, 0 };
                case "M":
                    return new[] { 4, 0 };
                default:
                    return new[]
                    {
                        "LCR".IndexOf(code[1]),
                        code[0] == 'T' ? 3
                        : code[0] == 'M' ? 2
                        : 1,
                    };
            }
        }
    }
}
