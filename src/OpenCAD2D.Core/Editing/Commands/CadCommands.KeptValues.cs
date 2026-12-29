using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>The values commands leave for their next run that U takes back and REDO puts back, as AutoCAD 2021's.</summary>
    internal static partial class CadCommands
    {
        // CIRCLERAD, POLYSIDES, DONUTID, DONUTOD and OFFSETDIST. LASTPOINT is not here: AutoCAD does not undo it.
        private static readonly string[] UndoneKeys =
        {
            "circle",
            "polygon.sides",
            DonutInsideKey,
            DonutOutsideKey,
            "offset.distance",
        };

        /// <summary>
        /// What those values, INSNAME, HPNAME, HPSCALE and HPANG are as a command starts, and the end and the way of what was
        /// drawn last.
        /// </summary>
        internal static KeptValues TakeKeptValues(CadCommandSession session) =>
            new KeptValues(
                UndoneKeys.Select(k => session.Remembered.TryGetValue(k, out double v) ? v : (double?)null).ToArray(),
                session.LastBlock,
                new HatchFill(session.Document.HatchSettings),
                session.Document.HatchSettings.Scale,
                session.Document.HatchSettings.Angle,
                session.Document.HatchSettings.AngleSet,
                KeepLastDrawn(session)
            );

        /// <summary>
        /// Records in a command's undo step each of those values it changed, so that a circle of radius 7 undone offers again
        /// the radius offered before it.
        /// </summary>
        internal static void KeepKeptValues(CadCommandContext c, KeptValues before)
        {
            KeptValues after = TakeKeptValues(c.Session);
            CadCommandSession session = c.Session;
            CadDocument document = c.Document;

            for (int i = 0; i < UndoneKeys.Length; i++)
            {
                string key = UndoneKeys[i];
                Keep(key, before.Remembered[i], after.Remembered[i], v =>
                {
                    if (v.HasValue)
                    {
                        session.Remembered[key] = v.Value;
                    }
                    else
                    {
                        session.Remembered.Remove(key);
                    }
                });
            }

            Keep("INSNAME", before.Block, after.Block, v => session.LastBlock = v);

            // HPNAME is the pattern's name, SOLID or _USER: a gradient leaves it, and the fill kind goes back with it.
            if (!before.Fill.SameName(after.Fill))
            {
                Keep("HPNAME", before.Fill, after.Fill, v => v.PutInto(document.HatchSettings));
            }

            Keep("HPSCALE", before.HatchScale, after.HatchScale, v => document.HatchSettings.Scale = v);
            // The radians a program set go back with the angle, so that HPANG reads them again.
            Keep("HPANG", before.HatchAngle, after.HatchAngle, v =>
                document.HatchSettings.PutAngle(
                    v,
                    v.Equals(before.HatchAngle) ? before.HatchAngleSet : after.HatchAngleSet
                )
            );

            // Where the next LINE and ARC go on from, and LASTANGLE: AutoCAD 2021 puts them back after a LINE, an ARC and a 3DPOLY,
            // and leaves them after a PLINE.
            if (c.Command.Name != "PLINE" && !SameDrawn(before.Drawn, after.Drawn))
            {
                CadSystemVariable.StoreMemory(
                    c,
                    "draw.last",
                    DrawnEnd(before.Drawn),
                    DrawnEnd(after.Drawn),
                    () => PutBackLastDrawn(session, after.Drawn),
                    () => PutBackLastDrawn(session, before.Drawn),
                    marksModified: false
                );
            }

            void Keep<T>(string record, T was, T now, Action<T> put)
            {
                if (!Equals(was, now))
                {
                    CadSystemVariable.StoreMemory(
                        c,
                        record,
                        Convert.ToString(was, CultureInfo.InvariantCulture),
                        Convert.ToString(now, CultureInfo.InvariantCulture),
                        () => put(now),
                        () => put(was),
                        marksModified: false
                    );
                }
            }
        }

        private static bool SameDrawn(Dictionary<string, double> was, Dictionary<string, double> now) =>
            was.Count == now.Count && LastDrawnKeys.All(k => !was.TryGetValue(k, out double v) || v.Equals(now[k]));

        // The end kept, for the undo record: "10,0", and nothing where none was drawn.
        private static string DrawnEnd(Dictionary<string, double> drawn) =>
            drawn.TryGetValue("draw.last.x", out double x) && drawn.TryGetValue("draw.last.y", out double y)
                ? x.ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture)
                : string.Empty;

        /// <summary>The values <see cref="TakeKeptValues"/> read.</summary>
        internal sealed class KeptValues
        {
            public KeptValues(
                double?[] remembered,
                string block,
                HatchFill fill,
                double hatchScale,
                double hatchAngle,
                double? hatchAngleSet,
                Dictionary<string, double> drawn
            )
            {
                Remembered = remembered;
                Block = block;
                Fill = fill;
                HatchScale = hatchScale;
                HatchAngle = hatchAngle;
                HatchAngleSet = hatchAngleSet;
                Drawn = drawn;
            }

            public double?[] Remembered { get; }
            public string Block { get; }
            public HatchFill Fill { get; }
            public double HatchScale { get; }
            public double HatchAngle { get; }
            public double? HatchAngleSet { get; }
            public Dictionary<string, double> Drawn { get; }
        }

        /// <summary>The fill HPNAME names: the kind, the pattern and its file.</summary>
        internal sealed class HatchFill
        {
            private readonly CadHatchType _type;
            private readonly CadHatchType _patternType;
            private readonly string _name;
            private readonly string _file;

            public HatchFill(CadHatchSettings settings)
            {
                _type = settings.Type;
                _patternType = settings.PatternType;
                _name = settings.PatternName;
                _file = settings.PatternFile;
            }

            public bool SameName(HatchFill other) =>
                _patternType == other._patternType
                && string.Equals(_name, other._name, StringComparison.Ordinal)
                && string.Equals(_file, other._file, StringComparison.Ordinal);

            public void PutInto(CadHatchSettings settings) =>
                settings.RestoreFillChoice(_type, _patternType, _name, _file, settings.GradientName);

            public override string ToString() =>
                _patternType == CadHatchType.Solid ? "SOLID"
                : _patternType == CadHatchType.UserDefined ? "_USER"
                : _name;
        }
    }
}
