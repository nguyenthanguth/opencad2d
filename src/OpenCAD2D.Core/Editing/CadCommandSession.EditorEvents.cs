using System;

namespace OpenCAD2D
{
    /// <summary>
    /// The events of the command line's input, as AutoCAD 2021's <c>Editor</c> raises them: a prompt is about to be asked
    /// (<c>PromptingFor...</c>) and has been answered (<c>PromptedFor...</c>), and the command line waits for a command or stops
    /// waiting (<c>EnteringQuiescentState</c>, <c>LeavingQuiescentState</c>). They are raised whether the session is fed by a
    /// window, a script, a routine of AutoLISP or a program, with the handlers of C# the only listeners; one nobody listens to costs a
    /// null check.
    /// </summary>
    /// <remarks>
    /// <para>
    /// There is one pair for each kind of prompt the session asks (<see cref="CadPromptKind"/>): point, distance, angle, selection,
    /// entity, keyword, string and integer, with the names of AutoCAD's events of the same kinds, and a ninth for the real number a routine
    /// asks with <c>getreal</c> (<c>getint</c> gives the integer pair, as AutoCAD's does). AutoCAD has more
    /// (<c>PromptingForCorner</c>, <c>PromptingForNestedEntity</c>): a corner and a nested pick are asked here as a point and an entity.
    /// <c>grread</c> and the wait of a tool at work ask no one and raise none. <c>PointMonitor</c>, <c>SelectionAdded</c>, <c>SelectionRemoved</c> and the rest of the Editor's events
    /// belong to the window and are not raised.
    /// </para>
    /// <para>
    /// <c>PromptingFor...</c> is raised once the command has asked, as its prompt is set, with the prompt;
    /// <c>PromptedFor...</c> once the answer is given (a point picked or typed, a keyword, a number, text, objects, or Enter), before the
    /// command reads it, with the prompt and the answer. Esc raises no <c>PromptedFor...</c>: the command is cancelled
    /// (<see cref="CommandCancelled"/>). The first prompt of a command is announced after <see cref="CommandWillStart"/>.
    /// </para>
    /// <para>
    /// The quiescent state is the command line waiting at <c>Command:</c>: <see cref="LeavingQuiescentState"/> is raised when a command
    /// or a line of AutoLISP starts, before <see cref="CommandWillStart"/> or <see cref="LispWillStart"/>, and
    /// <see cref="EnteringQuiescentState"/> when the command or the evaluation has ended and nothing else runs, after
    /// <see cref="CommandEnded"/> and the other end events. A command a routine runs inside its own evaluation leaves and enters it
    /// once, around the whole evaluation.
    /// </para>
    /// <para>
    /// A handler runs on this thread in the order they were added, and, as for the command events, may not start or feed a command, run
    /// AutoLISP or edit the document: it throws <see cref="InvalidOperationException"/>, written to the command line as
    /// <c>; error in event handler: message</c>, and the next is called.
    /// </para>
    /// </remarks>
    public sealed partial class CadCommandSession
    {
        // Whether the command line waits for a command: true until one starts, true again once nothing runs.
        private bool _quiescent = true;

        /// <summary>Raised when a command is about to ask for a point (<see cref="CadPromptKind.Point"/>), as AutoCAD 2021's <c>Editor.PromptingForPoint</c>.</summary>
        public event EventHandler<CadPromptingEventArgs> PromptingForPoint;

        /// <summary>Raised when a command is about to ask for a distance (<see cref="CadPromptKind.Distance"/>), as AutoCAD 2021's <c>Editor.PromptingForDistance</c>.</summary>
        public event EventHandler<CadPromptingEventArgs> PromptingForDistance;

        /// <summary>Raised when a command is about to ask for an angle (<see cref="CadPromptKind.Angle"/>), as AutoCAD 2021's <c>Editor.PromptingForAngle</c>.</summary>
        public event EventHandler<CadPromptingEventArgs> PromptingForAngle;

        /// <summary>Raised when a command is about to ask for objects (<see cref="CadPromptKind.Selection"/>), as AutoCAD 2021's <c>Editor.PromptingForSelection</c>.</summary>
        public event EventHandler<CadPromptingEventArgs> PromptingForSelection;

        /// <summary>Raised when a command is about to ask for one object (<see cref="CadPromptKind.Entity"/>), as AutoCAD 2021's <c>Editor.PromptingForEntity</c>.</summary>
        public event EventHandler<CadPromptingEventArgs> PromptingForEntity;

