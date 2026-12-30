using System;
using System.Collections.Generic;
using System.Linq;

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
        // The variables a command sets as its result, which AutoCAD 2021 tells of (the audit of 2026-12-12, the probes of EV-1b and
        // of C79 with vlr-sysvar-reactor): the current layer, colour, linetype, lineweight, text, dimension and multiline styles,
        // the layout, the user coordinate system, the radius and distances of FILLET and CHAMFER, the widths of PLINE and TRACE,
        // the multiline's justification and scale, the text's size and justification, the elevation and thickness, the limits and
        // the insertion base, the toggles of the drawing aids and of what is filled and shown, the settings of HATCH, SKETCH,
        // SPLINE and EXTEND, and the units (-UNITS). The list is in ordinal order of the names.
        // A variable a command only reads, or one AutoCAD does not tell of (LASTPOINT, OFFSETDIST, AREA, TRIMMODE, CHAMMODE,
        // EDGEMODE, PROJMODE, POLYSIDES, CIRCLERAD, DONUTID, INSNAME), is not in the list.
        private static readonly string[] WatchedVariables =
        {
            "ANGBASE",
            "ANGDIR",
            "ATTMODE",
            "AUNITS",
            "AUPREC",
            "CECOLOR",
            "CELTYPE",
            "CELWEIGHT",
            "CHAMFERA",
            "CHAMFERB",
            "CLAYER",
            "CMLJUST",
            "CMLSCALE",
            "CMLSTYLE",
            "DIMLAYER",
            "DIMSTYLE",
            "ELEVATION",
            "FILLETRAD",
            "FILLMODE",
            "GRIDMODE",
            "HPANG",
            "HPDOUBLE",
            "HPNAME",
            "HPSCALE",
            "HPSPACE",
            "INSBASE",
            "LIMCHECK",
            "LIMMAX",
            "LIMMIN",
            "LUNITS",
            "LUPREC",
            "ORTHOMODE",
            "OSMODE",
            "PLINEWID",
            "QTEXTMODE",
            "SKETCHINC",
            "SKPOLY",
            "SKTOLERANCE",
            "SPLKNOTS",
            "SPLMETHOD",
            "TEXTJUSTIFY",
            "TEXTSIZE",
            "TEXTSTYLE",
            "THICKNESS",
            "TILEMODE",
            "TRACEWID",
            "TRIMEXTENDMODE",
            "UCSICON",
            "UCSNAME",
            "WIPEOUTFRAME",
        };

        // The variables each space, or each viewport, has a value of its own for: a switch of the space shown changes what they
        // read without any of them being set, so that a step that switches tells none of them.
        private static readonly string[] SpaceVariables =
        {
            "ELEVATION",
            "INSBASE",
            "LIMCHECK",
            "LIMMAX",
            "LIMMIN",
            "UCSICON",
        };

        // What WatchTake keeps the space shown under, beside the variables: no variable has an empty name.
        private const string SpaceShown = "";

        // The variables told of while a step is watched, in the order they were told; a step reads the list from where it began.
        private readonly List<string> _toldNames = new List<string>();
        private int _watching;

        // Whether two values of a variable are the very same, a point coordinate by coordinate: any change is a change.
        private static bool SameValue(object now, object was) =>
            now is double[] point && was is double[] old ? point.SequenceEqual(old) : Equals(now, was);

        /// <summary>Runs one step of a command body, and tells the variables it changed.</summary>
        private bool MoveNextWatched(IEnumerator<CadPrompt> body)
        {
            Dictionary<string, object> watched = WatchTake(WatchedVariables, out int told);

            try
            {
                return body.MoveNext();
            }
            finally
            {
                if (watched != null)
                {
                    WatchGive(WatchedVariables, watched, told);
                }
            }
        }

        /// <summary>
        /// Runs what a dialog does at OK or Apply and tells each variable whose value it changed, once, in the order of the
        /// names (Options' and Drafting Settings' switches, PTYPE's PDMODE, a dimension style's DIMTXT): as
        /// <see cref="SystemVariableChanging"/> then <see cref="SystemVariableChanged"/>, to reactors, tools, plugins and Remote
        /// alike. A dialog cancelled runs nothing and tells nothing.
        /// </summary>
        /// <param name="change">What OK or Apply does.</param>
        internal void TellingVariables(Action change)
        {
            if (!HasSysVarObservers)
            {
                change();
                return;
            }

            string[] names = Registry
                .Variables.Where(v => !v.IsReadOnly || Array.IndexOf(WatchedVariables, v.Name) >= 0)
                .Select(v => v.Name)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();
            Dictionary<string, object> before = WatchTake(names, out int told);

            try
            {
                change();
            }
            finally
            {
                if (before != null)
                {
                    WatchGive(names, before, told);
                }
            }
        }

        /// <summary>
        /// Reads the watched variables, as AutoLISP's getvar gives them (the number itself, which is not formatted, so that an
        /// angle is compared in radians whatever the angle units are), for a step that is about to run; null where nothing
        /// listens to variables (the usual case, which then costs nothing).
        /// </summary>
        private Dictionary<string, object> WatchTake(string[] names, out int told)
        {
            told = _toldNames.Count;

            if (!HasSysVarObservers)
            {
                return null;
            }

            var taken = new Dictionary<string, object>(names.Length + 1, StringComparer.Ordinal)
            {
                [SpaceShown] = (Document.CurrentSpace, Document.CurrentSpace?.Through),
            };

            foreach (string name in names)
            {
                CadSystemVariable variable = Registry.FindVariableByName(name);

                if (variable != null)
                {
                    taken[name] = variable.ValueForLisp(this);
                }
            }

            _watching++;
            return taken;
        }

        /// <summary>
        /// Tells the variables of <paramref name="names"/> whose value is not what <see cref="WatchTake"/> read, in the order of the list, as
        /// <see cref="SystemVariableChanging"/> then <see cref="SystemVariableChanged"/> for each, once the step has written them:
        /// a handler of the events or of a reactor reads the new value in both; <see cref="CadCodeHost.VariableTold"/> is given the
        /// one it had. A variable the step already told of (SETVAR, its name typed) is left out.
        /// </summary>
        private void WatchGive(string[] names, Dictionary<string, object> before, int told)
        {
            _watching--;
            List<string> already = _toldNames.GetRange(told, _toldNames.Count - told);

            if (_watching == 0)
            {
                _toldNames.Clear();
            }

            // What the step changed is read before any of it is told: a handler that sets a variable of its own has told it itself.
            var changed = new List<(string Name, object Was)>();
            bool switched = !before[SpaceShown].Equals((Document.CurrentSpace, Document.CurrentSpace?.Through));

            foreach (string name in names)
            {
                if (
                    !before.TryGetValue(name, out object was)
                    || already.Contains(name)
                    || (switched && Array.IndexOf(SpaceVariables, name) >= 0)
                )
                {
                    continue;
                }

                CadSystemVariable variable = Registry.FindVariableByName(name);

                if (variable != null && !SameValue(variable.ValueForLisp(this), was))
                {
                    changed.Add((name, was));
                }
            }

            foreach ((string name, object was) in changed)
            {
                RaiseSysVarChanging(name, was);
                RaiseSysVarChanged(name);
            }
        }
    }
}
