using System;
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
    /// Which prompts for text take a space (<see cref="CadPrompt.TakesSpaces"/>), as AutoCAD 2021 does: most end at a space as
    /// Enter does (a name, a file name, a list of names) and a few take the whole line (the text of TEXT, a description, the
    /// value of an attribute). Each case was measured in accoreconsole with a .scr file whose answer holds a space ("AA BB");
    /// before the prompts were set one by one every prompt for text took the space.
    /// </summary>
    public sealed class StringPromptSpacesTests
    {
        private static CadDocument RunScript(string script, out CadCommandSession session)
        {
            CadDocument document = Blank();
            string file = Path.Combine(Path.GetTempPath(), "gh-stringspaces-" + Guid.NewGuid().ToString("N") + ".scr");
            File.WriteAllText(file, script);

            try
            {
                session = Session(document);
                session.Tolerance = Tolerance.Default;
                Run(session, "SCRIPT", file);
            }
            finally
            {
                File.Delete(file);
            }

            return document;
        }

        /// <summary>Runs the inputs and gives the prompt the last one left, after checking its text is the one the case means.</summary>
        private static CadPrompt PromptAfter(string asked, object[] inputs)
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, inputs);

            Assert.True(session.IsRunning, "No command waits after " + inputs.Length + " inputs.");
            Assert.Contains(asked, session.Prompt.Text, StringComparison.OrdinalIgnoreCase);
            return session.Prompt;
        }

        public static TheoryData<string, object[]> EndAtASpace() =>
            new TheoryData<string, object[]>
            {
                { "Enter name list for new layer", new object[] { "-LAYER", "N" } },
                { "Enter name for new layer", new object[] { "-LAYER", "M" } },
                { "Enter layer name to make current", new object[] { "-LAYER", "S" } },
                { "Enter old layer name", new object[] { "-LAYER", "R" } },
                { "Enter name list of layer(s) to turn off", new object[] { "-LAYER", "OFF" } },
                { "Enter name list of layer(s) to freeze", new object[] { "-LAYER", "F" } },
                { "Enter old layer name", new object[] { "-RENAME", "LA" } },
                { "Enter old block name", new object[] { "-RENAME", "B" } },
                { "Enter view name to save", new object[] { "-VIEW", "S" } },
                { "Enter view name(s) to delete", new object[] { "-VIEW", "D" } },
                { "Enter name to save current UCS", new object[] { "UCS", "S" } },
                { "Enter name of UCS to restore", new object[] { "UCS", "R" } },
                { "Enter name of text style", new object[] { "-STYLE" } },
                { "Enter linetype(s) to load", new object[] { "-LINETYPE", "L" } },
                { "Enter name of linetype to create", new object[] { "-LINETYPE", "C" } },
                { "Enter a group name", new object[] { "-GROUP", "C" } },
                { "Enter attribute tag name", new object[] { "-ATTDEF", Enter } },
                { "Enter name(s) to purge", new object[] { "-PURGE", "B" } },
                { "Enter variable(s) to list", new object[] { "SETVAR", "?" } },
                { "Enter new value for CLAYER", new object[] { "SETVAR", "CLAYER" } },
                { "Enter new value for TEXTSTYLE", new object[] { "SETVAR", "TEXTSTYLE" } },
                { "Enter dimension style(s) to list", new object[] { "-DIMSTYLE", "?" } },
                { "Enter dimension variable name to override", new object[] { "DIMOVERRIDE" } },
                { "Enter command name to repeat", new object[] { "MULTIPLE" } },
                { "Enter script file name", new object[] { "SCRIPT" } },
                { "Enter DXF file name", new object[] { "DXFOUT" } },
                { "Enter name of output file", new object[] { "-WBLOCK" } },
                { "Enter name of file to attach", new object[] { "-XREF", "A" } },
                { "Enter image file name to attach", new object[] { "-IMAGE", "A" } },
                { "Enter new Layout name", new object[] { "-LAYOUT", "N" } },
                { "Enter mline style name", new object[] { "MLINE", "ST" } },
                { "Enter name(s) of viewport configurations to delete", new object[] { "-VPORTS", "D" } },
                { "Enter UCS name(s) to list", new object[] { "UCS", "?" } },
            };

        [Theory]
        [MemberData(nameof(EndAtASpace))]
        public void AName_AFileName_AndAListOfNames_EndAtASpace(string asked, object[] inputs)
        {
            Assert.False(PromptAfter(asked, inputs).TakesSpaces);
        }

        public static TheoryData<string, object[]> TakeTheWholeLine() =>
            new TheoryData<string, object[]>
            {
                { "Enter text", new object[] { "TEXT", new GeoPoint2(0, 0), "2", "0" } },
                { "Enter text", new object[] { "-TEXT", new GeoPoint2(0, 0), "2", "0" } },
                { "MText", new object[] { "-MTEXT", new GeoPoint2(0, 20), new GeoPoint2(50, 10) } },
                {
                    "Enter dimension text",
                    new object[] { "DIMLINEAR", new GeoPoint2(0, 0), new GeoPoint2(10, 0), "T" }
                },
                { "Enter layer description", new object[] { "-LAYER", "D" } },
                { "Enter a group description", new object[] { "-GROUP", "C", "GG" } },
                { "Enter attribute prompt", new object[] { "-ATTDEF", Enter, "TAG1" } },
                { "Enter default attribute value", new object[] { "-ATTDEF", Enter, "TAG1", "PROMPT" } },
                { "Enter name for new scale", new object[] { "-SCALELISTEDIT", "A" } },
                { "Enter scale ratio", new object[] { "-SCALELISTEDIT", "A", "XX" } },
                { "Enter new value for DIMPOST", new object[] { "SETVAR", "DIMPOST" } },
                { "Enter new value for CANNOSCALE", new object[] { "SETVAR", "CANNOSCALE" } },
                { "Enter new value for HPLAYER", new object[] { "SETVAR", "HPLAYER" } },
                { "Enter name for new user parameter", new object[] { "-PARAMETERS", "N" } },
                { "Expression", new object[] { "CAL" } },
            };

        [Theory]
        [MemberData(nameof(TakeTheWholeLine))]
        public void TheTextOfAnAnnotation_ADescription_AndAValue_TakeTheWholeLine(string asked, object[] inputs)
        {
            Assert.True(PromptAfter(asked, inputs).TakesSpaces);
        }

        [Fact]
        public void ForString_EndsAtASpace_UntilItIsMadeToAllowSpaces()
        {
            Assert.False(CadPrompt.ForString("Name:").TakesSpaces);
            Assert.True(CadPrompt.ForString("Text:").AllowingSpaces().TakesSpaces);
        }

        [Fact]
        public void ANameTypedInAScript_EndsAtTheSpace_AndTheNextWordIsTheNextAnswer()
        {
            CadDocument document = RunScript("-LAYER N AA BB\n", out CadCommandSession session);

            Assert.True(document.Database.LayerTable.Has("AA"));
            Assert.False(document.Database.LayerTable.Has("AA BB"));
            Assert.Equal("Script stopped at line 1: -LAYER N AA BB", session.History.Last());
        }

        [Fact]
        public void TheOldAndNewNamesOfRename_AreTwoWordsOfTheLine()
        {
            CadDocument document = RunScript("-LAYER N AA\n\n-RENAME LA AA BB\n", out CadCommandSession session);

            Assert.False(document.Database.LayerTable.Has("AA"));
            Assert.True(document.Database.LayerTable.Has("BB"));
            Assert.DoesNotContain(session.History, h => h.StartsWith("Script stopped", StringComparison.Ordinal));
        }

        [Fact]
        public void ASetvarOfAName_EndsAtASpace_AndOfFreeText_TakesTheRestOfTheLine()
        {
            CadDocument document = RunScript(
                "-LAYER N AA\n\nSETVAR CLAYER AA SETVAR DIMPOST mm and more\n",
                out CadCommandSession session
            );

            Assert.Equal("AA", document.Database.Clayer);
            Assert.Equal("mm and more", session.Registry.FindVariable("DIMPOST").ValueForLisp(session));
            Assert.DoesNotContain(session.History, h => h.StartsWith("Script stopped", StringComparison.Ordinal));
        }

        [Fact]
        public void ALayerDescription_TakesTheRestOfTheLine_AndTheNamesThatFollowEndAtASpace()
        {
            CadDocument document = RunScript(
                "-LAYER N AA\n\n-LAYER D Two or three words\nAA\n\n",
                out CadCommandSession session
            );

            Assert.Equal("Two or three words", document.Database.LayerTable["AA"].Description);
            Assert.DoesNotContain(session.History, h => h.StartsWith("Script stopped", StringComparison.Ordinal));
        }

        [Fact]
        public void TheTextOfTEXT_StillTakesTheRestOfTheLine()
        {
            CadDocument document = RunScript("TEXT 0,0 2 0 Hello  World \n\n", out _);

            Assert.Equal("Hello  World ", Assert.Single(All<DxfDBText>(document.ModelSpace)).TextString);
        }

        [Fact]
        public void FeedLine_EndsAtASpace_AtGetstringWithoutT_AndKeepsTheWholeLineWithT()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;

            // AutoCAD 2021 (accoreconsole .scr): (list (getstring "A: ") (getstring "B: ")) with "ab cd" gives ("ab" "cd").
            session.FeedLine("(setq r1 (list (getstring \"A: \") (getstring \"B: \")))");
            Assert.False(session.Prompt.TakesSpaces);
            session.FeedLine("ab cd");
            Assert.False(session.IsLispWaiting);
            Assert.Equal("(\"ab\" \"cd\")", session.History.Last());

            // AutoCAD 2021: (getstring "GS0: ") with "ab cd" gives "ab" and runs "cd" as the next command.
            session.FeedLine("(setq r0 (getstring \"GS0: \"))");
            session.FeedLine("ab cd");
            Assert.Contains("Unknown command \"CD\".  Press F1 for help.", session.History);
            session.FeedLine("!r0");
            Assert.Equal("\"ab\"", session.History.Last());

            // AutoCAD 2021: (getstring T "T2: ") with "  ab cd  " keeps leading and trailing spaces.
            session.FeedLine("(setq r2 (getstring T \"T2: \"))");
            Assert.True(session.Prompt.TakesSpaces);
            session.FeedLine("  ab cd  ");
            Assert.False(session.IsLispWaiting);
            Assert.Equal("\"  ab cd  \"", session.History.Last());
        }

        [Fact]
        public void FeedLine_AndScript_KeepAParenthesizedFormAtGetstring_AsAutoCadDoes()
        {
            // AutoCAD 2021 (accoreconsole .scr): (setq r1 (getstring "S: ")) then (list 1 2) prints
            // "Can't reenter LISP." and binds r1 to "(list 1 2)".
            CadCommandSession typed = Session(Blank());
            typed.Tolerance = Tolerance.Default;
            typed.FeedLine("(setq r1 (getstring \"S: \"))");
            typed.FeedLine("(list 1 2)");
            Assert.Contains("Can't reenter LISP.", typed.History);
            Assert.Equal("\"(list 1 2)\"", typed.History.Last());

            RunScript("(setq r1 (getstring \"S: \"))\n(list 1 2)\n!r1\n", out CadCommandSession scripted);
            Assert.Contains("Can't reenter LISP.", scripted.History);
            Assert.Equal("\"(list 1 2)\"", scripted.History.Last());
        }

        [Fact]
        public void FeedLine_KeepsSpacesAtTypedNamePrompts_WhileScriptSplitsThem()
        {
            // AutoCAD 2021 typed (stdin, rev2-misc70 q2/q3/q5): a String prompt for a name takes the whole typed line
            // ("-LAYER N" then "L1 S L1" makes layer "L1 S L1", CLAYER stays "0"; -RENAME LA "L1 S L1" "New Name"
            // renames it; SETVAR CLAYER "New Name" sets CLAYER to "New Name"). Only scripts split at spaces there.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            session.FeedLine("-LAYER");
            session.FeedLine("N");
            session.FeedLine("L1 S L1");
            session.FeedLine(string.Empty);
            Assert.True(document.Database.LayerTable.Has("L1 S L1"));
            Assert.False(document.Database.LayerTable.Has("L1"));
            Assert.Equal("0", document.Database.Clayer);

            session.FeedLine("-RENAME");
            session.FeedLine("LA");
            session.FeedLine("L1 S L1");
            session.FeedLine("New Name");
            Assert.False(document.Database.LayerTable.Has("L1 S L1"));
            Assert.True(document.Database.LayerTable.Has("New Name"));

            session.FeedLine("SETVAR");
            session.FeedLine("CLAYER");
            session.FeedLine("New Name");
            Assert.Equal("New Name", document.Database.Clayer);
        }

        [Fact]
        public void FeedLine_AndScript_StripSurroundingQuotesFromDoubleQuotedTokens()
        {
            // AutoCAD 2021 (accoreconsole .scr outF):
            // -LAYER N "My Layer" creates layer "My Layer" (not "\"My Layer\""),
            // and (getstring "Q: ") given "ab cd" returns "ab cd" (with quotes in the echo).
            CadDocument scripted = RunScript(
                "-LAYER N \"My Layer\" S \"My Layer\"\n\n(setq q1 (getstring \"Q: \"))\n\"ab cd\"\n!q1\n",
                out CadCommandSession scriptSession
            );
            Assert.True(scripted.Database.LayerTable.Has("My Layer"));
            Assert.Equal("My Layer", scripted.Database.Clayer);
            Assert.Equal("\"ab cd\"", scriptSession.History.Last());

            CadDocument typed = Blank();
            CadCommandSession typedSession = Session(typed);
            typedSession.Tolerance = Tolerance.Default;
            typedSession.FeedLine("-LAYER N \"My Layer\"");
            typedSession.FeedLine(string.Empty);
            Assert.True(typed.Database.LayerTable.Has("My Layer"));

            typedSession.FeedLine("(setq q1 (getstring \"Q: \"))");
            typedSession.FeedLine("\"ab cd\"");
            Assert.False(typedSession.IsLispWaiting);
            Assert.Equal("\"ab cd\"", typedSession.History.Last());
            Assert.DoesNotContain(typedSession.History, l => l.Contains("Unknown command"));
        }

        [Fact]
        public void FeedLine_TreatsAWhitespaceLineAsEnter_AndHandlesMinusTextAndMinusMTextOnOneLine()
        {
            // Guard test (passes on base: -TEXT was registered in fix3/misc9 and -MTEXT in PgpBatch4b).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // AutoCAD 2021: -TEXT 0,0 2.5 0 Hello World creates one TEXT "Hello World" and ends immediately.
            session.FeedLine("-TEXT 0,0 2.5 0 Hello World");
            Assert.False(session.IsRunning);
            Assert.Equal("Hello World", Assert.Single(All<DxfDBText>(document.ModelSpace)).TextString);

            // AutoCAD 2021: -MTEXT 0,20 50,10 One line MText keeps the text whole; an empty line ends it.
            session.FeedLine("-MTEXT 0,20 50,10 One line MText");
            Assert.True(session.IsRunning);
            session.FeedLine("   ");
            Assert.False(session.IsRunning);
            Assert.Equal("One line MText", Assert.Single(All<DxfMText>(document.ModelSpace)).Text);
        }

        [Fact]
        public void TypedBlockNamePrompts_KeepSpaces_WhileScriptSplitsAtSpaces()
        {
            // AutoCAD 2021 (accoreconsole stdin vs SCRIPT):
            // Typed -BLOCK / -INSERT / -BEDIT take the rest of the line at "Enter block name or [?]:" (spaces included),
            // so typed "-INSERT B1 5,5 1 1 0" looks for block "B1 5,5 1 1 0" and inserts nothing, while typed
            // "-INSERT My Block" inserts the spaced block "My Block", "?" and "=" forms still work, and the exact same
            // "-INSERT B1 5,5 1 1 0" through SCRIPT splits at spaces and inserts "B1" at (5, 5).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // Define "My Block" and "B1" via typed -BLOCK.
            session.FeedLine("LINE 0,0 10,0");
            session.FeedLine(string.Empty);
            session.FeedLine("-BLOCK My Block");
            Assert.Contains("Specify insertion base point", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("0,0");
            session.FeedLine("L");
            session.FeedLine(string.Empty);
            Assert.True(document.Database.BlockTable.Has("My Block"));

            session.FeedLine("LINE 0,0 5,0");
            session.FeedLine(string.Empty);
            session.FeedLine("-BLOCK B1");
            session.FeedLine("0,0");
            session.FeedLine("L");
            session.FeedLine(string.Empty);
            Assert.True(document.Database.BlockTable.Has("B1"));

            // Typed one-line "-INSERT B1 5,5 1 1 0" asks for block "B1 5,5 1 1 0" and inserts nothing.
            session.FeedLine("-INSERT B1 5,5 1 1 0");
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            Assert.Contains("Block \"B1 5,5 1 1 0\" not found.", session.History);

            // Typed "-INSERT My Block" keeps the space and inserts "My Block".
            session.FeedLine("-INSERT My Block");
            Assert.Contains("Specify insertion point", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("5,5");
            session.FeedLine("1");
            session.FeedLine("1");
            session.FeedLine("0");
            DxfBlockReference inserted = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal("My Block", inserted.Name);
            Assert.Equal(5.0, inserted.Position.X, 6);
            Assert.Equal(5.0, inserted.Position.Y, 6);

            // Keyword "?" typed alone at -INSERT and -BLOCK asks for patterns, lists blocks, and ends the command.
            session.FeedLine("-INSERT ?");
            Assert.Contains("Enter block(s) to list", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("*");
            Assert.Contains(session.History, h => h.Contains("\"My Block\""));
            Assert.False(session.IsRunning);

            session.FeedLine("-BLOCK ?");
            Assert.Contains("Enter block(s) to list", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("*");
            Assert.False(session.IsRunning);

            // "=" form with a spaced external file path keeps spaces when typed at -INSERT.
            string dir = Path.Combine(Path.GetTempPath(), "gh-blk-" + Guid.NewGuid().ToString("N") + " dir");
            Directory.CreateDirectory(dir);
            string extFile = Path.Combine(dir, "ext part.dxf");

            try
            {
                CadDocument extDoc = Blank();
                Run(Session(extDoc), "LINE", "0,0", "4,0", Enter);
                extDoc.SaveAs(extFile);

                session.FeedLine("-INSERT Ext Spaced=" + extFile);
                Assert.Contains("Specify insertion point", session.Prompt.Text, StringComparison.Ordinal);
                session.FeedLine("20,20");
                session.FeedLine("1");
                session.FeedLine("1");
                session.FeedLine("0");
                Assert.Contains(All<DxfBlockReference>(document.ModelSpace), r =>
                    r.Name == "Ext Spaced" && Math.Abs(r.Position.X - 20.0) < 1e-6
                );
            }
            finally
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }

            // Typed "-BEDIT My Block" keeps the space and opens the Block Editor on "My Block"; "?" still lists blocks.
            session.FeedLine("-BEDIT ?");
            Assert.Contains("Defined blocks.", session.History);
            Assert.Contains("Enter block name or", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("My Block");
            Assert.NotNull(document.BlockEditor);
            Assert.Equal("My Block", document.BlockEditor.Name);
            session.FeedLine("BCLOSE");
            Assert.Null(document.BlockEditor);

            // The exact same "-INSERT B1 5,5 1 1 0" through SCRIPT splits at spaces and inserts "B1" at (5, 5),
            // and a double-quoted spaced block name in SCRIPT creates and inserts the spaced block.
            CadDocument scripted = RunScript(
                "LINE 0,0 2,0 \n-BLOCK B1 0,0 L \n-INSERT B1 5,5 1 1 0\nLINE 0,0 3,0 \n-BLOCK \"Spaced Scr\" 0,0 L \n-INSERT \"Spaced Scr\" 15,15 1 1 0\n",
                out CadCommandSession scriptSession
            );
            Assert.DoesNotContain(scriptSession.History, h => h.StartsWith("Script stopped", StringComparison.Ordinal));
            Assert.True(scripted.Database.BlockTable.Has("B1"));
            Assert.True(scripted.Database.BlockTable.Has("Spaced Scr"));
            Assert.Contains(All<DxfBlockReference>(scripted.ModelSpace), r =>
                r.Name == "B1" && Math.Abs(r.Position.X - 5.0) < 1e-6 && Math.Abs(r.Position.Y - 5.0) < 1e-6
            );
            Assert.Contains(All<DxfBlockReference>(scripted.ModelSpace), r =>
                r.Name == "Spaced Scr" && Math.Abs(r.Position.X - 15.0) < 1e-6 && Math.Abs(r.Position.Y - 15.0) < 1e-6
            );
        }

        [Fact]
        public void TypedInsert_RejectsLispFormAndQuotedNameWithTrailingTokens_AsAutoCad2021Does()
        {
            // AutoCAD 2021 (accoreconsole stdin, r2_typed.out & r2_typed2.out):
            // -INSERT (strcat "A" "B") 5,5 -> "Invalid block name." (no LISP evaluation, prompt ends, 0 inserts)
            // -INSERT "My Block" 5,5 (missing or existing) -> "Invalid block name." (no stray quote, 0 inserts)
            // -INSERT then "My Block" alone -> inserts "My Block".
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            session.FeedLine("LINE 0,0 5,0");
            session.FeedLine(string.Empty);
            session.FeedLine("-BLOCK AB");
            session.FeedLine("0,0");
            session.FeedLine("L");
            session.FeedLine(string.Empty);

            session.FeedLine("-INSERT (strcat \"A\" \"B\") 5,5");
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal("Invalid block name.", session.History.Last());

            // Missing block "My Block" with trailing coordinates.
            session.FeedLine("-INSERT \"My Block\" 5,5");
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal("Invalid block name.", session.History.Last());
            Assert.DoesNotContain(session.History, h => h.Contains("My Block\" 5,5\""));

            // Now define "My Block": trailing coordinates after quoted name still prints "Invalid block name.".
            session.FeedLine("LINE 0,0 6,0");
            session.FeedLine(string.Empty);
            session.FeedLine("-BLOCK My Block");
            session.FeedLine("0,0");
            session.FeedLine("L");
            session.FeedLine(string.Empty);

            session.FeedLine("-INSERT \"My Block\" 5,5");
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal("Invalid block name.", session.History.Last());

            // Lone quoted name "\"My Block\"" still strips quotes and inserts "My Block".
            session.FeedLine("-INSERT");
            session.FeedLine("\"My Block\"");
            Assert.Contains("Specify insertion point", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("6,6");
            session.FeedLine("1");
            session.FeedLine("1");
            session.FeedLine("0");
            DxfBlockReference inserted = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal("My Block", inserted.Name);
        }

        [Fact]
        public void TypedMInsertAndLeaderBlock_KeepSpaces_WhileScriptSplitsAtSpaces()
        {
            // AutoCAD 2021 (accoreconsole stdin r2_typed.out/r2_typed2.out vs SCRIPT r2_scr.out):
            // Typed "MINSERT My Block" and LEADER -> Block -> "My Block" keep spaces in the block name,
            // while SCRIPT "MINSERT B1 5,5 1 1 0 1 1" splits at spaces.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            session.FeedLine("LINE 0,0 6,0");
            session.FeedLine(string.Empty);
            session.FeedLine("-BLOCK My Block");
            session.FeedLine("0,0");
            session.FeedLine("L");
            session.FeedLine(string.Empty);

            session.FeedLine("MINSERT My Block");
            Assert.Contains("Specify insertion point", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("10,10");
            session.FeedLine("1");
            session.FeedLine("1");
            session.FeedLine("0");
            session.FeedLine("1");
            session.FeedLine("1");
            Assert.False(session.IsRunning);
            Assert.Contains(All<DxfBlockReference>(document.ModelSpace), r =>
                r.Name == "My Block" && Math.Abs(r.Position.X - 10.0) < 1e-6
            );

            session.FeedLine("LEADER");
            session.FeedLine("0,0");
            session.FeedLine("10,0");
            session.FeedLine(string.Empty);
            session.FeedLine(string.Empty);
            session.FeedLine("B");
            session.FeedLine("My Block");
            Assert.Contains("Specify insertion point", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("20,0");
            session.FeedLine("1");
            session.FeedLine("1");
            session.FeedLine("0");
            Assert.False(session.IsRunning);
            Assert.Contains(All<DxfBlockReference>(document.ModelSpace), r =>
                r.Name == "My Block" && Math.Abs(r.Position.X - 20.0) < 1e-6
            );

            CadDocument scripted = RunScript(
                "LINE 0,0 2,0 \n-BLOCK B1 0,0 L \nMINSERT B1 5,5 1 1 0 1 1\n",
                out CadCommandSession scriptSession
            );
            Assert.DoesNotContain(scriptSession.History, h => h.StartsWith("Script stopped", StringComparison.Ordinal));
            Assert.Contains(All<DxfBlockReference>(scripted.ModelSpace), r =>
                r.Name == "B1" && Math.Abs(r.Position.X - 5.0) < 1e-6 && Math.Abs(r.Position.Y - 5.0) < 1e-6
            );
        }

        [Fact]
        public void Script_StillEvaluatesAutoLispAtBlockNamePrompts_AsAutoCad2021Does()
        {
            // AutoCAD 2021 (accoreconsole SCRIPT r3_scr.out):
            // .scr with (setq blk "AB"), -INSERT (strcat "A" "B") 5,5 1 1 0, -INSERT !blk 7,7 1 1 0, and
            // -BLOCK (strcat "X" "Y") 0,0 L  evaluates AutoLISP at the block-name prompt (AB_ins=2, XY=Y).
            CadDocument scripted = RunScript(
                "LINE 0,0 5,0 \n-BLOCK AB 0,0 L \n(setq blk \"AB\")\n-INSERT (strcat \"A\" \"B\") 5,5 1 1 0\n-INSERT !blk 7,7 1 1 0\nLINE 0,0 6,0 \n-BLOCK (strcat \"X\" \"Y\") 0,0 L \n",
                out CadCommandSession scriptSession
            );
            Assert.DoesNotContain(scriptSession.History, h => h.StartsWith("Script stopped", StringComparison.Ordinal));
            Assert.True(scripted.Database.BlockTable.Has("XY"));
            DxfBlockReference[] inserts = All<DxfBlockReference>(scripted.ModelSpace)
                .Where(r => r.Name == "AB")
                .ToArray();
            Assert.Equal(2, inserts.Length);
            Assert.Contains(inserts, r => Math.Abs(r.Position.X - 5.0) < 1e-6 && Math.Abs(r.Position.Y - 5.0) < 1e-6);
            Assert.Contains(inserts, r => Math.Abs(r.Position.X - 7.0) < 1e-6 && Math.Abs(r.Position.Y - 7.0) < 1e-6);
        }

        [Fact]
        public void TypedMInsertAndLeaderBlock_RejectQuotedNamesWithInvalidBlockName_AndInsertQuestionWithTailListsBlocks()
        {
            // AutoCAD 2021 (accoreconsole stdin r3_typed.out, r3_typed2.out, r3_q.out):
            // - MINSERT "My Block" 5,5 and MINSERT (strcat "A" "B") write "Invalid block name." and end.
            // - LEADER -> Block -> "My Block" 5,5 writes "Invalid block name." and re-asks "Enter block name or [?]:".
            // - Typed "-INSERT ? *" enters "Enter block(s) to list <*>:" (waiting for the next line, where "*" lists blocks),
            //   while typed "-BLOCK ? *" writes "Invalid block name." and re-asks.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            session.FeedLine("LINE 0,0 5,0");
            session.FeedLine(string.Empty);
            session.FeedLine("-BLOCK My Block");
            session.FeedLine("0,0");
            session.FeedLine("L");
            session.FeedLine(string.Empty);

            session.FeedLine("MINSERT \"My Block\" 5,5");
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid block name.", session.History.Last());
            Assert.DoesNotContain(session.History, h => h.Contains("\"\"My Block\""));

            session.FeedLine("MINSERT (strcat \"A\" \"B\")");
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid block name.", session.History.Last());

            session.FeedLine("-INSERT ? *");
            Assert.True(session.IsRunning);
            Assert.Contains("Enter block(s) to list", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("*");
            Assert.Contains(session.History, h => h.Contains("\"My Block\""));
            Assert.False(session.IsRunning);

            session.FeedLine("-BLOCK ? *");
            Assert.True(session.IsRunning);
            Assert.Contains("Invalid block name.", session.History);
            Assert.Contains("Enter block name or", session.Prompt.Text, StringComparison.Ordinal);
            session.Escape();

            session.FeedLine("LEADER");
            session.FeedLine("0,0");
            session.FeedLine("10,0");
            session.FeedLine(string.Empty);
            session.FeedLine(string.Empty);
            session.FeedLine("B");
            session.FeedLine("\"My Block\" 5,5");
            Assert.True(session.IsRunning);
            Assert.Contains("Invalid block name.", session.History);
            Assert.DoesNotContain(session.History, h => h.Contains("\"\"My Block\""));
            Assert.Contains("Enter block name or", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("My Block");
            Assert.Contains("Specify insertion point", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine("10,0");
            session.FeedLine("1");
            session.FeedLine("1");
            session.FeedLine("0");
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfBlockReference>(document.ModelSpace));
        }

        [Fact]
        public void BlockListQuestionMark_EndsCommandForInsertBlockAndMInsert()
        {
            // Measured in AutoCAD 2021 (qcmds.console.txt, minsertq.console.txt, r3_q.out, r3_typed2.out):
            // -INSERT ?, -INSERT ? *, -BLOCK ?, MINSERT ?, and MINSERT ? * all prompt "Enter block(s) to list <*>:",
            // print the matching table, and end the command back at Command:.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.FeedLine("LINE 0,0 5,0");
            session.FeedLine(string.Empty);
            session.FeedLine("-BLOCK MyBlock");
            session.FeedLine("0,0");
            session.FeedLine("L");
            session.FeedLine(string.Empty);

            foreach (
                string[] invocation in new[]
                {
                    new[] { "-INSERT ?", "*" },
                    new[] { "-INSERT ?", string.Empty },
                    new[] { "-INSERT ? *", "*" },
                    new[] { "-BLOCK ?", "*" },
                    new[] { "-BLOCK ?", string.Empty },
                    new[] { "MINSERT ?", "*" },
                    new[] { "MINSERT ?", string.Empty },
                    new[] { "MINSERT ? *", "*" },
                }
            )
            {
                int mark = session.History.Count;
                session.FeedLine(invocation[0]);
                Assert.True(session.IsRunning, invocation[0] + " should prompt for list pattern.");
                Assert.Equal("Enter block(s) to list <*>:", session.PromptText);
                session.FeedLine(invocation[1]);
                Assert.False(session.IsRunning, invocation[0] + " should end after listing blocks.");
                var output = session.History.Skip(mark).ToList();
                Assert.Contains("Defined blocks.", output);
                Assert.Contains("  \"MyBlock\"", output);
            }
        }

        [Fact]
        public void TypedEmptyQuotes_ActsAsEmptyAnswerAtNameAndBlockPrompts_MatchingAutoCad2021()
        {
            // Measured in AutoCAD 2021 (fu-acad/p1_quotes, p1b_quotes, p1c_empty):
            // At non-TakesSpaces prompts, typed "" unquotes to an empty answer just like Enter:
            // - SETVAR CLAYER "" keeps <"0"> silently with no error;
            // - -LAYER N "" creates no layer and returns to the option prompt;
            // - -INSERT "" and MINSERT "" with no last block write "Invalid block name." and end;
            // - -INSERT "" and MINSERT "" with a last block <B1> accept <B1> and ask for the insertion point;
            // - -BLOCK "" writes "Invalid block name." and re-asks "Enter block name or [?]:";
            // - LEADER -> Block -> "" with no last block re-asks "Enter block name or [?]:"; with <B1> accepts <B1>;
            // - (getstring "S1: ") "" returns "" (len 0), while (getstring T "S2: ") "" returns "\"\"" (len 2).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // SETVAR CLAYER "" keeps "0" silently.
            int mark = session.History.Count;
            session.FeedLine("SETVAR");
            session.FeedLine("CLAYER");
            session.FeedLine("\"\"");
            Assert.False(session.IsRunning);
            Assert.Equal("0", document.Database.Clayer);
            Assert.DoesNotContain(session.History.Skip(mark), h =>
                h.IndexOf("Cannot set", StringComparison.OrdinalIgnoreCase) >= 0
                || h.IndexOf("does not exist", StringComparison.OrdinalIgnoreCase) >= 0
            );

            // -LAYER N "" creates no layer and returns to the option prompt.
            session.FeedLine("-LAYER");
            session.FeedLine("N");
            session.FeedLine("\"\"");
            Assert.True(session.IsRunning);
            Assert.Contains("Enter an option", session.Prompt.Text, StringComparison.Ordinal);
            session.FeedLine(string.Empty);
            Assert.False(document.Database.LayerTable.Has(string.Empty));
            Assert.False(document.Database.LayerTable.Has("\"\""));

            // -INSERT "" and MINSERT "" with no last block write "Invalid block name." and end.
            session.FeedLine("-INSERT");
            session.FeedLine("\"\"");
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid block name.", session.History.Last());

            session.FeedLine("MINSERT");
            session.FeedLine("\"\"");
            Assert.False(session.IsRunning);
            Assert.Equal("Invalid block name.", session.History.Last());

            // -BLOCK "" writes "Invalid block name." and re-asks.
            session.FeedLine("-BLOCK");
            session.FeedLine("\"\"");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid block name.", session.History.Last());
            Assert.Contains("Enter block name or", session.Prompt.Text, StringComparison.Ordinal);
            session.Escape();

            // LEADER -> Block -> "" with no last block re-asks.
            session.FeedLine("LEADER");
            session.FeedLine("0,0");
            session.FeedLine("10,0");
            session.FeedLine(string.Empty);
            session.FeedLine(string.Empty);
            session.FeedLine("B");
            session.FeedLine("\"\"");
            Assert.True(session.IsRunning);
            Assert.Contains("Enter block name or", session.Prompt.Text, StringComparison.Ordinal);
            session.Escape();

            // Define and insert B1 so LastBlock is "B1", then test "" accepting default <B1>.
            session.FeedLine("LINE 0,0 5,0");
            session.FeedLine(string.Empty);
            session.FeedLine("-BLOCK B1");
            session.FeedLine("0,0");
            session.FeedLine("L");
            session.FeedLine(string.Empty);
            session.FeedLine("-INSERT B1");
            session.FeedLine("0,0");
            session.FeedLine("1");
            session.FeedLine("1");
            session.FeedLine("0");

            session.FeedLine("-INSERT");
            session.FeedLine("\"\"");
            Assert.True(session.IsRunning);
            Assert.Contains("Specify insertion point", session.Prompt.Text, StringComparison.Ordinal);
            session.Escape();

            session.FeedLine("MINSERT");
            session.FeedLine("\"\"");
            Assert.True(session.IsRunning);
            Assert.Contains("Specify insertion point", session.Prompt.Text, StringComparison.Ordinal);
            session.Escape();

            // (getstring "S1: ") "" -> "" (len 0); (getstring T "S2: ") "" -> "\"\"" (len 2).
            session.FeedLine("(setq s1 (getstring \"S1: \"))");
            session.FeedLine("\"\"");
            Assert.Equal(string.Empty, session.Lisp.Run("s1").Value);

            session.FeedLine("(setq s2 (getstring T \"S2: \"))");
            session.FeedLine("\"\"");
            Assert.Equal("\"\"", session.Lisp.Run("s2").Value);
        }
    }
}
