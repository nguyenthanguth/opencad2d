using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Lisp;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.EditorInput
{
    // Commands run by a tool: each argument goes to the command line as AutoLISP's command gives it.
    public sealed partial class Editor
    {
        /// <summary>As an argument of <see cref="Command"/>: the user answers this prompt.</summary>
        public const string PauseToken = "\\";

        /// <summary>
        /// Runs commands: <c>Command("_.LINE", "0,0", new Point3d(10, 0, 0), "")</c>. A text is typed, a number, a point, an
        /// object's id, a selection set and a <see cref="TypedValue"/> answer as they do at AutoLISP's <c>command</c>, null is
        /// Enter, <see cref="PauseToken"/> lets the user answer, Esc there cancels the command. A command left asking when the
        /// arguments are used up is cancelled, what it made kept; a tool's command goes on asking the user. All of it and the
        /// tool's command are one U. From a command typed inside another (transparently) nothing is done.
        /// </summary>
        /// <param name="parameter">The names and the answers.</param>
        /// <exception cref="ArgumentException">Thrown for a value of a type no command takes; nothing is run.</exception>
        /// <exception cref="Runtime.Exception">
        /// Thrown with eInvalidInput outside a command of the drawing, for a name no command has and for an answer with no
        /// command running; eNullObjectId for a null id.
        /// </exception>
        public void Command(params object[] parameter)
        {
            if (parameter != null)
            {
                RunCommands(Values(parameter));
            }
        }

        /// <summary>
        /// Runs commands as <see cref="Command"/> does, when the value returned is awaited, else once the tool's command has
        /// returned. A command that cannot be run is said on the command line and throws nothing.
        /// </summary>
        /// <param name="parameter">The names and the answers.</param>
        /// <returns>What is awaited.</returns>
        public CommandResult CommandAsync(params object[] parameter)
        {
            List<object> values = parameter == null ? new List<object>() : Values(parameter);
            var result = new CommandResult(() =>
            {
                try
                {
                    RunCommands(values);
                }
                catch (Runtime.Exception failed)
                    when (failed.ErrorStatus == ErrorStatus.InvalidInput && values.FirstOrDefault() is string name)
                {
                    Document.OnOwner(() =>
                        Session.Write("Unknown command \"" + name.TrimStart('_', '.') + "\".  Press F1 for help.")
                    );
                }
            });
            ToolRun.Current?.Pending.Add(result.Run);
            return result;
        }

        // The arguments as AutoLISP holds them, all checked before anything is run, as AutoCAD 2021 refuses them.
        private static List<object> Values(object[] parameter)
        {
            var values = new List<object>();

            foreach (object argument in parameter)
            {
                Value(argument is TypedValue typed ? typed.Value : argument, values);
            }

            return values;
        }

        private static void Value(object argument, List<object> values)
        {
            switch (argument)
            {
                case null:
                    values.Add(null);
                    break;
                case string:
                case int:
                case double:
                    values.Add(argument);
                    break;
                case short:
                case long:
                case Point2d:
                case Point3d:
                    values.Add(LispValue(argument));
                    break;
                case ObjectId id:
                    if (id.IsNull)
                    {
                        throw new Runtime.Exception(ErrorStatus.NullObjectId);
                    }

                    values.Add(LispValue(id));
                    break;
                case SelectionSet set:
                    values.Add(new LispSelectionSet(set.GetObjectIds().Select(i => i.Handle.ToString())));
                    break;
                case bool:
                    throw new Runtime.Exception(ErrorStatus.InvalidInput);
                default:
                    throw new ArgumentException("Value does not fall within the expected range.");
            }
        }

        private void RunCommands(List<object> values)
        {
            CadCodeRun run = CadCodeRun.Current;
            ToolRun tool = ToolRun.Current;

            if (run == null || tool == null || tool.IsSession || !ReferenceEquals(run.Session, Session))
            {
                throw new Runtime.Exception(ErrorStatus.InvalidInput);
            }

            // The command was ended under the code: it runs nothing more.
            if (tool.IsOver)
            {
                throw new Runtime.Exception(ErrorStatus.UserBreak);
            }

            // In a [LispFunction] it is AutoLISP's command, PAUSE and all, as AutoCAD 2021 runs it there.
            if (run.IsInLisp)
            {
                if (values.Count > 0)
                {
                    try
                    {
                        run.RunLispCommands(values.Select(v => v ?? string.Empty).ToArray());
                    }
                    catch (Lisp.LispException stopped)
                    {
                        throw new Runtime.Exception(ErrorStatus.UserBreak, stopped.Message, stopped);
                    }
                }

                return;
            }

            if (values.Count == 0 || Document.OnOwner(() => Session.IsInsideTransparent))
            {
                return;
            }

            CadCommandContext mine = Document.OnOwner(() => Session.BeginCodeCommands());
            bool ran = false;

            try
            {
                for (int i = 0; i < values.Count; i++)
                {
                    object value = values[i];
                    bool follows = i < values.Count - 1;

                    // null is Enter; with no command running it does nothing, where "" alone is refused (AutoCAD 2021).
                    if (value == null)
                    {
                        if (!Document.OnOwner(() => Session.IsCodeCommandRunning(mine)))
                        {
                            continue;
                        }

                        value = string.Empty;
                    }

                    if (value is string pause && pause == PauseToken)
                    {
                        LetAnswer(mine, tool);
                        continue;
                    }

                    if (Document.OnOwner(() => RunAsNoCode(() => Session.FeedCodeCommand(mine, value, follows))))
                    {
                        ran = true;
                    }
                    else if (!ran || value is not string { Length: 0 })
                    {
                        // An Enter after the command has ended does nothing; alone it is no command (AutoCAD 2021).
                        throw new Runtime.Exception(ErrorStatus.InvalidInput);
                    }
                }

                // A tool's command whose questions the arguments did not answer asks the user, as AutoCAD 2021 does.
                while (Document.OnOwner(() => Session.IsCodeCommandAsking(mine)))
                {
                    LetAnswer(mine, tool);
                }
            }
            finally
            {
                Document.OnOwner(() =>
                    RunAsNoCode(() =>
                    {
                        Session.EndCodeCommands(mine);
                        return true;
                    })
                );
            }
        }

        // What the command run does is its own, not the tool's code's, where the code runs on the window's thread.
        private static T RunAsNoCode<T>(Func<T> work)
        {
            T result = default;
            CadCodeRun.RunAs(null, () => result = work());
            return result;
        }

        // PAUSE: the tool's command asks what the command run asks, and hands it the answer.
        private void LetAnswer(CadCommandContext mine, ToolRun tool)
        {
            (CadPrompt prompt, object parked) = Document.OnOwner(() =>
                Session.IsCodeCommandRunning(mine)
                    ? (Session.CodeCommandPrompt(), Session.ParkCodeCommand())
                    : (null, null)
            );

            if (prompt == null)
            {
                return;
            }

            CadInput answer = Ask(prompt);

            // The tool's command was ended while it waited here: the command run goes with it, answered by nothing.
            if (tool.IsOver)
            {
                Document.OnOwner(() =>
                    RunAsNoCode(() =>
                    {
                        Session.DropCodeCommand(parked);
                        return true;
                    })
                );
                throw new Runtime.Exception(ErrorStatus.UserBreak);
            }

            // Esc is not an answer: the command run is taken up again only to be cancelled.
            Document.OnOwner(() =>
                RunAsNoCode(() =>
                {
                    Session.ResumeCodeCommand(parked, answer.IsEscape ? null : answer);
                    return true;
                })
            );

            if (answer.IsEscape)
            {
                throw new Runtime.Exception(ErrorStatus.UserBreak);
            }
        }

        /// <summary>The commands of <see cref="CommandAsync"/>: awaiting it runs them.</summary>
        public sealed class CommandResult : INotifyCompletion
        {
            private readonly Action _commands;

            internal CommandResult(Action commands) => _commands = commands;

            /// <summary>Gets whether the commands have run.</summary>
            public bool IsCompleted { get; private set; }

            /// <summary>Gets what <c>await</c> waits on: this.</summary>
            /// <returns>This.</returns>
            public CommandResult GetAwaiter() => this;

            /// <summary>Runs the commands, where they have not run.</summary>
            public void GetResult() => Run();

            /// <summary>Runs the commands, then what goes on after them.</summary>
            /// <param name="continuation">What goes on.</param>
            public void OnCompleted(Action continuation)
            {
                Run();
                continuation?.Invoke();
            }

            internal void Run()
            {
                if (!IsCompleted)
                {
                    IsCompleted = true;
                    _commands();
                }
            }
        }
    }

    /// <summary>A time the drawing area is used while a window of the tool is hidden.</summary>
    public sealed class EditorUserInteraction : IDisposable
    {
        private IntPtr _hidden;
        private IntPtr _owner;

        internal EditorUserInteraction(IntPtr window)
        {
            // Not the app's own window, which the drawing area is in: a docked palette set gives it as its handle.
            if (window != IntPtr.Zero && window != CadCodeHost.MainWindow && Native.IsWindowVisible(window))
            {
                _hidden = window;
                Native.ShowWindow(window, Native.Hide);
                IntPtr owner = Native.GetWindow(window, Native.Owner);

                // A modal window disables its owner, which the user has to reach.
                if (owner != IntPtr.Zero)
                {
                    Native.EnableWindow(owner, true);
                    _owner = owner;
                }
            }
        }

        /// <summary>Shows the window again.</summary>
        public void End()
        {
            if (_hidden == IntPtr.Zero)
            {
                return;
            }

            if (_owner != IntPtr.Zero)
            {
                Native.EnableWindow(_owner, false);
            }

            Native.ShowWindow(_hidden, Native.Show);
            _hidden = IntPtr.Zero;
        }

        /// <summary>Shows the window again, as <see cref="End"/>.</summary>
        public void Dispose() => End();
    }

    // What hides a window without closing it: a modal window hidden by WPF ends its ShowDialog.
    internal static class Native
    {
        internal const int Hide = 0;
        internal const int Show = 5;
        internal const uint Owner = 4;

        [DllImport("user32.dll")]
        internal static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        internal static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetWindow(IntPtr window, uint command);

        [DllImport("user32.dll")]
        internal static extern bool EnableWindow(IntPtr window, bool enable);
    }
}
