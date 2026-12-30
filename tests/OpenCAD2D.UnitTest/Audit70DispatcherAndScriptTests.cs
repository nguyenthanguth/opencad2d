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
    /// Parity tests for audit70 rows 1, 2, 6, 8, 9, 11 and 12 (command dispatcher and SCRIPT) against AutoCAD 2021
    /// accoreconsole transcripts: RSCRIPT/DELAY/RESUME/'RESUME and silent pause on script errors, UNDEFINE/REDEFINE and
    /// distinct _ vs . prefixes, SCRIPT FILEDIA and missing-file message, idle apostrophe commands, RE-INIT/REINIT and
    /// acad.pgp aliases, LastCommandName preservation after start refusals, and MULTIPLE's unknown-command message.
    /// </summary>
    public sealed class Audit70DispatcherAndScriptTests
    {
        private static string WriteTempScript(string content)
        {
            string file = Path.Combine(Path.GetTempPath(), "gh-audit70-" + Guid.NewGuid().ToString("N") + ".scr");
            File.WriteAllText(file, content);
            return file;
        }

        // ---- Row 1: RSCRIPT, DELAY, RESUME, 'RESUME and silent script pause ----

        [Fact]
        public void Row1_Delay_PromptsAccepts0To32767_RefusesOutOfRangeAndEndsOnEmptyEnter()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "DELAY");
            Assert.Equal("Enter delay time (in milliseconds):", session.PromptText);

            // Empty Enter exits silently back to Command:.
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // Out-of-range and non-integer values refuse with AutoCAD 2021's exact wording and re-prompt.
            Run(session, "DELAY", "-1");
            Assert.Equal("Requires an integer between 0 and 32767.", session.History.Last());
            Assert.Equal("Enter delay time (in milliseconds):", session.PromptText);

            Run(session, "32768");
            Assert.Equal("Requires an integer between 0 and 32767.", session.History.Last());
            Assert.Equal("Enter delay time (in milliseconds):", session.PromptText);

            Run(session, "1.5");
            Assert.Equal("Requires an integer between 0 and 32767.", session.History.Last());
            Assert.Equal("Enter delay time (in milliseconds):", session.PromptText);

            Run(session, "0");
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row1_ScriptError_PausesSilentlyAndResumeContinuesRemainingLinesAndInlineTokens()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // RESUME when no script is paused is silent.
            Run(session, "RESUME");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, h => h.StartsWith("Unknown command", StringComparison.Ordinal));

            // Inline error pauses right after the refused token without printing "Script stopped at line ...".
            string file = WriteTempScript("NOSUCH_ONE CIRCLE 10,10 5\nCIRCLE 20,20 3\n");

            try
            {
                Run(session, "SCRIPT", file);

                Assert.False(session.IsRunning);
                Assert.Empty(All<DxfCircle>(document.ModelSpace));
                Assert.Contains("Unknown command \"NOSUCH_ONE\".  Press F1 for help.", session.History);
                Assert.DoesNotContain(session.History, h =>
                    h.StartsWith("Script stopped at line", StringComparison.Ordinal)
                );

                // RESUME continues from the remaining inline token and following lines.
                Run(session, "RESUME");

                Assert.False(session.IsRunning);
                Assert.Equal(2, All<DxfCircle>(document.ModelSpace).Count);
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void Row1_MidCommandScriptError_PausesAndTransparentResumeContinuesCommandAndScript()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            string file = WriteTempScript("LINE 0,40\nBADOPT_IN_LINE\n10,40\n\nCIRCLE 40,40 4\n");

            try
            {
                Run(session, "SCRIPT", file);

                Assert.True(session.IsRunning);
                Assert.Equal("LINE", session.Current.Name);
                Assert.Equal("Specify next point or [Undo]:", session.PromptText);
                Assert.Equal("Point or option keyword required.", session.History.Last());
                Assert.Empty(All<DxfLine>(document.ModelSpace));
                Assert.Empty(All<DxfCircle>(document.ModelSpace));

                // 'RESUME runs transparently, prints "Resuming LINE command.", finishes LINE and draws CIRCLE.
                Run(session, "'RESUME");

                Assert.False(session.IsRunning);
                Assert.Contains("Resuming LINE command.", session.History);
                DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
                Near(new GeoPoint3(0, 40, 0), line.StartPoint);
                Near(new GeoPoint3(10, 40, 0), line.EndPoint);
                DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
                Assert.Equal(4.0, circle.Radius, 9);
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void Row1_DelayOutOfRangeInScript_PausesScriptAtDelayPrompt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            string file = WriteTempScript("DELAY -1\nCIRCLE 10,10 5\n");

            try
            {
                Run(session, "SCRIPT", file);

                Assert.True(session.IsRunning);
                Assert.Equal("DELAY", session.Current.Name);
                Assert.Equal("Enter delay time (in milliseconds):", session.PromptText);
                Assert.Equal("Requires an integer between 0 and 32767.", session.History.Last());
                Assert.Empty(All<DxfCircle>(document.ModelSpace));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void Row1_Rscript_InvalidBeforeAnyScript_RepeatsLastScriptAndLoopsInsideScript()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // Before any script has run, RSCRIPT prints *Invalid*.
            Run(session, "RSCRIPT");
            Assert.Equal("*Invalid*", session.History.Last());

            // RSCRIPT at idle Command: repeats the last script.
            string onePass = WriteTempScript("POINT 1,1\n");

            try
            {
                Run(session, "SCRIPT", onePass);
                Assert.Single(All<DxfDBPoint>(document.ModelSpace));

                Run(session, "RSCRIPT");
                Assert.Equal(2, All<DxfDBPoint>(document.ModelSpace).Count);
            }
            finally
            {
                File.Delete(onePass);
            }

            // RSCRIPT inside a script restarts it from line 1 (2 passes gated by LISP counter).
            string twoPass = WriteTempScript(
                "(setq _r (if _r (1+ _r) 1))\n" + "POINT 5,5\n" + "(if (< _r 2) (command \"RSCRIPT\"))\n"
            );

            try
            {
                Run(session, "SCRIPT", twoPass);
                Assert.Equal(2, session.Lisp.GetValue("_R"));
                Assert.Equal(4, All<DxfDBPoint>(document.ModelSpace).Count);
            }
            finally
            {
                File.Delete(twoPass);
            }
        }

        [Fact]
        public void Row1_Rscript_ReadsTheSameFileAfterTheDrawingIsSavedInAnotherFolder()
        {
            string root = Path.Combine(Path.GetTempPath(), "gh-audit70-rs-" + Guid.NewGuid().ToString("N"));
            string folderA = Path.Combine(root, "a");
            string folderB = Path.Combine(root, "b");
            Directory.CreateDirectory(folderA);
            Directory.CreateDirectory(folderB);
            File.WriteAllText(Path.Combine(folderA, "x.scr"), "POINT 1,1\n");
            File.WriteAllText(Path.Combine(folderB, "x.scr"), "POINT 9,9\n");
            string previous = Environment.CurrentDirectory;

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                session.Tolerance = Tolerance.Default;

                // The drawing has no file yet, so the relative name is read from the working folder, where LEGACYCODESEARCH
                // lets a file of code be taken from, as AutoCAD 2021.
                session.LoadSecurity.LegacyCodeSearch = true;
                Environment.CurrentDirectory = folderA;
                Run(session, "SCRIPT", "x.scr");
                Assert.Single(All<DxfDBPoint>(document.ModelSpace));

                // Saved in the other folder, which holds a different x.scr: RSCRIPT still reads the first file.
                document.SaveAs(Path.Combine(folderB, "drawing.dxf"));
                Run(session, "RSCRIPT");

                List<DxfDBPoint> points = All<DxfDBPoint>(document.ModelSpace);
                Assert.Equal(2, points.Count);
                Assert.All(points, p => Assert.Equal(1.0, p.Position.X, 6));
            }
            finally
            {
                Environment.CurrentDirectory = previous;
                Directory.Delete(root, true);
            }
        }

        // ---- Row 2: UNDEFINE / REDEFINE and _ vs . prefixes ----

        [Fact]
        public void Row2_UndefineAndRedefine_ControlBuiltInsVariablesAliasesLispAndDotBypass()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // Rejects unknown names, aliases and empty input.
            Run(session, "UNDEFINE", "NOSUCH_UND");
            Assert.Equal("Unknown command name.", session.History.Last());

            Run(session, "UNDEFINE", "L");
            Assert.Equal("Unknown command name.", session.History.Last());

            Run(session, "UNDEFINE", Enter);
            Assert.Equal("Unknown command name.", session.History.Last());

            Run(session, "REDEFINE", "NOSUCH_RED");
            Assert.Equal("Unknown command name.", session.History.Last());

            // UNDEFINE LINE disables LINE, _LINE, alias L and (command "LINE"), while .LINE / ._LINE / _.LINE still work.
            Run(session, "UNDEFINE", "LINE");
            Assert.DoesNotContain("Unknown command name.", session.History.Skip(session.History.Count - 2));

            Assert.False(session.Start("LINE"));
            Assert.Equal("Unknown command \"LINE\".  Press F1 for help.", session.History.Last());

            Assert.False(session.Start("_LINE"));
            Assert.Equal("Unknown command \"LINE\".  Press F1 for help.", session.History.Last());

            Assert.False(session.Start("L"));
            Assert.Equal("Unknown command \"L\".  Press F1 for help.", session.History.Last());

            // .LINE, ._LINE and _.LINE bypass UNDEFINE.
            Run(session, ".LINE", "0,0", "5,0", Enter);
            Run(session, "._LINE", "0,1", "5,1", Enter);
            Run(session, "_.LINE", "0,2", "5,2", Enter);
            Assert.Equal(3, All<DxfLine>(document.ModelSpace).Count);

            // Pressing Enter after _.LINE preserves the dot prefix so it repeats .LINE even while LINE is undefined.
            Assert.Equal(".LINE", session.LastCommandName);
            Run(session, Enter, "0,3", "5,3", Enter);
            Assert.Equal(4, All<DxfLine>(document.ModelSpace).Count);

            // AutoLISP (defun c:line ...) runs for LINE and _LINE when LINE is undefined, while .LINE still runs built-in.
            Run(session, "(defun c:line () (setq _custom_ran 1) (princ))");
            Run(session, "LINE");
            Assert.Equal(1, session.Lisp.GetValue("_CUSTOM_RAN"));
            Run(session, "(setq _custom_ran 0)");
            Run(session, "_LINE");
            Assert.Equal(1, session.Lisp.GetValue("_CUSTOM_RAN"));

            // (command "LINE") is refused while (command ".LINE" ...) runs built-in.
            Run(session, "(command \"LINE\")");
            Assert.Contains(session.History, h => h.Contains("Unknown command \"LINE\".  Press F1 for help."));
            Run(session, "(command \".LINE\" \"0,4\" \"5,4\" \"\")");
            Assert.Equal(5, All<DxfLine>(document.ModelSpace).Count);

            // REDEFINE LINE restores LINE over c:line.
            Run(session, "REDEFINE", "LINE");
            Run(session, "LINE", "0,5", "5,5", Enter);
            Assert.Equal(6, All<DxfLine>(document.ModelSpace).Count);

            // System variables can also be undefined and bypassed with dot.
            Run(session, "UNDEFINE", "OSMODE");
            Assert.False(session.Start("OSMODE"));
            Assert.Equal("Unknown command \"OSMODE\".  Press F1 for help.", session.History.Last());
            Run(session, ".OSMODE", "37");
            Assert.Equal("37", session.Registry.FindVariable("OSMODE").GetValue(session));
            Run(session, "REDEFINE", "OSMODE");
            Run(session, "OSMODE", "0");
            Assert.Equal("0", session.Registry.FindVariable("OSMODE").GetValue(session));
        }

        // ---- Row 6: SCRIPT FILEDIA and missing .scr message ----

        [Fact]
        public void Row6_Script_UsesFileDialogWhenFilediaIs1_AndPrintsAutoCadMissingFileMessage()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // Missing file prints "<leaf>": Can't find file. with .scr appended if needed.
            string missingWithScr = Path.Combine(
                Path.GetTempPath(),
                "does_not_exist_" + Guid.NewGuid().ToString("N") + ".scr"
            );
            Run(session, "SCRIPT", missingWithScr);
            Assert.Equal("\"" + Path.GetFileName(missingWithScr) + "\": Can't find file.", session.History.Last());

            string missingNoExt = Path.Combine(Path.GetTempPath(), "no_ext_" + Guid.NewGuid().ToString("N"));
            Run(session, "SCRIPT", missingNoExt);
            Assert.Equal("\"" + Path.GetFileName(missingNoExt) + ".scr\": Can't find file.", session.History.Last());

            // FILEDIA = 1 requests GETFILED with .scr filter; FILEDIA = 0 prompts on the command line instead.
            string scriptFile = WriteTempScript("POINT 9,9\n");

            try
            {
                CadGetFileRequest seen = null;
                session.UiRequested += (_, e) =>
                {
                    if (e.Name == "GETFILED" && e.GetFile != null)
                    {
                        seen = e.GetFile;
                        e.Answer = scriptFile;
                        e.Handled = true;
                    }
                };

                Run(session, "SCRIPT");
                Assert.NotNull(seen);
                Assert.Equal("scr", seen.Extension);
                Assert.Single(All<DxfDBPoint>(document.ModelSpace));

                // FILEDIA = 0 skips GETFILED and asks on the command line.
                seen = null;
                Run(session, "FILEDIA", "0");
                Run(session, "SCRIPT");
                Assert.Null(seen);
                Assert.Equal("Enter script file name:", session.PromptText);
                Run(session, Esc);
            }
            finally
            {
                File.Delete(scriptFile);
            }
        }

        // ---- Row 8: Transparent apostrophe at idle Command: prompt ----

        [Fact]
        public void Row8_ApostropheAtIdleCommandPrompt_MatchesAutoCadMessagesAndPreservesLastCommand()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "ID", "1,1");
            Assert.Equal("ID", session.LastCommandName);

            // Non-transparent built-in command at idle prompt.
            Assert.False(session.Start("'LINE"));
            Assert.Equal("** That command may not be invoked transparently **", session.History.Last());
            Assert.Equal("ID", session.LastCommandName);

            Assert.False(session.Start("'_.LINE"));
            Assert.Equal("** That command may not be invoked transparently **", session.History.Last());
            Assert.Equal("ID", session.LastCommandName);

            // Unknown command with apostrophe strips ' and _/. before printing Unknown command.
            Assert.False(session.Start("'nosuchcmd"));
            Assert.Equal("Unknown command \"NOSUCHCMD\".  Press F1 for help.", session.History.Last());

            Assert.False(session.Start("'_.nosuchcmd"));
            Assert.Equal("Unknown command \"NOSUCHCMD\".  Press F1 for help.", session.History.Last());

            // Bare apostrophe stays "'".
            Assert.False(session.Start("'"));
            Assert.Equal("Unknown command \"'\".  Press F1 for help.", session.History.Last());
        }

        // ---- Row 9: RE-INIT, REINIT and acad.pgp aliases ----

        [Fact]
        public void Row9_ReInitVariableAndReinitCommand_ValidateRangeResetToZeroAndReloadAcadPgp()
        {
            CadDocument document = Blank();
            string tempDir = Path.Combine(Path.GetTempPath(), "gh-reinit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                string pgp = Path.Combine(tempDir, "acad.pgp");
                File.WriteAllText(pgp, "; custom test alias\nZZT, *LINE\n");
                document.SupportFolders = new[] { tempDir };

                CadCommandSession session = Session(document);

                // RE-INIT validates 0..31 and has a non-empty description.
                Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of("RE-INIT")));
                Assert.Null(session.Registry.Find("ZZT"));

                Run(session, "RE-INIT", "-1");
                Assert.Equal("Requires an integer between 0 and 31.", session.History.Last());
                Run(session, "99");
                Assert.Equal("Requires an integer between 0 and 31.", session.History.Last());

                // Setting bit 16 reloads acad.pgp and reads back as 0 (as in AutoCAD 2021).
                Run(session, "16");
                Assert.False(session.IsRunning);
                Assert.Equal("LINE", session.Registry.Find("ZZT")?.Name);
                Assert.Equal("0", session.Registry.FindVariable("RE-INIT").GetValue(session));

                // Updating acad.pgp and calling REINIT reloads it too.
                File.WriteAllText(pgp, "ZZT, *CIRCLE\n");
                Run(session, "REINIT");
                Assert.False(session.IsRunning);
                Assert.Equal("CIRCLE", session.Registry.Find("ZZT")?.Name);
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void Row9_DefaultShortcuts_MapsLoToMinusLayoutAndIncludesMissingAutoCad2021PgpAliases()
        {
            CadCommandRegistry registry = CadCommandRegistry.CreateDefault();

            var expected = new Dictionary<string, string>
            {
                ["LO"] = "-LAYOUT",
                ["3DMIRROR"] = "MIRROR3D",
                ["3P"] = "3DPOLY",
                ["AC"] = "BACTION",
                ["BVS"] = "BVSTATE",
                ["CBAR"] = "CONSTRAINTBAR",
                ["CL"] = "CENTERLINE",
                ["CM"] = "CENTERMARK",
                ["CONTENT"] = "ADCENTER",
                ["CSETTINGS"] = "CONSTRAINTSETTINGS",
                ["DCON"] = "DIMCONSTRAINT",
                ["DELCON"] = "DELCONSTRAINT",
                ["DL"] = "DATALINK",
                ["DLU"] = "DATALINKUPDATE",
                ["DX"] = "DATAEXTRACTION",
                ["GCON"] = "GEOMCONSTRAINT",
                ["PAR"] = "PARAMETERS",
                ["-PAR"] = "-PARAMETERS",
                ["PARAM"] = "BPARAMETER",
                ["SAVEURL"] = "SAVE",
                ["SSM"] = "SHEETSET",
            };

            foreach (KeyValuePair<string, string> pair in expected)
            {
                Assert.Equal(pair.Value, CadShortcuts.Default.Aliases[pair.Key]);
                CadCommand command = registry.Find(pair.Key);
                Assert.NotNull(command);
                Assert.Equal(pair.Value, command.Name);
            }
        }

        // ---- Row 11: LastCommandName not overwritten by refused commands ----

        [Fact]
        public void Row11_CommandRefusedInModelTab_DoesNotOverwriteLastCommandName()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "LAYERP");
            Assert.Equal("LAYERP", session.LastCommandName);

            foreach (string refused in new[] { "MSPACE", "PSPACE", "VPSCALE", "MVIEW", "VPCLIP" })
            {
                Run(session, refused);
                Assert.Equal("** Command not allowed in Model Tab **", session.History.Last());
                Assert.Equal("LAYERP", session.LastCommandName);
            }

            // Pressing Enter repeats LAYERP, not MSPACE/VPCLIP.
            Run(session, Enter);
            Assert.Equal("*No previous layer status*", session.History.Last());
        }

        // ---- Row 12: MULTIPLE unknown command message upper-cased without prefixes ----

        [Fact]
        public void Row12_Multiple_UnknownCommandMessage_IsUppercasedWithoutPrefixesAndRespectsUndefine()
        {
            CadCommandSession session = Session(Blank());

            foreach (string typed in new[] { "nosuchmult", "_nosuchmult", ".nosuchmult", "_.nosuchmult" })
            {
                Run(session, "MULTIPLE", typed);
                Assert.Equal("Unknown command \"NOSUCHMULT\".  Press F1 for help.", session.History.Last());
            }

            // Undefined command is also rejected by MULTIPLE unless dot-prefixed.
            Run(session, "UNDEFINE", "POINT");
            Run(session, "MULTIPLE", "POINT");
            Assert.Equal("Unknown command \"POINT\".  Press F1 for help.", session.History.Last());
        }
    }
}
