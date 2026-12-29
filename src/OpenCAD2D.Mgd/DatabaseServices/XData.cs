using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>What extended data may hold, as AutoCAD 2021 takes it.</summary>
    internal static class XDataGroups
    {
        /// <summary>The room an object has for extended data, in AutoCAD's units.</summary>
        internal const long Room = 16383;

        /// <summary>The groups a tool gives, as the library holds them.</summary>
        internal static List<DxfTypedValue> Write(ResultBuffer data)
        {
            var groups = new List<DxfTypedValue>();

            foreach (TypedValue typed in data.AsArray())
            {
                // AutoCAD 2021: data that begins with no application's name, then a code that is not of extended data.
                if (groups.Count == 0 && typed.TypeCode != 1001)
                {
                    throw new Exception(ErrorStatus.BadDxfSequence);
                }

                if (typed.TypeCode < 1000 || typed.TypeCode > 1071)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Groups.Write(groups, typed, null);
            }

            return groups;
        }

        /// <summary>
        /// What an object would hold after it is given these groups: those of the applications not named stay, so the room
        /// is that of them all.
        /// </summary>
        internal static long SizeWith(IEnumerable<DxfTypedValue> held, List<DxfTypedValue> given)
        {
            var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfTypedValue group in given)
            {
                if (group.TypeCode == 1001)
                {
                    named.Add(group.Value);
                }
            }

            var stays = new List<DxfTypedValue>();
            bool replaced = false;

            foreach (DxfTypedValue group in held ?? Array.Empty<DxfTypedValue>())
            {
                if (group.TypeCode == 1001)
                {
                    replaced = named.Contains(group.Value);
                }

                if (!replaced)
                {
                    stays.Add(group);
                }
            }

            return Size(stays) + Size(given);
        }

        /// <summary>The units the data takes, as AutoCAD 2021 counts them.</summary>
        internal static long Size(IEnumerable<DxfTypedValue> groups)
        {
            long size = 0;

            foreach (DxfTypedValue group in groups)
            {
                size += group.TypeCode switch
                {
                    1000 => (2L * group.Value.Length) + 3,
                    1001 or 1003 or 1070 => 3,
                    1002 => 2,
                    1004 => ((group.Value.Length + 1L) / 2) + 2,
                    1005 or >= 1010 and <= 1013 or >= 1040 and <= 1042 => 9,
                    >= 1020 and <= 1033 => 8,
                    1071 => 5,
                    _ => 0,
                };
            }

            return size;
        }
    }
}
