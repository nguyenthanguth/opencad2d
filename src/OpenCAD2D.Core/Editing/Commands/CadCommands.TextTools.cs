using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// SCALETEXT and JUSTIFYTEXT, as AutoCAD 2021's (their prompts and results probed in its console). SCALETEXT scales each
    /// TEXT, MTEXT and attribute selected about its own base point, the one the "Enter a base point option for scaling"
    /// names (Existing, the point the text is held by, or a point of its box: Left, Center, Middle, Right on the baseline and
    /// the middle, TL to BR on the corners of the box), to a new height, to the height of a text picked or by a scale
    /// factor: "HELLO" 5 high at (10, 10), 23.33 wide, taken to a height of 10 about Center stands at (-1.67, 10), its centre
    /// still on (21.67, 10). JUSTIFYTEXT changes the justification of each and keeps it where it stands: the same "HELLO"
    /// justified Right is held by (33.33, 10), the end of its baseline, and drawn where it was; JUSTIFYTEXT takes a TEXT's
    /// width from the fonts as AutoCAD does. SCALETEXT's box of a TEXT is the one the display draws it in; that of an MTEXT is its actual width and height laid out at its attachment point.
    /// </summary>
    internal static partial class CadCommands
    {
        // The options of both commands as AutoCAD lists them, each with where it holds a box: across (0 left, 1 centre,
        // 2 right) and level (0 baseline, 1 bottom, 2 middle, 3 top).
        private static readonly string[] ScaleTextBases =
        {
            "Existing",
            "Left",
            "Center",
            "Middle",
            "Right",
            "TL",
            "TC",
            "TR",
            "ML",
            "MC",
            "MR",
            "BL",
            "BC",
            "BR",
        };

        private static readonly string[] JustifyTextOptions =
        {
            "Left",
            "Align",
            "Fit",
            "Center",
            "Middle",
            "Right",
            "TL",
            "TC",
            "TR",
            "ML",
            "MC",
            "MR",
            "BL",
            "BC",
            "BR",
        };

        private static void AddTextToolsTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("SCALETEXT", ScaleText, true));
            registry.Add(new CadCommand("JUSTIFYTEXT", JustifyText, true));
            registry.Add(new CadCommand("TXT2MTXT", TextToMText, true));
        }

        /// <summary>Where an option holds a box: across (0 left, 1 centre, 2 right) and level (0 baseline, 1 bottom, 2 middle, 3 top).</summary>
        private static void TextHold(string option, out int across, out int level)
        {
            switch (option)
            {
                case "Left":
                    across = 0;
                    level = 0;
                    break;
                case "Center":
                    across = 1;
                    level = 0;
                    break;
                case "Right":
                case "Align":
                case "Fit":
                    across = 2;
                    level = 0;
                    break;
                case "Middle":
                    across = 1;
                    level = 2;
                    break;
                default:
                    // TL to BR: the first letter the level (T, M, B), the second the side (L, C, R).
                    level =
                        option[0] == 'T' ? 3
                        : option[0] == 'M' ? 2
                        : 1;
                    across =
                        option[1] == 'L' ? 0
                        : option[1] == 'C' ? 1
                        : 2;
                    break;
            }
        }

        /// <summary>
        /// The box of a text on the page: where its baseline starts (the bottom left corner for an MTEXT), the way along it and
        /// the way up, how wide and high it is and how far the letters reach below the baseline.
        /// </summary>
        private sealed class TextFrame
        {
            public double StartX { get; set; }

            public double StartY { get; set; }

            public double AlongX { get; set; }

            public double AlongY { get; set; }

            public double Width { get; set; }

            public double Height { get; set; }

            public double Descent { get; set; }

            /// <summary>Whether the way up is to the right of the way along, as of words mirrored in the plan.</summary>
            public bool Below { get; set; }

            /// <summary>The point of the box an option holds: across 0, 1, 2 of its width, level 0 the baseline, 1 the bottom, 2 the middle, 3 the top.</summary>
            public GeoPoint2 At(int across, int level)
            {
                double x = Width * across / 2.0;
                double y =
                    level == 0 ? 0.0
                    : level == 1 ? -Descent
                    : level == 2 ? Height / 2.0
                    : Height;

                if (Below)
                {
                    y = -y;
                }

                return new GeoPoint2(StartX + AlongX * x - AlongY * y, StartY + AlongY * x + AlongX * y);
            }
        }

        /// <summary>The picture of a TEXT in the display of its space; null where it is drawn nowhere.</summary>
        private static DisplayText2 TextItem(CadDocument document, string handle)
        {
            if (document == null)
            {
                return null;
            }

            CadSpace space = document.FindSpace(handle);

            if (space == null)
            {
                return null;
            }

            foreach (DisplayItem2 item in document.GetDisplay(space).Items)
            {
                if (item is DisplayText2 text && string.Equals(item.Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    return text;
                }
            }

            return null;
        }

        /// <summary>The box of a TEXT as the display draws it, of an MTEXT as it is laid out; null for a text drawn nowhere.</summary>
        private static TextFrame FrameOf(CadCommandContext c, DxfEntity entity) => FrameOf(c.Document, entity);

        /// <summary>The box of a TEXT as the display draws it, of an MTEXT as it is laid out; null for a text drawn nowhere.</summary>
        private static TextFrame FrameOf(CadDocument document, DxfEntity entity)
        {
            if (document == null || entity == null)
            {
                return null;
            }

            if (entity is DxfMText mtext)
            {
                CadMTextLayout layout = document.LayoutOf(mtext);
                GeoVector3 direction = mtext.Direction;
                double length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
                double ax = length > 1E-12 ? direction.X / length : 1.0;
                double ay = length > 1E-12 ? direction.Y / length : 0.0;
                int at = (int)mtext.Attachment;
                double across = at >= 1 && at <= 9 ? (at - 1) % 3 / 2.0 : 0.0;
                double up = at >= 1 && at <= 9 ? (2 - (at - 1) / 3) / 2.0 : 1.0;
                double width = layout.ActualWidth;
                double height = layout.ActualHeight;
                double x = -across * width;
                bool below = mtext.Normal.Z < 0.0;
                double y = below ? up * height : -up * height;
                GeoPoint3 location = mtext.Location;
                return new TextFrame
                {
                    StartX = location.X + ax * x - ay * y,
                    StartY = location.Y + ay * x + ax * y,
                    AlongX = ax,
                    AlongY = ay,
                    Width = width,
                    Height = height,
                    Below = below,
                };
            }

            DisplayText2 item = TextItem(document, entity.Handle);

            if (item == null)
            {
                return null;
            }

            item.GetFrame(out double x0, out double y0, out double x1, out double y1);

            double cos = Math.Cos(item.Rotation);
            double sin = Math.Sin(item.Rotation);

            if (item.IsVertical)
            {
                // Vertical SHX text stacks downward along local -Y; vertical alignment modes (T/M/B) are ignored,
                // so every level stays on the column axis (Height = Descent = 0).
                return new TextFrame
                {
                    StartX = item.X - y1 * sin,
                    StartY = item.Y + y1 * cos,
                    AlongX = sin,
                    AlongY = -cos,
                    Width = y1 - y0,
                    Height = 0.0,
                    Descent = 0.0,
                };
            }

            if (entity is DxfDBText down && CadMTextEdit.FacesDown(down.Normal))
            {
                // Its words run along its turn seen from below; the picture, drawn backwards, may run the other way.
                double sign = cos * -Math.Cos(down.Rotation) + sin * Math.Sin(down.Rotation) < 0.0 ? -1.0 : 1.0;
                double ax = sign * cos;
                double ay = sign * sin;
                double start = sign > 0.0 ? x0 : -x1;
                double line = (sign > 0.0 ? -y0 : y1) - item.Height;
                return new TextFrame
                {
                    StartX = item.X + ax * start + ay * line,
                    StartY = item.Y + ay * start - ax * line,
                    AlongX = ax,
                    AlongY = ay,
                    Width = x1 - x0,
                    Height = item.Height,
                    Descent = line - (sign > 0.0 ? -y1 : y0),
                    Below = true,
                };
            }

            // The first line's capitals reach up to the height, so the baseline is that far below the top of the box.
            double baseline = y1 - item.Height;
            return new TextFrame
            {
                StartX = item.X + x0 * cos - baseline * sin,
                StartY = item.Y + x0 * sin + baseline * cos,
                AlongX = cos,
                AlongY = sin,
                Width = x1 - x0,
                Height = item.Height,
                Descent = baseline - y0,
            };
        }

        /// <summary>
        /// Reads a Properties Justify choice of a <see cref="DxfDBText"/> ("Left" through "Bottom right", AutoCAD 2021's 15
        /// justifications) into its attachment point; false where the text is none of them.
        /// </summary>
        internal static bool TryParseTextJustify(string text, out DxfAttachmentPoint target)
        {
            int index = Array.FindIndex(CadProperties.TextJustifyChoices, c =>
                string.Equals(c, text, StringComparison.OrdinalIgnoreCase)
            );

            if (index < 0)
            {
                target = DxfAttachmentPoint.BaseLeft;
                return false;
            }

            string option = JustifyTextOptions[
                index == 0 ? 0
                : index == 1 ? 3
                : index == 2 ? 5
                : index == 3 ? 1
                : index == 4 ? 4
                : index == 5 ? 2
                : index
            ];
            target = TextPoints[Array.IndexOf(DTextJustifications, option)];
            return true;
        }

        /// <summary>Whether a text is held by two points, the ends of its baseline: justified Aligned or Fit.</summary>
        internal static bool IsSpanned(DxfDBText text) =>
            text.HorizontalMode == DxfTextHorizontalMode.TextAlign
            || text.HorizontalMode == DxfTextHorizontalMode.TextFit;

        /// <summary>
        /// Whether a justification is one a text cannot take: AutoCAD 2021 makes no annotative text Aligned or Fit (neither
        /// setpropertyvalue nor JUSTIFYTEXT), and no Aligned or Fit text annotative.
        /// </summary>
        internal static bool CannotSpan(DxfDBText text, DxfAttachmentPoint target) =>
            text.Annotative == DxfAnnotativeStates.True
            && (target == DxfAttachmentPoint.BaseAlign || target == DxfAttachmentPoint.BaseFit);

        /// <summary>
        /// Changes a <see cref="DxfDBText"/>'s justification and keeps its words where they stand, as AutoCAD 2021's JUSTIFYTEXT:
        /// the start of its baseline stays, and the alignment point goes where the new justification holds the words from
        /// there, "Plate 10" 5 high in arial.ttf justified Right from (0, 100) to (25.631, 100).
        /// </summary>
        internal static void RejustifyDbText(CadDocument document, DxfDBText dbText, DxfAttachmentPoint target)
        {
            if (dbText.Justify == target || CannotSpan(dbText, target))
            {
                return;
            }

            TextFrame drawn = UnmeasuredFrame(document, dbText);
            GeoPoint3 start;

            if (drawn != null)
            {
                GeoPoint2 first = drawn.At(0, 0);
                start = new GeoPoint3(first.X, first.Y, dbText.Position.Z);
            }
            else
            {
                // A justified text's first point is worked out anew, for a program may have written it at the point it is held by.
                if (!dbText.IsDefaultAlignment && !IsSpanned(dbText))
                {
                    RealignDbText(document, dbText);
                }

                start = dbText.Position;
            }

            HoldDbText(document, dbText, target, start, drawn, 0.0);

            if (target != DxfAttachmentPoint.BaseLeft && !IsSpanned(dbText))
            {
                dbText.AlignmentPoint = dbText.AlignmentPoint + (start - dbText.Position);
                dbText.Position = start;
            }
        }

        /// <summary>
        /// Changes a <see cref="DxfDBText"/>'s justification as the Justify row of AutoCAD 2021's Properties does: the point the
        /// text is held by stays and the words move about it, "Plate 10" left at (0, 100) justified Right being held at
        /// (0, 100) and starting at (-25.631, 100). An aligned or fitted text keeps its baseline, and one made so runs from that
        /// point as far as its words are wide.
        /// </summary>
        internal static void MoveDbTextJustify(CadDocument document, DxfDBText dbText, DxfAttachmentPoint target)
        {
            if (dbText.Justify == target)
            {
                return;
            }

            GeoPoint3 held = dbText.IsDefaultAlignment || IsSpanned(dbText) ? dbText.Position : dbText.AlignmentPoint;

            // AutoCAD's row sets a fitted text's width factor back to 1 as it leaves Fit, and levels a turned text made Aligned or
            // Fit. The box a fitted text was drawn in is as wide as its stretch, so it is not measured by.
            bool fitted = dbText.HorizontalMode == DxfTextHorizontalMode.TextFit;
            TextFrame drawn = fitted ? null : UnmeasuredFrame(document, dbText);
            double turned = 0.0;

            if (fitted)
            {
                dbText.WidthFactor = 1.0;
            }

            if (!IsSpanned(dbText) && (target == DxfAttachmentPoint.BaseAlign || target == DxfAttachmentPoint.BaseFit))
            {
                turned = dbText.Rotation;
                dbText.Rotation = 0.0;
            }

            HoldDbText(document, dbText, target, held, drawn, turned);

            if (fitted && target == DxfAttachmentPoint.BaseAlign && document != null)
            {
                RefitSpanned(document, dbText);
            }
        }

        /// <summary>
        /// The box a text is drawn in where the document's fonts are off, for its words are then drawn in no font that is
        /// measured; null where the fonts measure it.
        /// </summary>
        private static TextFrame UnmeasuredFrame(CadDocument document, DxfDBText dbText) =>
            document != null && document.Fonts.IsOff ? FrameOf(document, dbText) : null;

        /// <summary>
        /// Works out the first point of a justified text from its alignment point: from the fonts as AutoCAD measures them, or
        /// from the box it was drawn in (<paramref name="drawn"/>) where they are off.
        /// </summary>
        private static void PlaceDbText(CadDocument document, DxfDBText dbText, TextFrame drawn)
        {
            if (drawn == null)
            {
                if (document != null)
                {
                    RealignDbText(document, dbText);
                }

                return;
            }

            TextHold(DTextJustifications[Array.IndexOf(TextPoints, dbText.Justify)], out int across, out int level);
            GeoPoint2 point = drawn.At(across, level);
            GeoPoint2 first = drawn.At(0, 0);
            GeoPoint3 held = dbText.AlignmentPoint;
            dbText.Position = new GeoPoint3(held.X - (point.X - first.X), held.Y - (point.Y - first.Y), held.Z);
        }

        /// <summary>
        /// Justifies a text to be held by a point: its start for Left, the first end of its baseline for Aligned and Fit, its
        /// alignment point for any other, the first point then worked out from it. <paramref name="turned"/> is the turn taken
        /// off the text since <paramref name="drawn"/> was drawn.
        /// </summary>
        private static void HoldDbText(
            CadDocument document,
            DxfDBText dbText,
            DxfAttachmentPoint target,
            GeoPoint3 held,
            TextFrame drawn,
            double turned
        )
        {
            if (target == DxfAttachmentPoint.BaseLeft)
            {
                dbText.Justify = target;
                dbText.Position = held;
                dbText.AlignmentPoint = GeoPoint3.Origin;
                return;
            }

            if (target != DxfAttachmentPoint.BaseAlign && target != DxfAttachmentPoint.BaseFit)
            {
                dbText.Justify = target;
                dbText.AlignmentPoint = held;
                PlaceDbText(document, dbText, drawn);
                return;
            }

            if (!IsSpanned(dbText) && drawn != null)
            {
                GeoPoint2 first = drawn.At(0, 0);
                GeoPoint2 last = drawn.At(2, 0);
                double cos = Math.Cos(turned);
                double sin = Math.Sin(turned);
                double x = (last.X - first.X) * cos + (last.Y - first.Y) * sin;
                double y = (last.Y - first.Y) * cos - (last.X - first.X) * sin;
                dbText.Position = held;
                dbText.AlignmentPoint = new GeoPoint3(held.X + x, held.Y + y, held.Z);
            }
            else if (!IsSpanned(dbText))
            {
                // How wide the words are is how far the start of a right-justified text stands from its end.
                dbText.Justify = DxfAttachmentPoint.BaseRight;
                dbText.AlignmentPoint = held;
                PlaceDbText(document, dbText, drawn);
                double width = dbText.Position.DistanceTo(dbText.AlignmentPoint);

                // The column of a vertical SHX text runs down, a quarter turn from its rotation.
                double turn =
                    dbText.Rotation
                    - (document != null && document.IsVerticalShxText(dbText) ? Math.PI / 2.0 : 0.0)
                    + (dbText.IsMirroredInX ? Math.PI : 0.0);
                GeoVector3 normal = dbText.Normal;
                GeoPoint3 from = DxfEntity.WorldToOcs(normal, held);
                dbText.AlignmentPoint = DxfEntity.OcsToWorld(
                    normal,
                    new GeoPoint3(from.X + width * Math.Cos(turn), from.Y + width * Math.Sin(turn), from.Z)
                );
                dbText.Position = held;
            }

            dbText.Justify = target;
        }
    }
}
