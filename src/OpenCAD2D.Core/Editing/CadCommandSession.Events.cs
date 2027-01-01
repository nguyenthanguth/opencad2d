using System;
using System.Runtime.CompilerServices;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// The events a plugin, a Python script or a program using the library can hear of a document's command line, as
    /// AutoCAD 2021's <c>Document</c> and <c>Application</c> raise them: a command starts, ends, is cancelled or fails; a line
    /// of AutoLISP is evaluated; a system variable changes. They fire at the points where the reactors of Visual LISP fire
    /// (<c>vlr-commandWillStart</c> and the others), whether or not a reactor exists, and a handler of C# runs first, then the
    /// callbacks of the reactors.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // How deep handlers may call handlers: a handler that sets a variable its own event is raised for stops here. Each level
        // takes about 720 bytes of stack and the handler's own frames, so a thread of a window (1.5 MB, with the frames of the
        // window below) could not go a thousand deep; RunHandlers stops where the stack is short as well.
        private const int MaxEventDepth = 100;

        // How many handlers are running one inside another; 0 where none runs.
        private int _eventDepth;
        private bool _cascadeReported;

        /// <summary>Raised when a command is about to ask its first prompt, with its name; not for a question of a routine, the implied window or a grip edit.</summary>
        public event EventHandler<CadCommandEventArgs> CommandWillStart;

        /// <summary>Raised when a command has run to its end, with its name; not when Esc or an error ended it.</summary>
        public event EventHandler<CadCommandEventArgs> CommandEnded;

        /// <summary>Raised when Esc ended a command, in place of <see cref="CommandEnded"/>, with its name.</summary>
        public event EventHandler<CadCommandEventArgs> CommandCancelled;

        /// <summary>Raised when an error ended a command, in place of <see cref="CommandEnded"/>, with its name.</summary>
        public event EventHandler<CadCommandEventArgs> CommandFailed;

        /// <summary>Raised when a name is typed that is no command, with the name in capitals: <c>FOOBAR</c>.</summary>
        public event EventHandler<CadCommandEventArgs> UnknownCommand;

        /// <summary>Raised before each top-level form of AutoLISP is evaluated, with its first line as typed.</summary>
        public event EventHandler<CadLispWillStartEventArgs> LispWillStart;

        /// <summary>Raised after each top-level form of AutoLISP is evaluated, whether it ended or failed.</summary>
        public event EventHandler LispEnded;

        /// <summary>Raised where Esc ended a question of a routine of AutoLISP (<c>getstring</c>, <c>entsel</c>), before <see cref="LispEnded"/>.</summary>
        public event EventHandler LispCancelled;

        /// <summary>
        /// Raised before a system variable is changed, with its name. Where AutoLISP's <c>setvar</c> or
        /// <see cref="CadEditor.SetVariable"/> sets it, and the variable's own setter checks the value first, a handler that reads
        /// the variable gets the value it has now; a value the variable refuses raises neither this nor
        /// <see cref="SystemVariableChanged"/>, and the same value raises both. Where SETVAR, the variable's name typed, or a
        /// command named after it asks the value, both events are raised once it is written and only when it changed, so a handler
        /// then reads the new value. A variable a command changes by itself (<c>-LAYER</c> Set or Make for CLAYER, <c>-COLOR</c> for CECOLOR,
        /// <c>FILLET</c> Radius for FILLETRAD, <c>-LAYOUT</c> Set for TILEMODE and the others in the list the session watches) raises both
        /// when the command's step has written it, between <see cref="CommandWillStart"/> and <see cref="CommandEnded"/>, only when the
        /// value is not what it was, in the order of the variables' names; LASTPOINT, OFFSETDIST, AREA, TRIMMODE and CHAMMODE, which AutoCAD
        /// does not tell, raise none. A step that switches the space shown tells none of the variables each space has a value of its
        /// own for, such as LIMMIN and ELEVATION.
        /// </summary>
        public event EventHandler<CadSystemVariableEventArgs> SystemVariableChanging;

        /// <summary>Calls a handler of C# for each event listed, as <see cref="RunHandlers"/> does, for an event of arguments.</summary>
        private void RaiseEvent<T>(EventHandler<T> handlers, T args) =>
            RunHandlers(handlers, handler => ((EventHandler<T>)handler)(this, args));

        /// <summary>Calls a handler of C# for each event listed, as <see cref="RunHandlers"/> does, for an event with none.</summary>
        private void RaiseEvent(EventHandler handlers) =>
            RunHandlers(handlers, handler => ((EventHandler)handler)(this, EventArgs.Empty));

        /// <summary>
        /// Calls each handler of an event on this thread, in the order they were added, over a copy of the list, so that a handler
        /// may take itself or another out. A handler that throws is written to the command line as
        /// <c>; error in event handler: message</c> and the next one is called; handlers may be nested up to
        /// <see cref="MaxEventDepth"/> deep, or less where the thread's stack runs short, where one line says the cascade was
        /// stopped.
        /// </summary>
        private void RunHandlers(Delegate handlers, Action<Delegate> call)
        {
            if (handlers == null)
            {
                return;
            }

            if (_eventDepth >= MaxEventDepth || !HasStackForHandlers())
            {
                if (!_cascadeReported)
                {
                    _cascadeReported = true;
                    GeometryHelperLog.Warn(
                        "CadCommandSession: event cascade stopped at a depth of " + _eventDepth + "."
                    );
                    WriteEventLine(CadTexts.Get("cmd.events.error-event-cascade-stopped"));
                }

                return;
            }

            _eventDepth++;

            try
            {
                foreach (Delegate handler in handlers.GetInvocationList())
                {
                    try
                    {
                        call(handler);
                    }
                    catch (Exception exception)
                    {
                        GeometryHelperLog.Warn("CadCommandSession: a handler of an event threw.", exception);
                        WriteEventLine(CadTexts.Line("cmd.events.error-in-event-handler", exception.Message));
                    }
                }
            }
            finally
            {
                if (--_eventDepth == 0)
                {
                    _cascadeReported = false;
                }
            }
        }

        /// <summary>Gets whether the thread has the stack a handler and the frames of its raise need.</summary>
        private static bool HasStackForHandlers()
        {
            try
            {
                RuntimeHelpers.EnsureSufficientExecutionStack();
                return true;
            }
            catch (InsufficientExecutionStackException)
            {
                return false;
            }
        }

        /// <summary>Writes a line to the history as a line of its own: what a value set for a window captures as its answer is not it (a line about an event handler, a tool's refusal).</summary>
        private void WriteEventLine(string line)
        {
            System.Collections.Generic.List<string> held = _captured;
            _captured = null;

            try
            {
                Write(line);
            }
            finally
            {
                _captured = held;
            }
        }

        /// <summary>Throws where a handler of an event calls a member that starts or feeds a command, as AutoCAD allows none from a command event.</summary>
        /// <param name="member">The member called.</param>
        /// <exception cref="InvalidOperationException">Thrown when a handler of an event of this session, or a handler of a save event or an object event of its document, is running.</exception>
        private void ThrowIfInEventHandler(string member)
        {
            if (_eventDepth > 0 || Document.IsInSaveHandler || Document.IsInObjectHandler)
            {
                throw new InvalidOperationException(
                    member + " cannot be called from an event handler: keep the work for after the event." // not translated: for programmers
                );
            }
        }
    }
}
