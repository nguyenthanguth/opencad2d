using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The groups of an entity as AutoLISP's <c>entget</c> gives them and <c>entmod</c> and <c>entmake</c> take them: the
    /// text of a DXF group read as the value its code says (a string, a whole number, a real, a point as a list of its
    /// coordinates, an entity name for a pointer), in the order AutoCAD's lists have, with the groups AutoCAD's list holds
    /// where the presenter's record gives none (the extrusion 210, the defaults of a text, the widths of a polyline's
    /// vertices), and the way back to the text of a record. A group is a code and a value: a <see cref="string"/>, an
    /// <see cref="int"/>, a <see cref="double"/>, a <c>double[]</c> of two or three coordinates or a <see cref="LispEntityName"/>.
    /// </summary>
    internal static class LispEntityData
    {
        private static readonly double[] Up = { 0.0, 0.0, 1.0 };
        private static readonly double[] Zero = { 0.0, 0.0, 0.0 };

        /// <summary>One group of a list: the code and its value.</summary>
        internal static KeyValuePair<int, object> Pair(int code, object value) =>
            new KeyValuePair<int, object>(code, value);

        #region What a code holds

        private enum Kind
        {
            Text,
            Whole,
            Real,
            Pointer,
        }

        private static Kind KindOf(int code)
        {
            if (code <= 9)
            {
                return Kind.Text;
            }

            if (code <= 59)
            {
                return Kind.Real;
            }

            if (code <= 99)
            {
                return Kind.Whole;
            }

            if (code <= 109)
            {
                return Kind.Text;
            }

            if (code <= 159)
            {
                return Kind.Real;
            }

            if (code <= 179)
            {
                return Kind.Whole;
            }

            if (code >= 210 && code <= 239)
            {
                return Kind.Real;
            }

            if (code >= 270 && code <= 299)
            {
                return Kind.Whole;
            }

            if (code >= 300 && code <= 319)
            {
                return Kind.Text;
            }

            if (code >= 320 && code <= 329)
            {
                return Kind.Text;
            }

            if (code >= 330 && code <= 369)
            {
                return Kind.Pointer;
            }

            if (code >= 370 && code <= 389)
            {
                return Kind.Whole;
            }

            if (code >= 390 && code <= 399)
            {
                return Kind.Pointer;
            }

            if (code >= 400 && code <= 409)
            {
                return Kind.Whole;
            }

            if (code >= 410 && code <= 419)
            {
                return Kind.Text;
            }

            if (code >= 420 && code <= 429)
            {
                return Kind.Whole;
            }

            if (code >= 430 && code <= 439)
            {
                return Kind.Text;
            }

            if (code >= 440 && code <= 459)
            {
                return Kind.Whole;
            }

            if (code >= 460 && code <= 469)
            {
                return Kind.Real;
            }

            if (code >= 470 && code <= 479)
            {
                return Kind.Text;
            }

            if (code == 480 || code == 481)
            {
                return Kind.Pointer;
            }

            if (code >= 1010 && code <= 1059)
            {
                return Kind.Real;
            }

            return code >= 1060 && code <= 1071 ? Kind.Whole : Kind.Text;
        }

        /// <summary>Whether a code is the first coordinate of a point: 10 to 18, 110 to 112, 210 and 1010 to 1013.</summary>
        internal static bool IsPointStart(int code) =>
            (code >= 10 && code <= 18) || (code >= 110 && code <= 112) || code == 210 || (code >= 1010 && code <= 1013);

        /// <summary>Whether a code can hold the words of a text in some record: 1, 3 and 300 to 309. Whether it does is <see cref="IsText"/>.</summary>
        private static bool MayHoldText(int code) => code == 1 || code == 3 || (code >= 300 && code <= 309);

        /// <summary>
        /// Whether a group of a record holds the words of a text, which a file writes in caret form (<c>a^Jb</c> for a line break, a
        /// tab <c>^I</c>, a caret as <c>^</c> and a space) and AutoCAD's list gives back as the characters: group 1 of a TEXT and a
        /// TOLERANCE, groups 1 and 2 of an ATTRIB, groups 1, 2 and 3 of an ATTDEF, groups 1 and 3 of an MTEXT, group 304 of a
        /// MULTILEADER, groups 1, 3 and 300 to 309 of an XRECORD, the lines of a REGION's solid (1 and 3), and the strings of
        /// extended data (<paramref name="type"/> empty, group 1000). Groups 1 and 3 of the other records hold names and paths
        /// (an IMAGEDEF's file, a DIMENSION's style, a font file), which are kept as they are.
        /// </summary>
        private static bool IsText(string type, int code)
        {
            switch (type)
            {
                case "":
                    return code == 1000;
                case "XRECORD":
                    return MayHoldText(code);
                case "MTEXT":
                    return code == 1 || code == 3;
                case "ATTDEF":
                    return code == 1 || code == 2 || code == 3;
                case "ATTRIB":
                    return code == 1 || code == 2;
                case "MULTILEADER":
                    return code == 304;
                case "TEXT":
                case "TOLERANCE":
                    return code == 1;
                case "REGION":
                case "BODY":
                case "3DSOLID":
                    return code == 1 || code == 3;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Whether the value of a group can be written to a record of a type as it is: a real that is a number, a string with no
        /// control character unless the group holds a text (which is written in caret form).
        /// </summary>
        internal static bool IsStorable(string type, int code, object value)
        {
            switch (value)
            {
                case double real:
                    return IsFinite(real);
                case double[] point:
                    return Array.TrueForAll(point, IsFinite);
                case string text:
                    return IsText(type ?? string.Empty, code) || !HasControl(text);
                default:
                    return true;
            }
        }

        /// <summary>Whether every group of a list can be written to a record of a type as it is (<see cref="IsStorable"/>).</summary>
        internal static bool CanWrite(string type, IEnumerable<KeyValuePair<int, object>> pairs)
        {
            foreach (KeyValuePair<int, object> pair in pairs)
            {
                if (pair.Key >= 0 && !IsStorable(type, pair.Key, pair.Value))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Whether a text has a control character, which no group that is not text can hold in one line of a file.</summary>
        private static bool HasControl(string text)
        {
            foreach (char c in text)
            {
                if (c < ' ')
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether the angles of a type, its groups 50 to 58, are written in degrees by the file and given in radians by
        /// <c>entget</c> / <c>tblsearch</c> / <c>tblnext</c>: ARC, HATCH, TEXT, MTEXT, ATTRIB, ATTDEF, INSERT, DIMENSION,
        /// POINT, VERTEX, VIEWPORT, VIEW, VPORT and MLINESTYLE.
        /// </summary>
        internal static bool HasAngles(string type)
        {
            switch (type)
            {
                case "ARC":
                case "HATCH":
                case "TEXT":
                case "MTEXT":
                case "ATTRIB":
                case "ATTDEF":
                case "INSERT":
                case "DIMENSION":
                case "POINT":
                case "VERTEX":
                case "VIEWPORT":
                case "VIEW":
                case "VPORT":
                case "MLINESTYLE":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Whether a point group of a table record is stored as 2D in DXF and <c>tblsearch</c>/<c>tblnext</c>, and returned as 3D by <c>entget</c>.</summary>
        internal static bool IsTable2DPoint(string type, int code) =>
            (type == "VIEW" && code == 10) || (type == "VPORT" && code >= 10 && code <= 15);

        // The clip boundary and the pixels of an IMAGE or a WIPEOUT, and the sizes of an IMAGEDEF, are points of two coordinates
        // in DXF that entget gives with three.
        private static bool IsPlanePoint(string type, int code) =>
            type == "IMAGEDEF"
                ? code == 10 || code == 11
                : (type == "IMAGE" || type == "WIPEOUT") && (code == 13 || code == 14);

        /// <summary>
        /// Gives a listing what AutoCAD 2021's <c>entget</c> has and the record may not: the third coordinate of the points an
        /// IMAGE, a WIPEOUT and an IMAGEDEF store with two, and the normal (210) and the direction (11) of a TOLERANCE.
        /// </summary>
        /// <param name="type">The type of the entity or object.</param>
        /// <param name="pairs">The listing, which is changed.</param>
        internal static void ListAsAutoCad(string type, List<KeyValuePair<int, object>> pairs)
        {
            for (int i = 0; i < pairs.Count; i++)
            {
                if (pairs[i].Value is double[] point && point.Length == 2 && IsPlanePoint(type, pairs[i].Key))
                {
                    pairs[i] = Pair(pairs[i].Key, new[] { point[0], point[1], 0.0 });
                }
            }

            // A spline in one plane lists its normal after its marker, whether its record holds one or not.
            if (type == "SPLINE" && !pairs.Exists(p => p.Key == 210))
            {
                int marker = pairs.FindIndex(p => p.Key == 100 && "AcDbSpline".Equals(p.Value as string));
                int code = pairs.Exists(p => p.Key == 10) ? 10 : 11;
                var points = new List<GeoPoint3>();

                foreach (KeyValuePair<int, object> pair in pairs)
                {
                    if (pair.Key == code && pair.Value is double[] at && at.Length == 3)
                    {
                        points.Add(new GeoPoint3(at[0], at[1], at[2]));
                    }
                }

                if (marker >= 0 && CadSplines.TryNormal(points, out GeoVector3 normal))
                {
                    pairs.Insert(marker + 1, Pair(210, new[] { normal.X, normal.Y, normal.Z }));
                }
            }

            if (type == "TOLERANCE")
            {
                int direction = pairs.FindIndex(p => p.Key == 11);

                if (!pairs.Exists(p => p.Key == 210))
                {
                    pairs.Insert(direction < 0 ? pairs.Count : direction, Pair(210, new[] { 0.0, 0.0, 1.0 }));
                }

                if (direction < 0)
                {
                    pairs.Add(Pair(11, new[] { 1.0, 0.0, 0.0 }));
                }
            }
        }

        private static bool IsAngle(int code) => code >= 50 && code <= 58;

        /// <summary>
        /// Makes the direction (group 11) and the angle (group 50, in radians as <c>entget</c> has it) of an MTEXT's list agree, as
        /// AutoCAD does: the later of the two in the list sets the rotation, and both are kept, each the other's value (AutoCAD
        /// 2021, console, L9 M1-c: an 11 of (0, 1, 0) before a 50 of 0.5 turns the text 0.5, the same two the other way round
        /// turn it 1.5708; an 11 alone gives a 50 of 1.5708). The DXF layer reads a 50 with no 11 in degrees and an 11 over a
        /// 50, so without this the angle of 0.5 given alone turned the text half a degree. The direction is in world
        /// coordinates, of unit length, the x axis of the system of the normal (group 210, the record's where the list gives
        /// none) turned by the angle; the angle is of one turn, from nought up to 2 pi.
        /// </summary>
        /// <param name="type">The type of the entity, which only an MTEXT is changed for.</param>
        /// <param name="record">The groups the entity has already: empty for a list that makes one.</param>
        /// <param name="changes">The groups of the list, whose 11 and 50 are replaced by the pair that agree.</param>
        internal static void TurnMText(
            string type,
            List<KeyValuePair<int, object>> record,
            List<KeyValuePair<int, object>> changes
        )
        {
            int last = type == "MTEXT" ? changes.FindLastIndex(p => p.Key == 11 || p.Key == 50) : -1;

            if (last < 0)
            {
                return;
            }

            int normalAt = changes.FindLastIndex(p => p.Key == 210);
            object held = normalAt >= 0 ? changes[normalAt].Value : record.Find(p => p.Key == 210).Value;
            double[] normal = held is double[] three && three.Length == 3 ? three : Up;
            var extrusion = new GeoVector3(normal[0], normal[1], normal[2]);

            // A normal of no length is read as the world's z.
            if (!(extrusion.Length > Tolerance.Default.EqualVector))
            {
                extrusion = new GeoVector3(Up[0], Up[1], Up[2]);
            }

            var axes = new DxfOcsTransform.Axes(extrusion);
            object given = changes[last].Value;
            GeoVector3 along;
            double angle;

            if (changes[last].Key == 50)
            {
                angle =
                    given is double real ? real
                    : given is int whole ? whole
                    : double.NaN;

                if (double.IsNaN(angle) || double.IsInfinity(angle))
                {
                    return;
                }

                angle %= 2.0 * Math.PI;
                angle = angle < 0.0 ? angle + 2.0 * Math.PI : angle;
                along = axes.ToWorld(new GeoVector3(Math.Cos(angle), Math.Sin(angle), 0.0));
            }
            else
            {
                var point = given as double[];

                if (point == null || point.Length < 2)
                {
                    return;
                }

                var direction = new GeoVector3(point[0], point[1], point.Length > 2 ? point[2] : 0.0);

                if (!(direction.Length > Tolerance.Default.EqualVector))
                {
                    // AutoCAD 2021 (probe1-entity): a zero direction after a 50 keeps (11 0 0 0) and sets (50 . 0.0).
                    changes.RemoveAll(p => p.Key == 11 || p.Key == 50);
                    changes.Add(Pair(11, new[] { 0.0, 0.0, 0.0 }));
                    changes.Add(Pair(50, 0.0));
                    return;
                }

                along = direction.Multiply(1.0 / direction.Length);
                GeoVector3 flat = axes.FromWorld(along);
                angle = Math.Atan2(flat.Y, flat.X);
                angle = angle < 0.0 ? angle + 2.0 * Math.PI : angle;
            }

            changes.RemoveAll(p => p.Key == 11 || p.Key == 50);
            changes.Add(Pair(11, new[] { along.X, along.Y, along.Z }));
            changes.Add(Pair(50, angle));
        }

        #endregion

        #region From the file

        /// <summary>
        /// Reads the groups of a record, from the one after its group 0 on, until the extended data or another record starts, as
        /// pairs of a code and a value; the three groups of a point are one pair.
        /// </summary>
        /// <param name="groups">The groups as the file holds them.</param>
        /// <param name="type">The type of the record, which says whether its angles are given in radians.</param>
        /// <returns>The pairs.</returns>
        internal static List<KeyValuePair<int, object>> Read(IReadOnlyList<DxfTypedValue> groups, string type)
        {
            bool radians = HasAngles(type);
            var pairs = new List<KeyValuePair<int, object>>(groups.Count);

            for (int i = 0; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;
                string text = groups[i].Value;

                // What an MTEXT embeds (101 on: its columns, from R2018) repeats codes of its own; AutoCAD's entget does not
                // list it. An ATTRIB's or ATTDEF's embedded MTEXT it does.
                if (code == 0 || code == 1001 || (code == 101 && type == "MTEXT"))
                {
                    break;
                }

                if (code == 999)
                {
                    continue;
                }

                if (IsPointStart(code) && i + 1 < groups.Count && groups[i + 1].TypeCode == code + 10)
                {
                    bool three = i + 2 < groups.Count && groups[i + 2].TypeCode == code + 20;
                    double x = Real(text);
                    double y = Real(groups[i + 1].Value);

                    // The points of a HATCH's edges and seeds are three-dimensional in AutoCAD's list, the file holds two coordinates.
                    bool padded = !three && type == "HATCH" && (code == 10 || code == 11);
                    pairs.Add(
                        Pair(
                            code,
                            three ? new[] { x, y, Real(groups[i + 2].Value) }
                                : padded ? new[] { x, y, 0.0 }
                                : new[] { x, y }
                        )
                    );
                    i += three ? 2 : 1;
                    continue;
                }

                pairs.Add(Pair(code, ValueOf(type, code, text, radians && IsAngle(code))));
            }

            return pairs;
        }

        /// <summary>
        /// Reads only the groups of a record that have one of the codes given, as <see cref="Read"/> reads them, for the codes whose
        /// groups a listing does not change (see <see cref="LispSelectionFilter.CanReadNamedOnly"/>); none of them is the first
        /// coordinate of a point or an angle.
        /// </summary>
        /// <param name="groups">The groups as the file holds them.</param>
        /// <param name="type">The type of the record.</param>
        /// <param name="codes">The codes wanted.</param>
        /// <returns>The pairs of those codes, in the order of the record.</returns>
        internal static List<KeyValuePair<int, object>> ReadCodes(
            IReadOnlyList<DxfTypedValue> groups,
            string type,
            int[] codes
        )
        {
            var pairs = new List<KeyValuePair<int, object>>();

            for (int i = 0; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;

                if (code == 0 || code == 1001)
                {
                    break;
                }

                if (Array.IndexOf(codes, code) >= 0)
                {
                    pairs.Add(Pair(code, ValueOf(type, code, groups[i].Value, false)));
                }
            }

            return pairs;
        }

        /// <summary>Where the extended data of a record begins: the first group 1001, or the count of the groups where it has none.</summary>
        private static int ExtendedStart(IReadOnlyList<DxfTypedValue> groups)
        {
            int start = 0;

            while (start < groups.Count && groups[start].TypeCode != 1001)
            {
                start++;
            }

            return start;
        }

        /// <summary>The names of the applications that have extended data on a record, as <see cref="ReadExtended"/> names them, without reading their groups.</summary>
        internal static List<string> ExtendedApplications(IReadOnlyList<DxfTypedValue> groups)
        {
            var applications = new List<string>();
            int start = ExtendedStart(groups);

            for (int i = start; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;

                if (code == 0)
                {
                    break;
                }

                if (code == 1001)
                {
                    applications.Add(groups[i].Value.Trim());
                }
            }

            return applications;
        }

        /// <summary>The extended data of a record: the application names and, for each, its groups, as the file holds them from group 1001 on.</summary>
        internal static List<KeyValuePair<string, List<KeyValuePair<int, object>>>> ReadExtended(
            IReadOnlyList<DxfTypedValue> groups
        )
        {
            var applications = new List<KeyValuePair<string, List<KeyValuePair<int, object>>>>();
            int start = ExtendedStart(groups);

            for (int i = start; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;

                if (code == 0)
                {
                    break;
                }

                if (code == 1001)
                {
                    applications.Add(
                        new KeyValuePair<string, List<KeyValuePair<int, object>>>(
                            groups[i].Value.Trim(),
                            new List<KeyValuePair<int, object>>()
                        )
                    );
                    continue;
                }

                List<KeyValuePair<int, object>> current = applications[applications.Count - 1].Value;

                if (IsPointStart(code) && i + 1 < groups.Count && groups[i + 1].TypeCode == code + 10)
                {
                    bool three = i + 2 < groups.Count && groups[i + 2].TypeCode == code + 20;
                    double x = Real(groups[i].Value);
                    double y = Real(groups[i + 1].Value);
                    current.Add(Pair(code, three ? new[] { x, y, Real(groups[i + 2].Value) } : new[] { x, y }));
                    i += three ? 2 : 1;
                    continue;
                }

                current.Add(Pair(code, ValueOf(string.Empty, code, groups[i].Value, false)));
            }

            return applications;
        }

        /// <summary>The value of a group of a given code read from the text a file prints for it.</summary>
        internal static object ValueOf(string type, int code, string text, bool radians)
        {
            switch (KindOf(code))
            {
                case Kind.Whole:
                    return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int whole)
                        ? whole
                        : (object)Real(text);
                case Kind.Real:
                    double real = Real(text);
                    return radians ? real * Math.PI / 180.0 : real;
                case Kind.Pointer:
                    return new LispEntityName(text.Trim());
                default:
                    return IsText(type, code) ? DxfReader.Carets(text) : text;
            }
        }

        private static double Real(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : 0.0;

        #endregion

        #region AutoCAD's order and defaults

        /// <summary>One place of AutoCAD's list: a group with the value it has where the record gives none (null for none), or a subclass marker.</summary>
        private sealed class Slot
        {
            internal Slot(int code, object value, bool many = false)
            {
                Code = code;
                Value = value;
                Many = many;
            }

            internal int Code { get; }

            internal object Value { get; }

            /// <summary>Whether the slot takes every group of its code the record has, one after another (the chunks of an MTEXT's text).</summary>
            internal bool Many { get; }
        }

        private static Slot Mark(string name) => new Slot(100, name);

        private static Slot Optional(int code) => new Slot(code, null);

        private static Slot Has(int code, object value) => new Slot(code, value);

        private static Slot Each(int code) => new Slot(code, null, true);

        // The order of the groups of each type in AutoCAD 2021's lists and what a group is where the record gives none.
        // LINE, CIRCLE, TEXT, LWPOLYLINE and DIMENSION are as measured (q5, q8); ARC, POINT and INSERT follow AutoCAD's
        // documentation ("reference"): their defaults are not measured.
        private static readonly Slot[] LineSlots =
        {
            Mark("AcDbLine"),
            Optional(39),
            Optional(10),
            Optional(11),
            Has(210, Up),
        };

        private static readonly Slot[] CircleSlots =
        {
            Mark("AcDbCircle"),
            Optional(39),
            Optional(10),
            Optional(40),
            Has(210, Up),
        };

        private static readonly Slot[] ArcSlots =
        {
            Mark("AcDbCircle"),
            Optional(39),
            Optional(10),
            Optional(40),
            Has(210, Up),
            Mark("AcDbArc"),
            Optional(50),
            Optional(51),
        };

        private static readonly Slot[] PointSlots =
        {
            Mark("AcDbPoint"),
            Optional(39),
            Optional(10),
            Has(210, Up),
            Has(50, 0.0),
        };

        private static readonly Slot[] TextSlots =
        {
            Mark("AcDbText"),
            Optional(39),
            Optional(10),
            Optional(40),
            Optional(1),
            Has(50, 0.0),
            Has(41, 1.0),
            Has(51, 0.0),
            Has(7, "Standard"),
            Has(71, 0),
            Has(72, 0),
            Has(11, Zero),
            Has(210, Up),
            Mark("AcDbText"),
            Has(73, 0),
        };

        private static readonly Slot[] InsertSlots =
        {
            Mark("AcDbBlockReference"),
            Optional(66),
            Optional(2),
            Optional(10),
            Has(41, 1.0),
            Has(42, 1.0),
            Has(43, 1.0),
            Has(50, 0.0),
            Has(70, 0),
            Has(71, 0),
            Has(44, 0.0),
            Has(45, 0.0),
            Has(210, Up),
        };

        private static readonly Slot[] DimensionSlots =
        {
            Mark("AcDbDimension"),
            Has(280, 0),
            Optional(2),
            Optional(10),
            Optional(11),
            Has(12, Zero),
            Optional(70),
            Has(1, string.Empty),
            Has(71, 5),
            Has(72, 1),
            Has(41, 1.0),
            Optional(42),
            Has(73, 0),
            Has(74, 0),
            Has(75, 0),
            Has(52, 0.0),
            Has(53, 0.0),
            Has(54, 0.0),
            Has(51, 0.0),
            Has(210, Up),
            Has(3, "Standard"),
        };

        // AutoCAD 2021 (01-entget-types.txt, 06-deep-verify.txt, probe2.txt): every DIMENSION subclass
        // (Aligned/Rotated, Radial, Diametric, Ordinate, 2-Line Angular, 3-Point Angular) lists these six slots after its marker.
        private static readonly Slot[] DimensionSubSlots =
        {
            Has(13, Zero),
            Has(14, Zero),
            Has(15, Zero),
            Has(16, Zero),
            Has(40, 0.0),
            Has(50, 0.0),
        };

        private static readonly string[] DimensionSubMarkers =
        {
            "AcDbAlignedDimension",
            "AcDbRadialDimension",
            "AcDbDiametricDimension",
            "AcDbOrdinateDimension",
            "AcDb2LineAngularDimension",
            "AcDb3PointAngularDimension",
        };

        private static readonly Slot[] SolidSlots =
        {
            Mark("AcDbTrace"),
            Optional(10),
            Optional(11),
            Optional(12),
            Optional(13),
            Has(39, 0.0),
            Has(210, Up),
        };

        // AutoCAD 2021 (07-edge-cases.txt [line-allhead-codes], probe.txt [r24-with-430]):
        // AcDbEntity display property order after layer (8).
        private static readonly int[] HeadDisplayOrder = { 62, 420, 430, 6, 440, 48, 60, 370 };

        // The slots <c>entget</c> gives these types, as AutoCAD 2021 listed them (console, l2p pa and pd). Only the listing uses them:
        // entmake and entmod keep the slots of SlotsOf as they were. An ATTRIB's and an ATTDEF's two groups 280 (the version after
        // the marker, the lock of the position last) are put in place by Attribute, not by a slot.
        private static readonly Slot[] AttributeTextSlots =
        {
            Mark("AcDbText"),
            Optional(39),
            Optional(10),
            Optional(40),
            Optional(1),
            Has(50, 0.0),
            Has(41, 1.0),
            Has(51, 0.0),
            Has(7, "Standard"),
            Has(71, 0),
            Has(72, 0),
            Has(11, Zero),
            Has(210, Up),
        };

        private static readonly Slot[] AttribTailSlots =
        {
            Mark("AcDbAttribute"),
            Optional(2),
            Optional(70),
            Has(73, 0),
            Has(74, 0),
        };

        private static readonly Slot[] AttdefTailSlots =
        {
            Mark("AcDbAttributeDefinition"),
            Optional(3),
            Optional(2),
            Optional(70),
            Has(73, 0),
            Has(74, 0),
        };

        private static readonly Slot[] MTextSlots =
        {
            Mark("AcDbMText"),
            Optional(10),
            Optional(40),
            Has(41, 0.0),
            Has(46, 0.0),
            Has(71, 1),
            Has(72, 5),
            Each(3),
            Optional(1),
            Has(7, "Standard"),
            Has(210, Up),
            Has(11, new[] { 1.0, 0.0, 0.0 }),
            Optional(42),
            Optional(43),
            Has(50, 0.0),
            Has(73, 1),
            Has(44, 1.0),
        };

        private static Slot[] PolylineSlots(string marker) =>
            new[]
            {
                Mark(marker),
                Has(66, 1),
                Has(10, Zero),
                Optional(39),
                Has(70, 0),
                Has(40, 0.0),
                Has(41, 0.0),
                Has(210, Up),
                Has(71, 0),
                Has(72, 0),
                Has(73, 0),
                Has(74, 0),
                Has(75, 0),
            };

        private static readonly Slot[] Vertex2dSlots =
        {
            Mark("AcDbVertex"),
            Mark("AcDb2dVertex"),
            Optional(10),
            Has(40, 0.0),
            Has(41, 0.0),
            Has(42, 0.0),
            Has(91, 0),
            Has(70, 0),
            Has(50, 0.0),
        };

        private static readonly Slot[] Vertex3dSlots =
        {
            Mark("AcDbVertex"),
            Mark("AcDb3dPolylineVertex"),
            Optional(10),
            Has(40, 0.0),
            Has(41, 0.0),
            Has(42, 0.0),
            Has(70, 32),
            Has(50, 0.0),
            Has(71, 0),
            Has(72, 0),
            Has(73, 0),
            Has(74, 0),
        };

        /// <summary>The flags (group 70) a record gives, 0 where it gives none.</summary>
        private static int FlagsOf(IReadOnlyList<KeyValuePair<int, object>> body)
        {
            foreach (KeyValuePair<int, object> pair in body)
            {
                if (pair.Key == 70 && pair.Value is int flags)
                {
                    return flags;
                }
            }

            return 0;
        }

        /// <summary>
        /// The slots of a type for the listing of <c>entget</c>: an MTEXT, an ATTRIB, an ATTDEF, a POLYLINE and a VERTEX, which the
        /// other uses of <see cref="SlotsOf"/> leave as they were; the types of <see cref="SlotsOf"/> are the same.
        /// </summary>
        private static List<Slot> ListingSlotsOf(string type, IReadOnlyList<KeyValuePair<int, object>> body)
        {
            var slots = new List<Slot>();

            switch (type)
            {
                case "ATTRIB":
                    slots.AddRange(AttributeTextSlots);
                    slots.AddRange(AttribTailSlots);
                    return slots;
                case "ATTDEF":
                    slots.AddRange(AttributeTextSlots);
                    slots.AddRange(AttdefTailSlots);
                    return slots;
                case "MTEXT":
                    slots.AddRange(MTextSlots);
                    return slots;
                case "POLYLINE":
                    int flags = FlagsOf(body);
                    slots.AddRange(
                        PolylineSlots(
                            (flags & 8) != 0 ? "AcDb3dPolyline"
                            : (flags & 16) != 0 ? "AcDbPolygonMesh"
                            : (flags & 64) != 0 ? "AcDbPolyFaceMesh"
                            : "AcDb2dPolyline"
                        )
                    );
                    return slots;
                case "VERTEX":
                    int kind = FlagsOf(body);
                    if ((kind & 192) == 128)
                    {
                        slots.Add(Mark("AcDbFaceRecord"));
                    }
                    else if ((kind & 32) != 0)
                    {
                        slots.AddRange(Vertex3dSlots);
                    }
                    else if ((kind & 128) != 0)
                    {
                        slots.Add(Mark("AcDbVertex"));
                        slots.Add(Mark("AcDbPolyFaceMeshVertex"));
                    }
                    else if ((kind & 64) != 0)
                    {
                        slots.Add(Mark("AcDbVertex"));
                        slots.Add(Mark("AcDbPolygonMeshVertex"));
                    }
                    else
                    {
                        slots.AddRange(Vertex2dSlots);
                    }

                    return slots;
                default:
                    return SlotsOf(type, body);
            }
        }

        /// <summary>
        /// The groups of a record in AutoCAD's order: <c>(330 . owner)</c> and <c>(5 . handle)</c> first, then those the record has
        /// before its first subclass marker with <c>67</c> and <c>410</c> and the layer where it gives none, then the groups of
        /// its subclasses in the order of AutoCAD's list with the defaults it gives where the record has none.
        /// </summary>
        /// <param name="type">The type of the entity.</param>
        /// <param name="pairs">The groups as <see cref="Read"/> gave them; not changed.</param>
        /// <param name="owner">The handle of the owner, used where the record gives none.</param>
        /// <param name="layout">The name of the space the entity is in, <c>Model</c> or a layout's.</param>
        /// <param name="paper">Whether the space is paper space.</param>
        /// <param name="layer">The layer of the entity, used where the record gives none.</param>
        /// <returns>The groups in AutoCAD's order.</returns>
        internal static List<KeyValuePair<int, object>> Complete(
            string type,
            IReadOnlyList<KeyValuePair<int, object>> pairs,
            string owner,
            string layout,
            bool paper,
            string layer
        )
        {
            pairs = WithoutProxyGraphics(pairs);
            int bodyStart = BodyStart(pairs);
            var result = new List<KeyValuePair<int, object>>(pairs.Count + 8);
            object handle = null;
            object ownerName = null;
            var head = new List<KeyValuePair<int, object>>();
            int depth = 0;

            for (int i = 0; i < bodyStart; i++)
            {
                if (pairs[i].Key == 102)
                {
                    depth += IsOpening(pairs[i]) ? 1 : -1;
                }

                // The owner is the 330 outside the lists of reactors and of the extension dictionary.
                if (pairs[i].Key == 5 && depth == 0)
                {
                    handle = pairs[i].Value;
                }
                else if (pairs[i].Key == 330 && ownerName == null && depth == 0)
                {
                    ownerName = pairs[i].Value;
                }
                else
                {
                    head.Add(pairs[i]);
                }
            }

            KeyValuePair<int, object> ownerPair = Pair(330, ownerName ?? new LispEntityName(owner ?? "0"));
            int lists = 0;

            while (lists < head.Count && head[lists].Key == 102 && IsOpening(head[lists]))
            {
                while (lists < head.Count && !(head[lists].Key == 102 && !IsOpening(head[lists])))
                {
                    lists++;
                }

                lists++;
            }

            lists = Math.Min(lists, head.Count);

            // An entity with any leading 102 block (such as {ACAD_XDICTIONARY or {ACAD_REACTORS) lists its handle, the
            // 102 blocks, then the owner (AutoCAD 2021, console, audit64 row 13); one without lists the owner then the handle.
            if (handle != null && lists > 0)
            {
                result.Add(Pair(5, handle));
                result.AddRange(head.GetRange(0, lists));
                head.RemoveRange(0, lists);
                result.Add(ownerPair);
            }
            else
            {
                result.Add(ownerPair);

                if (handle != null)
                {
                    result.Add(Pair(5, handle));
                }
            }

            int marker = head.FindIndex(p => p.Key == 100 && Same(p.Value, "AcDbEntity"));
            int put = marker < 0 ? 0 : marker + 1;

            if (marker < 0)
            {
                head.Insert(0, Pair(100, "AcDbEntity"));
                put = 1;
            }

            if (!head.Exists(p => p.Key == 67))
            {
                head.Insert(put++, Pair(67, paper ? 1 : 0));
            }
            else
            {
                put = head.FindIndex(p => p.Key == 67) + 1;
            }

            if (layout == null)
            {
                // An entity of a block definition has no 410 (AutoCAD 2021, console, l2p pa).
                put = head.FindIndex(p => p.Key == 67) + 1;
            }
            else if (!head.Exists(p => p.Key == 410))
            {
                head.Insert(put++, Pair(410, layout));
            }
            else
            {
                put = head.FindIndex(p => p.Key == 410) + 1;
            }

            if (!head.Exists(p => p.Key == 8))
            {
                head.Insert(put, Pair(8, layer ?? "0"));
            }

            // AutoCAD 2021 (07-edge-cases.txt [line-allhead-codes], probe.txt [r24-with-430]):
            // AcDbEntity display groups after layer (8) follow 62, 420, 430, 6, 440, 48, 60, 370.
            int afterLayer = head.FindIndex(p => p.Key == 8) + 1;

            if (afterLayer > 0 && afterLayer < head.Count - 1)
            {
                OrderHeadTail(head, afterLayer);
            }

            result.AddRange(head);

            var body = new List<KeyValuePair<int, object>>();

            for (int i = bodyStart; i < pairs.Count; i++)
            {
                body.Add(pairs[i]);
            }

            result.AddRange(type == "LWPOLYLINE" ? Polyline(body) : Merge(type, body, true, true));

            if (type == "MULTILEADER")
            {
                CompleteMultileader(result);
            }
            else if (type == "ACAD_TABLE")
            {
                CompleteTable(result);
            }

            return result;
        }

        // AutoCAD 2021 lists what a leader line keeps of its own after its vertices, whether it keeps anything or not: the type,
        // colour, linetype, weight, arrowhead size, arrowhead and the flags of which are set. A file older than R2010 holds no
        // group 270 to 273 and 295, which AutoCAD lists all the same, the MULTILEADER being the same object in every version.
        private static void CompleteMultileader(List<KeyValuePair<int, object>> groups)
        {
            int marker = groups.FindIndex(p => p.Key == 100 && Same(p.Value, "AcDbMLeader"));

            if (marker < 0)
            {
                return;
            }

            bool old = marker + 1 >= groups.Count || groups[marker + 1].Key != 270;
            var listed = new List<KeyValuePair<int, object>>(groups.Count + 16);
            bool inLine = false;
            bool own = false;

            for (int i = 0; i < groups.Count; i++)
            {
                KeyValuePair<int, object> pair = groups[i];

                if (pair.Key == 304 && Same(pair.Value, "LEADER_LINE{"))
                {
                    inLine = true;
                    own = false;
                }
                else if (inLine && pair.Key == 170)
                {
                    own = true;
                }
                else if (inLine && pair.Key == 305)
                {
                    inLine = false;

                    if (!own)
                    {
                        listed.Add(Pair(170, 1));
                        listed.Add(Pair(92, -1056964608));
                        listed.Add(Pair(340, new LispEntityName("0")));
                        listed.Add(Pair(171, -2));
                        listed.Add(Pair(40, 0.0));
                        listed.Add(Pair(341, new LispEntityName("0")));
                        listed.Add(Pair(93, 0));
                    }
                }

                // 271 ends each leader, after its lines; 272 and 273 end the context, after its leaders.
                if (old && pair.Key == 303 && Same(pair.Value, "}"))
                {
                    listed.Add(Pair(271, 0));
                }
                else if (old && pair.Key == 301 && Same(pair.Value, "}"))
                {
                    listed.Add(Pair(272, 9));
                    listed.Add(Pair(273, 9));
                }

                listed.Add(pair);

                if (old && i == marker)
                {
                    listed.Add(Pair(270, 2));
                }
            }

            if (old)
            {
                listed.Add(Pair(271, 0));
                listed.Add(Pair(272, 9));
                listed.Add(Pair(273, 9));
                listed.Add(Pair(295, 1));
            }

            groups.Clear();
            groups.AddRange(listed);
        }

        // A table is a block reference, and AutoCAD 2021 lists what every one of them has after its point, with these values
        // for a table turned, scaled or mirrored as well: its direction is in the table's own group 11.
        private static void CompleteTable(List<KeyValuePair<int, object>> groups)
        {
            int table = groups.FindIndex(p => p.Key == 100 && Same(p.Value, "AcDbTable"));

            if (table < 0 || groups.FindIndex(0, table, p => p.Key == 41) >= 0)
            {
                return;
            }

            groups.InsertRange(
                table,
                new[]
                {
                    Pair(41, 1.0),
                    Pair(42, 1.0),
                    Pair(43, 1.0),
                    Pair(50, 0.0),
                    Pair(70, 0),
                    Pair(71, 0),
                    Pair(44, 0.0),
                    Pair(45, 0.0),
                    Pair(210, new[] { 0.0, 0.0, 1.0 }),
                }
            );
        }

        // AutoCAD 2021 lists no proxy graphics, the picture (92 or 160, and 310) an entity keeps for programs without its
        // class. It stands before the entity's own subclass; the same codes after it are the class's.
        private static IReadOnlyList<KeyValuePair<int, object>> WithoutProxyGraphics(
            IReadOnlyList<KeyValuePair<int, object>> pairs
        )
        {
            var kept = new List<KeyValuePair<int, object>>(pairs.Count);
            bool head = true;

            foreach (KeyValuePair<int, object> pair in pairs)
            {
                head = head && !(pair.Key == 100 && !Same(pair.Value, "AcDbEntity"));

                if (!head || (pair.Key != 92 && pair.Key != 160 && pair.Key != 310))
                {
                    kept.Add(pair);
                }
            }

            return kept;
        }

        /// <summary>Where the body of a record starts: after the groups before its first subclass marker that is not AcDbEntity's, the lists of reactors (102) among them.</summary>
        private static int BodyStart(IReadOnlyList<KeyValuePair<int, object>> pairs)
        {
            int at = 0;

            while (at < pairs.Count)
            {
                KeyValuePair<int, object> pair = pairs[at];

                if (pair.Key == 100 && !Same(pair.Value, "AcDbEntity"))
                {
                    break;
                }

                if (pair.Key == 102 && IsOpening(pair))
                {
                    do
                    {
                        at++;
                    } while (at < pairs.Count && !(pairs[at].Key == 102 && !IsOpening(pairs[at])));

                    at++;
                    continue;
                }

                if (!InHead(pair.Key))
                {
                    break;
                }

                at++;
            }

            return Math.Min(at, pairs.Count);
        }

        internal static bool IsOpening(KeyValuePair<int, object> pair) =>
            pair.Value is string text && text.StartsWith("{", StringComparison.Ordinal);

        private static bool InHead(int code)
        {
            switch (code)
            {
                case 5:
                case 6:
                case 8:
                case 48:
                case 60:
                case 62:
                case 67:
                case 284:
                case 330:
                case 347:
                case 370:
                case 410:
                case 420:
                case 430:
                case 440:
                case 100:
                    return true;
                default:
                    return false;
            }
        }

        private static bool Same(object value, string text) =>
            value is string s && string.Equals(s, text, StringComparison.Ordinal);

        private static readonly Slot[] BareSlots = new Slot[0];

        /// <summary>The slots of a type, in AutoCAD's order; one subclass marker for the types whose defaults are not known; none for the rest.</summary>
        private static List<Slot> SlotsOf(string type, IReadOnlyList<KeyValuePair<int, object>> body)
        {
            var slots = new List<Slot>();

            switch (type)
            {
                case "LINE":
                    slots.AddRange(LineSlots);
                    break;
                case "CIRCLE":
                    slots.AddRange(CircleSlots);
                    break;
                case "ARC":
                    slots.AddRange(ArcSlots);
                    break;
                case "POINT":
                    slots.AddRange(PointSlots);
                    break;
                case "TEXT":
                    slots.AddRange(TextSlots);
                    break;
                case "INSERT":
                    slots.AddRange(InsertSlots);
                    break;
                case "DIMENSION":
                    slots.AddRange(DimensionSlots);

                    string subMarker = DimensionSubclassOf(body);

                    if (subMarker != null)
                    {
                        slots.Add(Mark(subMarker));
                        slots.AddRange(DimensionSubSlots);

                        if (subMarker == "AcDbAlignedDimension" && HasMarker(body, "AcDbRotatedDimension"))
                        {
                            slots.Add(Mark("AcDbRotatedDimension"));
                        }
                    }

                    break;
                case "SOLID":
                case "TRACE":
                    slots.AddRange(SolidSlots);
                    break;
                case "3DFACE":
                    slots.Add(Mark("AcDbFace"));
                    break;
                case "RAY":
                    slots.Add(Mark("AcDbRay"));
                    break;
                case "XLINE":
                    slots.Add(Mark("AcDbXline"));
                    break;
                case "SPLINE":
                    slots.Add(Mark("AcDbSpline"));
                    break;
                case "MTEXT":
                    slots.Add(Mark("AcDbMText"));
                    break;
                case "ELLIPSE":
                    slots.Add(Mark("AcDbEllipse"));
                    break;
                default:
                    slots.AddRange(BareSlots);
                    break;
            }

            return slots;
        }

        private static string DimensionSubclassOf(IReadOnlyList<KeyValuePair<int, object>> body)
        {
            foreach (string marker in DimensionSubMarkers)
            {
                if (HasMarker(body, marker))
                {
                    return marker;
                }
            }

            return null;
        }

        private static void OrderHeadTail(List<KeyValuePair<int, object>> head, int start)
        {
            var indexed = new List<KeyValuePair<int, KeyValuePair<int, object>>>(head.Count - start);

            for (int i = start; i < head.Count; i++)
            {
                indexed.Add(new KeyValuePair<int, KeyValuePair<int, object>>(i, head[i]));
            }

            indexed.Sort(
                (a, b) =>
                {
                    int ra = Array.IndexOf(HeadDisplayOrder, a.Value.Key);
                    int rb = Array.IndexOf(HeadDisplayOrder, b.Value.Key);
                    int oa = ra < 0 ? HeadDisplayOrder.Length : ra;
                    int ob = rb < 0 ? HeadDisplayOrder.Length : rb;
                    int cmp = oa.CompareTo(ob);
                    return cmp != 0 ? cmp : a.Key.CompareTo(b.Key);
                }
            );

            for (int i = 0; i < indexed.Count; i++)
            {
                head[start + i] = indexed[i].Value;
            }
        }

        private static bool HasMarker(IReadOnlyList<KeyValuePair<int, object>> body, string name)
        {
            foreach (KeyValuePair<int, object> pair in body)
            {
                if (pair.Key == 100 && Same(pair.Value, name))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The body of a record walked through the slots of its type: what the record holds in the slots' order, the slots it lacks
        /// filled with their defaults where <paramref name="defaults"/> says (the subclass markers always), then the groups no slot
        /// names in the record's order.
        /// </summary>
        private static List<KeyValuePair<int, object>> Merge(
            string type,
            List<KeyValuePair<int, object>> body,
            bool defaults = true,
            bool listing = false
        )
        {
            List<Slot> slots = listing ? ListingSlotsOf(type, body) : SlotsOf(type, body);

            if (slots.Count == 0)
            {
                return body;
            }

            bool attribute = listing && (type == "ATTRIB" || type == "ATTDEF");
            object version = 0;
            object locked = 0;
            var rest = new List<KeyValuePair<int, object>>(body);

            if (attribute)
            {
                // The 280 before the tag is the version of the attribute, the one after it the lock of its position.
                int tag = rest.FindIndex(p => p.Key == 2);

                for (int i = 0; i < rest.Count; i++)
                {
                    if (rest[i].Key == 280)
                    {
                        if (tag >= 0 && i > tag)
                        {
                            locked = rest[i].Value;
                        }
                        else
                        {
                            version = rest[i].Value;
                        }
                    }
                }

                rest.RemoveAll(p => p.Key == 280);
            }

            var merged = new List<KeyValuePair<int, object>>(body.Count + 8);

            foreach (Slot slot in slots)
            {
                int at = Find(rest, slot);

                if (at >= 0)
                {
                    merged.Add(rest[at]);
                    rest.RemoveAt(at);

                    while (slot.Many && (at = Find(rest, slot)) >= 0)
                    {
                        merged.Add(rest[at]);
                        rest.RemoveAt(at);
                    }
                }
                else if (slot.Value != null && (defaults || slot.Code == 100))
                {
                    merged.Add(Pair(slot.Code, slot.Value));
                }
            }

            if (attribute)
            {
                int marker = merged.FindIndex(p =>
                    p.Key == 100 && Same(p.Value, (string)slots[AttributeTextSlots.Length].Value)
                );
                merged.Insert(marker + 1, Pair(280, version));
                merged.Insert(merged.FindIndex(marker, p => p.Key == 74) + 1, Pair(280, locked));
            }

            merged.AddRange(rest);
            return merged;
        }

        private static int Find(List<KeyValuePair<int, object>> pairs, Slot slot) =>
            slot.Code == 100
                ? pairs.FindIndex(p => p.Key == 100 && Same(p.Value, (string)slot.Value))
                : pairs.FindIndex(p => p.Key == slot.Code);

        /// <summary>
        /// The groups of a list for <c>entmake</c>: the subclass markers of its type put in their places, no default filled in.
        /// An LWPOLYLINE is given the count of its vertices where the list has none.
        /// </summary>
        internal static List<KeyValuePair<int, object>> Marked(string type, List<KeyValuePair<int, object>> groups)
        {
            if (type == "LWPOLYLINE")
            {
                var result = new List<KeyValuePair<int, object>> { Pair(100, "AcDbPolyline") };

                if (!groups.Exists(p => p.Key == 90))
                {
                    result.Add(Pair(90, groups.FindAll(p => p.Key == 10).Count));
                }

                result.AddRange(groups);
                return result;
            }

            if (type == "HATCH")
            {
                var result = new List<KeyValuePair<int, object>>(groups.Count + 1) { Pair(100, "AcDbHatch") };

                foreach (KeyValuePair<int, object> pair in groups)
                {
                    // AutoCAD 2021 drops trailing group 47 after 98 on entmake (r3-v2 [v2-entget]); writing a bare 47 after 98 makes AutoCAD discard the DXF.
                    if (pair.Key != 47)
                    {
                        result.Add(pair);
                    }
                }

                return result;
            }

            if (type == "LEADER")
            {
                return MarkLeader(groups);
            }

            if (type == "DIMENSION")
            {
                return MarkDimension(groups);
            }

            if (type == "ARC_DIMENSION" || type == "LARGE_RADIAL_DIMENSION")
            {
                return MarkArcOrJoggedDimension(type, groups);
            }

            return Merge(type, groups, false);
        }

        private static List<KeyValuePair<int, object>> MarkLeader(List<KeyValuePair<int, object>> groups)
        {
            var result = new List<KeyValuePair<int, object>>(groups.Count + 8) { Pair(100, "AcDbLeader") };
            var vertices = groups.FindAll(p => p.Key == 10);
            var others = groups.FindAll(p => p.Key != 10 && p.Key != 76);

            void TakeOrDefault(int code, object fallback)
            {
                int at = others.FindLastIndex(p => p.Key == code);

                if (at >= 0)
                {
                    result.Add(others[at]);
                    others.RemoveAll(p => p.Key == code);
                }
                else
                {
                    result.Add(Pair(code, fallback));
                }
            }

            TakeOrDefault(3, "Standard");
            TakeOrDefault(71, 1);
            TakeOrDefault(72, 0);
            TakeOrDefault(73, 3);
            TakeOrDefault(74, 1);
            TakeOrDefault(75, 0);

            foreach (int code in new[] { 40, 41 })
            {
                int at = others.FindLastIndex(p => p.Key == code);

                if (at >= 0)
                {
                    result.Add(others[at]);
                    others.RemoveAll(p => p.Key == code);
                }
            }

            result.Add(Pair(76, vertices.Count));
            result.AddRange(vertices);
            result.AddRange(others);
            return result;
        }

        // An arc length or a jogged radius dimension has codes of its own class that the base one has too (70, 41, 71): what
        // stands before the first of the class's points (13 to 17), as entget lists them, is the base dimension's, the rest the
        // class's. AutoCAD 2021 refuses a DXF with one of those points (17) among the base dimension's groups.
        private static List<KeyValuePair<int, object>> MarkArcOrJoggedDimension(
            string type,
            List<KeyValuePair<int, object>> groups
        )
        {
            int at = groups.FindIndex(p => p.Key >= 13 && p.Key <= 17);
            at = at < 0 ? groups.Count : at;
            List<KeyValuePair<int, object>> own = groups.GetRange(at, groups.Count - at);

            // The style's name (3) entmake adds at the end of a list that has none is the base dimension's.
            List<KeyValuePair<int, object>> head = groups.GetRange(0, at);
            head.AddRange(own.FindAll(p => p.Key == 3));
            own.RemoveAll(p => p.Key == 3);
            List<KeyValuePair<int, object>> result = MarkDimension(head, ofKind: false);
            result.Add(Pair(100, type == "ARC_DIMENSION" ? "AcDbArcDimension" : "AcDbRadialDimensionLarge"));
            result.AddRange(own);
            return result;
        }

        private static List<KeyValuePair<int, object>> MarkDimension(
            List<KeyValuePair<int, object>> groups,
            bool ofKind = true
        )
        {
            int flagsAt = groups.FindLastIndex(p => p.Key == 70);
            int flags = flagsAt >= 0 && groups[flagsAt].Value is int whole ? whole : 0;
            int kind = ofKind ? flags & 15 : -1;
            var rest = new List<KeyValuePair<int, object>>(groups);
            var result = new List<KeyValuePair<int, object>>(groups.Count + 6) { Pair(100, "AcDbDimension") };

            void TakeLast(int code)
            {
                int at = rest.FindLastIndex(p => p.Key == code);

                if (at >= 0)
                {
                    result.Add(rest[at]);
                    rest.RemoveAll(p => p.Key == code);
                }
            }

            void TakeLastOrDefault(int code, object fallback)
            {
                int at = rest.FindLastIndex(p => p.Key == code);

                if (at >= 0)
                {
                    result.Add(rest[at]);
                    rest.RemoveAll(p => p.Key == code);
                }
                else
                {
                    result.Add(Pair(code, fallback));
                }
            }

            TakeLast(280);
            TakeLast(2);
            TakeLastOrDefault(10, Zero);
            TakeLast(11);
            TakeLast(12);
            TakeLastOrDefault(70, flags);
            TakeLast(1);
            TakeLast(71);
            TakeLast(72);
            TakeLast(41);
            TakeLast(42);
            TakeLast(73);
            TakeLast(74);
            TakeLast(75);

            // AutoCAD writes oblique angle 52 in AcDbDimension (between 75 and 53/3) for linear/aligned kinds only.
            if (kind == 0 || kind == 1)
            {
                TakeLast(52);
            }

            TakeLast(53);
            TakeLast(51);
            TakeLast(210);
            TakeLast(3);

            switch (kind)
            {
                case 0:
                    result.Add(Pair(100, "AcDbAlignedDimension"));
                    TakeLast(13);
                    TakeLast(14);
                    TakeLast(50);
                    result.Add(Pair(100, "AcDbRotatedDimension"));
                    break;
                case 1:
                    result.Add(Pair(100, "AcDbAlignedDimension"));
                    TakeLast(13);
                    TakeLast(14);
                    break;
                case 2:
                    result.Add(Pair(100, "AcDb2LineAngularDimension"));
                    TakeLast(13);
                    TakeLast(14);
                    TakeLast(15);
                    TakeLast(16);
                    break;
                case 3:
                    result.Add(Pair(100, "AcDbDiametricDimension"));
                    TakeLast(15);
                    TakeLast(40);
                    break;
                case 4:
                    result.Add(Pair(100, "AcDbRadialDimension"));
                    TakeLast(15);
                    TakeLast(40);
                    break;
                case 5:
                    result.Add(Pair(100, "AcDb3PointAngularDimension"));
                    TakeLast(13);
                    TakeLast(14);
                    TakeLast(15);
                    break;
                case 6:
                    result.Add(Pair(100, "AcDbOrdinateDimension"));
                    TakeLast(13);
                    TakeLast(14);
                    break;
            }

            // Drop entget-only base group 54 and leftover subclass slots that do not belong to this dimension kind.
            rest.RemoveAll(p =>
                p.Key == 13
                || p.Key == 14
                || p.Key == 15
                || p.Key == 16
                || p.Key == 40
                || p.Key == 50
                || p.Key == 52
                || p.Key == 54
            );
            result.AddRange(rest);
            return result;
        }

        /// <summary>
        /// Takes out of the changes of an <c>entmod</c> what <c>entget</c> listed and the list gives back as it was, so that
        /// only what the list changes is written. A text written without its angle lists <c>(50 . 0.0)</c>; given back, it
        /// leaves the record without a group 50, where one put at the end of an ATTDEF was after its subclass and AutoCAD
        /// opened no such file. A code is unchanged when its groups have the listed values in the listed order, whatever
        /// order the codes come in among themselves. The colour, the layer and the other groups of the head are left in. Codes
        /// that are read together go together: an MTEXT's 1 and 3 and its 11 and 50, a SPLINE's points, knots and counts, the
        /// vertices of an LWPOLYLINE. A list that gives an MTEXT's words (1) or an LWPOLYLINE's points (10) and lacks another
        /// code of theirs that <c>entget</c> listed changes them: with every 42 removed the polyline has no bulges. An MTEXT
        /// given a new normal (210) turns with its 11 and 50. A DIMENSION loses the points and angles its kind has none of (a
        /// radial one has no group 13).
        /// </summary>
        /// <param name="type">The type of the entity.</param>
        /// <param name="record">The groups the entity has; not changed.</param>
        /// <param name="listed">The groups as <c>entget</c> lists them, prepared as the changes are.</param>
        /// <param name="changes">The groups of the list, which this takes from.</param>
        internal static void LeaveOutListed(
            string type,
            List<KeyValuePair<int, object>> record,
            List<KeyValuePair<int, object>> listed,
            List<KeyValuePair<int, object>> changes
        )
        {
            if (type == "DIMENSION")
            {
                changes.RemoveAll(p => IsOfAnotherDimension(record, p.Key) && !record.Exists(r => r.Key == p.Key));
            }

            // The solid of a region, body or solid of AC1027 or later is in the data store: what entget lists of it is not the record's.
            if (LispDrawing.IsSolidType(type) && !record.Exists(p => p.Key == 1))
            {
                changes.RemoveAll(p => p.Key == 1 || p.Key == 3 || p.Key == 70);
            }

            var read = new List<KeyValuePair<int, object>>(changes);
            var done = new List<int>();

            foreach (int code in read.ConvertAll(p => p.Key))
            {
                if (done.Contains(code) || IsHeadCode(code))
                {
                    continue;
                }

                int[] together = ReadTogether(type, code);
                done.AddRange(together);

                // The group that carries the set: with it in the list, a code of the set taken out of the list is taken out.
                int carrier =
                    type == "LWPOLYLINE" && together.Contains(10) ? 10
                    : type == "MTEXT" && together.Contains(1) ? 1
                    : -1;

                if (
                    read.Exists(p => p.Key == carrier)
                    && together.Any(c => listed.Exists(p => p.Key == c) && !read.Exists(p => p.Key == c))
                )
                {
                    continue;
                }

                // A new normal turns an MTEXT's direction, which its angle gives in the plane of the normal.
                if (
                    type == "MTEXT"
                    && together.Contains(11)
                    && read.Exists(p => p.Key == 210)
                    && !SameGroups(read, listed, 210)
                )
                {
                    continue;
                }

                // Elsewhere a code of the set the list leaves out says nothing.
                if (together.All(c => !read.Exists(p => p.Key == c) || SameGroups(read, listed, c)))
                {
                    changes.RemoveAll(p => together.Contains(p.Key));
                }
            }
        }

        /// <summary>The codes whose groups say one thing with those of <paramref name="code"/>, itself among them.</summary>
        private static int[] ReadTogether(string type, int code)
        {
            int[][] sets =
                type == "MTEXT" ? new[] { new[] { 1, 3 }, new[] { 11, 50 } }
                : type == "SPLINE" ? new[] { new[] { 10, 11, 40, 41, 72, 73, 74 } }
                : type == "LEADER" ? new[] { new[] { 10, 76 } }
                : type == "LWPOLYLINE" ? new[] { new[] { 10, 40, 41, 42, 91, 90 } }
                : type == "ATTRIB" || type == "ATTDEF" ? new[] { new[] { 2, 280 } }
                : new int[0][];

            return Array.Find(sets, set => set.Contains(code)) ?? new[] { code };
        }

        /// <summary>Whether the knots (group 40) of a SPLINE's groups never fall from one to the next.</summary>
        /// <param name="record">The groups of the spline.</param>
        /// <returns>True when each knot is the one before or more.</returns>
        internal static bool KnotsRise(List<KeyValuePair<int, object>> record)
        {
            double before = double.NegativeInfinity;

            foreach (KeyValuePair<int, object> pair in record)
            {
                if (pair.Key == 40)
                {
                    double knot = ToDouble(pair.Value, before);

                    if (knot < before - Tolerance.Default.EqualPoint)
                    {
                        return false;
                    }

                    before = knot;
                }
            }

            return true;
        }

        /// <summary>Whether a DIMENSION's record is of a kind that has no group of a code entget lists for every kind.</summary>
        private static bool IsOfAnotherDimension(List<KeyValuePair<int, object>> record, int code)
        {
            if (code != 13 && code != 14 && code != 15 && code != 16 && code != 40 && code != 50)
            {
                return false;
            }

            switch (FlagsOf(record) & 15)
            {
                case 0:
                    return code != 13 && code != 14 && code != 50;
                case 1:
                case 6:
                    return code != 13 && code != 14;
                case 2:
                    return code != 13 && code != 14 && code != 15 && code != 16;
                case 3:
                case 4:
                    return code != 15 && code != 40;
                case 5:
                    return code != 13 && code != 14 && code != 15;
                default:
                    return false;
            }
        }

        /// <summary>Whether two lists have the same values of a code, as many of them and in the same order.</summary>
        /// <param name="given">One list.</param>
        /// <param name="listed">The other.</param>
        /// <param name="code">The code.</param>
        /// <returns>True when the groups of the code agree.</returns>
        internal static bool SameGroups(
            List<KeyValuePair<int, object>> given,
            List<KeyValuePair<int, object>> listed,
            int code
        )
        {
            var a = given.FindAll(p => p.Key == code);
            var b = listed.FindAll(p => p.Key == code);
            return a.Count == b.Count && a.Zip(b, (x, y) => SameValue(y.Value, x.Value)).All(equal => equal);
        }

        /// <summary>
        /// Keeps a point of two coordinates so: where the record held a point of a code with two (the clip boundary of an IMAGE
        /// or a WIPEOUT, the centres of a VIEWPORT), the list's third coordinate is not written.
        /// </summary>
        /// <param name="before">The groups the entity had.</param>
        /// <param name="record">The groups it has after the changes.</param>
        internal static void KeepFlatPoints(
            List<KeyValuePair<int, object>> before,
            List<KeyValuePair<int, object>> record
        )
        {
            for (int i = 0; i < record.Count; i++)
            {
                if (
                    record[i].Value is double[] point
                    && point.Length == 3
                    && before.Exists(p => p.Key == record[i].Key && p.Value is double[] flat && flat.Length == 2)
                )
                {
                    record[i] = Pair(record[i].Key, new[] { point[0], point[1] });
                }
            }
        }

        /// <summary>Whether a value of a list is the very value listed: a default given back, not a measure near it.</summary>
        private static bool SameValue(object listed, object given)
        {
            if (listed is double[] a && given is double[] b)
            {
                return a.SequenceEqual(b);
            }

            if (listed is int || listed is double)
            {
                return (given is int || given is double)
                    && Convert
                        .ToDouble(listed, CultureInfo.InvariantCulture)
                        .Equals(Convert.ToDouble(given, CultureInfo.InvariantCulture));
            }

            // Each entget makes its entity names anew: two are one where their handles are.
            if (listed is LispEntityName x && given is LispEntityName y)
            {
                return string.Equals(x.Handle, y.Handle, StringComparison.OrdinalIgnoreCase);
            }

            return Equals(listed, given);
        }

        /// <summary>
        /// Puts the groups of a list into the groups of a record, as <c>entmod</c> does: a group replaces the first group of its
        /// code the record has, a group the record lacks is put where AutoCAD's list has it (a header group such as the colour
        /// after the layer, a group of the body before the first group the order of its type puts after it). A code the list gives
        /// twice has the last value, as AutoCAD takes it (<c>(append (entget e) '((62 . 5) (62 . 6)))</c> makes the colour 6),
        /// except a code the entity has several of (the vertices of a polyline, the knots of a spline). A colour 256 or a linetype
        /// <c>ByLayer</c> is no group: it takes the entity's own out (AutoCAD 2021, feed dcd). An LWPOLYLINE that is given
        /// vertices has all its vertices replaced by them, its count set to match.
        /// </summary>
        internal static void Apply(
            string type,
            List<KeyValuePair<int, object>> record,
            List<KeyValuePair<int, object>> changes
        )
        {
            changes = Settled(type, record, changes);
            var taken = new List<int>();

            if (type == "LWPOLYLINE" && changes.Exists(p => p.Key == 10))
            {
                int first = record.FindIndex(p => p.Key == 10);
                int where = first < 0 ? record.Count : first;
                record.RemoveAll(p => p.Key == 10 || p.Key == 40 || p.Key == 41 || p.Key == 42 || p.Key == 91);
                where = Math.Min(where, record.Count);
                var vertices = new List<KeyValuePair<int, object>>();
                int count = 0;

                foreach (KeyValuePair<int, object> pair in changes)
                {
                    if (pair.Key == 10 || pair.Key == 40 || pair.Key == 41 || pair.Key == 42 || pair.Key == 91)
                    {
                        vertices.Add(pair);
                        count += pair.Key == 10 ? 1 : 0;
                    }
                }

                record.InsertRange(where, vertices);
                changes = changes.FindAll(p =>
                    !(p.Key == 10 || p.Key == 40 || p.Key == 41 || p.Key == 42 || p.Key == 91 || p.Key == 90)
                );
                int counted = record.FindIndex(p => p.Key == 90);

                if (counted >= 0)
                {
                    record[counted] = Pair(90, count);
                }
                else
                {
                    int start = BodyStart(record);
                    int insertAt = start < record.Count && record[start].Key == 100 ? start + 1 : start;
                    record.Insert(insertAt, Pair(90, count));
                }
            }

            if (type == "LEADER")
            {
                ReplaceRepeated(record, ref changes, 10, 76, r => r.Count);
            }
            else if (type == "SPLINE")
            {
                if (changes.Exists(p => p.Key == 72))
                {
                    ReplaceRepeated(record, ref changes, 40, 72, r => FirstIndexOfAny(r, 41, 10, 11));
                }

                if (changes.Exists(p => p.Key == 73))
                {
                    if (changes.Exists(p => p.Key == 41))
                    {
                        ReplaceRepeated(record, ref changes, 41, -1, r => FirstIndexOfAny(r, 10, 11));
                    }
                    else if (changes.Exists(p => p.Key == 70 && p.Value is int flags && (flags & 4) == 0))
                    {
                        record.RemoveAll(p => p.Key == 41);
                    }

                    ReplaceRepeated(record, ref changes, 10, 73, r => FirstIndexOfAny(r, 11));
                }

                if (changes.Exists(p => p.Key == 74))
                {
                    ReplaceRepeated(record, ref changes, 11, 74, r => r.Count);
                }
            }

            List<KeyValuePair<int, object>> ltypeDashes = null;
            bool replaceLtypeDashes = false;

            if (type == "LTYPE")
            {
                bool hasDashGroups = changes.Exists(p => IsLtypeDashCode(p.Key));
                bool zeroDashCount = changes.Exists(p => p.Key == 73 && p.Value is int n && n == 0);

                if (hasDashGroups || zeroDashCount)
                {
                    replaceLtypeDashes = true;
                    ltypeDashes = changes.FindAll(p => IsLtypeDashCode(p.Key));
                    changes = changes.FindAll(p => !IsLtypeDashCode(p.Key));
                }
            }

            bool splitAttribute280 = false;
            KeyValuePair<int, object>? attributeVersion = null;
            KeyValuePair<int, object>? attributeLock = null;

            if ((type == "ATTRIB" || type == "ATTDEF") && changes.Exists(p => p.Key == 280))
            {
                int changeTag = changes.FindIndex(p => p.Key == 2);

                if (changeTag >= 0)
                {
                    splitAttribute280 = true;

                    for (int i = 0; i < changes.Count; i++)
                    {
                        if (changes[i].Key == 280)
                        {
                            if (i > changeTag)
                            {
                                attributeLock = changes[i];
                            }
                            else
                            {
                                attributeVersion = changes[i];
                            }
                        }
                    }

                    changes = changes.FindAll(p => p.Key != 280);
                }
            }

            foreach (KeyValuePair<int, object> change in changes)
            {
                int at = -1;

                for (int i = 0; i < record.Count && at < 0; i++)
                {
                    if (record[i].Key == change.Key && !taken.Contains(i))
                    {
                        at = i;
                    }
                }

                if (at >= 0)
                {
                    record[at] = change;
                    taken.Add(at);
                    continue;
                }

                int placed = Place(type, record, change);

                for (int i = 0; i < taken.Count; i++)
                {
                    if (taken[i] >= placed)
                    {
                        taken[i]++;
                    }
                }

                taken.Add(placed);
            }

            if (splitAttribute280)
            {
                ApplyAttribute280(record, attributeVersion, attributeLock);
            }

            if (replaceLtypeDashes)
            {
                int firstDash = record.FindIndex(p => IsLtypeDashCode(p.Key));
                int where = firstDash < 0 ? record.Count : firstDash;
                record.RemoveAll(p => IsLtypeDashCode(p.Key));
                where = Math.Min(where, record.Count);
                record.InsertRange(where, ltypeDashes);
            }

            // AutoCAD 2021 (probe3-details): shortening an MTEXT's text drops surplus old group-3 chunks.
            if (type == "MTEXT" && changes.Exists(p => p.Key == 1 || p.Key == 3))
            {
                for (int i = record.Count - 1; i >= 0; i--)
                {
                    if (record[i].Key == 3 && !taken.Contains(i))
                    {
                        record.RemoveAt(i);
                    }
                }
            }
        }

        /// <summary>
        /// The groups of a list <see cref="Apply"/> puts in: a code given twice only by its last group, unless the entity has
        /// several of that code (two or more in its record, or the chunks of an MTEXT, the points and knots of a SPLINE, the
        /// vertices of an LWPOLYLINE); a colour 256 or a linetype ByLayer not at all, the entity's own group of that code taken out
        /// of the record instead.
        /// </summary>
        private static List<KeyValuePair<int, object>> Settled(
            string type,
            List<KeyValuePair<int, object>> record,
            List<KeyValuePair<int, object>> changes
        )
        {
            var held = new Dictionary<int, int>();

            foreach (KeyValuePair<int, object> pair in record)
            {
                held[pair.Key] = held.TryGetValue(pair.Key, out int count) ? count + 1 : 1;
            }

            var kept = new List<KeyValuePair<int, object>>(changes.Count);

            if (type == "HATCH")
            {
                // AutoCAD 2021 (probe-r2b, probe-r3): HATCH header groups (8, 62, ...) take the last value, while
                // AcDbHatch body groups (53, 40, 52, 41, ...) are read first-wins and ignore trailing appended duplicates.
                var lastHead = new Dictionary<int, int>();

                for (int i = 0; i < changes.Count; i++)
                {
                    if (IsHeadCode(changes[i].Key))
                    {
                        lastHead[changes[i].Key] = i;
                    }
                }

                var bodyTaken = new Dictionary<int, int>();

                for (int i = 0; i < changes.Count; i++)
                {
                    int code = changes[i].Key;

                    if (IsHeadCode(code))
                    {
                        if (lastHead[code] == i)
                        {
                            kept.Add(changes[i]);
                        }

                        continue;
                    }

                    int limit = held.TryGetValue(code, out int existing) ? existing : 1;
                    bodyTaken.TryGetValue(code, out int used);

                    if (used < limit)
                    {
                        bodyTaken[code] = used + 1;
                        kept.Add(changes[i]);
                    }
                }
            }
            else
            {
                // From the end, so that the last group of a code is the one kept; the groups come back in their order.
                var seen = new HashSet<int>();

                for (int i = changes.Count - 1; i >= 0; i--)
                {
                    int code = changes[i].Key;

                    if (!seen.Add(code) && !Repeats(type, code, held))
                    {
                        continue;
                    }

                    kept.Add(changes[i]);
                }

                kept.Reverse();
            }
            var result = new List<KeyValuePair<int, object>>(kept.Count);

            foreach (KeyValuePair<int, object> pair in kept)
            {
                bool byLayer =
                    (pair.Key == 62 && pair.Value is int color && color == 256)
                    || (
                        pair.Key == 6
                        && pair.Value is string linetype
                        && string.Equals(linetype, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    );

                if (byLayer)
                {
                    record.RemoveAll(p => p.Key == pair.Key);
                }
                else
                {
                    result.Add(pair);
                }
            }

            return result;
        }

        /// <summary>Whether an entity of a type has several groups of a code: its record gives two or more, or the type is one whose list repeats it.</summary>
        private static bool Repeats(string type, int code, Dictionary<int, int> held)
        {
            if (held.TryGetValue(code, out int count) && count > 1)
            {
                return true;
            }

            switch (type)
            {
                case "MTEXT":
                    return code == 3;
                case "LEADER":
                    return code == 10;
                case "SPLINE":
                    return code == 10 || code == 11 || code == 40 || code == 41;
                case "LWPOLYLINE":
                    return code == 10 || code == 40 || code == 41 || code == 42 || code == 91;
                case "ATTRIB":
                case "ATTDEF":
                    return code == 280;
                case "LTYPE":
                    return IsLtypeDashCode(code);
                default:
                    return false;
            }
        }

        private static int FirstIndexOfAny(List<KeyValuePair<int, object>> record, params int[] codes)
        {
            for (int i = 0; i < record.Count; i++)
            {
                if (Array.IndexOf(codes, record[i].Key) >= 0)
                {
                    return i;
                }
            }

            return record.Count;
        }

        /// <summary>
        /// Replaces every occurrence of a repeated group <paramref name="code"/> in <paramref name="record"/> with the
        /// sequence given in <paramref name="changes"/> (shrinking or growing in place) and syncs <paramref name="countCode"/>
        /// when non-negative, leaving existing groups intact when <paramref name="changes"/> neither supplies
        /// <paramref name="code"/> nor zeroes <paramref name="countCode"/>.
        /// </summary>
        private static void ReplaceRepeated(
            List<KeyValuePair<int, object>> record,
            ref List<KeyValuePair<int, object>> changes,
            int code,
            int countCode,
            Func<List<KeyValuePair<int, object>>, int> fallbackIndex
        )
        {
            bool hasValues = changes.Exists(p => p.Key == code);
            bool zeroCount = countCode >= 0 && changes.Exists(p => p.Key == countCode && p.Value is int n && n == 0);

            if (!hasValues && !zeroCount)
            {
                return;
            }

            int first = record.FindIndex(p => p.Key == code);
            int where = first < 0 ? fallbackIndex(record) : first;
            record.RemoveAll(p => p.Key == code);
            where = Math.Min(where, record.Count);

            List<KeyValuePair<int, object>> replacement = changes.FindAll(p => p.Key == code);
            record.InsertRange(where, replacement);
            changes = changes.FindAll(p => p.Key != code && (countCode < 0 || p.Key != countCode));

            if (countCode >= 0)
            {
                int counted = record.FindIndex(p => p.Key == countCode);

                if (counted >= 0)
                {
                    record[counted] = Pair(countCode, replacement.Count);
                }
                else
                {
                    record.Insert(where, Pair(countCode, replacement.Count));
                }
            }
        }

        private static bool IsLtypeDashCode(int code)
        {
            switch (code)
            {
                case 49:
                case 74:
                case 75:
                case 340:
                case 46:
                case 50:
                case 44:
                case 45:
                case 9:
                    return true;
                default:
                    return false;
            }
        }

        private static void ApplyAttribute280(
            List<KeyValuePair<int, object>> record,
            KeyValuePair<int, object>? version,
            KeyValuePair<int, object>? locked
        )
        {
            int tag = record.FindIndex(p => p.Key == 2);

            if (version.HasValue)
            {
                int existing = -1;

                for (int i = 0; i < (tag >= 0 ? tag : record.Count); i++)
                {
                    if (record[i].Key == 280)
                    {
                        existing = i;
                        break;
                    }
                }

                if (existing >= 0)
                {
                    record[existing] = version.Value;
                }
                else
                {
                    int insertAt = tag >= 0 ? tag : record.Count;
                    record.Insert(insertAt, version.Value);

                    if (tag >= 0)
                    {
                        tag++;
                    }
                }
            }

            if (locked.HasValue)
            {
                int firstPost = -1;

                for (int i = record.Count - 1; i > tag; i--)
                {
                    if (record[i].Key == 280)
                    {
                        if (firstPost >= 0)
                        {
                            record.RemoveAt(firstPost);
                        }

                        firstPost = i;
                    }
                }

                if (firstPost >= 0)
                {
                    record[firstPost] = locked.Value;
                }
                else
                {
                    record.Add(locked.Value);
                }
            }
        }

        /// <summary>
        /// The object an MTEXT embeds (101 on) as the file has it, with what it repeats of the MTEXT brought up to date where the
        /// MTEXT's groups changed, as the library writes it when it moves one: its attachment (70), direction (10), location (11),
        /// width (40) and height (41, and the height of all the columns, 43, where they are not of heights of their own). An
        /// MTEXT of R2018 moved 7 to the right has 7 in its 10 and in the 11 of the object. Empty where it embeds none.
        /// </summary>
        /// <param name="groups">The groups of the record as the file holds them.</param>
        /// <param name="before">The groups of the MTEXT, before the change.</param>
        /// <param name="record">Its groups after it.</param>
        /// <returns>The groups to write after <paramref name="record"/>.</returns>
        internal static List<KeyValuePair<int, string>> EmbeddedAfter(
            IReadOnlyList<DxfTypedValue> groups,
            List<KeyValuePair<int, object>> before,
            List<KeyValuePair<int, object>> record
        )
        {
            var tail = new List<KeyValuePair<int, string>>();

            for (int i = 0; i < groups.Count && groups[i].TypeCode != 0 && groups[i].TypeCode != 1001; i++)
            {
                if (tail.Count > 0 || groups[i].TypeCode == 101)
                {
                    tail.Add(new KeyValuePair<int, string>(groups[i].TypeCode, groups[i].Value));
                }
            }

            if (tail.Count == 0)
            {
                return tail;
            }

            // Its 71 is the type of its columns, 2 for dynamic ones, and its 73 whether they are all of one height.
            bool ownHeights =
                tail.Exists(g => g.Key == 71 && g.Value.Trim() == "2")
                && tail.Exists(g => g.Key == 73 && g.Value.Trim() == "0");
            Repeat(70, 71);
            Repeat(10, 11);
            Repeat(11, 10);
            Repeat(40, 41);
            Repeat(41, 46);

            if (!ownHeights)
            {
                Repeat(43, 46);
            }

            return tail;

            void Repeat(int embedded, int code)
            {
                KeyValuePair<int, object> now = record.Find(p => p.Key == code);

                if (now.Value == null || SameValue(before.Find(p => p.Key == code).Value ?? string.Empty, now.Value))
                {
                    return;
                }

                foreach (KeyValuePair<int, string> group in ToGroups("MTEXT", new[] { Pair(embedded, now.Value) }))
                {
                    int at = tail.FindIndex(g => g.Key == group.Key);

                    if (at >= 0)
                    {
                        tail[at] = group;
                    }
                }
            }
        }

        /// <summary>Puts a group the record lacks where its type's order has it; gives where it went.</summary>
        private static int Place(string type, List<KeyValuePair<int, object>> record, KeyValuePair<int, object> pair)
        {
            int start = BodyStart(record);

            if (pair.Key != 100 && IsHeadCode(pair.Key))
            {
                record.Insert(start, pair);
                return start;
            }

            var body = record.GetRange(start, record.Count - start);
            List<Slot> slots = ListingSlotsOf(type, body);
            int slotOf = slots.FindIndex(s => s.Code == pair.Key);

            if (slotOf < 0)
            {
                record.Add(pair);
                return record.Count - 1;
            }

            // Which slot each group of the body fills, the groups taken in the order of the slots as Merge takes them.
            var ranks = new int[body.Count];

            for (int i = 0; i < ranks.Length; i++)
            {
                ranks[i] = int.MaxValue;
            }

            var left = new List<int>();

            for (int i = 0; i < body.Count; i++)
            {
                left.Add(i);
            }

            for (int s = 0; s < slots.Count; s++)
            {
                for (int k = 0; k < left.Count; k++)
                {
                    KeyValuePair<int, object> candidate = body[left[k]];

                    if (
                        slots[s].Code == candidate.Key
                        && (slots[s].Code != 100 || Same(candidate.Value, (string)slots[s].Value))
                    )
                    {
                        ranks[left[k]] = s;
                        left.RemoveAt(k);
                        break;
                    }
                }
            }

            for (int i = 0; i < body.Count; i++)
            {
                if (ranks[i] != int.MaxValue && ranks[i] > slotOf)
                {
                    record.Insert(start + i, pair);
                    return start + i;
                }
            }

            // A group of a second subclass of a name the record has once brings its marker: the second AcDbText of a text before
            // its 73. A class the record lacks is never added: a MINSERT is AcDbMInsertBlock, and AutoCAD 2021 refuses a file that
            // also calls it AcDbBlockReference.
            int mark = slots.FindLastIndex(slotOf, s => s.Code == 100);
            int held = mark < 0 ? 0 : body.Count(p => p.Key == 100 && Same(p.Value, (string)slots[mark].Value));

            if (held > 0 && held < slots.Take(mark + 1).Count(s => s.Code == 100 && Equals(s.Value, slots[mark].Value)))
            {
                record.Add(Pair(100, slots[mark].Value));
            }

            record.Add(pair);
            return record.Count - 1;
        }

        internal static bool IsHeadCode(int code)
        {
            switch (code)
            {
                case 6:
                case 8:
                case 48:
                case 60:
                case 62:
                case 284:
                case 347:
                case 370:
                case 420:
                case 430:
                case 440:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// An LWPOLYLINE's body: the count, the flags, the constant width, elevation and thickness, then each vertex as its
        /// point and its start width, end width, bulge and identifier (0 where it has none), then the extrusion.
        /// </summary>
        private static List<KeyValuePair<int, object>> Polyline(List<KeyValuePair<int, object>> body)
        {
            var result = new List<KeyValuePair<int, object>>(body.Count * 2);
            var vertices = new List<List<KeyValuePair<int, object>>>();
            var rest = new List<KeyValuePair<int, object>>();
            object count = null;
            object flags = null;
            object constant = null;
            object elevation = null;
            object thickness = null;
            object extrusion = null;
            bool marker = false;
            List<KeyValuePair<int, object>> vertex = null;

            foreach (KeyValuePair<int, object> pair in body)
            {
                switch (pair.Key)
                {
                    case 100 when !marker && Same(pair.Value, "AcDbPolyline"):
                        marker = true;
                        break;
                    case 90 when count == null:
                        count = pair.Value;
                        break;
                    case 70 when flags == null:
                        flags = pair.Value;
                        break;
                    case 43 when constant == null:
                        constant = pair.Value;
                        break;
                    case 38 when elevation == null:
                        elevation = pair.Value;
                        break;
                    case 39 when thickness == null:
                        thickness = pair.Value;
                        break;
                    case 210:
                        extrusion = pair.Value;
                        break;
                    case 10:
                        vertex = new List<KeyValuePair<int, object>> { pair };
                        vertices.Add(vertex);
                        break;
                    case 40:
                    case 41:
                    case 42:
                    case 91:
                        if (vertex != null)
                        {
                            vertex.Add(pair);
                        }
                        else
                        {
                            rest.Add(pair);
                        }

                        break;
                    default:
                        rest.Add(pair);
                        break;
                }
            }

            double defaultWidth =
                constant is double cw ? cw
                : constant is int ci ? ci
                : 0.0;
            var startWidths = new double[vertices.Count];
            var endWidths = new double[vertices.Count];

            for (int i = 0; i < vertices.Count; i++)
            {
                List<KeyValuePair<int, object>> v = vertices[i];
                int at40 = v.FindIndex(p => p.Key == 40);
                int at41 = v.FindIndex(p => p.Key == 41);
                startWidths[i] = at40 >= 0 ? ToDouble(v[at40].Value, defaultWidth) : defaultWidth;
                endWidths[i] = at41 >= 0 ? ToDouble(v[at41].Value, defaultWidth) : defaultWidth;
            }

            // AutoCAD 2021 (01-entget-types.txt [LWPOLYLINE-cmd], 02-entmod-entupd.txt [LWPOLYLINE-constw], probe.txt):
            // Emit group 43 only when every vertex shares one constant width, and fill omitted vertex 40/41 from 43.
            bool uniformWidth = true;
            double uniformValue = vertices.Count > 0 ? startWidths[0] : defaultWidth;

            for (int i = 0; i < vertices.Count; i++)
            {
                if (Math.Abs(startWidths[i] - uniformValue) > 1e-9 || Math.Abs(endWidths[i] - uniformValue) > 1e-9)
                {
                    uniformWidth = false;
                    break;
                }
            }

            result.Add(Pair(100, "AcDbPolyline"));
            result.Add(Pair(90, count ?? vertices.Count));
            result.Add(Pair(70, flags ?? 0));

            if (uniformWidth)
            {
                result.Add(Pair(43, uniformValue));
            }

            result.Add(Pair(38, elevation ?? 0.0));
            result.Add(Pair(39, thickness ?? 0.0));

            for (int i = 0; i < vertices.Count; i++)
            {
                List<KeyValuePair<int, object>> v = vertices[i];
                result.Add(v[0]);
                result.Add(Pair(40, startWidths[i]));
                result.Add(Pair(41, endWidths[i]));
                int at42 = v.FindIndex(p => p.Key == 42);
                int at91 = v.FindIndex(p => p.Key == 91);
                result.Add(at42 >= 0 ? v[at42] : Pair(42, 0.0));
                result.Add(at91 >= 0 ? v[at91] : Pair(91, 0));
            }

            result.AddRange(rest);
            result.Add(Pair(210, extrusion ?? Up));
            return result;
        }

        #endregion

        #region To LISP

        /// <summary>The list <c>entget</c> gives: <c>(-1 . ename)</c>, <c>(0 . type)</c> and the groups, each a pair, a point's coordinates as the rest of its list.</summary>
        internal static object ToList(
            LispEntityName name,
            string type,
            IReadOnlyList<KeyValuePair<int, object>> pairs,
            IReadOnlyList<KeyValuePair<string, List<KeyValuePair<int, object>>>> extended = null
        )
        {
            var items = new List<object>(pairs.Count + 3) { new LispCons(-1, name), new LispCons(0, type) };

            foreach (KeyValuePair<int, object> pair in pairs)
            {
                items.Add(ToItem(pair));
            }

            if (extended != null && extended.Count > 0)
            {
                var applications = new List<object>();

                foreach (KeyValuePair<string, List<KeyValuePair<int, object>>> application in extended)
                {
                    var entries = new List<object> { application.Key };

                    foreach (KeyValuePair<int, object> pair in application.Value)
                    {
                        entries.Add(ToItem(pair));
                    }

                    applications.Add(LispInterpreter.ListOf(entries));
                }

                items.Add(new LispCons(-3, LispInterpreter.ListOf(applications)));
            }

            return LispInterpreter.ListOf(items);
        }

        /// <summary>One group as a list item: <c>(code . value)</c>, or <c>(code x y z)</c> for a point.</summary>
        internal static object ToItem(KeyValuePair<int, object> pair)
        {
            if (pair.Value is double[] point)
            {
                var coordinates = new List<object>(point.Length + 1) { pair.Key };

                foreach (double coordinate in point)
                {
                    coordinates.Add(coordinate);
                }

                return LispInterpreter.ListOf(coordinates);
            }

            return new LispCons(pair.Key, pair.Value);
        }

        #endregion

        #region From LISP

        private static double ToDouble(object value, double fallback) =>
            value is double d ? d
            : value is int i ? i
            : fallback;

        /// <summary>Formats AutoCAD's <c>bad DXF group: ...</c> error for an invalid group item.</summary>
        internal static LispException BadGroup(object item) =>
            new LispException("bad DXF group: " + LispInterpreter.Print(item, true));

        /// <summary>
        /// Takes the groups of a list as <c>entmod</c> and <c>entmake</c> are given them, each <c>(code . value)</c> or
        /// <c>(code x y z)</c>; false for a list that is no list of groups, a code that is no whole number, or a value of the wrong
        /// kind for its code (a string for a real, a whole number for a text, a point of one coordinate). A whole number given for
        /// a real is taken as one. The extended data of group -3 is returned as it was given.
        /// </summary>
        internal static bool TryRead(object list, out List<KeyValuePair<int, object>> pairs) =>
            TryReadCore(list, false, out pairs);

        /// <summary>
        /// Reads an entity or record association list for <c>entmod</c>, <c>entmake</c> and <c>entmakex</c>, throwing
        /// <c>bad DXF group: ...</c> on any non-pair element, non-integer group code, out-of-range code (&gt;= 1000),
        /// invalid negative code or wrong value type (AutoCAD 2021). Returns false only for an empty list.
        /// </summary>
        internal static bool ReadEntityList(object list, out List<KeyValuePair<int, object>> pairs) =>
            TryReadCore(list, true, out pairs);

        private static bool TryReadCore(object list, bool throwOnBadGroup, out List<KeyValuePair<int, object>> pairs)
        {
            pairs = new List<KeyValuePair<int, object>>();
            object cell = list;

            while (cell is LispCons item)
            {
                if (!(item.Car is LispCons group) || !(group.Car is int code))
                {
                    if (throwOnBadGroup)
                    {
                        throw BadGroup(item.Car);
                    }

                    return false;
                }

                if (throwOnBadGroup && code >= 1000)
                {
                    throw BadGroup(item.Car);
                }

                object value = group.Cdr;
                KeyValuePair<int, object> pair;

                if (code == -3)
                {
                    pair = Pair(code, value);
                }
                else if (value is LispCons)
                {
                    if (!TryPoint(value, out double[] point))
                    {
                        if (throwOnBadGroup)
                        {
                            throw BadGroup(item.Car);
                        }

                        return false;
                    }

                    pair = Pair(code, point);
                }
                else
                {
                    // A string handed to the drawing holds the characters of its \U+XXXX escapes, names and texts alike.
                    object taken =
                        value is string text ? LispPrinter.Store(text)
                        : value is double number && IsLongInteger(code) ? CutToInteger(number)
                        : value;

                    // Of a colour (420 to 429) AutoCAD 2021 keeps the low 24 bits: (420 . -5) is 16777211.
                    pair = Pair(code, code >= 420 && code <= 429 && taken is int colour ? colour & 0xFFFFFF : taken);
                }

                if (throwOnBadGroup && !ValidEntityGroup(pair))
                {
                    throw BadGroup(item.Car);
                }

                pairs.Add(pair);
                cell = item.Cdr;
            }

            return cell == null && pairs.Count > 0 && (throwOnBadGroup || pairs.TrueForAll(p => Valid(p)));
        }

        /// <summary>Whether a code holds a 32-bit integer.</summary>
        private static bool IsLongInteger(int code) =>
            (code >= 90 && code <= 99) || (code >= 420 && code <= 429) || (code >= 440 && code <= 459);

        // AutoCAD 2021 takes a real where a code holds a 32-bit integer (not a 16-bit one), cut towards nought: (420 . 100.7)
        // is 100, and a number no 32-bit integer holds is 0.
        internal static int CutToInteger(double number) =>
            number > int.MinValue - 1.0 && number < int.MaxValue + 1.0 ? (int)number : 0;

        /// <summary>
        /// Whether a group's value has the LISP type AutoCAD 2021 requires for its code in <c>entmod</c>/<c>entmake</c>/<c>entmakex</c>.
        /// Finite-number and control-character storability checks stay in <see cref="CanWrite"/> so they return nil instead of throwing.
        /// </summary>
        private static bool ValidEntityGroup(KeyValuePair<int, object> pair)
        {
            int code = pair.Key;
            object value = pair.Value;

            if (code < 0)
            {
                switch (code)
                {
                    case -1:
                    case -2:
                    case -5:
                        return value is LispEntityName;
                    case -3:
                        return value is LispCons || value == null;
                    case -4:
                        return value is string;
                    default:
                        return false;
                }
            }

            if (IsPointStart(code))
            {
                return value is double[];
            }

            switch (KindOf(code))
            {
                case Kind.Whole:
                    return value is int;
                case Kind.Real:
                    return value is int || value is double;
                case Kind.Pointer:
                    return value is LispEntityName;
                default:
                    return value is string;
            }
        }

        private static bool TryPoint(object list, out double[] point)
        {
            var values = new List<double>(3);
            object cell = list;
            point = null;

            while (cell is LispCons item)
            {
                if (item.Car is int whole)
                {
                    values.Add(whole);
                }
                else if (item.Car is double real)
                {
                    values.Add(real);
                }
                else
                {
                    return false;
                }

                cell = item.Cdr;
            }

            if (cell != null || values.Count < 2 || values.Count > 3)
            {
                return false;
            }

            point = values.ToArray();
            return true;
        }

        /// <summary>Whether the value of a group is of the kind its code holds.</summary>
        private static bool Valid(KeyValuePair<int, object> pair)
        {
            int code = pair.Key;
            object value = pair.Value;

            if (code < 0)
            {
                switch (code)
                {
                    case -1:
                    case -2:
                    case -5:
                        return value is LispEntityName;
                    case -3:
                        return value is LispCons || value == null;
                    case -4:
                        return value is string;
                    default:
                        // Any other negative code is read as it is: entmake, entmod and entmakex then refuse it with
                        // "bad DXF group" (RejectInvalidNegativeGroups) rather than a nil that names no group.
                        return true;
                }
            }

            if (IsPointStart(code))
            {
                return value is double[] point && Array.TrueForAll(point, IsFinite);
            }

            switch (KindOf(code))
            {
                case Kind.Whole:
                    return value is int;
                case Kind.Real:
                    return value is int || (value is double real && IsFinite(real));
                case Kind.Pointer:
                    return value is LispEntityName || value is string;
                default:
                    // A text may hold a line break (it is written in caret form); a name or other string may not.
                    return value is string text && (MayHoldText(code) || !HasControl(text));
            }
        }

        /// <summary>Whether a real is a number a file can hold: not infinite and not NaN.</summary>
        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        /// <summary>
        /// The groups of a list written as a record holds them: <paramref name="pairs"/> as codes and the text of their values, a
        /// point as its coordinates in groups of their own, an angle in degrees for a type that has them, an entity name as its handle.
        /// </summary>
        internal static List<KeyValuePair<int, string>> ToGroups(
            string type,
            IEnumerable<KeyValuePair<int, object>> pairs,
            bool keepsTurns = false
        )
        {
            bool degrees = HasAngles(type);
            var groups = new List<KeyValuePair<int, string>>();
            bool elevated = false;

            foreach (KeyValuePair<int, object> pair in pairs)
            {
                int code = pair.Key;

                if (code < 0)
                {
                    continue;
                }

                switch (pair.Value)
                {
                    case double[] point:
                        // A HATCH's points (except its first elevation point), LWPOLYLINE vertices (code 10), VIEW center (10)
                        // and VPORT 2D points (10..15) are 2D in DXF.
                        int length =
                            (type == "HATCH" && (code == 11 || (code == 10 && elevated)))
                            || (type == "LWPOLYLINE" && code == 10)
                            || IsTable2DPoint(type, code)
                            || IsPlanePoint(type, code)
                                ? Math.Min(2, point.Length)
                                : point.Length;
                        elevated |= code == 10;

                        for (int i = 0; i < length; i++)
                        {
                            groups.Add(new KeyValuePair<int, string>(code + 10 * i, Number(point[i])));
                        }

                        break;
                    case double real:
                        groups.Add(
                            new KeyValuePair<int, string>(
                                code,
                                Number(degrees && IsAngle(code) ? AngleDegrees(type, code, real, keepsTurns) : real)
                            )
                        );
                        break;
                    case int whole:
                        groups.Add(
                            new KeyValuePair<int, string>(
                                code,
                                KindOf(code) == Kind.Real
                                    ? Number(
                                        degrees && IsAngle(code) ? AngleDegrees(type, code, whole, keepsTurns) : whole
                                    )
                                    // Of an LWPOLYLINE's flags AutoCAD 2021 keeps closed (1) and linetype generation (128).
                                    : (type == "LWPOLYLINE" && code == 70 ? whole & 129 : whole).ToString(
                                        CultureInfo.InvariantCulture
                                    )
                            )
                        );
                        break;
                    case LispEntityName name:
                        groups.Add(new KeyValuePair<int, string>(code, name.Handle));
                        break;
                    default:
                        string words = LispPrinter.Store((string)pair.Value);
                        groups.Add(
                            new KeyValuePair<int, string>(
                                code,
                                IsText(type, code) ? DxfReader.InCaretForm(words) : words
                            )
                        );
                        break;
                }
            }

            return groups;
        }

        /// <summary>
        /// Converts an angle in radians to DXF degrees, wrapping ARC start/end angles (50/51) and the rotation (50) of TEXT, MTEXT,
        /// ATTDEF, ATTRIB, INSERT and POINT into <c>[0, 360)</c> as AutoCAD 2021 does: 90 radians are listed back as 2.035.
        /// </summary>
        private static double AngleDegrees(string type, int code, double radians, bool keepsTurns)
        {
            bool wraps =
                keepsTurns ? false
                : type == "ARC" ? code == 50 || code == 51
                : code == 50 && type is "TEXT" or "MTEXT" or "ATTDEF" or "ATTRIB" or "INSERT" or "POINT";

            if (wraps)
            {
                double wrapped = CadUnits.NormalizeAngle(radians) * 180.0 / Math.PI;
                return wrapped >= 360.0 ? 0.0 : wrapped;
            }

            return radians * 180.0 / Math.PI;
        }

        /// <summary>A real as the text a file holds, with all the digits it has.</summary>
        internal static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        #endregion
    }
}
