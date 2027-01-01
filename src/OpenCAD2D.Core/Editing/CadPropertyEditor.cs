using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Sets a property of the selected entities from the Properties panel, as AutoCAD's palette does: the row's label and the
    /// text typed into it, the text written as <see cref="CadProperties.Describe(CadDocument, CadSpace, IReadOnlyCollection{string})"/> shows it, so that what a row shows can be
    /// typed back. One call is one undo step.
    /// </summary>
    /// <remarks>
    /// The rows that can be set: Color (ByLayer, ByBlock, Red to White, an index 1 to 255, or red, green and blue as
    /// 255,128,0), Layer (a layer of the drawing), Linetype (ByLayer, ByBlock or a linetype of the drawing), Linetype scale (above
    /// nought), Lineweight (ByLayer, ByBlock, Default, or one of AutoCAD's widths in millimetres as 0.25 mm) and Transparency
    /// (ByLayer, ByBlock or the per cent 0 to 90) of every entity;
    /// the ends of a line; the centre, radius, diameter and circumference of a circle; the centre, radius and the start and end
    /// angles (in degrees) of an arc; the contents, height, rotation (in degrees) and position of a text and of an MTEXT; the
    /// text override of a dimension, "&lt;&gt; TYP" showing 3000 TYP on a dimension of 3 000, an empty one its measurement and
    /// one of a single space, which is not trimmed as every other value is, no text at all, as AutoCAD reads it; the arrowhead
    /// of a multileader, one of <see cref="CadArrowheads.Names"/> (its block made as AutoCAD makes it on first use) or a block
    /// of the drawing as a user arrow; and the rows AutoCAD 2021 sets of a polyline, an ellipse, a hatch, a dimension (as
    /// overrides of its variables, the dimension drawn again), an MTEXT, a block reference and its attributes, a viewport, a
    /// multileader, a point, an xline, a ray, a 2D solid, a 3D face, a 2D or 3D polyline, a raster image, a PDF underlay, a
    /// leader, a table, an attribute definition, a multiline, a spline, a feature control frame and a wipeout. Current vertex of a polyline, a 2D or 3D polyline, a 2D solid or a 3D face
    /// is no edit: it sets <see cref="CadSelection.CurrentVertex"/>. With
    /// no entity selected, the first five set the drawing's current settings, which new entities take, and so does
    /// Transparency (ByLayer, ByBlock or the per cent 0 to 90, as CETRANSPARENCY takes it); Annotation scale sets CANNOSCALE
    /// from the drawing's list of scales, and UCS icon On and UCS icon at origin set the icon as UCSICON does.
    /// </remarks>
    public static partial class CadPropertyEditor
    {
        private static readonly string[] ColorNames =
        {
            null,
            "Red",
            "Yellow",
            "Green",
            "Cyan",
            "Blue",
            "Magenta",
            "White",
        };

        /// <summary>Sets one property of entities.</summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The handles of the entities; null or empty for the drawing's current settings. Handles of which none is an object of the drawing (erased since) are refused, not read as none.</param>
        /// <param name="label">The row's label, as <see cref="CadProperties.Describe(CadDocument, CadSpace, IReadOnlyCollection{string})"/> gives it: "Layer", "Start X", "Radius".</param>
        /// <param name="value">The text typed.</param>
        /// <returns>What came of it; refused with the reason, nothing written, for a value that cannot be taken, a row that cannot
        /// be set, or an entity on a locked layer.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document, the label or the value is null.</exception>
        public static CadEditResult Set(
            CadDocument document,
            IReadOnlyCollection<string> handles,
            string label,
            string value
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (label == null)
            {
                throw new ArgumentNullException(nameof(label));
            }

            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            var sorted = new List<string>(handles ?? Array.Empty<string>());
            sorted.Sort(StringComparer.OrdinalIgnoreCase);
            var entities = new List<DxfEntity>();

            foreach (string handle in sorted)
            {
                DxfEntity entity = document.FindSelectable(handle);

                if (entity != null)
                {
                    entities.Add(entity);
                }
            }

            if (entities.Count == 0)
            {
                // Handles of objects gone from the drawing (erased since the palette read them) are a selection, not none: the
                // drawing's current settings are not theirs to change.
                return sorted.Count > 0
                    ? CadEditResult.Refuse(CadTexts.Get("error.property-editor.none-of-the-selected-objects-is"))
                    : SetCurrent(document, label, value.Trim());
            }

            if (label == "Current vertex" && entities.TrueForAll(HasCurrentVertex))
            {
                return Browse(document, entities, value.Trim());
            }

            int vertex = document.Selection.CurrentVertex;

            foreach (DxfEntity entity in entities)
            {
                string locked = LockedWords(document, entity);

                if (locked != null)
                {
                    return CadEditResult.Refuse(locked);
                }
            }

            string error = Writer(
                document,
                label,
                value,
                vertex,
                entities[0],
                out Action<DxfEntity> write,
                out string normal
            );

            if (error != null)
            {
                return CadEditResult.Refuse(error);
            }

            var planned = new List<CadEditRecord>();
            var attributes = new Dictionary<CadEditRecord, string>();
            DxfDatabase db = document.Database;

            for (int i = 0; i < entities.Count; i++)
            {
                string later = i > 0 ? Writer(document, label, value, vertex, entities[i], out _, out _) : null;

                if (later != null)
                {
                    // A dimension that has the row gives its own reason: it is read only as that one is set.
                    bool has =
                        entities[i] is DxfDimension
                        && CadProperties
                            .Describe(document, null, new[] { entities[i].Handle })
                            .Groups.Any(g => g.Rows.Any(r => r.Label == label));
                    return CadEditResult.Refuse(
                        has ? later : CadTexts.Format("error.property-editor.the-selected-objects-do-not-all", label)
                    );
                }

                if (!ChangesNothing(entities[i], label, value) && !IsShownWholeEnd(db, entities[i], label, value))
                {
                    planned.Add(PlannedChange(document, entities[i], label, normal));

                    if (entities[i] is DxfAttributeReference)
                    {
                        attributes[planned[planned.Count - 1]] = entities[i].Handle;
                    }
                }
            }

            // No edit, so no undo step, where the value says what every object is already.
            if (planned.Count == 0)
            {
                return CadEditResult.Done(planned);
            }

            return document.ApplyEdit("Properties", planned, s =>
            {
                var shares = new CadPictureShares(s.Database);
                List<DxfBlockTableRecord> blocks = MakesArrowhead(label) ? s.Database.BlockTable.ToList() : null;

                foreach (CadEditRecord record in planned)
                {
                    attributes.TryGetValue(record, out string attribute);
                    WriteOne(s, record, label, value, vertex, shares, attribute);
                }

                // An arrowhead block made by the row is drawn by an INSERT that named it before, as nothing.
                CadDimStyleEditor.RedrawsWhereMadeBlockIsNamed(s, planned[0], blocks);
            });
        }

        // Whether the value being set on this thread was typed into the palette.
        [ThreadStatic]
        private static bool _typed;

        /// <summary>
        /// <see cref="Set"/> for what is typed into the palette, where a bare number in an angle row is in the drawing's
        /// AUNITS, as the row shows it; a program's bare number is in degrees.
        /// </summary>
        internal static CadEditResult SetTyped(
            CadDocument document,
            IReadOnlyCollection<string> handles,
            string label,
            string value
        )
        {
            bool outer = _typed;
            _typed = true;

            try
            {
                return Set(document, handles, label, value);
            }
            finally
            {
                _typed = outer;
            }
        }

        // Whether a text is what a row shows: to 4 places as a program reads it, or typed into the palette, in the drawing's units.
        private static bool SaysWhatIsShown(DxfDatabase db, Func<string> read, string text) =>
            string.Equals(read(), text, StringComparison.Ordinal)
            || (_typed && string.Equals(CadProperties.InUnitsOf(db, read), text, StringComparison.Ordinal));

        // The End angle of a whole ellipse as its row writes it: in radians "6.2832r", past a whole turn, which taken as a
        // number would leave a sliver of 0.0004 degrees.
        private static bool IsShownWholeEnd(DxfDatabase db, DxfEntity entity, string label, string value) =>
            label == "End angle"
            && entity is DxfEllipse ellipse
            && ellipse.Closed
            && CadProperties.InUnitsOf(db, () => CadProperties.EllipseEnd(db, ellipse)) == value.Trim();

        // Associative = No on a hatch that is not, and Closed = No on a spline that is open, or that has no interior knot to
        // be opened at.
        private static bool ChangesNothing(DxfEntity entity, string label, string value) =>
            (
                label == "Annotative"
                && entity is DxfDBText words
                && CadCommands.IsSpanned(words)
                && words.Annotative != DxfAnnotativeStates.True
            )
            || string.Equals(value.Trim(), CadPropertyRow.NoText, StringComparison.OrdinalIgnoreCase)
                && (
                    (label == "Associative" && entity is DxfHatch hatch && !hatch.Associative)
                    || (
                        label == "Closed"
                        && entity is DxfSpline spline
                        && (
                            !spline.Closed
                            || (!spline.HasFitData && !spline.IsPeriodic && !CadCommands.HasInteriorKnot(spline))
                        )
                    )
                );

        /// <summary>The value of one row typed into each of several entities as one edit and one undo step, as <see cref="Set"/> types one value into all: the contents of a hundred texts, each its own, one change of the drawing and not a hundred.</summary>
        /// <param name="document">The document.</param>
        /// <param name="label">The row's label.</param>
        /// <param name="values">The handle of each entity and the text typed into its row.</param>
        /// <returns>What came of it; refused with the reason, nothing written, where any entity is gone, is on a locked layer, or cannot take its text.</returns>
        internal static CadEditResult SetEach(
            CadDocument document,
            string label,
            IReadOnlyList<KeyValuePair<string, string>> values
        )
        {
            var sorted = new List<KeyValuePair<string, string>>(values);
            sorted.Sort(
                (a, b) =>
                {
                    int byHandle = StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key);
                    return byHandle != 0 ? byHandle : StringComparer.Ordinal.Compare(a.Key, b.Key);
                }
            );
            int vertex = document.Selection.CurrentVertex;
            var planned = new List<CadEditRecord>();
            var attributes = new Dictionary<CadEditRecord, string>();

            foreach (KeyValuePair<string, string> pair in sorted)
            {
                DxfEntity entity = document.FindSelectable(pair.Key);

                if (entity == null)
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.property-editor.none-of-the-selected-objects-is"));
                }

                string refused = LockedWords(document, entity);

                string normal = null;
                refused = refused ?? Writer(document, label, pair.Value, vertex, entity, out _, out normal);

                if (refused != null)
                {
                    return CadEditResult.Refuse(refused);
                }

                planned.Add(PlannedChange(document, entity, label, normal));

                if (entity is DxfAttributeReference)
                {
                    attributes[planned[planned.Count - 1]] = entity.Handle;
                }
            }

            return document.ApplyEdit("Properties", planned, s =>
            {
                List<DxfBlockTableRecord> blocks = MakesArrowhead(label) ? s.Database.BlockTable.ToList() : null;

                for (int i = 0; i < planned.Count; i++)
                {
                    attributes.TryGetValue(planned[i], out string attribute);
                    WriteOne(s, planned[i], label, sorted[i].Value, vertex, attribute: attribute);
                }

                // An arrowhead block made by the row is drawn by an INSERT that named it before, as nothing.
                if (planned.Count > 0)
                {
                    CadDimStyleEditor.RedrawsWhereMadeBlockIsNamed(s, planned[0], blocks);
                }
            });
        }

        /// <summary>Whether a row's text is an arrowhead, which the edit makes the block of where the drawing has none.</summary>
        private static bool MakesArrowhead(string label) =>
            label == "Arrow" || label == "Arrow 1" || label == "Arrow 2" || label == "Arrowhead";

        /// <summary>Whether a row changes what each scale's context of an annotative multileader keeps.</summary>
        private static bool IsMLeaderScaleRow(string label) =>
            label == "Contents"
            || label == "Text style"
            || label == "Text color"
            || label == "Rotation"
            || label == "Defined width"
            || label == "Text height"
            || label == "Justify"
            || label == "Attachment type"
            || label == "Left Attachment"
            || label == "Right Attachment"
            || label == "Top Attachment"
            || label == "Bottom Attachment"
            || label == "Arrowhead Size"
            || label == "Landing distance"
            || label == "Landing gap";

        /// <summary>The words of the refusal of a change to an entity on a locked layer; null where its layer is not locked.</summary>
        private static string LockedWords(CadDocument document, DxfEntity entity) =>
            CadLayerEditor.IsLocked(document.Database, entity.Layer)
                ? CadTexts.Format(
                    "cmd.property-editor.the-is-on-a-locked-layer",
                    CadDocument.KindName(entity),
                    entity.Handle
                )
                : null;

        /// <summary>The planned change of a row of an entity: what the row reads now, and the value it is given, as the Writer normalised it.</summary>
        private static CadEditRecord PlannedChange(
            CadDocument document,
            DxfEntity entity,
            string label,
            string normal
        ) =>
            new CadEditRecord(
                CadEditRecordKind.PropertyChanged,
                // An attribute is of its block reference, which is what changes in the drawing.
                entity is DxfAttributeReference attribute
                && attribute.Owner is DxfBlockReference owner
                    ? owner.Handle
                    : entity.Handle,
                label,
                Read(document, entity, label),
                normal
            );

        /// <summary>
        /// Whether a row of an annotative multileader changes the current scale alone; its other rows of <see
        /// cref="IsMLeaderScaleRow"/> change every scale.
        /// </summary>
        private static bool IsMLeaderShownRow(string label) =>
            label == "Rotation"
            || label == "Justify"
            || label == "Attachment type"
            || label == "Left Attachment"
            || label == "Right Attachment"
            || label == "Top Attachment"
            || label == "Bottom Attachment";

        /// <summary>Writes the value of a row into the entity of one planned change, unless its owner has made the change.</summary>
        private static void WriteOne(
            CadEditScope s,
            CadEditRecord record,
            string label,
            string value,
            int vertex,
            CadPictureShares shares = null,
            string attribute = null
        )
        {
            if (s.IsHandled(record.Handle))
            {
                return;
            }

            DxfEntity entity =
                attribute == null ? s.Document.FindEntity(record.Handle) : s.Document.FindSelectable(attribute);
            Writer(s.Document, label, value, vertex, entity, out Action<DxfEntity> each, out _, shares);

            // A justified text, or an attribute a row of its tag changes, starts its baseline again where what drives that changed.
            var held = new List<DxfEntity> { entity };

            if (entity is DxfBlockReference reference)
            {
                held.AddRange(reference.AttributeCollection.Where(a => !a.IsErased && a.Tag == label));
            }

            List<string> keys = held.Select(CadCommands.StartKey).ToList();

            // The words and sizes of an annotative multileader are kept by each scale's context: all are visited, as the MTEXT
            // editor writes the words, and the rows of the scale shown write that one alone (OnShownScale).
            if (entity is DxfMLeader mleader && IsMLeaderScaleRow(label))
            {
                Action<DxfEntity> at =
                    IsMLeaderShownRow(label) && mleader.ContentType == DxfContentType.MTextContent
                        ? OnShownScale(s.Document, mleader, each)
                        : each;
                mleader.EditMLeaderAtEachScale(() => at(entity));
            }
            else if (!WriteAnnotative(s.Document, label, value, entity, each))
            {
                each(entity);
            }

            for (int i = 0; i < held.Count; i++)
            {
                CadCommands.RealignIfDriven(s.Document, held[i], keys[i]);
            }
        }

        /// <summary>
        /// The point a coordinate row of the palette belongs to, as AutoCAD 2021's Properties offers a pick-point button on it: the
        /// label without its axis, "Center" for Center X, Center Y and Center Z of a circle, an arc, an ellipse or a viewport,
        /// "Start" and "End" of a line, "Position" of a text, an MTEXT, a block reference or an OLE object, "Text alignment" of a
        /// text, "Vertex" of a polyline.
        /// Null for any other row: Radius, Scale X, Origin X of a hatch, Text position X of a dimension.
        /// </summary>
        internal static string PointName(string label)
        {
            if (label == null || label.Length < 3 || label[label.Length - 2] != ' ')
            {
                return null;
            }

            char axis = label[label.Length - 1];

            if (axis != 'X' && axis != 'Y' && axis != 'Z')
            {
                return null;
            }

            string name = label.Substring(0, label.Length - 2);
            return
                name == "Start"
                || name == "End"
                || name == "Center"
                || name == "Position"
                || name == "Insertion point"
                || name == "Text alignment"
                || name == "Vertex"
                ? name
                : null;
        }

        /// <summary>
        /// Sets the whole point a coordinate row belongs to, as the pick-point button of AutoCAD 2021's Properties does: X and Y of
        /// <paramref name="point"/> written to every entity as the rows of X and Y are when typed, each keeping its own Z, the two
        /// as one undo step. A refusal, as an entity on a locked layer or one without the point, writes nothing. A circle at
        /// (50, 50) picked to (120.5, 80.25) has its centre there after one call, and one undo puts it back.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handles">The handles of the entities.</param>
        /// <param name="label">The label of any of the point's rows: "Center X", "Center Z".</param>
        /// <param name="point">The point picked, in world coordinates.</param>
        /// <returns>What came of it; refused for a label that is no coordinate of a point (<see cref="PointName"/>).</returns>
        internal static CadEditResult SetPoint(
            CadDocument document,
            IReadOnlyCollection<string> handles,
            string label,
            GeoPoint2 point
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            string name = PointName(label);

            if (name == null || handles == null || handles.Count == 0)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.property-editor.is-no-coordinate-of-a-point", (label ?? string.Empty))
                );
            }

            // The text carries every figure, so that the point picked is not rounded to the row's precision.
            return document.InOneStep("Properties", () =>
            {
                CadEditResult result = Set(
                    document,
                    handles,
                    name + " X",
                    point.X.ToString("R", CultureInfo.InvariantCulture)
                );
                return result.Succeeded
                    ? Set(document, handles, name + " Y", point.Y.ToString("R", CultureInfo.InvariantCulture))
                    : result;
            });
        }

        /// <summary>The value a row shows for one entity, as the record's old value.</summary>
        private static string Read(CadDocument document, DxfEntity entity, string label)
        {
            if (label == "Transparency")
            {
                return CadProperties.TransparencyText(entity.Transparency);
            }

            return CadProperties.RowValue(document, entity, label);
        }

        /// <summary>Works out how a value is written to an entity: null and the writer, or the reason it cannot be.</summary>
        private static string Writer(
            CadDocument document,
            string label,
            string value,
            int vertex,
            DxfEntity entity,
            out Action<DxfEntity> write,
            out string normal,
            CadPictureShares shares = null
        )
        {
            // An attribute's Value row writes its words, as a text's Contents does.
            if (label == "Value" && entity is DxfAttributeReference)
            {
                label = CadTexts.Get("cmd.property-editor.contents");
            }

            _lunits = document.Database.Lunits;
            _aunits = document.Database.Aunits;

            try
            {
                return Plan(document, label, value, vertex, entity, out write, out normal, shares);
            }
            finally
            {
                _lunits = 0;
                _aunits = 0;
            }
        }

        private static string Plan(
            CadDocument document,
            string label,
            string value,
            int vertex,
            DxfEntity entity,
            out Action<DxfEntity> write,
            out string normal,
            CadPictureShares shares
        )
        {
            DxfDatabase db = document.Database;
            write = null;

            // AutoCAD reads a text override of one space as no text at all, so that one is kept as it is typed; so is a
            // dimension's prefix or suffix, whose spaces stand between it and the measurement, and so are the words of a
            // TEXT or an MTEXT, whose leading and trailing spaces are part of it (words of spaces alone are still no words).
            normal =
                (label == "Text override" && value == " ")
                || (entity is DxfDimension && CadProperties.IsAffixRow(label))
                || (label == "Contents" && (entity is DxfDBText || entity is DxfMText) && value.Trim().Length > 0)
                    ? value
                    : value.Trim();
            string text = normal;

            switch (label)
            {
                case "Color":
                {
                    string error = ParseColor(text, out DxfColor color);
                    write = e => e.Color = color;
                    return error;
                }

                case "Layer":
                {
                    DxfLayerTableRecord layer =
                        text.Length == 0 || !db.LayerTable.Has(text) ? null : db.LayerTable[text];

                    if (layer == null)
                    {
                        return CadTexts.Format("cmd.property-editor.the-drawing-has-no-layer", text);
                    }

                    string name = layer.Name;
                    normal = name;
                    write = e => e.Layer = name;
                    return null;
                }

                case "Linetype":
                {
                    string name;

                    if (
                        string.Equals(text, "ByLayer", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(text, "ByBlock", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        name = string.Equals(text, "ByLayer", StringComparison.OrdinalIgnoreCase)
                            ? "ByLayer"
                            : "ByBlock";
                    }
                    else if (text.Length > 0 && CadLinetypes.CanBeGiven(db, text))
                    {
                        name = text;
                    }
                    else
                    {
                        return CadTexts.Format("cmd.property-editor.the-drawing-has-no-linetype", text);
                    }

                    write = e => e.Linetype = name;
                    return null;
                }

                case "Linetype scale":
                {
                    if (!Number(text, out double scale) || scale <= 0.0)
                    {
                        return CadTexts.Get("cmd.property-editor.linetype-scale-is-a-number-above");
                    }

                    write = e => e.LinetypeScale = scale;
                    return null;
                }

                case "Plot style":
                {
                    if (db.PlotStyleMode)
                    {
                        return CadTexts.Get("cmd.property-editor.plot-style-is-bycolor-in-a");
                    }

                    string error = ResolvePlotStyle(
                        db,
                        text,
                        out string styleName,
                        out string styleType,
                        out string styleHandle
                    );

                    // A style of the layout's table the drawing's dictionary has not yet is added to it as the object takes it, as AutoCAD does.
                    if (error != null && CadCurrentPlotStyle.Find(document, text, out string listed))
                    {
                        normal = listed;
                        write = e => WritePlotStyle(e, null, CadCurrentPlotStyle.HandleOf(db, listed));
                        return null;
                    }

                    if (error != null)
                    {
                        return error;
                    }

                    normal = styleName;
                    write = e => WritePlotStyle(e, styleType, styleHandle);
                    return null;
                }

                case "Lineweight":
                {
                    string error = ParseLineWeight(text, out DxfLineWeight weight);
                    write = e => e.LineWeight = weight;
                    return error;
                }

                case "Transparency":
                {
                    string error = ParseTransparency(text, out DxfTransparency transparency);
                    write = e => e.Transparency = transparency;
                    return error;
                }

                case "Hyperlink":
                {
                    if (text.Length == 0)
                    {
                        write = e => e.Hyperlinks.Clear();
                        return null;
                    }

                    DxfHyperLink link = CadHyperlinks.Make(text, string.Empty, string.Empty);
                    string problem = CadHyperlinks.TooLong(link);

                    if (problem != null)
                    {
                        return problem;
                    }

                    write = e =>
                    {
                        e.Hyperlinks.Clear();
                        e.Hyperlinks.Add(link);
                    };
                    return null;
                }

                case "Thickness":
                {
                    if (!TryGetThickness(entity, out _))
                    {
                        return CadTexts.Format("cmd.property-editor.a-has-no-thickness", CadDocument.KindName(entity));
                    }

                    if (!Number(text, out double depth))
                    {
                        return CadTexts.Get("cmd.property-editor.thickness-is-a-number");
                    }

                    write = e => TrySetThickness(e, depth);
                    return null;
                }

                case "Text override" when entity is DxfDimension:
                    write = e => Override(db, (DxfDimension)e, text, shares);
                    return null;
                case "Arrowhead" when entity is DxfMLeader:
                {
                    // One of AutoCAD's arrowheads, its block made on first use, or a block of the drawing as a user arrow.
                    string name = ArrowNamed(db, text);

                    if (name == null)
                    {
                        return CadTexts.Format("cmd.common.no-arrowhead", text);
                    }

                    normal = name;
                    write = e => ((DxfMLeader)e).ArrowSymbol = CadArrowheads.Ensure(db, name);
                    return null;
                }
            }

            return Own(document, label, text, vertex, entity, ref write, shares);
        }

        /// <summary>The rows of an entity's own kind.</summary>
        private static string Own(
            CadDocument document,
            string label,
            string text,
            int vertex,
            DxfEntity entity,
            ref Action<DxfEntity> write,
            CadPictureShares shares = null
        )
        {
            DxfDatabase db = document.Database;
            bool number = Number(label, text, out double v);
            string notNumber = CadTexts.Format("cmd.property-editor.is-a-number", label);
            string notPositive = CadTexts.Format("cmd.property-editor.is-a-number-above-nought", label);

            if (label == "Annotative" || label == "Annotative scale")
            {
                if (label == "Annotative scale")
                {
                    return CadTexts.Get("cmd.property-editor.annotative-scale-is-read-only-here");
                }

                if (!CadCommands.CanMakeAnnotative(entity))
                {
                    return CadTexts.Format(
                        "cmd.property-editor.a-is-not-made-annotative-here",
                        CadDocument.KindName(entity)
                    );
                }

                bool yes = string.Equals(text, "Yes", StringComparison.OrdinalIgnoreCase);

                if (!yes && !string.Equals(text, "No", StringComparison.OrdinalIgnoreCase))
                {
                    return CadTexts.Get("cmd.property-editor.annotative-is-yes-or-no");
                }

                write = e =>
                {
                    string why = CadCommands.SetAnnotative(db, e, yes);

                    if (why != null)
                    {
                        throw new InvalidOperationException(why);
                    }
                };
                return null;
            }

            switch (entity)
            {
                case DxfLine _:
                    switch (label)
                    {
                        case "Start X":
                            write = e =>
                            {
                                var l = (DxfLine)e;
                                l.StartPoint = new GeoPoint3(v, l.StartPoint.Y, l.StartPoint.Z);
                            };
                            return number ? null : notNumber;
                        case "Start Y":
                            write = e =>
                            {
                                var l = (DxfLine)e;
                                l.StartPoint = new GeoPoint3(l.StartPoint.X, v, l.StartPoint.Z);
                            };
                            return number ? null : notNumber;
                        case "Start Z":
                            write = e =>
                            {
                                var l = (DxfLine)e;
                                l.StartPoint = new GeoPoint3(l.StartPoint.X, l.StartPoint.Y, v);
                            };
                            return number ? null : notNumber;
                        case "End X":
                            write = e =>
                            {
                                var l = (DxfLine)e;
                                l.EndPoint = new GeoPoint3(v, l.EndPoint.Y, l.EndPoint.Z);
                            };
                            return number ? null : notNumber;
                        case "End Y":
                            write = e =>
                            {
                                var l = (DxfLine)e;
                                l.EndPoint = new GeoPoint3(l.EndPoint.X, v, l.EndPoint.Z);
                            };
                            return number ? null : notNumber;
                        case "End Z":
                            write = e =>
                            {
                                var l = (DxfLine)e;
                                l.EndPoint = new GeoPoint3(l.EndPoint.X, l.EndPoint.Y, v);
                            };
                            return number ? null : notNumber;
                    }

                    break;
                case DxfCircle _:
                    switch (label)
                    {
                        case "Center X":
                            write = e =>
                            {
                                var c = (DxfCircle)e;
                                c.Center = new GeoPoint3(v, c.Center.Y, c.Center.Z);
                            };
                            return number ? null : notNumber;
                        case "Center Y":
                            write = e =>
                            {
                                var c = (DxfCircle)e;
                                c.Center = new GeoPoint3(c.Center.X, v, c.Center.Z);
                            };
                            return number ? null : notNumber;
                        case "Center Z":
                            write = e =>
                            {
                                var c = (DxfCircle)e;
                                c.Center = new GeoPoint3(c.Center.X, c.Center.Y, v);
                            };
                            return number ? null : notNumber;
                        case "Radius":
                            write = e => ((DxfCircle)e).Radius = v;
                            return number && v > 0.0 ? null : notPositive;
                        case "Diameter":
                            write = e => ((DxfCircle)e).Radius = v / 2.0;
                            return number && v > 0.0 ? null : notPositive;
                        case "Circumference":
                            write = e => ((DxfCircle)e).Radius = v / (2.0 * Math.PI);
                            return number && v > 0.0 ? null : notPositive;
                    }

                    break;
                case DxfArc _:
                    switch (label)
                    {
                        case "Center X":
                            write = e =>
                            {
                                var a = (DxfArc)e;
                                a.Center = new GeoPoint3(v, a.Center.Y, a.Center.Z);
                            };
                            return number ? null : notNumber;
                        case "Center Y":
                            write = e =>
                            {
                                var a = (DxfArc)e;
                                a.Center = new GeoPoint3(a.Center.X, v, a.Center.Z);
                            };
                            return number ? null : notNumber;
                        case "Center Z":
                            write = e =>
                            {
                                var a = (DxfArc)e;
                                a.Center = new GeoPoint3(a.Center.X, a.Center.Y, v);
                            };
                            return number ? null : notNumber;
                        case "Radius":
                            write = e => ((DxfArc)e).Radius = v;
                            return number && v > 0.0 ? null : notPositive;
                        case "Start angle":
                            write = e => ((DxfArc)e).StartAngle = Direction(db, v);
                            return number ? null : notNumber;
                        case "End angle":
                            write = e => ((DxfArc)e).EndAngle = Direction(db, v);
                            return number ? null : notNumber;
                    }

                    break;
                case DxfDBText _:
                    switch (label)
                    {
                        case "Contents":
                            write = e => CadFields.ReplaceWords(e, text);
                            return text.Length > 0 ? null : CadTexts.Get("cmd.property-editor.a-text-has-contents");
                        case "Height":
                            write = e => ((DxfDBText)e).Height = v;
                            return number && v > 0.0 ? null : notPositive;
                        case "Rotation":
                            write = e => ((DxfDBText)e).Rotation = Direction(db, v);
                            return !number ? notNumber
                                : CadCommands.IsSpanned((DxfDBText)entity)
                                    ? CadTexts.Get("cmd.property-editor.an-aligned-or-fitted-text-is")
                                : null;
                        case "Position X":
                        case "Position Y":
                        case "Position Z":
                            write = e => MovePosition(db, (DxfDBText)e, label, v);
                            DxfDBText stands = CadCommands.ShownText(CadDocument.Showing(db), (DxfDBText)entity);
                            return stands.IsDefaultAlignment || CadCommands.IsSpanned(stands)
                                ? number
                                    ? null
                                    : notNumber
                                : CadTexts.Get("cmd.property-editor.position-is-read-only-for-a");
                    }

                    break;
                case DxfMText _:
                    switch (label)
                    {
                        case "Contents":
                            write = e => CadFields.ReplaceWords(e, text);
                            return text.Length > 0 ? null : CadTexts.Get("cmd.property-editor.an-mtext-has-contents");
                        case "Text height":
                            write = e => ((DxfMText)e).TextHeight = v;
                            return number && v > 0.0 ? null : notPositive;
                        case "Rotation":
                            write = e => ((DxfMText)e).Rotation = document.Ucs.Current.AngleToWorld(Direction(db, v));
                            return number ? null : notNumber;
                        case "Position X":
                            write = e =>
                            {
                                var m = (DxfMText)e;
                                m.Location = new GeoPoint3(v, m.Location.Y, m.Location.Z);
                            };
                            return number ? null : notNumber;
                        case "Position Y":
                            write = e =>
                            {
                                var m = (DxfMText)e;
                                m.Location = new GeoPoint3(m.Location.X, v, m.Location.Z);
                            };
                            return number ? null : notNumber;
                        case "Position Z":
                            write = e =>
                            {
                                var m = (DxfMText)e;
                                m.Location = new GeoPoint3(m.Location.X, m.Location.Y, v);
                            };
                            return number ? null : notNumber;
                    }

                    break;
                case DxfOle2Frame _ when OleRowLabels.Contains(label):
                    return OleRow(label, text, ref write);
                case DxfViewport viewport
                    when label == "Display locked"
                        || label == "Annotation scale"
                        || label == "Standard scale"
                        || label == "Custom scale":
                    return ViewportRow(db, label, text, viewport, ref write);
            }

            if (More(document, label, text, vertex, entity, out write, out string error, shares))
            {
                return error;
            }

            write = null;
            return CadTexts.Format(
                "cmd.property-editor.the-property-of-a-cannot-be",
                label,
                CadDocument.KindName(entity)
            );
        }

        /// <summary>
        /// A viewport's rows: Display locked (Yes or No); Standard scale, one of <see cref="CadViewports.StandardScales"/>, and
        /// Custom scale, the paper units to the model unit above nought, each making the view's height the frame's over the
        /// scale about the same centre, as AutoCAD's palette does; a viewport whose display is locked keeps its scale.
        /// </summary>
        private static string ViewportRow(
            DxfDatabase db,
            string label,
            string text,
            DxfViewport viewport,
            ref Action<DxfEntity> write
        )
        {
            switch (label)
            {
                case "Display locked":
                {
                    bool yes = string.Equals(text, "Yes", StringComparison.OrdinalIgnoreCase);

                    if (!yes && !string.Equals(text, "No", StringComparison.OrdinalIgnoreCase))
                    {
                        return CadTexts.Get("cmd.property-editor.display-locked-is-yes-or-no");
                    }

                    write = e => ((DxfViewport)e).Locked = yes;
                    return null;
                }

                case "Annotation scale":
                {
                    if (viewport.Number == 1 || !(viewport.Height > 0.0))
                    {
                        return CadTexts.Get("cmd.property-editor.the-viewport-of-the-sheet-has");
                    }

                    DxfAnnotationScale named = CadCommands.ScaleNamed(db, text);

                    if (named != null)
                    {
                        // AutoCAD 2021 keeps viewport Annotation scale in ASDK_XREC_ANNOTATION_SCALE_INFO independently of
                        // CustomScale and allows editing it even while Display locked is Yes.
                        string scaleName = named.Name;
                        write = e =>
                        {
                            DxfAnnotationScale target = CadCommands.ScaleNamed(db, scaleName);

                            if (target != null)
                            {
                                CadAnnotationScale.SetViewportAnnotationScale(db, (DxfViewport)e, target);
                            }
                        };
                        return null;
                    }

                    if (!CadAnnotationScale.HasScales(db) && CadViewports.TryReadScale(text, out double legacyScale))
                    {
                        // A pre-R2007 drawing without ACAD_SCALELIST takes a ratio such as 1:50 on CustomScale.
                        if (viewport.Locked)
                        {
                            return CadTexts.Get("cmd.property-editor.the-viewports-display-is-locked");
                        }

                        write = e => ((DxfViewport)e).CustomScale = legacyScale;
                        return null;
                    }

                    return CadTexts.Format("cmd.property-editor.the-drawing-has-no-annotation-scale", text);
                }

                case "Standard scale":
                case "Custom scale":
                {
                    double scale;

                    if (label == "Standard scale")
                    {
                        if (!CadViewports.StandardScales.Contains(text) || !CadViewports.TryReadScale(text, out scale))
                        {
                            return CadTexts.Format(
                                "cmd.property-editor.standard-scale-is-one-of",
                                string.Join(", ", CadViewports.StandardScales)
                            );
                        }
                    }
                    else if (!Number(text, out scale) || !(scale > 0.0))
                    {
                        return CadTexts.Get("cmd.property-editor.custom-scale-is-a-number-above");
                    }

                    if (viewport.Locked)
                    {
                        return CadTexts.Get("cmd.property-editor.the-viewports-display-is-locked");
                    }

                    if (viewport.Number == 1 || !(viewport.Height > 0.0))
                    {
                        return CadTexts.Get("cmd.property-editor.the-viewport-of-the-sheet-has");
                    }

                    write = e => ((DxfViewport)e).CustomScale = scale;
                    return null;
                }
            }

            write = null;
            return CadTexts.Format("cmd.property-editor.the-property-of-a-viewport-cannot", label);
        }

        /// <summary>The current settings of the drawing, set with no entity selected.</summary>
        private static CadEditResult SetCurrent(CadDocument document, string label, string text)
        {
            DxfDatabase db = document.Database;
            Action<DxfDatabase> write;
            string error;

            if (
                document.BlockEditor is CadBlockEditor editor
                && !editor.IsCurrentDrawing
                && (
                    label == "Description"
                    || label == "Units"
                    || label == "Allow exploding"
                    || label == "Scale uniformly"
                )
            )
            {
                return SetBlock(document, editor, label, text);
            }

            switch (label)
            {
                case "Color":
                    error = ParseColor(text, out DxfColor color);
                    write = d => d.Cecolor = color;
                    break;
                case "Layer":
                    return CadLayerEditor.SetCurrent(document, text);
                case "Linetype":
                {
                    string name =
                        string.Equals(text, "ByLayer", StringComparison.OrdinalIgnoreCase) ? "ByLayer"
                        : string.Equals(text, "ByBlock", StringComparison.OrdinalIgnoreCase) ? "ByBlock"
                        : text;
                    error =
                        name == "ByLayer" || name == "ByBlock" || (name.Length > 0 && CadLinetypes.CanBeGiven(db, name))
                            ? null
                            : CadTexts.Format("error.property-editor.the-drawing-has-no-linetype", text);
                    write = d => d.Celtype = name;
                    break;
                }

                case "Linetype scale":
                    error =
                        Number(text, out double scale) && scale > 0.0
                            ? null
                            : CadTexts.Get("error.property-editor.linetype-scale-is-a-number-above");
                    write = d => d.Celtscale = scale;
                    break;
                case "Lineweight":
                    error = ParseLineWeight(text, out DxfLineWeight weight);
                    write = d => d.Celweight = weight;
                    break;
                case "Transparency":
                    error = ParseTransparency(text, out DxfTransparency transparency);
                    write = d => d.Cetransparency = transparency;
                    break;
                case "Plot style":
                    return CadCurrentPlotStyle.Set(document, text);
                case "Annotation scale":
                case "UCS icon On":
                case "UCS icon at origin":
                    return SetDrawing(document, label, text);
                default:
                    return CadEditResult.Refuse(
                        CadTexts.Format("error.property-editor.the-property-of-the-drawing-cannot", label)
                    );
            }

            if (error != null)
            {
                return CadEditResult.Refuse(error);
            }

            return document.ApplyEdit(
                "Properties",
                new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, label, null, text) },
                s => write(s.Database)
            );
        }

        /// <summary>
        /// Sets a row of the Block group the Block Editor shows with nothing selected: the description, unit or flags of the
        /// block opened, one undo step of the editor's session. A drawing older than R2007, which holds no unit or flag of a
        /// block, refuses those.
        /// </summary>
        private static CadEditResult SetBlock(CadDocument document, CadBlockEditor editor, string label, string text)
        {
            string name = editor.Name;
            Action<DxfBlockTableRecord> write;

            switch (label)
            {
                case "Description":
                    write = b => b.Comments = text;
                    break;
                case "Units":
                    int at = CadBlockUnits.IndexOf(text);

                    if (at < 0)
                    {
                        return CadEditResult.Refuse(CadTexts.Format("error.property-editor.no-unit-is-named", text));
                    }

                    DxfUnits units = CadBlockUnits.Values[at];
                    write = b => b.Units = units;
                    break;
                default:
                    bool yes = string.Equals(text, "Yes", StringComparison.OrdinalIgnoreCase);

                    if (!yes && !string.Equals(text, "No", StringComparison.OrdinalIgnoreCase))
                    {
                        return CadEditResult.Refuse(CadTexts.Format("error.property-editor.is-yes-or-no", label));
                    }

                    write =
                        label == "Allow exploding"
                            ? (Action<DxfBlockTableRecord>)(b => b.Explodable = yes)
                            : b => b.BlockScaling = yes ? DxfBlockScaling.Uniform : DxfBlockScaling.Any;
                    break;
            }

            // A value the drawing's version cannot hold throws, and the edit fails with its message, nothing written.
            return document.ApplyEdit(
                "Properties",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Block " + label, null, text) }, // not translated: the name of an edit, read by programs
                s => write(s.Database.BlockTable[name])
            );
        }

        /// <summary>
        /// Sets a dimension's text override, as AutoCAD's palette sets it, and the words of its picture with it, so that it shows at
        /// once: the measurement where the text is empty, in the place of a &lt;&gt; of it. A picture another dimension draws with
        /// too, as a copy's, is left for AutoCAD to draw anew.
        /// </summary>
        private static void Override(
            DxfDatabase db,
            DxfDimension dimension,
            string text,
            CadPictureShares shares = null
        )
        {
            dimension.DimensionText = text;
            DxfBlockTableRecord picture = dimension.DimBlock;

            if (
                picture == null
                || double.IsNaN(dimension.Measurement)
                || double.IsInfinity(dimension.Measurement)
                || SharesPicture(db, dimension, picture, shares)
            )
            {
                return;
            }

            string words = CadCommands.FormatDimensionWords(
                dimension,
                dimension.Measurement,
                text,
                CadCommands.DimensionPrefix(dimension)
            );

            foreach (DxfEntity entity in picture)
            {
                if (entity.IsErased)
                {
                    continue;
                }

                if (entity is DxfMText mtext)
                {
                    mtext.Contents = CadCommands.BlockWords(dimension.GetDimstyleData(), words);
                }
                else if (entity is DxfDBText single)
                {
                    single.TextString = words;
                }
            }
        }

        /// <summary>
        /// Whether another dimension of model space, a layout or a block definition draws with the same picture. A change that
        /// asks it of many dimensions passes <paramref name="shares"/>, which answers from one count of the drawing.
        /// </summary>
        internal static bool SharesPicture(
            DxfDatabase db,
            DxfDimension dimension,
            DxfBlockTableRecord picture,
            CadPictureShares shares = null
        )
        {
            if (shares != null)
            {
                return shares.Shares(dimension, picture);
            }

            foreach (DxfDimension other in ActiveDimensions(db))
            {
                if (
                    !ReferenceEquals(other, dimension)
                    && other.DimBlock != null
                    && string.Equals(other.DimBlock.Name, picture.Name, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Names of picture blocks referenced by more than one active dimension across model space, layouts and block
        /// definitions, gathered in a single pass for batch operations such as EXPLODE.
        /// </summary>
        internal static HashSet<string> SharedPictures(DxfDatabase db)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var shared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfDimension dimension in ActiveDimensions(db))
            {
                DxfBlockTableRecord block = dimension.DimBlock;

                if (block != null && !string.IsNullOrEmpty(block.Name) && !seen.Add(block.Name))
                {
                    shared.Add(block.Name);
                }
            }

            return shared;
        }

        internal static IEnumerable<DxfDimension> ActiveDimensions(DxfDatabase db)
        {
            foreach (DxfBlockTableRecord owner in db.BlockTable)
            {
                // The pictures of dimensions and tables (*D, *T) hold lines and words, never a dimension: passed over, so that the walk
                // costs about what it did over the layouts alone.
                if (
                    owner.Name != null
                    && (
                        owner.Name.StartsWith("*D", StringComparison.OrdinalIgnoreCase)
                        || owner.Name.StartsWith("*T", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    continue;
                }

                foreach (DxfEntity entity in owner)
                {
                    if (!entity.IsErased && entity is DxfDimension dimension)
                    {
                        yield return dimension;
                    }
                }
            }
        }

        private static void Shift(DxfEntity entity, double dx, double dy, double dz) =>
            entity.TransformBy(GeoTransform3.Translation(new GeoVector3(dx, dy, dz)));

        /// <summary>
        /// The direction a row was given in degrees counted as the drawing counts angles, from ANGBASE and clockwise with
        /// ANGDIR 1, in radians from the X axis as an entity keeps it.
        /// </summary>
        internal static double Direction(DxfDatabase db, double degrees) =>
            Turn(CadUnits.ToDirection((degrees % 360.0) * Math.PI / 180.0, db.Angbase, db.Angdir) * 180.0 / Math.PI);

        internal static double Turn(double degrees)
        {
            double radians = degrees * Math.PI / 180.0;
            radians -= Math.Floor(radians / (2.0 * Math.PI)) * 2.0 * Math.PI;
            return radians >= 2.0 * Math.PI ? 0.0 : radians;
        }

        /// <summary>Reads an entity's thickness (group 39) where its kind holds one: line, circle, arc, text, point, solid or polyline.</summary>
        internal static bool TryGetThickness(DxfEntity entity, out double thickness)
        {
            switch (entity)
            {
                case DxfLine line:
                    thickness = line.Thickness;
                    return true;
                case DxfCircle circle:
                    thickness = circle.Thickness;
                    return true;
                case DxfArc arc:
                    thickness = arc.Thickness;
                    return true;
                case DxfDBText text:
                    thickness = text.Thickness;
                    return true;
                case DxfDBPoint point:
                    thickness = point.Thickness;
                    return true;
                case DxfSolid solid:
                    thickness = solid.Thickness;
                    return true;
                case DxfPolyline polyline:
                    thickness = polyline.Thickness;
                    return true;
                case DxfPolyline2d polyline2d:
                    thickness = polyline2d.Thickness;
                    return true;
                default:
                    thickness = 0.0;
                    return false;
            }
        }

        /// <summary>Gives an entity the thickness where its kind holds one; false for any other kind.</summary>
        internal static bool TrySetThickness(DxfEntity entity, double depth)
        {
            switch (entity)
            {
                case DxfLine line:
                    line.Thickness = depth;
                    return true;
                case DxfCircle circle:
                    circle.Thickness = depth;
                    return true;
                case DxfArc arc:
                    arc.Thickness = depth;
                    return true;
                case DxfDBText text:
                    text.Thickness = depth;
                    return true;
                case DxfDBPoint point:
                    point.Thickness = depth;
                    return true;
                case DxfSolid solid:
                    solid.Thickness = depth;
                    return true;
                case DxfPolyline polyline:
                    polyline.Thickness = depth;
                    return true;
                case DxfPolyline2d polyline2d:
                    polyline2d.Thickness = depth;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Resolves a plot style name (ByLayer, ByBlock or an entry in the drawing's plot-style dictionary) into its canonical
        /// display name, DXF group 380 type and group 390 handle: null on success, else AutoCAD's refusal.
        /// </summary>
        internal static string ResolvePlotStyle(
            DxfDatabase db,
            string text,
            out string name,
            out string type,
            out string handle
        )
        {
            name = "ByLayer";
            type = null;
            handle = null;

            if (string.Equals(text, "ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (string.Equals(text, "ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                name = "ByBlock";
                type = "1";
                return null;
            }

            string found = CadLayerEditor.FindPlotStyle(db, text);

            if (found != null)
            {
                name = found;
                handle = db.PlotStyleNameDictionary.GetAt(found)?.Handle;
                return null;
            }

            return CadTexts.Get("cmd.common.unknown-plot-style");
        }

        /// <summary>
        /// Writes an entity's plot style groups (380 and 390), matching AutoCAD 2021: ByLayer clears both, ByBlock sets
        /// 380 = 1 without 390, and a named plot style sets group 390 without 380.
        /// </summary>
        internal static void WritePlotStyle(DxfEntity entity, string type, string handle)
        {
            DxfFile file = entity.Item.File;

            if (!string.Equals(type, file.CommonValueOf(entity.Item, 380)?.Trim(), StringComparison.Ordinal))
            {
                file.SetCommon(entity.Item, 380, type);
            }

            if (!string.Equals(handle, file.CommonValueOf(entity.Item, 390)?.Trim(), StringComparison.Ordinal))
            {
                file.SetCommon(entity.Item, 390, handle);
            }
        }

        // The groups of an entity's look that the current values of a drawing write: linetype, colour (index, true colour,
        // name in its book), linetype scale, lineweight, transparency and plot style.
        private static readonly int[] LookGroups = { 6, 62, 420, 430, 48, 370, 440, 380, 390 };

        /// <summary>
        /// What puts an entity's groups of linetype, colour, linetype scale, lineweight, transparency and plot style back as
        /// they are now, for one that is only shown in others: a group it has not is taken off again, not left at its default.
        /// </summary>
        internal static Action KeepLookGroups(DxfEntity entity)
        {
            DxfFile file = entity.Item.File;
            string[] values = new string[LookGroups.Length];

            for (int i = 0; i < values.Length; i++)
            {
                values[i] = file.CommonValueOf(entity.Item, LookGroups[i]);
            }

            return () =>
            {
                for (int i = 0; i < values.Length; i++)
                {
                    if (
                        !string.Equals(
                            values[i],
                            file.CommonValueOf(entity.Item, LookGroups[i]),
                            StringComparison.Ordinal
                        )
                    )
                    {
                        file.SetCommon(entity.Item, LookGroups[i], values[i]);
                    }
                }
            };
        }

        /// <summary>LUNITS and AUNITS of the drawing whose row is being read on this thread; 0 outside <see cref="Writer"/>.</summary>
        [ThreadStatic]
        private static int _lunits;

        [ThreadStatic]
        private static int _aunits;

        /// <summary>
        /// A number typed into a row: in the invariant culture, or else a length as the drawing's LUNITS writes one, so that
        /// what an architectural drawing shows, 1'-2", is read back as 14.
        /// </summary>
        internal static bool Number(string text, out double value)
        {
            if (
                double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value)
                && !double.IsInfinity(value)
            )
            {
                return true;
            }

            return _lunits != 0 && _lunits != 2 && CadUnits.TryLength(text, _lunits, out value);
        }

        /// <summary>
        /// The number of a row's text: for a row of an angle in a drawing whose AUNITS is not decimal degrees, the angle as
        /// those units write one, given in degrees as the rows take it; else <see cref="Number(string, out double)"/>. A bare
        /// number of a program (<see cref="Set"/>, MCP, a plugin) is in degrees whatever AUNITS is.
        /// </summary>
        internal static bool Number(string label, string text, out double value)
        {
            if (_aunits == 0 || !IsAngleRow(label))
            {
                return Number(text, out value);
            }

            if (!_typed && Number(text, out value))
            {
                return true;
            }

            bool read = CadUnits.TryAngle(text, _aunits, out double radians);
            value = radians * 180.0 / Math.PI;
            return read;
        }

        private static bool IsAngleRow(string label) =>
            label == "Angle"
            || label == "Start angle"
            || label == "End angle"
            || label == "Rotation"
            || label == "Block rotation"
            || label == "Obliquing"
            || label == "Text rotation";

        /// <summary>A colour as the palette writes it: ByLayer, ByBlock, Red to White, an index 1 to 255, or red, green and blue.</summary>
        internal static string ParseColor(string text, out DxfColor color)
        {
            color = null;

            if (string.Equals(text, "ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                color = DxfColor.ByLayer;
                return null;
            }

            if (string.Equals(text, "ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                color = DxfColor.ByBlock;
                return null;
            }

            for (int i = 1; i < ColorNames.Length; i++)
            {
                if (string.Equals(text, ColorNames[i], StringComparison.OrdinalIgnoreCase))
                {
                    color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)i);
                    return null;
                }
            }

            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index))
            {
                if (index < 1 || index > 255)
                {
                    return CadTexts.Get("cmd.property-editor.a-colours-index-is-1-to");
                }

                color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)index);
                return null;
            }

            string[] parts = text.Split(',');

            if (
                parts.Length == 3
                && byte.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out byte r)
                && byte.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out byte g)
                && byte.TryParse(parts[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out byte b)
            )
            {
                color = DxfColor.FromRgb(r, g, b);
                return null;
            }

            return CadTexts.Get("cmd.property-editor.a-colour-is-bylayer-byblock-a");
        }

        /// <summary>A colour as the palette writes it, so that it can be typed back: ByLayer, ByBlock, Red to White, 30, or 10,20,30.</summary>
        internal static string ColorName(DxfColor color)
        {
            if (color.IsByLayer)
            {
                return "ByLayer";
            }

            if (color.IsByBlock)
            {
                return "ByBlock";
            }

            if (color.IsByColor)
            {
                return color.Red.ToString(CultureInfo.InvariantCulture)
                    + ","
                    + color.Green.ToString(CultureInfo.InvariantCulture)
                    + ","
                    + color.Blue.ToString(CultureInfo.InvariantCulture);
            }

            return color.ColorIndex >= 1 && color.ColorIndex <= 7
                ? ColorNames[color.ColorIndex]
                : color.ColorIndex.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Builds a transparency from AutoCAD's CETRANSPARENCY code: -1 ByLayer, -2 ByBlock, or 0 to 90 per cent.</summary>
        internal static DxfTransparency TransparencyFromCode(int code) =>
            code == -1 ? DxfTransparency.ByLayer
            : code == -2 ? DxfTransparency.ByBlock
            : new DxfTransparency((byte)Math.Floor(255.0 * (100 - code) / 100.0));

        /// <summary>
        /// A transparency as the palette writes it: ByLayer, ByBlock, or the per cent a whole number from 0, solid, to 90, which
        /// is the alpha 255 for 0 and 178 for 30 (255 times the part left, kept whole), as AutoCAD keeps it.
        /// </summary>
        internal static string ParseTransparency(string text, out DxfTransparency transparency)
        {
            transparency = DxfTransparency.ByLayer;

            if (string.Equals(text, "ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (string.Equals(text, "ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                transparency = DxfTransparency.ByBlock;
                return null;
            }

            if (
                int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int percent)
                && percent >= 0
                && percent <= 90
            )
            {
                transparency = TransparencyFromCode(percent);
                return null;
            }

            return CadTexts.Get("cmd.property-editor.requires-bylayer-byblock-or-an-integer");
        }

        /// <summary>A lineweight as the palette writes it: ByLayer, ByBlock, Default, or one of AutoCAD's widths as 0.25 mm.</summary>
        internal static string ParseLineWeight(string text, out DxfLineWeight weight)
        {
            weight = DxfLineWeight.ByLayer;

            if (string.Equals(text, "ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (string.Equals(text, "ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                weight = DxfLineWeight.ByBlock;
                return null;
            }

            if (string.Equals(text, "Default", StringComparison.OrdinalIgnoreCase))
            {
                weight = DxfLineWeight.ByLineWeightDefault;
                return null;
            }

            string number = text.EndsWith("mm", StringComparison.OrdinalIgnoreCase)
                ? text.Substring(0, text.Length - 2).Trim()
                : text;

            if (Number(number, out double millimetres))
            {
                int hundredths = (int)Math.Round(millimetres * 100.0, MidpointRounding.AwayFromZero);

                if (
                    Math.Abs(hundredths - millimetres * 100.0) < 1E-6
                    && hundredths >= 0
                    && Enum.IsDefined(typeof(DxfLineWeight), hundredths)
                )
                {
                    weight = (DxfLineWeight)hundredths;
                    return null;
                }
            }

            return CadTexts.Get("cmd.property-editor.a-lineweight-is-bylayer-byblock-default");
        }
    }
}
