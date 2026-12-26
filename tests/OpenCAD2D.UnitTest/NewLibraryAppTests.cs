using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the app does on the library that brings the pictures of annotation scales, the values of dynamic blocks and the
    /// shapes of mirrored blocks itself: the fits of a DXF as AutoCAD 2021 makes them on opening it, MATCHPROP and FIND onto
    /// words held by two points, and <c>entnext</c> of what ERASE took out.
    /// </summary>
    public sealed class NewLibraryAppTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c16-" + Guid.NewGuid().ToString("N"));

        public NewLibraryAppTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private static DxfDatabase Fonted()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            database.TextStyleTable["Standard"].FileName = "arial.ttf";
            return database;
        }

        // Held by (0, 0) and (100, 0); what the library fits it to is read before the fonts are taken away.
        private static (double Height, double Width) Fit(DxfDBText text, DxfTextHorizontalMode mode)
        {
            text.HorizontalMode = mode;
            text.AlignmentPoint = new GeoPoint3(100, 0, 0);
            text.Position = GeoPoint3.Origin;
            Assert.True(
                Math.Abs(text.Height - 5.0) > 1.0 || Math.Abs(text.WidthFactor - 1.0) > 0.5,
                text.Height + " " + text.WidthFactor
            );
            return (text.Height, text.WidthFactor);
        }

        private CadDocument SavedUnfitted(DxfDatabase database, params DxfDBText[] texts)
        {
            database.FontSearchPath = string.Empty;

            foreach (DxfDBText text in texts)
            {
                text.Height = 5.0;
                text.WidthFactor = 1.0;
            }

            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        // AutoCAD 2021 (accoreconsole, c16/ac/f.out): an ATTDEF of model space is fitted by its tag (h 3.72 aligned), one of
        // a block by its default value (h 10.54).
        [Theory]
        [InlineData(DxfTextHorizontalMode.TextFit)]
        [InlineData(DxfTextHorizontalMode.TextAlign)]
        public void AnAttributeDefinitionOfADxfIsFittedOnOpening(DxfTextHorizontalMode mode)
        {
            DxfDatabase database = Fonted();
            var block = new DxfBlockTableRecord { Name = "TAGGED" };
            database.BlockTable.Add(block);
            var inSpace = new DxfAttributeDefinition
            {
                Tag = "AB",
                TextString = "A LONG DEFAULT VALUE",
                Height = 5.0,
            };
            database.ModelSpace.AppendEntity(inSpace);
            var inBlock = new DxfAttributeDefinition
            {
                Tag = "A_LONG_TAG_NAME",
                TextString = "VALUE",
                Height = 5.0,
            };
            block.AppendEntity(inBlock);
            (double spaceHeight, double spaceWidth) = Fit(inSpace, mode);
            (double blockHeight, double blockWidth) = Fit(inBlock, mode);

            CadDocument document = SavedUnfitted(database, inSpace, inBlock);

            DxfAttributeDefinition read = Assert.Single(document.Database.ModelSpace.OfType<DxfAttributeDefinition>());
            Assert.Equal(spaceHeight, read.Height, 6);
            Assert.Equal(spaceWidth, read.WidthFactor, 6);
            read = Assert.Single(document.Database.BlockTable["TAGGED"].OfType<DxfAttributeDefinition>());
            Assert.Equal(blockHeight, read.Height, 6);
            Assert.Equal(blockWidth, read.WidthFactor, 6);
        }

        // AutoCAD 2021 (c16/ac/f.out): aligned and fitted words of the vertical modes 1, 2 and 3 are fitted on opening as
        // those on their baseline.
        [Theory]
        [InlineData(DxfTextHorizontalMode.TextFit, DxfTextVerticalMode.TextBottom)]
        [InlineData(DxfTextHorizontalMode.TextFit, DxfTextVerticalMode.TextTop)]
        [InlineData(DxfTextHorizontalMode.TextAlign, DxfTextVerticalMode.TextVerticalMid)]
        [InlineData(DxfTextHorizontalMode.TextAlign, DxfTextVerticalMode.TextTop)]
        public void WordsOfAVerticalModeAreFittedOnOpeningADxf(DxfTextHorizontalMode mode, DxfTextVerticalMode vertical)
        {
            DxfDatabase database = Fonted();
            var text = new DxfDBText { TextString = "ABC", Height = 5.0 };
            database.ModelSpace.AppendEntity(text);
            (double height, double width) = Fit(text, mode);
            text.VerticalMode = vertical;

            CadDocument document = SavedUnfitted(database, text);

            DxfDBText read = Assert.Single(document.Database.ModelSpace.OfType<DxfDBText>());
            Assert.Equal(height, read.Height, 6);
            Assert.Equal(width, read.WidthFactor, 6);
            Assert.Equal(vertical, read.VerticalMode);
            Assert.Equal(mode, read.HorizontalMode);
        }

        private static CadCommandSession Words(out CadDocument document)
        {
            document = Blank();
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            document.Fonts = new CadFonts(new[] { fonts }, null, null);
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            return Session(document);
        }

        private static DxfDBText Made(CadCommandSession session, string groups)
        {
            session.Feed("!(entmake '((0 . \"TEXT\") " + groups + "))");
            return session.Document.Database.ModelSpace.OfType<DxfDBText>().Last();
        }

        private static DxfDBText Held(CadCommandSession session, int horizontal, double y, string words = "ABCD") =>
            Made(
                session,
                "(1 . \""
                    + words
                    + "\") (40 . 3.0) (10 0.0 "
                    + y
                    + ".0 0.0) (11 30.0 "
                    + y
                    + ".0 0.0) (72 . "
                    + horizontal
                    + ")"
            );

        // AutoCAD 2021 (c16/ac/q.out): a TEXT 5 high of the width factor 0.5 matched onto an aligned one gives it that width
        // factor, and its height is fitted again (7.72935 to 15.4587 in txt.shx); onto a fitted one the height 5, and the
        // width factor is fitted again (2.57645 to 1.54587).
        [Fact]
        public void MatchPropOntoWordsHeldByTwoPointsFitsThemAgain()
        {
            CadCommandSession session = Words(out CadDocument document);
            DxfDBText source = Made(session, "(1 . \"ROT\") (10 100.0 0.0 0.0) (40 . 5.0) (41 . 0.5)");
            DxfDBText aligned = Held(session, 3, 20);
            DxfDBText fitted = Held(session, 5, 40);
            double height = aligned.Height;
            double width = fitted.WidthFactor;

            Run(session, "MATCHPROP", new[] { source.Handle }, new[] { aligned.Handle, fitted.Handle }, Enter);

            aligned = (DxfDBText)document.FindEntity(aligned.Handle);
            Assert.Equal(0.5, aligned.WidthFactor, 9);
            Assert.Equal(2.0 * height, aligned.Height, 6);
            fitted = (DxfDBText)document.FindEntity(fitted.Handle);
            Assert.Equal(5.0, fitted.Height, 9);
            Assert.Equal(width * 3.0 / 5.0, fitted.WidthFactor, 6);
            Assert.Equal(30.0, fitted.AlignmentPoint.X, 9);
            Run(session, "U");
            Assert.Equal(height, ((DxfDBText)document.FindEntity(aligned.Handle)).Height, 9);
            Assert.Equal(width, ((DxfDBText)document.FindEntity(fitted.Handle)).WidthFactor, 9);
            Run(session, "REDO");
            Assert.Equal(2.0 * height, ((DxfDBText)document.FindEntity(aligned.Handle)).Height, 6);
        }

        [Fact]
        public void FindAndReplaceInWordsHeldByTwoPointsFitsThemAgain()
        {
            CadCommandSession session = Words(out CadDocument document);
            DxfDBText aligned = Held(session, 3, 20);
            double height = aligned.Height;
            var options = new CadFindOptions();

            CadEditResult result = CadFind.ReplaceAll(
                document,
                CadFind.Find(document, "ABCD", options, CadFindScope.EntireDrawing),
                "ABCD",
                "ABCDABCD",
                options
            );

            Assert.True(result.Succeeded, result.Message);
            aligned = (DxfDBText)document.FindEntity(aligned.Handle);
            Assert.InRange(aligned.Height, 0.4 * height, 0.6 * height);
            Assert.Equal(30.0, aligned.AlignmentPoint.X, 9);
        }

        // A field of an aligned text's Rotation reads the angle of its two points.
        [Fact]
        public void TheRotationOfAlignedWordsIsThatOfTheirPoints()
        {
            CadCommandSession session = Words(out CadDocument document);
            DxfDBText aligned = Made(session, "(1 . \"ABCD\") (40 . 3.0) (10 0.0 0.0 0.0) (11 30.0 30.0 0.0) (72 . 3)");

            Assert.Equal(Math.PI / 4.0, aligned.Rotation, 9);
            DxfDBText label = Made(session, "(1 . \"x\") (40 . 3.0) (10 0.0 90.0 0.0)");
            string number = Convert.ToUInt64(aligned.Handle, 16).ToString(CultureInfo.InvariantCulture);

            Assert.True(
                CadFields.Set(
                    label,
                    "%<\\AcObjProp Object(%<\\_ObjId " + number + ">%).Rotation \\f \"%au0%pr1\">%",
                    new CadFieldContext(document, CadFieldContexts.Demand) { Culture = CultureInfo.InvariantCulture }
                )
            );
            Assert.Equal("45.0", label.TextString);
        }

        // AutoCAD 2021 (c16/ac/q.out; c14/review1): entnext of an entity ERASE took out gives the next one there.
        [Fact]
        public void EntnextOfWhatEraseTookOutGivesTheNextOne()
        {
            CadCommandSession session = Session(Blank());
            var lines = new List<string>();

            for (int i = 0; i < 4; i++)
            {
                session.Feed("!(entmake '((0 . \"LINE\") (10 0.0 " + i + ".0 0.0) (11 10.0 " + i + ".0 0.0)))");
                lines.Add(session.Document.Database.ModelSpace.OfType<DxfLine>().Last().Handle);
                session.Feed("!(setq l" + i + " (entlast))");
            }

            Run(session, "ERASE", new[] { lines[1], lines[2] }, Enter);

            Assert.Equal("T", LispEntityTests.Value(session, "(equal (entnext l1) l3)"));
            Assert.Equal("T", LispEntityTests.Value(session, "(equal (entnext l2) l3)"));
            Run(session, "ERASE", new[] { lines[3] }, Enter);
            Assert.Equal("nil", LispEntityTests.Value(session, "(entnext l3)"));
            session.Feed("!(entmake '((0 . \"LINE\") (10 0.0 9.0 0.0) (11 10.0 9.0 0.0)))");
            Assert.Equal("T", LispEntityTests.Value(session, "(equal (entnext l3) (entlast))"));
        }

        [Fact]
        public void EntnextOfAnErasedEntityOfAFileGivesTheNextOne()
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            for (int i = 0; i < 3; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
            }

            string path = Path.Combine(_folder, "lines.dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);
            session.Feed("!(setq a (entnext) b (entnext a) c (entnext b))");

            Run(session, "ERASE", new[] { document.Database.ModelSpace.OfType<DxfLine>().First().Handle }, Enter);

            Assert.Equal("T", LispEntityTests.Value(session, "(equal (entnext a) b)"));
            Run(session, "U");
            Assert.Equal("T", LispEntityTests.Value(session, "(equal (entnext a) b)"));
        }

        [Fact]
        public void GdtIsOneOfAutoCadsOwnShxFonts()
        {
            var fonts = new CadFonts(null, CadFonts.BuiltInName, null, family => true);

            Assert.False(fonts.IsFamilyName("gdt"));
            Assert.True(fonts.IsFamilyName("Tahoma"));
        }
    }
}
