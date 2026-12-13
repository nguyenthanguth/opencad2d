using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenCAD2D
{
    /// <summary>
    /// The system variables a command changes by itself: <c>-LAYER Set</c> makes CLAYER another layer, <c>FILLET</c> Radius sets
    /// FILLETRAD, <c>-LAYOUT Set</c> from a layout to the model sets TILEMODE. AutoCAD 2021 raises <c>SystemVariableChanging</c> and
    /// <c>SystemVariableChanged</c> (<c>vlr-sysVarWillChange</c>, <c>vlr-sysVarChanged</c>) for them too, so the session reads the
    /// variables it watches around each step of a command and tells those whose value is not what it was.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        // The variables a command sets as its result, which AutoCAD 2021 tells of (the audit of 2026-12-12 and the probes of EV-1b):
        // the current layer, colour, linetype and text style, the dimension style, the layout, the user coordinate system, the radius
        // and distances of FILLET and CHAMFER, the polyline width, the multiline's justification and scale, the text's size and
        // justification, the toggles of the drawing aids, the hatch settings and the units (-UNITS). The list is in ordinal order of the names.
        // A variable a command only reads, or one AutoCAD
        // does not tell of (LASTPOINT, OFFSETDIST, AREA), is not in the list.
        private static readonly string[] WatchedVariables =
        {
            "ANGBASE",
            "ANGDIR",
            "AUNITS",
            "AUPREC",
            "CECOLOR",
            "CELTYPE",
            "CHAMFERA",
            "CHAMFERB",
            "CLAYER",
            "CMLJUST",
            "CMLSCALE",
            "DIMSTYLE",
            "FILLETRAD",
            "GRIDMODE",
            "HPANG",
            "HPDOUBLE",
            "HPNAME",
            "HPSCALE",
            "HPSPACE",
            "LUNITS",
            "LUPREC",
            "ORTHOMODE",
            "OSMODE",
            "PLINEWID",
            "TEXTJUSTIFY",
            "TEXTSIZE",
            "TEXTSTYLE",
            "TILEMODE",
            "UCSNAME",
        };

        // The angles of the list are compared by the number they hold, in radians, and not by the text they are shown as: the text follows
        // the angle units, so that -UNITS to radians would make every angle seem to change.
        private static readonly string[] AngleVariables = { "ANGBASE", "HPANG" };

        // The variables told of while a step is watched, in the order they were told; a step reads the list from where it began.
        private readonly List<string> _toldNames = new List<string>();
        private int _watching;

        /// <summary>The value of a watched variable as text, to compare: what it is edited as, and for an angle the number of radians it holds.</summary>
        private string WatchedText(CadSystemVariable variable)
        {
            if (Array.IndexOf(AngleVariables, variable.Name) >= 0)
            {
                double[] numbers = variable.GetNumbers(this);

                if (numbers != null && numbers.Length > 0)
                {
                    return numbers[0].ToString("R", CultureInfo.InvariantCulture);
                }
            }

            return variable.GetEditText(this, variable.GetValue(this));
        }

        /// <summary>Runs one step of a command body, and tells the variables it changed.</summary>
        private bool MoveNextWatched(IEnumerator<CadPrompt> body)
        {
            Dictionary<string, string> watched = WatchTake(out int told);

            try
            {
                return body.MoveNext();
            }
            finally
            {
                if (watched != null)
                {
                    WatchGive(watched, told);
                }
            }
        }

        /// <summary>
        /// Reads the watched variables, as the text they are edited as, for a step that is about to run; null where nothing listens
        /// to variables (the usual case, which then costs nothing).
        /// </summary>
        private Dictionary<string, string> WatchTake(out int told)
        {
            told = _toldNames.Count;

            if (!HasSysVarObservers)
            {
                return null;
            }

            var taken = new Dictionary<string, string>(WatchedVariables.Length, StringComparer.Ordinal);

            foreach (string name in WatchedVariables)
            {
                CadSystemVariable variable = Registry.FindVariableByName(name);

                if (variable != null)
                {
                    taken[name] = WatchedText(variable);
                }
            }

            _watching++;
            return taken;
        }

        /// <summary>
        /// Tells the watched variables whose value is not what <see cref="WatchTake"/> read, in the order of the list, as
        /// <see cref="SystemVariableChanging"/> then <see cref="SystemVariableChanged"/> for each, once the step has written them:
        /// a handler reads the new value in both. A variable the step already told of (SETVAR, its name typed) is left out.
        /// </summary>
        private void WatchGive(Dictionary<string, string> before, int told)
        {
            _watching--;
            List<string> already = _toldNames.GetRange(told, _toldNames.Count - told);

            if (_watching == 0)
            {
                _toldNames.Clear();
            }

            foreach (string name in WatchedVariables)
            {
                if (!before.TryGetValue(name, out string was) || already.Contains(name))
                {
                    continue;
                }

                CadSystemVariable variable = Registry.FindVariableByName(name);

                if (variable != null && !string.Equals(WatchedText(variable), was, StringComparison.Ordinal))
                {
                    RaiseSysVarChanging(name);
                    RaiseSysVarChanged(name);
                }
            }
        }
    }
}