        /// <summary>Raised when a command is about to ask for one of its keywords (<see cref="CadPromptKind.Keyword"/>), as AutoCAD 2021's <c>Editor.PromptingForKeyword</c>.</summary>
        public event EventHandler<CadPromptingEventArgs> PromptingForKeyword;

        /// <summary>Raised when a command is about to ask for text (<see cref="CadPromptKind.String"/>), as AutoCAD 2021's <c>Editor.PromptingForString</c>.</summary>
        public event EventHandler<CadPromptingEventArgs> PromptingForString;

        /// <summary>Raised when a command is about to ask for a whole number (<see cref="CadPromptKind.Integer"/>), as AutoCAD 2021's <c>Editor.PromptingForInteger</c>.</summary>
        public event EventHandler<CadPromptingEventArgs> PromptingForInteger;

        /// <summary>Raised when a routine of AutoLISP is about to ask for a real number with <c>getreal</c>, as AutoCAD 2021's <c>Editor.PromptingForDouble</c>.</summary>
        public event EventHandler<CadPromptingEventArgs> PromptingForDouble;

        /// <summary>Raised when a <c>getreal</c> has been answered, as AutoCAD 2021's <c>Editor.PromptedForDouble</c>.</summary>
        public event EventHandler<CadPromptedEventArgs> PromptedForDouble;

        /// <summary>Raised when a point prompt has been answered, before the command reads the answer, as AutoCAD 2021's <c>Editor.PromptedForPoint</c>.</summary>
        public event EventHandler<CadPromptedEventArgs> PromptedForPoint;

        /// <summary>Raised when a distance prompt has been answered, as AutoCAD 2021's <c>Editor.PromptedForDistance</c>.</summary>
        public event EventHandler<CadPromptedEventArgs> PromptedForDistance;

        /// <summary>Raised when an angle prompt has been answered, as AutoCAD 2021's <c>Editor.PromptedForAngle</c>.</summary>
        public event EventHandler<CadPromptedEventArgs> PromptedForAngle;

        /// <summary>Raised when a selection prompt has been answered, as AutoCAD 2021's <c>Editor.PromptedForSelection</c>.</summary>
        public event EventHandler<CadPromptedEventArgs> PromptedForSelection;

        /// <summary>Raised when an entity prompt has been answered, as AutoCAD 2021's <c>Editor.PromptedForEntity</c>.</summary>
        public event EventHandler<CadPromptedEventArgs> PromptedForEntity;

        /// <summary>Raised when a keyword prompt has been answered, as AutoCAD 2021's <c>Editor.PromptedForKeyword</c>.</summary>
        public event EventHandler<CadPromptedEventArgs> PromptedForKeyword;

        /// <summary>Raised when a text prompt has been answered, as AutoCAD 2021's <c>Editor.PromptedForString</c>.</summary>
        public event EventHandler<CadPromptedEventArgs> PromptedForString;

        /// <summary>Raised when a whole number prompt has been answered, as AutoCAD 2021's <c>Editor.PromptedForInteger</c>.</summary>
        public event EventHandler<CadPromptedEventArgs> PromptedForInteger;

        /// <summary>Raised when the command line is back at <c>Command:</c>, nothing running, as AutoCAD 2021's <c>Editor.EnteringQuiescentState</c>.</summary>
        public event EventHandler EnteringQuiescentState;

        /// <summary>Raised when a command or a line of AutoLISP starts at <c>Command:</c>, as AutoCAD 2021's <c>Editor.LeavingQuiescentState</c>.</summary>
        public event EventHandler LeavingQuiescentState;

        // The kinds of event a prompt is told as: the kinds of prompt the session asks, and Double for a routine's getreal.
        private enum PromptEventKind
        {
            None,
            Point,
            Distance,
            Angle,
            Selection,
            Entity,
            Keyword,
            String,
            Integer,
            Double,
        }

