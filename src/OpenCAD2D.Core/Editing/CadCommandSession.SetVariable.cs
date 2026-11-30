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
        /// <returns>Null where the value was taken or kept; else the last line SETVAR wrote.</returns>
        internal string SetVariableFromText(CadSystemVariable variable, string text)
        {
            if (IsRunning)
            {
                return Current.Name + " is running.";
            }

            if (_lispText != null)
            {
                return "A line of AutoLISP is waiting for its closing parenthesis.";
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

                    // Asked again after a refusal, or refused where the prompt stays: SETVAR's sentence is the last line it wrote.
                    if (IsRunning)
                    {
                        refused =
                            lines.Count > 0
                                ? lines[lines.Count - 1]
                                : "Cannot set " + variable.Name + " to that value.";
                        EscapeAll();
                        return refused;
                    }
                }

                // A command that ended with a line written said why it set nothing, as a variable read only says its value.
                return lines.Count > 0 ? lines[lines.Count - 1] : null;
            }
            finally
            {
                _setVariableCarrier = null;
                _captured = capturing;
                _refeeding = refeeding;
                LastOutcome = outcome;
            }
        }
    }
}
