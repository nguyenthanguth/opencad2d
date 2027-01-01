using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The rows of points, xlines, rays, 2D solids, leaders and tables, those a text and an attribute definition have beside the
    /// rows of a text, and the rows of no selection that are set here.
    /// </summary>
    public static partial class CadPropertyEditor
    {
        /// <summary>
        /// Works out how a row of a point, an xline, a ray, a 2D solid, a leader, a table, a text or an attribute definition is
        /// written: true where the kind has the row, with the reason it cannot be or null and the writer.
        /// </summary>
        private static bool Shapes(
            DxfDatabase db,
            string label,
            string text,
            int vertex,
            DxfEntity entity,
            bool number,
            double v,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;
            string notNumber = CadTexts.Format("cmd.property-editor.is-a-number", label);
            string notPositive = CadTexts.Format("cmd.property-editor.is-a-number-above-nought", label);

            switch (entity)
            {
                case DxfDBPoint _:
                    switch (label)
                    {
                        case "Position X":
                        case "Position Y":
                        case "Position Z":
                            write = e =>
                            {
                                var p = (DxfDBPoint)e;
                                p.Position = Moved(p.Position, label, v);
                            };
                            error = number ? null : notNumber;
                            return true;
                    }

                    break;
                case DxfXline _:
                case DxfRay _:
                    return Infinite(label, text, entity, number, v, notNumber, out write, out error);
                case DxfSolid _:
                    switch (label)
                    {
                        case "Vertex X":
                        case "Vertex Y":
                        case "Vertex Z":
                        {
                            short at = (short)Math.Max(0, Math.Min(vertex, 4) - 1);
                            write = e =>
                            {
                                var s = (DxfSolid)e;
                                s.SetPointAt(at, Moved(s.GetPointAt(at), label, v));
                            };
                            error = number ? null : notNumber;
                            return true;
                        }
                    }

                    break;
                case DxfLeader _:
                    return Leader(db, label, text, number, v, notPositive, out write, out error);
                case DxfTable _:
                    return Grid(db, label, text, entity, number, v, notPositive, out write, out error);
                case DxfDBText _:
                    return Words(db, label, text, number, v, notNumber, notPositive, entity, out write, out error);
            }

            return false;
        }

        /// <summary>A point with the coordinate a label ends in (X, Y or Z) set to a value.</summary>
        private static GeoPoint3 Moved(GeoPoint3 point, string label, double value)
        {
            char axis = label[label.Length - 1];
            return new GeoPoint3(
                axis == 'X' ? value : point.X,
                axis == 'Y' ? value : point.Y,
                axis == 'Z' ? value : point.Z
            );
        }

        /// <summary>The rows of an xline and of a ray: Basepoint, Second point and Direction vector, each of X, Y and Z.</summary>
        private static bool Infinite(
            string label,
            string text,
            DxfEntity entity,
            bool number,
            double v,
            string notNumber,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;
            bool xline = entity is DxfXline;

            GeoPoint3 BaseOf(DxfEntity e) => xline ? ((DxfXline)e).BasePoint : ((DxfRay)e).BasePoint;
            GeoVector3 DirectionOf(DxfEntity e) => xline ? ((DxfXline)e).UnitDir : ((DxfRay)e).UnitDir;
            GeoPoint3 SecondOf(DxfEntity e) => BaseOf(e).Add(DirectionOf(e));

            void Aim(DxfEntity e, GeoVector3 direction)
            {
                if (xline)
                {
                    ((DxfXline)e).UnitDir = direction;
                }
                else
                {
                    ((DxfRay)e).UnitDir = direction;
                }
            }

            if (label.StartsWith("Basepoint ", StringComparison.Ordinal) && label.Length == "Basepoint X".Length)
            {
                write = e =>
                {
                    GeoPoint3 moved = Moved(BaseOf(e), label, v);

                    if (xline)
                    {
                        ((DxfXline)e).BasePoint = moved;
                    }
                    else
                    {
                        ((DxfRay)e).BasePoint = moved;
                    }
                };
                error = number ? null : notNumber;
                return true;
            }

            if (label.StartsWith("Second point ", StringComparison.Ordinal) && label.Length == "Second point X".Length)
            {
                GeoPoint3 second = number ? Moved(SecondOf(entity), label, v) : default;
                write = e => Aim(e, BaseOf(e).GetVectorTo(Moved(SecondOf(e), label, v)));
                error =
                    !number ? notNumber
                    : second.DistanceTo(BaseOf(entity)) <= Tolerance.Default.EqualPoint
                        ? CadTexts.Get("error.property-editor.the-second-point-cannot-be-the")
                    : null;
                return true;
            }

            if (
                label.StartsWith("Direction vector ", StringComparison.Ordinal)
                && label.Length == "Direction vector X".Length
            )
            {
                GeoPoint3 turned = number
                    ? Moved(
                        new GeoPoint3(DirectionOf(entity).X, DirectionOf(entity).Y, DirectionOf(entity).Z),
                        label,
                        v
                    )
                    : default;
                write = e =>
                {
                    GeoVector3 now = DirectionOf(e);
                    GeoPoint3 moved = Moved(new GeoPoint3(now.X, now.Y, now.Z), label, v);
                    Aim(e, new GeoVector3(moved.X, moved.Y, moved.Z));
                };
                error =
                    !number ? notNumber
                    : new GeoVector3(turned.X, turned.Y, turned.Z).Length <= Tolerance.Default.EqualVector
                        ? CadTexts.Get("error.property-editor.the-direction-vector-needs-some-length")
                    : null;
                return true;
            }

            return false;
        }

        /// <summary>The rows of a leader: Dim style, Type (Straight or Spline), Arrow (as the arrowheads of a multileader are named) and Arrow size.</summary>
        private static bool Leader(
            DxfDatabase db,
            string label,
            string text,
            bool number,
            double v,
            string notPositive,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;

            switch (label)
            {
                case "Dim style":
                {
                    string name = text.Length > 0 && db.DimStyleTable.Has(text) ? db.DimStyleTable[text].Name : null;
                    write = e =>
                        CadCommands.GiveLeader(
                            db,
                            (DxfLeader)e,
                            db.DimStyleTable[name].Annotative == DxfAnnotativeStates.True,
                            () => ((DxfLeader)e).DimensionStyleName = name
                        );
                    error = name != null ? null : CadTexts.Format("cmd.common.dimension-style-not-found", text);
                    return true;
                }

                case "Type":
                {
                    bool spline = string.Equals(text, "Spline", StringComparison.OrdinalIgnoreCase);
                    write = e => SetSplined((DxfLeader)e, spline);
                    error =
                        spline || string.Equals(text, "Straight", StringComparison.OrdinalIgnoreCase)
                            ? null
                            : CadTexts.Get("error.property-editor.type-is-straight-or-spline");
                    return true;
                }

                case "Arrow":
                {
                    string name = ArrowNamed(db, text);
                    write = e => ((DxfLeader)e).Dimldrblk = CadArrowheads.Ensure(db, name);
                    error = name != null ? null : CadTexts.Format("cmd.common.no-arrowhead", text);
                    return true;
                }

                case "Arrow size":
                    write = e => SetArrowSize((DxfLeader)e, v);
                    error = number && v > 0.0 ? null : notPositive;
                    return true;

                case "Dim line color":
                {
                    error = ParseColor(text, out DxfColor color);
                    write = e => ((DxfLeader)e).Dimclrd = color;
                    return true;
                }

                case "Dim line lineweight":
                {
                    error = ParseLineWeight(text, out DxfLineWeight weight);
                    write = e => ((DxfLeader)e).Dimlwd = weight;
                    return true;
                }

                case "Dim scale overall":
                    // AutoCAD 2021 takes 0, the scale of the space, and keeps 1.
                    write = e => ((DxfLeader)e).Dimscale = v == 0.0 ? 1.0 : v;
                    error =
                        number && v >= 0.0
                            ? null
                            : CadTexts.Format("error.property-editor.is-a-number-of-nought-or", label);
                    return true;

                case "Text offset":
                    write = e => ((DxfLeader)e).Dimgap = v;
                    error = number ? null : CadTexts.Format("error.property-editor.is-a-number", label);
                    return true;

                case "Text pos vert":
                {
                    int at = Array.FindIndex(CadProperties.VerticalChoices, c =>
                        string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
                    );
                    write = e => ((DxfLeader)e).Dimtad = (short)at;
                    error =
                        at >= 0
                            ? null
                            : CadTexts.Format(
                                "error.property-editor.is-one-of",
                                label,
                                string.Join(", ", CadProperties.VerticalChoices)
                            );
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Draws a leader straight or as a spline as AutoCAD 2021's Type row does: a spline loses the hook line's vertex, and a
        /// leader made straight again takes a hook where it points to words or a frame and its last segment is steeper than 15
        /// degrees, DIMASZ long.
        /// </summary>
        private static void SetSplined(DxfLeader leader, bool spline)
        {
            if (spline == leader.IsSplined)
            {
                return;
            }

            leader.IsSplined = spline;
            int count = leader.NumVertices;
            GeoVector3 horizontal = HorizontalOf(leader, out bool left);

            if (spline)
            {
                if (leader.HasHookLine && count > 2)
                {
                    leader.SetVertexAt(count - 2, leader.VertexAt(count - 1));
                    leader.RemoveLastVertex();
                    leader.SetMade(false, left, leader.AnnoHeight, leader.AnnoWidth, horizontal);
                }

                return;
            }

            bool worded =
                leader.AnnoType == DxfAnnotationType.MText || leader.AnnoType == DxfAnnotationType.FeatureControlFrame;
            double length = leader.Dimasz * (leader.Dimscale > 0.0 ? leader.Dimscale : 1.0);

            if (leader.HasHookLine || !worded || count < 2 || !(length > Tolerance.Default.EqualPoint))
            {
                return;
            }

            GeoPoint3 end = leader.VertexAt(count - 1);
            GeoVector3 way = leader.VertexAt(count - 2).GetVectorTo(end);
            double along = way.DotProduct(horizontal);
            double across = way.DotProduct(leader.Normal.CrossProduct(horizontal));

            if (Math.Abs(across) <= CadCommands.LeaderHookSlope * Math.Abs(along))
            {
                return;
            }

            double back = along < -Tolerance.Default.EqualPoint ? -length : length;
            leader.SetVertexAt(count - 1, end - horizontal * back);
            leader.AppendVertex(end);
            leader.SetMade(true, left, leader.AnnoHeight, leader.AnnoWidth, horizontal);
        }

        /// <summary>
        /// Sets a leader's arrow size, and with it the length of its hook line, DIMASZ times DIMSCALE back from the last vertex:
        /// a leader from (0, 0) to (20, 20) with a hook from (17.5, 20) hooks from (15, 20) at an arrow size of 5.
        /// </summary>
        private static void SetArrowSize(DxfLeader leader, double size)
        {
            double old = leader.Dimasz;
            leader.Dimasz = size;
            int count = leader.NumVertices;

            if (leader.IsSplined || !leader.HasHookLine || count < 3)
            {
                return;
            }

            GeoPoint3 end = leader.VertexAt(count - 1);
            GeoVector3 hook = leader.VertexAt(count - 2).GetVectorTo(end);
            double length = hook.Length;
            GeoVector3 horizontal = HorizontalOf(leader, out _);

            // Only a last segment along the leader's horizontal is a hook line: one read from a DWG lists no vertex for it.
            if (
                !(length > Tolerance.Default.EqualPoint)
                || hook.CrossProduct(horizontal).Length > Tolerance.Default.EqualPoint
            )
            {
                return;
            }

            // A DIMSCALE of nought scales by the layout: the hook there was says by how much.
            double scale =
                leader.Dimscale > 0.0 ? leader.Dimscale
                : old > 0.0 ? length / old
                : 1.0;
            leader.SetVertexAt(count - 2, end - hook * (size * scale / length));
        }

        /// <summary>A leader's horizontal direction (group 211, the world's X where it has none) and its hook line direction flag (74).</summary>
        private static GeoVector3 HorizontalOf(DxfLeader leader, out bool left)
        {
            double x = 1.0;
            double y = 0.0;
            double z = 0.0;
            left = false;

            foreach (DxfTypedValue group in leader.Item.File.GroupsOf(leader.Item))
            {
                switch (group.TypeCode)
                {
                    case 74:
                        left = Convert.ToInt32(group.Value, CultureInfo.InvariantCulture) != 0;
                        break;
                    case 211:
                        x = Convert.ToDouble(group.Value, CultureInfo.InvariantCulture);
                        break;
                    case 221:
                        y = Convert.ToDouble(group.Value, CultureInfo.InvariantCulture);
                        break;
                    case 231:
                        z = Convert.ToDouble(group.Value, CultureInfo.InvariantCulture);
                        break;
                }
            }

            return new GeoVector3(x, y, z);
        }

        /// <summary>The arrowhead a typed name stands for: one of <see cref="CadArrowheads.Names"/>, or a block of the drawing; null for none.</summary>
        private static string ArrowNamed(DxfDatabase db, string text)
        {
            foreach (string arrow in CadArrowheads.Names)
            {
                if (string.Equals(arrow, text, StringComparison.OrdinalIgnoreCase))
                {
                    return arrow;
                }
            }

            return text.Length > 0 && db.BlockTable.Has(text) && !text.StartsWith("*", StringComparison.Ordinal)
                ? db.BlockTable[text].Name
                : null;
        }

        /// <summary>The rows of a table: Table style, Table width and Table height, which scale the columns and the rows alike, and the eight of Table Breaks.</summary>
        private static bool Grid(
            DxfDatabase db,
            string label,
            string text,
            DxfEntity entity,
            bool number,
            double v,
            string notPositive,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;

            if (Breaks(db, label, text, number, v, notPositive, out write, out error))
            {
                return true;
            }

            switch (label)
            {
                case "Table style":
                {
                    DxfTableStyle style = CadTableStyleEditor.Find(db, text);
                    write = e =>
                    {
                        var table = (DxfTable)e;
                        table.TableStyle = style;
                        CadTableEditor.Redraw(table, CadDocument.Showing(db));
                    };
                    error = style != null ? null : CadTexts.Format("error.property-editor.table-style-not-found", text);
                    return true;
                }

                case "Table width":
                case "Table height":
                {
                    bool wide = label == "Table width";
                    write = e =>
                    {
                        var table = (DxfTable)e;
                        double scale = v / (wide ? table.Width : table.Height);

                        if (wide)
                        {
                            for (int i = 0; i < table.NumColumns; i++)
                            {
                                table.SetColumnWidth(i, table.ColumnWidth(i) * scale);
                            }
                        }
                        else
                        {
                            for (int i = 0; i < table.NumRows; i++)
                            {
                                table.SetRowHeight(i, table.RowHeight(i) * scale);
                            }
                        }

                        CadTableEditor.Redraw(table, CadDocument.Showing(db));
                    };
                    var shown = (DxfTable)entity;
                    double total = wide ? shown.Width : shown.Height;
                    double ratio = number && v > 0.0 && total > 0.0 ? v / total : double.NaN;
                    bool sizesFinite = Guard.IsFinite(ratio) && ratio > 0.0;

                    if (sizesFinite)
                    {
                        int count = wide ? shown.NumColumns : shown.NumRows;

                        for (int i = 0; i < count; i++)
                        {
                            double next = (wide ? shown.ColumnWidth(i) : shown.RowHeight(i)) * ratio;

                            if (!Guard.IsFinite(next) || !(next > 0.0))
                            {
                                sizesFinite = false;
                                break;
                            }
                        }
                    }

                    error =
                        !(number && v > 0.0) ? notPositive
                        : !(total > 0.0)
                            ? CadTexts.Format("error.property-editor.the-table-has-no-to-scale", label.Substring(6))
                        : !sizesFinite ? notPositive
                        : null;
                    return true;
                }
            }

            return false;
        }

        // The rows of Table Breaks, each drawn anew.
        private static bool Breaks(
            DxfDatabase db,
            string label,
            string text,
            bool number,
            double v,
            string notPositive,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;
            Action<DxfTable> change;

            bool Given(string word) => string.Equals(text, word, StringComparison.OrdinalIgnoreCase);

            void Flag(Action<DxfTable, bool> set, out string refused)
            {
                bool yes = Given(CadPropertyRow.YesText);
                refused =
                    yes || Given(CadPropertyRow.NoText)
                        ? null
                        : CadTexts.Format("error.property-editor.is-yes-or-no", label);
                change = t => set(t, yes);
            }

            switch (label)
            {
                case "Enabled":
                    Flag((t, on) => t.BreakEnabled = on, out error);
                    break;
                case "Repeat top labels":
                    Flag((t, on) => t.RepeatTopLabels = on, out error);
                    break;
                case "Repeat bottom labels":
                    Flag((t, on) => t.RepeatBottomLabels = on, out error);
                    break;
                case "Manual positions":
                    Flag((t, on) => t.AllowManualPositions = on, out error);
                    break;
                case "Manual heights":
                    Flag((t, on) => t.AllowManualHeights = on, out error);
                    break;
                case "Break direction":
                {
                    int at = Array.FindIndex(CadProperties.BreakDirections, Given);
                    DxfTableBreakFlowDirection way =
                        at == 0 ? DxfTableBreakFlowDirection.Right
                        : at == 1 ? DxfTableBreakFlowDirection.Down
                        : DxfTableBreakFlowDirection.Left;
                    change = t => t.BreakFlowDirection = way;
                    error = at >= 0 ? null : CadTexts.Get("error.property-editor.break-direction-is-right-down-or");
                    break;
                }

                case "Table break height":
                    change = t => t.TableBreakHeight = v;
                    error = number && v >= 0.0 ? null : notPositive;
                    break;
                case "Spacing":
                    change = t => t.BreakSpacing = v;
                    error = number && v >= 0.0 ? null : notPositive;
                    break;
                default:
                    return false;
            }

            error = db.File.Supports(1021) ? error : CadTableEditor.NoBreaksBefore2007;
            write = e =>
            {
                var table = (DxfTable)e;
                change(table);
                CadTableEditor.Redraw(table, CadDocument.Showing(db));
            };
            return true;
        }

        /// <summary>The rows of a text beside its contents, height and rotation: Style, Width factor and Obliquing, and of an attribute definition its Tag, Prompt, Invisible and Constant.</summary>
        private static bool Words(
            DxfDatabase db,
            string label,
            string text,
            bool number,
            double v,
            string notNumber,
            string notPositive,
            DxfEntity entity,
            out Action<DxfEntity> write,
            out string error
        )
        {
            write = null;
            error = null;

            switch (label)
            {
                case "Style":
                {
                    // The style the text has is taken back as shown, though a drawing written with none of its name has no record of it.
                    bool has = text.Length > 0 && db.TextStyleTable.Has(text);
                    string name = has ? db.TextStyleTable[text].Name : null;
                    bool same = string.Equals(
                        text,
                        ((DxfDBText)entity).TextStyleName,
                        StringComparison.OrdinalIgnoreCase
                    );
                    write = e => ApplyStyle(db, (DxfDBText)e, name ?? text);
                    error = has || same ? null : CadTexts.Format("cmd.common.no-text-style", text);
                    return true;
                }

                case "Justify":
                {
                    bool ok = CadCommands.TryParseTextJustify(text, out DxfAttachmentPoint target);
                    write = e => CadCommands.MoveDbTextJustify(CadDocument.Showing(db), (DxfDBText)e, target);
                    error =
                        !ok
                            ? CadTexts.Format(
                                "error.property-editor.justify-is-one-of",
                                string.Join(", ", CadProperties.TextJustifyChoices)
                            )
                        : CadCommands.CannotSpan((DxfDBText)entity, target)
                            ? CadTexts.Get("error.property-editor.an-annotative-text-cannot-be-aligned")
                        : null;
                    return true;
                }

                case "Width factor":
                    write = e => ((DxfDBText)e).WidthFactor = v;
                    error = number && v > 0.0 ? null : notPositive;
                    return true;
                case "Obliquing":
                    write = e => ((DxfDBText)e).Oblique = v * Math.PI / 180.0;
                    error =
                        number && Math.Abs(v) <= 85.0
                            ? null
                            : CadTexts.Get("error.property-editor.obliquing-is-a-number-between-85");
                    return true;
                case "Backward":
                case "Upside down":
                    bool backward = label == "Backward";
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => Mirror(db, (DxfDBText)e, backward, on),
                        out write,
                        out error
                    );
                case "Text alignment X":
                case "Text alignment Y":
                case "Text alignment Z":
                    write = e => MoveAlignment(db, (DxfDBText)e, label, v);
                    error =
                        CadCommands.ShownText(CadDocument.Showing(db), (DxfDBText)entity).IsDefaultAlignment
                            ? CadTexts.Get("error.property-editor.a-text-justified-left-has-no")
                        : number ? null
                        : notNumber;
                    return true;
            }

            if (!(entity is DxfAttributeDefinition))
            {
                return false;
            }

            switch (label)
            {
                case "Tag":
                    write = e => ((DxfAttributeDefinition)e).Tag = text.ToUpperInvariant();
                    error =
                        text.Length > 0 && text.IndexOfAny(new[] { ' ', '\t', '\r', '\n' }) < 0
                            ? null
                            : CadTexts.Get("error.property-editor.a-tag-is-one-word-with");
                    return true;
                case "Prompt":
                    write = e => ((DxfAttributeDefinition)e).Prompt = text;
                    error =
                        text.IndexOfAny(LineBreaks) < 0
                            ? null
                            : CadTexts.Get("error.property-editor.a-prompt-is-on-one-line");
                    return true;
                case "Invisible":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfAttributeDefinition)e).Invisible = on,
                        out write,
                        out error
                    );
                case "Constant":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfAttributeDefinition)e).Constant = on,
                        out write,
                        out error
                    );
                case "Verify":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfAttributeDefinition)e).Verifiable = on,
                        out write,
                        out error
                    );
                case "Preset":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfAttributeDefinition)e).Preset = on,
                        out write,
                        out error
                    );
                case "Lock position":
                    return Flag(
                        text,
                        CadProperties.YesNoChoices,
                        label,
                        (e, on) => ((DxfAttributeDefinition)e).LockPositionInBlock = on,
                        out write,
                        out error
                    );
            }

            return false;
        }

        /// <summary>
        /// Sets Annotation scale, UCS icon On and UCS icon at origin of the drawing, the rows of no selection that are no layer, colour
        /// or the like: the scale as CANNOSCALE sets it, one undo step; the icon as UCSICON sets it, one undo step through
        /// <see cref="CadUcsManager.ChangeIconOn"/> and <see cref="CadUcsManager.ChangeIconAtOrigin"/>.
        /// </summary>
        private static CadEditResult SetDrawing(CadDocument document, string label, string text)
        {
            if (label == "Annotation scale")
            {
                DxfAnnotationScale scale = CadCommands.ScaleNamed(document.Database, text);

                if (scale == null)
                {
                    return CadEditResult.Refuse(
                        CadTexts.Format("error.property-editor.the-drawing-has-no-annotation-scale", text)
                    );
                }

                string name = scale.Name;
                string old = document.Database.Cannoscale;
                int auto = document.AnnoAutoScale;

                return string.Equals(old, name, StringComparison.Ordinal)
                    ? CadEditResult.Done(Array.Empty<CadEditRecord>())
                    : document.ApplyEdit(
                        "Properties",
                        new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "CANNOSCALE", old, name) },
                        s => CadAnnotationScale.Set(s.Database, name, auto)
                    );
            }

            bool yes = string.Equals(text, "Yes", StringComparison.OrdinalIgnoreCase);

            if (!yes && !string.Equals(text, "No", StringComparison.OrdinalIgnoreCase))
            {
                return CadEditResult.Refuse(CadTexts.Format("error.property-editor.is-yes-or-no", label));
            }

            return label == "UCS icon On"
                ? document.Ucs.ChangeIconOn(yes, "Properties")
                : document.Ucs.ChangeIconAtOrigin(yes, "Properties");
        }
    }
}
