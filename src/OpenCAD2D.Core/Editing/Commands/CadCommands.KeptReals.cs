using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace OpenCAD2D
{
    /// <summary>
    /// The reals of the drawing that hold less than a program set: CENTEREXE and CENTERLTSCALE are kept to six places, as
    /// AutoCAD 2021 saves them, and ANGBASE and CHAMFERD within one turn, so that the files pass AutoCAD's AUDIT. AutoCAD
    /// reads each whole until the drawing is closed (1/3 set reads 0.333333333333333, ANGBASE 100 reads 100). Kept by the
    /// document: U puts another database in place.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly ConditionalWeakTable<CadDocument, KeptReals> RealsKept =
            new ConditionalWeakTable<CadDocument, KeptReals>();

        private static KeptReals KeptRealsOf(CadDocument document) =>
            RealsKept.GetValue(document, _ => new KeptReals());

        private sealed class KeptReals
        {
            internal readonly KeptReal CenterExe = new KeptReal();
            internal readonly KeptReal CenterLtScale = new KeptReal();
            internal readonly KeptReal Angbase = new KeptReal();
            internal readonly KeptReal Chamferd = new KeptReal();
        }

        private sealed class KeptReal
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

            internal double Read(double held) => _given.TryGetValue(held, out double given) ? given : held;
        }
    }
}
