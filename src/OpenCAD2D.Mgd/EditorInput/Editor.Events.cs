using System;
using System.Reflection;

namespace OpenCAD2D.EditorInput
{
    // The events of the questions. A question of a tool raises them itself, with its own options; the questions of the
    // app's commands and of AutoLISP's get functions are told by the session and passed on.
    public sealed partial class Editor
    {
        private PromptPointOptionsEventHandler _promptingForPoint;
        private PromptPointOptionsEventHandler _promptingForCorner;
        private PromptDistanceOptionsEventHandler _promptingForDistance;
        private PromptAngleOptionsEventHandler _promptingForAngle;
        private PromptIntegerOptionsEventHandler _promptingForInteger;
        private PromptDoubleOptionsEventHandler _promptingForDouble;
        private PromptStringOptionsEventHandler _promptingForString;
        private PromptKeywordOptionsEventHandler _promptingForKeyword;
        private PromptPointResultEventHandler _promptedForPoint;
        private PromptPointResultEventHandler _promptedForCorner;
        private PromptDoubleResultEventHandler _promptedForDistance;
        private PromptDoubleResultEventHandler _promptedForAngle;
        private PromptIntegerResultEventHandler _promptedForInteger;
        private PromptDoubleResultEventHandler _promptedForDouble;
        private PromptStringResultEventHandler _promptedForString;
        private PromptStringResultEventHandler _promptedForKeyword;
        private EventHandler _enteringQuiescent;
        private EventHandler _leavingQuiescent;

        // How many questions of tools wait: the session's events for them are not passed on a second time.
        private int _asking;

        // How many handlers run: a question they ask raises no events, as in AutoCAD 2021.
        private int _raising;

        private bool _listens;

        /// <summary>Raised before a question for a point, and before one for a distance, an angle or a corner.</summary>
        public event PromptPointOptionsEventHandler PromptingForPoint
        {
            add => Listen(ref _promptingForPoint, value);
            remove => _promptingForPoint -= value;
        }

        /// <summary>Raised before a question for a corner.</summary>
        public event PromptPointOptionsEventHandler PromptingForCorner
        {
            add => Listen(ref _promptingForCorner, value);
            remove => _promptingForCorner -= value;
        }

        /// <summary>Raised before a question for a distance.</summary>
        public event PromptDistanceOptionsEventHandler PromptingForDistance
        {
            add => Listen(ref _promptingForDistance, value);
            remove => _promptingForDistance -= value;
        }

        /// <summary>Raised before a question for an angle.</summary>
        public event PromptAngleOptionsEventHandler PromptingForAngle
        {
            add => Listen(ref _promptingForAngle, value);
            remove => _promptingForAngle -= value;
        }

        /// <summary>Raised before a question for a whole number.</summary>
        public event PromptIntegerOptionsEventHandler PromptingForInteger
        {
            add => Listen(ref _promptingForInteger, value);
            remove => _promptingForInteger -= value;
        }

        /// <summary>Raised before a question for a number.</summary>
        public event PromptDoubleOptionsEventHandler PromptingForDouble
        {
            add => Listen(ref _promptingForDouble, value);
            remove => _promptingForDouble -= value;
        }

        /// <summary>Raised before a question for a text.</summary>
        public event PromptStringOptionsEventHandler PromptingForString
        {
            add => Listen(ref _promptingForString, value);
            remove => _promptingForString -= value;
        }

        /// <summary>Raised before a question for a keyword.</summary>
        public event PromptKeywordOptionsEventHandler PromptingForKeyword
        {
            add => Listen(ref _promptingForKeyword, value);
            remove => _promptingForKeyword -= value;
        }

        /// <summary>Raised when a question for a point has been answered.</summary>
        public event PromptPointResultEventHandler PromptedForPoint
        {
            add => Listen(ref _promptedForPoint, value);
            remove => _promptedForPoint -= value;
        }

        /// <summary>Raised when a question for a corner has been answered.</summary>
        public event PromptPointResultEventHandler PromptedForCorner
        {
            add => Listen(ref _promptedForCorner, value);
            remove => _promptedForCorner -= value;
        }

        /// <summary>Raised when a question for a distance has been answered.</summary>
        public event PromptDoubleResultEventHandler PromptedForDistance
        {
            add => Listen(ref _promptedForDistance, value);
            remove => _promptedForDistance -= value;
        }

        /// <summary>Raised when a question for an angle has been answered.</summary>
        public event PromptDoubleResultEventHandler PromptedForAngle
        {
            add => Listen(ref _promptedForAngle, value);
            remove => _promptedForAngle -= value;
        }

        /// <summary>Raised when a question for a whole number has been answered.</summary>
        public event PromptIntegerResultEventHandler PromptedForInteger
        {
            add => Listen(ref _promptedForInteger, value);
            remove => _promptedForInteger -= value;
        }

