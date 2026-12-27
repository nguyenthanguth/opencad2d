using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>MIRROR's texts and multileaders: kept readable with MIRRTEXT 0, mirrored in their plane with 1, as AutoCAD 2021 leaves them.</summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// How MIRROR moves each kind of object across a line, under the drawing's MIRRTEXT and the session's MIRRHATCH: the
        /// function <see cref="CadEdits.Transform"/> asks of each object it moves, null for an object that is mirrored as it is.
        /// A hatch is mirrored whole only under MIRRHATCH 1, a dimension and a multileader keep their plane, an INSERT and a
        /// TOLERANCE keep their words readable, and any other object is kept readable under MIRRTEXT 0 or mirrored in its plane
        /// under 1.
        /// </summary>
        internal static Func<DxfEntity, ReadableMirror> MirrorReadable(CadCommandSession session, GeoTransform3 mirror)
        {
            CadDocument document = session.Document;
            Tolerance tolerance = session.Tolerance;
            bool mirrtext = document.Database.Mirrtext;
            bool mirrhatch =
                ReadDrawingIntVariable(
                    document.Database,
                    "MIRRHATCH",
                    0,
                    session.Remembered.TryGetValue("mirrhatch", out double kept) && kept >= 0.5 ? 1 : 0,
                    0,
                    1
                ) != 0;
            return entity =>
                entity is DxfHatch ? ReadableHatch(mirror, mirrhatch)
                : entity is DxfDimension dimension ? ReadableDimension(dimension, mirror, tolerance)
                : entity is DxfMLeader mleader ? MLeaderMirror(document, mleader, mirror, mirrtext, tolerance)
                : entity is DxfBlockReference insert ? InsertMirror(document, insert, mirror, mirrtext, tolerance)
                : entity is DxfTolerance ? (mirrtext ? null : ReadableTolerance(mirror))
                : mirrtext ? (InPlane(entity, mirror, tolerance) ?? InOwnPlane(entity, mirror))
                : Readable(document, entity, mirror, tolerance);
        }

        // What the readable picture of one object costs a cursor move, in that of a TEXT (about 0.05 ms): 3 for an MTEXT, 5 for
        // an INSERT with attributes, 10 for a dimension or a multileader, whose picture is drawn anew; and the most drawn so.
        private static int ReadableCost(DxfEntity entity) =>
            entity is DxfDimension || entity is DxfMLeader ? 10
            : entity is DxfBlockReference ? 5
            : entity is DxfMText ? 3
            : 1;

        private const int ReadablePreviewLimit = 200;

        /// <summary>
        /// The preview of MIRROR, from the first point of its line to the cursor. With MIRRTEXT 0 the objects that hold words are
        /// drawn as the command will make them, readable, and the rest mirrored as they are. Where they are more than a cursor
        /// move can draw so within a frame, as 200 texts or 20 dimensions, all are mirrored as they are, as AutoCAD 2021 leaves
        /// out what drags too slowly.
        /// </summary>
        private static CadPreview MirrorPreview(CadCommandContext c, GeoPoint2 first)
        {
            GeoTransform3 Across(CadInput input) => CadEdits.MirrorAcross(first, input.Point, c.Session.Tolerance);

            Affine2? Move(CadInput input) =>
                Across(input) is GeoTransform3 across ? CadPreview.Flat(across) : (Affine2?)null;

            var plain = new List<string>();
            var words = new List<string>();
            int cost = 0;

            foreach (string handle in c.Selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);
                bool held =
                    entity is DxfDBText
                    || entity is DxfMText
                    || entity is DxfDimension
                    || entity is DxfMLeader
                    || entity is DxfTolerance
                    || (entity is DxfBlockReference insert && insert.Attributes().Count > 0);
                if (held && !c.Database.Mirrtext)
                {
                    words.Add(handle);
                    cost += ReadableCost(entity);
                }
                else
                {
                    plain.Add(handle);
                }
            }

            if (cost > ReadablePreviewLimit)
            {
                plain.AddRange(words);
                words.Clear();
            }

            return words.Count == 0
                ? CadPreview.MovingOne(c, plain, Move, true)
                : CadPreview.Mirroring(c, plain, words, Move, Across);
        }

        /// <summary>
        /// Writes the words of a mirrored block exploded as MIRROR writes them under MIRRTEXT, as AutoCAD 2021's EXPLODE does:
        /// their normal up the Z axis, readable with 0, backwards with 1. A block placed at (100, 50) scaled -1 by 1 with a
        /// middle centred text at (10, 0) gives one at (90, 50), readable or written backwards.
        /// <para>With 1 the words are taken from the same INSERT not mirrored and then mirrored, not from the pieces: the
        /// library keeps words held by the right, the middle or both ends readable, and every word it measures in fonts.</para>
        /// </summary>
        private static void TurnExplodedWords(
            CadCommandSession session,
            DxfBlockReference insert,
            IReadOnlyList<DxfEntity> pieces
        )
        {
            GeoVector3 scale = insert.ScaleFactors;

            if (scale.X * scale.Y >= 0.0 || !Flat(insert.Normal, session.Tolerance))
            {
                return;
            }

            if (session.Document.Database.Mirrtext)
            {
                MirrorExplodedWords(session, insert, pieces);
                return;
            }

            // The piece mirrored back across the upright through the origin, then mirrored as MIRROR mirrors it.
            var mirror = GeoTransform3.Mirror(new GeoPlane3(GeoPoint3.Origin, new GeoVector3(1.0, 0.0, 0.0)));
            Func<DxfEntity, ReadableMirror> readable = MirrorReadable(session, mirror);

            foreach (DxfDBText text in pieces.OfType<DxfDBText>())
            {
                if (!CadMTextEdit.FacesDown(text.Normal))
                {
                    continue;
                }

                GeoPoint3 position = mirror.Transform(text.Position);
                GeoPoint3 alignment = mirror.Transform(text.AlignmentPoint);
                double rotation = text.Rotation;
                text.Normal = new GeoVector3(0.0, 0.0, 1.0);
                text.Rotation = rotation;
                text.Position = position;

                if (!text.IsDefaultAlignment)
                {
                    text.AlignmentPoint = alignment;
                }

                ReadableMirror how = readable(text);

                if (how == null)
                {
                    text.TransformBy(mirror);
                    continue;
                }

                text.TransformBy(how.Transform);
                how.Finish(text);
            }
        }

        /// <summary>
        /// Gives each word of a mirrored INSERT exploded the place MIRROR with MIRRTEXT 1 gives the word of the INSERT
        /// scaled alike along both of its axes, mirrored across the insert's own upright: "AB g" held by its right at (10, 30)
        /// in a block placed at (100, 500) scaled -1 by 1 stands held at (90, 530), written backwards from there, its first
        /// point at (99.17, 530) in txt.shx 2.5 high. An MTEXT is mirrored the same way, its normal turned down the Z axis, and an
        /// attribute definition is placed by its tag.
        /// </summary>
        private static void MirrorExplodedWords(
            CadCommandSession session,
            DxfBlockReference insert,
            IReadOnlyList<DxfEntity> pieces
        )
        {
            var upright = (DxfBlockReference)insert.Clone();
            GeoVector3 scale = insert.ScaleFactors;
            upright.ScaleFactors = new GeoVector3(-scale.X, scale.Y, scale.Z);
            List<DxfEntity> plain = CadDefinitionWords
                .PlacedByTags(session.Document, upright, upright.Explode())
                .Where(e => e is DxfDBText || e is DxfMText)
                .ToList();
            List<DxfEntity> words = pieces.Where(e => e is DxfDBText || e is DxfMText).ToList();

            if (plain.Count != words.Count)
            {
                return;
            }

            var across = new GeoVector3(Math.Cos(insert.Rotation), Math.Sin(insert.Rotation), 0.0);
            var mirror = GeoTransform3.Mirror(new GeoPlane3(insert.Position, across));

            Func<DxfEntity, ReadableMirror> mirrored = MirrorReadable(session, mirror);

            for (int i = 0; i < words.Count; i++)
            {
                if (words[i] is DxfDBText text && plain[i] is DxfDBText held)
                {
                    TextState was = TextState.Of(held);
                    was.Mirrored(text, mirror, was.Normal);
                }
                else if (
                    words[i] is DxfMText lines
                    && plain[i] is DxfMText kept
                    && mirrored(kept) is ReadableMirror how
                )
                {
                    kept.TransformBy(how.Transform);
                    how.Finish(kept);
                    lines.Normal = kept.Normal;
                    lines.Location = kept.Location;
                    lines.Direction = kept.Direction;
                    lines.Attachment = kept.Attachment;
                }
            }
        }

        /// <summary>
        /// How MIRROR with MIRRTEXT 0 moves an object so that its words stay readable, as AutoCAD 2021 moves them (probed in its
        /// console): a TEXT or attribute definition, an MTEXT, and the attributes of an INSERT; null for any other object, which
        /// is mirrored. The words keep reading within the half of the circle they read in before, the half from just past
        /// -90 degrees to 90 or from just past 90 to 270: "ABC" turned 30 degrees and mirrored across an upright reads at 330,
        /// and across a level line at 330 too; turned 120 and mirrored across an upright, at 240. To do so the object is turned
        /// over in its own plane before the mirror, across its upright where the mirror would reverse it, else across its
        /// baseline: a TEXT about the middle of the ink of its words as <see cref="Middle"/> finds it (of its two points where
        /// it is aligned or fitted), or about the middle of its height, the copy then written turned from nought to a whole turn; an MTEXT about its point, its attachment then turned over too, left for right or top for
        /// bottom. A text whose plane is not the drawing's is mirrored as it is.
        /// </summary>
        private static ReadableMirror Readable(
            CadDocument document,
            DxfEntity entity,
            GeoTransform3 mirror,
            Tolerance tolerance
        )
        {
            switch (entity)
            {
                case DxfDBText text:
                    GeoTransform3 flip = TextFlip(document, text, mirror, tolerance);

                    if (flip == null)
                    {
                        return null;
                    }

                    // Copied as it is, then put where the turn-over and the mirror take it, so that its turn is written from
                    // nought to a whole turn and its width as it was, as AutoCAD writes them.
                    TextState was = TextState.Of(text);
                    GeoTransform3 moved = mirror.Multiply(flip);
                    return new ReadableMirror(GeoTransform3.Identity, null, then: m => was.Moved((DxfDBText)m, moved));
                case DxfMText text:
                    return MTextFlip(text, mirror, tolerance);
                case DxfBlockReference insert:
                    var states = new List<KeyValuePair<TextState, GeoTransform3>>();
                    bool any = false;

                    var lines = new Dictionary<int, KeyValuePair<DxfMText, ReadableMirror>>();

                    foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                    {
                        // One of several lines is mirrored as an MTEXT is, the attribute then placed by its MTEXT.
                        if (attribute.IsMTextAttribute)
                        {
                            DxfMText words = attribute.MTextAttribute;
                            ReadableMirror how = MTextFlip(words, mirror, tolerance, eitherSide: true);

                            if (how != null)
                            {
                                lines.Add(states.Count, new KeyValuePair<DxfMText, ReadableMirror>(words, how));
                                states.Add(default);
                                any = true;
                                continue;
                            }
                        }

                        // TextFlip leaves an attribute of a tilted plane; one down the Z axis, of an INSERT scaled -1 by 1,
                        // is turned over as AutoCAD 2021 turns it, its normal kept.
                        GeoTransform3 over = TextFlip(document, attribute, mirror, tolerance);
                        states.Add(
                            over == null
                                ? default
                                : new KeyValuePair<TextState, GeoTransform3>(
                                    TextState.Of(attribute),
                                    mirror.Multiply(over)
                                )
                        );
                        any |= over != null;
                    }

                    // The library turns the attributes of a mirrored INSERT over itself where it measures them: each one turned
                    // over here is put where the turn-over and the mirror take it from what it was.
                    return !any ? null : new ReadableMirror(mirror, null, then: moved =>
                        {
                            int i = 0;

                            foreach (
                                DxfAttributeReference attribute in new List<DxfAttributeReference>(
                                    ((DxfBlockReference)moved).AttributeCollection
                                )
                            )
                            {
                                if (i < states.Count && states[i].Key != null)
                                {
                                    states[i].Key.Turned(attribute, states[i].Value);
                                }
                                else if (lines.TryGetValue(i, out KeyValuePair<DxfMText, ReadableMirror> several))
                                {
                                    DxfMText words = several.Key;
                                    words.TransformBy(several.Value.Transform);
                                    several.Value.Finish(words);
                                    attribute.Normal = words.Normal;
                                    attribute.MTextAttribute = words;
                                    attribute.UpdateMTextAttribute();
                                }

                                i++;
                            }
                        });
                default:
                    return null;
            }
        }

        /// <summary>
        /// How MIRROR moves a dimension, under MIRRTEXT 0 or 1, as AutoCAD 2021 moves one (probed in its console): its points
        /// mirrored, its plane kept the drawing's rather than turned over, and its picture drawn anew, so that its words read
        /// as before. A linear dimension along x mirrored across an upright then runs at 180 degrees, its normal still (0, 0, 1).
        /// Null for one whose plane is not the drawing's, which is mirrored as it is.
        /// </summary>
        private static ReadableMirror ReadableDimension(
            DxfDimension dimension,
            GeoTransform3 mirror,
            Tolerance tolerance
        ) =>
            Flat(dimension.Normal, tolerance)
                ? new ReadableMirror(
                    mirror,
                    null,
                    true,
                    keepHorizontal: dimension.HorizontalRotation,
                    tolerance: tolerance
                )
                : null;

        /// <summary>
        /// How MIRROR with MIRRTEXT 0 moves a TOLERANCE, as AutoCAD 2021 moves one (probed in its console, GHTOL4): its point and
        /// direction mirrored, its normal kept rather than turned over, so that its words read: the frame at (10, 20) along
        /// (0.6, 0.8) mirrored across the y axis stands at (-10, 20) along (-0.6, 0.8), its normal still (0, 0, 1). With
        /// MIRRTEXT 1 it is mirrored as TransformBy mirrors it, turned over.
        /// </summary>
        private static ReadableMirror ReadableTolerance(GeoTransform3 mirror) =>
            new ReadableMirror(mirror, null, then: moved =>
            {
                var frame = (DxfTolerance)moved;
                frame.Normal = frame.Normal.Negate();
            });

        /// <summary>
        /// How MIRROR moves a hatch under MIRRHATCH, as AutoCAD 2021 moves one (probed in its console, mirror-6 GHM6): its loops and
        /// seed points reflected in its plane, its normal kept. At 0, AutoCAD's default, the pattern is not mirrored: the lines of
        /// the pattern, in the record and in the contexts of its scales, stay as they were (the direction of the pattern of a
        /// context is reflected all the same), as the hatch's own <c>TransformBy</c> leaves them. At 1 the lines are reflected
        /// with the rest, as <c>TransformBy(transform, true)</c> reflects them.
        /// </summary>
        private static ReadableMirror ReadableHatch(GeoTransform3 mirror, bool mirrorPattern) =>
            mirrorPattern ? new ReadableMirror(mirror, null, mirrorsPattern: true) : null;

        /// <summary>
        /// How MIRROR with MIRRTEXT 1 mirrors a TEXT or attribute definition, or the attributes of an INSERT, as AutoCAD 2021
        /// mirrors them (probed in its console, mirror-mleader GHMM1): in their plane, their normal still the drawing's, their
        /// points mirrored, turned to their mirrored upright less a quarter turn, and written backwards, or forwards again
        /// (flag 2 of 71 turned; 4 left as it is). "ABC" at the origin mirrored across x = 100 stands at (200, 0) turned
        /// nought, backwards; turned 30 degrees, at 330; mirrored across y = 100, at (0, 200) turned 180, backwards, not upside
        /// down. Null for any other object, and for a text whose plane is not the drawing's, which is mirrored as it is.
        /// </summary>
        private static ReadableMirror InPlane(DxfEntity entity, GeoTransform3 mirror, Tolerance tolerance)
        {
            switch (entity)
            {
                case DxfDBText text:
                    if (!Flat(text.Normal, tolerance) && !CadMTextEdit.FacesDown(text.Normal))
                    {
                        return null;
                    }

                    // Copied as it is, then put in place, so that its normal is never written turned over.
                    TextState was = TextState.Of(text);
                    return new ReadableMirror(GeoTransform3.Identity, null, then: moved =>
                        was.Mirrored((DxfDBText)moved, mirror, ((DxfDBText)moved).Normal)
                    );
                case DxfBlockReference insert:
                    var states = new List<TextState>();

                    // An attribute upside down, its normal down the Z axis, as one of an INSERT already mirrored, keeps it: mirrored in
                    // its plane as one up the axis is (mirror-insert GHMI1, the INSERT scaled -1 by 1 mirrored across x = 100).
                    foreach (DxfAttributeReference attribute in insert.AttributeCollection)
                    {
                        states.Add(
                            Flat(attribute.Normal, tolerance) || Flat(attribute.Normal.Negate(), tolerance)
                                ? TextState.Of(attribute)
                                : null
                        );
                    }

                    if (states.TrueForAll(s => s == null))
                    {
                        return null;
                    }

                    return new ReadableMirror(mirror, null, then: moved =>
                    {
                        int i = 0;

                        foreach (
                            DxfAttributeReference attribute in new List<DxfAttributeReference>(
                                ((DxfBlockReference)moved).AttributeCollection
                            )
                        )
                        {
                            if (i < states.Count && states[i] != null)
                            {
                                // Mirrored with its INSERT, its normal turned over: put back as it goes in place.
                                states[i].Mirrored(attribute, mirror, states[i].Normal);
                            }

                            i++;
                        }
                    });
                default:
                    return null;
            }
        }

        /// <summary>
        /// How MIRROR moves a multileader, under MIRRTEXT 0 or 1, as AutoCAD 2021 moves one (probed in its console,
        /// mirror-mleader GHMM1 and GHMM3): mirrored, then its plane, words and base point put as AutoCAD's MIRROR puts them
        /// (<see cref="DxfMLeader.FinishMirror"/>), its words measured as the display lays them out. Null for one whose plane is
        /// not the drawing's, which is mirrored as it is.
        /// </summary>
        private static ReadableMirror MLeaderMirror(
            CadDocument document,
            DxfMLeader mleader,
            GeoTransform3 mirror,
            bool mirrtext,
            Tolerance tolerance
        )
        {
            if (!Flat(mleader.Normal, tolerance))
            {
                return null;
            }

            var source = (DxfMLeader)mleader.Clone();
            double width = 0.0;
            double height = 0.0;
            DxfMText words = mleader.ContentType == DxfContentType.MTextContent ? mleader.MText : null;

            if (words != null)
            {
                CadMTextLayout layout = document.LayoutOf(words);
                width = layout.ActualWidth;
                height = layout.ActualHeight;
            }

            return new ReadableMirror(mirror, null, then: moved =>
                ((DxfMLeader)moved).FinishMirror(source, mirror, mirrtext, width, height)
            );
        }

        /// <summary>
        /// How MIRROR moves an INSERT, under MIRRTEXT 0 or 1, as AutoCAD 2021 moves one (probed in its console, mirror-insert
        /// GHMI1): its attributes as <see cref="Readable(CadDocument, DxfEntity, GeoTransform3, Tolerance)"/> or
        /// <see cref="InPlane"/> leave them, and the INSERT written with its
        /// x factor turned the other way rather than its y, turned to its mirrored y axis less a quarter turn. One turned nought
        /// mirrored across a level line is written x factor -1 turned 180 degrees; across an upright, -1 turned nought; one
        /// scaled 2 by 3, -2 by 3. A MINSERT is written so too, its columns spaced the other way (mirror-3 GHM3B); an annotative
        /// one so in its record and in each of its contexts. An INSERT whose plane
        /// is not the drawing's is mirrored as it is.
        /// </summary>
        private static ReadableMirror InsertMirror(
            CadDocument document,
            DxfBlockReference insert,
            GeoTransform3 mirror,
            bool mirrtext,
            Tolerance tolerance
        )
        {
            ReadableMirror attributes = mirrtext
                ? InPlane(insert, mirror, tolerance)
                : Readable(document, insert, mirror, tolerance);

            if (!Flat(insert.Normal, tolerance))
            {
                return attributes;
            }

            DxfBlockReference.MirrorSource before = insert.BeforeMirror();
            return new ReadableMirror(attributes?.Transform ?? mirror, null, then: moved =>
            {
                attributes?.Finish(moved);
                ((DxfBlockReference)moved).FinishMirror(before, mirror);
            });
        }

        /// <summary>
        /// How MIRROR with MIRRTEXT 1 moves an MTEXT, and a TEXT that <see cref="InPlane"/> leaves (one whose plane is not the
        /// drawing's), as AutoCAD 2021's MIRROR leaves an MTEXT (probed in its console, mirror-8): mirrored in the plane it
        /// lies in too, so that the words are the reflection of the box and not kept readable, as the entity's own
        /// <c>TransformBy</c> would keep them. An MTEXT along x at (100, 10) mirrored across y = 100 stands at (100, 190) with
        /// the normal (0, 0, -1) and reads along (1, 0, 0), written with no direction. Null for any other object.
        /// </summary>
        private static ReadableMirror InOwnPlane(DxfEntity entity, GeoTransform3 mirror)
        {
            switch (entity)
            {
                case DxfDBText text:
                    return new ReadableMirror(
                        mirror.Multiply(GeoTransform3.Mirror(new GeoPlane3(text.Position, text.Normal))),
                        null
                    );
                case DxfMText mtext:
                    return new ReadableMirror(
                        mirror.Multiply(GeoTransform3.Mirror(new GeoPlane3(mtext.Location, mtext.Normal))),
                        null
                    );
                default:
                    return null;
            }
        }

        /// <summary>The turn-over of a TEXT, attribute or definition in its own plane before the mirror; null where its plane is not the drawing's, seen from above or below.</summary>
        private static GeoTransform3 TextFlip(
            CadDocument document,
            DxfDBText text,
            GeoTransform3 mirror,
            Tolerance tolerance
        )
        {
            bool down = CadMTextEdit.FacesDown(text.Normal);

            if (!down && !Flat(text.Normal, tolerance))
            {
                return null;
            }

            // The turn of one seen from below is measured from the negative X axis, clockwise.
            double turn = text.Rotation;
            double side = down ? -1.0 : 1.0;
            var along = new GeoVector3(side * Math.Cos(turn), Math.Sin(turn), 0.0);
            var up = new GeoVector3(-side * Math.Sin(turn), Math.Cos(turn), 0.0);
            bool vertical = document.IsVerticalShxText(text);

            if (AcrossUpright(along, mirror, tolerance, down))
            {
                return GeoTransform3.Mirror(new GeoPlane3(Middle(document, text, along, vertical), along));
            }

            // Across the middle of the ink of its words, where the display's fonts read their letters, as AutoCAD 2021 turns it
            // over (mirror-insert GHMI1): "Q1" of arial.ttf 1.5 high, whose Q reaches below the baseline, about a line 0.705 above
            // it, not 0.75; else across the middle of its height. Measured from the text's baseline, which for aligned texts lies
            // offset from AlignmentPoint rather than Position. Middle justification (TextMid with TextBase) places AlignmentPoint
            // directly at the middle of the ink box rather than Height / 2. Vertical SHX styles ignore VerticalMode and justify
            // along local Y (HorizontalMode 0 top, 1/4 middle, 2 bottom).
            GeoPoint3 center;

            if (vertical)
            {
                DxfTextHorizontalMode mode = text.HorizontalMode;

                if (!document.TextInkHeight(text, out double bottom, out double top))
                {
                    bottom = -text.Height;
                    top = 0.0;
                }

                bool unrealigned =
                    !text.IsDefaultAlignment
                    && mode != DxfTextHorizontalMode.TextAlign
                    && mode != DxfTextHorizontalMode.TextFit
                    && text.Position.IsEqualTo(GeoPoint3.Origin, tolerance)
                    && !text.AlignmentPoint.IsEqualTo(GeoPoint3.Origin, tolerance);

                if (!unrealigned)
                {
                    center = text.Position.Add(up.Multiply((bottom + top) / 2.0));
                }
                else
                {
                    GeoPoint3 anchor = text.AlignmentPoint;
                    center =
                        mode == DxfTextHorizontalMode.TextCenter || mode == DxfTextHorizontalMode.TextMid ? anchor
                        : mode == DxfTextHorizontalMode.TextRight ? anchor.Add(up.Multiply((top - bottom) / 2.0))
                        : anchor.Add(up.Multiply((bottom + top) / 2.0));
                }
            }
            else if (
                text.HorizontalMode == DxfTextHorizontalMode.TextMid
                && text.VerticalMode == DxfTextVerticalMode.TextBase
            )
            {
                center = text.AlignmentPoint;
            }
            else
            {
                GeoPoint3 at = BaselineOf(document, text, up);
                double middle = document.TextInkHeight(text, out double bottom, out double top)
                    ? (bottom + top) / 2.0
                    : text.Height / 2.0;

                // Words written upside down hang below their baseline.
                middle = text.IsMirroredInY ? -middle : middle;
                center = at.Add(up.Multiply(middle));
            }

            return GeoTransform3.Mirror(new GeoPlane3(center, up));
        }

        /// <summary>A point on a single-line text's baseline, accounting for vertical and horizontal justification.</summary>
        private static GeoPoint3 BaselineOf(CadDocument document, DxfDBText text, GeoVector3 up)
        {
            DxfTextHorizontalMode horizontal = text.HorizontalMode;

            if (
                text.IsDefaultAlignment
                || horizontal == DxfTextHorizontalMode.TextAlign
                || horizontal == DxfTextHorizontalMode.TextFit
            )
            {
                return text.Position;
            }

            GeoPoint3 anchor = text.AlignmentPoint;

            switch (text.VerticalMode)
            {
                case DxfTextVerticalMode.TextTop:
                    return anchor.Add(up.Multiply(-text.Height));
                case DxfTextVerticalMode.TextVerticalMid:
                    return anchor.Add(up.Multiply(-text.Height / 2.0));
                case DxfTextVerticalMode.TextBottom:
                    // The first point lies on the baseline where the words have been placed: above the anchor by less
                    // than their height. One never placed (the anchor itself, or nothing) is not asked.
                    double above = (text.Position - anchor).DotProduct(up);

                    if (above > Tolerance.Default.EqualPoint && above < text.Height)
                    {
                        return anchor.Add(up.Multiply(above));
                    }

                    TextFrame frame = FrameOf(document, text);
                    double descent = frame != null && frame.Descent > 0.0 ? frame.Descent : text.Height / 3.0;
                    return anchor.Add(up.Multiply(descent));
                default:
                    return anchor;
            }
        }

        /// <summary>
        /// The middle of a text's words along its baseline, which a turn-over across its upright keeps, as AutoCAD 2021 keeps it
        /// (probed in its console, mirror-mleader GHMM1 and GHMM2): of its two points where it is aligned or fitted, whatever its vertical mode, as AutoCAD
        /// keeps the one the mirror of the other; its point where it is in the middle; on the right of its baseline, the middle
        /// from where its words start to its point; else the middle of the ink of its words, where the display's fonts read
        /// their letters, so that the ink of the copy is the mirror of the ink: "ABC" of txt.shx 2.5 high at the origin, inked
        /// to 6.667, mirrored across x = 100 starts at 193.333. Where the letters are not read, the middle of the words as the
        /// display measures them about the point it places them by.
        /// </summary>
        private static GeoPoint3 Middle(CadDocument document, DxfDBText text, GeoVector3 along, bool vertical)
        {
            DxfTextHorizontalMode mode = text.HorizontalMode;

            if (vertical)
            {
                // AutoCAD 2021 keeps a vertical SHX text's column axis at its point across an upright flip, never shifting
                // by horizontal ink asymmetry (romans.shx "1" at x=20 mirrored across x=40 stays at x=60).
                return
                    text.IsDefaultAlignment
                    || (
                        (mode == DxfTextHorizontalMode.TextAlign || mode == DxfTextHorizontalMode.TextFit)
                        && text.VerticalMode == DxfTextVerticalMode.TextBase
                    )
                    ? text.Position
                    : text.AlignmentPoint;
            }

            if (mode == DxfTextHorizontalMode.TextAlign || mode == DxfTextHorizontalMode.TextFit)
            {
                GeoPoint3 first = text.Position;
                GeoPoint3 second = text.AlignmentPoint;
                return new GeoPoint3(
                    (first.X + second.X) / 2.0,
                    (first.Y + second.Y) / 2.0,
                    (first.Z + second.Z) / 2.0
                );
            }

            GeoPoint3 at = text.IsDefaultAlignment ? text.Position : text.AlignmentPoint;

            // Words written backwards run from their point against the baseline.
            GeoVector3 run = text.IsMirroredInX ? along.Negate() : along;

            if (
                mode != DxfTextHorizontalMode.TextMid
                && document.TextInk(text, out double start, out double left, out double right)
            )
            {
                bool box = mode == DxfTextHorizontalMode.TextRight && text.VerticalMode == DxfTextVerticalMode.TextBase;
                return at.Add(run.Multiply(box ? start / 2.0 : (left + right) / 2.0));
            }

            double width = document.TextWidth(text);
            double from =
                mode == DxfTextHorizontalMode.TextCenter || mode == DxfTextHorizontalMode.TextMid ? 0.0
                : mode == DxfTextHorizontalMode.TextRight ? -width / 2.0
                : width / 2.0;
            return at.Add(run.Multiply(from));
        }

        /// <summary>
        /// The turn-over of an MTEXT about its point, with its attachment turned over as it is; null where its plane is not the
        /// drawing's. With <paramref name="eitherSide"/> one seen from below, the MTEXT of an attribute down the Z axis, is
        /// turned over too.
        /// </summary>
        private static ReadableMirror MTextFlip(
            DxfMText text,
            GeoTransform3 mirror,
            Tolerance tolerance,
            bool eitherSide = false
        )
        {
            bool down = eitherSide && CadMTextEdit.FacesDown(text.Normal);

            if (!down && !Flat(text.Normal, tolerance))
            {
                return null;
            }

            GeoVector3 along = text.ReadingDirection;
            along = new GeoVector3(along.X, along.Y, 0.0);

            if (!(along.Length > tolerance.EqualVector))
            {
                return null;
            }

            along = along.Normalize();
            var up = new GeoVector3(-along.Y, along.X, 0.0);
            bool upright = AcrossUpright(along, mirror, tolerance, down);
            int at = (int)text.Attachment;
            DxfAttachmentPoint? attachment = null;

            if (at >= 1 && at <= 9)
            {
                int column = (at - 1) % 3;
                int row = (at - 1) / 3;
                attachment = (DxfAttachmentPoint)(upright ? row * 3 + (2 - column) + 1 : (2 - row) * 3 + column + 1);
            }

            GeoTransform3 flip = GeoTransform3.Mirror(new GeoPlane3(text.Location, upright ? along : up));
            return new ReadableMirror(mirror.Multiply(flip), attachment);
        }

        /// <summary>
        /// Whether the turn-over is across the text's upright, reversing its baseline: where its baseline mirrored and reversed
        /// reads in the half of the circle it reads in now; else it is across its baseline. A text seen from below halves the
        /// circle the other way at the upright: AutoCAD 2021 mirrors one reading straight up, its normal down the Z axis,
        /// across the line through (0, 0) and (100, 57) to read at 149.4 degrees, not at -30.6.
        /// </summary>
        private static bool AcrossUpright(GeoVector3 along, GeoTransform3 mirror, Tolerance tolerance, bool down)
        {
            GeoVector3 mirrored = mirror.Transform(along);
            double side = down ? -1.0 : 1.0;
            return RightHalf(new GeoVector3(along.X, side * along.Y, 0.0), tolerance)
                == RightHalf(new GeoVector3(-mirrored.X, -side * mirrored.Y, 0.0), tolerance);
        }

        /// <summary>
        /// Whether a direction reads in the right half of the circle, from just past -90 degrees to 90, as AutoCAD 2021 halves it:
        /// one straight up is in it, one straight down is not.
        /// </summary>
        private static bool RightHalf(GeoVector3 along, Tolerance tolerance) =>
            along.X > tolerance.EqualVector || (Math.Abs(along.X) <= tolerance.EqualVector && along.Y > 0.0);

        /// <summary>Whether a normal is the drawing's, up the Z axis, to the tolerance.</summary>
        private static bool Flat(GeoVector3 normal, Tolerance tolerance) =>
            Math.Abs(normal.X) <= tolerance.EqualVector
            && Math.Abs(normal.Y) <= tolerance.EqualVector
            && normal.Z > 0.0;

        /// <summary>What MIRROR does to one object it keeps readable or mirrors in its plane: the transformation, the attachment of an MTEXT, the transformation of each attribute of an INSERT after it, and what is put right after.</summary>
        internal sealed class ReadableMirror
        {
            private readonly DxfAttachmentPoint? _attachment;
            private readonly bool _upright;
            private readonly double? _keepHorizontal;
            private readonly Tolerance _tolerance;
            private readonly Action<DxfEntity> _then;

            public ReadableMirror(
                GeoTransform3 transform,
                DxfAttachmentPoint? attachment,
                bool upright = false,
                Action<DxfEntity> then = null,
                bool mirrorsPattern = false,
                double? keepHorizontal = null,
                Tolerance? tolerance = null
            )
            {
                Transform = transform;
                _attachment = attachment;
                _upright = upright;
                _keepHorizontal = keepHorizontal;
                _tolerance = tolerance ?? Tolerance.Default;
                _then = then;
                MirrorsPattern = mirrorsPattern;
            }

            /// <summary>Whether a hatch moved reflects the lines of its pattern too (MIRRHATCH 1).</summary>
            public bool MirrorsPattern { get; }

            /// <summary>The transformation the object is moved by.</summary>
            public GeoTransform3 Transform { get; }

            /// <summary>Whether <see cref="Finish"/> draws a dimension's picture anew, so that the picture of its copy need not be a copy of the original's.</summary>
            public bool RedrawsDimension => _upright;

            /// <summary>Whether <see cref="Finish"/> drew the picture of the dimension it finished; false before it, and for a dimension it could not draw.</summary>
            public bool Redrawn { get; private set; }

            /// <summary>
            /// Finishes the object once moved: an MTEXT's attachment set, a dimension's plane put back to the drawing's and its
            /// picture drawn anew, then whatever else is put right, the attributes of an INSERT among it.
            /// </summary>
            public void Finish(DxfEntity moved)
            {
                if (_upright && moved is DxfDimension dimension)
                {
                    UprightMirroredDimension(dimension);

                    if (_keepHorizontal.HasValue)
                    {
                        if (Math.Abs(_keepHorizontal.Value) <= _tolerance.EqualAngleRad)
                        {
                            dimension.ClearHorizontalRotation();
                        }
                        else
                        {
                            dimension.HorizontalRotation = _keepHorizontal.Value;
                        }
                    }

                    Redrawn = Redraw(dimension);
                }

                if (_attachment.HasValue && moved is DxfMText text)
                {
                    text.Attachment = _attachment.Value;
                }

                _then?.Invoke(moved);
            }
        }

        /// <summary>A TEXT, attribute or definition as it was before MIRROR moved it: its points, turn, lean and flags.</summary>
        private sealed class TextState
        {
            private GeoPoint3 _position;
            private GeoPoint3 _alignment;
            private bool _aligned;
            private double _rotation;
            private double _oblique;
            private bool _backward;
            private bool _upsideDown;

            /// <summary>Its normal, up or down the Z axis: (0, 0, 1) for one up, (0, 0, -1) for one down.</summary>
            public GeoVector3 Normal { get; private set; }

            public static TextState Of(DxfDBText text) =>
                new TextState
                {
                    Normal = new GeoVector3(0.0, 0.0, text.Normal.Z > 0.0 ? 1.0 : -1.0),
                    _position = text.Position,
                    _alignment = text.AlignmentPoint,
                    _aligned = !text.IsDefaultAlignment,
                    _rotation = text.Rotation,
                    _oblique = text.Oblique,
                    _backward = text.IsMirroredInX,
                    _upsideDown = text.IsMirroredInY,
                };

            /// <summary>
            /// Puts a copy of the text, still as it was, where a turn in the drawing's plane takes it, as MIRROR with MIRRTEXT 0
            /// leaves it: its points and its baseline turned with it.
            /// </summary>
            public void Moved(DxfDBText text, GeoTransform3 turn) =>
                Place(text, turn, TurnOf(turn), text.Normal, text.Oblique, text.IsMirroredInX, text.IsMirroredInY);

            /// <summary>
            /// Puts an attribute its INSERT has moved where <see cref="Moved"/> puts a copy still as it was: its normal, lean
            /// and flags as they were too.
            /// </summary>
            public void Turned(DxfDBText text, GeoTransform3 turn) =>
                Place(text, turn, TurnOf(turn), Normal, _oblique, _backward, _upsideDown);

            /// <summary>
            /// Puts a copy of the text, still as it was, where MIRROR with MIRRTEXT 1 leaves it (<see cref="InPlane"/>): its
            /// points the mirrored ones, turned to its mirrored upright less a quarter turn, its lean as it was, written backwards
            /// or forwards again.
            /// </summary>
            /// <param name="text">The text put in place.</param>
            /// <param name="mirror">The mirror.</param>
            /// <param name="normal">The normal it is written with.</param>
            public void Mirrored(DxfDBText text, GeoTransform3 mirror, GeoVector3 normal)
            {
                GeoVector3 up = new GeoVector3(-Math.Sin(_rotation), Math.Cos(_rotation), 0.0);

                // One down the Z axis is turned in the system of its plane, whose x axis runs against the world's.
                double flip = Normal.Z > 0.0 ? 1.0 : -1.0;
                up = mirror.Transform(new GeoVector3(flip * up.X, up.Y, 0.0));
                double turn = Math.Atan2(up.Y, flip * up.X) - (Math.PI / 2.0);
                Place(text, mirror, turn, normal, _oblique, !_backward, _upsideDown);
            }

            // Its turn after a turn in the drawing's plane: that of its baseline, turned with it.
            private double TurnOf(GeoTransform3 turn)
            {
                double flip = Normal.Z > 0.0 ? 1.0 : -1.0;
                GeoVector3 along = turn.Transform(new GeoVector3(flip * Math.Cos(_rotation), Math.Sin(_rotation), 0.0));
                return Math.Atan2(along.Y, flip * along.X);
            }

            /// <summary>
            /// Its plane, lean and flags, its points carried by a transformation and its turn, written from nought to a whole
            /// turn (one within a hair of nought or a whole turn written nought, as AutoCAD 2021 leaves it out), all in one
            /// call, which measures the words once.
            /// </summary>
            private void Place(
                DxfDBText text,
                GeoTransform3 transform,
                double turn,
                GeoVector3 normal,
                double oblique,
                bool backward,
                bool upsideDown
            )
            {
                turn %= 2.0 * Math.PI;
                turn = turn < 0.0 ? turn + (2.0 * Math.PI) : turn;
                text.SetPlacement(
                    normal,
                    turn <= 1E-12 || turn >= (2.0 * Math.PI) - 1E-12 ? 0.0 : turn,
                    oblique,
                    backward,
                    upsideDown,
                    transform.Transform(_position),
                    _aligned ? transform.Transform(_alignment) : (GeoPoint3?)null
                );
            }
        }
    }
}
