using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using GeometryHelper;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>
    /// A command written as plain code, as a tool's <c>[CommandMethod]</c> is: the code calls <see cref="Ask"/> and the call
    /// returns when the user has answered, though the command line knows only commands that yield their prompts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Where the window's loop is there (<see cref="CadCodeHost.Loop"/>) and the user typed or clicked the command, or a
    /// line of AutoLISP they typed names it with <c>command</c>, which then waits for it, the code runs on the window's
    /// thread, so that the windows it makes are the window's own: it is run once the call that started the command has
    /// returned, and <see cref="Ask"/> shows the prompt and runs the loop until it is answered.
    /// </para>
    /// <para>
    /// Where the answers are given by calls that come one after another (a test, the MCP server, Remote, a startup file of
    /// AutoLISP, a macro with words left), the code runs on a thread of its own that takes turns with the caller's, as
    /// the interpreter of AutoLISP does: exactly one of the two runs at any time, and what the code does to the drawing it does
    /// on the caller's thread (<see cref="OnOwner{T}"/>). So it is too for a command started in a second drawing while another
    /// waits in the loop, since a loop inside a loop ends first.
    /// </para>
    /// </remarks>
    internal sealed class CadCodeRun
    {
        // A tool that asks again and again after it was cancelled is told so this often, then stopped by an exception.
        private const int CancelledAsks = 100;

        // How long the caller waits for a tool it has cancelled before it lets the tool's thread go.
        private const int AbandonMilliseconds = 5000;

        [ThreadStatic]
        private static CadCodeRun _current;

        // The sessions with a wait running in this thread's loop, the outermost first.
        [ThreadStatic]
        private static List<CadCommandSession> _looping;

        // The sessions of the code runs started and not ended, the last started last, for a thread a tool started itself.
        private static readonly List<CadCommandSession> RunningNow = new List<CadCommandSession>();

        private static int _threads;
        private static int _letGo;

        private readonly SemaphoreSlim _ownerTurn = new SemaphoreSlim(0);
        private readonly SemaphoreSlim _toolTurn = new SemaphoreSlim(0);
        private Thread _thread;
        private readonly CadCommandContext _context;
        private readonly CadCommand _command;
        private CadPrompt _ask;
        private CadInput _answer;
        private ICadCodeWait _wait;
        private Action _work;
        private Exception _workFailure;
        private ExceptionDispatchInfo _failure;
        private int _cancelled;

        // The interpreter whose thread the code runs on, for a tool's [LispFunction]; null for a command.
        private readonly LispInterpreter _lisp;

        // Whether the evaluation was ended from outside while a tool's [LispFunction] waited for an answer.
        private bool _cancelledInLisp;
        private bool _ending;
        private bool _abandoned;
        private bool _done;

        // Whether a sent text started the command, or a command that such a one sent.
        private bool _sent;

        // How many handlers of RunAs are running: the command line waits for them, so they ask nothing.
        private int _handling;

        private CadCodeRun(CadCommandContext context)
        {
            Session = context.Session;
            _context = context;
            _command = context.Command;
        }

        private CadCodeRun(CadCommandSession session, LispInterpreter lisp)
        {
            Session = session;
            _lisp = lisp;
        }

        /// <summary>Gets the run whose code this thread is running now; null where it runs none, or is waiting in the loop.</summary>
        internal static CadCodeRun Current => _current;

        /// <summary>Gets whether the code has returned, or thrown: what it held for the length of its run is left behind.</summary>
        internal bool IsDone => _done;

        /// <summary>
        /// Runs a handler of a tool that is called while the command line works, as that of a keyword typed at "Select
        /// objects:", as the code of the run that asks: what it does is the run's.
        /// </summary>
        /// <param name="run">The run; null for code that runs in no command.</param>
        /// <param name="handler">The handler.</param>
        internal static void RunAs(CadCodeRun run, Action handler)
        {
            CadCodeRun was = _current;
            _current = run;

            if (run != null)
            {
                run._handling++;
            }

            try
            {
                handler();
            }
            finally
            {
                _current = was;

                if (run != null)
                {
                    run._handling--;
                }
            }
        }

        /// <summary>Gets how many threads of tools are alive: 0 once every command has ended.</summary>
        internal static int Threads => Volatile.Read(ref _threads);

        /// <summary>Gets how many tools that did not end when cancelled have been let go, since the app started.</summary>
        internal static int LetGo => Volatile.Read(ref _letGo);

        /// <summary>Gets how many waits run in this thread's loop now.</summary>
        internal static int Waits => _looping?.Count ?? 0;

        /// <summary>Gets the session of the tool's code that runs now, whichever thread asks; null where none runs.</summary>
        internal static CadCommandSession Running
        {
            get
            {
                lock (RunningNow)
                {
                    return RunningNow.Count == 0 ? null : RunningNow[RunningNow.Count - 1];
                }
            }
        }

        /// <summary>Gets the session of a drawing in which a tool's code runs now; null where none does.</summary>
        /// <param name="document">The drawing.</param>
        internal static CadCommandSession RunningIn(CadDocument document)
        {
            lock (RunningNow)
            {
                for (int i = RunningNow.Count - 1; i >= 0; i--)
                {
                    if (ReferenceEquals(RunningNow[i].Document, document))
                    {
                        return RunningNow[i];
                    }
                }

                return null;
            }
        }

        /// <summary>
        /// Gets or sets what is told, on the thread of the drawing, that the command is ended under the code, which goes on:
        /// a click on a layout tab, a program's cancel, the drawing closing. Not told where the code is handed Cancel to make
        /// way for another command.
        /// </summary>
        internal Action Ended { get; set; }

        /// <summary>
        /// Gets or sets what the library of the tools keeps with this run: the transactions its code started. Found through
        /// <see cref="Current"/>, so that code run by a window of the tool while the command waits has none.
        /// </summary>
        internal object Kept { get; set; }

        /// <summary>Gets whether a question of the session waits in this thread's loop.</summary>
        /// <param name="session">The session.</param>
        internal static bool WaitsInLoop(CadCommandSession session) => _looping?.Contains(session) == true;

        /// <summary>Gets the session the command runs in.</summary>
        internal CadCommandSession Session { get; }

        /// <summary>The body of the command: runs <paramref name="code"/>, yielding each question it asks.</summary>
        /// <param name="context">The command's context.</param>
        /// <param name="code">The code.</param>
        /// <returns>The prompts.</returns>
        internal static IEnumerable<CadPrompt> Body(CadCommandContext context, Action code)
        {
            CadCommandSession session = context.Session;
            var run = new CadCodeRun(context) { _sent = session.StartsOfSentText };
            // As AutoCAD: what the tool committed before it failed stays, one step U takes back.
            context.Command.KeepsWorkWhenItFails = true;
            ICadCodeLoop loop = CadCodeHost.Loop;
            bool looping =
                loop != null
                && loop.CanRun
                && !session.HasMoreToFeed
                // AutoLISP's command goes on once the command has run or asks: it waits where its evaluation can.
                && (!session.RunsForLisp || session.CanLispWaitForCode)
                && (_looping == null || _looping.TrueForAll(other => ReferenceEquals(other, session)));
            return looping ? run.InLoop(loop, code) : run.OnThread(code);
        }

        /// <summary>
        /// Runs the code of a tool's <c>[LispFunction]</c>, called on the thread that evaluates: what it reads and writes is
        /// done on the interpreter's owner thread, and what it asks is asked as a get function asks. What it changes is part of
        /// the evaluation's undo step.
        /// </summary>
        /// <typeparam name="T">What the code gives.</typeparam>
        /// <param name="session">The session.</param>
        /// <param name="code">The code.</param>
        /// <returns>What it gave; what it threw is thrown.</returns>
        internal static T InLisp<T>(CadCommandSession session, Func<T> code)
        {
            var run = new CadCodeRun(session, session.Lisp);
            T result = default;

            // Each hand-over to the owner's thread costs microseconds: none where the step is open already.
            if (session.NeedsLispStep)
            {
                run.OnOwner(() =>
                {
                    session.OpenLispStep();
                    return true;
                });
            }

            run.Run(() => result = code());

            // The function was told Cancel and has returned: the routine that called it goes no further.
            if (run._cancelledInLisp)
            {
                throw new LispException("Function cancelled");
            }

            run._failure?.Throw();
            return result;
        }

        /// <summary>
        /// Asks a question of code that runs in no command, as the click of a button of a tool's own window does: the prompt
        /// is a command of its own, which interrupts a command running, and the call returns when it is answered.
        /// </summary>
        /// <param name="session">The session asked.</param>
        /// <param name="prompt">The question.</param>
        /// <returns>The answer; <see cref="CadInput.Escaped"/> where Esc ended it.</returns>
        /// <exception cref="InvalidOperationException">Thrown where there is no window to wait in.</exception>
        internal static CadInput AskOutside(CadCommandSession session, CadPrompt prompt)
        {
            ICadCodeLoop loop = CadCodeHost.Loop;

            if (loop == null || !loop.CanRun)
            {
                throw new InvalidOperationException(
                    "A question can be asked inside a command, or by a window of the app on its own thread; there is neither." // not translated: for programmers of plugins (D9), or a thread's name
                );
            }

            // A question asked from a tool's palette is answered in the drawing.
            CadCodeHost.Palettes?.GiveKeyboardBack(true);
            CadInput answer = CadInput.Escaped;
            ICadCodeWait wait = loop.BeginWait();
            var carrier = new CadCommand("ASK", c => Carry(prompt.ReturningOnEscape(), wait, c, got => answer = got))
            {
                AsksOnly = true,
                AsksForCode = true,
            };
            session.StartAsking(carrier);
            Loop(session, wait);
            return answer;
        }

        private static IEnumerable<CadPrompt> Carry(
            CadPrompt prompt,
            ICadCodeWait wait,
            CadCommandContext context,
            Action<CadInput> take
        )
        {
            try
            {
                yield return prompt;
                take(context.Input);
            }
            finally
            {
                wait.End();
            }
        }

        private static void Loop(CadCommandSession session, ICadCodeWait wait)
        {
            (_looping ?? (_looping = new List<CadCommandSession>())).Add(session);

            try
            {
                wait.Wait();
            }
            finally
            {
                _looping.RemoveAt(_looping.Count - 1);
            }
        }

        /// <summary>
        /// Asks a question of the code that runs, and returns when it is answered. Once the command has been ended from
        /// outside, every question is answered Esc at once.
        /// </summary>
        /// <param name="prompt">The question.</param>
        /// <returns>The answer; <see cref="CadInput.Escaped"/> for Esc.</returns>
        internal CadInput Ask(CadPrompt prompt)
        {
            if (_thread != null && Thread.CurrentThread != _thread)
            {
                throw new InvalidOperationException("A question is asked on the thread the command runs on."); // not translated: for programmers of plugins (D9), or a thread's name
            }

            if (_handling > 0)
            {
                throw new InvalidOperationException("A handler called while a question is asked may not ask one."); // not translated: for programmers of plugins (D9), or a thread's name
            }

            // As AskOutside: the answer is typed in the drawing, not in a tool's palette.
            CadCodeHost.Palettes?.GiveKeyboardBack(true);

            if (_lisp != null)
            {
                return AskInLisp(prompt);
            }

            // The app is closing: there is no loop to wait in, and a tool that asks again would spin.
            if (_thread == null && !(CadCodeHost.Loop?.CanRun ?? false))
            {
                _ending = true;
            }

            if (_ending)
            {
                if (++_cancelled > CancelledAsks)
                {
                    // It catches the exception and asks again: its thread is held here for good, spinning no core.
                    if (_thread != null && _cancelled > 2 * CancelledAsks)
                    {
                        LetItGo();
                        _ownerTurn.Release();
                        Thread.Sleep(Timeout.Infinite);
                    }

                    // On the window's thread it cannot be held: the user is really asked, so that the window lives.
                    if (_thread == null && _cancelled > 2 * CancelledAsks && (CadCodeHost.Loop?.CanRun ?? false))
                    {
                        return AskOutside(Session, prompt);
                    }

                    throw new OperationCanceledException(CadTexts.Get("cmd.code-run.the-command-was-cancelled"));
                }

                return CadInput.Escaped;
            }

            _ask = prompt.ReturningOnEscape().AskedByCode(this);
            _answer = CadInput.Escaped;

            if (_thread != null)
            {
                _ownerTurn.Release();
                _toolTurn.Wait();
                return _answer;
            }

            ICadCodeWait wait = CadCodeHost.Loop.BeginWait();
            _wait = wait;
            CadCodeRun was = _current;
            _current = null;

            try
            {
                if (Session.ResumeCode(_command))
                {
                    Loop(Session, wait);
                }
            }
            finally
            {
                _current = was;
                _wait = null;
                _ask = null;
            }

            return _answer;
        }

        private void LetItGo()
        {
            if (!_abandoned)
            {
                _abandoned = true;
                Interlocked.Decrement(ref _threads);
                Interlocked.Increment(ref _letGo);
                GeometryHelperLog.Warn("CadCodeRun: " + _command.Name + " did not end when it was cancelled.");
            }
        }

        // The question of a tool's [LispFunction], asked as a get function asks. Esc is the answer's Cancel and the routine
        // goes on, as AutoCAD 2021; an end from outside is Cancel too, and the routine ends when the function returns.
        private CadInput AskInLisp(CadPrompt prompt)
        {
            if (_ending)
            {
                if (++_cancelled > CancelledAsks)
                {
                    throw new OperationCanceledException(CadTexts.Get("cmd.code-run.the-command-was-cancelled"));
                }

                return CadInput.Escaped;
            }

            var ask = new LispAsk { Kind = LispAskKind.Code, Prompt = prompt.ReturningOnEscape().AskedByCode(this) };
            CadCodeRun asking = _current;
            _current = null;

            try
            {
                return (CadInput)_lisp.Ask(ask);
            }
            catch (LispException error) when (!error.IsHard && error.Message == "Function cancelled")
            {
                _ending = true;
                _cancelledInLisp = true;

                // As for a command: what is open is aborted, but where another command is to start.
                if (!Session.IsEndingForNext)
                {
                    Ended?.Invoke();
                }

                return CadInput.Escaped;
            }
            finally
            {
                _current = asking;
            }
        }

        /// <summary>
        /// Runs AutoLISP's <c>command</c> with the values, from a tool's <c>[LispFunction]</c> on the thread that evaluates.
        /// </summary>
        internal void RunLispCommands(object[] values) => _lisp.Apply(_lisp.CommandFunction, values);

        /// <summary>
        /// Runs what reads or changes the drawing or the command line on the caller's thread, whose events the window takes
        /// there; runs it at once where this is that thread.
        /// </summary>
        /// <typeparam name="T">What the work gives.</typeparam>
        /// <param name="work">The work.</param>
        /// <returns>What it gave.</returns>
        internal T OnOwner<T>(Func<T> work)
        {
            if (_lisp != null)
            {
                return (T)_lisp.OnOwner(() => work());
            }

            if (_thread == null || Thread.CurrentThread != _thread)
            {
                return work();
            }

            if (_abandoned)
            {
                throw new OperationCanceledException(CadTexts.Get("cmd.code-run.the-command-was-cancelled"));
            }

            T result = default;
            _work = () => result = work();
            _ownerTurn.Release();
            _toolTurn.Wait();
            Exception failure = _workFailure;
            _workFailure = null;

            if (failure != null)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }

            return result;
        }

        /// <summary>Gets whether the code is a tool's <c>[LispFunction]</c>, in an evaluation and no command.</summary>
        internal bool IsInLisp => _lisp != null;

        /// <summary>Gets whether the code runs on the window's thread and waits in its loop.</summary>
        internal bool IsInLoop => _thread == null && _lisp == null;

        /// <summary>Gets whether the command was ended under its code, which is answered Esc from now on.</summary>
        internal bool IsEnding => _ending;

        /// <summary>Answers every question from now on with Esc: the command is to end once its code has returned.</summary>
        internal void End() => _ending = true;

        private void Run(Action code)
        {
            CadCodeRun was = _current;
            _current = this;

            lock (RunningNow)
            {
                RunningNow.Add(Session);
            }

            try
            {
                code();
            }
            catch (Exception exception)
            {
                _failure = ExceptionDispatchInfo.Capture(exception);
            }
            finally
            {
                _current = was;

                lock (RunningNow)
                {
                    RunningNow.RemoveAt(RunningNow.LastIndexOf(Session));
                }

                _done = true;
            }
        }

        private IEnumerable<CadPrompt> InLoop(ICadCodeLoop loop, Action code)
        {
            // What shows while the code is not yet run, or runs with no question: it takes nothing typed.
            CadPrompt working = CadPrompt.ForWaiting(string.Empty).AskedByCode(this);
            loop.Post(() =>
            {
                if (_ending)
                {
                    return;
                }

                bool was = Session.IsRunningSentCommand;
                Session.IsRunningSentCommand = _sent;

                try
                {
                    Run(code);

                    if (!Session.ResumeCode(_command) && _failure != null)
                    {
                        GeometryHelperLog.Warn("CadCodeRun: " + _command.Name + " failed.", _failure.SourceException);
                    }
                }
                finally
                {
                    Session.IsRunningSentCommand = was;
                }
            });

            try
            {
                while (!_done)
                {
                    CadPrompt asked = _ask;
                    yield return asked ?? working;

                    if (asked != null)
                    {
                        _answer = _context.Input;
                        _ask = null;
                        _wait?.End();
                    }
                }

                _failure?.Throw();
            }
            finally
            {
                // Ended from outside, by another command or the drawing closing: the code is told Esc as it goes on.
                if (!_done)
                {
                    _ending = true;
                    _answer = CadInput.Escaped;
                    Ended?.Invoke();
                    _wait?.End();
                }
            }
        }

        private IEnumerable<CadPrompt> OnThread(Action code)
        {
            // What code that awaits goes on with: the window's loop where there is one, as AutoCAD goes on on its main thread;
            // with none, this thread, which the command keeps until the code is done.
            SynchronizationContext window = CadCodeHost.Loop != null ? SynchronizationContext.Current : null;
            _thread = new Thread(() =>
            {
                try
                {
                    _toolTurn.Wait();

                    if (window != null)
                    {
                        SynchronizationContext.SetSynchronizationContext(window);
                        Run(code);
                    }
                    else
                    {
                        var pump = new CadCodePump();
                        SynchronizationContext.SetSynchronizationContext(pump);
                        Run(() =>
                        {
                            code();
                            pump.Run();
                        });
                    }
                }
                finally
                {
                    try
                    {
                        CadCodeHost.ToolThreadEnding?.Invoke();
                    }
                    catch (Exception exception)
                    {
                        GeometryHelperLog.Warn(
                            "CadCodeRun: the end of " + _command.Name + "'s thread failed.",
                            exception
                        );
                    }

                    if (!_abandoned)
                    {
                        Interlocked.Decrement(ref _threads);
                    }

                    _ownerTurn.Release();
                }
            })
            {
                IsBackground = true,
                Name = "Command " + _command.Name, // not translated: for programmers of plugins (D9), or a thread's name
            };
            _thread.SetApartmentState(ApartmentState.STA);
            Interlocked.Increment(ref _threads);
            _thread.Start();

            try
            {
                Pump();

                while (!_done)
                {
                    yield return _ask;
                    _answer = _context.Input;
                    _ask = null;
                    Pump();
                }

                _thread.Join();
                _failure?.Throw();
            }
            finally
            {
                if (!_done)
                {
                    Cancel();
                }
            }
        }

        // Gives the tool its turn and does the work it hands over until it asks or ends; false where it was let go.
        private bool Pump(int milliseconds = Timeout.Infinite)
        {
            _toolTurn.Release();

            while (true)
            {
                if (!_ownerTurn.Wait(milliseconds))
                {
                    return false;
                }

                Action work = _work;

                if (work == null)
                {
                    return true;
                }

                _work = null;

                try
                {
                    work();
                }
                catch (Exception exception)
                {
                    _workFailure = exception;
                }

                _toolTurn.Release();
            }
        }

        private void Cancel()
        {
            _ending = true;
            _ask = null;
            _answer = CadInput.Escaped;

            // The code's thread stands at its question: what it holds open is taken back before it goes on.
            if (!Session.IsEndingForNext)
            {
                Ended?.Invoke();
            }

            if (!Pump(AbandonMilliseconds) || _abandoned)
            {
                LetItGo();
            }
            else
            {
                _thread.Join();

                if (_failure != null)
                {
                    GeometryHelperLog.Warn("CadCodeRun: " + _command.Name + " failed.", _failure.SourceException);
                }
            }
        }
    }
}