        /// <summary>Raised when a question for a number has been answered.</summary>
        public event PromptDoubleResultEventHandler PromptedForDouble
        {
            add => Listen(ref _promptedForDouble, value);
            remove => _promptedForDouble -= value;
        }

        /// <summary>Raised when a question for a text has been answered.</summary>
        public event PromptStringResultEventHandler PromptedForString
        {
            add => Listen(ref _promptedForString, value);
            remove => _promptedForString -= value;
        }

        /// <summary>Raised when a question for a keyword has been answered.</summary>
        public event PromptStringResultEventHandler PromptedForKeyword
        {
            add => Listen(ref _promptedForKeyword, value);
            remove => _promptedForKeyword -= value;
        }

        /// <summary>Raised when the command line is back at "Command:".</summary>
        public event EventHandler EnteringQuiescentState
        {
            add => Listen(ref _enteringQuiescent, value);
            remove => _enteringQuiescent -= value;
        }

        /// <summary>Raised when a command or a line of AutoLISP starts at "Command:".</summary>
        public event EventHandler LeavingQuiescentState
        {
            add => Listen(ref _leavingQuiescent, value);
            remove => _leavingQuiescent -= value;
        }

        private bool Listening => _listens && _raising == 0;

        private void Listen<T>(ref T handlers, T value)
            where T : Delegate
        {
            handlers = (T)Delegate.Combine(handlers, value);

            if (!_listens)
            {
                _listens = true;
                Document.OnOwner(Subscribe);
            }
        }

        // Raises a Prompting event: the question can be read, not changed, and a handler may ask a question of its own.
        private void Prompting<TArgs>(Delegate handlers, PromptOptions options, Func<TArgs> args)
        {
            if (handlers == null || options == null || _raising > 0)
            {
                return;
            }

            options.Showing(() =>
            {
                Raise(handlers, args());
                return true;
            });
        }

        private void Prompted<TArgs>(Delegate handlers, Func<TArgs> args)
        {
            if (handlers != null && _raising == 0)
            {
                Raise(handlers, args());
            }
        }

        // What a handler throws comes out as it was thrown.
        private void Raise(Delegate handlers, object args)
        {
            _raising++;

            try
            {
                foreach (Delegate handler in handlers.GetInvocationList())
                {
                    handler.Method.Invoke(
                        handler.Target,
                        BindingFlags.DoNotWrapExceptions,
                        null,
                        new[] { this, args },
                        null
                    );
                }
            }
            finally
            {
                _raising--;
            }
        }

        // The question for a point that a question for a corner, a distance or an angle is too.
        private static PromptPointOptions PointOf(PromptOptions options, Geometry.Point3d basePoint, bool useBase)
        {
            var point = new PromptPointOptions(options.Message)
            {
                BasePoint = basePoint,
                UseBasePoint = useBase,
                AppendKeywordsToMessage = options.AppendKeywordsToMessage,
            };

            foreach (Keyword k in options.Keywords)
            {
                point.Keywords.Add(k.GlobalName, k.LocalName, k.DisplayName, k.Visible, k.Enabled);
            }

            return point;
        }

        private void Subscribe()
        {
            CadCommandSession session = Session;
            session.PromptingForPoint += (_, e) => Passed(e.Prompt, PromptKind.Point);
            session.PromptingForDistance += (_, e) => Passed(e.Prompt, PromptKind.Distance);
            session.PromptingForAngle += (_, e) => Passed(e.Prompt, PromptKind.Angle);
            session.PromptingForInteger += (_, e) => Passed(e.Prompt, PromptKind.Integer);
            session.PromptingForDouble += (_, e) => Passed(e.Prompt, PromptKind.Double);
            session.PromptingForString += (_, e) => Passed(e.Prompt, PromptKind.String);
            session.PromptingForKeyword += (_, e) => Passed(e.Prompt, PromptKind.Keyword);
            session.PromptedForPoint += (_, e) => Passed(e, PromptKind.Point);
            session.PromptedForDistance += (_, e) => Passed(e, PromptKind.Distance);
            session.PromptedForAngle += (_, e) => Passed(e, PromptKind.Angle);
            session.PromptedForInteger += (_, e) => Passed(e, PromptKind.Integer);
            session.PromptedForDouble += (_, e) => Passed(e, PromptKind.Double);
            session.PromptedForString += (_, e) => Passed(e, PromptKind.String);
            session.PromptedForKeyword += (_, e) => Passed(e, PromptKind.Keyword);
            session.EnteringQuiescentState += (_, _) => _enteringQuiescent?.Invoke(this, EventArgs.Empty);
            session.LeavingQuiescentState += (_, _) => _leavingQuiescent?.Invoke(this, EventArgs.Empty);
        }

