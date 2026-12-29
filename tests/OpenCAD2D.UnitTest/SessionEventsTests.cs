using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The public events of a document's command line (EV-1) and of a drawing's save (EV-4): the order they come in, as measured
    /// in AutoCAD 2021's accoreconsole (the audit of 2026-12-12, report section 3), the value a handler of a system variable
    /// reads, and what a handler that throws or calls back does.
    /// </summary>
    public sealed class SessionEventsTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        // A session that writes every event it raises to the list, in order, as name:argument.
        private static CadCommandSession Recording(List<string> events, CadDocument document = null)
        {
            CadCommandSession session = Session(document ?? Blank());
            session.CommandWillStart += (s, e) => events.Add("CommandWillStart:" + e.GlobalCommandName);
            session.CommandEnded += (s, e) => events.Add("CommandEnded:" + e.GlobalCommandName);
            session.CommandCancelled += (s, e) => events.Add("CommandCancelled:" + e.GlobalCommandName);
            session.CommandFailed += (s, e) => events.Add("CommandFailed:" + e.GlobalCommandName);
            session.UnknownCommand += (s, e) => events.Add("UnknownCommand:" + e.GlobalCommandName);
            session.LispWillStart += (s, e) => events.Add("LispWillStart:" + e.FirstLine);
            session.LispEnded += (s, e) => events.Add("LispEnded");
            session.LispCancelled += (s, e) => events.Add("LispCancelled");
            return session;
        }

        private static string[] Lines(CadCommandSession session) => session.History.Select(l => l.TrimEnd()).ToArray();

        private static double Ltscale(CadCommandSession session) => (double)session.Editor.GetVariable("LTSCALE");

        private static IEnumerable<CadPrompt> Boom(CadCommandContext c)
        {
            if (c != null)
            {
                throw new InvalidOperationException("boom");
            }

            yield break;
        }

        #region Commands

        [Fact]
        public void ACommandTyped_RaisesWillStartAndEndedWithItsName()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Equal(new[] { "CommandWillStart:LINE", "CommandEnded:LINE" }, events);
        }

        [Fact]
        public void TheNameIsInCapitalsWithoutTheUnderscoreAndTheDotAndAnAliasGivesTheCommandsOwn()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);

            Run(session, "_.line", Esc, "L", Esc, "-layout", Esc);

            Assert.Equal(
                new[]
                {
                    "CommandWillStart:LINE",
                    "CommandCancelled:LINE",
                    "CommandWillStart:LINE",
                    "CommandCancelled:LINE",
                    "CommandWillStart:-LAYOUT",
                    "CommandCancelled:-LAYOUT",
                },
                events
            );
        }

        [Fact]
        public void ACommandThatEscEnded_RaisesCancelledAndNoEnded()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);

            Run(session, "CIRCLE", P(0, 0), Esc);

            Assert.Equal(new[] { "CommandWillStart:CIRCLE", "CommandCancelled:CIRCLE" }, events);
        }

        [Fact]
        public void ANameThatIsNoCommand_RaisesOnlyUnknownCommandInCapitals()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);

            Run(session, "foobar");

            Assert.Equal(new[] { "UnknownCommand:FOOBAR" }, events);
        }

        [Fact]
        public void ACommandThatFailed_RaisesFailedInPlaceOfEnded()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);

            session.Start(new CadCommand("BOOM", Boom));

            Assert.Equal(new[] { "CommandWillStart:BOOM", "CommandFailed:BOOM" }, events);
        }

        [Fact]
        public void TheEventsAreRaisedWithNoReactorAndAfterTheHandlersOfCSharpTheReactorsAreCalled()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);
            session.CommandEnded += (s, e) => session.Write("from-csharp");
            Run(session, "(defun cb (r a) (princ \"from-lisp\"))");
            Run(session, "(vlr-command-reactor nil '((:vlr-commandEnded . cb)))");

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            string[] lines = Lines(session);
            int csharp = Array.FindIndex(lines, l => l == "from-csharp");
            int lisp = Array.FindIndex(lines, l => l == "from-lisp");
            Assert.True(csharp >= 0 && lisp >= 0, string.Join("|", lines));
            Assert.True(csharp < lisp, string.Join("|", lines));
        }

        #endregion

        #region AutoLISP

        [Fact]
        public void ACommandOfAFormOfAutoLisp_IsBetweenLispWillStartAndLispEnded()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);

            Run(session, "(command \"_.LINE\" \"0,0\" \"10,0\" \"\")");

            Assert.Equal(
                new[]
                {
                    "LispWillStart:(command \"_.LINE\" \"0,0\" \"10,0\" \"\")",
                    "CommandWillStart:LINE",
                    "CommandEnded:LINE",
                    "LispEnded",
                },
                events
            );
        }

        [Fact]
        public void ACommandOfAFormThatWaitsForItsAnswer_IsCancelledAfterTheFormEnds()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);

            Run(session, "(command \"_.CIRCLE\" \"0,0\" \"zz\")");
            Run(session, Esc);

            Assert.Equal(
                new[]
                {
                    "LispWillStart:(command \"_.CIRCLE\" \"0,0\" \"zz\")",
                    "CommandWillStart:CIRCLE",
                    "LispEnded",
                    "CommandCancelled:CIRCLE",
                },
                events
            );
        }

        [Fact]
        public void AnExitAndAnErrorOfAForm_RaiseOnlyLispWillStartAndLispEnded()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);

            Run(session, "(exit)", "(/ 1 0)");

            Assert.Equal(new[] { "LispWillStart:(exit)", "LispEnded", "LispWillStart:(/ 1 0)", "LispEnded" }, events);
        }

        [Fact]
        public void AFunctionTypedAsACommand_RaisesLispWillStartOfItsCallAndNoCommandEvent()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);
            Run(session, "(defun c:ZZ () (princ))");
            events.Clear();

            Run(session, "ZZ");

            Assert.Equal(new[] { "LispWillStart:(C:ZZ)", "LispEnded" }, events);
        }

        [Fact]
        public void ALineWithTwoForms_RaisesTheEventsOnceForEachForm()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);

            Run(session, "(setq a 1) (setq b 2)");

            Assert.Equal(
                new[] { "LispWillStart:(setq a 1)", "LispWillStart:(setq b 2)", "LispEnded", "LispEnded" },
                events
            );
        }

        [Fact]
        public void EscAtAGetFunction_RaisesLispCancelledBeforeLispEnded()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);

            Run(session, "(getstring \"Name: \")", Esc);

            Assert.Equal(new[] { "LispWillStart:(getstring \"Name: \")", "LispCancelled", "LispEnded" }, events);
        }

        #endregion

        #region System variables

        [Fact]
        public void SetvarOfARoutine_RaisesChangingWithTheOldValueAndChangedWithTheNewOne()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();
            session.SystemVariableChanging += (s, e) => seen.Add("Changing:" + e.Name + "=" + Ltscale(session));
            session.SystemVariableChanged += (s, name) => seen.Add("Changed:" + name + "=" + Ltscale(session));

            Run(session, "(setvar \"ltscale\" 3.0)");

            Assert.Equal(new[] { "Changing:LTSCALE=1", "Changed:LTSCALE=3" }, seen);
        }

        [Fact]
        public void SetVariableOfTheEditor_RaisesChangingWithTheOldValueAndChangedWithTheNewOne()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();
            session.SystemVariableChanging += (s, e) => seen.Add("Changing:" + e.Name + "=" + Ltscale(session));
            session.SystemVariableChanged += (s, name) => seen.Add("Changed:" + name + "=" + Ltscale(session));

            session.Editor.SetVariable("LTSCALE", 3.0);

            Assert.Equal(new[] { "Changing:LTSCALE=1", "Changed:LTSCALE=3" }, seen);
        }

        [Fact]
        public void TheSameValueSetByARoutine_RaisesBothEvents()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();
            session.SystemVariableChanging += (s, e) => seen.Add("Changing:" + e.Name);
            session.SystemVariableChanged += (s, name) => seen.Add("Changed:" + name);

            session.Editor.SetVariable("LTSCALE", 1.0);

            Assert.Equal(new[] { "Changing:LTSCALE", "Changed:LTSCALE" }, seen);
        }

        [Fact]
        public void ARefusedValue_RaisesNeitherEventOfCSharpNorTheReactorsOfAutoLisp()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();
            session.SystemVariableChanging += (s, e) => seen.Add("Changing:" + e.Name);
            session.SystemVariableChanged += (s, name) => seen.Add("Changed:" + name);
            Run(
                session,
                "(setq log nil)",
                "(defun cb (r a) (setq log (cons (vlr-current-reaction-name) log)))",
                "(vlr-sysvar-reactor nil '((:vlr-sysVarWillChange . cb) (:vlr-sysVarChanged . cb)))"
            );

            Run(
                session,
                "(vl-catch-all-apply 'setvar '(\"LTSCALE\" \"abc\"))",
                "(vl-catch-all-apply 'setvar '(\"PICKBOX\" -5))",
                "(vl-catch-all-apply 'setvar '(\"LTSCALE\" -1.0))",
                "(vl-catch-all-apply 'setvar '(\"DWGNAME\" \"x\"))",
                "(vl-catch-all-apply 'setvar '(\"NOSUCHVAR\" 1))"
            );
            Assert.Throws<ArgumentException>(() => session.Editor.SetVariable("LTSCALE", "abc"));
            Assert.Throws<ArgumentException>(() => session.Editor.SetVariable("EXTMIN", new[] { 0.0, 0.0, 0.0 }));

            Assert.Empty(seen);
            Assert.Equal("nil", LispInterpreter.Print(session.Lisp.GetValue("LOG"), true));
            Assert.Equal(1.0, Ltscale(session));
        }

        [Fact]
        public void ARefusedTextVariableOfARoutine_RaisesNothingAndAnAcceptedOneRaisesBoth()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();
            session.SystemVariableChanging += (s, e) => seen.Add("Changing:" + e.Name);
            session.SystemVariableChanged += (s, name) => seen.Add("Changed:" + name);

            Run(session, "(vl-catch-all-apply 'setvar '(\"CLAYER\" \"NoSuchLayer\"))");
            Assert.Empty(seen);

            Run(session, "(setvar \"CLAYER\" \"0\")");
            Assert.Equal(new[] { "Changing:CLAYER", "Changed:CLAYER" }, seen);
        }

        [Fact]
        public void TheSetvarCommand_RaisesBothEventsOnceTheValueIsWritten_ForTheSameValueToo()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();

            // Only Changing is heard: that alone makes SETVAR tell the changes.
            session.SystemVariableChanging += (s, e) => seen.Add("Changing:" + e.Name + "=" + Ltscale(session));
            session.CommandWillStart += (s, e) => seen.Add("CommandWillStart:" + e.GlobalCommandName);
            session.CommandEnded += (s, e) => seen.Add("CommandEnded:" + e.GlobalCommandName);

            Run(session, "SETVAR", "LTSCALE", "2");
            Run(session, "SETVAR", "LTSCALE", "2");

            // On the command path the value is already written when the event is raised: the documented difference.
            Assert.Equal(
                new[]
                {
                    "CommandWillStart:SETVAR",
                    "Changing:LTSCALE=2",
                    "CommandEnded:SETVAR",
                    "CommandWillStart:SETVAR",
                    // AutoCAD 2021 (C63): SETVAR to the value the variable has raises both events.
                    "Changing:LTSCALE=2",
                    "CommandEnded:SETVAR",
                },
                seen
            );
        }

        [Fact]
        public void ACommandNamedAfterAVariable_RaisesBothEventsBetweenItsStartAndItsEnd()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();
            session.SystemVariableChanging += (s, e) => seen.Add("Changing:" + e.Name);
            session.SystemVariableChanged += (s, name) => seen.Add("Changed:" + name);
            session.CommandWillStart += (s, e) => seen.Add("CommandWillStart:" + e.GlobalCommandName);
            session.CommandEnded += (s, e) => seen.Add("CommandEnded:" + e.GlobalCommandName);

            Run(session, "LTSCALE", "4");

            Assert.Equal(
                new[] { "CommandWillStart:LTSCALE", "Changing:LTSCALE", "Changed:LTSCALE", "CommandEnded:LTSCALE" },
                seen
            );
        }

        [Fact]
        public void TheReactorsOfAutoLisp_AreCalledAfterTheHandlersOfCSharpForAVariable()
        {
            CadCommandSession session = Session(Blank());
            session.SystemVariableChanging += (s, e) => session.Write("from-csharp");
            Run(
                session,
                "(defun cb (r a) (princ \"from-lisp\"))",
                "(vlr-sysvar-reactor nil '((:vlr-sysVarWillChange . cb)))"
            );

            session.Editor.SetVariable("LTSCALE", 3.0);

            string[] lines = Lines(session);
            int csharp = Array.FindIndex(lines, l => l == "from-csharp");
            int lisp = Array.FindIndex(lines, l => l == "from-lisp");
            Assert.True(csharp >= 0 && lisp >= 0, string.Join("|", lines));
            Assert.True(csharp < lisp, string.Join("|", lines));
        }

        #endregion

        #region Saving

        private static string TempFile(string extension) =>
            Path.Combine(Path.GetTempPath(), "events-" + Guid.NewGuid().ToString("N") + extension);

        [Fact]
        public void QsaveOfADrawingWithAFile_RaisesBeginSaveAndSaveCompleteBetweenTheCommandsStartAndEnd()
        {
            string path = TempFile(".dxf");

            try
            {
                var events = new List<string>();
                CadCommandSession session = Recording(events);
                session.Document.SaveAs(path);
                string full = Path.GetFullPath(path);
                session.Document.BeginSave += (s, e) => events.Add("BeginSave:" + e.FileName);
                session.Document.SaveComplete += (s, e) => events.Add("SaveComplete:" + e.FileName);
                session.Document.AbortSave += (s, e) => events.Add("AbortSave");
                session.Document.Changed += (s, e) =>
                {
                    if (e.Kind == CadChangeKind.Saved)
                    {
                        events.Add("Changed:Saved");
                    }
                };

                Run(session, "QSAVE");

                Assert.Equal(
                    new[]
                    {
                        "CommandWillStart:QSAVE",
                        "BeginSave:" + full,
                        "SaveComplete:" + full,
                        "Changed:Saved",
                        "CommandEnded:QSAVE",
                    },
                    events
                );
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ASaveAs_RaisesBeginSaveBeforeTheFileIsWrittenAndSaveCompleteAfterWithTheFileNameSet()
        {
            string path = TempFile(".dxf");

            try
            {
                CadDocument document = Blank();
                var seen = new List<string>();
                document.BeginSave += (s, e) => seen.Add("BeginSave:" + File.Exists(path) + ":" + document.HasFile);
                document.SaveComplete += (s, e) =>
                    seen.Add("SaveComplete:" + File.Exists(path) + ":" + (document.FileName == e.FileName));

                document.SaveAs(path);

                Assert.Equal(new[] { "BeginSave:False:False", "SaveComplete:True:True" }, seen);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ASaveThatCannotWriteTheFile_RaisesBeginSaveThenAbortSaveAndStillThrows()
        {
            string blocker = TempFile(".txt");
            File.WriteAllText(blocker, "a file where a folder is needed");

            try
            {
                CadDocument document = Blank();
                var seen = new List<string>();
                document.BeginSave += (s, e) => seen.Add("BeginSave");
                document.SaveComplete += (s, e) => seen.Add("SaveComplete");
                document.AbortSave += (s, e) => seen.Add("AbortSave");

                Assert.ThrowsAny<Exception>(() => document.SaveAs(Path.Combine(blocker, "plan.dxf")));

                Assert.Equal(new[] { "BeginSave", "AbortSave" }, seen);
            }
            finally
            {
                File.Delete(blocker);
            }
        }

        [Fact]
        public void ASaveOfAGroupOfEditsRefused_RaisesNoSaveEvent()
        {
            CadDocument document = Blank();
            var seen = new List<string>();
            document.BeginSave += (s, e) => seen.Add("BeginSave");
            document.AbortSave += (s, e) => seen.Add("AbortSave");
            document.BeginGroup("TEST");

            Assert.Throws<InvalidOperationException>(() => document.SaveAs(TempFile(".dxf")));

            Assert.Empty(seen);
            document.EndGroup();
        }

        [Fact]
        public void ACopyWrittenWithSaveCopy_RaisesNoSaveEvent()
        {
            string path = TempFile(".dxf");

            try
            {
                CadDocument document = Blank();
                var seen = new List<string>();
                document.BeginSave += (s, e) => seen.Add("BeginSave");
                document.SaveComplete += (s, e) => seen.Add("SaveComplete");

                document.SaveCopy(path, null);

                Assert.Empty(seen);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void TheSaveEvents_ReachTheReactorsOfAutoLispAfterTheHandlersOfCSharp()
        {
            string path = TempFile(".dxf");

            try
            {
                CadCommandSession session = Session(Blank());
                session.Document.BeginSave += (s, e) => session.Write("from-csharp");
                Run(
                    session,
                    "(defun cb (r a) (princ \"from-lisp\"))",
                    "(vlr-dwg-reactor nil '((:vlr-beginSave . cb)))"
                );

                session.Document.SaveAs(path);

                string[] lines = Lines(session);
                int csharp = Array.FindIndex(lines, l => l == "from-csharp");
                int lisp = Array.FindIndex(lines, l => l == "from-lisp");
                Assert.True(csharp >= 0 && lisp >= 0, string.Join("|", lines));
                Assert.True(csharp < lisp, string.Join("|", lines));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void AHandlerOfBeginSaveThatThrows_DoesNotStopTheSaveOrTheNextHandler()
        {
            string path = TempFile(".dxf");

            try
            {
                CadDocument document = Blank();
                var seen = new List<string>();
                document.BeginSave += (s, e) => throw new InvalidOperationException("boom");
                document.BeginSave += (s, e) => seen.Add("second");
                document.SaveComplete += (s, e) => seen.Add("complete");

                document.SaveAs(path);

                Assert.Equal(new[] { "second", "complete" }, seen);
                Assert.True(File.Exists(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        #endregion

        #region Handlers that throw, call back, or leave

        [Fact]
        public void AHandlerThatThrows_IsWrittenToTheCommandLineAndTheNextHandlerAndTheCommandGoOn()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);
            session.CommandEnded += (s, e) => throw new InvalidOperationException("boom");
            session.CommandEnded += (s, e) => events.Add("second");

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Equal(new[] { "CommandWillStart:LINE", "CommandEnded:LINE", "second" }, events);
            Assert.Contains("; error in event handler: boom", Lines(session));
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfLine>(session.Document.ModelSpace));
        }

        [Fact]
        public void AHandlerThatThrowsForAVariable_NoLongerReachesTheCallerOfSetVariable()
        {
            CadCommandSession session = Session(Blank());
            session.SystemVariableChanged += (s, name) => throw new InvalidOperationException("boom");

            session.Editor.SetVariable("LTSCALE", 3.0);

            Assert.Equal(3.0, Ltscale(session));
            Assert.Contains("; error in event handler: boom", Lines(session));
        }

        [Fact]
        public void AHandlerThatStartsOrFeedsACommand_IsRefusedAndTheRefusalIsWrittenAsAHandlerError()
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);
            var refusals = new List<string>();
            session.CommandWillStart += (s, e) =>
            {
                try
                {
                    session.Start("CIRCLE");
                }
                catch (InvalidOperationException exception)
                {
                    refusals.Add(exception.Message);
                    throw;
                }
            };
            session.CommandEnded += (s, e) => session.Feed("LINE");

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Equal(new[] { "CommandWillStart:LINE", "CommandEnded:LINE" }, events);
            Assert.Single(refusals);
            Assert.Contains("Start cannot be called from an event handler", refusals[0], StringComparison.Ordinal);
            Assert.Contains(Lines(session), l =>
                l.StartsWith("; error in event handler: Start cannot", StringComparison.Ordinal)
            );
            Assert.Contains(Lines(session), l =>
                l.StartsWith("; error in event handler: Feed cannot", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void AHandlerThatSetsTheVariableItIsRaisedFor_StopsAtAHundredHandlersWithOneLine()
        {
            CadCommandSession session = Session(Blank());
            int count = 0;
            session.SystemVariableChanging += (s, e) =>
            {
                count++;
                session.Editor.SetVariable("LTSCALE", 2.0);
            };

            session.Editor.SetVariable("LTSCALE", 3.0);

            Assert.Equal(100, count);
            Assert.Single(Lines(session), l => l == "; error: event cascade stopped");
        }

        [Fact]
        public void AHandlerThatTakesItselfOut_IsNotCalledAgainAndTheNextOneIs()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();
            EventHandler<CadCommandEventArgs> once = null;
            once = (s, e) =>
            {
                seen.Add("once");
                session.CommandEnded -= once;
            };
            session.CommandEnded += once;
            session.CommandEnded += (s, e) => seen.Add("always");

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Equal(new[] { "once", "always", "always" }, seen);
        }

        [StructLayout(LayoutKind.Sequential, Size = 2048)]
        private struct Pad
        {
            public long First;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void Touch(ref Pad pad) => pad.First++;

        [Fact]
        public void AHandlerWithBigLocalsThatCascadesOnASmallStack_IsStoppedBeforeTheStackRunsOut()
        {
            int count = 0;
            string[] lines = null;
            Exception failure = null;
            var thread = new Thread(
                () =>
                {
                    try
                    {
                        CadCommandSession session = Session(Blank());
                        session.SystemVariableChanging += (s, e) =>
                        {
                            count++;
                            Pad pad = default;
                            Touch(ref pad);
                            session.Editor.SetVariable("LTSCALE", 2.0 + pad.First);
                        };

                        session.Editor.SetVariable("LTSCALE", 3.0);
                        lines = Lines(session);
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                },
                256 * 1024
            );
            thread.Start();
            thread.Join();

            Assert.Null(failure);
            Assert.InRange(count, 1, 99);
            Assert.Single(lines, l => l == "; error: event cascade stopped");
        }

        private static List<string> RefusalsFromAHandlerOfCommandWillStart(
            CadCommandSession session,
            Action<CadCommandSession> call
        )
        {
            var refusals = new List<string>();
            session.CommandWillStart += (s, e) =>
            {
                if (e.GlobalCommandName != "LINE")
                {
                    return;
                }

                try
                {
                    call(session);
                    refusals.Add("not refused");
                }
                catch (InvalidOperationException exception)
                {
                    refusals.Add(exception.Message);
                }
            };
            Run(session, "LINE");
            Run(session, Esc);
            return refusals;
        }

        [Theory]
        [InlineData("Escape")]
        [InlineData("Enter")]
        [InlineData("FeedSelection")]
        [InlineData("LoadLisp")]
        [InlineData("StartTool")]
        [InlineData("Lisp.Run")]
        [InlineData("Lisp.RunCommand")]
        [InlineData("Lisp.Load")]
        public void EveryWayToStartOrFeedACommandOrAForm_IsRefusedInAHandlerAndRaisesNoEventOfItsOwn(string member)
        {
            var events = new List<string>();
            CadCommandSession session = Recording(events);
            Action<CadCommandSession> call;

            switch (member)
            {
                case "Escape":
                    call = x => x.Escape();
                    break;
                case "Enter":
                    call = x => x.Enter();
                    break;
                case "FeedSelection":
                    call = x => x.FeedSelection(new[] { "A1" });
                    break;
                case "LoadLisp":
                    call = x => x.LoadLisp("none.lsp");
                    break;
                case "StartTool":
                    call = x => x.StartTool(CadTool.ForCommand("Circle", "_.CIRCLE"));
                    break;
                case "Lisp.Run":
                    call = x => x.Lisp.Run("(command \"_.CIRCLE\" \"0,0\" \"5\")");
                    break;
                case "Lisp.RunCommand":
                    call = x => x.Lisp.RunCommand("zz");
                    break;
                default:
                    call = x => x.Lisp.Load("none.lsp");
                    break;
            }

            List<string> refusals = RefusalsFromAHandlerOfCommandWillStart(session, call);

            Assert.Equal(
                new[] { member + " cannot be called from an event handler: keep the work for after the event." },
                refusals
            );
            Assert.Equal(new[] { "CommandWillStart:LINE", "CommandCancelled:LINE" }, events);
        }

        [Fact]
        public void ARefusedHandlerCallIsWrittenToTheCommandLineAsAHandlerError()
        {
            CadCommandSession session = Session(Blank());
            session.CommandEnded += (s, e) => session.StartTool(CadTool.ForCommand("Circle", "_.CIRCLE"));

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Assert.Contains(
                "; error in event handler: StartTool cannot be called from an event handler: keep the work for after the event.",
                Lines(session)
            );
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AHandlerOfTheSystemVariablesBoxValue_ThatThrowsIsWrittenAndTheValueStillSet()
        {
            CadCommandSession session = Session(Blank());
            session.SystemVariableChanging += (s, e) => throw new InvalidOperationException("boom-changing");
            session.SystemVariableChanged += (s, name) => throw new InvalidOperationException("boom-changed");

            string refused = session.Registry.FindVariable("LTSCALE").SetFromText(session, "50");

            Assert.Null(refused);
            Assert.Equal(50.0, Ltscale(session));
            Assert.Contains("; error in event handler: boom-changing", Lines(session));
            Assert.Contains("; error in event handler: boom-changed", Lines(session));
        }

        [Fact]
        public void AChangeTheDrawingRefusesAfterChanging_RaisesNoChanged()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();
            session.SystemVariableChanging += (s, e) => seen.Add("Changing:" + e.Name);
            session.SystemVariableChanged += (s, name) => seen.Add("Changed:" + name);
            session.Document.BeginGroup("FAIL");
            session.Document.ApplyEdit(
                "BOOM",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, null, "X", "0", "1") },
                _ => throw new InvalidOperationException("boom")
            );
            Assert.True(session.Document.IsGroupTakenBack);

            Assert.False(session.Registry.FindVariable("LTSCALE").SetFromLisp(session, 2.5));

            Assert.Equal(new[] { "Changing:LTSCALE" }, seen);
            session.Document.EndGroup();
        }

        [Fact]
        public void ASaveAsTemplate_RaisesBeginSaveAndSaveCompleteWithTheDwtPath()
        {
            string path = TempFile(".dwt");

            try
            {
                CadDocument document = Blank();
                var seen = new List<string>();
                document.BeginSave += (s, e) => seen.Add("BeginSave:" + e.FileName);
                document.SaveComplete += (s, e) => seen.Add("SaveComplete:" + e.FileName);

                document.SaveAsTemplate(path, "A template", true, null);

                string full = Path.GetFullPath(path);
                Assert.Equal(new[] { "BeginSave:" + full, "SaveComplete:" + full }, seen);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ABeginSaveHandlerThatStartsACommand_IsRefusedAndTheSaveAndItsCommandGoOn()
        {
            string path = TempFile(".dxf");

            try
            {
                var events = new List<string>();
                CadCommandSession session = Recording(events);
                session.Document.SaveAs(path);
                var refusals = new List<string>();
                session.Document.BeginSave += (s, e) =>
                {
                    try
                    {
                        session.Start("LINE");
                    }
                    catch (InvalidOperationException exception)
                    {
                        refusals.Add(exception.Message);
                    }
                };
                session.Document.SaveComplete += (s, e) => events.Add("SaveComplete");

                Run(session, "QSAVE");

                Assert.Equal(new[] { "CommandWillStart:QSAVE", "SaveComplete", "CommandEnded:QSAVE" }, events);
                Assert.Single(refusals);
                Assert.StartsWith(
                    "Start cannot be called from an event handler",
                    refusals[0],
                    StringComparison.Ordinal
                );
                Assert.Empty(All<DxfLine>(session.Document.ModelSpace));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ASaveHandlerThatSavesAgain_IsRefusedAndDoesNotRecurse()
        {
            string path = TempFile(".dxf");
            string other = TempFile(".dxf");

            try
            {
                CadDocument document = Blank();
                var refusals = new List<string>();
                int completes = 0;
                document.SaveComplete += (s, e) =>
                {
                    completes++;

                    foreach (
                        Action again in new Action[]
                        {
                            () => document.SaveAs(other),
                            () => document.SaveAsTemplate(other, "x", true, null),
                            () => document.Save(),
                        }
                    )
                    {
                        try
                        {
                            again();
                        }
                        catch (InvalidOperationException exception)
                        {
                            refusals.Add(exception.Message);
                        }
                    }
                };

                document.SaveAs(path);

                Assert.Equal(1, completes);
                Assert.Equal(3, refusals.Count);
                Assert.All(refusals, m => Assert.Contains("cannot be called from a save event handler", m));
                Assert.False(File.Exists(other));
                document.SaveAs(other);
                Assert.True(File.Exists(other));
            }
            finally
            {
                File.Delete(path);
                File.Delete(other);
                File.Delete(Path.ChangeExtension(other, ".dwt"));
            }
        }

        [Fact]
        public void ASaveHandlerMayWriteACopyWithSaveCopy()
        {
            string path = TempFile(".dxf");
            string copy = TempFile(".dxf");

            try
            {
                CadDocument document = Blank();
                document.SaveComplete += (s, e) => document.SaveCopy(copy, null);

                document.SaveAs(path);

                Assert.True(File.Exists(copy));
            }
            finally
            {
                File.Delete(path);
                File.Delete(copy);
            }
        }

        #endregion
    }
}
