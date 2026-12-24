using System;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmake</c> and <c>entmakex</c> make a page setup (PLOTSETTINGS) and a book colour (DBCOLOR), which <c>dictadd</c> puts in
    /// ACAD_PLOTSETTINGS and ACAD_COLOR, reading the list as AutoCAD 2021 does (console, 2026-12-25).
    /// </summary>
    public sealed class LispEntmakeSettingsObjectTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private const string Setup = "(0 . \"PLOTSETTINGS\") (100 . \"AcDbPlotSettings\")";

        private const string Colour = "(0 . \"DBCOLOR\") (100 . \"AcDbColor\")";

        private static CadCommandSession NewSession()
        {
            var session = new CadCommandSession(CadDocument.From(CadTemplate.CreateMetric(), "em2f.dxf"));
            session.Feed("(defun body (e) (cdr (member (assoc 100 (entget e)) (entget e))))");
            return session;
        }

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History[session.History.Count - 1];
        }

        private static string Body(CadCommandSession session, string groups) =>
            Ask(session, "(if (setq e (entmakex '(" + groups + "))) (body e))");

        [Fact]
        public void APageSetupOfItsMarkerAlone_HasAutoCadsDefaults_AndTheNonePlotter()
        {
            Assert.Equal(
                "((1 . \"\") (2 . \"none_device\") (4 . \"\") (40 . 0.0) (41 . 0.0) "
                    + "(42 . 0.0) (43 . 0.0) (44 . 0.0) (45 . 0.0) (46 . 0.0) (47 . 0.0) (48 . 0.0) (49 . 0.0) "
                    + "(140 . 0.0) (141 . 0.0) (142 . 1.0) (143 . 1.0) (70 . 688) (72 . 0) (73 . 0) (74 . 5) (7 . \"\") "
                    + "(75 . 16) (147 . 1.0) (76 . 0) (77 . 2) (78 . 300) (148 . 0.0) (149 . 0.0))",
                Body(NewSession(), Setup)
            );
        }

        [Theory]
        [InlineData("(70 . -1)", "70", "(32511)")]
        [InlineData("(142 . 0.0)", "142", "(1.0)")]
        [InlineData("(142 . -2.0)", "142", "(-2.0)")]
        [InlineData("(72 . -1)", "72", "(-1)")]
        public void APageSetup_KeepsItsValuesAsAutoCadDoes(string groups, string code, string expected)
        {
            CadCommandSession session = NewSession();
            Body(session, Setup + " " + groups);

            Assert.Equal(
                expected,
                Ask(session, "(mapcar 'cdr (vl-remove-if-not '(lambda (g) (= (car g) " + code + ")) (entget e)))")
            );
        }

        [Theory]
        [InlineData("(6 . \"view\")")]
        [InlineData("(90 . 1)")]
        public void AGroupAPageSetupDoesNotHave_MakesNothing(string groups)
        {
            Assert.Equal("nil", Body(NewSession(), Setup + " " + groups));
        }

        [Fact]
        public void APageSetupAddedToItsDictionary_IsAPageSetupOfTheDrawing_AndUndoTakesItAway()
        {
            CadCommandSession session = NewSession();
            CadDocument document = session.Document;

            // As a routine does in AutoCAD, whose drawings all have the dictionary.
            session.Feed(
                "(progn (setq d (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_PLOTSETTINGS\")))) "
                    + "(dictadd d \"Mine\" (entmakex '("
                    + Setup
                    + " (1 . \"Mine\") (4 . \"ISO_A4_(210.00_x_297.00_MM)\") (44 . 210.0) (45 . 297.0)))) (princ))"
            );

            Assert.Contains("Mine", CadPlotSettings.PageSetupNames(document));

            Assert.True(document.Undo());

            Assert.DoesNotContain("Mine", CadPlotSettings.PageSetupNames(document));
            Assert.True(document.Redo());
            Assert.Contains("Mine", CadPlotSettings.PageSetupNames(document));

            // -PLOT in a layout takes it by its name and plots its sheet.
            var plots = new System.Collections.Generic.List<object>();
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PLOT")
                {
                    plots.Add(e.Payload);
                    e.Handled = true;
                }
            };
            session.Feed("(setvar \"TILEMODE\" 0)");

            foreach (string line in new[] { "-PLOT", "N", "", "Mine", CadPlotSettings.PdfDevice, "N", "N", "Y" })
            {
                session.Feed(line);
            }

            CadPlotJob plot = Assert.IsType<CadPlotJob>(Assert.Single(plots));
            Assert.Equal("Mine", plot.Settings.PageSetupName);
            Assert.Equal("ISO_A4_(210.00_x_297.00_MM)", plot.Settings.Paper.CanonicalName);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ANewDrawing_HasTheDictionariesOfPageSetupsAndBookColours_AsAutoCadsDo(bool metric)
        {
            var session = new CadCommandSession(
                CadDocument.From(metric ? CadTemplate.CreateMetric() : CadTemplate.CreateImperial(), "em2f.dxf")
            );

            foreach (string name in new[] { "ACAD_PLOTSETTINGS", "ACAD_COLOR" })
            {
                Assert.Equal(
                    "\"DICTIONARY\"",
                    Ask(session, "(cdr (assoc 0 (dictsearch (namedobjdict) \"" + name + "\")))")
                );
            }

            Assert.Equal(
                "T",
                Ask(
                    session,
                    "(if (dictadd (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_COLOR\"))) \"BOOK$NAME\" "
                        + "(entmakex '("
                        + Colour
                        + " (62 . 3)))) T)"
                )
            );
        }

        [Theory]
        // A 62 sets the index, a true colour after it gives the nearest, the book's name stands only after a true colour.
        [InlineData("", "((62 . 256))")]
        [InlineData("(62 . 3) (420 . 255) (430 . \"BOOK$NAME\")", "((62 . 5) (420 . 255) (430 . \"BOOK$NAME\"))")]
        [InlineData("(420 . 255)", "((62 . 256))")]
        [InlineData("(420 . 255) (62 . 3)", "((62 . 3))")]
        [InlineData("(62 . 3) (430 . \"B$N\") (420 . 255)", "((62 . 3))")]
        [InlineData("(62 . 3) (420 . 255) (430 . \"nodollar\")", "((62 . 5) (420 . 255))")]
        [InlineData("(62 . 300)", "((62 . 256))")]
        [InlineData("(62 . 3) (8 . \"0\") (70 . 1)", "((62 . 3))")]
        public void ABookColour_IsReadInTheOrderOfItsList(string groups, string expected)
        {
            Assert.Equal(expected, Body(NewSession(), Colour + " " + groups));
        }
    }
}