        private enum PromptKind
        {
            Point,
            Distance,
            Angle,
            Integer,
            Double,
            String,
            Keyword,
        }

        private static T Filled<T>(T options, CadPrompt prompt)
            where T : PromptOptions
        {
            foreach (string keyword in prompt.Keywords)
            {
                options.Keywords.Add(keyword);
            }

            options.IsAsShown = true;
            return options;
        }

        private static string MessageOf(CadPrompt prompt) => "\n" + prompt.Text.TrimEnd(':', ' ') + ": ";

        // A prompt of the app's own or of AutoLISP about to be asked; a distance and an angle ask a point too.
        private void Passed(CadPrompt prompt, PromptKind kind)
        {
            if (_asking > 0 || _raising > 0)
            {
                return;
            }

            string message = MessageOf(prompt);

            switch (kind)
            {
                case PromptKind.Distance:
                    PromptDistanceOptions distance = Filled(new PromptDistanceOptions(message), prompt);
                    Prompting(_promptingForDistance, distance, () => new PromptDistanceOptionsEventArgs(distance));
                    break;
                case PromptKind.Angle:
                    PromptAngleOptions angle = Filled(new PromptAngleOptions(message), prompt);
                    Prompting(_promptingForAngle, angle, () => new PromptAngleOptionsEventArgs(angle));
                    break;
                case PromptKind.Integer:
                    PromptIntegerOptions integer = Filled(new PromptIntegerOptions(message), prompt);
                    Prompting(_promptingForInteger, integer, () => new PromptIntegerOptionsEventArgs(integer));
                    return;
                case PromptKind.Double:
                    PromptDoubleOptions number = Filled(new PromptDoubleOptions(message), prompt);
                    Prompting(_promptingForDouble, number, () => new PromptDoubleOptionsEventArgs(number));
                    return;
                case PromptKind.String:
                    PromptStringOptions text = Filled(new PromptStringOptions(message), prompt);
                    Prompting(_promptingForString, text, () => new PromptStringOptionsEventArgs(text));
                    return;
                case PromptKind.Keyword:
                    PromptKeywordOptions keyword = Filled(new PromptKeywordOptions(message), prompt);
                    Prompting(_promptingForKeyword, keyword, () => new PromptKeywordOptionsEventArgs(keyword));
                    return;
            }

            PromptPointOptions point = Filled(new PromptPointOptions(message), prompt);

            if (prompt.AsksCorner)
            {
                Prompting(_promptingForCorner, point, () => new PromptPointOptionsEventArgs(point));
            }

            Prompting(_promptingForPoint, point, () => new PromptPointOptionsEventArgs(point));
        }

        private void Passed(CadPromptedEventArgs e, PromptKind kind)
        {
            if (_asking > 0 || _raising > 0)
            {
                return;
            }

            CadInput input = e.Input;
            PromptStatus status =
                input.IsEscape ? PromptStatus.Cancel
                : input.IsNone ? PromptStatus.None
                : input.Kind is CadInputKind.Keyword or CadInputKind.Text ? PromptStatus.Keyword
                : PromptStatus.OK;
            string word = status == PromptStatus.Keyword ? input.Text : null;
            var point = new PromptPointResult(status, word, input.IsPoint ? PointAnswered(input) : default);

            switch (kind)
            {
                case PromptKind.Point:
                    Prompted(_promptedForPoint, () => new PromptPointResultEventArgs(point));

                    if (e.Prompt.AsksCorner)
                    {
                        Prompted(_promptedForCorner, () => new PromptPointResultEventArgs(point));
                    }

                    return;
                case PromptKind.Integer:
                    var integer = new PromptIntegerResult(status, word, (int)input.Number);
                    Prompted(_promptedForInteger, () => new PromptIntegerResultEventArgs(integer));
                    return;
                case PromptKind.String:
                case PromptKind.Keyword:
                    var text = new PromptResult(status, word);
                    Prompted(kind == PromptKind.String ? _promptedForString : _promptedForKeyword, () =>
                        new PromptStringResultEventArgs(text)
                    );
                    return;
            }

            double value =
                input.Kind != CadInputKind.Number ? 0.0
                : kind == PromptKind.Angle ? Session.MeasuredAngle(e.Prompt, input.Number, input.Text)
                : input.Number;
            var measured = new PromptDoubleResult(status, word, value);

            if (kind == PromptKind.Double)
            {
                Prompted(_promptedForDouble, () => new PromptDoubleResultEventArgs(measured));
                return;
            }

            Prompted(_promptedForPoint, () => new PromptPointResultEventArgs(point));
            Prompted(kind == PromptKind.Angle ? _promptedForAngle : _promptedForDistance, () =>
                new PromptDoubleResultEventArgs(measured)
            );
        }
    }
}
