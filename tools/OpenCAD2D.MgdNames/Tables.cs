using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace OpenCAD2D.MgdNames
{
    /// <summary>The tables of src/OpenCAD2D.Mgd/Tables: what the generator writes the C# from.</summary>
    internal static class Tables
    {
        // The underlying types an enum can have, with what each holds.
        private static readonly Dictionary<string, (BigInteger Least, BigInteger Most)> Under = new(
            StringComparer.Ordinal
        )
        {
            ["byte"] = (byte.MinValue, byte.MaxValue),
            ["sbyte"] = (sbyte.MinValue, sbyte.MaxValue),
            ["short"] = (short.MinValue, short.MaxValue),
            ["ushort"] = (ushort.MinValue, ushort.MaxValue),
            ["int"] = (int.MinValue, int.MaxValue),
            ["uint"] = (uint.MinValue, uint.MaxValue),
            ["long"] = (long.MinValue, long.MaxValue),
            ["ulong"] = (ulong.MinValue, ulong.MaxValue),
        };

        internal static bool IsName(string text) => Regex.IsMatch(text, @"^[A-Za-z_]\w*$");

        // "Color", or "Name.Inner": a name of a type with what it stands in.
        internal static bool IsDotted(string text) => text.Split('.').All(IsName);

        // The lines of a table that say something, split at the tabs, each with its place for a fault's message.
        internal static IEnumerable<(string[] Cells, string Place)> Rows(string path)
        {
            int number = 0;
            foreach (string line in File.ReadLines(path))
            {
                number++;
                if (line.Length > 0 && line[0] != '#')
                {
                    yield return (
                        line.Split('\t'),
                        Path.GetFileName(path) + ":" + number.ToString(CultureInfo.InvariantCulture)
                    );
                }
            }
        }

        internal static (List<EnumType> Enums, List<(string Name, string Kind)> Holders) Enums(string path)
        {
            var enums = new List<EnumType>();
            var holders = new List<(string, string)>();

            var names = new HashSet<string>(StringComparer.Ordinal);
            var values = new HashSet<string>(StringComparer.Ordinal);

            foreach ((string[] cells, string place) in Rows(path))
            {
                switch (cells[0])
                {
                    case "holder"
                        when cells.Length == 3
                            && IsName(cells[1])
                            && Regex.IsMatch(cells[2], "^((abstract|sealed|static|readonly) )*(class|struct)$"):
                        holders.Add((cells[1], cells[2]));
                        break;
                    case "enum"
                        when cells.Length == 5
                            && IsDotted(cells[1])
                            && Under.ContainsKey(cells[2])
                            && (cells[3] == "Flags" || cells[3] == "-")
                            && cells[4].Length > 0
                            && names.Add(cells[1]):
                        enums.Add(
                            new EnumType(cells[1], cells[2], cells[3] == "Flags", cells[4], new List<EnumValue>())
                        );
                        values.Clear();
                        break;
                    case "v"
                        when enums.Count > 0
                            && (cells.Length == 3 || cells.Length == 4 || (cells.Length == 5 && cells[4] == "obsolete"))
                            && IsName(cells[1])
                            && BigInteger.TryParse(
                                cells[2],
                                NumberStyles.AllowLeadingSign,
                                CultureInfo.InvariantCulture,
                                out BigInteger number
                            )
                            && number >= Under[enums[^1].Under].Least
                            && number <= Under[enums[^1].Under].Most
                            && values.Add(cells[1]):
                        string words = cells.Length > 3 ? cells[3] : string.Empty;
                        enums[^1].Values.Add(new EnumValue(cells[1], cells[2], words, cells.Length == 5));
                        break;
                    default:
                        throw new InvalidDataException(place + " is not a line of an enum table.");
                }
            }

            return (enums, holders);
        }

        internal sealed record EnumType(string Name, string Under, bool Flags, string Summary, List<EnumValue> Values);

        internal sealed record EnumValue(string Name, string Number, string Words, bool Obsolete);
    }
}
