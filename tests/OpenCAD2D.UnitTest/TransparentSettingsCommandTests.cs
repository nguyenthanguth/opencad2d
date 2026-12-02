using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Transparent STYLE, DIMSTYLE, PTYPE, BASE, MATCHPROP and 'UNITS (with a UI host, in a script, and in AutoLISP)
    /// against AutoCAD 2021's behaviour.
    /// </summary>
    public sealed class TransparentSettingsCommandTests
    {
        private static CadCommandSession Line(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "LINE", P(0, 300));
        }

        private static void AssertResumedLine(CadCommandSession session)
        {
            Assert.False(session.IsTransparent);
            Assert.Equal("LINE", session.Current.Name);
            Assert.Equal("Resuming LINE command.", session.History.Last());
            Assert.Equal("Specify next point or [Undo]:", session.PromptText);
        }

        [Fact]
        public void BaseTypedDuringLine_SetsInsbaseAndRestoresLinesLastPoint()
        {
            CadDocument document = Plan();
            CadCommandSession session = Line(document);

            Run(session, "'BASE");
            Assert.True(session.IsTransparent);
            Assert.Equal("BASE", session.Current.Name);
            Assert.StartsWith(">>Enter base point", session.PromptText, StringComparison.Ordinal);

            Run(session, P(12, 34));
            AssertResumedLine(session);
            Near(new GeoPoint3(12, 34, 0), document.Database.Insbase);

            // LINE's own LastPoint (0,300) was restored, so @100,0 draws from (0,300) to (100,300).
            Run(session, "@100,0", Enter);
            Assert.Contains(All<DxfLine>(document.ModelSpace), l =>
                Math.Abs(l.StartPoint.X) < 1e-6
                && Math.Abs(l.StartPoint.Y - 300.0) < 1e-6
                && Math.Abs(l.EndPoint.X - 100.0) < 1e-6
                && Math.Abs(l.EndPoint.Y - 300.0) < 1e-6
            );
        }

        [Fact]
        public void StyleDimstyleAndPtype_TypedDuringLine_RequestUiAndResumeLine()
        {
            CadDocument document = Plan();
            CadCommandSession session = Line(document);
            var requested = new List<string>();
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "STYLE" || e.Name == "DIMSTYLE" || e.Name == "PTYPE")
                {
                    requested.Add(e.Name);
                    e.Handled = true;
                }
            };

            Run(session, "'STYLE");
            AssertResumedLine(session);

            Run(session, "'DIMSTYLE");
            AssertResumedLine(session);

            Run(session, "'PTYPE");
            AssertResumedLine(session);

            Assert.Equal(new[] { "STYLE", "DIMSTYLE", "PTYPE" }, requested);
        }

        [Fact]
        public void PtypeWithoutUiHost_TypedDuringLine_AsksPdmodeAndPdsizeAndResumesLine()
        {
            CadDocument document = Plan();
            CadCommandSession session = Line(document);

            Run(session, "'PTYPE");
            Assert.True(session.IsTransparent);
            Assert.Equal("PTYPE", session.Current.Name);
            Assert.StartsWith(">>Enter new value for PDMODE", session.PromptText, StringComparison.Ordinal);

            Run(session, "35", "2.5");
            AssertResumedLine(session);
            Assert.Equal(35, document.Database.Pdmode);
            Assert.Equal(2.5, document.Database.Pdsize, 6);
        }

        [Fact]
        public void Matchprop_TypedDuringEraseAtSelectObjects_AppliesPropertiesAndPreservesOuterGathering()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            DxfColor red = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            DxfColor blue = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "CECOLOR", "1");
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            Run(session, "CECOLOR", "5");
            Run(session, "LINE", P(0, 40), P(10, 40), Enter);
            Run(session, "CECOLOR", "BYLAYER");

            DxfLine[] lines = All<DxfLine>(document.ModelSpace).ToArray();
            string eraseHandle = lines[0].Handle;
            string sourceHandle = lines[1].Handle;
            string destHandle = lines[2].Handle;
            Assert.Equal(red, lines[1].Color);
            Assert.Equal(blue, lines[2].Color);

            Run(session, "ERASE");
            session.FeedSelection(new[] { eraseHandle });
            Assert.Equal(new[] { eraseHandle }, session.Gathering);

            // Start 'MATCHPROP transparently while ERASE is gathering objects.
            Run(session, "'MATCHPROP");
            Assert.True(session.IsTransparent);
            Assert.Equal("MATCHPROP", session.Current.Name);
            Assert.Empty(session.Gathering);
            Assert.StartsWith(">>Select source object", session.PromptText, StringComparison.Ordinal);

            session.FeedSelection(new[] { sourceHandle });
            Assert.StartsWith(">>Select destination object(s)", session.PromptText, StringComparison.Ordinal);
            Assert.Empty(session.Gathering);

            session.FeedSelection(new[] { destHandle });
            session.Enter();

            // ERASE resumes with its gathered selection intact, and destination took source's colour.
            Assert.False(session.IsTransparent);
            Assert.Equal("ERASE", session.Current.Name);
            Assert.Equal("Resuming ERASE command.", session.History.Last());
            Assert.Equal("Select objects:", session.PromptText);
            Assert.Equal(new[] { eraseHandle }, session.Gathering);
            Assert.Equal(red, document.FindEntity(destHandle).Color);

            // Completing ERASE erases only toErase; destination stays with matched Red colour.
            session.Enter();
            Assert.False(session.IsRunning);
            Assert.Null(document.FindEntity(eraseHandle));
            Assert.NotNull(document.FindEntity(destHandle));
            Assert.Equal(red, document.FindEntity(destHandle).Color);
        }

        [Fact]
        public void UnitsTyped_WithUiHostAttached_RequestsUnitsDialogAndResumesLine()
        {
            CadDocument document = Plan();
            CadCommandSession session = Line(document);
            int dialogCalls = 0;
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "UNITS" && e.Payload is CadUnitsRequest request)
                {
                    dialogCalls++;
                    request.LengthUnits = 3;
                    request.LengthPrecision = 2;
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };

            Run(session, "'UNITS");

            Assert.Equal(1, dialogCalls);
            Assert.Equal(3, document.Database.Lunits);
            Assert.Equal(2, document.Database.Luprec);
            AssertResumedLine(session);
        }

        [Fact]
        public void UnitsTyped_InsideScriptOrLispWithUiHostAttached_RunsMinusUnitsPromptsInsteadOfDialog()
        {
            // 1. Inside a SCRIPT with a UI host attached: must use -UNITS typed prompts, not the dialog.
            CadDocument scriptDoc = Blank();
            CadCommandSession scriptSession = Session(scriptDoc);
            scriptSession.Tolerance = Tolerance.Default;
            int scriptDialogCalls = 0;
            scriptSession.UiRequested += (s, e) =>
            {
                if (e.Name == "UNITS")
                {
                    scriptDialogCalls++;
                    e.Handled = true;
                }
            };

            string file = Path.Combine(
                Path.GetTempPath(),
                "gh-transparent-units-" + Guid.NewGuid().ToString("N") + ".scr"
            );
            File.WriteAllText(file, "LINE\n0,0\n'UNITS\n3\n2\n1\n0\n0\nN\n100,0\n\n");

            try
            {
                Run(scriptSession, "SCRIPT", file);
            }
            finally
            {
                File.Delete(file);
            }

            Assert.Equal(0, scriptDialogCalls);
            Assert.False(scriptSession.IsRunning);
            Assert.Equal(3, scriptDoc.Database.Lunits);
            Assert.Equal(2, scriptDoc.Database.Luprec);
            DxfLine scriptLine = Assert.Single(All<DxfLine>(scriptDoc.ModelSpace));
            Near(new GeoPoint3(100, 0, 0), scriptLine.EndPoint);

            // 2. Inside AutoLISP (command ...) with a UI host attached: must use -UNITS typed prompts, not the dialog.
            CadDocument lispDoc = Blank();
            CadCommandSession lispSession = Session(lispDoc);
            lispSession.Tolerance = Tolerance.Default;
            int lispDialogCalls = 0;
            lispSession.UiRequested += (s, e) =>
            {
                if (e.Name == "UNITS")
                {
                    lispDialogCalls++;
                    e.Handled = true;
                }
            };

            Run(lispSession, "(command \"LINE\" \"0,0\" \"'UNITS\" 3 2 1 0 0 \"N\" \"50,0\" \"\")");

            Assert.Equal(0, lispDialogCalls);
            Assert.False(lispSession.IsRunning);
            Assert.Equal(3, lispDoc.Database.Lunits);
            Assert.Equal(2, lispDoc.Database.Luprec);
            DxfLine lispLine = Assert.Single(All<DxfLine>(lispDoc.ModelSpace));
            Near(new GeoPoint3(50, 0, 0), lispLine.EndPoint);
        }

        [Fact]
        public void UnitsTyped_ThroughProgramFeedingWithUiHostAttached_RunsMinusUnitsPromptsWithoutDialog()
        {
            CadDocument document = Blank();
            CadCommandSession session = Line(document);
            int dialogCalls = 0;
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "UNITS")
                {
                    dialogCalls++;
                    e.Handled = true;
                }
            };

            // Remote, MCP and Python tools feed via FeedForProgram: must run -UNITS prompts, never open a modal dialog.
            Assert.True(session.FeedForProgram(() => session.Feed("'UNITS")));
            Assert.Equal(0, dialogCalls);
            Assert.Equal("-UNITS", session.Current.Name);
            Assert.Equal(">>Enter choice, 1 to 5 <2>:", session.PromptText);

            foreach (string answer in new[] { "3", "2", "1", "0", "0", "N" })
            {
                Assert.True(session.FeedForProgram(() => session.Feed(answer)));
            }

            Assert.Equal(0, dialogCalls);
            Assert.Equal(3, document.Database.Lunits);
            Assert.Equal(2, document.Database.Luprec);
            AssertResumedLine(session);
        }

        [Fact]
        public void Text_StyleRenamedViaTransparentStyleAtStartPoint_WritesRenamedExistingStyle()
        {
            CadDocument document = Blank();
            Assert.True(CadTextStyleEditor.Add(document, "NOTES", "Standard").Succeeded);
            Assert.True(CadTextStyleEditor.SetCurrent(document, "NOTES").Succeeded);

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "STYLE")
                {
                    Assert.True(CadTextStyleEditor.Rename(document, "NOTES", "LABELS").Succeeded);
                    e.Handled = true;
                }
            };

            Run(session, "TEXT");
            Assert.StartsWith("Specify start point of text", session.PromptText, StringComparison.Ordinal);

            // Rename the current text style transparently while TEXT waits at its start point.
            Run(session, "'STYLE");
            Assert.Equal("TEXT", session.Current.Name);
            Assert.Equal("Resuming TEXT command.", session.History.Last());
            Assert.True(document.Database.TextStyleTable.Has("LABELS"));
            Assert.False(document.Database.TextStyleTable.Has("NOTES"));

            Run(session, P(0, 0), "5", "0", "Hello", Enter);
            Assert.False(session.IsRunning);

            DxfDBText made = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.Equal("LABELS", made.TextStyleName);
            Assert.True(document.Database.TextStyleTable.Has(made.TextStyleName));
        }

        [Fact]
        public void Matchprop_EscDuringTransparentMatchpropInsideErase_CancelsEraseWithNothingErased()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            DxfLine[] lines = All<DxfLine>(document.ModelSpace).ToArray();
            string eraseHandle = lines[0].Handle;
            string sourceHandle = lines[1].Handle;

            Run(session, "ERASE");
            session.FeedSelection(new[] { eraseHandle });
            Assert.Equal(new[] { eraseHandle }, session.Gathering);

            Run(session, "'MATCHPROP");
            session.FeedSelection(new[] { sourceHandle });
            Assert.StartsWith(">>Select destination object(s)", session.PromptText, StringComparison.Ordinal);

            // Esc during transparent MATCHPROP ends ERASE too, leaving both lines intact.
            Run(session, Esc);
            Assert.False(session.IsRunning);
            Assert.NotNull(document.FindEntity(eraseHandle));
            Assert.NotNull(document.FindEntity(sourceHandle));
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
        }

        [Fact]
        public void Base_TransparentInsideLineAfterFirstSegment_UndoesWithLineAsOneStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // Once LINE has drawn its first segment (opening its undo group), 'BASE shares that group so one U undoes both.
            Run(session, "LINE", P(0, 0), P(50, 0));
            Run(session, "'BASE", P(12, 34));
            AssertResumedLine(session);
            Run(session, P(100, 0), Enter);

            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Near(new GeoPoint3(12, 34, 0), document.Database.Insbase);

            Run(session, "U");
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(0, 0, 0), document.Database.Insbase);
        }
    }
}
