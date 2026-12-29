using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// Groups as a tool holds them, in a <see cref="ResultBuffer"/>, and as the library holds them, the lines of the file:
    /// a point of a tool is three groups of the file (10, 20 and 30), an id is a handle.
    /// </summary>
    internal static class Groups
    {
        // AutoCAD 2021 takes no more bytes in one group.
        private const int ChunkBytes = 127;

        private static bool IsPoint(int code) =>
            code is >= 10 and <= 17 or >= 110 and <= 112 or >= 210 and <= 219 or >= 1010 and <= 1013;

        private static bool IsBytes(int code) => code is >= 310 and <= 319 or 1004;

        private static bool IsId(int code) => code is >= 330 and <= 369 or >= 390 and <= 399;

        private static bool IsReal(int code) =>
            code is >= 38 and <= 59 or >= 140 and <= 149 or >= 460 and <= 469 or >= 1040 and <= 1042;

        /// <summary>
        /// The groups as a tool reads them; null for none.
        /// </summary>
        /// <param name="groups">The groups.</param>
        /// <param name="drawing">The drawing the handles among them are of; null where they stand as words.</param>
        internal static ResultBuffer Read(IReadOnlyList<DxfTypedValue> groups, Database drawing)
        {
            if (groups == null || groups.Count == 0)
            {
                return null;
            }

            var read = new ResultBuffer();

            for (int i = 0; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;
                string text = groups[i].Value;

                if (IsPoint(code))
                {
                    double x = Number(text);
                    double y =
                        i + 1 < groups.Count && groups[i + 1].TypeCode == code + 10 ? Number(groups[++i].Value) : 0.0;
                    double z =
                        i + 1 < groups.Count && groups[i + 1].TypeCode == code + 20 ? Number(groups[++i].Value) : 0.0;
                    read.Add(new TypedValue(code, new Point3d(x, y, z)));
                }
                else if (IsBytes(code))
                {
                    byte[] bytes = Convert.FromHexString(text.Trim());

                    if (bytes.Length > 0)
                    {
                        read.Add(new TypedValue(code, bytes));
                    }
                }
                else if (IsId(code))
                {
                    // A pointer at nothing has no id a ResultBuffer holds.
                    ObjectId id = drawing?.IdOfHandle(text.Trim()) ?? ObjectId.Null;

                    if (!id.IsNull)
                    {
                        read.Add(new TypedValue(code, id));
                    }
                }
                else if (IsReal(code))
                {
                    read.Add(new TypedValue(code, Number(text)));
                }
                else if (code is 5 or 105 or 1005)
                {
                    read.Add(new TypedValue(code, text.Trim()));
                }
                else
                {
                    // A buffer reads the words of a whole number as the type of its code.
                    read.Add(
                        new TypedValue(
                            code,
                            code
                                is 1070
                                    or 1071
                                    or (>= 60 and <= 99)
                                    or (>= 160 and <= 179)
                                    or (>= 270 and <= 299)
                                    or (>= 370 and <= 389)
                                    or (>= 400 and <= 409)
                                    or (>= 420 and <= 429)
                                    or (>= 440 and <= 459)
                                ? text.Trim()
                                : text
                        )
                    );
                }
            }

            return read;
        }

        /// <summary>The groups a tool gives, as the library holds them.</summary>
        /// <param name="data">The values.</param>
        /// <param name="drawing">The drawing the ids among them are to be of; null for one in none yet.</param>
        internal static List<DxfTypedValue> Write(ResultBuffer data, Database drawing)
        {
            var groups = new List<DxfTypedValue>();

            foreach (TypedValue typed in data.AsArray())
            {
                Write(groups, typed, drawing);
            }

            return groups;
        }

        /// <summary>The groups of one value.</summary>
        internal static void Write(List<DxfTypedValue> groups, TypedValue typed, Database drawing)
        {
            int code = typed.TypeCode;

            switch (typed.Value)
            {
                case Point3d point:
                    Add(groups, code, Exact(point.X));
                    Add(groups, code + 10, Exact(point.Y));
                    Add(groups, code + 20, Exact(point.Z));
                    break;
                case Point2d point:
                    Add(groups, code, Exact(point.X));
                    Add(groups, code + 10, Exact(point.Y));
                    break;
                case byte[] bytes:
                    for (int at = 0; at < bytes.Length; at += ChunkBytes)
                    {
                        Add(groups, code, Convert.ToHexString(bytes, at, Math.Min(ChunkBytes, bytes.Length - at)));
                    }

                    break;
                case ObjectId id:
                    if (drawing != null && !ReferenceEquals(id.Database, drawing))
                    {
                        throw new Exception(ErrorStatus.WrongDatabase);
                    }

                    Add(groups, code, id.Handle.ToString());
                    break;
                case double number:
                    Add(groups, code, Exact(number));
                    break;
                case null:
                    Add(groups, code, string.Empty);
                    break;
                default:
                    Add(groups, code, Convert.ToString(typed.Value, CultureInfo.InvariantCulture) ?? string.Empty);
                    break;
            }
        }

        private static void Add(List<DxfTypedValue> groups, int code, string value) =>
            Refusals.Run(() => groups.Add(new DxfTypedValue(code, value)));

        private static string Exact(double number) => number.ToString("R", CultureInfo.InvariantCulture);

        private static double Number(string text) => double.Parse(text.Trim(), CultureInfo.InvariantCulture);
    }
}
