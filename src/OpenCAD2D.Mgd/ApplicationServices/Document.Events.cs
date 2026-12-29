using System;

namespace OpenCAD2D.ApplicationServices
{
    public sealed partial class Document
    {
        private readonly EventList _commandWillStart = new EventList();
        private readonly EventList _commandEnded = new EventList();
        private readonly EventList _commandCancelled = new EventList();
        private readonly EventList _commandFailed = new EventList();
        private readonly EventList _unknownCommand = new EventList();
        private readonly EventList _lispWillStart = new EventList();
        private readonly EventList _lispEnded = new EventList();
        private readonly EventList _lispCancelled = new EventList();
        private readonly EventList _impliedSelectionChanged = new EventList();
        private readonly EventList _beginDocumentClose = new EventList();
        private readonly EventList _closeWillStart = new EventList();
        private readonly EventList _closeAborted = new EventList();

        private bool _hooked;

        // While CommandWillStart runs no command is in progress yet, as in AutoCAD 2021.
        private int _starting;

        // How many events of the command line are being told: a command started from one would take the place of the command
        // that is starting.
        private int _telling;

        internal bool IsTelling => _telling > 0;

        private void Tell(EventList list, Action<Delegate> call)
        {
            _telling++;

            try
            {
                list.Invoke(call);
            }
            finally
            {
                _telling--;
            }
        }

        // The command line's own events are heard from the first handler a tool adds: a drawing nobody listens to costs nothing.
        private void Hook()
        {
            if (_hooked)
            {
                return;
            }

            _hooked = true;
            Session.CommandWillStart += (s, e) =>
            {
                _starting++;

                try
                {
                    Command(_commandWillStart, e.GlobalCommandName);
                }
                finally
                {
                    _starting--;
                }
            };
            Session.CommandEnded += (s, e) => Command(_commandEnded, e.GlobalCommandName);
            Session.CommandCancelled += (s, e) => Command(_commandCancelled, e.GlobalCommandName);
            Session.CommandFailed += (s, e) => Command(_commandFailed, e.GlobalCommandName);
            Session.UnknownCommand += (s, e) =>
                Tell(_unknownCommand, h =>
                    ((UnknownCommandEventHandler)h)(this, new UnknownCommandEventArgs(e.GlobalCommandName))
                );
            Session.LispWillStart += (s, e) =>
                Tell(_lispWillStart, h =>
                    ((LispWillStartEventHandler)h)(this, new LispWillStartEventArgs(e.FirstLine))
                );
            Session.LispEnded += (s, e) => Tell(_lispEnded, h => ((EventHandler)h)(this, EventArgs.Empty));
            Session.LispCancelled += (s, e) => Tell(_lispCancelled, h => ((EventHandler)h)(this, EventArgs.Empty));
            // The objects a command chooses for itself are no selection of the user's.
            Session.Document.Selection.Changed += (s, e) =>
            {
                if (!Session.IsRunning)
                {
                    _impliedSelectionChanged.Invoke(h => ((EventHandler)h)(this, EventArgs.Empty));
                }
            };
        }

        private void Command(EventList list, string name)
        {
            if (list.IsEmpty)
            {
                return;
            }

            // A variable typed by its name is SETVAR to AutoCAD.
            if (Session.Registry.Find(name) == null && Session.Registry.FindVariable(name) != null)
            {
                name = "SETVAR";
            }

            Tell(list, h => ((CommandEventHandler)h)(this, new CommandEventArgs(name)));
        }

        private void Add(EventList list, Delegate handler)
        {
            list.Add(handler);
            Hook();
        }

        /// <summary>Raised as a command starts, before its first question.</summary>
        public event CommandEventHandler CommandWillStart
        {
            add => Add(_commandWillStart, value);
            remove => _commandWillStart.Remove(value);
        }

        /// <summary>Raised as a command has run to its end.</summary>
        public event CommandEventHandler CommandEnded
        {
            add => Add(_commandEnded, value);
            remove => _commandEnded.Remove(value);
        }

        /// <summary>Raised as Esc ends a command.</summary>
        public event CommandEventHandler CommandCancelled
        {
            add => Add(_commandCancelled, value);
            remove => _commandCancelled.Remove(value);
        }

        /// <summary>Raised as an error ends a command.</summary>
        public event CommandEventHandler CommandFailed
        {
            add => Add(_commandFailed, value);
            remove => _commandFailed.Remove(value);
        }

        /// <summary>Raised as a name is typed that is no command.</summary>
        public event UnknownCommandEventHandler UnknownCommand
        {
            add => Add(_unknownCommand, value);
            remove => _unknownCommand.Remove(value);
        }

        /// <summary>Raised before each expression of AutoLISP is evaluated.</summary>
        public event LispWillStartEventHandler LispWillStart
        {
            add => Add(_lispWillStart, value);
            remove => _lispWillStart.Remove(value);
        }

        /// <summary>Raised after each expression of AutoLISP, whether it ended or failed.</summary>
        public event EventHandler LispEnded
        {
            add => Add(_lispEnded, value);
            remove => _lispEnded.Remove(value);
        }

        /// <summary>Raised where Esc ended a question of a routine of AutoLISP.</summary>
        public event EventHandler LispCancelled
        {
            add => Add(_lispCancelled, value);
            remove => _lispCancelled.Remove(value);
        }

        /// <summary>Raised as the objects selected change.</summary>
        public event EventHandler ImpliedSelectionChanged
        {
            add => Add(_impliedSelectionChanged, value);
            remove => _impliedSelectionChanged.Remove(value);
        }

        /// <summary>Raised as the user closes the drawing or the app, before anything is asked; a handler may refuse.</summary>
        public event DocumentBeginCloseEventHandler BeginDocumentClose
        {
            add => _beginDocumentClose.Add(value);
            remove => _beginDocumentClose.Remove(value);
        }

        /// <summary>Raised as the close of the drawing begins.</summary>
        public event EventHandler CloseWillStart
        {
            add => _closeWillStart.Add(value);
            remove => _closeWillStart.Remove(value);
        }

        /// <summary>Raised where a handler refused the close.</summary>
        public event EventHandler CloseAborted
        {
            add => _closeAborted.Add(value);
            remove => _closeAborted.Remove(value);
        }

        // Asked by the window before the user closes the drawing; false keeps it open.
        internal bool MayClose()
        {
            var args = new DocumentBeginCloseEventArgs();
            _beginDocumentClose.Invoke(h => ((DocumentBeginCloseEventHandler)h)(this, args));

            if (args.IsVetoed)
            {
                _closeAborted.Invoke(h => ((EventHandler)h)(this, EventArgs.Empty));
                return false;
            }

            _closeWillStart.Invoke(h => ((EventHandler)h)(this, EventArgs.Empty));
            return true;
        }
    }
}
