using System.Collections.Generic;

namespace OpenCAD2D
{
    /// <summary>
    /// SETVAR run for a window: the value of a system variable typed in a box is given to the variable's own prompt as it would
    /// be at the command line, with nothing written to the history.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // The lines written while a value is set for a window, which are taken as its answer and not written; null at other times.
        private List<string> _captured;

        // The command SetVariableFromText runs SETVAR's prompts in, which the command reactors are not told of.
        private CadCommand _setVariableCarrier;

        /// <summary>Gets whether a line of AutoLISP waits for its closing parenthesis, which a value set for a window would end.</summary>
        internal bool IsAwaitingLisp => _lispText != null;

        /// <summary>Gets whether <see cref="SetVariableFromText"/> is capturing lines written by SETVAR to detect refusals.</summary>
        internal bool IsCapturingVariable => _captured != null;

        /// <summary>Gets whether <paramref name="context"/> belongs to the command currently running on this session (false for AutoLISP <c>setvar</c>).</summary>
        internal bool IsActiveContext(CadCommandContext context) => ReferenceEquals(_context, context);

        /// <summary>
        /// Runs SETVAR for <paramref name="variable"/> with <paramref name="text"/> typed at its prompt, as the command line would
        /// take it, and says what SETVAR said if it refused it. The command is the one SETVAR runs (its prompt, its refusals, its
        /// undo step named SETVAR, the reactors' sysVarWillChange and sysVarChanged), but it is not echoed to the history, is not
        /// the command Enter repeats, leaves the last variable named and the last outcome as they were, and keeps no answer for
        /// Recent Input. A value refused leaves the variable as it was and ends the command as Esc would. Where text is empty, as
        /// Enter at the prompt, the value is kept.
        /// </summary>
        /// <param name="variable">The variable.</param>
        /// <param name="text">The text typed.</param>
        /// <returns>Null where the value was taken or kept; else the last refusal line SETVAR wrote (skipping a trailing <c>*Invalid*</c> line where a reason precedes it).</returns>
        internal string SetVariableFromText(CadSystemVariable variable, string text)
        {
            if (IsRunning)
            {
                return CadTexts.Format("cmd.set-variable.is-running", Current.Name);
            }

            if (_lispText != null)
            {
                return CadTexts.Get("cmd.set-variable.a-line-of-autolisp-is-waiting");
            }

            if (string.IsNullOrWhiteSpace(text) && !variable.IsReadOnly)
            {
                return null;
            }

            var lines = new List<string>();
            List<string> capturing = _captured;
            bool refeeding = _refeeding;
            CadCommandOutcome? outcome = LastOutcome;
            _captured = lines;
            _refeeding = true;

            try
            {
                string refused = null;
                _setVariableCarrier = new CadCommand("SETVAR", c => variable.Ask(c));
                Begin(_setVariableCarrier);

                if (IsRunning)
                {
                    Feed(text);

                    // Asked again after a refusal, or refused where the prompt stays: SETVAR's sentence is the last refusal line it wrote.
                    if (IsRunning)
                    {
                        refused = LastRefusalLine(lines) ?? CadTexts.Format("cmd.common.cannot-set", variable.Name);
                        EndCommands(CadEndReason.Cancel);
                        return refused;
                    }
                }

                // A command that ended with a line written said why it set nothing, as a variable read only says its value.
                return LastRefusalLine(lines);
            }
            finally
            {
                _setVariableCarrier = null;
                _captured = capturing;
                _refeeding = refeeding;
                LastOutcome = outcome;
            }
        }

        private static string LastRefusalLine(List<string> lines)
        {
            if (lines.Count == 0)
            {
                return null;
            }

            int last = lines.Count - 1;

            if (last > 0 && string.Equals(lines[last], "*Invalid*", System.StringComparison.Ordinal))
            {
                return lines[last - 1];
            }

            return lines[last];
        }
    }
}
