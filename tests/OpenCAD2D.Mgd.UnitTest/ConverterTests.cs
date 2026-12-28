using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// <c>Converter</c> against Measured/Converter.txt, the lines AutoCAD 2021 wrote for the same calls in the same order:
    /// lengths and angles over LUNITS, LUPREC, AUNITS, AUPREC, DIMZIN, ANGBASE, ANGDIR and UNITMODE, and words read back.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ConverterTests : IDisposable
    {
        private readonly Database _db = new Database(true, true);

        public ConverterTests() => HostApplicationServices.WorkingDatabase = _db;

        public void Dispose() => HostApplicationServices.WorkingDatabase = null;

        [Fact]
        public void EveryCallWritesAndReadsAsAutoCadDoes()
        {
            var lines = new List<string>();
            Run(lines.Add);
            string[] theirs = Measured("Converter.txt");
            string[] different = Enumerable
                .Range(0, Math.Max(theirs.Length, lines.Count))
                .Where(i => i >= theirs.Length || i >= lines.Count || Numbers(theirs[i]) != Numbers(lines[i]))
                .Select(i => (i < theirs.Length ? theirs[i] : "-") + "  ours  " + (i < lines.Count ? lines[i] : "-"))
                .ToArray();
            Assert.True(different.Length == 0, different.Length + " differ: " + string.Join("\n", different.Take(10)));
        }

        internal static string[] Measured(string name)
        {
            using Stream stream = typeof(ConverterTests).Assembly.GetManifestResourceStream("Measured." + name);
            return new StreamReader(stream).ReadToEnd().TrimEnd('\n').Split('\n');
        }

        // net48 writes a double with 17 digits where .NET 8 writes the fewest that read back: compared as doubles.
        private static string Numbers(string line) =>
            string.Join(
                ' ',
                line.Split(' ')
                    .Select(w =>
                        w.Length > 12
                        && double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                            ? v.ToString("R", CultureInfo.InvariantCulture)
                            : w
                    )
            );

        private static string T(Func<object> call)
        {
            try
            {
                object value = call();
                return value is double real ? real.ToString("R", CultureInfo.InvariantCulture) : "'" + value + "'";
            }
            catch (Exception e)
            {
                return "!e" + e.ErrorStatus;
            }
        }

        private void Set(string name, object value)
        {
            DxfDatabase drawing = _db.Drawing;

            switch (name)
            {
                case "LUNITS":
                    drawing.Lunits = (int)value;
                    break;
                case "LUPREC":
                    drawing.Luprec = (int)value;
                    break;
                case "AUNITS":
                    drawing.Aunits = (int)value;
                    break;
                case "AUPREC":
                    drawing.Auprec = (int)value;
                    break;
                case "DIMZIN":
                    drawing.Dimzin = (int)value;
                    break;
                case "UNITMODE":
                    drawing.Unitmode = (int)value;
                    break;
                case "ANGBASE":
                    drawing.Angbase = (double)value;
                    break;
                default:
                    drawing.Angdir = (int)value != 0;
                    break;
            }
        }

        private void Run(Action<string> log)
        {
            double[] lengths = { 0, 0.5, 15.5, -1234.56789, 1e-7, 123456789.125, 12, 11.999999 };
            foreach (int lunits in new[] { 1, 2, 3, 4, 5 })
            foreach (int luprec in new[] { 0, 2, 4, 8 })
            foreach (int dimzin in new[] { 0, 1, 4, 8, 12 })
            {
                Set("LUNITS", lunits);
                Set("LUPREC", luprec);
                Set("DIMZIN", dimzin);
                var s = "D " + lunits + " " + luprec + " " + dimzin;
                foreach (var v in lengths)
                    s += " |" + T(() => Converter.DistanceToString(v));
                log(s);
            }
            Set("LUNITS", 4);
            Set("LUPREC", 4);
            Set("DIMZIN", 0);
            Set("UNITMODE", 1);
            log(
                "U1 |"
                    + T(() => Converter.DistanceToString(18.5))
                    + " |"
                    + T(() => Converter.DistanceToString(-30.25))
                    + " |"
                    + T(() => Converter.DistanceToString(18.5, DistanceUnitFormat.Engineering, 2))
            );
            Set("AUNITS", 4);
            Set("AUPREC", 4);
            log("U2 |" + T(() => Converter.AngleToString(0.5)) + " |" + T(() => Converter.RawAngleToString(0.5)));
            Set("UNITMODE", 0);
            Set("LUNITS", 2);
            Set("LUPREC", 4);
            Set("DIMZIN", 0);

            double[] angles = { 0, 0.5, -1, 3.9269908169872414, 10, 6.283185307179586, 1.5707963267948966, -0.00001 };
            foreach (int aunits in new[] { 0, 1, 2, 3, 4 })
            foreach (int auprec in new[] { 0, 2, 4, 6 })
            foreach (int dimzin in new[] { 0, 8 })
            {
                Set("AUNITS", aunits);
                Set("AUPREC", auprec);
                Set("DIMZIN", dimzin);
                var s = "A " + aunits + " " + auprec + " " + dimzin;
                foreach (var v in angles)
                    s += " |" + T(() => Converter.AngleToString(v));
                log(s);
                var r = "R " + aunits + " " + auprec + " " + dimzin;
                foreach (var v in angles)
                    r += " |" + T(() => Converter.RawAngleToString(v));
                log(r);
            }
            Set("DIMZIN", 0);
            Set("AUPREC", 2);
            foreach (double angbase in new[] { 0.0, 1.5707963267948966, 0.7 })
            foreach (int angdir in new[] { 0, 1 })
            {
                Set("ANGBASE", angbase);
                Set("ANGDIR", angdir);
                foreach (int aunits in new[] { 0, 4 })
                {
                    Set("AUNITS", aunits);
                    var s = "B " + angbase.ToString("R", CultureInfo.InvariantCulture) + " " + angdir + " " + aunits;
                    foreach (var v in new[] { 0.0, 0.5, -1.0 })
                        s +=
                            " |"
                            + T(() => Converter.AngleToString(v))
                            + " |"
                            + T(() => Converter.RawAngleToString(v))
                            + " |"
                            + T(() => Converter.AngleToString(v, AngularUnitFormat.Degrees, 1))
                            + " |"
                            + T(() => Converter.RawAngleToString(v, AngularUnitFormat.Degrees, 1));
                    s +=
                        " |to "
                        + T(() => Converter.StringToAngle("30"))
                        + " "
                        + T(() => Converter.StringToRawAngle("30"))
                        + " "
                        + T(() => Converter.StringToAngle("N45dE"))
                        + " "
                        + T(() => Converter.StringToRawAngle("N45dE"))
                        + " "
                        + T(() => Converter.StringToAngle("30", AngularUnitFormat.Degrees))
                        + " "
                        + T(() => Converter.StringToRawAngle("30", AngularUnitFormat.Degrees))
                        + " "
                        + T(() => Converter.StringToAngle("-30"))
                        + " "
                        + T(() => Converter.StringToAngle("400"));
                    log(s);
                }
            }
            Set("ANGBASE", 0.0);
            Set("ANGDIR", 0);
            Set("AUNITS", 1);
            Set("AUPREC", 4);
            Set("LUNITS", 3);
            Set("LUPREC", 3);
            Set("DIMZIN", 8);

            foreach (int f in new[] { -1, 1, 2, 3, 4 })
            foreach (int p in new[] { -1, 0, 3, 8, 9, 20 })
            {
                log(
                    "ED "
                        + f
                        + " "
                        + p
                        + " |"
                        + T(() => Converter.DistanceToString(15.5, (DistanceUnitFormat)f, p))
                        + " |"
                        + T(() => Converter.DistanceToString(-1234.56789, (DistanceUnitFormat)f, p))
                );
                if (p != 20)
                    log(
                        "EA "
                            + f
                            + " "
                            + p
                            + " |"
                            + T(() => Converter.AngleToString(0.5, (AngularUnitFormat)(f - (f > 0 ? 1 : 0)), p))
                            + " |"
                            + T(() => Converter.RawAngleToString(-1, (AngularUnitFormat)(f - (f > 0 ? 1 : 0)), p))
                    );
            }

            string[] texts =
            {
                "1.5",
                "-1.5",
                "1.5E+01",
                "1/2",
                "6 1/2",
                "6-1/2",
                "1'",
                "1'6\"",
                "1'-6 1/2\"",
                "18\"",
                "",
                " 3 ",
                "abc",
                "1,5",
                "3x",
                "+2",
                ".5",
                "1e400",
                "nan",
                "45d",
                "45d30'15\"",
                "50g",
                "0.7854r",
                "N45d0'E",
                "S45dW",
                "N",
                "E",
                "-90",
                "450",
                "N100dE",
                null,
            };
            foreach (var t in texts)
            {
                foreach (int f in new[] { -1, 1, 2, 3, 4, 5 })
                    log("SD " + t + " " + f + " " + T(() => Converter.StringToDistance(t, (DistanceUnitFormat)f)));
                foreach (int f in new[] { -1, 0, 1, 2, 3, 4 })
                    log(
                        "SA "
                            + t
                            + " "
                            + f
                            + " "
                            + T(() => Converter.StringToAngle(t, (AngularUnitFormat)f))
                            + " raw "
                            + T(() => Converter.StringToRawAngle(t, (AngularUnitFormat)f))
                    );
                log(
                    "SX "
                        + t
                        + " "
                        + T(() => Converter.StringToDistance(t))
                        + " "
                        + T(() => Converter.StringToAngle(t))
                        + " "
                        + T(() => Converter.StringToRawAngle(t))
                );
            }
            log(
                "cur "
                    + T(() => Converter.DistanceToString(1.25, DistanceUnitFormat.Current, -1))
                    + " "
                    + T(() => Converter.AngleToString(1.25, AngularUnitFormat.Current, -1))
            );
        }
    }
}
