using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    internal static partial class CadCommands
    {
        /// <summary>The groups of a multileader's context data: those between <c>CONTEXT_DATA{</c> and its closing brace.</summary>
        internal static List<KeyValuePair<int, string>> ContextGroups(DxfMLeader mleader)
        {
            var groups = new List<KeyValuePair<int, string>>();
            bool inside = false;

            foreach (DxfTypedValue group in mleader.Item.File.ObjectGroupsOf(mleader.Item))
            {
                if (group.TypeCode == 300 && group.Value.Trim() == "CONTEXT_DATA{")
                {
                    inside = true;
                }
                else if (inside && group.TypeCode == 301)
                {
                    break;
                }
                else if (inside)
                {
                    groups.Add(new KeyValuePair<int, string>(group.TypeCode, group.Value));
                }
            }

            return groups;
        }

        /// <summary>
        /// The groups of the context data of a multileader that the current annotation scale shows: those of its context of
        /// that scale, else its record's.
        /// </summary>
        internal static List<KeyValuePair<int, string>> ShownContext(CadDocument document, DxfMLeader mleader)
        {
            DxfAnnotationScale scale = DxfObjectContextCollection.Find(
                document.Database,
                CadAnnotationScale.CurrentScaleName(document)
            );
            return
                scale != null
                && mleader.TryContextDataAt(scale, true, out List<KeyValuePair<int, string>> data)
                && data != null
                ? data
                : ContextGroups(mleader);
        }

        /// <summary>The first group of a code of a multileader's own context data, before its leaders; null where it has none.</summary>
        internal static string ContextValue(DxfMLeader mleader, int code)
        {
            foreach (KeyValuePair<int, string> group in ContextGroups(mleader))
            {
                if (group.Key == 302 && group.Value.Trim() == "LEADER{")
                {
                    // The tail of the context data, 272 and 273 among it, follows the leaders.
                    if (code != 272 && code != 273)
                    {
                        break;
                    }
                }
                else if (group.Key == code)
                {
                    return group.Value.Trim();
                }
            }

            return null;
        }

        /// <summary>
        /// Where the leaders of a side meet the words as the context data holds it (groups 174, 175, 273, 272), which each
        /// scale keeps; else as the record does.
        /// </summary>
        internal static DxfTextAttachmentType ContextAttachment(DxfMLeader mleader, DxfLeaderDirectionType side)
        {
            int code =
                side == DxfLeaderDirectionType.LeftLeader ? 174
                : side == DxfLeaderDirectionType.RightLeader ? 175
                : side == DxfLeaderDirectionType.TopLeader ? 273
                : 272;
            return
                mleader.Annotative == DxfAnnotativeStates.True
                && int.TryParse(ContextValue(mleader, code), out int held)
                ? (DxfTextAttachmentType)held
                : mleader.GetTextAttachmentType(side);
        }

        /// <summary>
        /// Whether the words of a multileader are attached from above and below: by the direction (271) of the first leader of
        /// its context data, which each scale keeps, else by that of its record. With a document, the context data is that of
        /// the current annotation scale, read where it stands with no copy of the multileader made.
        /// </summary>
        internal static bool AttachedVertically(DxfMLeader mleader, CadDocument document = null)
        {
            if (mleader.Annotative == DxfAnnotativeStates.True)
            {
                bool leader = false;

                foreach (
                    KeyValuePair<int, string> group in document == null
                        ? ContextGroups(mleader)
                        : ShownContext(document, mleader)
                )
                {
                    if (group.Key == 302 && group.Value.Trim() == "LEADER{")
                    {
                        leader = true;
                    }
                    else if (leader && group.Key == 271)
                    {
                        return group.Value.Trim() == "1";
                    }
                }
            }

            return mleader.TextAttachmentDirection == DxfTextAttachmentDirection.AttachmentVertical;
        }

        /// <summary>
        /// The context of the current annotation scale of an annotative object that holds contexts of more than one scale: that
        /// of the current scale, else the default's, as the object is drawn. Null for any other object, whose record is all it has.
        /// </summary>
        internal static AnnotationScaleContextInfo? CurrentContext(
            CadDocument document,
            DxfEntity entity,
            List<AnnotationScaleContextInfo> contexts = null
        )
        {
            if (entity?.Annotative != DxfAnnotativeStates.True)
            {
                return null;
            }

            contexts = contexts ?? ReadAnnotationScaleContexts(entity);

            int at = contexts.Count < 2 ? -1 : CurrentIndex(document, contexts);
            return at < 0 ? (AnnotationScaleContextInfo?)null : contexts[at];
        }

        /// <summary>The place of the context of the current scale in the list, else of the default's; -1 where neither is there.</summary>
        internal static int CurrentIndex(CadDocument document, List<AnnotationScaleContextInfo> contexts)
        {
            string handle = DxfObjectContextCollection
                .Find(document.Database, CadAnnotationScale.CurrentScaleName(document))
                ?.Handle;
            int at = contexts.FindIndex(c => string.Equals(c.ScaleHandle, handle, StringComparison.OrdinalIgnoreCase));
            return at >= 0 ? at : contexts.FindLastIndex(c => c.IsDefault);
        }

        /// <summary>The number of a group of a map of context values, or <paramref name="otherwise"/> where it has none.</summary>
        private static double ContextNumber(Dictionary<int, string> values, int code, double otherwise) =>
            values.TryGetValue(code, out string text)
            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                ? number
                : otherwise;

        /// <summary>
        /// Where a TEXT stands at the current annotation scale: the position (10, 20) of that scale's context for an annotative
        /// one of several scales, else its own. A text at (10, 20) whose context of 1:2 holds (30, 20) stands there at 1:2.
        /// </summary>
        internal static GeoPoint3 ShownPosition(CadDocument document, DxfDBText text)
        {
            if (text.Annotative != DxfAnnotativeStates.True)
            {
                return text.Position;
            }

            DxfAnnotationScale scale = DxfObjectContextCollection.Find(
                document.Database,
                CadAnnotationScale.CurrentScaleName(document)
            );
            return
                scale != null
                && DisplayBuilder.TryReadTextContext(text, scale, true, out var context)
                && context.HasPosition
                ? context.Position
                : text.Position;
        }

        /// <summary>Moves the position and the alignment point of a TEXT's context by a vector of its own plane.</summary>
        internal static void MoveTextContext(DxfItem context, GeoVector3 by)
        {
            const string Marker = "AcDbAnnotScaleObjectContextData";
            Dictionary<int, string> values = ReadContextValues(context, Marker, new[] { 10, 20, 11, 21 });

            foreach (int code in new List<int>(values.Keys))
            {
                double moved = ContextNumber(values, code, 0.0) + (code < 20 ? by.X : by.Y);
                values[code] = moved.ToString("R", CultureInfo.InvariantCulture);
            }

            WriteContextValues(context, Marker, values);
        }

        /// <summary>The words of a dimension as a context of one of its scales holds them.</summary>
        internal readonly struct DimensionWords
        {
            internal DimensionWords(GeoPoint3 at, double rotation, bool placed)
            {
                At = at;
                Rotation = rotation;
                Placed = placed;
            }

            /// <summary>The middle of the words.</summary>
            internal GeoPoint3 At { get; }

            /// <summary>The direction of the words, in radians.</summary>
            internal double Rotation { get; }

            /// <summary>Whether the words were put where they are (294 of 0), not at their default place.</summary>
            internal bool Placed { get; }
        }

        /// <summary>
        /// The words of an annotative dimension of several scales at the current one; null for any other dimension, whose record
        /// holds them.
        /// </summary>
        internal static DimensionWords? ShownWords(CadDocument document, DxfDimension dimension)
        {
            if (!(CurrentContext(document, dimension) is AnnotationScaleContextInfo context))
            {
                return null;
            }

            Dictionary<int, string> values = ReadContextValues(
                context.Item,
                "AcDbDimensionObjectContextData",
                new[] { 10, 20, 294, 140 }
            );

            if (!values.ContainsKey(10) || !values.ContainsKey(20))
            {
                return null;
            }

            GeoPoint3 own = dimension.TextPosition;
            var axes = new DxfOcsTransform.Axes(dimension.Normal);
            double z = axes.FromWorld(new GeoVector3(own.X, own.Y, own.Z)).Z;
            GeoVector3 world = axes.ToWorld(
                new GeoVector3(ContextNumber(values, 10, 0.0), ContextNumber(values, 20, 0.0), z)
            );
            return new DimensionWords(
                new GeoPoint3(world.X, world.Y, world.Z),
                ContextNumber(values, 140, dimension.TextRotation),
                ContextNumber(values, 294, 1.0) == 0.0
            );
        }

        /// <summary>
        /// What the current scale of an annotative dimension of several scales holds, read now and given to its record by the
        /// action returned: the words, their rotation, and the points of its context (the line point of a linear one), so that
        /// a change of the record starts from the dimension as that scale shows it. The words' point is given only where they
        /// were put somewhere, unless <paramref name="unplacedToo"/>. Null for any other dimension.
        /// </summary>
        internal static Action TakeShownDimension(CadDocument document, DxfDimension dimension, bool unplacedToo)
        {
            if (
                !(ShownWords(document, dimension) is DimensionWords words)
                || !(CurrentContext(document, dimension) is AnnotationScaleContextInfo context)
            )
            {
                return null;
            }

            List<KeyValuePair<int, double>> points = ContextPoints(context.Item, dimension);
            return () =>
            {
                // The words first: placing them moves the line with them, which the context's own points then put.
                if (words.Placed || unplacedToo)
                {
                    dimension.TextPosition = words.At;
                }

                // The setter leaves the flag where the words stand at that very point already.
                if (words.Placed)
                {
                    dimension.UsingDefaultTextPosition = false;
                }

                dimension.TextRotation = words.Rotation;
                DxfItem record = dimension.Item;
                IReadOnlyList<DxfTypedValue> groups = record.File.GroupsOf(record);

                foreach (KeyValuePair<int, double> point in points)
                {
                    for (int i = 0; i < groups.Count; i++)
                    {
                        if (groups[i].TypeCode == point.Key)
                        {
                            record.File.SetValueAt(record, i, point.Value.ToString("R", CultureInfo.InvariantCulture));
                            break;
                        }
                    }
                }
            };
        }

        /// <summary>
        /// The points of the context of a dimension, each with the group of the record it is: AutoCAD 2021 writes the line point
        /// (10) of a linear or aligned dimension as 11 of the context, the chord point (15) of a radius, those of a diameter (15,
        /// 10), of an angle (16), of an ordinate (10, 14), of an arc length (10) and of a jogged radius (15, then 13 and 14).
        /// </summary>
        private static List<KeyValuePair<int, double>> ContextPoints(DxfItem context, DxfDimension dimension)
        {
            int[] records =
                dimension is DxfRadialDimensionLarge ? new[] { 15, 13, 14 }
                : dimension is DxfRadialDimension ? new[] { 15 }
                : dimension is DxfDiametricDimension ? new[] { 15, 10 }
                : dimension is DxfPoint3AngularDimension || dimension is DxfLineAngularDimension2 ? new[] { 16 }
                : dimension is DxfOrdinateDimension ? new[] { 10, 14 }
                : new[] { 10 };
            var points = new List<KeyValuePair<int, double>>();
            string marker = null;

            foreach (DxfTypedValue group in context.File.ObjectGroupsOf(context))
            {
                int code = group.TypeCode;

                if (code == 100)
                {
                    marker = group.Value.Trim();
                }
                else if (
                    marker != null
                    && marker != "AcDbObjectContextData"
                    && marker != "AcDbAnnotScaleObjectContextData"
                    && marker != "AcDbDimensionObjectContextData"
                    && code >= 11
                    && code <= 33
                    && code % 10 >= 1
                    && code % 10 <= records.Length
                )
                {
                    int record = records[code % 10 - 1] + (code / 10 - 1) * 10;
                    double value = double.Parse(group.Value.Trim(), CultureInfo.InvariantCulture);
                    points.Add(new KeyValuePair<int, double>(record, value));
                }
            }

            return points;
        }

        /// <summary>Writes the place of a dimension's words, as its record holds it, into a context of one of its scales.</summary>
        internal static void WriteContextWords(DxfItem context, DxfDimension dimension)
        {
            const string Marker = "AcDbDimensionObjectContextData";
            var axes = new DxfOcsTransform.Axes(dimension.Normal);
            GeoPoint3 at = dimension.TextPosition;
            GeoVector3 plane = axes.FromWorld(new GeoVector3(at.X, at.Y, at.Z));
            Dictionary<int, string> values = ReadContextValues(context, Marker, new[] { 10, 20 });

            if (values.Count == 2)
            {
                values[10] = plane.X.ToString("R", CultureInfo.InvariantCulture);
                values[20] = plane.Y.ToString("R", CultureInfo.InvariantCulture);
                WriteContextValues(context, Marker, values);
            }
        }

        /// <summary>
        /// Gives the record of an annotative TEXT, MTEXT or multileader what the current scale shows of it, before it is made not
        /// annotative, as AutoCAD 2021 leaves a text given a style that is not annotative: at 1:2 a text of height 2.5 at 1:1,
        /// moved to (30, 20) there, is left 5 high at (30, 20).
        /// </summary>
        internal static void TakeShownRepresentation(CadDocument document, DxfEntity entity)
        {
            if (entity is DxfMLeader mleader)
            {
                mleader.SetContextData(ShownContext(document, mleader));
                return;
            }

            DxfAnnotationScale scale = DxfObjectContextCollection.Find(
                document.Database,
                CadAnnotationScale.CurrentScaleName(document)
            );

            if (scale == null)
            {
                return;
            }

            if (!entity.TryFactorAt(scale, true, out double factor))
            {
                return;
            }

            if (entity is DxfMText mtext)
            {
                DxfMText shown = DisplayBuilder.MTextAtScale(mtext, scale, true, factor);

                if (!ReferenceEquals(shown, mtext))
                {
                    mtext.TextHeight = shown.TextHeight;
                    mtext.Width = shown.Width;
                    mtext.Attachment = shown.Attachment;
                    mtext.Location = shown.Location;
                    mtext.Direction = shown.Direction;
                }
            }
            else if (entity is DxfDBText text)
            {
                bool held = DisplayBuilder.TryReadTextContext(text, scale, true, out var context);
                text.Height *= factor;

                if (!held)
                {
                    return;
                }

                if (context.HasRotation)
                {
                    text.Rotation = context.Rotation;
                }

                if (context.HasPosition)
                {
                    text.Position = context.Position;
                }

                if (
                    context.HasAlignment
                    && (
                        text.HorizontalMode != DxfTextHorizontalMode.TextLeft
                        || text.VerticalMode != DxfTextVerticalMode.TextBase
                    )
                )
                {
                    text.AlignmentPoint = context.AlignmentPoint;
                }
            }
        }
    }
}
