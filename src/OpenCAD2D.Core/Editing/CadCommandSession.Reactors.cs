using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>
    /// The reactors of Visual LISP of a document: the ones its routines made (<c>vlr-command-reactor</c> and the others) and the
    /// events the session raises for them, which the document's own events (a drawing saved, an object changed) join. A
    /// document with no reactor pays for nothing here: every raise looks at one null field first.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // The reactors added, in the order they were added; null until a routine makes the first, which also hooks the
        // document's events.
        private List<LispReactor> _addedReactors;
        private LispActiveX _reactorObjects;

        // How many vlr-lispEnded are still to come: the forms of the evaluation that started last.
        private int _lispReactForms;

        // The drawings object whose document events the reactors hear: set while a docmanager reactor is added.
        private CadDocuments _hookedDocuments;

        // Whether this command line has told its document that a reactor of AutoLISP hears objects.
        private bool _observingObjects;

        /// <summary>Gets the reactors added, in the order they were added.</summary>
        internal IReadOnlyList<LispReactor> AddedReactors =>
            _addedReactors ?? (IReadOnlyList<LispReactor>)Array.Empty<LispReactor>();

        /// <summary>Adds a reactor, which is answered from now on: the first one hooks the document's events.</summary>
        /// <param name="reactor">The reactor, not added yet.</param>
        internal void AddReactor(LispReactor reactor)
        {
            if (_addedReactors == null)
            {
                _addedReactors = new List<LispReactor>();
                Document.Changed += OnDocumentChangedForReactors;
                Document.Saving += OnDocumentSavingForReactors;
                Document.SaveComplete += OnDocumentSaveCompleteForReactors;
            }

            if (reactor.Kind == LispReactorKind.DocManager && _hookedDocuments == null)
            {
                _hookedDocuments = Documents;
                _hookedDocuments.Reaction += OnDocumentsReaction;
            }

            reactor.Added = true;
            _addedReactors.Add(reactor);
            SyncObjectObservation();
        }

        /// <summary>Takes a reactor out: it is not answered until it is added again.</summary>
        /// <param name="reactor">The reactor.</param>
        internal void RemoveReactor(LispReactor reactor)
        {
            reactor.Added = false;

            if (_addedReactors != null && _addedReactors.Remove(reactor) && _addedReactors.Count == 0)
            {
                UnhookReactors();
            }

            SyncObjectObservation();
        }

        /// <summary>Tells the document whether a reactor of this command line hears the objects its steps touch, so that it keeps what it needs to tell them.</summary>
        private void SyncObjectObservation()
        {
            bool hears =
                _addedReactors != null
                && _addedReactors.Exists(r => r.Kind == LispReactorKind.Acdb || r.Kind == LispReactorKind.Object);

            if (hears != _observingObjects)
            {
                _observingObjects = hears;
                Document.ObserveObjects(hears);
            }
        }

        /// <summary>Drops the document event hooks once no reactors remain or the session closes.</summary>
        private void UnhookReactors()
        {
            if (_addedReactors == null)
            {
                return;
            }

            foreach (LispReactor reactor in _addedReactors)
            {
                reactor.Added = false;
            }

            Document.Changed -= OnDocumentChangedForReactors;
            Document.Saving -= OnDocumentSavingForReactors;
            Document.SaveComplete -= OnDocumentSaveCompleteForReactors;
            _addedReactors = null;
            SyncObjectObservation();

            if (_hookedDocuments != null)
            {
                _hookedDocuments.Reaction -= OnDocumentsReaction;
                _hookedDocuments = null;
            }
        }

        /// <summary>Gets the objects reactors are told of as values of AutoLISP.</summary>
        private LispActiveX ReactorObjects =>
            _reactorObjects ?? (_reactorObjects = new LispActiveX(Lisp, this, LispDrawing.StateOf(Lisp)));

        /// <summary>The value of the object a step touched: the record of a table, the entity inside a block definition, or the entity of a space as <see cref="ReactorObject"/> has it.</summary>
        private LispVlaObject ReactorObjectOf(CadObjectItem item)
        {
            if (item.Table?.Record != null)
            {
                return ReactorObjects.WrapRecord(item.Table.Value.Record);
            }

            return item.Table?.Entity != null
                ? ReactorObjects.WrapEntity(item.Table.Value.Entity.Item)
                : ReactorObject(item.Handle);
        }

        /// <summary>The value of the entity of a handle: the entity, an erased one too (its use is the error), or a plain one where nothing is known of it.</summary>
        internal LispVlaObject ReactorObject(string handle)
        {
            DxfEntity entity = Document.FindEntity(handle) ?? Document.FindKept(handle);
            return entity != null
                ? ReactorObjects.WrapEntity(entity.Item)
                : ReactorObjects.Make(LispVlaKind.Entity, "IAcadEntity", handle);
        }

        /// <summary>
        /// Raises an event for the reactors that answer it: each reactor added that has a reaction of the name and is of a kind
        /// that hears it is called with itself and the parameters, a list. Where no evaluation goes on, the callbacks run at
        /// once as an evaluation of their own with no echo; during one they are queued for the worker (D1462).
        /// </summary>
        /// <param name="reaction">The event name: <c>vlr-commandWillStart</c>.</param>
        /// <param name="parameters">The parameters the callbacks get as a list.</param>
        private void RaiseReaction(string reaction, params object[] parameters)
        {
            if (_addedReactors == null || _addedReactors.Count == 0)
            {
                return;
            }

            List<LispReactionCall> calls = null;

            foreach (LispReactor reactor in _addedReactors.ToArray())
            {
                if (reactor.TryGetReaction(reaction, out LispSymbol name, out LispSymbol callback))
                {
                    (calls ?? (calls = new List<LispReactionCall>())).Add(
                        new LispReactionCall(
                            reactor,
                            name,
                            callback,
                            new object[] { reactor, LispInterpreter.ListOf(parameters) }
                        )
                    );
                }
            }

            Deliver(calls);
        }

        /// <summary>Hands callbacks to where they run: the queue of the evaluation going on, or at once.</summary>
        private void Deliver(List<LispReactionCall> calls)
        {
            // What a callback prints is its own output, not what a value set for a window is answered with.
            List<string> held = _captured;
            _captured = null;

            try
            {
                DeliverCalls(calls);
            }
            finally
            {
                _captured = held;
            }
        }

        private void DeliverCalls(List<LispReactionCall> calls)
        {
            if (calls == null || calls.Count == 0)
            {
                return;
            }

            if (_lisp.IsEvaluating)
            {
                _lisp.QueueReactions(calls);
                return;
            }

            // Changes the callbacks make where no command runs are one step named after the event; inside a command they join
            // its step.
            bool ownsStep = !_lispStep;
            string name = _lispStepName;

            if (ownsStep)
            {
                _lispStepName = calls[0].Reaction.Name.TrimStart(':');
            }

            LispResult result;

            try
            {
                result = _lisp.RunReactions(calls);
            }
            finally
            {
                if (ownsStep)
                {
                    CloseLispStep();
                    _lispStepName = name;
                }
            }

            if (!string.IsNullOrEmpty(result.Output))
            {
                foreach (string line in result.Output.Split('\n'))
                {
                    Write(line);
                }
            }

            if (Current == null && Prompt == null)
            {
                FlushDeferredLispNotices(CadTexts.Get("cmd.common.command"));
            }

            Changed();

            // What a callback run with no command sends is typed now, except where the thing announced has not happened yet:
            // the form, the change or the line comes first.
            string reaction = calls[0].Reaction.Name.TrimStart(':');

            if (
                !string.Equals(reaction, "vlr-lispWillStart", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(reaction, "vlr-sysVarWillChange", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(reaction, "vlr-unknownCommand", StringComparison.OrdinalIgnoreCase)
            )
            {
                TypeSentIfIdle();
            }
        }

        /// <summary>Whether the command is one of the user's: not the carrier of a routine's question, nor the implied window, nor a grip edit, nor the carrier of a value set for a window (AutoLISP's setvar fires no command reactors).</summary>
        private bool IsReportedCommand(CadCommand command) =>
            command != null
            && !ReferenceEquals(command, _lispCommand)
            && !ReferenceEquals(command, _windowCommand)
            && !ReferenceEquals(command, _gripCommand)
            && !ReferenceEquals(command, _setVariableCarrier);

        /// <summary>Raises <see cref="CommandWillStart"/> and <c>vlr-commandWillStart</c> for a command about to ask its first prompt.</summary>
        private void RaiseCommandStarts(CadCommand command)
        {
            if (!IsReportedCommand(command))
            {
                return;
            }

            bool grouped = _grouped;

            if (CommandWillStart != null)
            {
                RaiseEvent(CommandWillStart, new CadCommandEventArgs(command.Name));
            }

            if (_addedReactors != null)
            {
                RaiseReaction("vlr-commandWillStart", command.Name);
            }

            // What a reactor draws here is in the command's step, which the command words: U after it writes LINE, not ENTMAKE.
            if (!grouped && _grouped)
            {
                Document.RenameGroup(command.Name);
            }
        }

        /// <summary>
        /// Raises <see cref="CommandEnded"/>, <see cref="CommandCancelled"/> or <see cref="CommandFailed"/> and the matching
        /// <c>vlr-commandEnded</c>, <c>vlr-commandCancelled</c> or <c>vlr-commandFailed</c> for a command that has ended.
        /// </summary>
        private void RaiseCommandEnds(CadCommand command, CadCommandOutcome outcome)
        {
            if (!IsReportedCommand(command))
            {
                return;
            }

            EventHandler<CadCommandEventArgs> handlers =
                outcome == CadCommandOutcome.Completed ? CommandEnded
                : outcome == CadCommandOutcome.Cancelled ? CommandCancelled
                : CommandFailed;

            if (handlers != null)
            {
                RaiseEvent(handlers, new CadCommandEventArgs(command.Name));
            }

            if (_addedReactors != null)
            {
                RaiseReaction(
                    outcome == CadCommandOutcome.Completed ? "vlr-commandEnded"
                        : outcome == CadCommandOutcome.Cancelled ? "vlr-commandCancelled"
                        : "vlr-commandFailed",
                    command.Name
                );
            }
        }

        /// <summary>Raises <see cref="UnknownCommand"/> and <c>vlr-unknownCommand</c> for a name typed that is no command.</summary>
        private void RaiseUnknownCommand(string name)
        {
            if (UnknownCommand != null)
            {
                RaiseEvent(UnknownCommand, new CadCommandEventArgs(name));
            }

            if (_addedReactors != null)
            {
                RaiseReaction("vlr-unknownCommand", name);
            }
        }

        /// <summary>
        /// Raises <c>vlr-lispWillStart</c> for the expression about to be evaluated: once for each top-level form of the text, with
        /// the first line of the form as typed (AutoCAD 2021, probe m1: <c>("(+ 1 2)")</c>, and <c>("(progn")</c> for a form broken
        /// over two lines). Notes how many, so that the same number of <c>vlr-lispEnded</c> follow.
        /// </summary>
        /// <param name="source">The text of the evaluation: a line typed, a <c>(load ...)</c>, <c>(C:NAME)</c>.</param>
        private void RaiseLispStarts(string source)
        {
            // A line the last evaluation left open is closed by the one that starts.
            _openLine = -1;
            _shownPrompt = null;
            LeaveQuiescence();
            List<string> forms = LispFormTexts(source);
            _lispReactForms = forms.Count;

            foreach (string form in forms)
            {
                if (LispWillStart != null)
                {
                    RaiseEvent(LispWillStart, new CadLispWillStartEventArgs(form));
                }

                if (_addedReactors != null)
                {
                    RaiseReaction("vlr-lispWillStart", form);
                }
            }
        }

        /// <summary>
        /// Raises <see cref="LispEnded"/> and <c>vlr-lispEnded</c> for each form that started, with no parameters, after the evaluation ends, with an error or
        /// not; where the user's Esc ended a get function (<c>Function cancelled</c>) <see cref="LispCancelled"/> and <c>vlr-lispCancelled</c> come first. Does
        /// nothing for an evaluation that was not started by <see cref="RaiseLispStarts"/>.
        /// </summary>
        /// <param name="result">What the evaluation gave.</param>
        private void RaiseLispEnds(LispResult result)
        {
            int forms = _lispReactForms;
            _lispReactForms = 0;

            if (forms == 0)
            {
                return;
            }

            if (_lisp.TakeCancelledAtAsk())
            {
                RaiseEvent(LispCancelled);

                if (_addedReactors != null)
                {
                    RaiseReaction("vlr-lispCancelled");
                }
            }

            for (int i = 0; i < forms; i++)
            {
                RaiseEvent(LispEnded);

                if (_addedReactors != null)
                {
                    RaiseReaction("vlr-lispEnded");
                }
            }

            EnterQuiescence();
        }

        /// <summary>The first lines of the top-level forms of a text: a list in parentheses, a string or an atom, with the quote in front of it.</summary>
        private static List<string> LispFormTexts(string source)
        {
            var forms = new List<string>();
            int i = 0;

            while (i < source.Length)
            {
                while (i < source.Length && char.IsWhiteSpace(source[i]))
                {
                    i++;
                }

                if (i < source.Length && source[i] == ';')
                {
                    i = LispReader.SkipComment(source, i);
                    continue;
                }

                int start = i;
                int depth = 0;
                bool inString = false;

                while (i < source.Length)
                {
                    char c = source[i];

                    if (inString)
                    {
                        i += c == '\\' ? 2 : 1;
                        inString = c != '"';
                        continue;
                    }

                    if (c == ';')
                    {
                        if (depth <= 0)
                        {
                            break;
                        }

                        i = LispReader.SkipComment(source, i);
                        continue;
                    }

                    if (c == '"')
                    {
                        inString = true;
                    }
                    else if (c == '(')
                    {
                        depth++;
                    }
                    else if (c == ')')
                    {
                        depth--;
                    }
                    else if (depth <= 0 && char.IsWhiteSpace(c))
                    {
                        break;
                    }

                    i++;

                    if (depth == 0 && !inString && c == ')')
                    {
                        break;
                    }
                }

                string form = source.Substring(start, Math.Min(i, source.Length) - start);
                int lineEnd = form.IndexOfAny(new[] { '\r', '\n' });
                form = lineEnd < 0 ? form : form.Substring(0, lineEnd);

                if (form.Length > 0)
                {
                    forms.Add(form);
                }
            }

            if (forms.Count == 0)
            {
                forms.Add(source.Trim());
            }

            return forms;
        }

        /// <summary>
        /// Gets or sets whether the answer a variable's prompt has just taken gave it the value it has: SETVAR LTSCALE 1 where
        /// LTSCALE is 1 changes nothing, and AutoCAD 2021 raises its events all the same.
        /// </summary>
        internal bool IsVariableGiven { get; set; }

        /// <summary>Raises <see cref="SystemVariableChanging"/> and <c>vlr-sysVarWillChange</c> for a variable about to be set.</summary>
        /// <param name="name">The variable's name.</param>
        /// <param name="was">The value it had, where it is written already; else null.</param>
        internal void RaiseSysVarChanging(string name, object was = null)
        {
            CadCodeHost.VariableTold?.Invoke(this, name, true, was);

            if (SystemVariableChanging != null)
            {
                RaiseEvent(SystemVariableChanging, new CadSystemVariableEventArgs(name));
            }

            if (_addedReactors != null)
            {
                RaiseReaction("vlr-sysVarWillChange", name);
            }
        }

        /// <summary>
        /// Raised when a program sets a variable through <see cref="CadEditor.SetVariable"/>, as Remote, MCP and plugins do,
        /// where no command ends after it: the window keeps its own variables then, as at a command's end.
        /// </summary>
        internal event EventHandler VariableSetByProgram;

        /// <summary>Gets or sets whether a program is setting a variable through <see cref="CadEditor.SetVariable"/> now.</summary>
        internal bool IsSettingByProgram { get; set; }

        /// <summary>Raises <see cref="VariableSetByProgram"/>.</summary>
        internal void RaiseVariableSetByProgram() => VariableSetByProgram?.Invoke(this, EventArgs.Empty);

        /// <summary>Raises <see cref="SystemVariableChanged"/> and <c>vlr-sysVarChanged</c> for a variable that was set.</summary>
        /// <param name="name">The variable's name.</param>
        internal void RaiseSysVarChanged(string name)
        {
            if (_watching > 0)
            {
                _toldNames.Add(name);
            }

            CadCodeHost.VariableTold?.Invoke(this, name, false, null);

            if (SystemVariableChanged != null)
            {
                RaiseEvent(SystemVariableChanged, name);
            }

            if (_addedReactors != null)
            {
                RaiseReaction("vlr-sysVarChanged", name, _lisp.Bool(true));
            }

            // What vlr-sysVarWillChange sent is typed now that the variable has its value.
            TypeSentIfIdle();
        }

        // The variable AutoLISP's setvar (or the editor) is setting, and whether its setter has raised the Changing events
        // already; null and false where none is set.
        private CadSystemVariable _settingVariable;
        private bool _changingRaised;

        /// <summary>
        /// Raises <see cref="SystemVariableChanging"/> and <c>vlr-sysVarWillChange</c> from the setter of the variable being set
        /// by <see cref="CadSystemVariable.SetFromLisp"/>, once it has checked the value and before it writes it, so that a
        /// handler reads the value the variable has; does nothing where no variable is being set (a value seeded from the
        /// settings, SETVAR's own prompts) or where the setter raised it already.
        /// </summary>
        /// <param name="variable">The variable whose setter calls.</param>
        internal void RaiseChangingFromSetter(CadSystemVariable variable)
        {
            if (!ReferenceEquals(_settingVariable, variable) || _changingRaised)
            {
                return;
            }

            _changingRaised = true;
            RaiseSysVarChanging(variable.Name);
        }

        /// <summary>
        /// Sets a variable as <see cref="CadSystemVariable.SetFromLisp"/> does: the variable's setter says where it is about to write
        /// (<see cref="RaiseChangingFromSetter"/>), and this raises <see cref="SystemVariableChanging"/> first where it did not
        /// (a variable whose own take checks and writes in one step), and <see cref="SystemVariableChanged"/> once the value is taken.
        /// A value refused raises neither.
        /// </summary>
        /// <param name="variable">The variable.</param>
        /// <param name="set">The setter, which gives whether the value was taken.</param>
        internal bool SetVariableRaising(CadSystemVariable variable, Func<bool> set)
        {
            CadSystemVariable outerVariable = _settingVariable;
            bool outerRaised = _changingRaised;
            _settingVariable = variable;
            _changingRaised = false;
            bool taken;
            bool raised;
            // A setter that checks and writes in one step says nothing before it: the old value is read here for who asks it.
            object was = CadCodeHost.VariableTold == null ? null : variable.ValueForLisp(this);

            try
            {
                taken = set();
                raised = _changingRaised;
            }
            finally
            {
                _settingVariable = outerVariable;
                _changingRaised = outerRaised;
            }

            if (taken)
            {
                if (!raised)
                {
                    RaiseSysVarChanging(variable.Name, was);
                }

                RaiseSysVarChanged(variable.Name);
            }

            return taken;
        }

        /// <summary>
        /// Raises <c>vlr-undoSubcommandNumber</c> where U or UNDO with a number is about to take steps back, before it does: the parameters
        /// are 0 and the number of steps asked (AutoCAD 2021, probe ev5: <c>(0 1)</c> for U and for UNDO 1, once and before the steps are
        /// undone). REDO raises none. AutoCAD .NET has no event for the undo reactor; it is for AutoLISP only.
        /// </summary>
        /// <param name="count">The number of steps asked.</param>
        internal void RaiseUndoNumber(int count)
        {
            if (_addedReactors != null)
            {
                RaiseReaction("vlr-undoSubcommandNumber", 0, count);
            }
        }

        /// <summary>Raises <c>vlr-undoSubcommandBegin</c>, <c>...End</c>, <c>...Mark</c> or <c>...Back</c> as UNDO is given the option, with the one parameter 0 (probe ev5); Back raises it before it asks whether to undo everything.</summary>
        /// <param name="option">The option: <c>Begin</c>, <c>End</c>, <c>Mark</c> or <c>Back</c>.</param>
        internal void RaiseUndoOption(string option)
        {
            if (_addedReactors != null)
            {
                RaiseReaction("vlr-undoSubcommand" + option, 0);
            }
        }

        /// <summary>Raises <c>vlr-undoSubcommandAuto</c> once UNDO Auto is answered, with 4 and whether it is on (probe ev5: <c>(4 T)</c> for On, <c>(4 nil)</c> for Off).</summary>
        /// <param name="on">Whether Auto is now on.</param>
        internal void RaiseUndoAuto(bool on)
        {
            if (_addedReactors != null)
            {
                RaiseReaction("vlr-undoSubcommandAuto", 4, _lisp.Bool(on));
            }
        }

        /// <summary>Raises <c>vlr-undoSubcommandControl</c> once UNDO Control is answered with All, None or One, with 4 and the setting: 0 for None, 1 for One, 2 for All (probe ev5).</summary>
        /// <param name="control">The setting.</param>
        internal void RaiseUndoControl(CadUndoControl control)
        {
            if (_addedReactors != null)
            {
                RaiseReaction(
                    "vlr-undoSubcommandControl",
                    4,
                    control == CadUndoControl.None ? 0
                        : control == CadUndoControl.One ? 1
                        : 2
                );
            }
        }

        /// <summary>Raises <c>vlr-beginClose</c>, as the window does just before it lets the document go.</summary>
        internal void RaiseClosing()
        {
            // What was sent and not typed yet, by vlr-beginClose as well, goes with the drawing.
            _closing = true;

            try
            {
                if (_addedReactors != null)
                {
                    RaiseReaction("vlr-beginClose");
                    UnhookReactors();
                }
            }
            finally
            {
                DropSentCommands();
                _closing = false;
            }
        }

        /// <summary>Raises the reaction of the document manager reactors (<c>vlr-documentCreated</c>) the window's drawings raised, with one parameter, the drawing object of the routine's own namespace (AutoLISP runs a routine in the drawing it was made in, so the object is that drawing's, whichever drawing the event is about).</summary>
        private void OnDocumentsReaction(string reaction, CadDocument document) =>
            RaiseReaction(reaction, ReactorObjects.DocumentObject);

        private void OnDocumentSavingForReactors(object sender, string path) => RaiseReaction("vlr-beginSave", path);

        // Told once by each save that writes a file, a copy (SAVE to another name) too, with the path written.
        private void OnDocumentSaveCompleteForReactors(object sender, CadSaveEventArgs e) =>
            RaiseReaction("vlr-saveComplete", e.FileName);

        private void OnDocumentChangedForReactors(object sender, CadDocumentChangedEventArgs e)
        {
            if (
                e.ObjectItems == null
                || !_addedReactors.Exists(r => r.Kind == LispReactorKind.Acdb || r.Kind == LispReactorKind.Object)
            )
            {
                return;
            }

            // What happened to each entity is told by the function the events of C# use, so that the two never disagree.
            var calls = new List<LispReactionCall>();

            foreach (CadObjectItem happened in e.ObjectItems)
            {
                CollectObjectCalls(calls, happened);
            }

            Deliver(calls);
        }

        /// <summary>Collects the callbacks of the reactors that answer what happened to an object.</summary>
        private void CollectObjectCalls(List<LispReactionCall> calls, CadObjectItem item)
        {
            CadObjectChange change = item.Change;
            string handle = item.Handle;
            string what = change.ToString().ToLowerInvariant();
            string acdb = change == CadObjectChange.Unerased ? "vlr-objectUnErased" : "vlr-object" + change;
            LispVlaObject notifier = null;

            foreach (LispReactor reactor in _addedReactors.ToArray())
            {
                if (
                    reactor.Kind == LispReactorKind.Acdb
                    && reactor.TryGetReaction(acdb, out LispSymbol name, out LispSymbol callback)
                )
                {
                    notifier = notifier ?? ReactorObjectOf(item);
                    calls.Add(
                        new LispReactionCall(
                            reactor,
                            name,
                            callback,
                            new object[] { reactor, LispInterpreter.ListOf(new object[] { notifier }) }
                        )
                    );
                }
                else if (
                    reactor.Kind == LispReactorKind.Object
                    && change != CadObjectChange.Appended
                    && reactor.Owns(handle)
                    && reactor.TryGetReaction("vlr-" + what, out name, out callback)
                )
                {
                    notifier = notifier ?? ReactorObjectOf(item);
                    calls.Add(new LispReactionCall(reactor, name, callback, new object[] { notifier, reactor, null }));
                }
            }
        }
    }
}
