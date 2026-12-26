using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest.Dxf;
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

        // A drawing whose words no font measures.
        private static CadDocument Unmeasured()
        {
            CadDocument document = Blank();
            NoFont(document);
            return document;
        }

        [Fact]
        public void AFontNameOfNoExtensionThatIsReplacedIsNotMeasuredInTheFamilyOfThatName()
        {
            // With a replacement font the display draws a style of "GH Test", of which there is no GH Test.shx, in that
            // replacement, whatever TrueType family of the name a folder holds (as of "txt" where AutoCAD has put its txt.ttf
            // into Windows Fonts). The text saved starts where the words drawn start: 6 letters A 10 high, held in the middle.
            File.WriteAllBytes(Path.Combine(_folder, "gh.ttf"), TrueTypeFile.Font(TrueTypeFile.Letters()));

            double First(string font, string replacement)
            {
                CadDocument document = Blank();
                document.Database.TextStyleTable["Standard"].FileName = font;
                document.Fonts = new CadFonts(new[] { _folder }, replacement, null);
                Run(Session(document), "TEXT", "J", "MC", "100,50", "10", "0", "AAAAAA", Enter);
                return Assert.Single(All<DxfDBText>(document.ModelSpace)).Position.X;
            }

            double drawn = First("nofont.shx", CadFonts.BuiltInName);
            Assert.Equal(drawn, First("GH Test", CadFonts.BuiltInName), 9);

            // With no replacement the canvas draws the typeface of the name, and the words are measured in it: each A 8.57 wide.
            Assert.Equal(100.0 - 25.714286, First("GH Test", null), 1);
        }

        // AutoCAD 2021, accoreconsole (probes l2/review1/ac/t1 to t3): a style whose font is "Tahoma", with no extension and no
        // Tahoma.shx, is drawn in the Tahoma of Windows whatever FONTALT names, as are "arial" and "Times New Roman":
        // "ABCDEFGHIJ" 10 high has the textbox (-0.0672, -0.1948) to (77.2129, 10.1813), and held in the middle at (100, 50)
        // its first point is (60.95366, 45).
        [Fact]
        public void ABareFontNameOfATrueTypeFamilyIsDrawnAndMeasuredInThatFamily()
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].FileName = "Tahoma";
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, f => f == "Tahoma");
            CadCommandSession session = Session(document);

            Run(session, "TEXT", "J", "MC", "100,50", "10", "0", "ABCDEFGHIJ", Enter);

            Assert.Empty(document.FindMissingFonts());
            GeoPoint3 first = Assert.Single(All<DxfDBText>(document.ModelSpace)).Position;
            Assert.Equal(60.95366, first.X, 2);
            Assert.Equal(45.0, first.Y, 2);
            Assert.Equal(
                "(-0.07 -0.19 77.21 10.18)",
                LispEntityTests
                    .Value(
                        session,
                        "(setq b (textbox (entget (entlast)))) "
                            + "(mapcar '(lambda (v) (rtos v 2 2)) (list (caar b) (cadar b) (caadr b) (cadadr b)))"
                    )
                    .Replace("\"", "")
            );
        }

        // The library measures no words of such a style where a replacement is set; the attribute of an INSERT stands where the
        // TEXT of the same words stands all the same.
        [Fact]
        public void AnAttributeInsertedInAStyleOfABareFamilyNameStartsWhereItsWordsDo()
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].FileName = "Tahoma";
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, f => f == "Tahoma");
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "TAG", "Prompt", "ABCDEFGHIJ", "Justify", "MC", "0,0", "10", "0");
            session.Feed("(command \"_.-BLOCK\" \"B\" \"0,0\" (entlast) \"\")");
            Run(session, "-INSERT", "B", "100,50", "1", "1", "0", Enter);

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            DxfAttributeReference attribute = Assert.Single(insert.AttributeCollection);
            Assert.Equal(60.95366, attribute.Position.X, 2);
            Assert.Equal(45.0, attribute.Position.Y, 2);
        }

        // As AutoCAD reads txt and romans as its SHX files, which it always has: neither is drawn in the TrueType family of
        // the name (txt____.ttf, romans__.ttf), which AutoCAD puts into Windows Fonts and which is another thing.
        [Theory]
        [InlineData("txt")]
        [InlineData("romans")]
        public void ABareNameOfOneOfAutoCadsShxFontsIsNotDrawnInTheFamilyOfThatName(string name)
        {
            var fonts = new CadFonts(null, CadFonts.BuiltInName, null, f => true);

            Assert.NotNull(fonts.FaceOf(name, null, null, null).Shx);
        }

        private static IEnumerable<object[]> Documents() => new[] { new object[] { false }, new object[] { true } };

        public static IEnumerable<object[]> Cases() =>
            Documents().SelectMany(d => Codes.Select(c => new[] { d[0], c }));

        public static IEnumerable<object[]> CasesWithFonts() => Codes.Select(c => new object[] { true, c });

        /// <summary>
        /// Checks a text read back from the file: it is held by the point it stood about, and its first point is not that point but the
        /// start of its baseline. Where the drawing's fonts measure it, that is where the core library puts it (to 1E-6); where they do
        /// not, the same words left on their baseline there fill the box the held words fill (to 1E-6).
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
            Assert.Equal(live.Position.X, saved.Position.X, 9);
            Assert.Equal(live.Position.Y, saved.Position.Y, 9);
            Assert.True(
                Math.Abs(saved.Position.X - saved.AlignmentPoint.X)
                    + Math.Abs(saved.Position.Y - saved.AlignmentPoint.Y)
                    > 1.5
                    || live.Justify == DxfAttachmentPoint.BottomLeft,
                label + ": the first point is the point the words stand about"
            );

            if (fonts)
            {
                GeoPoint3 core = CoreStart(document, live);
                Assert.True(
                    Math.Abs(core.X - saved.Position.X) < 1E-6 && Math.Abs(core.Y - saved.Position.Y) < 1E-6,
                    label
                        + ": the core library starts it at ("
                        + core.X
                        + ", "
                        + core.Y
                        + "), the file at ("
                        + saved.Position.X
                        + ", "
                        + saved.Position.Y
                        + ")"
                );
            }
            else
            {
                AssertBoxHeld(document, live, saved.Position, 0.0, label);
            }
        }

        /// <summary>
        /// Where the core library puts the first point of a text its drawing's fonts measure, worked out in a copy of the drawing from the
        /// held point alone: the first point thrown away, the held point moved and put back. An attribute definition is measured by its tag.
        /// </summary>
        private static GeoPoint3 CoreStart(CadDocument document, DxfDBText live)
        {
            DxfDatabase copy = DxfDatabase.Parse(document.Database.ToText());
            Assert.True(copy.TryGetObject(live.Handle, out DxfDBObject found));
            var text = (DxfDBText)found;

            using (new Lisp.LispActiveX.MeasuringScope(document))
            {
                copy.FontSearchPath = document.Database.FontSearchPath;

                if (text is DxfAttributeDefinition definition)
                {
                    definition.TextString = definition.Tag;
                }

                GeoPoint3 held = text.AlignmentPoint;
                text.Position = new GeoPoint3(-1000.0, -1000.0, 0.0);
                text.AlignmentPoint = new GeoPoint3(held.X + 1.0, held.Y + 1.0, held.Z);
                text.AlignmentPoint = held;
            }

            return text.Position;
        }

        /// <summary>
        /// The words left on their baseline at a point fill the box the held words fill, to 1E-6 and, at the end the words finish at, to a
        /// gap where the fonts measure the box of a text held by its middle or its end without the gap after its last letter (an attribute
        /// definition by its tag).
        /// </summary>
        private static void AssertBoxHeld(
            CadDocument document,
            DxfDBText live,
            GeoPoint3 start,
            double gap,
            string label
        )
        {
            DxfDBText held = (DxfDBText)live.Clone();

            if (live is DxfAttributeDefinition definition && !string.IsNullOrEmpty(definition.Tag))
            {
                held.TextString = definition.Tag;
            }

            DxfDBText left = (DxfDBText)held.Clone();
            left.Justify = DxfAttachmentPoint.BaseLeft;
            left.Position = start;
            DisplayBox a = CadMeasure.Of(document, held).Box;
            DisplayBox b = CadMeasure.Of(document, left).Box;
            double[] heldBox = { a.MinX, a.MinY, a.MaxX, a.MaxY };
            double[] fromStart = { b.MinX, b.MinY, b.MaxX, b.MaxY };

            for (int k = 0; k < 4; k++)
            {
                Assert.True(
                    Math.Abs(heldBox[k] - fromStart[k]) < ((k == 0 || k == 2) ? Math.Max(gap, 1E-6) : 1E-6),
                    label
                        + ": from its first point the words take ["
                        + string.Join(", ", fromStart)
                        + "], held they take ["
                        + string.Join(", ", heldBox)
                        + "]"
                );
            }

            // The end the baseline starts at is exact whichever way the words run; only the other end may differ by the gap.
            Assert.True(
                Math.Min(Math.Abs(heldBox[0] - fromStart[0]), Math.Abs(heldBox[2] - fromStart[2])) < 1E-6,
                label + ": neither end of the words lines up"
            );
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
            CadDocument document = fonts ? WithFonts() : Unmeasured();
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
            CadDocument document = fonts ? WithFonts() : Unmeasured();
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

            CadDocument document = fonts ? WithFonts() : Unmeasured();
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
            AssertStartsItsBaseline(document, live, saved, "Properties " + label, false);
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
            AssertStartsItsBaseline(document, live, saved, "TEXTEDIT", false);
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

        /// <summary>The same check for a text the drawing's spaces do not draw (an attribute of an INSERT, an attribute definition in a block), in a drawing with no fonts.</summary>
        private static void AssertHeldTextStartsItsBaseline(CadDocument document, DxfDBText text, string label)
        {
            Assert.True(
                Math.Abs(text.Position.X - text.AlignmentPoint.X) + Math.Abs(text.Position.Y - text.AlignmentPoint.Y)
                    > 1.5,
                label + ": the first point is the point the words stand about"
            );
            AssertBoxHeld(document, text, text.Position, 0.0, label);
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
            CadDocument document = CadDocument.From(db, "bubble.dxf");
            NoFont(document);
            return document;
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
            AssertStartsItsBaseline(document, live, saved, "MATCHPROP", false);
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
            AssertStartsItsBaseline(document, live, saved, "Find and Replace", false);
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
            AssertStartsItsBaseline(document, live, saved, "Find and Replace of an ATTDEF", false);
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
            AssertStartsItsBaseline(document, live, saved, "CHANGE " + what, false);
        }

        private static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);

        private static void AssertSamePoint(GeoPoint3 expected, GeoPoint3 actual, string label)
        {
            Assert.True(
                Bits(expected.X) == Bits(actual.X) && Bits(expected.Y) == Bits(actual.Y),
                label
                    + ": the first point moved from ("
                    + expected.X.ToString("R")
                    + ", "
                    + expected.Y.ToString("R")
                    + ") to ("
                    + actual.X.ToString("R")
                    + ", "
                    + actual.Y.ToString("R")
                    + ")"
            );
        }

        private static DxfDBText OneJustifiedText(
            CadDocument document,
            string code,
            double rotation,
            string words,
            bool definitions = true
        )
        {
            CadCommandSession session = Session(document);
            Run(
                session,
                "-TEXT",
                "J",
                code,
                P(100, 50),
                "10",
                rotation.ToString(System.Globalization.CultureInfo.InvariantCulture),
                words,
                Enter,
                Esc
            );
            return document
                .Database.ModelSpace.OfType<DxfDBText>()
                .Single(t => t.TextString == words && (definitions || !(t is DxfAttributeDefinition)));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ATextThatIsAlreadyRightIsNotMovedByAnotherRealignment(bool fonts)
        {
            CadDocument document = fonts ? WithFonts() : Unmeasured();
            DxfDBText text = OneJustifiedText(document, "MC", 20.0, "Words");
            GeoPoint3 made = text.Position;

            CadCommands.RealignMade(document, text);
            AssertSamePoint(made, text.Position, "the second realignment");
            CadCommands.RealignMade(document, text);
            AssertSamePoint(made, text.Position, "the third realignment");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MatchPropertiesFromALineLeavesAJustifiedTextWhereItStood(bool fonts)
        {
            CadDocument document = fonts ? WithFonts() : Unmeasured();
            DxfDBText text = OneJustifiedText(document, "MC", 20.0, "Words");
            GeoPoint3 made = text.Position;
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Session(document);

            Run(session, "MATCHPROP", new[] { line.Handle }, new[] { text.Handle }, Enter);

            AssertSamePoint(made, Entity<DxfDBText>(document, text.Handle).Position, "MATCHPROP from a line");
        }

        [Fact]
        public void ATextWhoseFirstPointAutoCadMadeKeepsItWhenAnUnrelatedPropertyChanges()
        {
            // No font folder is set, so the display's measure is not AutoCAD's: a first point of AutoCAD's own is not to be worked out again.
            CadDocument document = Blank();
            var text = new DxfDBText
            {
                Position = new GeoPoint3(83.21, 45.0, 0.0),
                Height = 10.0,
                TextString = "Words",
            };
            document.Database.ModelSpace.AppendEntity(text);
            text.Justify = DxfAttachmentPoint.MiddleCenter;
            text.AlignmentPoint = new GeoPoint3(100.0, 50.0, 0.0);
            text.Position = new GeoPoint3(83.21, 45.0, 0.0);
            GeoPoint3 made = text.Position;

            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Color", "1").Succeeded);
            AssertSamePoint(made, Entity<DxfDBText>(document, text.Handle).Position, "a colour change");

            var same = new DxfDBText
            {
                Position = new GeoPoint3(300.0, 50.0, 0.0),
                Height = 10.0,
                TextString = "Source",
            };
            document.Database.ModelSpace.AppendEntity(same);
            Run(Session(document), "MATCHPROP", new[] { same.Handle }, new[] { text.Handle }, Enter);
            AssertSamePoint(
                made,
                Entity<DxfDBText>(document, text.Handle).Position,
                "MATCHPROP from a text of the same height, style and turn"
            );
        }

        public static IEnumerable<object[]> MirroredCases() =>
            Documents()
                .SelectMany(d =>
                    new[] { "MC", "BR", "TL" }.SelectMany(code =>
                        new[] { "backward", "upside down", "both" }.Select(how => new[] { d[0], code, how })
                    )
                );

        [Theory]
        [MemberData(nameof(MirroredCases))]
        public void AWrittenBackwardsOrUpsideDownTextIsWorkedOutFromItsOwnBox(bool fonts, string code, string how)
        {
            CadDocument document = fonts ? WithFonts() : Unmeasured();
            DxfDBText text = OneJustifiedText(document, code, 0.0, "Words");
            text.IsMirroredInX = how != "upside down";
            text.IsMirroredInY = how != "backward";

            Assert.True(
                CadPropertyEditor.Set(document, new[] { text.Handle }, "Contents", "Longer words here").Succeeded
            );

            text = Entity<DxfDBText>(document, text.Handle);
            AssertBoxHeld(document, text, text.Position, fonts ? 2.5 : 0.0, how + " " + code);
        }

        public static IEnumerable<object[]> TagCases() => Documents();

        [Theory]
        [MemberData(nameof(TagCases))]
        public void AnAttributeTheBlockDialogConvertsAnAttributeDefinitionIntoStartsWhereItsValueStands(bool fonts)
        {
            CadDocument document = fonts ? WithFonts() : Unmeasured();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "DRAWING_NUMBER", "Prompt", "1", "Justify", "MC", P(100, 50), "10", "0");
            DxfAttributeDefinition definition = document.Database.ModelSpace.OfType<DxfAttributeDefinition>().Single();
            GeoPoint3 byTag = definition.Position;
            string[] objects = { definition.Handle };
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "BLOCK")
                {
                    var request = (CadBlockDefinitionRequest)e.Payload;
                    request.Name = "TB";
                    request.Objects = objects;
                    request.BasePoint = new GeoPoint3(100, 50, 0);
                    request.ObjectAction = CadBlockObjectAction.ConvertToBlock;
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(session, "BLOCK");

            DxfAttributeReference attribute = All<DxfBlockReference>(document.ModelSpace)
                .Single()
                .AttributeCollection.Single();
            DxfDBText value = OneJustifiedText(document, "MC", 0.0, "1", false);

            // The value "1" stands at the held point, as the text "1" does, and the tag DRAWING_NUMBER, much longer, started further left.
            Assert.Equal(value.Position.X, attribute.Position.X, 6);
            Assert.Equal(value.Position.Y, attribute.Position.Y, 6);
            Assert.True(byTag.X < attribute.Position.X - 20.0);
        }

        [Fact]
        public void AnAnnotativeAttributeDefinitionKeepsWhatTheLibraryWorkedOutForAllItsScales()
        {
            // The library places a definition of model space by its tag, as AutoCAD 2021 does (-ATTDEF, annotative, MC), so each of its scales is.
            CadDocument document = WithFonts();
            CadCommandSession session = Session(document);
            Run(
                session,
                "-ATTDEF",
                Enter,
                "TAG",
                "Prompt",
                "A much longer default",
                "Justify",
                "MC",
                P(100, 50),
                "10",
                "0"
            );
            DxfAttributeDefinition definition = document.Database.ModelSpace.OfType<DxfAttributeDefinition>().Single();
            Assert.Null(CadCommands.MakeAnnotative(document.Database, definition));
            DxfDBText value = OneJustifiedText(document, "MC", 0.0, "TAG", false);

            CadCommands.RealignMade(document, definition);

            Assert.Equal(value.Position.X, definition.Position.X, 6);
            Assert.Equal(value.Position.Y, definition.Position.Y, 6);
        }

        [Theory]
        [MemberData(nameof(TagCases))]
        public void AnAttributeDefinitionIsAlignedByItsTagNotByItsDefaultValue(bool fonts)
        {
            CadDocument document = fonts ? WithFonts() : Unmeasured();
            CadCommandSession session = Session(document);
            Run(
                session,
                "-ATTDEF",
                Enter,
                "TAG",
                "Prompt",
                "A much longer default",
                "Justify",
                "MC",
                P(100, 50),
                "10",
                "0"
            );
            DxfAttributeDefinition definition = document.Database.ModelSpace.OfType<DxfAttributeDefinition>().Single();
            DxfDBText tag = OneJustifiedText(document, "MC", 0.0, "TAG");
            DxfDBText value = OneJustifiedText(document, "MC", 0.0, "A much longer default", false);

            // AutoCAD 2021 (accoreconsole): MC at (100, 50), 10 high, tag TAG and default "A much longer default" starts at 86.667, as the text TAG does.
            Assert.Equal(tag.Position.X, definition.Position.X, 6);
            Assert.Equal(tag.Position.Y, definition.Position.Y, 6);
            Assert.True(Math.Abs(definition.Position.X - value.Position.X) > 5.0);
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