        // The kind of event a prompt is told as: its kind, except that a routine's getint and getreal give Integer and Double, and that
        // grread and the wait of a tool at work (which ask nothing of a user) give none.
        private static PromptEventKind EventKindOf(CadPrompt prompt)
        {
            if (prompt.IsWaiting || prompt.ReadsInput)
            {
                return PromptEventKind.None;
            }

            if (prompt.AsksNumber.HasValue)
            {
                return prompt.AsksNumber.Value ? PromptEventKind.Integer : PromptEventKind.Double;
            }

            switch (prompt.Kind)
            {
                case CadPromptKind.Point:
                    return PromptEventKind.Point;
                case CadPromptKind.Distance:
                    return PromptEventKind.Distance;
                case CadPromptKind.Angle:
                    return PromptEventKind.Angle;
                case CadPromptKind.Selection:
                    return PromptEventKind.Selection;
                case CadPromptKind.Entity:
                    return PromptEventKind.Entity;
                case CadPromptKind.Keyword:
                    return PromptEventKind.Keyword;
                case CadPromptKind.String:
                    return PromptEventKind.String;
                case CadPromptKind.Integer:
                    return PromptEventKind.Integer;
                default:
                    return PromptEventKind.None;
            }
        }

        /// <summary>Raises the <c>PromptingFor...</c> event of the kind of a prompt just set.</summary>
        private void RaisePrompting(CadPrompt prompt)
        {
            EventHandler<CadPromptingEventArgs> handlers;

            switch (EventKindOf(prompt))
            {
                case PromptEventKind.Point:
                    handlers = PromptingForPoint;
                    break;
                case PromptEventKind.Distance:
                    handlers = PromptingForDistance;
                    break;
                case PromptEventKind.Angle:
                    handlers = PromptingForAngle;
                    break;
                case PromptEventKind.Selection:
                    handlers = PromptingForSelection;
                    break;
                case PromptEventKind.Entity:
                    handlers = PromptingForEntity;
                    break;
                case PromptEventKind.Keyword:
                    handlers = PromptingForKeyword;
                    break;
                case PromptEventKind.String:
                    handlers = PromptingForString;
                    break;
                case PromptEventKind.Integer:
                    handlers = PromptingForInteger;
                    break;
                case PromptEventKind.Double:
                    handlers = PromptingForDouble;
                    break;
                default:
                    return;
            }

            if (handlers != null)
            {
                RaiseEvent(handlers, new CadPromptingEventArgs(prompt));
            }
        }

        /// <summary>Raises the <c>PromptedFor...</c> event of the kind of a prompt just answered; a getint or getreal that took a number gives it as <see cref="CadInput.Number"/>.</summary>
        private void RaisePrompted(CadPrompt prompt, CadInput input)
        {
            PromptEventKind kind = EventKindOf(prompt);
            EventHandler<CadPromptedEventArgs> handlers;

            switch (kind)
            {
                case PromptEventKind.Point:
                    handlers = PromptedForPoint;
                    break;
                case PromptEventKind.Distance:
                    handlers = PromptedForDistance;
                    break;
                case PromptEventKind.Angle:
                    handlers = PromptedForAngle;
                    break;
                case PromptEventKind.Selection:
                    handlers = PromptedForSelection;
                    break;
                case PromptEventKind.Entity:
                    handlers = PromptedForEntity;
                    break;
                case PromptEventKind.Keyword:
                    handlers = PromptedForKeyword;
                    break;
                case PromptEventKind.String:
                    handlers = PromptedForString;
                    break;
                case PromptEventKind.Integer:
                    handlers = PromptedForInteger;
                    break;
                case PromptEventKind.Double:
                    handlers = PromptedForDouble;
                    break;
                default:
                    return;
            }

            if (handlers == null)
            {
                return;
            }

            // The answer to a getint or a getreal is typed text: its number is read for the event, as the routine will read it.
            if (
                prompt.AsksNumber.HasValue
                && input.Kind == CadInputKind.Text
                && double.TryParse(
                    input.Text?.Trim(),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out double number
                )
                && (!prompt.AsksNumber.Value || Math.Abs(number - Math.Round(number)) < 1E-12)
            )
            {
                input = new CadInput(CadInputKind.Number, default, number, input.Text, null);
            }

            RaiseEvent(handlers, new CadPromptedEventArgs(prompt, input));
        }

        /// <summary>Raises <see cref="LeavingQuiescentState"/> where the command line was waiting for a command, as one starts.</summary>
        private void LeaveQuiescence()
        {
            if (_quiescent)
            {
                _quiescent = false;
                RaiseEvent(LeavingQuiescentState);
            }
        }

        /// <summary>Raises <see cref="EnteringQuiescentState"/> where a command or an evaluation ended and nothing else runs.</summary>
        private void EnterQuiescence()
        {
            if (!_quiescent && Current == null && (_lisp == null || !_lisp.IsEvaluating))
            {
                _quiescent = true;
                RaiseEvent(EnteringQuiescentState);
            }
        }
    }
}
