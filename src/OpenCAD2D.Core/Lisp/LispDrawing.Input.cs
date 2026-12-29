using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>getpoint</c>, <c>getcorner</c>, <c>getdist</c>, <c>getangle</c>, <c>getorient</c>, <c>getint</c>, <c>getreal</c>,
    /// <c>getstring</c>, <c>getkword</c>, <c>entsel</c>, <c>nentsel</c> and <c>initget</c>. Each hands its question to the
    /// session with <see cref="LispInterpreter.Ask"/> and gives back the answer the session resumes it with.
    /// </summary>
    internal static partial class LispDrawing
    {
        static partial void RegisterInput(LispInterpreter lisp, CadCommandSession session)
        {
            DrawingState state = StateOf(lisp);

            lisp.Define("INITGET", 0, 2, a => Initget(lisp, state, a));
            lisp.Define("GETPOINT", 0, 2, a =>
                Ask(lisp, state, WithPoint(lisp, LispAskKind.Point, a, baseRequired: false))
            );
            lisp.Define("GETCORNER", 1, 2, a =>
                Ask(lisp, state, WithPoint(lisp, LispAskKind.Corner, a, baseRequired: true))
            );
            lisp.Define("GETDIST", 0, 2, a =>
                Ask(lisp, state, WithPoint(lisp, LispAskKind.Distance, a, baseRequired: false))
            );
            lisp.Define("GETANGLE", 0, 2, a =>
                Ask(lisp, state, WithPoint(lisp, LispAskKind.Angle, a, baseRequired: false))
            );
            lisp.Define("GETORIENT", 0, 2, a =>
                Ask(lisp, state, WithPoint(lisp, LispAskKind.Orient, a, baseRequired: false))
            );
            lisp.Define("GETINT", 0, 1, a => Ask(lisp, state, WithMessage(lisp, LispAskKind.Integer, a)));
            lisp.Define("GETREAL", 0, 1, a => Ask(lisp, state, WithMessage(lisp, LispAskKind.Real, a)));
            lisp.Define("GETKWORD", 0, 1, a => Ask(lisp, state, WithMessage(lisp, LispAskKind.Keyword, a)));
            lisp.Define("ENTSEL", 0, 1, a => Ask(lisp, state, WithMessage(lisp, LispAskKind.Entity, a)));
            lisp.Define("NENTSEL", 0, 1, a =>
                NestedAnswer(
                    lisp,
                    session,
                    Ask(lisp, state, WithMessage(lisp, LispAskKind.NestedEntity, a)),
                    fourByFour: false
                )
            );
            lisp.Define("GETSTRING", 0, -1, a =>
            {
                state.KeywordMap = null;
                return lisp.Ask(WithText(lisp, a));
            });
        }

        private static object Ask(LispInterpreter lisp, DrawingState state, LispAsk ask)
        {
            Dictionary<string, string> keywordMap = state.KeywordMap;
            state.KeywordMap = null;
            ask.KeywordMap = keywordMap;
            object answer = lisp.Ask(ask);

            if (keywordMap != null && answer is string text && keywordMap.TryGetValue(text, out string global))
            {
                return global;
            }

            return answer;
        }

        /// <summary>
        /// What <c>nentsel</c> gives for an object picked: where it is a block reference with an object under the point inside it,
        /// <c>(ename pt matrix (insert ...))</c> of that object: its name, the point picked, the matrix that carries the block's
        /// coordinates into the world and the names of the references it is in, the innermost first. For <c>nentsel</c> the matrix
        /// is the 4 by 3 form of AutoCAD's documentation: the world images of the three axes as rows, then the origin (AutoCAD 2021,
        /// GUI, l2p g1); for <c>nentselp</c> (<paramref name="fourByFour"/>) it is 4 by 4, row by row, the images of the axes in its
        /// columns, the origin in the fourth, <c>(0 0 0 1)</c> under them (AutoCAD 2021, GUI, L5 X2 and l2p g1). Where the point is on
        /// the text of a visible attribute of the reference, the answer is <c>(ename pt)</c> of the ATTRIB itself, nothing after the
        /// point (AutoCAD 2021, GUI, measured), and an attribute wins over the objects of the block where both are under the point
        /// (ours: the attribute is drawn last). Anything else is as <c>entsel</c> gives it.
        /// </summary>
        private static object NestedAnswer(
            LispInterpreter lisp,
            CadCommandSession session,
            object answer,
            bool fourByFour
        )
        {
            if (!(answer is LispCons))
            {
                return answer;
            }

            return lisp.OnOwner(() => Nested(session, (LispCons)answer, fourByFour));
        }

        private static object Nested(CadCommandSession session, LispCons answer, bool fourByFour)
        {
            List<object> items = LispInterpreter.ItemsOf(answer);
            GeoPoint3? at = items.Count > 1 ? PointOf(items[1]) : null;

            if (!(items[0] is LispEntityName name) || !at.HasValue)
            {
                return answer;
            }

            DxfEntity picked = session.Document.FindEntity(name.Handle);

            if (picked is DxfDimension dimension)
            {
                return NestedInDimension(session, dimension, items[1], at.Value, answer, fourByFour);
            }

            if (!(picked is DxfBlockReference top))
            {
                return answer;
            }

            GeoPoint2 world = session.Ucs.ToWorld(new GeoPoint2(at.Value.X, at.Value.Y));
            DxfAttributeReference attribute = AttributePicked(session, top, world);

            if (attribute != null)
            {
                // AutoCAD 2021 (GUI, L5 X2): a pick on an attribute's text gives the ATTRIB and the point, no matrix and no references.
                return LispInterpreter.ListOf(new object[] { new LispEntityName(attribute.Handle), items[1] });
            }

            DxfEntity inner = CadDocument.FindNestedPick(
                session.Document.Database,
                top,
                world,
                session.PickAperture,
                true
            );
            var chain = new List<DxfBlockReference>();

            if (inner == null || ReferenceEquals(inner, top) || !PathTo(top, inner, chain, 0))
            {
                return answer;
            }

            GeoTransform3 placing = chain[0].BlockTransform;

            for (int i = 1; i < chain.Count; i++)
            {
                placing = placing.Multiply(chain[i].BlockTransform);
            }

            List<object> matrix = TransformMatrix(placing, fourByFour);

            var inserts = new List<object>();

            for (int i = chain.Count - 1; i >= 0; i--)
            {
                inserts.Add(new LispEntityName(chain[i].Handle));
            }

            return LispInterpreter.ListOf(
                new object[]
                {
                    new LispEntityName(inner.Handle),
                    items[1],
                    LispInterpreter.ListOf(matrix),
                    LispInterpreter.ListOf(inserts),
                }
            );
        }

        /// <summary>
        /// Formats a 3D placing transform as the matrix list returned by AutoLISP <c>nentselp</c> (4 by 4, translation in the
        /// fourth column) or <c>nentsel</c> (4 by 3, axes as the first three rows and translation as the fourth).
        /// </summary>
        private static List<object> TransformMatrix(GeoTransform3 placing, bool fourByFour)
        {
            GeoPoint3 origin = placing.Transform(GeoPoint3.Origin);
            GeoPoint3 xAxis = placing.Transform(new GeoPoint3(1, 0, 0));
            GeoPoint3 yAxis = placing.Transform(new GeoPoint3(0, 1, 0));
            GeoPoint3 zAxis = placing.Transform(new GeoPoint3(0, 0, 1));

            if (fourByFour)
            {
                // AutoCAD 2021 (GUI, L5 X2, l2p g1) for nentselp: a 4 by 4 matrix row by row, the images of the three axes in its
                // columns, the origin in the fourth and (0 0 0 1) under them.
                return new List<object>
                {
                    LispInterpreter.ListOf(
                        new object[] { xAxis.X - origin.X, yAxis.X - origin.X, zAxis.X - origin.X, origin.X }
                    ),
                    LispInterpreter.ListOf(
                        new object[] { xAxis.Y - origin.Y, yAxis.Y - origin.Y, zAxis.Y - origin.Y, origin.Y }
                    ),
                    LispInterpreter.ListOf(
                        new object[] { xAxis.Z - origin.Z, yAxis.Z - origin.Z, zAxis.Z - origin.Z, origin.Z }
                    ),
                    LispInterpreter.ListOf(new object[] { 0.0, 0.0, 0.0, 1.0 }),
                };
            }

            // AutoCAD 2021 (GUI, l2p g1) for nentsel: the 4 by 3 form, the images of the three axes as rows and the origin as
            // the fourth row, so the 3 by 3 part is the transpose of the one nentselp gives.
            return new List<object>
            {
                LispInterpreter.ListOf(new object[] { xAxis.X - origin.X, xAxis.Y - origin.Y, xAxis.Z - origin.Z }),
                LispInterpreter.ListOf(new object[] { yAxis.X - origin.X, yAxis.Y - origin.Y, yAxis.Z - origin.Z }),
                LispInterpreter.ListOf(new object[] { zAxis.X - origin.X, zAxis.Y - origin.Y, zAxis.Z - origin.Z }),
                LispInterpreter.ListOf(new object[] { origin.X, origin.Y, origin.Z }),
            };
        }

        /// <summary>
        /// What <c>nentsel</c> gives for a dimension picked: the primitive of the dimension's block under the point, as AutoCAD 2021
        /// does (feed e1 of the L5 acceptance: a DIMLINEAR picked on its line, near its text and on an extension line gave
        /// <c>(4 "LINE" ("DIMENSION"))</c>), <c>(ename pt matrix (dimension))</c> with the 4 by 3 placing matrix from
        /// <see cref="DxfDimension.PicturePlacing"/> (identity for an ordinary plan dimension at the origin, or the group 12 /
        /// normal placing otherwise). The primitive is the one whose placed box is the smallest among those that hold the point,
        /// within the aperture, a pick on the text itself taking the text (not measured), as a block reference's pick does. A
        /// dimension with no primitive under the point is as <c>entsel</c> gives it.
        /// </summary>
        private static object NestedInDimension(
            CadCommandSession session,
            DxfDimension dimension,
            object point,
            GeoPoint3 at,
            object answer,
            bool fourByFour
        )
        {
            DxfBlockTableRecord block = dimension.DimBlock;

            if (block == null)
            {
                return answer;
            }

            GeoTransform3 placing = dimension.PicturePlacing(block);
            GeoPoint2 world = session.Ucs.ToWorld(new GeoPoint2(at.X, at.Y));
            double aperture = session.PickAperture;
            DxfEntity best = null;
            double leastArea = double.MaxValue;
            double leastDistance = double.MaxValue;
            bool bestIsText = false;

            foreach (DxfEntity candidate in block)
            {
                // Erased entities and the defpoints of the dimension are not picked.
                if (candidate.IsErased || candidate is DxfDBPoint)
                {
                    continue;
                }

                GeoAabb3 box;

                try
                {
                    box = placing.Transform(CadSolids.ExtentsOf(candidate));
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    continue;
                }

                if (
                    box.IsEmpty
                    || world.X < box.Min.X - aperture
                    || world.X > box.Max.X + aperture
                    || world.Y < box.Min.Y - aperture
                    || world.Y > box.Max.Y + aperture
                )
                {
                    continue;
                }

                double area = (box.Max.X - box.Min.X) * (box.Max.Y - box.Min.Y);
                double dx = Math.Max(0.0, Math.Max(box.Min.X - world.X, world.X - box.Max.X));
                double dy = Math.Max(0.0, Math.Max(box.Min.Y - world.Y, world.Y - box.Max.Y));
                double distance = dx * dx + dy * dy;

                // The text of the dimension comes last (AutoCAD gave the LINE for a pick 0.9 under the text, which is ours to follow, a
                // pick on the text itself not being measured); then the smallest box wins, the nearer one where they are as small, the
                // first in the block where they are as near.
                bool isText = candidate is DxfMText || candidate is DxfDBText;

                double areaTol = Tolerance.Default.EqualPoint * (1.0 + Math.Max(area, leastArea));

                if (
                    best == null
                    || (bestIsText && !isText)
                    || (
                        bestIsText == isText
                        && (
                            area < leastArea - areaTol
                            || (Math.Abs(area - leastArea) <= areaTol && distance < leastDistance)
                        )
                    )
                )
                {
                    leastArea = area;
                    leastDistance = distance;
                    bestIsText = isText;
                    best = candidate;
                }
            }

            if (best == null || string.IsNullOrEmpty(best.Handle))
            {
                return answer;
            }

            List<object> matrix = TransformMatrix(placing, fourByFour);
            return LispInterpreter.ListOf(
                new object[]
                {
                    new LispEntityName(best.Handle),
                    point,
                    LispInterpreter.ListOf(matrix),
                    LispInterpreter.ListOf(new object[] { new LispEntityName(dimension.Handle) }),
                }
            );
        }

        /// <summary>The references from one to the object inside, outermost first; false where the object is in none of them.</summary>
        private static bool PathTo(DxfBlockReference current, DxfEntity inner, List<DxfBlockReference> chain, int depth)
        {
            chain.Add(current);
            DxfBlockTableRecord block = current.BlockTableRecord;

            if (block != null)
            {
                foreach (DxfEntity entity in block)
                {
                    if (
                        !entity.IsErased
                        && string.Equals(entity.Handle, inner.Handle, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return true;
                    }
                }

                if (depth < 8)
                {
                    foreach (DxfEntity entity in block)
                    {
                        if (
                            !entity.IsErased
                            && entity is DxfBlockReference reference
                            && !OnChain(chain, reference.BlockTableRecord)
                            && PathTo(reference, inner, chain, depth + 1)
                        )
                        {
                            return true;
                        }
                    }
                }
            }

            chain.RemoveAt(chain.Count - 1);
            return false;
        }

        /// <summary>Whether a block is one the references of a chain are of: a block that holds an INSERT of itself, as a damaged file can, is not gone into again.</summary>
        private static bool OnChain(List<DxfBlockReference> chain, DxfBlockTableRecord block)
        {
            foreach (DxfBlockReference reference in chain)
            {
                if (ReferenceEquals(reference.BlockTableRecord, block))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The attribute of a block reference whose text the point reaches, within the pick aperture, as the display list draws it
        /// (the pick index's own test, so that a pick that finds the reference by its attribute finds the attribute): of the pieces
        /// of text the reference is drawn with, the nearest to the point (the first drawn on a tie), taken for the attribute whose
        /// anchor is nearest to it (the first of the reference on a tie); null where no text of it is reached, as a constant
        /// attribute's, which has no ATTRIB. An erased attribute is out, and so is an invisible one under ATTMODE 1 and every one
        /// under ATTMODE 0, as the display leaves them out (AutoCAD 2021, GUI: an invisible attribute is not picked).
        /// </summary>
        internal static DxfAttributeReference AttributePicked(
            CadCommandSession session,
            DxfBlockReference reference,
            GeoPoint2 at
        )
        {
            int mode = session.Document.Database.Attmode;

            if (mode == 0 || reference.Handle == null)
            {
                return null;
            }

            PickIndex index = session.Document.GetPickIndex(session.Document.WorkingSpace);
            DisplayText2 reached = null;
            double nearest = double.MaxValue;

            foreach (int place in index.IndicesOf(reference.Handle))
            {
                if (index.List.Items[place] is DisplayText2 text)
                {
                    double distance = text.DistanceTo(at.X, at.Y);

                    if (distance <= session.PickAperture && distance < nearest)
                    {
                        nearest = distance;
                        reached = text;
                    }
                }
            }

            if (reached == null)
            {
                return null;
            }

            DxfAttributeReference best = null;
            double least = double.MaxValue;

            foreach (DxfAttributeReference attribute in reference.AttributeCollection)
            {
                if (attribute.IsErased || attribute.Handle == null || (mode == 1 && attribute.Invisible))
                {
                    continue;
                }

                GeoPoint3 anchor = attribute.ReadForDisplay().At;
                double gap = Math.Abs(anchor.X - reached.X) + Math.Abs(anchor.Y - reached.Y);

                if (gap < least)
                {
                    least = gap;
                    best = attribute;
                }
            }

            return best;
        }

        /// <summary>
        /// <c>(initget [bits] [keywords])</c>, the two in either order: the bits and the keywords that hold for the next get
        /// function, <c>entsel</c>, <c>nentsel</c> or interactive <c>ssget</c> only. Keywords are separated by spaces. A comma in
        /// a keyword gives its abbreviation, as AutoCAD reads it: <c>"LTYPE,LT"</c> is the keyword LTYPE, typed as LT, LTY, LTYP or
        /// LTYPE, and a get function gives <c>"LTYPE"</c>.
        /// </summary>
        private static object Initget(LispInterpreter lisp, DrawingState state, object[] a)
        {
            int bits = 0;
            string keywords = null;
            bool hasKeywords = false;

            if (a.Length == 0)
            {
                state.KeywordMap = null;
                lisp.SetInitget(0, Array.Empty<string>(), Array.Empty<string>());
                return null;
            }

            if (a[0] is string first)
            {
                keywords = first;
                hasKeywords = true;

                if (a.Length > 1)
                {
                    bits = LispInterpreter.Int(a[1]);
                }
            }
            else
            {
                bits = LispInterpreter.Int(a[0]);

                if (a.Length > 1)
                {
                    keywords = LispInterpreter.Str(a[1], colon: true);
                    hasKeywords = true;
                }
            }

            // Calling (initget bits) with bits only updates the flags while keeping the keywords from an earlier initget.
            if (!hasKeywords)
            {
                lisp.SetInitgetBits(bits);
                return null;
            }

            var localNames = new List<string>();
            var localAbbreviations = new List<string>();
            var globalNames = new List<string>();
            var globalAbbreviations = new List<string>();
            int split = keywords.IndexOf('_');
            bool hasGlobal = split >= 0;

            if (hasGlobal)
            {
                ParseKeywordList(keywords.Substring(0, split), localNames, localAbbreviations);
                ParseKeywordList(keywords.Substring(split + 1), globalNames, globalAbbreviations);
            }
            else
            {
                ParseKeywordList(keywords, localNames, localAbbreviations);
            }

            var names = new List<string>(localNames.Count + globalNames.Count);
            var abbreviations = new List<string>(localAbbreviations.Count + globalAbbreviations.Count);
            names.AddRange(localNames);
            abbreviations.AddRange(localAbbreviations);

            Dictionary<string, string> map = null;

            if (hasGlobal)
            {
                map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < localNames.Count; i++)
                {
                    map[localNames[i]] = i < globalNames.Count ? globalNames[i] : string.Empty;
                }

                for (int i = 0; i < globalNames.Count; i++)
                {
                    string key = "_" + globalNames[i];
                    map[key] = globalNames[i];

                    if (!names.Exists(n => string.Equals(n, key, StringComparison.OrdinalIgnoreCase)))
                    {
                        names.Add(key);
                        abbreviations.Add(globalAbbreviations[i] == null ? null : "_" + globalAbbreviations[i]);
                    }
                }
            }

            state.KeywordMap = map;
            lisp.SetInitget(bits, names, abbreviations);
            return null;
        }

        /// <summary>
        /// Splits one half (local or global) of an <c>initget</c> keyword string as AutoCAD 2021 does: a space-delimited token
        /// starting with a comma begins the display-only tail and stops keyword registration; a comma inside a token gives its
        /// abbreviation from the leading uppercase/digit characters matching the keyword start, disabling the entry when none match.
        /// </summary>
        private static void ParseKeywordList(string text, List<string> names, List<string> abbreviations)
        {
            foreach (string word in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (word[0] == ',')
                {
                    break;
                }

                int comma = word.IndexOf(',');

                if (comma < 0)
                {
                    names.Add(word);
                    abbreviations.Add(null);
                    continue;
                }

                string name = word.Substring(0, comma);
                string rawAbbrev = word.Substring(comma + 1);

                if (rawAbbrev.Length == 0)
                {
                    names.Add(name);
                    abbreviations.Add(null);
                    continue;
                }

                int matched = 0;

                while (
                    matched < rawAbbrev.Length
                    && matched < name.Length
                    && (char.IsUpper(rawAbbrev[matched]) || char.IsDigit(rawAbbrev[matched]))
                    && char.ToUpperInvariant(rawAbbrev[matched]) == char.ToUpperInvariant(name[matched])
                )
                {
                    matched++;
                }

                if (matched == 0)
                {
                    continue;
                }

                names.Add(name);
                abbreviations.Add(name.Substring(0, matched));
            }
        }

        /// <summary><c>(getpoint [pt] [msg])</c> and its kin: a point to measure from, then the message.</summary>
        private static LispAsk WithPoint(LispInterpreter lisp, LispAskKind kind, object[] a, bool baseRequired)
        {
            GeoPoint3? basePoint = null;
            string message = null;

            if (a.Length == 1 && a[0] is string text)
            {
                if (baseRequired)
                {
                    throw new LispException("base point is required");
                }

                message = text;
            }
            else if (a.Length > 0)
            {
                // A message in front of a second argument that is a point is the message of that base point, as AutoCAD 2021 takes
                // (getpoint "\nNext: " pt) (the routines' feeds); in front of anything else the second is the point that was wrong.
                if (a[0] is string first && a.Length > 1)
                {
                    GeoPoint3? given = PointOf(a[1]);

                    if (given == null)
                    {
                        throw LispInterpreter.TypeError("point", a[1], colon: true);
                    }

                    LispAsk swapped = lisp.NewAsk(kind, first);
                    swapped.BasePoint = given;
                    return swapped;
                }

                basePoint = PointOf(a[0]);

                if (basePoint == null && (baseRequired || a[0] != null))
                {
                    throw LispInterpreter.TypeError("point", a[0], colon: true);
                }

                if (a.Length > 1)
                {
                    message = LispInterpreter.Str(a[1]);
                }
            }

            LispAsk ask = lisp.NewAsk(kind, message);
            ask.BasePoint = basePoint;
            return ask;
        }

        /// <summary><c>(getint [msg])</c> and its kin.</summary>
        private static LispAsk WithMessage(LispInterpreter lisp, LispAskKind kind, object[] a) =>
            lisp.NewAsk(kind, a.Length > 0 ? LispInterpreter.Str(a[0]) : null);

        /// <summary><c>(getstring [cr] [msg])</c>: accepts either argument order and ignores non-string prompt values as AutoCAD 2021 does.</summary>
        private static LispAsk WithText(LispInterpreter lisp, object[] a)
        {
            string message = null;
            bool spaces = false;

            if (a.Length == 1)
            {
                if (a[0] is string only)
                {
                    message = only;
                }
                else
                {
                    spaces = a[0] != null;
                }
            }
            else if (a.Length >= 2)
            {
                if (a[0] is string first)
                {
                    message = first;
                    spaces = a[1] != null;
                }
                else
                {
                    spaces = a[0] != null;
                    message = a[1] as string;
                }
            }

            LispAsk ask = lisp.NewAsk(LispAskKind.String, message);
            ask.Spaces = spaces;
            return ask;
        }

        /// <summary>A list of two or three numbers as a point, the third coordinate 0 for two; null for anything else.</summary>
        internal static GeoPoint3? PointOf(object value)
        {
            var coordinates = new List<double>(3);
            object cell = value;

            while (cell is LispCons item)
            {
                if (coordinates.Count == 3)
                {
                    return null;
                }

                if (item.Car is int whole)
                {
                    coordinates.Add(whole);
                }
                else if (item.Car is double real)
                {
                    if (!Guard.IsFinite(real))
                    {
                        return null;
                    }

                    coordinates.Add(real);
                }
                else
                {
                    return null;
                }

                cell = item.Cdr;
            }

            if (cell != null || coordinates.Count < 2)
            {
                return null;
            }

            return new GeoPoint3(coordinates[0], coordinates[1], coordinates.Count == 3 ? coordinates[2] : 0.0);
        }
    }
}
