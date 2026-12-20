using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// CPLOTSTYLE, PLOTSTYLE and -PLOTSTYLE as AutoCAD 2021 answered them in accoreconsole (UI-14): the plot style new objects take
    /// in a drawing of named plot styles, ByLayer until it is set; ByColor and read only in one plotted by colour; the names
    /// of the layout's plot style table; the header AutoCAD writes (<c>$CEPSNTYPE</c>, <c>$CEPSNID</c>) and the group 390 a new
    /// object is given.
    /// </summary>
    public class CurrentPlotStyleTests
    {
        /// <summary>A drawing of named plot styles whose model layout names monochrome.stb: its Normal and Style 1.</summary>
        private static CadDocument Named(string table = "monochrome.stb")
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            CadDocument document = CadDocument.From(db, "named.dxf");

            if (table != null)
            {
                CadPlotSettings.LayoutOf(document, document.CurrentSpace).CurrentStyleSheet = table;
            }

            return document;
        }

        private static string Value(CadCommandSession session, string name) =>
            session.Registry.FindVariable(name).GetValue(session);

        private static string Header(CadDocument document, string name) =>
            document.Database.GetHeader(name)?[0].Value.Trim();

        private static string HandleOf(CadDocument document, string name) =>
            document
                .Database.PlotStyleNameDictionary.Where(e => e.Key == name)
                .Select(e => e.Value.Handle)
                .FirstOrDefault();

        private static DxfEntity DrawLine(CadCommandSession session)
        {
            Run(session, "LINE", new GeoPoint2(0, 0), new GeoPoint2(10, 0), Enter);
            return All<DxfLine>(session.Document.ModelSpace).Last();
        }

        /// <summary>A group of an entity as the drawing writes it: the value after the code in the entity's own records, null where it has none.</summary>
        private static string Group(CadDocument document, DxfEntity entity, int code)
        {
            string text = document.Database.ToText().Replace("\r\n", "\n");
            int start = text.IndexOf("\n  5\n" + entity.Handle + "\n", StringComparison.Ordinal);
            Assert.True(start >= 0);
            int end = text.IndexOf("\n  0\n", start, StringComparison.Ordinal);
            Match found = Regex.Match(text.Substring(start, end - start), "\n" + code + "\n([^\n]*)\n");
            return found.Success ? found.Groups[1].Value.Trim() : null;
        }

        [Fact]
        public void Cplotstyle_ReadsByLayerInANamedDrawing_AndByColorInOnePlottedByColor()
        {
            CadCommandSession named = Session(Named());
            Assert.NotNull(named.Registry.FindVariable("CPLOTSTYLE"));
            Assert.Equal("\"ByLayer\"", Value(named, "CPLOTSTYLE"));
            Assert.Equal("ByLayer", named.Registry.FindVariable("CPLOTSTYLE").ValueForLisp(named));

            CadCommandSession byColor = Session(Blank());
            Assert.Equal("\"ByColor\"", Value(byColor, "CPLOTSTYLE"));
            Assert.Equal("ByColor", byColor.Registry.FindVariable("CPLOTSTYLE").ValueForLisp(byColor));
        }

        [Fact]
        public void Setvar_TakesByBlockNormalAndAStyleOfTheTable_AsTheHeaderAutoCadWrites()
        {
            CadDocument document = Named();
            CadCommandSession session = Session(document);

            Run(session, "SETVAR", "CPLOTSTYLE", "byblock");
            Assert.Equal("\"ByBlock\"", Value(session, "CPLOTSTYLE"));
            Assert.Equal("1", Header(document, "$CEPSNTYPE"));

            // Normal is a style by handle, as AutoCAD writes it: type 3 and the handle of its entry.
            Run(session, "SETVAR", "CPLOTSTYLE", "NORMAL");
            Assert.Equal("\"Normal\"", Value(session, "CPLOTSTYLE"));
            Assert.Equal("3", Header(document, "$CEPSNTYPE"));
            Assert.Equal(HandleOf(document, "Normal"), Header(document, "$CEPSNID"));

            // A style of the table the dictionary does not hold yet is added to it, as AutoCAD adds a placeholder.
            Assert.Null(HandleOf(document, "Style 1"));
            Run(session, "SETVAR", "CPLOTSTYLE", "style 1");
            Assert.Equal("\"Style 1\"", Value(session, "CPLOTSTYLE"));
            Assert.NotNull(HandleOf(document, "Style 1"));
            Assert.Equal(HandleOf(document, "Style 1"), Header(document, "$CEPSNID"));

            Run(session, "SETVAR", "CPLOTSTYLE", "bylayer");
            Assert.Equal("\"ByLayer\"", Value(session, "CPLOTSTYLE"));
            Assert.Equal("0", Header(document, "$CEPSNTYPE"));
        }

        [Fact]
        public void Setvar_RefusesANameTheTableHasNot_AndSaysWhichTable()
        {
            CadDocument document = Named();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "CPLOTSTYLE", "Bogus");
            Assert.Contains(
                "\"Bogus\" is not defined in active plot style table <\"monochrome.stb\">.",
                session.History
            );
            Assert.Contains("Cannot set CPLOTSTYLE to that value.", session.History);
            Assert.Equal("\"ByLayer\"", Value(session, "CPLOTSTYLE"));

            // A layout with no table names only Normal, as AutoCAD answers <"None">.
            CadCommandSession none = Session(Named(null));
            Run(none, "SETVAR", "CPLOTSTYLE", "Style 1");
            Assert.Contains("\"Style 1\" is not defined in active plot style table <\"None\">.", none.History);
            Run(none, "SETVAR", "CPLOTSTYLE", "Normal");
            Assert.Equal("\"Normal\"", Value(none, "CPLOTSTYLE"));
        }

        [Fact]
        public void InADrawingPlottedByColor_CplotstyleIsReadOnly_AndSetvarOfItChangesNothingNorStampsTheNextObject()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "CPLOTSTYLE");
            Assert.Contains("CPLOTSTYLE = \"ByColor\" (read only)", session.History);
            Assert.Equal("Cannot change CPLOTSTYLE while in color-dependent mode.", session.History.Last());
            Assert.False(session.IsRunning);

            // AutoLISP's setvar answers and leaves it as it was (AutoCAD 2021 answers so too, but its next object takes the style).
            CadSystemVariable variable = session.Registry.FindVariable("CPLOTSTYLE");
            Assert.True(variable.SetFromLisp(session, "Normal"));
            Assert.Equal("\"ByColor\"", Value(session, "CPLOTSTYLE"));
            Assert.Null(document.Database.GetHeader("$CEPSNTYPE"));
        }

        [Fact]
        public void MinusPlotstyle_SaysTheCurrentStyle_ListsTheNames_AndSetsOneUntilEnter()
        {
            CadDocument document = Named();
            CadCommandSession session = Session(document);

            Run(session, "-PLOTSTYLE");
            Assert.Contains("Current plot style is \"ByLayer\"", session.History);
            Assert.Equal("Enter an option [?/Current]:", session.PromptText);

            Run(session, "?");
            Assert.Contains("Plot Styles:", session.History);
            int list = session.History.ToList().LastIndexOf("Plot Styles:");
            Assert.Equal(
                new[] { "ByLayer", "ByBlock", "Normal", "Style 1" },
                session.History.Skip(list + 2).Take(4).ToArray()
            );
            Assert.Equal("Enter an option [?/Current]:", session.PromptText);

            Run(session, "Current");
            Assert.Equal("Set current plot style:", session.PromptText);
            Run(session, "Bogus");
            Assert.Contains("Unknown plot style.", session.History);
            Assert.Equal("Set current plot style:", session.PromptText);

            Run(session, "style 1");
            Assert.Contains("Current plot style is \"Style 1\"", session.History);
            Assert.Equal("Enter an option [?/Current]:", session.PromptText);
            Assert.Equal("\"Style 1\"", Value(session, "CPLOTSTYLE"));

            Run(session, Enter);
            Assert.False(session.IsRunning);

            // One undo step takes the style back.
            Assert.True(document.Undo());
            Assert.Equal("\"ByLayer\"", Value(session, "CPLOTSTYLE"));
        }

        [Fact]
        public void Plotstyle_FallsBackToThePromptsOfMinusPlotstyle_AndInAColourDrawingOnlySaysWhyItHasNone()
        {
            CadCommandSession named = Session(Named());
            Run(named, "PLOTSTYLE");
            Assert.Equal("Enter an option [?/Current]:", named.PromptText);
            Run(named, Esc);

            CadCommandSession byColor = Session(Blank());
            Run(byColor, "-PLOTSTYLE");
            Assert.False(byColor.IsRunning);
            Assert.Contains(
                "Plot styles are mapped to an object's color property when in color-dependent",
                byColor.History
            );
            Assert.Contains("plot style table attached to your drawing.", byColor.History);
        }

        [Fact]
        public void NewObjects_TakeCplotstyle_ByBlockAsGroup380_AStyleAsGroup390_ByLayerNeither()
        {
            CadDocument document = Named();
            CadCommandSession session = Session(document);

            DxfEntity plain = DrawLine(session);
            Assert.Null(Group(document, plain, 380));
            Assert.Null(Group(document, plain, 390));

            Run(session, "SETVAR", "CPLOTSTYLE", "ByBlock");
            DxfEntity byBlock = DrawLine(session);
            Assert.Equal("1", Group(document, byBlock, 380));
            Assert.Null(Group(document, byBlock, 390));

            Run(session, "SETVAR", "CPLOTSTYLE", "Style 1");
            DxfEntity styled = DrawLine(session);
            Assert.Null(Group(document, styled, 380));
            Assert.Equal(HandleOf(document, "Style 1"), Group(document, styled, 390));
            Assert.Equal("Style 1", CadProperties.EntityPlotStyleText(document.Database, styled));

            // Entities drawn before keep what they had.
            Assert.Null(Group(document, plain, 390));
        }

        [Fact]
        public void NewObjectsOfEveryKindACommandDraws_TakeCplotstyle()
        {
            CadDocument document = Named();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "CPLOTSTYLE", "Normal");
            string normal = HandleOf(document, "Normal");

            Run(session, "CIRCLE", new GeoPoint2(0, 0), "5");
            Run(session, "RECTANG", new GeoPoint2(20, 0), new GeoPoint2(30, 10));
            Run(session, "TEXT", new GeoPoint2(0, 20), "2.5", "0", "Hello", Enter);

            foreach (DxfEntity entity in document.ModelSpace.Block)
            {
                Assert.Equal(normal, Group(document, entity, 390));
            }

            Assert.True(document.ModelSpace.Block.Count() >= 3);
        }

        [Fact]
        public void ADimensionAndABlockReference_TakeCplotstyle_AsTheirLinesDo()
        {
            CadDocument document = Named();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "CPLOTSTYLE", "Style 1");
            string style = HandleOf(document, "Style 1");

            Run(session, "DIMLINEAR", new GeoPoint2(0, 0), new GeoPoint2(20, 0), new GeoPoint2(10, 5));
            DxfDimension dimension = All<DxfDimension>(document.ModelSpace).Single();
            Assert.Equal(style, Group(document, dimension, 390));

            Run(session, "-BLOCK", "B1", new GeoPoint2(0, 0), new[] { dimension.Handle }, Enter);
            Run(session, "-INSERT", "B1", new GeoPoint2(50, 0), "1", "1", "0");
            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Single();
            Assert.Equal(style, Group(document, insert, 390));
        }

        [Fact]
        public void Cplotstyle_SurvivesTheDrawingBeingWrittenAndReadAgain()
        {
            CadDocument document = Named();
            Run(Session(document), "SETVAR", "CPLOTSTYLE", "Style 1");

            CadDocument again = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "again.dxf");
            Assert.Equal("Style 1", CadCurrentPlotStyle.Text(again.Database));
            Assert.Equal("\"Style 1\"", Value(Session(again), "CPLOTSTYLE"));
        }

        [Theory]
        [InlineData("1", null)]
        [InlineData("3", "Normal")]
        public void ADrawingPlottedByColor_WhoseHeaderHoldsACurrentStyle_StampsNoNewObject(string type, string style)
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$CEPSNTYPE", new DxfTypedValue(380, type));

            if (style != null)
            {
                string handle = db
                    .PlotStyleNameDictionary.Where(e => e.Key == style)
                    .Select(e => e.Value.Handle)
                    .Single();
                db.SetHeader("$CEPSNID", new DxfTypedValue(390, handle));
            }

            CadDocument document = CadDocument.From(db, "colour-header.dxf");
            Assert.True(document.Database.PlotStyleMode);
            DxfEntity line = DrawLine(Session(document));
            Assert.Null(Group(document, line, 380));
            Assert.Null(Group(document, line, 390));
        }

        [Fact]
        public void Undo_TakesBackCplotstyleAndThePlaceholderItAddedToTheDictionary()
        {
            CadDocument document = Named();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "CPLOTSTYLE", "Style 1");
            Assert.NotNull(HandleOf(document, "Style 1"));

            Assert.True(document.Undo());
            Assert.Null(HandleOf(document, "Style 1"));
            Assert.Equal("\"ByLayer\"", Value(session, "CPLOTSTYLE"));
        }

        [Fact]
        public void TheHeaderGetsItsTypeBeforeItsId_AsAutoCadWritesThem()
        {
            CadDocument document = Named();
            Run(Session(document), "SETVAR", "CPLOTSTYLE", "Style 1");
            string text = document.Database.ToText();
            int type = text.IndexOf("$CEPSNTYPE", StringComparison.Ordinal);
            int id = text.IndexOf("$CEPSNID", StringComparison.Ordinal);
            Assert.True(type >= 0 && id > type);
        }

        [Fact]
        public void PropertiesPalette_OffersAnObjectTheSameNamesAsTheRibbonAndNothingSelected()
        {
            CadDocument document = Named();
            DxfEntity line = DrawLine(Session(document));
            CadPropertyRow row = CadProperties
                .Describe(document, null, new[] { line.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == "Plot style");
            Assert.Equal(new[] { "ByLayer", "ByBlock", "Normal", "Style 1" }, row.Choices);
            Assert.Equal(PlotStyleRow(document).Choices, row.Choices);
        }

        [Fact]
        public void Entmake_TakesNoCplotstyle_AsAutoCad2021DoesNotInTheNamedDrawing()
        {
            // AutoCAD 2021, accoreconsole: with CPLOTSTYLE Normal or ByBlock an entmade LINE has no group 390 and no 380.
            CadDocument document = Named();
            CadCommandSession session = Session(document);

            foreach (string style in new[] { "Normal", "ByBlock" })
            {
                session.Feed("(setvar \"CPLOTSTYLE\" \"" + style + "\")");
                session.Feed("(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 1 0)))");
                DxfEntity made = All<DxfLine>(document.ModelSpace).Last();
                Assert.Null(Group(document, made, 380));
                Assert.Null(Group(document, made, 390));
            }
        }

        [Fact]
        public void TheNamesOfATable_AreReadAgainWhenItsFileIsWritten_AndNotBefore()
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cps-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(folder);

            try
            {
                string path = System.IO.Path.Combine(folder, "mine.stb");
                CadPlotStyleSheet sheet = CadPlotStyleSheet.NewNamed();
                sheet.AddStyle("Alpha");
                sheet.Save(path);

                CadDocument document = Named("mine.stb");
                document.PlotStyleFolder = folder;
                Assert.Equal(new[] { "ByLayer", "ByBlock", "Normal", "Alpha" }, CadCurrentPlotStyle.Names(document));

                sheet.AddStyle("Beta");
                sheet.Save(path);
                System.IO.File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
                Assert.Equal(
                    new[] { "ByLayer", "ByBlock", "Normal", "Alpha", "Beta" },
                    CadCurrentPlotStyle.Names(document)
                );

                // A table whose file is gone is no longer listed from the file: the dictionary names stand in.
                System.IO.File.Delete(path);
                Assert.Equal(new[] { "ByLayer", "ByBlock", "Normal" }, CadCurrentPlotStyle.Names(document));
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void NewObjects_OfADrawingPlottedByColor_TakeNoPlotStyle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            DxfEntity line = DrawLine(session);
            Assert.Null(Group(document, line, 380));
            Assert.Null(Group(document, line, 390));
        }

        [Fact]
        public void PropertiesPalette_WithNothingSelected_ShowsCplotstyleAndSetsIt_InANamedDrawing()
        {
            CadDocument document = Named();
            CadPropertyRow row = PlotStyleRow(document);
            Assert.Equal("ByLayer", row.Value);
            Assert.False(row.IsReadOnly);
            Assert.Equal(new[] { "ByLayer", "ByBlock", "Normal", "Style 1" }, row.Choices);

            CadEditResult set = CadPropertyEditor.Set(document, null, "Plot style", "Style 1");
            Assert.True(set.Succeeded, set.Message);
            Assert.Equal("Style 1", PlotStyleRow(document).Value);
            Assert.Equal("\"Style 1\"", Value(Session(document), "CPLOTSTYLE"));

            CadEditResult refused = CadPropertyEditor.Set(document, null, "Plot style", "Bogus");
            Assert.False(refused.Succeeded);
            Assert.Equal("Style 1", PlotStyleRow(document).Value);

            Assert.True(document.Undo());
            Assert.Equal("ByLayer", PlotStyleRow(document).Value);
        }

        [Fact]
        public void PropertiesPalette_GivesAnObjectAStyleOfTheTableTheDictionaryHasNotYet_AndAddsItToTheDictionary()
        {
            CadDocument document = Named();
            CadCommandSession session = Session(document);
            DxfEntity line = DrawLine(session);
            Assert.Null(HandleOf(document, "Style 1"));

            CadEditResult set = CadPropertyEditor.Set(document, new[] { line.Handle }, "Plot style", "style 1");
            Assert.True(set.Succeeded, set.Message);
            Assert.NotNull(HandleOf(document, "Style 1"));
            Assert.Equal(HandleOf(document, "Style 1"), Group(document, line, 390));
            Assert.Equal("Style 1", CadProperties.EntityPlotStyleText(document.Database, line));

            Assert.False(CadPropertyEditor.Set(document, new[] { line.Handle }, "Plot style", "Bogus").Succeeded);
        }

        [Fact]
        public void PropertiesPalette_WithNothingSelected_ShowsByColorReadOnly_InADrawingPlottedByColor()
        {
            CadDocument document = Blank();
            CadPropertyRow row = PlotStyleRow(document);
            Assert.Equal("ByColor", row.Value);
            Assert.True(row.IsReadOnly);
            Assert.False(CadPropertyEditor.Set(document, null, "Plot style", "Normal").Succeeded);
        }

        private static CadPropertyRow PlotStyleRow(CadDocument document) =>
            CadProperties
                .Describe(document, null, null)
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == "Plot style");
    }
}
