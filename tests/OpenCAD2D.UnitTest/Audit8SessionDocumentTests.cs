using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for the audit8 findings on <see cref="CadCommandSession"/> and <see cref="CadDocument"/>.
    /// </summary>
    public class Audit8SessionDocumentTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        // Row 4: RetireLispCarrier restores _grouped=false without closing the undo group OpenLispStep opened.
        [Fact]
        public void RetireLispCarrier_ClosesOpenLispUndoGroup_BeforeRestoringOuterCommand()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                "(progn (getpoint) (entmake '((0 . \"POINT\") (10 0 0 0))) (command))",
                "0,0",
                Esc
            );

            Assert.False(session.IsRunning);
            Assert.False(document.IsInGroup);
            Assert.Single(All<DxfDBPoint>(document.ModelSpace));
        }

        // Row 6: getint and getreal accept initget keywords, prefer valid numbers over numeric keywords, and allow transparent commands.
        [Fact]
        public void GetIntAndGetReal_AcceptInitgetKeywordsAndTransparentCommands()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Run(session, "(progn (initget \"Yes No\") (setq r1 (getint \"Count or [Yes/No]: \")))", "Yes");
            Assert.Equal("Yes", session.Lisp.Run("r1").Value);

            Run(session, "(progn (initget \"Yes No\") (setq r2 (getint \"Count or [Yes/No]: \")))", "Y");
            Assert.Equal("Yes", session.Lisp.Run("r2").Value);

            Run(session, "(progn (initget \"Yes No\") (setq r3 (getreal \"Val or [Yes/No]: \")))", "Yes");
            Assert.Equal("Yes", session.Lisp.Run("r3").Value);

            Run(session, "(progn (initget \"Yes No\") (setq r4 (getreal \"Val or [Yes/No]: \")))", "Y");
            Assert.Equal("Yes", session.Lisp.Run("r4").Value);

            // AutoCAD 2021 returns the integer 10 when 10 is typed even if "10" is listed in initget.
            Run(session, "(progn (initget \"10 20\") (setq r5 (getint \"Num or [10/20]: \")))", "10");
            Assert.Equal(10, session.Lisp.Run("r5").Value);

            // Transparent commands are allowed at getint and getreal prompts.
            Run(session, "(progn (initget \"Yes No\") (setq r6 (getreal \"Val or [Yes/No]: \")))");
            Assert.True(session.CanRunTransparent);
            Run(session, "'ORTHOMODE", "1", "3.5");
            Assert.True(document.Database.Orthomode);
            Assert.Equal(3.5, (double)session.Lisp.Run("r6").Value, 9);
        }

        // Row 7: Enter at FROM/TT/.X during "Select objects:" finishes selection, and during W refuses the window.
        [Fact]
        public void PointModifierEnter_DuringSelectionOrWindowOption_FinishesSelectionOrRefusesWindow()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "0,0", "10,0", Enter, "LINE", "0,10", "10,10", Enter);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);

            Run(session, "ERASE", "ALL", "FROM", Enter);
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfLine>(document.ModelSpace));

            Run(session, "LINE", "0,0", "10,0", Enter);
            Run(session, "ERASE", "W", "FROM", Enter);
            Assert.Contains("Invalid window specification.", session.History);
            Assert.Equal("Base point:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Invalid window specification.", session.History.Last());
            Assert.Equal("Base point:", session.PromptText);
            Run(session, Esc);
        }

        // Row 8 (part 2): SnapTyped falls back to Prompt.SnapFrom when Prompt.BasePoint is null (e.g. DIMLINEAR).
        [Fact]
        public void TypedPerpendicularSnap_UsesPromptSnapFrom_WhenPromptHasNoBasePoint()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "0,0", "100,0", Enter);
            session.LastPoint = P(40, 30);
            session.SnapAperture = 5.0;

            Run(session, "DIMLINEAR");
            Assert.Null(session.Prompt.BasePoint);
            Assert.Equal(P(40, 30), session.Prompt.SnapFrom);

            session.SnapOverride = CadSnapModes.Perpendicular;
            Run(session, "50,1", "100,0", "50,20");

            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Near(new GeoPoint3(40, 0, 0), dim.XLine1Point);
        }

        // Row 9: CadDocumentTimes.Julian matches AutoCAD 2021's midnight-based Julian day and handles years before 100.
        [Fact]
        public void JulianDate_UsesAutoCadMidnightEpoch_AndHandlesEarlyYears()
        {
            var sample = new DateTime(2026, 11, 17, 8, 38, 28);
            Assert.Equal("2461362.36004630", CadDocumentTimes.Julian(sample));

            var measured = new DateTime(2026, 12, 5, 18, 16, 22);
            Assert.Equal("2461380.76136574", CadDocumentTimes.Julian(measured));

            var early = new DateTime(50, 1, 1, 0, 0, 0);
            Assert.Equal("1739323.00000000", CadDocumentTimes.Julian(early));
        }

        // Row 10 (part 1): ShowSpace replay resolves spaces by name so Undo/Redo across layout creation restores CurrentSpace.
        [Fact]
        public void ShowSpaceUndoAndRedo_AfterLayoutRecreation_RestoresLayoutByName()
        {
            CadDocument document = Blank();
            CadLayouts.Add(document, "SheetNew", "ISO_A4", true);
            CadSpace sheet = document.Spaces.Single(s => s.Name == "SheetNew");
            Assert.True(document.ShowSpace(sheet).Succeeded);
            Assert.Equal("SheetNew", document.CurrentSpace.Name);

            Assert.True(document.Undo());
            Assert.Equal("Model", document.CurrentSpace.Name);
            Assert.True(document.Undo());
            Assert.DoesNotContain(document.Spaces, s => s.Name == "SheetNew");

            Assert.True(document.Redo());
            Assert.Contains(document.Spaces, s => s.Name == "SheetNew");
            Assert.True(document.Redo());
            Assert.Equal("SheetNew", document.CurrentSpace.Name);
        }

        // Row 12: StepsToRedo compares GroupId against redone[redone.Count - 1] so a JoinsPrevious step opening a group is redone whole.
        [Fact]
        public void Redo_AfterJoinedStepOpensUndoGroup_RestoresEntireGroup()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "0,0", "10,0", Enter);

            document.BeginUndoGroup();
            Assert.True(
                document
                    .ApplySetting(
                        "ORTHO",
                        "ORTHOMODE",
                        () => document.Database.Orthomode ? "1" : "0",
                        () => document.Database.Orthomode = true,
                        (d, forward) => d.Database.Orthomode = forward,
                        joinsPrevious: true
                    )
                    .Succeeded
            );
            Run(session, "CIRCLE", "5,5", "2");
            document.EndUndoGroup();

            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Single(All<DxfCircle>(document.ModelSpace));

            Assert.True(document.Undo());
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Empty(All<DxfCircle>(document.ModelSpace));

            Assert.True(document.Redo());
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Single(All<DxfCircle>(document.ModelSpace));
            Assert.True(document.Database.Orthomode);
        }

        // Row 14: Closing a resumed REFEDIT prevents undoing back to _states[0] where OPENCAD2D_REFEDIT still lives.
        [Fact]
        public void CloseRefEdit_OnResumedSession_DoesNotAllowUndoBackIntoOpenRefEdit()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), box);
            database.ModelSpace.AppendEntity(insert);

            CadDocument first = CadDocument.From(database, "first.dxf");
            Assert.True(first.OpenRefEdit(new[] { insert.Handle }, null).Succeeded);

            // Reopen from the saved bytes while REFEDIT is active.
            CadDocument resumed = CadDocument.From(DxfDatabase.Parse(first.Database.ToText()), "resumed.dxf");
            Assert.NotNull(resumed.RefEdit);
            Assert.True(resumed.CloseRefEdit(save: false).Succeeded);
            Assert.Null(resumed.RefEdit);

            Assert.False(resumed.CanUndo);
            Assert.False(resumed.Undo());
            Assert.False(resumed.Database.NamedObjectsDictionary.Contains("OPENCAD2D_REFEDIT"));
        }

        // Row 15: Discarding a local REFEDIT succeeds even when the host INSERT was deleted with RefEditLocksObjects = false.
        [Fact]
        public void CloseRefEditDiscard_OnLocalBlockWhoseHostInsertWasDeleted_ClosesCleanly()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), box);
            database.ModelSpace.AppendEntity(insert);

            CadDocument document = CadDocument.From(database, "local.dxf");
            document.RefEditLocksObjects = false;
            Assert.True(document.OpenRefEdit(new[] { insert.Handle }, null).Succeeded);

            CadEditResult erased = document.ApplyEdit(
                "ERASE",
                new[] { new CadEditRecord(CadEditRecordKind.Erased, insert.Handle, "Erased", null, null) },
                s => s.Database.ModelSpace.OfType<DxfBlockReference>().Single(r => r.Handle == insert.Handle).Erase()
            );
            Assert.True(erased.Succeeded);

            CadEditResult closed = document.CloseRefEdit(save: false);
            Assert.True(closed.Succeeded);
            Assert.Null(document.RefEdit);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
        }

        // Row 52: Removing all reactors or closing the session unsubscribes from Document.Changed and Document.Saving.
        [Fact]
        public void Reactors_UnsubscribeFromDocument_WhenRemovedOrClosing()
        {
            CadDocument document = Blank();
            WeakReference<CadCommandSession> removedRef = CreateSessionWithRemovedReactor(document);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.False(removedRef.TryGetTarget(out _));

            WeakReference<CadCommandSession> closedRef = CreateSessionWithClosingReactor(document);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.False(closedRef.TryGetTarget(out _));
        }

        private static WeakReference<CadCommandSession> CreateSessionWithRemovedReactor(CadDocument document)
        {
            CadCommandSession session = Session(document);
            Run(
                session,
                "(defun cb (r p) nil)",
                "(vlr-object-reactor nil nil '((:vlr-modified . cb)))",
                "(vlr-remove-all)"
            );
            return new WeakReference<CadCommandSession>(session);
        }

        private static WeakReference<CadCommandSession> CreateSessionWithClosingReactor(CadDocument document)
        {
            CadCommandSession session = Session(document);
            Run(session, "(defun cb (r p) nil)", "(vlr-dwg-reactor nil '((:vlr-beginClose . cb)))");
            session.RaiseClosing();
            return new WeakReference<CadCommandSession>(session);
        }

        // Row 53: Macro consumes ;, tab and ^M immediately after a LISP expression and drops _macroCommand/_macroType when done.
        [Fact]
        public void Macro_AfterLispExpressionSemicolonOrControlM_DoesNotEmitExtraEnter_AndClearsClosure()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", "0,0", "10,0", Enter);
            Assert.Equal("LINE", session.LastCommandName);

            session.RunMacro("^C^C(setvar \"CLAYER\" \"0\");", "Test", session.Feed);
            Assert.False(session.IsRunning);

            session.RunMacro("^C^C(setvar \"CLAYER\" \"0\")^M", "Test", session.Feed);
            Assert.False(session.IsRunning);

            // Check closure delegate is released once the macro finishes.
            FieldInfo typeField = typeof(CadCommandSession).GetField(
                "_macroType",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(typeField);
            Assert.Null(typeField.GetValue(session));
        }

        // Row 55: LoadLisp while an evaluation is waiting does not fire an orphan vlr-lispWillStart or clobber _lispReactForms.
        [Fact]
        public void LoadLisp_WhileEvaluationWaits_DoesNotFireOrphanLispWillStartReactor()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "(setq starts 0 ends 0)",
                "(defun on-start (r p) (setq starts (1+ starts)))",
                "(defun on-end (r p) (setq ends (1+ ends)))",
                "(vlr-lisp-reactor nil '((:vlr-lispWillStart . on-start) (:vlr-lispEnded . on-end)))"
            );
            session.Lisp.Run("(setq starts 0 ends 0)");

            // Start an evaluation with 2 top-level forms that pauses on (getpoint).
            Run(session, "(getpoint \"Pick: \") (+ 1 2)");
            Assert.True(session.IsLispWaiting);

            // Attempt LoadLisp while waiting: must be refused without firing vlr-lispWillStart or clobbering _lispReactForms.
            Assert.False(session.LoadLisp("ignored.lsp"));

            // Finish the waiting evaluation: 2 top-level forms must produce exactly 2 starts and 2 ends.
            Run(session, "0,0");
            Assert.Equal(2, (int)session.Lisp.Run("starts").Value);
            Assert.Equal(2, (int)session.Lisp.Run("ends").Value);
        }

        // Row 59: Point filter "(need Y):" parses architectural lengths under LUNITS = 4.
        [Fact]
        public void PointFilterNeededCoordinate_ParsesArchitecturalLength_UnderLunits4()
        {
            CadDocument document = Blank();
            document.Database.Lunits = 4;
            CadCommandSession session = Start(document, "LINE", ".XZ", "0,0", "2'6\"", "10,10", Enter);

            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(0, 30, 0), line.StartPoint);
        }

        // Row 61: SecondPointPrompt preserves initget keyword abbreviations and AsksTurn.
        [Fact]
        public void SecondPointPrompt_PreservesInitgetAbbreviationsAndAsksTurn()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Run(session, "(progn (initget \"LTYPE,LT\") (setq d (getdist \"Dist: \")))", "0,0", "LT");
            Assert.Equal("LTYPE", session.Lisp.Run("d").Value);

            // Restarted second-point prompt on an angle prompt with AsksTurn keeps AsksTurn.
            var turnCommand = new CadCommand("TESTTURN", c =>
                new[] { CadPrompt.ForAngle("Specify turn angle").Turning().PositiveOnly() }
            );
            session.Registry.Add(turnCommand);
            Run(session, "TESTTURN", "0,0", "0,0");
            Assert.Equal(CadPromptKind.Angle, session.Prompt.Kind);
            Assert.True(session.Prompt.AsksTurn);
            Run(session, Esc);
        }

        // Row 65: LAYERP inside BeginGroup keeps its LayerUsed tied to the committed step and restores it on Undo or CancelGroup.
        [Fact]
        public void LayerPrevious_InsideBeginGroup_RestoresChangeOnUndoAndCancelGroup()
        {
            CadDocument document = Blank();
            Assert.True(
                CadLayerEditor.SetColor(document, "0", DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1)).Succeeded
            );

            document.BeginGroup("WRAP");
            var notes = new List<string>();
            Assert.True(document.RestorePreviousLayers(notes).Succeeded);
            document.EndGroup();
            Assert.Equal(7, document.Database.LayerTable["0"].Color.ColorIndex);

            // Undoing the group must put the layer back to red AND return the change to the LAYERP stack.
            Assert.True(document.Undo());
            Assert.Equal(1, document.Database.LayerTable["0"].Color.ColorIndex);

            // Calling LAYERP inside a cancelled group must also return the change to the LAYERP stack.
            document.BeginGroup("CANCELLED");
            Assert.True(document.RestorePreviousLayers(notes).Succeeded);
            document.CancelGroup();
            Assert.Equal(1, document.Database.LayerTable["0"].Color.ColorIndex);

            Assert.True(document.RestorePreviousLayers(notes).Succeeded);
            Assert.Equal(7, document.Database.LayerTable["0"].Color.ColorIndex);
        }

        // Row 65 (round 2): LAYERP inside a group whose subsequent edit fails restores the set and does not leak _layerUsed to the next step.
        [Fact]
        public void LayerPrevious_InsideFailingGroup_RestoresChangeAndDoesNotLeakToNextStep()
        {
            CadDocument document = Blank();
            Assert.True(
                CadLayerEditor.SetColor(document, "0", DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1)).Succeeded
            );

            document.BeginGroup("FAILING");
            var notes = new List<string>();
            Assert.True(document.RestorePreviousLayers(notes).Succeeded);
            Assert.Equal(7, document.Database.LayerTable["0"].Color.ColorIndex);

            CadEditResult failed = document.ApplyEdit(
                "BOOM",
                new[] { new CadEditRecord(CadEditRecordKind.Added, null, "Test", null, null) },
                _ => throw new InvalidOperationException("boom")
            );
            Assert.False(failed.Succeeded);
            document.EndGroup();
            Assert.Equal(1, document.Database.LayerTable["0"].Color.ColorIndex);

            // An unrelated edit committed next must not steal the rolled-back LayerUsed.
            CadCommandSession session = Start(document, "LINE", "0,0", "10,0", Enter);
            Assert.Single(All<DxfLine>(document.ModelSpace));

            // The layer-previous entry from before the failed group must still be available immediately (without undoing LINE).
            Assert.True(document.RestorePreviousLayers(notes).Succeeded);
            Assert.Equal(7, document.Database.LayerTable["0"].Color.ColorIndex);
            Assert.True(document.RestorePreviousLayers(notes).Refused);

            // Undoing LAYERP and the unrelated LINE must leave exactly one layer-previous entry, not a leaked second one.
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal(1, document.Database.LayerTable["0"].Color.ColorIndex);
            Assert.True(document.RestorePreviousLayers(notes).Succeeded);
            Assert.Equal(7, document.Database.LayerTable["0"].Color.ColorIndex);
            Assert.True(document.RestorePreviousLayers(notes).Refused);
        }

        // Row 66: LayerFilterPath re-reads from Database after Undo replaces the Database via Rebind.
        [Fact]
        public void LayerFilterPath_RefreshesFromDatabase_AfterUndo()
        {
            CadDocument document = Blank();
            Assert.True(CadLayerFilters.AddProperty(document, null, "Steel", "NAME==\"S*\"").Succeeded);

            int raised = 0;
            document.LayerFilterChanged += (s, e) => raised++;

            document.LayerFilterPath = new[] { "Steel" };
            Assert.Equal(1, raised);
            Assert.True(document.KeepLayerFilter().Succeeded);
            Assert.Equal(new[] { "Steel" }, document.LayerFilterPath);

            Assert.True(document.Undo());
            Assert.Empty(document.LayerFilterPath);
            Assert.Equal(2, raised);

            Assert.True(document.Redo());
            Assert.Equal(new[] { "Steel" }, document.LayerFilterPath);
            Assert.Equal(3, raised);
        }

        // Row 66 (round 2): Unrelated Undo keeps the user's chosen LayerFilterPath when the drawing's marked filter did not change.
        [Fact]
        public void LayerFilterPath_UnrelatedUndo_KeepsChosenFilter_AndClosingWritesIt()
        {
            CadDocument document = Blank();
            Assert.True(CadLayerFilters.AddProperty(document, null, "Steel", "NAME==\"S*\"").Succeeded);

            document.LayerFilterPath = new[] { "Steel" };
            int raised = 0;
            document.LayerFilterChanged += (s, e) => raised++;

            CadCommandSession session = Start(document, "LINE", "0,0", "10,0", Enter);
            Assert.Single(All<DxfLine>(document.ModelSpace));

            Assert.True(document.Undo());
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(new[] { "Steel" }, document.LayerFilterPath);
            Assert.Equal(0, raised);

            // Closing the Layer manager writes the kept choice ("Steel") into the drawing.
            Assert.True(document.KeepLayerFilter().Succeeded);
            Assert.Equal(
                new[] { "Steel" },
                CadLayerFilters.All(CadLayerFilters.Read(document.Database)).Single(f => f.IsCurrent).Path
            );
        }

        // Row 122: Queued GrMove events are skipped when the next grread prompt has ReadsMoves == false.
        [Fact]
        public void GrReadQueue_SkipsQueuedMove_WhenNextGrReadDisablesMoves()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "(setq a (grread T) b (grread nil))");
            Assert.True(session.Prompt.ReadsInput);
            Assert.True(session.Prompt.ReadsMoves);

            // Queue a second move and a key before delivering the first move by injecting into _grQueue.
            FieldInfo queueField = typeof(CadCommandSession).GetField(
                "_grQueue",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            object queue = queueField.GetValue(session);
            Type grEventType = typeof(CadCommandSession).GetNestedType("GrEvent", BindingFlags.NonPublic);
            ConstructorInfo ctor = grEventType.GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { typeof(int), typeof(int), typeof(GeoPoint2) },
                null
            );
            MethodInfo addMethod = queue.GetType().GetMethod("Add");
            addMethod.Invoke(queue, new[] { ctor.Invoke(new object[] { 5, 0, P(1, 1) }) });
            addMethod.Invoke(queue, new[] { ctor.Invoke(new object[] { 5, 0, P(2, 2) }) });
            Assert.True(session.FeedKey(65));

            Assert.False(session.IsLispWaiting);
            Assert.Equal("(5 (1.0 1.0 0.0))", session.Lisp.Run("(vl-princ-to-string a)").Value);
            Assert.Equal("(2 65)", session.Lisp.Run("(vl-princ-to-string b)").Value);
        }

        // Row 123 (part 1): Remove mode in selection preserves prompt keywords and EntityFilter.
        [Fact]
        public void SelectionRemoveMode_PreservesPromptKeywordsAndEntityFilter()
        {
            CadDocument document = Blank();
            Func<DxfEntity, bool> onlyLines = e => e is DxfLine;
            string receivedKeyword = null;
            var cmd = new CadCommand("TESTSEL", c => TestSelectBody(c, onlyLines, k => receivedKeyword = k));
            CadCommandSession session = Start(document);
            session.Registry.Add(cmd);

            Run(session, "TESTSEL", "R");
            Assert.Equal("Remove objects:", session.PromptText);
            Assert.Same(onlyLines, session.Prompt.EntityFilter);

            Run(session, "mOde");
            Assert.Equal("mOde", receivedKeyword);
        }

        private static IEnumerable<CadPrompt> TestSelectBody(
            CadCommandContext c,
            Func<DxfEntity, bool> filter,
            Action<string> onKeyword
        )
        {
            yield return CadPrompt.ForSelection("Select objects", new[] { "mOde" }).Filtering(filter);

            if (c.Input.Kind == CadInputKind.Keyword)
            {
                onKeyword(c.Input.Text);
            }
        }

        // Row 124: LispFormTexts skips semicolon comments inside parentheses so vlr-lispWillStart/vlr-lispEnded stay accurate.
        [Fact]
        public void LispFormTexts_IgnoresSemicolonCommentsInsideParentheses()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "(setq forms nil)",
                "(defun on-start (r p) (setq forms (cons (car p) forms)))",
                "(vlr-lisp-reactor nil '((:vlr-lispWillStart . on-start)))"
            );

            // Comment contains an unmatched ')' that must not split one form into two.
            Run(session, "(progn ; comment with )\n (+ 1 2))");
            Assert.Equal(1, (int)session.Lisp.Run("(length forms)").Value);

            // Comment contains an unmatched '(' that must not merge two top-level forms into one.
            Run(session, "(setq forms nil)", "(progn ; comment with (\n (+ 1 2)) (+ 3 4)");
            Assert.Equal(2, (int)session.Lisp.Run("(length forms)").Value);
        }

        // Row 126 (part 1): StartWindow refuses while a multiline AutoLISP expression waits for closing parens.
        [Fact]
        public void StartWindow_DoesNotStartImpliedWindow_WhileMultilineLispWaits()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "(+ 1");
            Assert.Equal("(_>", session.PromptText);

            Assert.False(session.StartWindow(P(0, 0)));
            Assert.False(session.IsImpliedWindow);
            Assert.Equal("(_>", session.PromptText);
        }

        // Row 133: GiveOwnNames does not assign a stripped layer name to copy.Layer when layer rename failed.
        [Fact]
        public void GiveOwnNames_DoesNotAssignLayerName_WhenLayerRenameFailed()
        {
            var file = new DxfDatabase("AC1027");
            // Layer "$0$ A" has no outer whitespace (valid in LayerTable), while its stripped name " A" fails rename with ArgumentException.
            var badLayer = new DxfLayerTableRecord { Name = "$0$ A" };
            file.LayerTable.Add(badLayer);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "$0$ A" };
            file.ModelSpace.AppendEntity(line);

            MethodInfo method = typeof(CadDocument).GetMethod(
                "GiveOwnNames",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(method);
            method.Invoke(
                null,
                new object[]
                {
                    file,
                    new DxfEntity[] { line },
                    new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["Layers"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                        ["Linetypes"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                    },
                }
            );

            Assert.True(file.LayerTable.Has(line.Layer));
            Assert.Equal("$0$ A", line.Layer);
        }
    }
}
