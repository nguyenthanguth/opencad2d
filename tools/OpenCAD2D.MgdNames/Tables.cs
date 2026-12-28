using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace OpenCAD2D.MgdNames
{
    /// <summary>The tables of src/OpenCAD2D.Mgd/Tables: what the generator writes the C# from.</summary>
    internal static class Tables
    {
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

            foreach ((string[] cells, string place) in Rows(path))
            {
                switch (cells[0])
                {
                    case "holder" when cells.Length == 3:
                        holders.Add((cells[1], cells[2]));
                        break;
                    case "enum" when cells.Length == 5 && cells[4].Length > 0:
                        enums.Add(
                            new EnumType(cells[1], cells[2], cells[3] == "Flags", cells[4], new List<EnumValue>())
                        );
                        break;
                    case "v" when cells.Length >= 3 && enums.Count > 0:
                        string words = cells.Length > 3 ? cells[3] : string.Empty;
                        enums[^1].Values.Add(new EnumValue(cells[1], cells[2], words, cells.Contains("obsolete")));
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
