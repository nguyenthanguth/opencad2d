using System;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The members of the document and the application an office routine calls: <c>Layouts</c>, <c>ActiveLayout</c>,
    /// <c>GetVariable</c>, <c>SetVariable</c>, <c>Regen</c> and <c>ZoomExtents</c>. accoreconsole has no object model, so what
    /// they give is AutoCAD's documented behaviour, and a row the documentation does not decide is marked <c>ours</c>.
    /// </summary>
    public sealed class LispActiveXDocumentMembersTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Loaded()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq app (vlax-get-acad-object) doc (vla-get-ActiveDocument app))");
            Value(session, "(command \"_.-LAYOUT\" \"_N\" \"Second\")");
            return session;
        }

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form.Length > 0 && form[0] != '(' && form[0] != '!' ? "!" + form : form);
            string text = string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
            return Regex.Replace(text, @"(#<VLA-OBJECT \w+) [0-9a-f]{16}>", "$1 @>");
        }

        [Fact]
        public void Layouts_ListsModelFirstThenTheTabsInTheirOrder()
        {
            CadCommandSession session = Loaded();

            Assert.Equal("#<VLA-OBJECT IAcadLayouts @>", Value(session, "(vla-get-Layouts doc)"));
            Assert.Equal(
                "(\"Model\" \"Layout1\" \"Second\")",
                Value(
                    session,
                    "(progn (setq names nil) (vlax-for l (vla-get-Layouts doc) (setq names (cons (vla-get-Name l) names))) (reverse names))"
                )
            );
            Assert.Equal("3", Value(session, "(vla-get-Count (vla-get-Layouts doc))"));
        }

        [Fact]
        public void LayoutsItem_TakesANameOrAnIndex_AndRefusesTheOthers()
        {
            CadCommandSession session = Loaded();

            Assert.Equal("\"Second\"", Value(session, "(vla-get-Name (vla-Item (vla-get-Layouts doc) \"second\"))"));
            Assert.Equal("\"Model\"", Value(session, "(vla-get-Name (vla-Item (vla-get-Layouts doc) 0))"));
            Assert.Equal("\"Second\"", Value(session, "(vla-get-Name (vla-Item (vla-get-Layouts doc) 2))"));
            Assert.Equal(
                "; error: Automation Error. Key not found",
                Value(session, "(vla-Item (vla-get-Layouts doc) \"NOSUCH\")")
            );
            Assert.Equal(
                "; error: Automation Error. Description was not provided.",
                Value(session, "(vla-Item (vla-get-Layouts doc) 9)")
            );
        }

        [Fact]
        public void ALayout_HasItsNameTabOrderAndWhetherItIsModel()
        {
            CadCommandSession session = Loaded();
            Value(session, "(setq lay (vla-Item (vla-get-Layouts doc) \"Second\"))");

            Assert.Equal("#<VLA-OBJECT IAcadLayout @>", Value(session, "lay"));
            Assert.Equal("2", Value(session, "(vla-get-TabOrder lay)"));
            Assert.Equal(":vlax-false", Value(session, "(vla-get-ModelType lay)"));
            Assert.Equal(
                ":vlax-true",
                Value(session, "(vla-get-ModelType (vla-Item (vla-get-Layouts doc) \"Model\"))")
            );
            Assert.Equal("0", Value(session, "(vla-get-TabOrder (vla-Item (vla-get-Layouts doc) \"Model\"))"));

            // ours: the block of a layout is the one the Block collection holds for it
            Assert.Equal("T", Value(session, "(equal (vla-get-Block lay) (vla-get-Block lay))"));
            Assert.Equal(":vlax-true", Value(session, "(vla-get-IsLayout (vla-get-Block lay))"));
        }

        [Fact]
        public void LayoutsAdd_MakesTheLayoutAtTheEndOfTheTabs_AndRefusesANameInUse()
        {
            CadCommandSession session = Loaded();

            Assert.Equal("#<VLA-OBJECT IAcadLayout @>", Value(session, "(vla-Add (vla-get-Layouts doc) \"Plan\")"));
            Assert.Equal("(\"Layout1\" \"Second\" \"Plan\")", Value(session, "(layoutlist)"));
            Assert.StartsWith("; error: Automation Error.", Value(session, "(vla-Add (vla-get-Layouts doc) \"plan\")"));
        }

        [Fact]
        public void ActiveLayout_IsTheTabShown_AndSettingItShowsAnother()
        {
            CadCommandSession session = Loaded();

            Assert.Equal("\"Model\"", Value(session, "(vla-get-Name (vla-get-ActiveLayout doc))"));

            Value(session, "(vla-put-ActiveLayout doc (vla-Item (vla-get-Layouts doc) \"Second\"))");

            Assert.Equal("\"Second\"", Value(session, "(getvar \"CTAB\")"));
            Assert.Equal("\"Second\"", Value(session, "(vla-get-Name (vla-get-ActiveLayout doc))"));

            Value(session, "(vla-put-ActiveLayout doc (vla-Item (vla-get-Layouts doc) \"Model\"))");

            Assert.Equal("\"Model\"", Value(session, "(getvar \"CTAB\")"));
        }

        [Fact]
        public void GetVariable_GivesAVariantOfTheTypeAutoCadsVariableHas()
        {
            CadCommandSession session = Loaded();

            Assert.Equal("1", Value(session, "(vlax-variant-value (vla-GetVariable doc \"TILEMODE\"))"));
            Assert.Equal("2", Value(session, "(vlax-variant-type (vla-GetVariable doc \"TILEMODE\"))"));
            Assert.Equal("\"Model\"", Value(session, "(vlax-variant-value (vla-GetVariable doc \"ctab\"))"));
            Assert.Equal("8", Value(session, "(vlax-variant-type (vla-GetVariable doc \"CTAB\"))"));
            Assert.Equal("5", Value(session, "(vlax-variant-type (vla-GetVariable doc \"LTSCALE\"))"));
            Assert.Equal("1.0", Value(session, "(vlax-variant-value (vla-GetVariable doc \"LTSCALE\"))"));
            Assert.StartsWith("; error: Automation Error.", Value(session, "(vla-GetVariable doc \"NOSUCHVAR\")"));
        }

        [Fact]
        public void SetVariable_TakesANumberOrAVariant_AndRefusesWhatSetvarRefuses()
        {
            CadCommandSession session = Loaded();

            Value(session, "(vla-SetVariable doc \"LTSCALE\" 2.5)");
            Assert.Equal("2.5", Value(session, "(getvar \"LTSCALE\")"));

            Value(session, "(vla-SetVariable doc \"LTSCALE\" (vlax-make-variant 3.0 vlax-vbDouble))");
            Assert.Equal("3.0", Value(session, "(getvar \"LTSCALE\")"));

            Assert.Equal("nil", Value(session, "(vla-SetVariable doc \"USERI1\" 7)"));
            Assert.Equal("7", Value(session, "(getvar \"USERI1\")"));
            Assert.StartsWith("; error:", Value(session, "(vla-SetVariable doc \"NOSUCHVAR\" 1)"));
        }

        [Fact]
        public void Regen_GivesNil_ForEitherViewportsConstant()
        {
            CadCommandSession session = Loaded();

            Assert.Equal("nil", Value(session, "(vla-Regen doc acAllViewports)"));
            Assert.Equal("nil", Value(session, "(vla-Regen doc acActiveViewport)"));
        }

        [Fact]
        public void ZoomExtents_ShowsTheDrawingAsTheCommandDoes()
        {
            CadCommandSession member = Loaded();
            Value(member, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 400.0 300.0 0.0)))");
            CadCommandSession typed = Loaded();
            Value(typed, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 400.0 300.0 0.0)))");

            Assert.Equal("nil", Value(member, "(vla-ZoomExtents app)"));
            Value(typed, "(command \"_.ZOOM\" \"_E\")");

            Assert.Equal(Value(typed, "(getvar \"VIEWCTR\")"), Value(member, "(getvar \"VIEWCTR\")"));
            Assert.Equal(Value(typed, "(getvar \"VIEWSIZE\")"), Value(member, "(getvar \"VIEWSIZE\")"));
        }
    }
}
