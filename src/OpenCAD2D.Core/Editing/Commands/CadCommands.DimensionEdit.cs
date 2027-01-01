using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The commands that change dimensions already drawn: DIMEDIT, DIMTEDIT, DIMSPACE and DIMBREAK.</summary>
    /// <remarks>
    /// Each writes into the dimension's record what AutoCAD writes (its text, the place and turn of its words, the oblique angle
    /// of its extension lines, the place of its dimension line), then draws its picture anew from it, as AutoCAD draws a
    /// dimension again; a picture another dimension draws with too is first given to this one as a block of its own. A
    /// dimension of a model drawing whose owner does not let it be changed is left as it is, with the owner's words. Each run is
    /// one undo step.
    /// </remarks>
    internal static partial class CadCommands
    {
        /// <summary>
        /// DIMEDIT: Home puts the words of the dimensions selected back where their style puts them, level with the line; New
        /// gives them a text (&lt;&gt; for the measurement); Rotate turns their words to an angle (0 for the style's); Oblique
        /// slants the extension lines of the linear ones to a direction, counted as the drawing counts angles, as for an
        /// isometric view, and keeps it as AutoCAD keeps it, from the dimension line: 30 for a dimension rotated 30 slanted to
        /// 60; with angles counted from north, clockwise, 30 slants them 60 degrees from the X axis, as AutoCAD 2021 does.
        /// </summary>
        private static IEnumerable<CadPrompt> DimEdit(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.dimension-edit.enter-type-of-dimension-editing"),
                new[] { "Home", "New", "Rotate", "Oblique" },
                "Home"
            );
            string kind = c.Input.Kind == CadInputKind.Keyword ? c.Input.Text : null;

            if (kind == null)
            {
                yield break;
            }

            string text = null;
            double angle = 0.0;
            double typedAngle = 0.0;
            double? textAngle = null;

            if (kind == "New")
            {
                yield return DimMTextPrompt(
                    c,
                    DimStyle(c, null),
                    CadTexts.Get("cmd.dimension-edit.enter-dimension-text")
                );
                text = c.Input.Kind == CadInputKind.Text ? c.Input.Text : "<>";
            }
            else if (kind == "Rotate")
            {
                yield return CadPrompt.ForAngle(CadTexts.Get("cmd.dimension-edit.specify-angle-for-dimension-text"));

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                textAngle = TextAngle(c, c.Input.Number);

                if (!textAngle.HasValue)
                {
                    c.Write(CadTexts.Get("cmd.dimension-edit.assigning-default-text-angle"));
                }
            }

            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (kind == "Oblique")
            {
                yield return CadPrompt.ForAngle(
                    CadTexts.Get("cmd.dimension-edit.enter-obliquing-angle-press-enter-for")
                );

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                typedAngle = c.Input.Number;
                angle = Turned(c.Session.Ucs.AngleToWorld(typedAngle));
            }

            string property =
                kind == "Home" ? "Text position" // not translated: the name of an edit, read by programs
                : kind == "New" ? "Text override" // not translated: the name of an edit, read by programs
                : kind == "Rotate" ? "Text rotation" // not translated: the name of an edit, read by programs
                : "Oblique";
            string value =
                kind == "New" ? text
                : kind == "Home" ? "Home"
                : Values(kind == "Rotate" ? (textAngle ?? 0.0) : angle);
            List<DxfDimension> dimensions = Changeable(c, c.Selected, property, d =>
                kind != "Oblique" || d is DxfRotatedDimension || d is DxfAlignedDimension
            );

            ChangeDimensions(c, dimensions, property, value, d =>
            {
                switch (kind)
                {
                    case "Home":
                        d.UsingDefaultTextPosition = true;
                        d.TextRotation = 0.0;

                        // A radius or a diameter is back at its default place with a leader of nought, its words next to the rim.
                        if (d is DxfRadialDimension radial)
                        {
                            radial.LeaderLength = 0.0;
                        }
                        else if (d is DxfDiametricDimension diametric)
                        {
                            diametric.LeaderLength = 0.0;
                        }

                        break;
                    case "New":
                        if (CadFields.Has(d) || (!string.IsNullOrEmpty(text) && text.Contains("%<\\")))
                        {
                            CadFields.Set(
                                d,
                                text == "<>" ? string.Empty : text,
                                FieldContext(c.Session, CadFieldContexts.Demand)
                            );
                        }
                        else
                        {
                            d.DimensionText = text;
                        }

                        break;
                    case "Rotate":
                        d.TextRotation = StoredTextRotation(d, textAngle);
                        break;
                    default:
                        // AutoCAD 2021 rotates the UCS X-axis by the typed angle around the dimension's normal:
                        // +Z gives world angle ucs + typed, while -Z rotates clockwise in world XY to ucs - typed
                        // (storing LineAngle + typed - ucs, and clearing perpendicular or parallel to 0).
                        double world = d.Normal.Z < 0.0 ? Turned(c.Session.Ucs.AngleToWorld(-typedAngle)) : angle;
                        double oblique = Turned(d.Normal.Z < 0.0 ? LineAngleOf(d) - world : world - LineAngleOf(d));

                        if (Math.Abs(Math.Cos(oblique)) <= 1E-9 || Math.Abs(Math.Sin(oblique)) <= 1E-9)
                        {
                            oblique = 0.0;
                        }

                        if (d is DxfRotatedDimension rotated)
                        {
                            rotated.Oblique = oblique;
                        }
                        else
                        {
                            ((DxfAlignedDimension)d).Oblique = oblique;
                        }

                        break;
                }
            });
        }

        /// <summary>
        /// DIMTEDIT: moves the words of a dimension to a point, the dimension line going with them where the dimension's DIMTMOVE
        /// is 0, a leader drawn to them where it is 1; Left and Right put them along the line next to the extension line on that
        /// side, Center and Home back in the middle; Angle turns them.
        /// </summary>
        private static IEnumerable<CadPrompt> DimTextEdit(CadCommandContext c)
        {
            DxfDimension picked;

            while (true)
            {
                yield return CadPrompt
                    .ForEntity(CadTexts.Get("cmd.dimension-edit.select-dimension"))
                    .MissingWith(CadTexts.Get("cmd.dimension-edit.no-object-selected"))
                    .Expecting("Last");

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                picked = c.Document.FindEntity(c.Input.Handles[0]) as DxfDimension;

                if (picked != null)
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.dimension-edit.selected-object-is-not-a-dimension"));
            }

            if (Changeable(c, new[] { picked.Handle }, "Text position", d => true).Count == 0) // not translated: the name of an edit, read by programs
            {
                yield break;
            }

            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.dimension-edit.specify-new-location-for-dimension-text"),
                null,
                new[] { "Left", "Right", "Center", "Home", "Angle" }
            );
            var only = new List<DxfDimension> { picked };

            if (c.Input.IsPoint)
            {
                GeoPoint2 at = c.Input.Point;
                ChangeDimensions(c, only, "Text position", Values(at.X, at.Y), d => // not translated: the name of an edit, read by programs
                    MoveWords(d, OffExtensionLines(d, at))
                );
            }
            else if (c.Input.Is("Home"))
            {
                ChangeDimensions(c, only, "Text position", c.Input.Text, d => // not translated: the name of an edit, read by programs
                {
                    d.UsingDefaultTextPosition = true;
                    d.TextRotation = 0.0;

                    if (d is DxfRadialDimension radial)
                    {
                        radial.LeaderLength = 0.0;
                    }
                    else if (d is DxfDiametricDimension diametric)
                    {
                        diametric.LeaderLength = 0.0;
                    }
                });
            }
            else if (c.Input.Is("Left") || c.Input.Is("Right") || c.Input.Is("Center"))
            {
                if (picked is DxfOrdinateDimension)
                {
                    c.Write(CadTexts.Get("cmd.dimension-edit.cannot-justify-text"));
                    yield break;
                }

                string side = c.Input.Text;
                ChangeDimensions(c, only, "Text position", side, d => JustifyWords(d, side)); // not translated: the name of an edit, read by programs
            }
            else if (c.Input.Is("Angle"))
            {
                var askedAngle = new Ref<double?>();

                foreach (
                    CadPrompt prompt in AskDimAngle(
                        c,
                        CadTexts.Get("cmd.dimension-edit.specify-angle-for-dimension-text"),
                        null,
                        askedAngle
                    )
                )
                {
                    yield return prompt;
                }

                if (!askedAngle.Value.HasValue)
                {
                    yield break;
                }

                double? angle = TextAngle(c, askedAngle.Value.Value);

                if (!angle.HasValue)
                {
                    c.Write(CadTexts.Get("cmd.dimension-edit.assigning-default-text-angle"));
                }

                double near = c.Session.Tolerance.EqualPoint;
                double level = c.Session.Tolerance.EqualVector;
                ChangeDimensions(c, only, "Text rotation", Values(angle ?? 0.0), d => // not translated: the name of an edit, read by programs
                {
                    d.TextRotation = StoredTextRotation(d, angle);

                    if (angle.HasValue)
                    {
                        PushTurnedWords(d, near, level);
                    }
                });
            }
        }

        /// <summary>
        /// Puts the words of a dimension at a point for what sets a dimension's text position from outside a command (ActiveX's
        /// <c>TextPosition</c>), as AutoCAD 2021 does: at the annotation scale of its space, moved as DIMTEDIT moves them; a
        /// radius's or a diameter's words keep the point given.
        /// </summary>
        internal static void PutWords(CadDocument document, DxfDimension dimension, GeoPoint3 at)
        {
            OwnPicture(document.Database, dimension, shares: new CadPictureShares(document.Database));
            AtShownScale(document, dimension, () =>
            {
                if (dimension is DxfRadialDimension || dimension is DxfDiametricDimension)
                {
                    dimension.TextPosition = at;
                    dimension.UsingDefaultTextPosition = false;
                }
                else
                {
                    MoveWords(dimension, OffExtensionLines(dimension, new GeoPoint2(at.X, at.Y)));
                }
            });
            Redraw(dimension);
        }

        /// <summary>
        /// DIMSPACE: the linear dimensions selected that are parallel to a base one, or the angular ones about its vertex, put at
        /// even spacing from it, each side of it in the order they stand: a value apart (0 lines them up with it), or Auto,
        /// twice the height of the base's text.
        /// </summary>
        private static IEnumerable<CadPrompt> DimSpace(CadCommandContext c)
        {
            DxfDimension baseDimension;

            while (true)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.dimension-edit.select-base-dimension"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                baseDimension = c.Document.FindEntity(c.Input.Handles[0]) as DxfDimension;

                if (baseDimension == null)
                {
                    c.Write(CadTexts.Get("cmd.dimension-edit.selected-object-is-not-a-dimension"));
                    continue;
                }

                break;
            }

            yield return CadPrompt.ForSelection(CadTexts.Get("cmd.dimension-edit.select-dimensions-to-space"));

            if (c.Input.Kind != CadInputKind.Selection)
            {
                yield break;
            }

            IReadOnlyList<string> handles = c.Unlocked(c.Input.Handles);

            // AutoCAD 2021 ends with no message when every target was on a locked layer.
            if (handles.Count == 0)
            {
                yield break;
            }

            bool unsupported = !IsChained(baseDimension);
            DxfDimension effectiveBase = unsupported ? null : baseDimension;
            var supportedHandles = new List<string>();

            foreach (string handle in handles)
            {
                if (!(c.Document.FindEntity(handle) is DxfDimension candidate))
                {
                    continue;
                }

                if (!IsChained(candidate))
                {
                    unsupported = true;
                    continue;
                }

                if (effectiveBase == null)
                {
                    effectiveBase = candidate;
                }
                else if (!string.Equals(handle, effectiveBase.Handle, StringComparison.OrdinalIgnoreCase))
                {
                    supportedHandles.Add(handle);
                }
            }

            if (effectiveBase == null || supportedHandles.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.dimension-edit.invalid-input"));
                yield break;
            }

            double spacing;

            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.dimension-edit.enter-value"),
                    null,
                    new[] { "Auto" },
                    "Auto"
                );

                if (c.Input.Is("Auto"))
                {
                    DxfDimStyleTableRecord data = ShownStyle(effectiveBase);
                    spacing = 2.0 * data.Dimtxt * (data.Dimscale > 0.0 ? data.Dimscale : 1.0);
                    break;
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    if (c.Input.Number < 0.0)
                    {
                        c.Write(CadTexts.Get("cmd.dimension-edit.invalid-spacing-value-spacing-value-cannot"));
                        continue;
                    }

                    spacing = c.Input.Number;
                    break;
                }

                yield break;
            }

            if (unsupported)
            {
                c.Write(CadTexts.Get("cmd.dimension-edit.ignoring-unsupported-dimension-type"));
            }

            var moves = new SortedDictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            int apart = Spaced(c, effectiveBase, supportedHandles, spacing, moves);

            if (apart > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.dimension-edit.dimensions-are-not-parallel-to-the",
                        apart,
                        apart.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            List<DxfDimension> dimensions = Changeable(c, moves.Keys.ToList(), "Dimension line position", d => true); // not translated: the name of an edit, read by programs
            ChangeDimensions(c, dimensions, "Dimension line position", Values(spacing), d => // not translated: the name of an edit, read by programs
                ShiftLine(d, effectiveBase.Handle, moves[d.Handle], c.Document)
            );
        }

        /// <summary>
        /// DIMBREAK: breaks the extension lines and the dimension line of a dimension where other objects cross them, a gap of
        /// the break size wide (DIMBREAK, from the style's extended data, else 0.125, or 3.75 in a metric drawing, as
        /// AutoCAD); Auto at every line, polyline, circle and arc of the space, or at the objects picked one by one; Manual
        /// between two points; Remove takes the breaks out. Multiple breaks or restores several at once.
        /// </summary>
        /// <remarks>
        /// The break is drawn into the dimension's picture and kept as AutoCAD 2021 keeps it, a BREAKDATA under ACAD_BREAKDATA in
        /// the dimension's extension dictionary, each object breaking it named there and naming the BREAKDATA among its
        /// reactors, so that a dimension drawn anew (by DIMEDIT, a change of its style, or AutoCAD) is broken again; Remove
        /// takes the BREAKDATA out, and the extension dictionary where nothing else is in it.
        /// </remarks>
        private static IEnumerable<CadPrompt> DimBreak(CadCommandContext c)
        {
            DxfDimension dimension;

            while (true)
            {
                yield return CadPrompt.ForEntity(
                    CadTexts.Get("cmd.dimension-edit.select-dimension-to-add-remove-break"),
                    new[] { "Multiple" }
                );

                if (c.Input.Is("Multiple"))
                {
                    foreach (CadPrompt prompt in DimBreakMany(c))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                if (picked is DxfDimension dim)
                {
                    dimension = dim;
                    break;
                }

                // AutoCAD 2021 takes a multileader at this prompt too.
                if (picked is DxfMLeader multileader)
                {
                    foreach (CadPrompt prompt in DimBreakMLeader(c, multileader))
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                c.Write(CadTexts.Get("cmd.dimension-edit.selected-object-is-not-a-dimension-2"));
            }

            if (Changeable(c, new[] { dimension.Handle }, "Dimension break", d => true).Count == 0) // not translated: the name of an edit, read by programs
            {
                yield break;
            }

            yield return CadPrompt.ForEntity(
                CadTexts.Get("cmd.dimension-edit.select-object-to-break-dimension"),
                new[] { "Auto", "Manual", "Remove" },
                "Auto"
            );
            var only = new List<DxfDimension> { dimension };
            CadEditResult done = null;

            if (c.Input.Is("Auto"))
            {
                done = ChangeDimensions(
                    c,
                    only,
                    "Dimension break", // not translated: the name of an edit, read by programs
                    "Auto",
                    d =>
                    {
                        BreakAtWithin(c, d, null);
                    },
                    false,
                    RedrawAnnotativeBreaks
                );
            }
            else if (c.Input.Is("Remove"))
            {
                done = ChangeDimensions(c, only, "Dimension break", "Remove", ForgetBreaks); // not translated: the name of an edit, read by programs
            }
            else if (c.Input.Is("Manual"))
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.dimension-edit.specify-first-break-point"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 first = c.Input.Point;
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.dimension-edit.specify-second-break-point"), first);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 second = c.Input.Point;
                done = ChangeDimensions(
                    c,
                    only,
                    "Dimension break", // not translated: the name of an edit, read by programs
                    Values(first.X, first.Y, second.X, second.Y),
                    d =>
                    {
                        int line = ManualBreak(d, d.DimBlock, first, second, null);
                        KeepManualBreak(d, first, second, line);
                    },
                    false,
                    RedrawAnnotativeBreaks
                );
            }
            else if (c.Input.Kind == CadInputKind.Selection)
            {
                var picked = new List<string> { c.Input.Handles[0] };

                while (true)
                {
                    yield return CadPrompt.ForEntity(
                        CadTexts.Get("cmd.dimension-edit.select-object-to-break-dimension")
                    );

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        break;
                    }

                    picked.Add(c.Input.Handles[0]);
                }

                done = ChangeDimensions(
                    c,
                    only,
                    "Dimension break", // not translated: the name of an edit, read by programs
                    string.Join(",", picked),
                    d =>
                    {
                        BreakAtWithin(c, d, picked);
                    },
                    false,
                    RedrawAnnotativeBreaks
                );
            }

            if (done != null && done.Succeeded)
            {
                c.Write(Modified(1));
            }
        }

        /// <summary>
        /// Breaks a dimension at the objects given (every cutter of the space where none), the words among them measured in the
        /// drawing's fonts. <paramref name="all"/> holds the cutters of the space and their boxes where several dimensions are
        /// broken at the objects of the space in one command, so that each box is worked out once for all of them.
        /// </summary>
        private static void BreakAtWithin(
            CadCommandContext c,
            DxfDimension dimension,
            IReadOnlyList<string> picked,
            SpaceCutters all = null
        )
        {
            using (Measuring(c.Document))
            {
                List<DxfEntity> cutters;
                GeoAabb3[] boxes;

                if (picked == null && all != null)
                {
                    all.Take(c, dimension, out cutters, out boxes);
                }
                else
                {
                    cutters = Cutters(c.Document, c.Space, dimension, picked);
                    boxes = cutters.Select(BoxOfObject).ToArray();
                }

                List<DxfEntity> crossed = BreakAt(dimension, cutters, null, null, null, boxes);
                KeepObjectBreaks(
                    dimension,
                    picked == null ? NamedByAuto(PictureBox(dimension), cutters, crossed, boxes) : crossed
                );

                // The picture of the dimension is changed by the break: its box, as a cutter of the next one, is taken anew.
                all?.Refresh(dimension);
            }
        }

        private static string Modified(int count) => CadTexts.Plural("cmd.dimension-edit.objects-modified", count);

        /// <summary>
        /// An angle typed or picked for the words, in the UCS, as the turn of the text in the world in <c>[0, 2*pi)</c>;
        /// null when 0 (or any full turn such as 360) was typed (the style's own default), even where a non-zero typed angle
        /// wraps to world 0.
        /// </summary>
        private static double? TextAngle(CadCommandContext c, double ucsAngle) =>
            WholeTurnRadians(ucsAngle) == 0.0 ? (double?)null : WholeTurnRadians(c.Session.Ucs.AngleToWorld(ucsAngle));

        /// <summary>
        /// The dimensions of a list that are of a kind an edit takes and whose owner lets them be changed, in the order given; a
        /// refusal written as the owner gives it, the dimension called a dimension.
        /// </summary>
        private static List<DxfDimension> Changeable(
            CadCommandContext c,
            IEnumerable<string> handles,
            string property,
            Func<DxfDimension, bool> takes
        )
        {
            var dimensions = new List<DxfDimension>();
            int locked = 0;

            foreach (string handle in handles)
            {
                if (!(c.Document.FindEntity(handle) is DxfDimension dimension) || !takes(dimension))
                {
                    continue;
                }

                if (CadLayerEditor.IsLocked(c.Database, dimension.Layer))
                {
                    locked++;
                    continue;
                }

                var record = new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, property);

                if (!c.Document.EditGate.Allows(c.Document, dimension, record, out string reason))
                {
                    c.Write(
                        reason == null
                            ? CadTexts.Line("cmd.dimension-edit.the-dimension-may-not-be-changed", handle)
                            : reason.Replace("This " + CadOwnerEditGate.Describe(dimension) + " ", "This dimension ") // not translated: the owner gate speaks English; see C96
                    );
                    continue;
                }

                dimensions.Add(dimension);
            }

            if (locked > 0)
            {
                c.Write(CadCommandContext.LockedLine(locked));
            }

            return dimensions;
        }

        /// <summary>
        /// Changes dimensions as one edit, each one's property planned with its value for an owner that takes its own edits, then
        /// each drawn anew, or, for a break, its picture cut as it stands; null where there are none to change.
        /// </summary>
        private static CadEditResult ChangeDimensions(
            CadCommandContext c,
            List<DxfDimension> dimensions,
            string property,
            string value,
            Action<DxfDimension> change,
            bool redraw = true,
            Action<DxfDimension> after = null
        )
        {
            if (dimensions.Count == 0)
            {
                return null;
            }

            var planned = new List<CadEditRecord>();

            foreach (DxfDimension dimension in dimensions)
            {
                planned.Add(
                    new CadEditRecord(CadEditRecordKind.PropertyChanged, dimension.Handle, property, null, value)
                );
            }

            return c.Apply(planned, s =>
            {
                var shares = new CadPictureShares(s.Database);

                foreach (CadEditRecord record in planned)
                {
                    if (s.IsHandled(record.Handle))
                    {
                        continue;
                    }

                    var dimension = (DxfDimension)s.Document.FindEntity(record.Handle);
                    OwnPicture(s.Database, dimension, shares: shares);
                    AtShownScale(s.Document, dimension, () => change(dimension));
                    // What draws every scale anew waits until the record is its own again.
                    after?.Invoke(dimension);

                    if (redraw)
                    {
                        Redraw(dimension);
                    }
                }
            });
        }

        /// <summary>
        /// Gives a copy of a dimension a picture block of its own, a copy of the picture <paramref name="picture"/> its original
        /// is drawn by (and of the picture of each annotation scale), so that moving the copy moves what it draws and leaves the
        /// original's picture where it is.
        /// </summary>
        internal static void CopyPicture(DxfDatabase database, DxfDimension copy, DxfBlockTableRecord picture)
        {
            var own = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(own);
            CloneParts(picture, own);
            copy.DimBlock = own;
            CopyContextPictures(database, copy, own);
        }

        /// <summary>Appends a clone of each entity of a picture that is not erased to another block.</summary>
        private static void CloneParts(DxfBlockTableRecord from, DxfBlockTableRecord to)
        {
            foreach (DxfEntity part in from)
            {
                if (!part.IsErased)
                {
                    to.AppendEntity(part.Clone());
                }
            }
        }

        /// <summary>
        /// Gives a dimension a picture block of its own where another dimension draws with the same one, as a copy does. A change
        /// that does this for many dimensions in turn passes <paramref name="shares"/>, made once for the change and kept by this
        /// method, so that the drawing is not walked for each dimension; <paramref name="sharedPictures"/>, the pictures shared when
        /// it was made, is for a change that draws every one of them anew.
        /// </summary>
        internal static void OwnPicture(
            DxfDatabase database,
            DxfDimension dimension,
            HashSet<string> sharedPictures = null,
            CadPictureShares shares = null
        )
        {
            DxfBlockTableRecord picture = dimension.DimBlock;

            if (
                picture != null
                && picture.IsAnonymous
                && IsSharedPicture(database, dimension, picture, sharedPictures, shares)
            )
            {
                CopyPicture(database, dimension, picture);
                shares?.Moved(dimension);
            }
        }

        /// <summary>
        /// Gives a dimension a picture block of its own, empty, where another dimension draws with the same one, for a change that
        /// draws the picture anew at once: <see cref="OwnPicture"/> copies the entities of the old one only to have them erased
        /// again. The caller has laid the new picture out already, so that what it reads of the old one (the words of a radius or
        /// a diameter with a leader) is read.
        /// </summary>
        private static void OwnEmptyPicture(
            DxfDatabase database,
            DxfDimension dimension,
            HashSet<string> sharedPictures
        )
        {
            DxfBlockTableRecord picture = dimension.DimBlock;

            if (picture != null && picture.IsAnonymous && IsSharedPicture(database, dimension, picture, sharedPictures))
            {
                GiveNewPicture(database, dimension);
            }
        }

        private static bool IsSharedPicture(
            DxfDatabase database,
            DxfDimension dimension,
            DxfBlockTableRecord picture,
            HashSet<string> sharedPictures,
            CadPictureShares shares = null
        ) =>
            sharedPictures != null
                ? sharedPictures.Contains(picture.Name)
                : CadPropertyEditor.SharesPicture(database, dimension, picture, shares);

        private static void GiveNewPicture(DxfDatabase database, DxfDimension dimension)
        {
            var own = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(own);
            dimension.DimBlock = own;
        }

        /// <summary>
        /// Appends a copy of an entity moved by a transformation to the space of the entity, and gives it back, its owner's tag
        /// taken off. A dimension drawn by an anonymous block of its own is copied as AutoCAD 2021's COPY copies one: its
        /// picture copied into a block of the copy's own, which moves with it, so that the copy is drawn where it stands and a
        /// move of the one leaves the other's picture where it is. A copy of a dynamic block's INSERT keeps the values its
        /// parameters are set to, as AutoCAD 2021's COPY and MIRROR keep them: a door flipped is copied flipped. The data an
        /// application keeps in the entity's extension dictionary (its XRECORDs) is copied with it
        /// (<see cref="DxfDBObject"/> <c>KeepExtensionOf</c>).
        /// </summary>
        internal static DxfEntity AppendCopy(CadEditScope s, string handle, GeoTransform3 transform)
        {
            DxfEntity entity = s.Document.FindEntity(handle);

            // Null where a tool's overrule, asked for an object copied before, erased this one.
            if (entity == null)
            {
                return null;
            }

            CadSpace space = s.Document.FindSpace(handle);
            return AppendCopy(s, entity, space, space.Block, transform);
        }

        /// <summary>
        /// Appends a transformed copy of <paramref name="entity"/> to <paramref name="space"/> (when non-null) or to the
        /// block definition <paramref name="block"/>, applying <paramref name="kept"/>'s pattern-mirroring scope and
        /// finish hook and collecting turned dimensions for redraw when <paramref name="kept"/> is null.
        /// </summary>
        internal static DxfEntity AppendCopy(
            CadEditScope s,
            DxfEntity entity,
            CadSpace space,
            DxfBlockTableRecord block,
            GeoTransform3 transform,
            ReadableMirror kept,
            List<DxfDimension> redrawDimensions
        )
        {
            DxfEntity copied;

            // A dimension MIRROR draws anew is given a block with nothing in it, which its redraw fills.
            bool redraws = WillRedrawCopy(kept, entity);
            GeoVector3 turned = GeoVector3.ZAxis;

            using (kept != null && kept.MirrorsPattern ? new DxfHatch.PatternMirroring() : null)
            {
                copied = AppendCopy(s, entity, space, block, transform, redraws);

                if (copied == null)
                {
                    return null;
                }

                if (redraws)
                {
                    turned = ((DxfDimension)copied).Normal;
                }
            }

            kept?.Finish(copied);

            if (redraws && !kept.Redrawn)
            {
                CopyPictureAfter((DxfDimension)entity, (DxfDimension)copied, turned, transform);
            }

            if (kept == null)
            {
                CollectTurnedDimension(copied, transform, Tolerance.Default, redrawDimensions);
            }

            return copied;
        }

        /// <summary>
        /// Appends a transformed copy of <paramref name="entity"/> to <paramref name="space"/> (when non-null) or to the
        /// block definition <paramref name="block"/>, keeping anonymous dimension pictures, XCLIP spatial filters
        /// (<c>KeepClipOf</c>), associative arrays (in a space), extension-dictionary data (<c>KeepExtensionOf</c>) and
        /// dimension breaks. The values a dynamic block's INSERT sets come with the library's copy.
        /// </summary>
        internal static DxfEntity AppendCopy(
            CadEditScope s,
            DxfEntity entity,
            CadSpace space,
            DxfBlockTableRecord block,
            GeoTransform3 transform
        ) => AppendCopy(s, entity, space, block, transform, false);

        /// <summary>
        /// Whether the copy MIRROR makes of an entity is a dimension whose picture <paramref name="kept"/> draws anew once it is
        /// finished, so that there is no use in copying the picture of the original into it: a dimension drawn by a block of its
        /// own and not annotative (its other scales' pictures are copied).
        /// </summary>
        private static bool WillRedrawCopy(ReadableMirror kept, DxfEntity entity) =>
            kept != null
            && kept.RedrawsDimension
            && entity is DxfDimension dimension
            && dimension.Annotative != DxfAnnotativeStates.True
            && dimension.DimBlock != null
            && dimension.DimBlock.IsAnonymous;

        /// <summary>
        /// A copy of an entity moved by a transformation, as the library gives one, but a table's margins are scaled with it, as
        /// AutoCAD 2021's SCALE with Copy and EXPLODE of a scaled block scale them: a copy the library moves keeps them.
        /// </summary>
        internal static DxfEntity TransformedCopy(DxfEntity entity, GeoTransform3 transform)
        {
            if (!(entity is DxfTable))
            {
                return entity.GetTransformedCopy(transform);
            }

            DxfEntity copy = (DxfEntity)entity.Clone();
            copy.TransformBy(transform);
            return copy;
        }

        private static DxfEntity AppendCopy(
            CadEditScope s,
            DxfEntity entity,
            CadSpace space,
            DxfBlockTableRecord block,
            GeoTransform3 transform,
            bool redraws
        )
        {
            if (CadObjectOverrules.Current is not { } overrules || !overrules.Copies(entity))
            {
                return AppendedCopy(s, entity, space, block, transform, redraws);
            }

            // A tool's TransformOverrule: the object is cloned as it is and the clone moved, as AutoCAD 2021 does it. Any
            // other is cloned moved, as with no overrule.
            bool moves = overrules.Moves(s.Document, entity);
            GeoTransform3 within = moves ? GeoTransform3.Identity : transform;
            DxfDatabase read = s.Document.Database;
            DxfEntity clone = overrules.Copy(
                s,
                entity,
                space?.Block ?? block,
                () =>
                {
                    // What the tool wrote and aborted before the base reads the drawing anew: all is taken again from it.
                    DxfEntity source = CadObjectOverrules.Live(s.Document, read, entity);
                    CadSpace into = space == null ? null : s.Document.AllSpaces.Find(one => one.Name == space.Name);
                    DxfBlockTableRecord home = into?.Block
                        ?? (block == null ? null : s.Database.BlockTable[block.Name]);
                    return AppendedCopy(s, source, into, home, within, redraws);
                },
                out bool refused
            );

            if (clone == null)
            {
                return null;
            }

            // What the tool wrote and aborted reads the drawing anew: the copy is taken again from it.
            DxfDatabase made = s.Document.Database;
            DxfEntity Live() => CadObjectOverrules.Live(s.Document, made, clone);

            if (!transform.IsIdentity(Tolerance.Default))
            {
                if (moves && !refused)
                {
                    overrules.Transform(s, Live(), transform, by => MoveCopy(s, entity, Live(), by));
                }
                else if (!moves && refused)
                {
                    // As AutoCAD 2021, the copy of a refused clone stays where its source is.
                    Live().TransformBy(transform.Inverse());
                }
            }

            return Live();
        }

        // What the app does of a copy's move where a tool's TransformOverrule asks for it.
        private static void MoveCopy(CadEditScope s, DxfEntity source, DxfEntity copy, GeoTransform3 by)
        {
            if (copy is DxfOle2Frame ole)
            {
                CadOleFrames.Transform(ole, by);
            }
            else
            {
                copy.TransformBy(by);
            }

            if (source is DxfTable table && copy is DxfTable scaled)
            {
                CadTableEditor.ScaleStyledWords(table, scaled, by);
            }

            CarryManualBreaks(s.Document, copy, by);
        }

        private static DxfEntity AppendedCopy(
            CadEditScope s,
            DxfEntity entity,
            CadSpace space,
            DxfBlockTableRecord block,
            GeoTransform3 transform,
            bool redraws
        )
        {
            DxfBlockTableRecord picture = (entity as DxfDimension)?.DimBlock;

            if (picture == null || !picture.IsAnonymous)
            {
                DxfEntity copied = entity is DxfOle2Frame ole
                    ? CadOleFrames.TransformedCopy(ole, transform)
                    : TransformedCopy(entity, transform);
                CadOwnerTag.Remove(copied);

                if (entity is DxfTable table && copied is DxfTable scaled)
                {
                    CadTableEditor.ScaleStyledWords(table, scaled, transform);
                }

                DxfEntity added = AppendToOwner(s, space, block, copied);

                if (entity is DxfBlockReference insert && added is DxfBlockReference made)
                {
                    // A clipped block's copy is clipped the same, as AutoCAD's COPY and MIRROR keep a clip.
                    made.KeepClipOf(insert);
                    CadSpatialClips.KeepInverted(insert, made);

                    // An associative array's copy is an array of its own, with blocks of its own.
                    if (space != null)
                    {
                        CadArrays.Reassociate(s, space, insert, made);
                    }
                }

                // What an application keeps in the extension dictionary is copied with the entity, as AutoCAD's COPY and MIRROR copy it.
                added.KeepExtensionOf(entity);
                CadFields.Copy(entity, added);
                // Never at the original's note: the command ties it to the copy of the note where that is copied too.
                (added as DxfLeader)?.PointToNone();
                CopyBreaks(s.Document, entity, added, transform);
                return added;
            }

            var copy = (DxfDimension)entity.Clone();
            CadOwnerTag.Remove(copy);
            AppendToOwner(s, space, block, copy);
            copy.KeepExtensionOf(entity);

            if (redraws)
            {
                GiveNewPicture(s.Database, copy);
            }
            else
            {
                CopyPicture(s.Database, copy, picture);
            }

            copy.TransformBy(transform);
            CopyBreaks(s.Document, entity, copy, transform);
            return copy;
        }

        /// <summary>
        /// Puts into the empty picture of a dimension's copy what its original draws, moved as the copy was, for a dimension whose
        /// redraw drew nothing (one the commands do not draw): the entities of the original's picture, each moved from the
        /// system of the original's normal into that of the copy's <paramref name="turned"/> normal by the transformation, as the
        /// dimension's own move takes a picture along, and left where they are for a dimension whose picture is placed by group 12.
        /// </summary>
        private static void CopyPictureAfter(
            DxfDimension original,
            DxfDimension copy,
            GeoVector3 turned,
            GeoTransform3 transform
        )
        {
            DxfBlockTableRecord own = copy.DimBlock;

            // The copy's breaks drew it anew already.
            if (own.Any(e => !e.IsErased))
            {
                return;
            }

            CloneParts(original.DimBlock, own);

            if (DxfOcsTransform.IsIdentity(transform) || !LibraryMovesPicture(copy))
            {
                return;
            }

            GeoTransform3 move =
                DxfDimension.Frame(turned, true) * transform * DxfDimension.Frame(original.Normal, false);

            foreach (DxfEntity part in own)
            {
                try
                {
                    part.TransformBy(move);
                }
                catch (Exception e) when (e is NotSupportedException || e is ArgumentException)
                {
                    GeometryHelperLog.Debug(
                        "MIRROR: an entity of the picture " + own.Name + " could not be moved with its dimension."
                    );
                }
            }
        }

        private static DxfEntity AppendToOwner(
            CadEditScope s,
            CadSpace space,
            DxfBlockTableRecord block,
            DxfEntity entity
        )
        {
            if (space != null)
            {
                return s.Append(space, entity);
            }

            block.AppendEntity(entity);
            return entity;
        }

        /// <summary>
        /// Moves the words of a dimension to a point, as AutoCAD 2021's DIMTEDIT moves them: a linear one's dimension line moved
        /// to run through the point where its DIMTMOVE is 0, the words above it there (on it, the line broken, for DIMTAD 0),
        /// and for 1 and 2 its words by the point, the line staying (see <see cref="PlaceMoved"/>); an angular one's arc through the point where it is 0, the words standing on
        /// the arc there, above it as they read (and under every DIMTMOVE its arc point two thirds round from its first ray where the point
        /// is nearer that ray than the second, else a third, see <see cref="ArcPointByWords"/>); a radius's or a diameter's words slid along its line, which stays, to where the
        /// point falls on it for DIMTMOVE 0 and 1 under DIMATFIT 3, and put at the point itself for 2; its line turned toward the
        /// point under DIMATFIT 0 to 2 at DIMTMOVE 0 (see <see cref="SettleRadial"/>); an ordinate's leader run to the words, with
        /// a jog, for DIMTMOVE 0 and 1. A radius of 20 at 30 degrees whose words are moved to 50 out at 60 degrees has them 43.3
        /// out along its line under DIMATFIT 3, and its line at 60 degrees under DIMATFIT 0.
        /// </summary>
        internal static void MoveWords(DxfDimension dimension, GeoPoint2 at)
        {
            bool withLine = dimension.Dimtmove == 0;

            switch (dimension)
            {
                case DxfPoint3AngularDimension three when withLine:
                    three.ArcPoint = ArcPointByWords(dimension, three.ArcPoint, at, true);
                    break;
                case DxfLineAngularDimension2 two when withLine:
                    two.ArcPoint = ArcPointByWords(dimension, two.ArcPoint, at, true);
                    break;
                case DxfArcDimension length when withLine:
                    length.ArcPoint = ArcLengthPointByWords(length, at);
                    break;
                case DxfRadialDimensionLarge jogged when withLine:
                    DragWords(dimension, TurnJoggedToWords(jogged, at));
                    return;
                case DxfRadialDimension _ when withLine && dimension.Dimatfit != 3:
                case DxfDiametricDimension _ when withLine && dimension.Dimatfit != 3:
                    DragWords(dimension, at);
                    SettleRadial(dimension, at);
                    return;
                case DxfOrdinateDimension ordinate:
                    // Under DIMTMOVE 2 the words stand free, the leader staying where it ends.
                    if (dimension.Dimtmove != 2)
                    {
                        ordinate.LeaderEndPoint = P3(LeaderEndUnder(ordinate, at));
                    }

                    break;
                case DxfRadialDimension radial:
                    at =
                        dimension.Dimtmove == 2
                            ? at
                            : LevelLeaderPoint(dimension, P2(radial.Center), P2(radial.ChordPoint), at)
                                ?? PastRim(
                                    dimension,
                                    P2(radial.Center),
                                    P2(radial.ChordPoint),
                                    OnLine(P2(radial.Center), P2(radial.ChordPoint), at)
                                );
                    break;
                case DxfDiametricDimension diametric:
                    var middle = new GeoPoint2(
                        (diametric.ChordPoint.X + diametric.FarChordPoint.X) / 2.0,
                        (diametric.ChordPoint.Y + diametric.FarChordPoint.Y) / 2.0
                    );
                    at =
                        dimension.Dimtmove == 2
                            ? at
                            : LevelLeaderPoint(dimension, middle, P2(diametric.ChordPoint), at)
                                ?? PastRim(
                                    dimension,
                                    middle,
                                    P2(diametric.ChordPoint),
                                    OnLine(P2(diametric.FarChordPoint), P2(diametric.ChordPoint), at)
                                );
                    break;
                case DxfArcDimension length:
                    length.ArcPoint = ArcLengthPointByWords(length, at, false);
                    DragWords(dimension, at);
                    return;
                case DxfPoint3AngularDimension three:
                    three.ArcPoint = ArcPointByWords(dimension, three.ArcPoint, at, false);
                    DragWords(dimension, at);
                    return;
                case DxfLineAngularDimension2 two:
                    two.ArcPoint = ArcPointByWords(dimension, two.ArcPoint, at, false);
                    DragWords(dimension, at);
                    return;
                default:
                    DragWords(dimension, at);
                    return;
            }

            dimension.TextPosition = P3(at);
            SettleRadial(dimension, at);
        }

        /// <summary>
        /// Words of a radius or a diameter slid along its line under DIMTMOVE 1 stay out of the arrowhead's way just past the
        /// rim, as AutoCAD 2021 keeps them: nearer than two arrowheads, the gap and half their width beyond it they go out to
        /// there. "R30" put 7 past the rim of 30 stands 8.6 past it.
        /// </summary>
        private static GeoPoint2 PastRim(DxfDimension dimension, GeoPoint2 center, GeoPoint2 chord, GeoPoint2 at)
        {
            DxfDimStyleTableRecord data = ShownStyle(dimension);
            double radius = (chord - center).Length;

            if (
                data.Dimtmove != 1
                || data.Dimtih
                || radius <= 1E-12
                || (at - center).Length <= radius
                || (at - center).X * (chord - center).X + (at - center).Y * (chord - center).Y <= 0.0
            )
            {
                return at;
            }

            double scale = data.Dimscale > 0.0 ? data.Dimscale : 1.0;
            double width = RoundWordsWidth(dimension, dimension is DxfDiametricDimension ? 2.0 * radius : radius);
            double least = radius + (2.0 * data.Dimasz + Math.Abs(data.Dimgap)) * scale + width / 2.0;
            double far = (at - center).Length;
            return far < least ? center + (at - center) / far * least : at;
        }

        /// <summary>
        /// Under DIMTMOVE 1 with the words level (DIMTIH and DIMTOH) AutoCAD 2021's DIMTEDIT runs the leader of a radius or a
        /// diameter to where the level landing through the point given meets the radius's line, no nearer the circle than two
        /// arrowheads: a radius of 33.7 at 17 degrees with the point 10.5 above its centre has it 35.3 along, taken out to 38.7.
        /// Null for any other style and for a line within 15 degrees of level, where the point is taken to the line as it is.
        /// </summary>
        private static GeoPoint2? LevelLeaderPoint(
            DxfDimension dimension,
            GeoPoint2 center,
            GeoPoint2 chord,
            GeoPoint2 at
        )
        {
            DxfDimStyleTableRecord data = ShownStyle(dimension);
            double radius = (chord - center).Length;

            if (data.Dimtmove != 1 || !data.Dimtih || !data.Dimtoh || radius <= 1E-12)
            {
                return null;
            }

            GeoVector2 way = (chord - center) / radius;

            // A line within 15 degrees of level takes the landing another way.
            if (Math.Abs(way.Y) <= Math.Sin(Math.PI / 12.0))
            {
                return null;
            }

            double along = (at.Y - center.Y) / way.Y;
            double clear = 2.0 * ArrowSize(data, data.Dimscale > 0.0 ? data.Dimscale : 1.0);

            if (Math.Abs(along - radius) < clear)
            {
                along = along < radius ? radius - clear : radius + clear;
            }

            return center + way * along;
        }

        /// <summary>
        /// Under DIMTMOVE 0 AutoCAD 2021's DIMTEDIT turns a jogged radius to the point given, its jog and drawn centre left
        /// where they are, and puts the words on it there, but no nearer the arc than DIMASZ, the gap and half their width:
        /// "40.00" 2.5 high with a gap of 0.625 on an arc of 20, put 50 out, stands 12.5 out. Gives the words' point.
        /// </summary>
        private static GeoPoint2 TurnJoggedToWords(DxfRadialDimensionLarge jogged, GeoPoint2 at)
        {
            GeoPoint2 center = P2(jogged.Center);
            double radius = (P2(jogged.ChordPoint) - center).Length;
            double distance = (at - center).Length;

            if (radius <= 1E-12 || distance <= 1E-12)
            {
                return at;
            }

            GeoVector2 unit = (at - center) / distance;
            GeoPoint2 chord = center + unit * radius;
            jogged.ChordPoint = new GeoPoint3(chord.X, chord.Y, jogged.ChordPoint.Z);
            DxfDimStyleTableRecord data = ShownStyle(jogged);
            double scale = data.Dimscale > 0.0 ? data.Dimscale : 1.0;
            double half = RoundWordsWidth(jogged, radius) / 2.0;
            double room = (data.Dimasz + Math.Abs(data.Dimgap)) * scale + half;

            // AutoCAD 2021 keeps level words (DIMTIH) on the chord's side of the arrowhead.
            if (data.Dimtih && Math.Abs(unit.Y) > 1E-9)
            {
                return distance > radius - room ? center + unit * Math.Max(0.0, radius - room) : at;
            }

            // Words along the line stay at the point given, past the rim too, until none of them is left over the line: on a
            // radius of 24.55 words put 29.22 out stay, on one of 27.5 words put 33.89 out come back to 19.3. Words on the line
            // (DIMTAD 0) come back a gap further from the arrowhead than those off it.
            double online = data.Dimtad == 0 ? Math.Abs(data.Dimgap) * scale : 0.0;

            if (distance - half > radius)
            {
                return center + unit * Math.Max(0.0, radius - room - online);
            }

            return PastJog(jogged, data, radius, unit, at);
        }

        /// <summary>
        /// Where words of a jogged radius put wholly short of the jog's end on the radius stand: as far past it as they stand
        /// from the arrowhead, as AutoCAD 2021 puts them after DIMTEDIT and a grip of the words. "R40" on a radius of 40 with
        /// its jog ending 21 out, put 16.5 out, stands 27.1 out under DIMTAD 1. Other points are returned as they are.
        /// </summary>
        private static GeoPoint2 PastJog(
            DxfRadialDimensionLarge jogged,
            DxfDimStyleTableRecord data,
            double radius,
            GeoVector2 unit,
            GeoPoint2 at
        )
        {
            GeoPoint2 center = P2(jogged.Center);
            double scale = data.Dimscale > 0.0 ? data.Dimscale : 1.0;
            double half = RoundWordsWidth(jogged, radius) / 2.0;
            double room = (data.Dimasz + Math.Abs(data.Dimgap)) * scale + half;
            double online = data.Dimtad == 0 ? Math.Abs(data.Dimgap) * scale : 0.0;
            double distance = (at - center).Length;
            CadCommands.JogFrame(
                center,
                radius,
                unit,
                P2(jogged.OverrideCenter),
                P2(jogged.JogPoint),
                data.Dimjogang,
                out _,
                out GeoPoint2 back,
                out _
            );
            double end = (back.X - center.X) * unit.X + (back.Y - center.Y) * unit.Y;
            double landing = end + room + online;
            return end < radius && distance + half + Math.Abs(data.Dimgap) * scale < end && landing < radius
                ? center + unit * landing
                : at;
        }

        /// <summary>
        /// The point DIMTEDIT, and a grip of the words, put the words of a dimension at, for one drawn (see the other
        /// overload).
        /// </summary>
        internal static GeoPoint2 OffExtensionLines(DxfDimension dimension, GeoPoint2 at, bool gripped = false)
        {
            DxfDimStyleTableRecord data = ShownStyle(dimension);
            double scale = data.Dimscale > 0.0 ? data.Dimscale : 1.0;
            return OffExtensionLines(dimension, data, scale, dimension.DimBlock, at, gripped);
        }

        /// <summary>
        /// DIMTEDIT Angle on words put by hand on a level dimension line: AutoCAD 2021 moves them out again where turned
        /// they need more room. "100" 0.18 high at DIMSCALE 100, put past the second line of a line 100 long, stands at
        /// 146.01; turned 30 it moves to 150.34, turned 60 it stays. On a line that is not level AutoCAD leaves them.
        /// </summary>
        private static void PushTurnedWords(DxfDimension dimension, double equal, double level)
        {
            if (dimension.UsingDefaultTextPosition || Math.Abs(Math.Sin(LineAngleOf(dimension))) > level)
            {
                return;
            }

            GeoPoint3 words = ShownWords(dimension);
            var at = new GeoPoint2(words.X, words.Y);
            GeoPoint2 pushed = OffExtensionLines(dimension, at);

            if (Math.Abs(pushed.X - at.X) > equal || Math.Abs(pushed.Y - at.Y) > equal)
            {
                MoveWords(dimension, pushed);
            }
        }

        /// <summary>
        /// Under DIMTMOVE 0 AutoCAD 2021's DIMTEDIT and DIMUPT do not leave the words of a linear or aligned dimension on an
        /// extension line or just past it: a point there is moved along the dimension line to DIMASZ, the gap and half the
        /// words past the line, so "40.00" 2.5 high with a gap of 0.625 put 0 to 7.5 past the second line of a line 40 long
        /// stands at 47.5; a point between the lines stays. The arrowhead counts twice under DIMATFIT 0 and 1, and where the two
        /// arrowheads do not fit between the lines (6 long under arrowheads 2.5 and a gap of 0.625): there a point between the
        /// lines goes to the middle and one past a line to 2 arrowheads, the gap and half the words past it. Words turned
        /// against the line by DIMTEDIT Angle take the room the line has through them; words level by DIMTOH on a line that is
        /// not take half their width and the gap times the cosine of the line's angle (under DIMTAD 0, the arrowhead too).
        /// </summary>
        private static GeoPoint2 OffExtensionLines(
            DxfDimension dimension,
            DxfDimStyleTableRecord data,
            double scale,
            IEnumerable<DxfEntity> picture,
            GeoPoint2 at,
            bool gripped = false
        )
        {
            GeoPoint2 first;
            GeoPoint2 second;

            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                    first = P2(rotated.XLine1Point);
                    second = P2(rotated.XLine2Point);
                    break;
                case DxfAlignedDimension aligned:
                    first = P2(aligned.XLine1Point);
                    second = P2(aligned.XLine2Point);
                    break;
                default:
                    return at;
            }

            double width = 0.0;
            double height = 0.0;

            foreach (DxfMText words in (picture ?? Enumerable.Empty<DxfEntity>()).OfType<DxfMText>())
            {
                if (!words.IsErased)
                {
                    width = Math.Max(width, WordsWidth(data, words.Contents, words.TextHeight, out double tall));
                    height = Math.Max(height, tall);
                }
            }

            if (data.Dimtmove != 0 || !(width > 0.0))
            {
                return at;
            }

            double angle = LineAngleOf(dimension);
            var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            double oblique = ObliqueOf(dimension);
            double one =
                (Foot(first, at, along, oblique) - at).X * along.X + (Foot(first, at, along, oblique) - at).Y * along.Y;
            double two =
                (Foot(second, at, along, oblique) - at).X * along.X
                + (Foot(second, at, along, oblique) - at).Y * along.Y;
            double low = Math.Min(one, two);
            double high = Math.Max(one, two);

            double gap = Math.Abs(data.Dimgap) * scale;
            double head = ArrowSize(data, scale);
            // Arrowheads that do not fit between the extension lines, a line shorter than those that take room and two gaps,
            // stand outside and take their tails too. Ticks and the arrowheads that take no room never count so.
            int rooms =
                (CadArrowheads.TakesNoRoom(ArrowOf(data, DxfDimArrowFlag.FirstArrow)) ? 0 : 1)
                + (CadArrowheads.TakesNoRoom(ArrowOf(data, DxfDimArrowFlag.SecondArrow)) ? 0 : 1);
            bool sizeless = rooms == 0;
            bool outside = !HasTicks(data) && !sizeless && high - low < rooms * head + 2.0 * gap - NearZero;
            double arrow = head * (outside || data.Dimatfit < 2 ? 2.0 : 1.0);
            double half = width / 2.0 + gap;
            double room;

            if (ExplicitTextRotation(dimension) is double turned)
            {
                double cos = Math.Abs(Math.Cos(turned - angle));
                double sin = Math.Abs(Math.Sin(turned - angle));
                room =
                    arrow
                    + Math.Min(
                        cos > 1E-9 ? half / cos : double.MaxValue,
                        sin > 1E-9 ? (height / 2.0 + gap) / sin : double.MaxValue
                    );
            }
            else if (data.Dimtoh && Math.Abs(along.Y) > 1E-9)
            {
                room = arrow + Math.Abs(along.X) * (data.Dimtad == 0 ? arrow + half : half);
            }
            else
            {
                room = arrow + half;
            }

            // The point is at nought along the line: below the lower extension line or on it, or above the higher or on it.
            // A point a hundred thousandth inside is inside, as AutoCAD reads it. One on the first extension line itself goes
            // past the lower one: a line 40 long drawn from its right end, words put on that end, stands them at -7.5. A grip
            // dropped on an extension line itself leaves them there.
            if (gripped && (Math.Abs(one) <= NearZero || Math.Abs(two) <= NearZero))
            {
                return at;
            }

            // Words put between the lines of such a dimension go to the middle; not under DIMTIX or DIMSOXD, which keep them.
            // Words that take such a sizeless dimension's whole line go to the middle too.
            bool filling = !HasTicks(data) && sizeless && 2.0 * half >= high - low;

            if ((outside && !data.Dimtix && !data.Dimsoxd || filling) && low < -NearZero && high > NearZero)
            {
                return at + along * ((low + high) / 2.0);
            }

            if (Math.Abs(one) <= NearZero || (low > -NearZero && low < room))
            {
                return at + along * (low - room);
            }

            if (high < NearZero && -high < room)
            {
                return at + along * (high + room);
            }

            return at;
        }

        /// <summary>
        /// The arc point of an angular dimension whose words are put by hand, as AutoCAD 2021 writes it after DIMTEDIT: two
        /// thirds of the way round from the first ray where the point stands nearer that ray than the second (as seen from the
        /// vertex, the short way round), a third where it stands nearer the second, on the arc it was on, or through the point
        /// itself where <paramref name="through"/> says the arc moves to the words (DIMTMOVE 0). An angle of 60 degrees from 0
        /// with its words put at 215 degrees or at 20 degrees has the arc point at 40 degrees, put at 40 degrees or at 180
        /// degrees at 20; exactly between the rays (30 degrees and 210) AutoCAD's choice is its own rounding.
        /// </summary>
        private static GeoPoint3 ArcPointByWords(DxfDimension dimension, GeoPoint3 arc, GeoPoint2 at, bool through)
        {
            if (
                !AngularRays(
                    dimension,
                    out GeoPoint2 vertex,
                    out GeoPoint2 first,
                    out GeoPoint2 second,
                    out double radius
                )
                || (at - vertex).Length <= 1E-12
            )
            {
                return arc;
            }

            double from = Math.Atan2(first.Y - vertex.Y, first.X - vertex.X);
            double to = Math.Atan2(second.Y - vertex.Y, second.X - vertex.X);
            double around = Math.Atan2(at.Y - vertex.Y, at.X - vertex.X);
            // Words on the bisector are not nearer the first ray: the arc point goes a third of the way.
            bool nearFirst = ApartRoundTheCircle(around, from) < ApartRoundTheCircle(around, to) - 1E-9;
            double angle = from + CadGrips.Sweep(from, to) * (nearFirst ? 2.0 / 3.0 : 1.0 / 3.0);
            double distance = through ? (at - vertex).Length : radius;
            return new GeoPoint3(vertex.X + Math.Cos(angle) * distance, vertex.Y + Math.Sin(angle) * distance, arc.Z);
        }

        /// <summary>
        /// Settles the words of a radius or a diameter moved under DIMTMOVE 0 as AutoCAD 2021 does. Under DIMATFIT 3 the point
        /// within the room next to the rim writes them at their default place: "R20" moved to 25 out of a circle of 20 stands
        /// 28.75 out and is a 36, where moved to 40 out it is a 164 standing there. The words a fit holds back from the rim
        /// (11.25 out for 15) or pushes out stand where they are held, their group 11 the point of the line they stand by.
        /// </summary>
        internal static void SettleRadial(DxfDimension dimension, GeoPoint2 at, bool keepPoint = false)
        {
            DxfDimStyleTableRecord data = ShownStyle(dimension);

            if (data.Dimtmove == 2)
            {
                return;
            }

            GeoPoint2 chord;
            GeoPoint2 far;
            GeoPoint2 center;
            bool diameter = dimension is DxfDiametricDimension;

            if (dimension is DxfRadialDimension radial)
            {
                center = P2(radial.Center);
                chord = P2(radial.ChordPoint);
                far = center - (chord - center);
            }
            else if (dimension is DxfDiametricDimension diametric)
            {
                chord = P2(diametric.ChordPoint);
                far = P2(diametric.FarChordPoint);
                center = new GeoPoint2((chord.X + far.X) / 2.0, (chord.Y + far.Y) / 2.0);
            }
            else
            {
                return;
            }

            double radius = (chord - center).Length;

            if (radius <= 1E-12)
            {
                return;
            }

            List<DxfEntity> picture = RadialLaidOut(
                data,
                data.Dimscale,
                data.Dimtxt,
                center,
                radius,
                chord,
                far,
                at,
                diameter,
                Formatted(dimension, diameter ? 2.0 * radius : radius, DimensionPrefix(dimension)),
                true,
                false,
                out bool atPoint,
                turned: ExplicitTextRotation(dimension)
            );

            if (!atPoint)
            {
                dimension.UsingDefaultTextPosition = true;
            }
            else if (!keepPoint && RecordedPoint(picture) is GeoPoint3 recorded)
            {
                dimension.TextPosition = recorded;
            }
        }

        /// <summary>
        /// Where an ordinate dimension's leader ends once its words are to stand at a point, as AutoCAD 2021 draws it after DIMTEDIT
        /// (under DIMTMOVE 0 and 1; under 2 the leader stays):
        /// the leader runs to the words, ending a gap short of them (DIMTAD 0) or under them (the words beside it, by DIMGAP and half
        /// their height), jogged where the point is to one side of the feature. "2400" of a point at (2400, 0) with its words moved
        /// to (2408, 50) has its leader end at (2408, 45.2083), the words' half width and a gap short of them.
        /// </summary>
        private static GeoPoint2 LeaderEndUnder(DxfOrdinateDimension ordinate, GeoPoint2 at)
        {
            DxfDimStyleTableRecord data = ShownStyle(ordinate);
            double scale = data.Dimscale > 0.0 ? data.Dimscale : 1.0;
            double turn = -ordinate.HorizontalRotation;
            bool xDatum = ordinate.UsingXAxis;
            var square = xDatum
                ? new GeoVector2(-Math.Sin(turn), Math.Cos(turn))
                : new GeoVector2(Math.Cos(turn), Math.Sin(turn));
            GeoPoint2 feature = P2(ordinate.DefiningPoint);
            GeoVector2 way = (at - feature).X * square.X + (at - feature).Y * square.Y < 0.0 ? -square : square;
            double gap = Math.Abs(data.Dimgap) * scale;
            string words = Formatted(ordinate, ordinate.Measurement, string.Empty);
            double height = WordsHeight(data, data.Dimtxt, scale);
            // Words parted at \X stand one each side of the leader, which runs at them: AutoCAD 2021 ends the leader of
            // words moved to (160, 260) at 260.
            bool split =
                TrySplitDimensionX(words, out string over, out string under) && ExplicitTextRotation(ordinate) == null;
            double tall = 0.0;
            double width = split
                ? PartedWidth(data, over, under, height, out _, out _)
                : WordsWidth(data, words, height, out tall);
            double angle = turn + (xDatum ? Math.PI / 2.0 : 0.0);
            var above = new GeoVector2(-Math.Sin(angle), Math.Cos(angle));
            double lift =
                data.Dimtad == 0 || split ? 0.0
                : data.Dimtad == 4 ? -(gap + tall / 2.0)
                : gap + tall / 2.0;
            return at - way * (gap + width / 2.0) - above * lift;
        }

        /// <summary>Where a point falls on the line through two points, square to it; the first point where they are one.</summary>
        private static GeoPoint2 OnLine(GeoPoint2 from, GeoPoint2 to, GeoPoint2 point)
        {
            GeoVector2 way = to - from;
            double length = way.Length;

            if (length <= 1E-12)
            {
                return from;
            }

            GeoVector2 unit = way / length;
            return from + unit * ((point - from).X * unit.X + (point - from).Y * unit.Y);
        }

        /// <summary>
        /// The words of an angle or of an arc length dragged by their grip: under DIMTMOVE 0 they go as DIMTEDIT puts them,
        /// the arc through the point and the words above it there; else as <see cref="DragWords"/>. A 90 degree angle of
        /// Standard's sizes with its words above the line, dragged to 20 from the vertex, has its arc of radius 20 and its
        /// words 1.9 further out.
        /// </summary>
        internal static void GripAngleWords(DxfDimension dimension, GeoPoint2 at)
        {
            if (dimension.Dimtmove != 0)
            {
                DragWords(dimension, at);
                return;
            }

            MoveWords(dimension, at);
            dimension.UsingDefaultTextPosition = false;
        }

        /// <summary>
        /// Drags the words of a dimension to a point, as their grip drags them: a linear one's dimension line moved to run through
        /// the point where its DIMTMOVE is 0, the point kept as its text's, about which its picture stands the words as AutoCAD
        /// 2021's DIMTEDIT does (above the line for DIMTAD 1); an angular one's arc to the radius under them as they read, so
        /// that they stand at the point; a radius's or a diameter's line turned toward them.
        /// </summary>
        internal static void DragWords(DxfDimension dimension, GeoPoint2 at)
        {
            DxfDimStyleTableRecord data = ShownStyle(dimension);
            bool withLine = dimension.Dimtmove == 0;

            switch (dimension)
            {
                case DxfRotatedDimension rotated when withLine:
                {
                    rotated.DimLinePoint = P3(
                        LineUnder(P2(rotated.XLine2Point), LineAngleOf(rotated), ObliqueOf(rotated), at)
                    );
                    break;
                }
                case DxfAlignedDimension aligned when withLine:
                {
                    GeoPoint2 a = P2(aligned.XLine1Point);
                    GeoPoint2 b = P2(aligned.XLine2Point);
                    aligned.DimLinePoint = P3(LineUnder(b, Math.Atan2(b.Y - a.Y, b.X - a.X), ObliqueOf(aligned), at));
                    break;
                }
                case DxfPoint3AngularDimension three when withLine:
                    at = OnArcUnder(dimension, data, P2(three.CenterPoint), at);
                    three.ArcPoint = P3(ArcUnder(P2(three.CenterPoint), P2(three.ArcPoint), at, 0.0));
                    break;
                case DxfArcDimension arcLength when withLine:
                    at = OnArcUnder(dimension, data, P2(arcLength.CenterPoint), at);
                    arcLength.ArcPoint = P3(ArcUnder(P2(arcLength.CenterPoint), P2(arcLength.ArcPoint), at, 0.0));
                    break;
                case DxfLineAngularDimension2 two when withLine:
                    if (
                        Meet(
                            new DxfLine(two.XLine1Start, two.XLine1End),
                            new DxfLine(two.XLine2Start, two.XLine2End),
                            new Tolerance(1E-9, 1E-9),
                            out GeoPoint2 vertex
                        )
                    )
                    {
                        at = OnArcUnder(dimension, data, vertex, at);
                        two.ArcPoint = P3(ArcUnder(vertex, P2(two.ArcPoint), at, 0.0));
                    }

                    break;
                case DxfRadialDimension radial:
                    GeoPoint2 center = P2(radial.Center);
                    double radius = (P2(radial.ChordPoint) - center).Length;

                    if ((at - center).Length > 1E-12)
                    {
                        GeoPoint2 chord = center + (at - center) / (at - center).Length * radius;
                        radial.ChordPoint = P3(chord);
                        // AutoCAD 2021 keeps group 40 at nought; the words' own point (group 11) says where they stand.
                        radial.LeaderLength = 0.0;
                    }

                    break;
                case DxfDiametricDimension diametric:
                    GeoPoint2 near = P2(diametric.ChordPoint);
                    GeoPoint2 far = P2(diametric.FarChordPoint);
                    var middle = new GeoPoint2((near.X + far.X) / 2.0, (near.Y + far.Y) / 2.0);
                    double half = (near - middle).Length;

                    if ((at - middle).Length > 1E-12)
                    {
                        GeoVector2 way = (at - middle) / (at - middle).Length;
                        diametric.ChordPoint = P3(middle + way * half);
                        diametric.FarChordPoint = P3(middle - way * half);
                        diametric.LeaderLength = 0.0;
                    }

                    break;
            }

            // Put by hand even where the words stand at the point already: the library sets the flag only when the point
            // changes, and words of two lines are recorded at the very point between them.
            dimension.TextPosition = P3(at);
            dimension.UsingDefaultTextPosition = false;
        }

        /// <summary>The point of a linear dimension's line, where its second extension line meets it, once the line runs through a point.</summary>
        private static GeoPoint2 LineUnder(GeoPoint2 second, double angle, double oblique, GeoPoint2 at) =>
            Foot(second, at, new GeoVector2(Math.Cos(angle), Math.Sin(angle)), oblique);

        /// <summary>
        /// The point of the arc of an angular dimension its words stand on where they are to stand at a point, as its picture puts
        /// them about a point of the arc: below them as they read by DIMGAP and half their height, on them for DIMTAD 0.
        /// </summary>
        private static GeoPoint2 OnArcUnder(
            DxfDimension dimension,
            DxfDimStyleTableRecord data,
            GeoPoint2 vertex,
            GeoPoint2 at
        )
        {
            if ((at - vertex).Length <= 1E-12)
            {
                return at;
            }

            double scale = data.Dimscale > 0.0 ? data.Dimscale : 1.0;
            double gap = Math.Abs(data.Dimgap) * scale;
            string words = dimension.DimBlock?.OfType<DxfMText>().FirstOrDefault(m => !m.IsErased)?.Contents
                ?? string.Empty;
            WordsWidth(data, words, WordsHeight(data, data.Dimtxt, scale), out double tall);
            int tad = data.Dimtad == 0 && Math.Abs(data.Dimtvp) >= 0.7 ? 1 : data.Dimtad;
            double lift =
                tad != data.Dimtad ? data.Dimtvp * tall
                : tad == 0 ? data.Dimtvp * tall
                : (gap + tall / 2.0 + (data.Dimgap < 0.0 ? gap : 0.0)) * (tad == 4 ? -1.0 : 1.0);
            double tangent = Readable(Math.Atan2(at.Y - vertex.Y, at.X - vertex.X) + Math.PI / 2.0);
            return at - new GeoVector2(-Math.Sin(tangent), Math.Cos(tangent)) * lift;
        }

        /// <summary>The arc point of an angular dimension, kept on its ray, once the arc runs under words at a point.</summary>
        private static GeoPoint2 ArcUnder(GeoPoint2 vertex, GeoPoint2 arc, GeoPoint2 at, double lift)
        {
            double radius = (at - vertex).Length - lift;

            if (radius <= 1E-12 || (arc - vertex).Length <= 1E-12)
            {
                return arc;
            }

            return vertex + (arc - vertex) / (arc - vertex).Length * radius;
        }

        /// <summary>
        /// Sets the horizontal text justification (DIMJUST, XDATA group 280) of a dimension for DIMTEDIT Left, Right and
        /// Center, restoring default text placement (<see cref="DxfDimension.UsingDefaultTextPosition"/>) as AutoCAD 2021
        /// does (DIMJUST 1/2 by visual side on linear dimensions, 2/1 on arc length dimensions, 1/2 on angular and round
        /// dimensions, and 0 for Center).
        /// </summary>
        private static void JustifyWords(DxfDimension dimension, string side)
        {
            int just;

            if (side == "Center")
            {
                just = 0;
            }
            else
            {
                bool left = side == "Left";

                if (dimension is DxfRotatedDimension rotated)
                {
                    // AutoCAD 2021 picks DIMJUST 1 vs 2 from the world X span between the extension-line origins
                    // (independent of the current UCS, rotation angle, and +Z/-Z normal).
                    bool firstLeft = rotated.XLine2Point.X - rotated.XLine1Point.X > 1E-9;
                    just = left == firstLeft ? 1 : 2;
                }
                else if (dimension is DxfAlignedDimension aligned)
                {
                    bool firstLeft = aligned.XLine2Point.X - aligned.XLine1Point.X > 1E-9;
                    just = left == firstLeft ? 1 : 2;
                }
                else if (dimension is DxfArcDimension)
                {
                    just = left ? 2 : 1;
                }
                else
                {
                    just = left ? 1 : 2;
                }
            }

            SetDimjustOverride(dimension, just);
            dimension.UsingDefaultTextPosition = true;
        }

        /// <summary>
        /// Locates the opening and closing brace indices of ACAD's <c>DSTYLE { ... }</c> override block in
        /// <paramref name="xdata"/>; returns false when absent.
        /// </summary>
        internal static bool TryFindDstyleBlock(IReadOnlyList<DxfTypedValue> xdata, out int open, out int close)
        {
            open = -1;
            close = -1;

            if (xdata == null || xdata.Count == 0)
            {
                return false;
            }

            bool inAcad = false;

            for (int i = 0; i < xdata.Count; i++)
            {
                DxfTypedValue group = xdata[i];

                if (group.TypeCode == 1001)
                {
                    inAcad = string.Equals(group.Value?.Trim(), "ACAD", StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                if (!inAcad)
                {
                    continue;
                }

                if (
                    group.TypeCode == 1000
                    && string.Equals(group.Value?.Trim(), "DSTYLE", StringComparison.OrdinalIgnoreCase)
                    && i + 1 < xdata.Count
                    && xdata[i + 1].TypeCode == 1002
                    && xdata[i + 1].Value?.Trim() == "{"
                )
                {
                    open = i + 1;

                    for (int j = open + 1; j < xdata.Count; j++)
                    {
                        if (xdata[j].TypeCode == 1002 && xdata[j].Value?.Trim() == "}")
                        {
                            close = j;
                            break;
                        }
                    }

                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Iterates the <c>(code, codeIndex)</c> pairs inside a <c>DSTYLE { ... }</c> block located by
        /// <see cref="TryFindDstyleBlock"/>, stepping in code/value pairs so a <c>1070</c> value is never mistaken for a code.
        /// </summary>
        internal static IEnumerable<KeyValuePair<int, int>> DstyleOverrideEntries(
            IReadOnlyList<DxfTypedValue> xdata,
            int open,
            int close
        )
        {
            int end = close >= 0 ? close : xdata.Count;

            for (int j = open + 1; j < end; j++)
            {
                DxfTypedValue entry = xdata[j];

                if (entry.TypeCode == 1070 && j + 1 < end && xdata[j + 1].TypeCode != 1002)
                {
                    if (
                        entry.Value != null
                        && int.TryParse(
                            entry.Value.Trim(),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out int code
                        )
                    )
                    {
                        yield return new KeyValuePair<int, int>(code, j);
                    }

                    j++;
                }
            }
        }

        /// <summary>
        /// Locates a DXF group code inside ACAD's <c>DSTYLE { ... }</c> override list, stepping in code/value pairs from
        /// the opening brace so a <c>1070</c> override value (such as a <c>DIMDSEP</c> character of 280) is never
        /// mistaken for a group code. Returns the index of the matching <c>1070</c> code entry (its value is at
        /// <c>index + 1</c>), or <c>-1</c> when absent, and reports the brace indices <paramref name="open"/> and
        /// <paramref name="close"/>.
        /// </summary>
        internal static int FindDstyleOverride(
            IReadOnlyList<DxfTypedValue> xdata,
            int targetCode,
            out int open,
            out int close
        )
        {
            if (!TryFindDstyleBlock(xdata, out open, out close))
            {
                return -1;
            }

            foreach (KeyValuePair<int, int> entry in DstyleOverrideEntries(xdata, open, close))
            {
                if (entry.Key == targetCode)
                {
                    return entry.Value;
                }
            }

            return -1;
        }

        /// <summary>
        /// Updates only the DIMJUST (group 280) override on <paramref name="dimension"/>: writes group 280 when
        /// <paramref name="just"/> differs from the dimension's style, or removes only the group 280 pair from ACAD's
        /// DSTYLE block when it matches, leaving every other override and application untouched.
        /// </summary>
        private static void SetDimjustOverride(DxfDimension dimension, int just)
        {
            int styleJust = dimension.DimensionStyle?.Dimjust ?? 0;

            if (just != styleJust)
            {
                dimension.WriteOverride(DxfDimVariable.Named("Dimjust"), just);
                return;
            }

            IReadOnlyList<DxfTypedValue> acad = dimension.GetXDataForApplication("ACAD");

            if (acad == null || acad.Count == 0)
            {
                return;
            }

            int found = FindDstyleOverride(acad, 280, out int open, out int close);

            if (found < 0)
            {
                return;
            }

            var kept = new List<DxfTypedValue>(acad);

            while (found >= 0)
            {
                if (close >= 0 && close - open == 3)
                {
                    kept.RemoveRange(open - 1, close - open + 2);
                }
                else
                {
                    kept.RemoveRange(found, 2);
                }

                found = FindDstyleOverride(kept, 280, out open, out close);
            }

            dimension.XData = kept.ToArray();
        }

        /// <summary>The angle words along a direction are turned to, so that they read from the left or from below, as AutoCAD turns them.</summary>
        private static double Readable(double angle)
        {
            double readable = Math.Atan2(Math.Sin(angle), Math.Cos(angle));

            if (readable > Math.PI / 2.0 + 1E-9 || readable <= -Math.PI / 2.0 + 1E-9)
            {
                readable += Math.PI;
            }

            return readable;
        }

        /// <summary>
        /// Works out for DIMSPACE how far each dimension's line is to move, by handle, into <paramref name="moves"/>; the
        /// number that are not parallel to the base (or, angular, not about its vertex).
        /// </summary>
        private static int Spaced(
            CadCommandContext c,
            DxfDimension baseDimension,
            IReadOnlyList<string> handles,
            double spacing,
            SortedDictionary<string, double> moves
        )
        {
            Tolerance tolerance = c.Session.Tolerance;
            bool angular = !(baseDimension is DxfRotatedDimension || baseDimension is DxfAlignedDimension);
            GeoPoint2 vertex = default;
            double baseRadius = 0.0;
            double baseAngle = 0.0;
            GeoPoint2 baseLine = default;

            if (angular)
            {
                if (
                    !AngularRays(
                        baseDimension,
                        out vertex,
                        out _,
                        out _,
                        out baseRadius,
                        ShownState(c.Document, baseDimension)
                    )
                )
                {
                    return handles.Count;
                }
            }
            else
            {
                Chain chain = ChainOf(baseDimension, null, false, ShownState(c.Document, baseDimension));

                if (chain == null)
                {
                    return handles.Count;
                }

                baseAngle = chain.Angle;
                baseLine = chain.Line;
            }

            var square = new GeoVector2(-Math.Sin(baseAngle), Math.Cos(baseAngle));
            var sides = new[] { new List<KeyValuePair<double, string>>(), new List<KeyValuePair<double, string>>() };
            int apart = 0;

            foreach (string handle in handles)
            {
                if (
                    string.Equals(handle, baseDimension.Handle, StringComparison.OrdinalIgnoreCase)
                    || !(c.Document.FindEntity(handle) is DxfDimension other)
                )
                {
                    continue;
                }

                if (
                    !TryParallelOffset(
                        other,
                        angular,
                        vertex,
                        baseRadius,
                        baseAngle,
                        baseLine,
                        square,
                        tolerance,
                        out double offset,
                        ShownState(c.Document, other)
                    )
                )
                {
                    apart++;
                    continue;
                }

                sides[offset < 0.0 ? 1 : 0].Add(new KeyValuePair<double, string>(Math.Abs(offset), handle));
            }

            for (int side = 0; side < 2; side++)
            {
                sides[side]
                    .Sort(
                        (a, b) =>
                        {
                            int byDistance = a.Key.CompareTo(b.Key);
                            return byDistance != 0 ? byDistance : string.CompareOrdinal(a.Value, b.Value);
                        }
                    );

                for (int k = 0; k < sides[side].Count; k++)
                {
                    double wanted = spacing * (k + 1);
                    moves[sides[side][k].Value] = (wanted - sides[side][k].Key) * (side == 0 ? 1.0 : -1.0);
                }
            }

            return apart;
        }

        /// <summary>
        /// Spaces every parallel picked dimension (including the first) evenly between the two outermost, as AutoCAD 2021's
        /// DIM Distribute Equal does (probe5.utf8.txt sections 3c &amp; 3d).
        /// </summary>
        private static int SpacedEqual(
            CadCommandContext c,
            DxfDimension reference,
            IReadOnlyList<string> handles,
            SortedDictionary<string, double> moves
        )
        {
            Tolerance tolerance = c.Session.Tolerance;
            bool angular = !(reference is DxfRotatedDimension || reference is DxfAlignedDimension);
            GeoPoint2 vertex = default;
            double baseRadius = 0.0;
            double baseAngle = 0.0;
            GeoPoint2 baseLine = default;

            if (angular)
            {
                if (
                    !AngularRays(reference, out vertex, out _, out _, out baseRadius, ShownState(c.Document, reference))
                )
                {
                    return handles.Count;
                }
            }
            else
            {
                Chain chain = ChainOf(reference, null, false, ShownState(c.Document, reference));

                if (chain == null)
                {
                    return handles.Count;
                }

                baseAngle = chain.Angle;
                baseLine = chain.Line;
            }

            var square = new GeoVector2(-Math.Sin(baseAngle), Math.Cos(baseAngle));
            var items = new List<KeyValuePair<double, string>>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int apart = 0;

            foreach (string handle in handles)
            {
                if (!seen.Add(handle) || !(c.Document.FindEntity(handle) is DxfDimension other))
                {
                    continue;
                }

                if (
                    !TryParallelOffset(
                        other,
                        angular,
                        vertex,
                        baseRadius,
                        baseAngle,
                        baseLine,
                        square,
                        tolerance,
                        out double offset,
                        ShownState(c.Document, other)
                    )
                )
                {
                    apart++;
                    continue;
                }

                items.Add(new KeyValuePair<double, string>(offset, handle));
            }

            if (items.Count < 2)
            {
                return apart;
            }

            items.Sort(
                (a, b) =>
                {
                    int byOffset = a.Key.CompareTo(b.Key);
                    return byOffset != 0 ? byOffset : string.CompareOrdinal(a.Value, b.Value);
                }
            );
            double min = items[0].Key;
            double max = items[items.Count - 1].Key;
            double step = (max - min) / (items.Count - 1);

            for (int k = 0; k < items.Count; k++)
            {
                double wanted = min + step * k;
                double delta = wanted - items[k].Key;

                if (Math.Abs(delta) > 1E-12)
                {
                    moves[items[k].Value] = delta;
                }
            }

            return apart;
        }

        private static bool TryParallelOffset(
            DxfDimension other,
            bool angular,
            GeoPoint2 vertex,
            double baseRadius,
            double baseAngle,
            GeoPoint2 baseLine,
            GeoVector2 square,
            Tolerance tolerance,
            out double offset,
            ScaleState shown
        )
        {
            if (angular)
            {
                if (
                    !AngularRays(other, out GeoPoint2 otherVertex, out _, out _, out double radius, shown)
                    || (otherVertex - vertex).Length > tolerance.EqualPoint
                )
                {
                    offset = 0.0;
                    return false;
                }

                offset = radius - baseRadius;
                return true;
            }

            Chain chain =
                other is DxfRotatedDimension || other is DxfAlignedDimension
                    ? ChainOf(other, null, false, shown)
                    : null;
            double turn = chain == null ? double.NaN : Math.Abs(Math.Sin(chain.Angle - baseAngle));

            if (chain == null || !(turn <= tolerance.EqualVector))
            {
                offset = 0.0;
                return false;
            }

            offset = (chain.Line - baseLine).X * square.X + (chain.Line - baseLine).Y * square.Y;
            return true;
        }

        /// <summary>
        /// Moves a dimension's line by a distance square to the base's (away from it where positive on its first side), or an
        /// angular one's arc out by it; words it was given a place for move with the line.
        /// </summary>
        private static void ShiftLine(DxfDimension dimension, string baseHandle, double by, CadDocument document)
        {
            var baseDimension = (DxfDimension)document.FindEntity(baseHandle);
            GeoVector2 shift;

            if (dimension is DxfRotatedDimension || dimension is DxfAlignedDimension)
            {
                Chain baseChain = ChainOf(baseDimension, null, false);

                if (baseChain == null)
                {
                    return;
                }

                double angle = baseChain.Angle;
                shift = new GeoVector2(-Math.Sin(angle), Math.Cos(angle)) * by;

                if (dimension is DxfRotatedDimension rotated)
                {
                    rotated.DimLinePoint = P3(P2(rotated.DimLinePoint) + shift);
                }
                else
                {
                    var aligned = (DxfAlignedDimension)dimension;
                    aligned.DimLinePoint = P3(P2(aligned.DimLinePoint) + shift);
                }
            }
            else
            {
                AngularRays(dimension, out GeoPoint2 vertex, out _, out _, out double radius);
                GeoPoint2 arc = dimension is DxfPoint3AngularDimension three
                    ? P2(three.ArcPoint)
                    : P2(((DxfLineAngularDimension2)dimension).ArcPoint);
                GeoVector2 way = (arc - vertex) / (arc - vertex).Length;
                GeoPoint2 moved = vertex + way * (radius + by);
                shift = moved - arc;

                if (dimension is DxfPoint3AngularDimension angular)
                {
                    angular.ArcPoint = P3(moved);
                }
                else
                {
                    ((DxfLineAngularDimension2)dimension).ArcPoint = P3(moved);
                }
            }

            if (!dimension.UsingDefaultTextPosition)
            {
                dimension.TextPosition = P3(P2(dimension.TextPosition) + shift);
            }
        }

        /// <summary>
        /// Whether an object can break a dimension or a multileader, as AutoCAD 2021 breaks them (probed in its console): a line,
        /// polyline, circle, arc, ellipse, spline, xline, ray, TEXT, MTEXT, block reference or another dimension; a hatch, a
        /// point and a solid are none, a hatch only by its boundary where that is drawn.
        /// </summary>
        private static bool IsCutter(DxfEntity entity) =>
            entity is DxfLine
            || entity is DxfPolyline
            || entity is DxfCircle
            || entity is DxfArc
            || entity is DxfEllipse
            || entity is DxfSpline
            || entity is DxfXline
            || entity is DxfRay
            || entity is DxfDBText
            || entity is DxfMText
            || entity is DxfBlockReference
            || entity is DxfDimension;

        /// <summary>
        /// The objects that break a dimension, sorted by handle: those picked, or every line, polyline, circle, arc, ellipse,
        /// spline, xline, ray, TEXT, MTEXT, block reference and other dimension of the space but the dimension itself (AutoCAD
        /// 2021 breaks at all of them, probed in its console: a TEXT 2.5 high across an extension line breaks it over its box
        /// and the break size either side, a block at the shapes of it, another dimension at the lines of its picture; a
        /// hatch is none, only its boundary where that is drawn).
        /// </summary>
        private static List<DxfEntity> Cutters(
            CadDocument document,
            CadSpace space,
            DxfEntity dimension,
            IReadOnlyList<string> picked
        )
        {
            var cutters = new List<DxfEntity>();
            IEnumerable<DxfEntity> from =
                picked == null ? space.Block.Cast<DxfEntity>() : picked.Select(document.FindEntity);

            foreach (DxfEntity entity in from)
            {
                if (entity != null && !ReferenceEquals(entity, dimension) && !entity.IsErased && IsCutter(entity))
                {
                    cutters.Add(entity);
                }
            }

            cutters.Sort((a, b) => string.CompareOrdinal(a.Handle, b.Handle));
            return cutters;
        }

        /// <summary>
        /// Breaks the lines of a dimension's picture (its extension lines and dimension line, not its points of definition): a
        /// gap of the break size about each place an object crosses one, or between where two points fall on the line nearest
        /// them. Gives the objects that cross a line, in the order given; none for a break between two points. The lines are
        /// those of <paramref name="block"/> where it is given (the picture of one scale of an annotative dimension), else of the
        /// dimension's own block, the gap of the DIMSCALE <paramref name="dimscale"/> where that is given.
        /// </summary>
        private static List<DxfEntity> BreakAt(
            DxfDimension dimension,
            List<DxfEntity> cutters,
            GeoPoint2[] manual,
            DxfBlockTableRecord block = null,
            double? dimscale = null,
            GeoAabb3[] boxes = null
        )
        {
            DxfBlockTableRecord picture = block ?? dimension.DimBlock;
            var crossed = new List<DxfEntity>();

            if (picture == null)
            {
                return crossed;
            }

            GeoTransform3 placing = dimension.PicturePlacing(picture);
            var lines = picture
                .OfType<DxfLine>()
                .Where(l =>
                    !l.IsErased
                    && !string.Equals(l.Layer, "Defpoints", StringComparison.OrdinalIgnoreCase)
                    && l.StartPoint.DistanceTo(l.EndPoint) > 1E-12
                )
                .ToList();
            double size = BreakSize(dimension, dimscale);

            if (manual != null)
            {
                var middle = new GeoPoint2((manual[0].X + manual[1].X) / 2.0, (manual[0].Y + manual[1].Y) / 2.0);
                DxfLine nearest = null;
                double best = double.MaxValue;

                foreach (DxfLine line in lines)
                {
                    double distance = SegmentDistance(
                        P2(placing.Transform(line.StartPoint)),
                        P2(placing.Transform(line.EndPoint)),
                        middle
                    );

                    if (distance < best)
                    {
                        best = distance;
                        nearest = line;
                    }
                }

                if (nearest != null)
                {
                    GeoPoint2 a = P2(placing.Transform(nearest.StartPoint));
                    GeoPoint2 b = P2(placing.Transform(nearest.EndPoint));
                    GeoVector2 way = (b - a) / (b - a).Length;
                    double t1 = (manual[0] - a).X * way.X + (manual[0] - a).Y * way.Y;
                    double t2 = (manual[1] - a).X * way.X + (manual[1] - a).Y * way.Y;
                    Cut(
                        picture,
                        nearest,
                        new List<KeyValuePair<double, double>>
                        {
                            new KeyValuePair<double, double>(Math.Min(t1, t2), Math.Max(t1, t2)),
                        }
                    );
                }

                return crossed;
            }

            List<KeyValuePair<DxfEntity, DxfEntity>> shapes = CutterShapes(
                NearThePicture(cutters, boxes, placing, lines, picture, size)
            );

            foreach (DxfLine line in lines)
            {
                GeoPoint2 a = P2(placing.Transform(line.StartPoint));
                GeoPoint2 b = P2(placing.Transform(line.EndPoint));
                var gaps = new List<KeyValuePair<double, double>>();

                foreach (KeyValuePair<DxfEntity, DxfEntity> shape in shapes)
                {
                    DxfEntity owner = shape.Key;
                    DxfEntity cutter = shape.Value;

                    if (cutter is DxfDBText || cutter is DxfMText)
                    {
                        // Words are cut across their whole box, the break size beyond it each side.
                        if (TextSpan(a, b, cutter, out double enter, out double leave))
                        {
                            if (!crossed.Contains(owner))
                            {
                                crossed.Add(owner);
                            }

                            gaps.Add(new KeyValuePair<double, double>(enter - size / 2.0, leave + size / 2.0));
                        }

                        continue;
                    }

                    List<double> at = Crossings(a, b, new List<DxfEntity> { cutter });

                    if (at.Count > 0 && !crossed.Contains(owner))
                    {
                        crossed.Add(owner);
                    }

                    foreach (double t in at)
                    {
                        gaps.Add(new KeyValuePair<double, double>(t - size / 2.0, t + size / 2.0));
                    }
                }

                if (gaps.Count > 0)
                {
                    gaps.Sort((x, y) => x.Key.CompareTo(y.Key));
                    Cut(picture, line, gaps);
                }
            }

            // The arc of an angular or an arc length dimension is broken the same way, a gap of the break size along it.
            foreach (
                DxfArc arc in picture
                    .OfType<DxfArc>()
                    .Where(a =>
                        !a.IsErased
                        && a.Radius > 1E-12
                        && !string.Equals(a.Layer, "Defpoints", StringComparison.OrdinalIgnoreCase)
                    )
                    .ToList()
            )
            {
                GeoPoint2 centre = P2(placing.Transform(arc.Center));
                double sweep = CadGrips.Sweep(arc.StartAngle, arc.EndAngle);
                double half = size / 2.0 / arc.Radius;
                var gaps = new List<KeyValuePair<double, double>>();

                foreach (KeyValuePair<DxfEntity, DxfEntity> shape in shapes)
                {
                    DxfEntity owner = shape.Key;
                    DxfEntity cutter = shape.Value;
                    bool words = cutter is DxfDBText || cutter is DxfMText;
                    List<double> at = words
                        ? TextOnArc(centre, arc.Radius, arc.StartAngle, sweep, cutter)
                        : ArcCrossings(centre, arc.Radius, arc.StartAngle, sweep, cutter);

                    if (at.Count == 0)
                    {
                        continue;
                    }

                    if (!crossed.Contains(owner))
                    {
                        crossed.Add(owner);
                    }

                    if (words)
                    {
                        gaps.Add(new KeyValuePair<double, double>(at[0] - half, at[at.Count - 1] + half));
                    }
                    else
                    {
                        foreach (double t in at)
                        {
                            gaps.Add(new KeyValuePair<double, double>(t - half, t + half));
                        }
                    }
                }

                if (gaps.Count > 0)
                {
                    CutArc(picture, arc, gaps);
                }
            }

            crossed.Sort((x, y) => cutters.IndexOf(x).CompareTo(cutters.IndexOf(y)));
            return crossed;
        }

        /// <summary>
        /// The break size of a dimension: DIMBREAK from its style's extended data (ACAD_DSTYLE_DIMBREAK), else AutoCAD 2021's
        /// default, 0.125 in a drawing of MEASUREMENT 0 and 3.75 in one of 1, whatever the arrowheads, a header without
        /// MEASUREMENT read as 0 as AutoCAD reads it; by DIMSCALE, which is <paramref name="dimscale"/> where it is given (the
        /// annotation scale's one over it under an annotative style: 6.25 at 1:50 and 12.5 at 1:100, probe GHA3).
        /// </summary>
        private static double BreakSize(DxfDimension dimension, double? dimscale = null)
        {
            DxfDimStyleTableRecord data = dimension.GetDimstyleData();
            double scale = dimscale ?? (data.Dimscale > 0.0 ? data.Dimscale : 1.0);
            double size = DefaultBreakSize(dimension.Item?.File.Database);

            try
            {
                IReadOnlyList<DxfTypedValue> stored = dimension.DimensionStyle?.GetXDataForApplication(
                    "ACAD_DSTYLE_DIMBREAK"
                );

                for (int i = 0; stored != null && i + 1 < stored.Count; i++)
                {
                    if (
                        stored[i].TypeCode == 1070
                        && string.Equals(stored[i].Value?.Trim(), "391", StringComparison.Ordinal)
                        && stored[i + 1].TypeCode == 1040
                        && double.TryParse(
                            stored[i + 1].Value,
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out double value
                        )
                        && !double.IsNaN(value)
                        && !double.IsInfinity(value)
                        && value >= 0.0
                    )
                    {
                        size = value;
                    }
                }
            }
            catch (Exception ex)
                when (ex is InvalidOperationException || ex is ArgumentException || ex is FormatException)
            {
                size = DefaultBreakSize(dimension.Item?.File.Database);
            }

            return size * scale;
        }

        /// <summary>The break size AutoCAD 2021 takes where a style has none: 3.75 where the header's MEASUREMENT is 1, else 0.125.</summary>
        private static double DefaultBreakSize(DxfDatabase database) =>
            CadHeaderDefaults.IsMetricMeasurement(database) ? 3.75 : 0.125;

        /// <summary>
        /// The cutters that can reach the lines of a dimension's picture: those whose box meets the box of the lines, grown by
        /// the break size, an xline or a ray (which has no box), and one whose box cannot be taken; the rest cannot cross a line
        /// and are not opened into their shapes, so a drawing of tens of thousands of objects costs a dimension what its
        /// neighbours cost. All of them where the picture has an arc, whose box is not worked out here. A block that holds an
        /// xline or a ray is kept too, as they run on past its box. The order is kept.
        /// <paramref name="boxes"/> are the boxes of the cutters in the same order where they are known already.
        /// </summary>
        private static List<DxfEntity> NearThePicture(
            List<DxfEntity> cutters,
            GeoAabb3[] boxes,
            GeoTransform3 placing,
            List<DxfLine> lines,
            DxfBlockTableRecord picture,
            double size
        )
        {
            if (lines.Count == 0 || picture.OfType<DxfArc>().Any(a => !a.IsErased))
            {
                return cutters;
            }

            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;

            foreach (DxfLine line in lines)
            {
                foreach (GeoPoint3 end in new[] { line.StartPoint, line.EndPoint })
                {
                    GeoPoint3 at = placing.Transform(end);
                    minX = Math.Min(minX, at.X);
                    minY = Math.Min(minY, at.Y);
                    maxX = Math.Max(maxX, at.X);
                    maxY = Math.Max(maxY, at.Y);
                }
            }

            double reach = size + Tolerance.Default.EqualPoint;
            var near = new List<DxfEntity>();
            var holdsInfinite = new Dictionary<DxfBlockTableRecord, bool>();

            for (int i = 0; i < cutters.Count; i++)
            {
                DxfEntity cutter = cutters[i];
                GeoAabb3 box = boxes != null ? boxes[i] : BoxOfObject(cutter);

                if (
                    cutter is DxfXline
                    || cutter is DxfRay
                    || (
                        cutter is DxfBlockReference insert
                        && HoldsInfiniteLine(insert.BlockTableRecord, holdsInfinite, 0)
                    )
                    || box.IsEmpty
                    || (
                        box.Min.X <= maxX + reach
                        && box.Max.X >= minX - reach
                        && box.Min.Y <= maxY + reach
                        && box.Max.Y >= minY - reach
                    )
                )
                {
                    near.Add(cutter);
                }
            }

            return near;
        }

        /// <summary>
        /// Whether a block holds an xline or a ray, itself or in a block of it: its reference has a box that does not hold them,
        /// and they cross what its box does not meet. The answer for each block is kept in <paramref name="known"/>.
        /// </summary>
        private static bool HoldsInfiniteLine(
            DxfBlockTableRecord block,
            Dictionary<DxfBlockTableRecord, bool> known,
            int depth
        )
        {
            if (block == null || depth >= 8)
            {
                return false;
            }

            if (known.TryGetValue(block, out bool held))
            {
                return held;
            }

            known[block] = false;

            foreach (DxfEntity inner in block)
            {
                if (
                    !inner.IsErased
                    && (
                        inner is DxfXline
                        || inner is DxfRay
                        || (
                            inner is DxfBlockReference nested
                            && HoldsInfiniteLine(nested.BlockTableRecord, known, depth + 1)
                        )
                    )
                )
                {
                    held = true;
                    break;
                }
            }

            known[block] = held;
            return held;
        }

        /// <summary>
        /// The shapes that break a dimension, each with the cutter it belongs to: a cutter as it is, and of a block reference each
        /// shape of its block, copied and carried to where the block stands, as AutoCAD 2021 breaks a dimension at the shapes of
        /// a block in their places and not over its box (probed in its console: a rectangle 6 by 4 breaks a line it crosses at
        /// both edges). Blocks within blocks are opened the same way; a shape that cannot be carried (a circle scaled one way
        /// more than the other) is left out.
        /// </summary>
        private static List<KeyValuePair<DxfEntity, DxfEntity>> CutterShapes(IEnumerable<DxfEntity> cutters)
        {
            var shapes = new List<KeyValuePair<DxfEntity, DxfEntity>>();

            foreach (DxfEntity cutter in cutters)
            {
                AddShapes(cutter, cutter, shapes, 0, null);
            }

            return shapes;
        }

        private static void AddShapes(
            DxfEntity owner,
            DxfEntity entity,
            List<KeyValuePair<DxfEntity, DxfEntity>> shapes,
            int depth,
            CadBlockPath path
        )
        {
            if (entity is DxfDimension other)
            {
                // Another dimension breaks at the lines and arcs of its picture, put where it stands.
                DxfBlockTableRecord picture = other.DimBlock;

                if (picture == null)
                {
                    return;
                }

                GeoTransform3 standing = other.PicturePlacing(picture);

                foreach (DxfEntity inner in picture)
                {
                    if (
                        (inner is DxfLine || inner is DxfArc)
                        && !inner.IsErased
                        && !string.Equals(inner.Layer, "Defpoints", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        DxfEntity copy = inner.Clone();
                        copy.TransformBy(standing);
                        shapes.Add(new KeyValuePair<DxfEntity, DxfEntity>(owner, copy));
                    }
                }

                return;
            }

            if (!(entity is DxfBlockReference insert))
            {
                shapes.Add(new KeyValuePair<DxfEntity, DxfEntity>(owner, entity));
                return;
            }

            DxfBlockTableRecord block = insert.BlockTableRecord;

            // A block that holds an INSERT of itself, as a damaged file can, is opened once: the INSERT inside it adds nothing.
            if (block == null || depth >= 8 || !CadBlockPath.TryEnter(path, block, out CadBlockPath inside))
            {
                return;
            }

            GeoTransform3 placed = insert.BlockTransform;

            foreach (DxfEntity inner in block)
            {
                if (inner.IsErased)
                {
                    continue;
                }

                try
                {
                    DxfEntity copy = inner.Clone();
                    copy.TransformBy(placed);
                    AddShapes(owner, copy, shapes, depth + 1, inside);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                {
                    // A shape the transformation cannot carry is not a cutter.
                }
            }
        }

        /// <summary>Where along a segment, from its start, the objects cross it, in order.</summary>
        private static List<double> Crossings(GeoPoint2 a, GeoPoint2 b, List<DxfEntity> cutters)
        {
            var found = new List<double>();
            double length = (b - a).Length;

            if (length <= 1E-12)
            {
                return found;
            }

            GeoVector2 way = (b - a) / length;

            foreach (DxfEntity cutter in cutters)
            {
                switch (cutter)
                {
                    case DxfLine line:
                        SegmentCrossing(a, way, length, P2(line.StartPoint), P2(line.EndPoint), found);
                        break;
                    case DxfPolyline polyline:
                        int n = polyline.NumberOfVertices;
                        int segments = polyline.Closed ? (n >= 2 ? n : 0) : Math.Max(0, n - 1);

                        for (int i = 0; i < segments; i++)
                        {
                            GeoPoint2 p0 = polyline.GetPoint2dAt(i);
                            GeoPoint2 p1 = polyline.GetPoint2dAt((i + 1) % n);
                            double bulge = polyline.GetBulgeAt(i);

                            if (
                                Math.Abs(bulge) > 1E-12
                                && DisplayItem2.TryBulgeArc(
                                    p0.X,
                                    p0.Y,
                                    p1.X,
                                    p1.Y,
                                    bulge,
                                    out double cx,
                                    out double cy,
                                    out double arcRadius,
                                    out double arcStart,
                                    out double arcSweep
                                )
                            )
                            {
                                if (arcSweep < 0.0)
                                {
                                    arcStart += arcSweep;
                                    arcSweep = -arcSweep;
                                }

                                CircleCrossing(
                                    a,
                                    way,
                                    length,
                                    new GeoPoint2(cx, cy),
                                    arcRadius,
                                    arcStart,
                                    arcSweep,
                                    found
                                );
                            }
                            else
                            {
                                SegmentCrossing(a, way, length, p0, p1, found);
                            }
                        }

                        break;
                    case DxfCircle circle:
                        CircleCrossing(a, way, length, P2(circle.Center), circle.Radius, 0.0, 2.0 * Math.PI, found);
                        break;
                    case DxfArc arc:
                        CircleCrossing(
                            a,
                            way,
                            length,
                            P2(arc.Center),
                            arc.Radius,
                            arc.StartAngle,
                            CadGrips.Sweep(arc.StartAngle, arc.EndAngle),
                            found
                        );
                        break;
                    case DxfEllipse _:
                    case DxfSpline _:
                        CurveCrossing(a, way, length, (DxfCurve)cutter, found);
                        break;
                    case DxfXline xline:
                        RayCrossing(
                            a,
                            way,
                            length,
                            P2(xline.BasePoint),
                            new GeoVector2(xline.UnitDir.X, xline.UnitDir.Y),
                            double.NegativeInfinity,
                            found
                        );
                        break;
                    case DxfRay ray:
                        RayCrossing(
                            a,
                            way,
                            length,
                            P2(ray.BasePoint),
                            new GeoVector2(ray.UnitDir.X, ray.UnitDir.Y),
                            0.0,
                            found
                        );
                        break;
                }
            }

            found.Sort();
            return found;
        }

        /// <summary>Where an ellipse or a spline, followed as 256 straight pieces, crosses a segment (AutoCAD 2021 follows them as pieces too: 15.0001 and 16.9999 for an ellipse crossed at 15 and 17).</summary>
        private static void CurveCrossing(
            GeoPoint2 a,
            GeoVector2 way,
            double length,
            DxfCurve curve,
            List<double> found
        )
        {
            const int pieces = 256;
            double from = curve.StartParam;
            double step = (curve.EndParam - from) / pieces;
            GeoPoint2 previous = P2(curve.GetPointAtParameter(from));

            for (int i = 1; i <= pieces; i++)
            {
                GeoPoint2 next = P2(curve.GetPointAtParameter(i == pieces ? curve.EndParam : from + step * i));
                SegmentCrossing(a, way, length, previous, next, found);
                previous = next;
            }
        }

        /// <summary>Where a line without ends (from <paramref name="least"/> along its direction, minus infinity for an xline, nought for a ray) crosses a segment.</summary>
        private static void RayCrossing(
            GeoPoint2 a,
            GeoVector2 way,
            double length,
            GeoPoint2 origin,
            GeoVector2 dir,
            double least,
            List<double> found
        )
        {
            double across = Cross(way, dir);

            if (Math.Abs(across) <= 1E-12 * Math.Max(1.0, dir.Length))
            {
                return;
            }

            double t = Cross(origin - a, dir) / across;
            double u = Cross(origin - a, way) / across;

            if (t >= -1E-9 && t <= length + 1E-9 && u >= least - 1E-9)
            {
                found.Add(Math.Max(0.0, Math.Min(length, t)));
            }
        }

        /// <summary>Where along a segment, from its start, it enters and leaves the box words are drawn in; false where it misses it.</summary>
        private static bool TextSpan(GeoPoint2 a, GeoPoint2 b, DxfEntity words, out double enter, out double leave)
        {
            enter = 0.0;
            leave = 0.0;
            GeoAabb3 box;
            double turn =
                words is DxfDBText text ? text.Rotation
                : words is DxfMText mtext ? mtext.Rotation
                : 0.0;
            GeoPoint3 pivot = words is DxfDBText placed ? placed.Position : ((DxfMText)words).Location;

            try
            {
                if (Math.Abs(Math.IEEERemainder(turn, 2.0 * Math.PI)) > 1E-9)
                {
                    // Turned words are cut across their turned box: the words are turned back upright about the point they are
                    // held at, and the segment with them, which is measured against the box they fill there.
                    DxfEntity upright = words.Clone();
                    upright.TransformBy(GeoTransform3.RotationAxis(pivot, new GeoVector3(0, 0, 1), -turn));
                    box = upright.GeometricExtents;
                    double cos = Math.Cos(-turn);
                    double sin = Math.Sin(-turn);
                    GeoPoint2 Back(GeoPoint2 p) =>
                        new GeoPoint2(
                            pivot.X + (p.X - pivot.X) * cos - (p.Y - pivot.Y) * sin,
                            pivot.Y + (p.X - pivot.X) * sin + (p.Y - pivot.Y) * cos
                        );
                    a = Back(a);
                    b = Back(b);
                }
                else
                {
                    box = words.GeometricExtents;
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException)
            {
                return false;
            }

            double length = (b - a).Length;

            if (length <= 1E-12)
            {
                return false;
            }

            GeoVector2 way = (b - a) / length;
            return SlabBoxSpan(a, way, box, 0.0, 0.0, length, out enter, out leave);
        }

        /// <summary>Clips a line (or ray/segment) in the XY plane against an axis-aligned box grown by <paramref name="tolerance"/>.</summary>
        private static bool SlabBoxSpan(
            GeoPoint2 origin,
            GeoVector2 way,
            GeoAabb3 box,
            double tolerance,
            double low,
            double high,
            out double enter,
            out double leave
        )
        {
            enter = 0.0;
            leave = 0.0;

            for (int axis = 0; axis < 2; axis++)
            {
                double start = axis == 0 ? origin.X : origin.Y;
                double step = axis == 0 ? way.X : way.Y;
                double min = (axis == 0 ? box.Min.X : box.Min.Y) - tolerance;
                double max = (axis == 0 ? box.Max.X : box.Max.Y) + tolerance;

                if (Math.Abs(step) < 1E-12)
                {
                    if (start < min || start > max)
                    {
                        return false;
                    }

                    continue;
                }

                double t1 = (min - start) / step;
                double t2 = (max - start) / step;
                low = Math.Max(low, Math.Min(t1, t2));
                high = Math.Min(high, Math.Max(t1, t2));
            }

            if (low > high)
            {
                return false;
            }

            enter = low;
            leave = high;
            return true;
        }

        private static void SegmentCrossing(
            GeoPoint2 a,
            GeoVector2 way,
            double length,
            GeoPoint2 p,
            GeoPoint2 q,
            List<double> found
        )
        {
            GeoVector2 other = q - p;
            double across = Cross(way, other);

            if (Math.Abs(across) <= 1E-12 * Math.Max(1.0, other.Length))
            {
                return;
            }

            double t = Cross(p - a, other) / across;
            double u = Cross(p - a, way) / across;

            // The ends of both count, as AutoCAD 2021 breaks at a line that only touches with its end (a thousand-millionth either way for the rounding).
            if (t >= -1E-9 && t <= length + 1E-9 && u >= -1E-9 && u <= 1.0 + 1E-9)
            {
                found.Add(Math.Max(0.0, Math.Min(length, t)));
            }
        }

        private static void CircleCrossing(
            GeoPoint2 a,
            GeoVector2 way,
            double length,
            GeoPoint2 center,
            double radius,
            double start,
            double sweep,
            List<double> found
        )
        {
            GeoVector2 from = a - center;
            double b = from.X * way.X + from.Y * way.Y;
            double c = from.X * from.X + from.Y * from.Y - radius * radius;
            double d = b * b - c;

            if (d < -1E-9 * Math.Max(1.0, radius * radius))
            {
                return;
            }

            double root = d > 0.0 ? Math.Sqrt(d) : 0.0;

            foreach (double t in root == 0.0 ? new[] { -b } : new[] { -b - root, -b + root })
            {
                if (t < -1E-9 || t > length + 1E-9)
                {
                    continue;
                }

                double clamped = Math.Max(0.0, Math.Min(length, t));
                GeoPoint2 at = a + way * clamped;
                double off = Turned(Math.Atan2(at.Y - center.Y, at.X - center.X) - start);

                if (sweep >= 2.0 * Math.PI - 1E-9 || off <= sweep + 1E-9 || 2.0 * Math.PI - off <= 1E-9)
                {
                    found.Add(clamped);
                }
            }
        }

        private static double SegmentDistance(GeoPoint2 a, GeoPoint2 b, GeoPoint2 p)
        {
            GeoVector2 way = b - a;
            double length2 = way.X * way.X + way.Y * way.Y;
            double t =
                length2 <= 0.0 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((p - a).X * way.X + (p - a).Y * way.Y) / length2));
            return (p - (a + way * t)).Length;
        }

        /// <summary>Returns the remaining intervals in [0, <paramref name="span"/>] after subtracting sorted, merged gaps.</summary>
        private static List<KeyValuePair<double, double>> SubtractGaps(
            double span,
            List<KeyValuePair<double, double>> gaps
        )
        {
            gaps.Sort((x, y) => x.Key != y.Key ? x.Key.CompareTo(y.Key) : x.Value.CompareTo(y.Value));
            var pieces = new List<KeyValuePair<double, double>>();
            double from = 0.0;

            foreach (KeyValuePair<double, double> gap in gaps)
            {
                if (gap.Key > from)
                {
                    pieces.Add(new KeyValuePair<double, double>(from, Math.Min(gap.Key, span)));
                }

                from = Math.Max(from, gap.Value);
            }

            if (from < span)
            {
                pieces.Add(new KeyValuePair<double, double>(from, span));
            }

            return pieces;
        }

        /// <summary>Replaces a line of a picture by the pieces of it the gaps (distances from its start) leave, each with its look.</summary>
        private static void Cut(DxfBlockTableRecord picture, DxfLine line, List<KeyValuePair<double, double>> gaps)
        {
            double length = line.StartPoint.DistanceTo(line.EndPoint);

            if (length <= 1E-12)
            {
                return;
            }

            List<KeyValuePair<double, double>> pieces = SubtractGaps(length, gaps);

            GeoVector3 way = line.StartPoint.GetVectorTo(line.EndPoint).Multiply(1.0 / length);

            foreach (KeyValuePair<double, double> piece in pieces)
            {
                if (piece.Value - piece.Key <= 1E-9)
                {
                    continue;
                }

                var part = new DxfLine(
                    line.StartPoint.Add(way.Multiply(piece.Key)),
                    line.StartPoint.Add(way.Multiply(piece.Value))
                )
                {
                    Layer = line.Layer,
                    Color = line.Color,
                    Linetype = line.Linetype,
                    LineWeight = line.LineWeight,
                };
                picture.AppendEntity(part);
            }

            line.Erase();
        }
    }
}
