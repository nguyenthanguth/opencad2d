using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Small points of AutoLISP, selection and the imperial template, as AutoCAD 2021 has them in accoreconsole.</summary>
    public class LispSmallAsAutoCadTests
    {
        private static CadCommandSession Drawn() => Session(CadDocument.From(new DxfDatabase("AC1027"), "small.dxf"));

        private static int Count(CadCommandSession session) =>
            session.Document.ModelSpace.Block.Count(e => !e.IsErased);

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed("(progn (princ \"\\n#V \") (prin1 " + form + ") (princ))");
            return session.History.Skip(before).Last(l => l.StartsWith("#V ", StringComparison.Ordinal)).Substring(3);
        }

        [Fact]
        public void Entdel_OfAnObjectUTookBack_BringsItBack_AndUAndRedoTakeItAway()
        {
            CadCommandSession session = Drawn();
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 5), P(10, 5), Enter);
            session.Feed("(setq b (entlast))");
            Run(session, "U");
            Assert.Equal(1, Count(session));

            Assert.Equal("T", Value(session, "(if (entdel b) T)"));
            Assert.Equal(2, Count(session));
            Assert.Equal("5.0", Value(session, "(caddr (assoc 10 (entget b)))"));
            Run(session, "U");
            Assert.Equal(1, Count(session));
            Run(session, "REDO");
            Assert.Equal(2, Count(session));
            Assert.Equal("T", Value(session, "(if (entdel b) T)"));
            Assert.Equal(1, Count(session));
        }

        [Fact]
        public void Entdel_OfAnObjectUTookBack_IsNil_WhereItCannotBeHeldAnyMore()
        {
            CadCommandSession session = Drawn();
            session.Feed("(setq b (entmakex '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0))))");
            Run(session, "U");
            Run(session, "LINE", P(0, 5), P(10, 5), Enter);
            Assert.Equal("nil", Value(session, "(entdel b)"));
        }

        private static CadCommandSession Hatched()
        {
            CadCommandSession session = Drawn();
            session.Feed("(command \"_.PLINE\" \"0,0\" \"20,0\" \"20,20\" \"0,20\" \"_C\")");
            session.Feed("(setq b (entlast))");
            session.Feed("(command \"_.ZOOM\" \"_C\" \"10,10\" 60)");
            session.Feed("(command \"_.-HATCH\" \"_P\" \"_S\" \"_S\" b \"\" \"\")");
            session.Feed("(setq h (entlast))");
            return session;
        }

        // What is said of the hatch and the boundary: group 71 and whether the boundary names the hatch among its reactors.
        private static string Tied(CadCommandSession session)
        {
            var document = session.Document;
            DxfHatch hatch = document.ModelSpace.Block.OfType<DxfHatch>().Single(h => !h.IsErased);
            DxfEntity bound = document.ModelSpace.Block.First(e => !e.IsErased && !(e is DxfHatch));
            return (hatch.Associative ? "1" : "0")
                + (bound.GetPersistentReactorIds().Contains(hatch.Handle) ? " reactor" : " none");
        }

        [Theory]
        [InlineData("(progn (entdel h) (princ))|(progn (entdel b) (princ))", "0 none")]
        [InlineData("(progn (entdel b) (princ))|(progn (entdel h) (princ))", "0 none")]
        [InlineData("(progn (entdel h) (entdel b) (princ))", "1 reactor")]
        public void Entdel_OfAHatchAndItsBoundaryErasedByErase_TiesThemOnlyWhereBothComeBackTogether(
            string forms,
            string expected
        )
        {
            CadCommandSession session = Hatched();
            session.Feed("(command \"_.ERASE\" h b \"\")");

            foreach (string form in forms.Split('|'))
            {
                session.Feed(form);
            }

            Assert.Equal(expected, Tied(session));
        }

        [Theory]
        [InlineData("h")]
        [InlineData("b")]
        public void Entdel_OfOneOfAHatchAndItsBoundaryErasedByErase_LeavesThemApart(string which)
        {
            CadCommandSession session = Hatched();
            session.Feed("(command \"_.ERASE\" " + which + " \"\")");
            session.Feed("(progn (entdel " + which + ") (princ))");
            Assert.Equal("0 none", Tied(session));

            // What a form changes is taken back with the command before it: one U takes the ERASE and the entdel.
            Run(session, "U");
            Assert.Equal("1 reactor", Tied(session));
        }

        [Fact]
        public void Oops_AndU_KeepTheHatchTied()
        {
            CadCommandSession session = Hatched();
            session.Feed("(command \"_.ERASE\" h b \"\")");
            Run(session, "OOPS");
            Assert.Equal("1 reactor", Tied(session));
        }

        // AutoCAD 2021 keeps what Select objects is given of another space out of the set: "1 was not in current space.".
        [Theory]
        [InlineData("(ssadd q)")]
        [InlineData("!s")]
        public void ASetOfAnotherSpaceTypedAtSelectObjects_IsLeftAlone(string typed)
        {
            CadCommandSession session = Drawn();
            session.Feed(
                "(setq q (entmakex '((0 . \"LINE\") (67 . 1) (410 . \"Layout1\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0))))"
            );
            session.Feed("(setq m (entmakex '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0))))");
            session.Feed("(setq s (ssadd q))");
            Run(session, "ERASE", typed, Enter);

            Assert.Equal("(T T)", Value(session, "(list (if (entget q) T) (if (entget m) T))"));
            Assert.Contains("1 was not in current space.", session.History);
        }

        // acad.dwt's Layout1 has no sheet, the device None, inches and the limits (0, 0) to (12, 9); its first visit gives it
        // a Letter sheet on its side, which is what reading its page setup says before.
        [Fact]
        public void TheImperialTemplate_Layout1ReadsAsALetterSheetInInches()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateImperial(), "imperial.dwg");
            CadSpace space = CadLayouts.Find(document, "Layout1");
            CadPlotSettings settings = CadPlotSettings.Read(document, space);

            Assert.Equal("ANSI A", settings.Paper.Name);
            Assert.Equal(DxfPlotPaperUnit.Inches, settings.PaperUnitsKind);
            Assert.True(settings.Landscape);
            Assert.Equal(25.4, settings.PaperUnits, 6);
            DxfLayout layout = document.Database.Layouts.Single(l => l.LayoutName == "Layout1");
            Assert.True(string.IsNullOrEmpty(layout.CanonicalMediaName));

            foreach (string extension in new[] { ".dxf", ".dwg" })
            {
                foreach (string version in new[] { "AC1024", "AC1032" })
                {
                    string path = Path.Combine(Path.GetTempPath(), "c38-" + Guid.NewGuid().ToString("N") + extension);

                    try
                    {
                        document.SaveAs(path, version, null);
                        CadDocument read = CadDocument.Open(path);
                        Assert.Empty(read.Database.Audit(false).Repairs);
                        Assert.Equal("ANSI A", CadPlotSettings.Read(read, CadLayouts.Find(read, "Layout1")).Paper.Name);
                    }
                    finally
                    {
                        File.Delete(path);
                    }
                }
            }
        }
    }
}
