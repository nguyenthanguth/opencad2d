using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The reals of the drawing that hold less than a program set: CENTEREXE and CENTERLTSCALE are kept to six places, as
    /// AutoCAD 2021 saves them, and ANGBASE and CHAMFERD within one turn, so that the files pass AutoCAD's AUDIT. AutoCAD
    /// reads each whole until the drawing is closed (1/3 set reads 0.333333333333333, ANGBASE 100 reads 100). Kept by the
    /// document: U puts another database in place. What writes one of them by another way than the variable (UNITS, CHAMFER,
    /// a tool's <c>Database.Angbase</c>) does it through <see cref="Writing"/>, so that its value is read as it stands.
    /// </summary>
    internal sealed class CadKeptReals
    {
        internal CadKeptReal CenterExe { get; } = new CadKeptReal();

        internal CadKeptReal CenterLtScale { get; } = new CadKeptReal();

        internal CadKeptReal Angbase { get; } = new CadKeptReal();

        internal CadKeptReal Chamferd { get; } = new CadKeptReal();

        /// <summary>
        /// Runs a write that goes by the variables: of ANGBASE, CHAMFERD, CENTEREXE and CENTERLTSCALE, one it changes is read
        /// as the drawing holds it from then on, and not as a program set it when the drawing held the same before.
        /// </summary>
        internal void Writing(CadDocument document, Action write)
        {
            DxfDatabase database = document.Database;
            double angbase = database.Angbase;
            double chamferd = database.Chamferd;
            double exe = database.CenterExe;
            double ltScale = database.CenterLtScale;
            write();

            // Read again: a write may be an edit that puts another database in place.
            database = document.Database;
            Angbase.Written(angbase, database.Angbase);
            Chamferd.Written(chamferd, database.Chamferd);
            CenterExe.Written(exe, database.CenterExe);
            CenterLtScale.Written(ltScale, database.CenterLtScale);
        }
    }

    /// <summary>One of <see cref="CadKeptReals"/>.</summary>
    internal sealed class CadKeptReal
    {
        // By what the drawing held after each, so that U, which puts the drawing's text back, reads what was set then.
        private readonly Dictionary<double, double> _given = new Dictionary<double, double>();

        internal void Keep(double given, double held)
        {
            if (given.Equals(held))
            {
                _given.Remove(held);
            }
            else
            {
                _given[held] = given;
            }
        }

        internal void Written(double was, double now)
        {
            if (!was.Equals(now))
            {
                _given.Remove(now);
            }
        }

        internal double Read(double held) =>
            _given.Count > 0 && _given.TryGetValue(held, out double given) ? given : held;
    }
}
