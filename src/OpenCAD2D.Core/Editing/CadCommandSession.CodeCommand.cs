using System;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// The commands a tool's code runs while its own command stands (AutoCAD's <c>Editor.Command</c>): each argument goes to
    /// the command running or starts one, as AutoLISP's <c>command</c> gives it (<see cref="FeedLispArgument"/>). The tool's
    /// command is put aside meanwhile with its undo step open, so that all of it is one U, and is back when the command run
    /// has ended. A pause parks the command run while the tool's command asks its prompt.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        /// <summary>Gets whether the command running was started inside another the user typed it in, as 'ZOOM is.</summary>
        internal bool IsInsideTransparent => _suspended.Count > 0 && !_suspended.Peek().Silent;

        /// <summary>Says that the tool's command goes on to run commands: what they change joins its undo step.</summary>
        /// <returns>
        /// The tool's command as it runs, which <see cref="FeedCodeCommand"/> goes back to: the run and not its name, since a
        /// tool's command may run itself.
        /// </returns>
        internal CadCommandContext BeginCodeCommands()
        {
            EnsureGroup(Current.Name);
            _lispPrefix = null;

            // The tool's code is at work, not asking: what it asked last, which the command run is put aside over, would else
            // stand again once that has ended and take an answer meant for nobody.
            if (Prompt?.CodeRun is CadCodeRun run && !Prompt.IsWaiting)
            {
                Prompt = CadPrompt.ForWaiting(string.Empty).AskedByCode(run);
            }

            return _context;
        }

        /// <summary>
        /// Gets whether a command the tool ran is still asking: one that stands above the tool's command. Where the tool's
        /// command was itself ended, what runs now is not its to feed or to cancel.
        /// </summary>
        internal bool IsCodeCommandRunning(CadCommandContext tool) =>
            Current != null
            && !ReferenceEquals(_context, tool)
            && _suspended.Any(frame => ReferenceEquals(frame.Context, tool));

        /// <summary>Gets whether the command the tool ran is a tool's command waiting at a question of its code.</summary>
        internal bool IsCodeCommandAsking(CadCommandContext tool) =>
            IsCodeCommandRunning(tool) && Prompt?.IsAskedByCode == true && !Prompt.IsWaiting;

        /// <summary>Gives one argument to the command run, or starts the command it names.</summary>
        /// <param name="tool">The tool's command (<see cref="BeginCodeCommands"/>).</param>
        /// <param name="argument">The argument, as <see cref="FeedLispArgument"/> takes it.</param>
        /// <param name="answersFollow">Whether more arguments follow.</param>
        /// <returns>False where no command runs and the argument starts none; nothing is written then.</returns>
        internal bool FeedCodeCommand(CadCommandContext tool, object argument, bool answersFollow)
        {
            // Its answers come from code: a tool's command run so does not wait in the window's loop, where its code would
            // not so much as start before the arguments are used up.
            using IDisposable program = FeedingMore();

            if (IsCodeCommandRunning(tool))
            {
                FeedLispArgument(argument, answersFollow);
                return true;
            }

            if (!(argument is string name) || name.Length == 0)
            {
                return false;
            }

            var frame = PutAside();
            int mark = _history.Count;
            var previous = _previous;
            FeedLispArgument(argument, answersFollow);

            if (Current != null)
            {
                return true;
            }

            // It started no command, or one that ended at once.
            if (_suspended.Count > 0 && ReferenceEquals(_suspended.Peek(), frame))
            {
                bool ran = !ReferenceEquals(previous, _previous) || Registry.FindVariable(name) != null;
                _suspended.Pop().Restore(this);

                if (!ran && _history.Count > mark)
                {
                    TakeBackHistory(mark, _history.Count - mark);
                }

                Changed();
                return ran;
            }

            return true;
        }

        private Suspended PutAside()
        {
            var frame = new Suspended(this, saveGathering: true) { ForStack = true, Grouped = _grouped };
            _suspended.Push(frame);
            Clear();
            _body = null;
            _context = null;
            Current = null;
            Prompt = null;
            return frame;
        }

        /// <summary>Gets a copy of what the command run asks now, for the tool's command to ask in its place.</summary>
        internal CadPrompt CodeCommandPrompt() => Prompt.Copy().For(Current);

        /// <summary>Puts the command run aside, its prompt kept, and gives the tool's command back.</summary>
        /// <returns>What <see cref="ResumeCodeCommand"/> takes.</returns>
        internal object ParkCodeCommand()
        {
            var parked = new Suspended(this, saveGathering: true) { Grouped = _grouped };
            _suspended.Pop().Restore(this);
            Changed();
            return parked;
        }

        /// <summary>Takes the command parked up again and answers its prompt.</summary>
        /// <param name="parked">What <see cref="ParkCodeCommand"/> gave.</param>
        /// <param name="answer">The answer the tool's command was given; null to leave the command at its prompt.</param>
        internal void ResumeCodeCommand(object parked, CadInput answer)
        {
            var command = (Suspended)parked;
            PutAside();
            command.Restore(this);

            if (answer != null)
            {
                _context.Input = answer;
                Advance();
            }
        }

        /// <summary>Ends the command parked, whose tool's command is over.</summary>
        /// <param name="parked">What <see cref="ParkCodeCommand"/> gave.</param>
        internal void DropCodeCommand(object parked) => ((Suspended)parked).End();

        /// <summary>Cancels what the commands run left asking, as AutoCAD cancels it when the call returns.</summary>
        /// <param name="tool">The tool's command.</param>
        internal void EndCodeCommands(CadCommandContext tool)
        {
            for (int i = 0; i < 16 && IsCodeCommandRunning(tool); i++)
            {
                Escape();
            }

            _lispPrefix = null;
        }
    }
}
