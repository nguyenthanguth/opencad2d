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
    /// An ATTRIB or ATTDEF of several lines as AutoLISP sees it: after the lock of its position come the 71 (2 for an ATTRIB, 4
    /// for an ATTDEF), 72 and alignment point 11 of its lines, then <c>(101 . "Embedded Object")</c> and the groups of the MTEXT
    /// it is made of, which repeat codes of the attribute's own. All measured in AutoCAD 2021's console (2026-12-24).
    /// </summary>
    internal static partial class LispDrawing
    {
        // The groups of the embedded MTEXT in the order AutoCAD 2021's entget lists them, with what it gives a list or a record
        // that leaves one out; null where the value is worked out.
        private static readonly (int Code, object Value)[] EmbeddedOrder =
        {
            (10, null),
            (40, null),
            (41, 0.0),
            (46, 0.0),
            (71, 1),
            (72, 5),
            (3, null),
            (1, string.Empty),
            (7, "Standard"),
            (210, new[] { 0.0, 0.0, 1.0 }),
            (11, null),
            (42, 0.0),
            (43, 0.0),
            (50, null),
            (73, 1),
            (44, 1.0),
        };

        /// <summary>
        /// Takes the groups of its lines out of the list of an ATTRIB or ATTDEF: the 71, 72, 340 and 11 after its subclass marker,
        /// wherever the lock of the position (280) stands among them (the library writes it after them, AutoCAD before), and the
        /// embedded object, from the 101 up to the extended data. Null for a list with no embedded object, which is left as it is.
        /// </summary>
        private static List<KeyValuePair<int, object>> TakeLines(string type, List<KeyValuePair<int, object>> groups)
        {
            int embedded = type == "ATTRIB" || type == "ATTDEF" ? groups.FindIndex(p => p.Key == 101) : -1;

            if (embedded < 0)
            {
                return null;
            }

            int end = groups.FindIndex(embedded, p => p.Key == -3);
            end = end < 0 ? groups.Count : end;
            List<KeyValuePair<int, object>> lines = groups.GetRange(embedded, end - embedded);
            groups.RemoveRange(embedded, end - embedded);
            lines.InsertRange(0, TakeHeadOfLines(groups, true));
            return lines;
        }

        // Takes the 71, 72, 340 and 11 of the lines, after the attribute's marker, out of its own groups; of a list with no
        // lines only those it gives before the marker too, which would else take the place of the attribute's own.
        private static List<KeyValuePair<int, object>> TakeHeadOfLines(
            List<KeyValuePair<int, object>> groups,
            bool hasLines
        )
        {
            var before = new List<KeyValuePair<int, object>>();
            int marker = groups.FindIndex(p =>
                p.Key == 100 && (p.Value as string)?.StartsWith("AcDbAttribute", StringComparison.Ordinal) == true
            );

            for (int i = marker < 0 ? groups.Count : marker + 1; i < groups.Count && groups[i].Key != -3; )
            {
                int code = groups[i].Key;

                if (
                    (code == 71 || code == 72 || code == 340 || code == 11)
                    && (hasLines || groups.FindIndex(p => p.Key == code) < marker)
                )
                {
                    before.Add(groups[i]);
                    groups.RemoveAt(i);
                }
                else
                {
                    i++;
                }
            }

            return before;
        }

        // The background of the words, which an entget lists after the rest: its kind, colours, margin and transparency.
        private static readonly int[] BackgroundCodes = { 90, 63, 420, 421, 430, 431, 45, 441 };

        // AutoCAD 2021 reads the lines of a list only after the markers of its attribute, in their order.
        private static bool HasLineMarkers(string type, List<KeyValuePair<int, object>> given)
        {
            int embedded = given.FindIndex(p => p.Key == 101);
            return HasMarkersInOrder(
                given.Take(embedded).Where(p => p.Key == 100).Select(p => p.Value as string).ToList(),
                new[] { "AcDbEntity", "AcDbText", type == "ATTDEF" ? "AcDbAttributeDefinition" : "AcDbAttribute" }
            );
        }

        /// <summary>
        /// The groups an ATTRIB or ATTDEF made of a list is given after its own, from the lines of the list (see
        /// <see cref="TakeLines"/>) and the attribute's own groups, whose alignment point (11) is put where the lines stand (see
        /// <see cref="FitLines"/>). Null where a value cannot be written.
        /// </summary>
        private static List<KeyValuePair<int, string>> LineGroups(
            CadDocument document,
            string type,
            List<KeyValuePair<int, object>> own,
            List<KeyValuePair<int, object>> lines
        )
        {
            List<KeyValuePair<int, object>> fitted = FitLines(document, type, own, lines);
            // A second 11 would stay behind when the attribute is moved, and AutoCAD 2021 puts the lines where it is.
            fitted.RemoveAt(2);
            int marker = fitted.FindIndex(p => p.Key == 101);

            // As AutoCAD writes them: the style, the normal and the direction only where they are not the usual ones.
            for (int i = fitted.Count - 1; i > marker; i--)
            {
                object value = fitted[i].Value;

                if (
                    fitted[i].Key == 7 && "Standard".Equals(value as string, StringComparison.OrdinalIgnoreCase)
                    || fitted[i].Key == 210 && IsAxis((double[])value, 2)
                    || fitted[i].Key == 11 && IsAxis((double[])value, 0)
                )
                {
                    fitted.RemoveAt(i);
                }
            }

            return WrittenLines(type, fitted);
        }

        /// <summary>
        /// The lines of an attribute as AutoCAD 2021 makes them of a list, in the order <c>entget</c> lists them. The attribute
        /// has the last word: the MTEXT stands at the last alignment point (11) given, turned (50), in the plane (210, face down
        /// for a text mirrored back to front, 71), in the style (7) and at the height (40) of the attribute, its width (41)
        /// scaled as its own height becomes that one; its words open with the width factor of the attribute (41) where that is
        /// not one, <c>\W0.5000;</c>. Its attachment (71) becomes the justification (72 and 74) of the attribute: the words of an
        /// ATTRIB stay where they are and the point moves, those of an ATTDEF go to the point. What a value cannot be is the
        /// default. The alignment point of the attribute itself, <paramref name="own"/>, is put where the MTEXT stands.
        /// </summary>
        private static List<KeyValuePair<int, object>> FitLines(
            CadDocument document,
            string type,
            List<KeyValuePair<int, object>> own,
            List<KeyValuePair<int, object>> lines
        )
        {
            int marker = lines.FindIndex(p => p.Key == 101);
            List<KeyValuePair<int, object>> attribute = lines.GetRange(0, marker);
            List<KeyValuePair<int, object>> given = lines.GetRange(marker + 1, lines.Count - marker - 1);
            int Whole(List<KeyValuePair<int, object>> from, int code, int least, int most, int otherwise) =>
                LastOf(from, code) is int value && value >= least && value <= most ? value : otherwise;

            GeoVector3 plane =
                LastOf(own, 210) is double[] n && n.Length == 3
                    ? DxfEntity.UnitNormal(n)
                    : new GeoVector3(0.0, 0.0, 1.0);
            double turn = RealOf(own, 50, 0.0);
            GeoPoint3 tip = DxfEntity.OcsToWorld(plane, new GeoPoint3(Math.Cos(turn), Math.Sin(turn), 0.0));
            var along = new GeoVector3(tip.X, tip.Y, tip.Z);
            GeoVector3 normal = plane;

            // Back to front: the MTEXT is seen from behind.
            if ((Whole(own, 71, 0, int.MaxValue, 0) & 2) != 0)
            {
                along = new GeoVector3(-along.X, -along.Y, -along.Z);
                normal = new GeoVector3(-normal.X, -normal.Y, -normal.Z);
            }

            double height = RealOf(own, 40, 2.5);
            double before = RealOf(given, 40, height);
            double width = Math.Max(0.0, RealOf(given, 41, 0.0)) * (before > 0.0 ? height / before : 1.0);
            string style = LastOf(own, 7) as string ?? "Standard";
            string words = WithWidthFactor(
                string.Concat(given.Where(p => p.Key == 3 || p.Key == 1).Select(p => p.Value as string)),
                RealOf(own, 41, 1.0)
            );

            // The point of the lines is one of the world, the attribute's own is in its plane.
            GeoPoint3 at = LastOf(attribute, 11) is double[] held
                ? PointOf(held)
                : DxfEntity.OcsToWorld(plane, PointOf((LastOf(own, 11) ?? LastOf(own, 10)) as double[]));
            int across = Whole(own, 72, 0, int.MaxValue, 0);
            int up = Whole(own, 74, 0, int.MaxValue, 0);
            int attached = Whole(given, 71, 1, 9, 1);

            var made = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(71, type == "ATTDEF" ? 4 : 2),
                LispEntityData.Pair(72, LastOf(attribute, 72) ?? 0),
                LispEntityData.Pair(11, new[] { at.X, at.Y, at.Z }),
                LispEntityData.Pair(101, "Embedded Object"),
                LispEntityData.Pair(10, new[] { at.X, at.Y, at.Z }),
                LispEntityData.Pair(40, height),
                LispEntityData.Pair(41, width),
                LispEntityData.Pair(46, RealOf(given, 46, 0.0)),
                LispEntityData.Pair(71, attached),
                LispEntityData.Pair(72, Whole(given, 72, 1, 5, 5)),
                LispEntityData.Pair(1, words),
                LispEntityData.Pair(7, style),
                LispEntityData.Pair(210, new[] { normal.X, normal.Y, normal.Z }),
                LispEntityData.Pair(11, new[] { along.X, along.Y, along.Z }),
                LispEntityData.Pair(73, Whole(given, 73, 1, 2, 1)),
                LispEntityData.Pair(44, Math.Min(4.0, Math.Max(0.25, RealOf(given, 44, 1.0)))),
            };
            made.AddRange(given.Where(p => Array.IndexOf(BackgroundCodes, p.Key) >= 0));

            // A justification an MTEXT has none for (the baseline, aligned, fitted) leaves the attachment as it is.
            int wanted = across <= 2 && up >= 1 && up <= 3 ? (3 - up) * 3 + across + 1 : attached;

            if (wanted != attached)
            {
                made[8] = LispEntityData.Pair(71, wanted);

                if (type == "ATTRIB")
                {
                    DxfMText text = DxfMText.OfEmbedded(
                        WrittenLines(type, made.GetRange(4, made.Count - 4))
                            .Select(g => DxfTypedValue.Read(g.Key, g.Value))
                    );
                    MeasureLines(document, text, style, out double wide, out double high);
                    GeoVector3 upwards = normal.CrossProduct(along);
                    double right = ((wanted - 1) % 3 - (attached - 1) % 3) / 2.0 * (width > 0.0 ? width : wide);
                    double down = ((wanted - 1) / 3 - (attached - 1) / 3) / 2.0 * high;
                    at = new GeoPoint3(
                        at.X + along.X * right - upwards.X * down,
                        at.Y + along.Y * right - upwards.Y * down,
                        at.Z + along.Z * right - upwards.Z * down
                    );
                    made[2] = LispEntityData.Pair(11, new[] { at.X, at.Y, at.Z });
                    made[4] = LispEntityData.Pair(10, new[] { at.X, at.Y, at.Z });
                }
            }

            GeoPoint3 inPlane = DxfEntity.WorldToOcs(plane, at);
            PutAlignment(own, new[] { inPlane.X, inPlane.Y, inPlane.Z });
            return made;
        }

        private static GeoPoint3 PointOf(double[] at) =>
            at == null ? new GeoPoint3(0.0, 0.0, 0.0) : new GeoPoint3(at[0], at[1], at.Length > 2 ? at[2] : 0.0);

        // The words of an attribute open with its width factor, to four figures, where it is not one; one that is there goes.
        private static string WithWidthFactor(string words, double factor)
        {
            string code = "\\W" + factor.ToString("0.0000", CultureInfo.InvariantCulture) + ";";

            if (words.StartsWith("\\W", StringComparison.Ordinal))
            {
                int end = words.IndexOf(';');

                if (end > 2 && words.Substring(2, end - 2).All(c => c == '.' || (c >= '0' && c <= '9')))
                {
                    words = words.Substring(end + 1);
                }
            }

            return code == "\\W1.0000;" ? words : code + words;
        }

        // The groups of the lines as a record holds them, long words in pieces of 250 characters (3, the last 1). Null where a
        // value cannot be written.
        private static List<KeyValuePair<int, string>> WrittenLines(string type, List<KeyValuePair<int, object>> lines)
        {
            if (!LispEntityData.CanWrite(type, lines.Where(p => p.Key != 101)))
            {
                return null;
            }

            var written = new List<KeyValuePair<int, string>>();

            foreach (KeyValuePair<int, string> group in LispEntityData.ToGroups(type, lines))
            {
                if (group.Key == 1)
                {
                    written.AddRange(DxfMText.TextChunks(group.Value));
                }
                else
                {
                    written.Add(group);
                }
            }

            return written;
        }

        // Puts the alignment point of an attribute's own groups: in its place, else at the end of its text's groups.
        private static void PutAlignment(List<KeyValuePair<int, object>> own, object point)
        {
            int at = own.FindIndex(p => p.Key == 11);

            if (at < 0)
            {
                at = own.FindIndex(p =>
                    p.Key == 210
                    || p.Key == 280
                    || (p.Key == 100 && !"AcDbEntity".Equals(p.Value) && !"AcDbText".Equals(p.Value))
                );
                own.Insert(at < 0 ? own.Count : at, LispEntityData.Pair(11, point));
                return;
            }

            own[at] = LispEntityData.Pair(11, point);

            for (int i = own.Count - 1; i > at; i--)
            {
                if (own[i].Key == 11)
                {
                    own.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// The lines of a multiline attribute after an <c>entmod</c>, as AutoCAD 2021 changes them (see <see cref="FitLines"/>):
        /// what the list changes of the attribute or of its lines is changed in the record, the rest of the record stays as it
        /// is. A list with no lines changes them by the attribute's own groups, its text (1) among them. The alignment point of
        /// the attribute, <paramref name="record"/>, goes where they stand. Null where a value cannot be written.
        /// AutoCAD empties the words where such a list has no text of its own, for a new colour too: they stay here.
        /// </summary>
        /// <param name="document">The drawing, whose fonts measure the words.</param>
        /// <param name="type">ATTRIB or ATTDEF.</param>
        /// <param name="held">The lines of the record, see <see cref="TakeLines"/>.</param>
        /// <param name="listed">The lines as <c>entget</c> lists them.</param>
        /// <param name="given">The lines of the list, or null.</param>
        /// <param name="before">The attribute's own groups before the change.</param>
        /// <param name="record">Its own groups after it.</param>
        private static List<KeyValuePair<int, string>> ChangedLines(
            CadDocument document,
            string type,
            List<KeyValuePair<int, object>> held,
            List<KeyValuePair<int, object>> listed,
            List<KeyValuePair<int, object>> given,
            List<KeyValuePair<int, object>> before,
            List<KeyValuePair<int, object>> record
        )
        {
            var ownBefore = new List<KeyValuePair<int, object>>(before);
            var ownAfter = new List<KeyValuePair<int, object>>(record);
            List<KeyValuePair<int, object>> now = given == null ? new List<KeyValuePair<int, object>>(listed) : null;

            if (given != null)
            {
                int split = given.FindIndex(p => p.Key == 101);
                now = given.GetRange(0, split + 1);
                List<KeyValuePair<int, object>> lines = listed.GetRange(
                    listed.FindIndex(p => p.Key == 101) + 1,
                    listed.Count - listed.FindIndex(p => p.Key == 101) - 1
                );
                List<KeyValuePair<int, object>> said = given.GetRange(split + 1, given.Count - split - 1);
                bool saysWords = said.Exists(p => p.Key == 1 || p.Key == 3);
                lines.RemoveAll(p => p.Key == 1 || p.Key == 3 ? saysWords : said.Exists(q => q.Key == p.Key));
                now.AddRange(lines);
                now.AddRange(said);
            }
            else
            {
                if (!LispEntityData.SameGroups(record, before, 11))
                {
                    now.RemoveRange(0, now.FindIndex(p => p.Key == 101));
                }

                if (!LispEntityData.SameGroups(record, before, 1))
                {
                    now.RemoveAll(p => p.Key == 1 || p.Key == 3);
                    now.Add(LispEntityData.Pair(1, LastOf(record, 1)));
                }
            }

            List<KeyValuePair<int, object>> was = FitLines(document, type, ownBefore, listed);
            List<KeyValuePair<int, object>> fitted = FitLines(document, type, ownAfter, now);
            object point = LastOf(LispEntityData.SameGroups(ownBefore, ownAfter, 11) ? before : ownAfter, 11);

            if (point != null)
            {
                PutAlignment(record, point);
            }

            int marker = held.FindIndex(p => p.Key == 101);
            List<KeyValuePair<int, object>> head = held.GetRange(0, marker);
            List<KeyValuePair<int, object>> tail = held.GetRange(marker + 1, held.Count - marker - 1);
            Change(head, was.GetRange(0, 2), fitted.GetRange(0, 2), new[] { 72 });
            head.RemoveAll(p => p.Key == 11);
            Change(
                tail,
                was.GetRange(4, was.Count - 4),
                fitted.GetRange(4, fitted.Count - 4),
                Array.ConvertAll(EmbeddedOrder, o => o.Code).Concat(BackgroundCodes).ToArray()
            );
            head.Add(held[marker]);
            head.AddRange(tail);
            return WrittenLines(type, head);
        }

        // Gives the groups of a record what two makings of them differ by, each code in its place or where the order has it.
        private static void Change(
            List<KeyValuePair<int, object>> groups,
            List<KeyValuePair<int, object>> was,
            List<KeyValuePair<int, object>> now,
            int[] order
        )
        {
            foreach (int code in order)
            {
                if (LispEntityData.SameGroups(was, now, code))
                {
                    continue;
                }

                int at = groups.FindIndex(p => p.Key == code || (code == 1 && p.Key == 3));

                if (at < 0)
                {
                    int rank = Array.IndexOf(order, code);
                    at = groups.FindIndex(p => Array.IndexOf(order, p.Key) > rank);
                }

                // The direction takes the place of an angle.
                groups.RemoveAll(p => p.Key == code || (code == 1 && p.Key == 3) || (code == 11 && p.Key == 50));
                groups.InsertRange(at < 0 ? groups.Count : Math.Min(at, groups.Count), now.FindAll(p => p.Key == code));
            }
        }

        // Whether a vector is the unit one of an axis, within the tolerance of vectors.
        private static bool IsAxis(double[] vector, int axis) =>
            vector
                .Select((value, i) => Math.Abs(value - (i == axis ? 1.0 : 0.0)))
                .All(off => off <= Tolerance.DefaultEqualVector);

        /// <summary>Puts the groups of its lines into the record of an attribute just made, before its extended data.</summary>
        private static void WriteLines(DxfItem item, List<KeyValuePair<int, string>> lines)
        {
            int at = 0;

            while (at < item.Groups.Count && item.Groups[at].TypeCode != 1001)
            {
                at++;
            }

            var tail = new List<KeyValuePair<int, string>>(lines);

            for (int i = at; i < item.Groups.Count; i++)
            {
                tail.Add(new KeyValuePair<int, string>(item.Groups[i].TypeCode, item.Groups[i].Value));
            }

            item.File.ReplaceTail(item, at, tail);
        }

        /// <summary>
        /// The groups of its lines as <c>entget</c> lists them after an attribute's own: those of the record before the 101, with
        /// the point the lines stand at, then the embedded object's in AutoCAD's order with what it gives where the record has none. An ATTRIB's 42 and 43
        /// are the width and height its words take, as AutoCAD 2021 measures them; an ATTDEF's are 0.
        /// </summary>
        private static List<KeyValuePair<int, object>> ListedLines(
            CadDocument document,
            DxfItem item,
            List<KeyValuePair<int, object>> lines
        )
        {
            int marker = lines.FindIndex(p => p.Key == 101);
            List<KeyValuePair<int, object>> listed = lines.GetRange(0, marker + 1);
            List<KeyValuePair<int, object>> left = lines.GetRange(marker + 1, lines.Count - marker - 1);

            // The point before the 101 is that of the lines: one in the record stays behind when the attribute is moved.
            if (LastOf(left, 10) is double[] stands)
            {
                listed.RemoveAll(p => p.Key == 11);
                listed.Insert(listed.Count - 1, LispEntityData.Pair(11, stands));
            }

            GeoVector3 normal =
                LastOf(left, 210) is double[] n && n.Length == 3
                    ? DxfEntity.UnitNormal(n)
                    : new GeoVector3(0.0, 0.0, 1.0);
            double angle = RealOf(left, 50, 0.0);
            double[] along = LastOf(left, 11) as double[];

            if (along == null)
            {
                GeoPoint3 tip = DxfEntity.OcsToWorld(normal, new GeoPoint3(Math.Cos(angle), Math.Sin(angle), 0.0));
                along = new[] { tip.X, tip.Y, tip.Z };
            }
            else
            {
                // The angle is that of the direction in the plane of the MTEXT.
                GeoPoint3 end = PointOf(along);
                GeoVector3 unit = DxfEntity.UnitNormal(new[] { end.X, end.Y, end.Z });
                along = new[] { unit.X, unit.Y, unit.Z };
                GeoPoint3 inPlane = DxfEntity.WorldToOcs(normal, PointOf(along));
                angle = Math.Atan2(inPlane.Y, inPlane.X);
                angle = angle < 0.0 ? angle + 2.0 * Math.PI : angle;
            }

            double wide = 0.0;
            double high = 0.0;

            if (DxfEntity.Of(item) is DxfAttributeReference attribute && attribute.MTextAttribute is DxfMText text)
            {
                MeasureLines(document, text, LastOf(left, 7) as string ?? "Standard", out wide, out high);
            }

            foreach ((int code, object value) in EmbeddedOrder)
            {
                List<KeyValuePair<int, object>> held = left.FindAll(p => p.Key == code);
                left.RemoveAll(p => p.Key == code);
                object worked =
                    code == 11 ? along
                    : code == 50 ? angle
                    : code == 42 ? wide
                    : code == 43 ? high
                    : value;

                if (code == 42 || code == 43 || (held.Count == 0 && worked != null))
                {
                    listed.Add(LispEntityData.Pair(code, worked));
                }
                else
                {
                    listed.AddRange(held);
                }
            }

            // What the order does not name, the columns among it, comes last.
            listed.AddRange(left);
            return listed;
        }

        // The width and height the words of an attribute's MTEXT take. It is in no file, so it is told which drawing's fonts and
        // style lay it out.
        private static void MeasureLines(
            CadDocument document,
            DxfMText text,
            string style,
            out double wide,
            out double high
        )
        {
            text.MeasuredIn = document.Database;

            if (document.Database.TextStyleTable.Has(style))
            {
                text.TextStyle = document.Database.TextStyleTable[style];
            }

            MeasureWords(document, text, out wide, out high);
        }
    }
}
