using System.Collections.Generic;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>command</c>, <c>vl-cmdf</c> and the symbol <c>PAUSE</c>: the arguments go, one after the other, to the command
    /// running or start one by name, as typed at the command line. The session does the feeding on the owner thread
    /// (<see cref="CadCommandSession.FeedLispArgument"/>); a <c>PAUSE</c> hands the turn to the user until the command
    /// asks its next prompt or ends.
    /// </summary>
    internal static partial class LispDrawing
    {
        // PAUSE is the symbol whose value is a backslash, which AutoCAD takes as the user's answer to the prompt.
        private const string Pause = "\\";

        /// <summary>
        /// Parses an entity-pick list <c>(ename pt)</c> (as returned by <c>entsel</c>, where <c>pt</c> is a 2D or 3D
        /// numeric point in the current UCS), accepted by <c>command</c>, <c>vl-cmdf</c> and <c>command-s</c>.
        /// </summary>
        internal static bool TryEntityPoint(object value, out LispEntityName entity, out GeoPoint3 point)
        {
            if (
                value is LispCons first
                && first.Car is LispEntityName name
                && first.Cdr is LispCons second
                && second.Cdr == null
                && PointOf(second.Car) is GeoPoint3 picked
            )
            {
                entity = name;
                point = picked;
                return true;
            }

            entity = null;
            point = default;
            return false;
        }

        static partial void RegisterCommand(LispInterpreter lisp, CadCommandSession session)
        {
            lisp.SetValue("PAUSE", Pause);
            // command evaluates an argument and gives it to the command before it evaluates the next: (command "_.LINE" "1,1"
            // "2,2" (car 1)) draws nothing more but leaves LINE waiting with its first segment (AutoCAD 2021, c52). vl-cmdf
            // evaluates them all first, as apply does for either.
            LispBuiltin command = lisp.Define("COMMAND", 0, -1, a => Command(lisp, session, a.Length, a, vl: false));
            command.OneByOne = (count, a) => Command(lisp, session, count, a, vl: false);
            command.RunsCommand = true;
            lisp.CommandFunction = command;
            lisp.Define("VL-CMDF", 0, -1, a => Command(lisp, session, a.Length, a, vl: true)).RunsCommand = true;
            lisp.Define("COMMAND-S", 0, -1, a => CommandStack(lisp, session, a)).RunsCommand = true;
        }

        // A tool's command that waits in the window's loop has its turn before the routine goes on.
        private static void WaitForToolCode(LispInterpreter lisp, CadCommandSession session)
        {
            while ((bool)lisp.OnOwner(() => session.IsLispToWaitForCode))
            {
                lisp.Ask(new LispAsk { Kind = LispAskKind.Pause, ForCode = true });
            }
        }

        // Esc stopped a work the routine asked for: the routine ends there, as Esc ends it at a question.
        private static void ThrowIfWorkStopped(CadCommandSession session, int stops)
        {
            if (session.Progress.Cancels != stops)
            {
                throw new LispException("Function cancelled");
            }
        }

        /// <summary>
        /// <c>(command [arg ...])</c> and <c>(vl-cmdf [arg ...])</c>. A prompt that refuses an argument writes its words; then
        /// <c>command</c> fails with <c>Function cancelled</c>, the command left at its prompt, and <c>vl-cmdf</c> passes
        /// nothing more and returns T. <c>command</c> returns nil, <c>vl-cmdf</c> T; <c>(command)</c> cancels the command
        /// running. In the callback of a reactor <c>command</c> is an error and <c>vl-cmdf</c> gives nil and starts nothing.
        /// An argument that is no string, number, point, entity name, selection set or nil is
        /// <c>bad argument value: AutoCAD command: </c> and what it is.
        /// </summary>
        private static object Command(
            LispInterpreter lisp,
            CadCommandSession session,
            int count,
            IEnumerable<object> arguments,
            bool vl
        )
        {
            using IEnumerator<object> values = arguments.GetEnumerator();

            // A dialog on the screen takes no commands: the evaluation ends (D343).
            if (lisp.RunningDialogs > 0)
            {
                throw lisp.EndEvaluation("AutoCAD rejected function");
            }

            // A reaction answers an event with what it computes: it starts no command (D1463).
            if (lisp.IsReacting)
            {
                // vl-cmdf gives nil and the callback goes on (AutoCAD 2021, accoreconsole, review V6 probe p2); command is an error.
                if (vl)
                {
                    return null;
                }

                throw new LispException(
                    "AutoCAD command rejected: "
                        + LispInterpreter.Print(values.MoveNext() ? values.Current : null, true)
                );
            }

            // *error* may call command only where the routine said so before the error came.
            lisp.CheckCommandAllowed();

            if (count == 0)
            {
                lisp.OnOwner(() =>
                {
                    session.CancelLispCommand();
                    return null;
                });
                return vl ? lisp.Bool(true) : null;
            }

            if (vl)
            {
                // vl-cmdf checks every argument's type before starting or feeding the command (AutoCAD 2021):
                // invalid lists print Application ERROR: Invalid entity/point list. and return nil; T prints
                // Application ERROR: Invalid type sent as command input and returns nil; other symbols/functions
                // throw invalid data type or data overflow: <printed>.
                foreach (object argument in arguments)
                {
                    if (CadCommandSession.IsLispCommandArgument(argument))
                    {
                        continue;
                    }

                    if (argument is LispCons)
                    {
                        lisp.WriteFreshLine();
                        lisp.Write("Application ERROR: Invalid entity/point list.\n");
                        return null;
                    }

                    if (ReferenceEquals(argument, lisp.Bool(true)))
                    {
                        lisp.WriteFreshLine();
                        lisp.Write("Application ERROR: Invalid type sent as command input\n");
                        return null;
                    }

                    throw new LispException(
                        "invalid data type or data overflow: " + LispInterpreter.Print(argument, true)
                    );
                }
            }

            bool refused = false;

            for (int i = 0; values.MoveNext(); i++)
            {
                object argument = values.Current;
                bool follows = i < count - 1;

                if (argument is string text && text == Pause)
                {
                    // Nothing is waited at where no command runs.
                    if ((bool)lisp.OnOwner(() => session.CanLispPause()))
                    {
                        lisp.Ask(new LispAsk { Kind = LispAskKind.Pause });
                    }

                    continue;
                }

                object arg = argument;
                int stops = session.Progress.Cancels;
                var fed = (LispFeed)lisp.OnOwner(() => session.FeedLispArgument(arg, follows));
                ThrowIfWorkStopped(session, stops);

                if (fed == LispFeed.Bad)
                {
                    throw new LispException("bad argument value: AutoCAD command: " + LispInterpreter.Print(arg, true));
                }

                if (fed == LispFeed.Refused)
                {
                    refused = true;
                    break;
                }

                WaitForToolCode(lisp, session);
            }

            if (refused && !vl)
            {
                throw new LispException("Function cancelled");
            }

            if (!refused)
            {
                lisp.OnOwner(() =>
                {
                    session.EndLispCommand();
                    return null;
                });
            }

            return vl ? lisp.Bool(true) : null;
        }

        /// <summary>
        /// <c>(command-s [arg ...])</c>, the form of <c>command</c> that never waits half way: the first argument names the
        /// command and the others answer its prompts, one after the other. A prompt that refuses one writes its words and takes
        /// the next at the same prompt; what the command leaves unanswered is waited for until it ends, and the arguments it did
        /// not take, once it has ended, are dropped. The value is nil. It is allowed in <c>*error*</c> with no
        /// <c>*push-error-using-command*</c>. An argument that is nil, or a list that is no point, writes its words and fails
        /// with <c>Unknown (command-s) failure.</c> as does a first argument that names no command; a symbol or a function is
        /// <c>Invalid data type for (command-s).</c> (AutoCAD 2021, probes g6 to g6d).
        /// </summary>
        private static object CommandStack(LispInterpreter lisp, CadCommandSession session, object[] a)
        {
            if (lisp.RunningDialogs > 0)
            {
                throw lisp.EndEvaluation("AutoCAD rejected function");
            }

            // A reaction answers an event with what it computes: it starts no command (D1463).
            if (lisp.IsReacting)
            {
                throw new LispException("Unknown (command-s) failure.");
            }

            if (a.Length == 0)
            {
                // AutoCAD 2021: (command-s) with no arguments is a no-op returning nil (no *Cancel*, does not cancel active command).
                return null;
            }

            foreach (object argument in a)
            {
                string words = null;

                switch (argument)
                {
                    case null:
                        words = "Application ERROR: Invalid type sent as command input";
                        break;
                    case string _:
                    case int _:
                    case double _:
                    case LispEntityName _:
                    case LispSelectionSet _:
                        break;
                    case LispCons _ when PointOf(argument) != null || TryEntityPoint(argument, out _, out _):
                        break;
                    case LispCons _:
                        words = "Application ERROR: Invalid entity/point list.";
                        break;
                    default:
                        throw new LispException("Invalid data type for (command-s).");
                }

                if (words != null)
                {
                    lisp.WriteFreshLine();
                    lisp.Write(words + "\n");
                    throw new LispException("Unknown (command-s) failure.");
                }
            }

            object started = lisp.OnOwner(() => session.StartLispStack(a[0], a.Length > 1));
            WaitForToolCode(lisp, session);

            for (int i = 1; i < a.Length; i++)
            {
                if (!(bool)lisp.OnOwner(() => session.IsStackCommandRunning(started)))
                {
                    break;
                }

                object arg = a[i];

                if (arg is string text && text == Pause)
                {
                    lisp.Ask(new LispAsk { Kind = LispAskKind.Pause, FromStack = true });
                    continue;
                }

                bool follows = i < a.Length - 1;
                int stops = session.Progress.Cancels;
                lisp.OnOwner(() =>
                {
                    session.FeedLispArgument(arg, follows);
                    return null;
                });
                ThrowIfWorkStopped(session, stops);
                WaitForToolCode(lisp, session);
            }

            if ((bool)lisp.OnOwner(() => session.PrepareLispStackWait(started)))
            {
                lisp.Ask(
                    new LispAsk
                    {
                        Kind = LispAskKind.Pause,
                        UntilEnd = true,
                        FromStack = true,
                    }
                );
            }

            lisp.OnOwner(() =>
            {
                session.EndLispStack();
                return null;
            });
            return null;
        }
    }
}
