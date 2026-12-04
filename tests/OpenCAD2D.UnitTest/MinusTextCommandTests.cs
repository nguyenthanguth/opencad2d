using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -TEXT, AutoCAD 2021's command-line single-line text command (measured in accoreconsole): same banner, start-point
    /// options (Justify, Style, hidden justification keywords, Enter to continue below the previous text), height and rotation
    /// prompts as TEXT, then one "Enter text:" line that finishes immediately instead of looping for further lines, plus
    /// LIMCHECK enforcement for -TEXT and -MTEXT.
    /// </summary>
    public sealed class MinusTextCommandTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void MinusText_AsksThePromptsOfText_TakesOneLineAndEndsImmediately()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-TEXT");

            Assert.Contains(
                "Current text style:  \"Standard\"  Text height:  2.5000  Annotative:  No  Justify:  Left",
                session.History
            );
            Assert.Equal("Specify start point of text or [Justify/Style]:", session.PromptText);
            Run(session, P(0, 0));
            Assert.Equal("Specify height <2.5000>:", session.PromptText);
            Run(session, "2.5");
            Assert.Equal("Specify rotation angle of text <0>:", session.PromptText);
            Run(session, "0");
            Assert.Equal("Enter text:", session.PromptText);
            Run(session, "Hello World");

            Assert.False(session.IsRunning);
            DxfDBText text = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.Equal("Hello World", text.TextString);
            Assert.Equal(2.5, text.Height, 9);
            Assert.Equal(0.0, text.Rotation, 9);
            Assert.Equal(DxfAttachmentPoint.BaseLeft, text.Justify);
            Near(new GeoPoint3(0, 0, 0), text.Position);
            AssertReopens(document);

            Assert.True(document.Undo());
            Assert.Empty(All<DxfDBText>(document.ModelSpace));
        }

        [Fact]
        public void MinusText_WithEmptyText_CreatesNoEntityAndEnds()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-TEXT", P(0, 20), "2.5", "0");

            Assert.True(session.IsRunning);
            Assert.Equal("Enter text:", session.PromptText);
            Run(session, Enter);

            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfDBText>(document.ModelSpace));
        }

        [Fact]
        public void MinusText_EmptyText_ClearsContinueBelowState()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-TEXT", P(0, 20), "2.5", "0", "A1");
            Assert.False(session.IsRunning);

            // Empty line after a new start point clears the go-on state, as AutoCAD 2021 does.
            Run(session, "-TEXT", P(0, 40), "2.5", "0", Enter);
            Assert.False(session.IsRunning);

            int refusalsBefore = session.History.Count(l => l == "Point or option keyword required.");
            Run(session, "-TEXT", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal(refusalsBefore + 1, session.History.Count(l => l == "Point or option keyword required."));
            Assert.Equal("Specify start point of text or [Justify/Style]:", session.PromptText);

            // Empty line when continuing below a prior text also clears the go-on state.
            Run(session, P(0, 60), "2.5", "0", "B1");
            Assert.False(session.IsRunning);

            Run(session, "-TEXT", Enter, Enter);
            Assert.False(session.IsRunning);

            refusalsBefore = session.History.Count(l => l == "Point or option keyword required.");
            Run(session, "-TEXT", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal(refusalsBefore + 1, session.History.Count(l => l == "Point or option keyword required."));
            Assert.Equal("Specify start point of text or [Justify/Style]:", session.PromptText);

            DxfDBText[] texts = All<DxfDBText>(document.ModelSpace).ToArray();
            Assert.Equal(2, texts.Length);
            Assert.Equal("A1", texts[0].TextString);
            Assert.Equal("B1", texts[1].TextString);
        }

        [Fact]
        public void MinusText_InterveningLineCommand_KeepsContinueBelowState()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-TEXT", P(0, 20), "2.5", "0", "A1");
            Assert.False(session.IsRunning);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Assert.False(session.IsRunning);

            Run(session, "-TEXT", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter text:", session.PromptText);
            Run(session, "A2");
            Assert.False(session.IsRunning);

            Assert.Single(All<DxfLine>(document.ModelSpace));
            DxfDBText[] texts = All<DxfDBText>(document.ModelSpace).ToArray();
            Assert.Equal(2, texts.Length);
            Assert.Equal("A1", texts[0].TextString);
            Near(new GeoPoint3(0, 20, 0), texts[0].Position);
            Assert.Equal("A2", texts[1].TextString);
            Near(new GeoPoint3(0, 20.0 - 2.5 * 5.0 / 3.0, 0), texts[1].Position);
        }

        [Fact]
        public void MinusText_EnterAtStartPoint_RefusesWhenNoPriorText_AndContinuesBelowPreviousTextAfterwards()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-TEXT", Enter);

            Assert.True(session.IsRunning);
            Assert.Contains("Point or option keyword required.", session.History);
            Assert.Equal("Specify start point of text or [Justify/Style]:", session.PromptText);

            Run(session, P(0, 0), "2.5", "0", "Line A");
            Assert.False(session.IsRunning);

            Run(session, "-TEXT", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter text:", session.PromptText);
            Run(session, "Line B");
            Assert.False(session.IsRunning);

            DxfDBText[] texts = All<DxfDBText>(document.ModelSpace).ToArray();
            Assert.Equal(2, texts.Length);
            Assert.Equal("Line A", texts[0].TextString);
            Near(new GeoPoint3(0, 0, 0), texts[0].Position);
            Assert.Equal("Line B", texts[1].TextString);
            Near(new GeoPoint3(0, -2.5 * 5.0 / 3.0, 0), texts[1].Position);
        }

        [Fact]
        public void MinusText_SupportsDirectJustificationStyleAlignAndFit_AndRemembersJustification()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-TEXT", "MC", P(10, 10), "3.0", "45", "Centered");
            Assert.False(session.IsRunning);

            Run(session, "-TEXT");
            Assert.Contains(
                "Current text style:  \"Standard\"  Text height:  3.0000  Annotative:  No  Justify:  MC",
                session.History
            );
            Assert.Equal("Specify middle point of text or [Justify/Style]:", session.PromptText);
            Run(session, "S", "Standard", "A", P(0, 30), P(50, 30), "Aligned");
            Assert.False(session.IsRunning);

            Run(session, "-TEXT", "F", P(0, 40), P(50, 40), "4.0", "Fitted");
            Assert.False(session.IsRunning);

            DxfDBText[] texts = All<DxfDBText>(document.ModelSpace).ToArray();
            Assert.Equal(3, texts.Length);

            Assert.Equal("Centered", texts[0].TextString);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, texts[0].Justify);
            Assert.Equal(3.0, texts[0].Height, 9);
            Assert.Equal(Math.PI / 4.0, texts[0].Rotation, 9);
            Near(new GeoPoint3(10, 10, 0), texts[0].AlignmentPoint);

            Assert.Equal("Aligned", texts[1].TextString);
            Assert.Equal(DxfAttachmentPoint.BaseAlign, texts[1].Justify);
            Near(new GeoPoint3(0, 30, 0), texts[1].Position);
            Near(new GeoPoint3(50, 30, 0), texts[1].AlignmentPoint);

            Assert.Equal("Fitted", texts[2].TextString);
            Assert.Equal(DxfAttachmentPoint.BaseFit, texts[2].Justify);
            Assert.Equal(4.0, texts[2].Height, 9);
            Near(new GeoPoint3(0, 40, 0), texts[2].Position);
            Near(new GeoPoint3(50, 40, 0), texts[2].AlignmentPoint);
        }

        [Fact]
        public void MinusText_FromLispCommand_StartsWithLeftJustificationAndEndsAfterOneLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "-TEXT", "MC", P(10, 10), "3.0", "0", "Interactive");

            Run(session, "(command \"_.-TEXT\" '(0 50 0) 2.5 0 \"From Lisp\")");

            Assert.False(session.IsRunning);
            DxfDBText[] texts = All<DxfDBText>(document.ModelSpace).ToArray();
            Assert.Equal(2, texts.Length);
            Assert.Equal("From Lisp", texts[1].TextString);
            Assert.Equal(DxfAttachmentPoint.BaseLeft, texts[1].Justify);
            Near(new GeoPoint3(0, 50, 0), texts[1].Position);
        }

        [Fact]
        public void MinusTextAndMinusMText_RefusePointsOutsideLimitsWhenLimcheckIsOn()
        {
            CadDocument document = Blank();
            document.Database.Limmin = new GeoPoint2(0, 0);
            document.Database.Limmax = new GeoPoint2(100, 100);
            document.Database.Limcheck = true;
            CadCommandSession session = Start(document, "-TEXT", P(200, 200));

            Assert.True(session.IsRunning);
            Assert.Contains(CadLimits.Outside, session.History);
            Run(session, P(10, 10), "2.5", "0", "Inside");
            Assert.False(session.IsRunning);
            Assert.Equal("Inside", Assert.Single(All<DxfDBText>(document.ModelSpace)).TextString);

            int beforeOutside = session.History.Count(l => l == CadLimits.Outside);
            Run(session, "-MTEXT", P(200, 200));
            Assert.True(session.IsRunning);
            Assert.Equal(beforeOutside + 1, session.History.Count(l => l == CadLimits.Outside));
            Run(session, P(20, 20), P(50, 10), "MInside", Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("MInside", Assert.Single(All<DxfMText>(document.ModelSpace)).Contents);
        }
    }
}
