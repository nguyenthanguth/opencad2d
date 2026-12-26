using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    internal static partial class CadCommands
    {
        /// <summary>
        /// Where a TEXT stands at one of its annotation scales: its points, justification across, turn, height and width
        /// factor, which a context holds but for the last two.
        /// </summary>
        internal readonly struct TextStand
        {
            private readonly GeoPoint3 _position;
            private readonly GeoPoint3 _alignment;
            private readonly DxfTextHorizontalMode _mode;
            private readonly double _rotation;

            private TextStand(
                GeoPoint3 position,
                GeoPoint3 alignment,
                DxfTextHorizontalMode mode,
                double rotation,
                double height,
                double widthFactor
            )
            {
                _position = position;
                _alignment = alignment;
                _mode = mode;
                _rotation = rotation;
                Height = height;
                WidthFactor = widthFactor;
            }

            /// <summary>The height of the words there.</summary>
            internal double Height { get; }

            /// <summary>The width factor of the text.</summary>
            internal double WidthFactor { get; }

            /// <summary>Whether the words are left on their first point across.</summary>
            internal bool IsLeft => _mode == DxfTextHorizontalMode.TextLeft;

            /// <summary>The place a text has as it is.</summary>
            internal static TextStand Of(DxfDBText text) =>
                new TextStand(
                    text.Position,
                    text.AlignmentPoint,
                    text.HorizontalMode,
                    text.Rotation,
                    text.Height,
                    text.WidthFactor
                );

            /// <summary>The place a context of a scale gives a text, at that scale's height.</summary>
            internal static TextStand Read(CadDocument document, DxfDBText text, AnnotationScaleContextInfo context)
            {
                DxfAnnotationScale scale = ScaleByHandle(document.Database, context.ScaleHandle);
                return scale == null ? Of(text) : Read(text, scale);
            }

            /// <summary>
            /// The place a scale gives a text: its height at that scale, and the rest as the context of the scale holds it, where
            /// it has one.
            /// </summary>
            internal static TextStand Read(DxfDBText text, DxfAnnotationScale scale)
            {
                if (!text.TryFactorAt(scale, true, out double factor))
                {
                    return Of(text);
                }

                if (!DisplayBuilder.TryReadTextContext(text, scale, true, out var held))
                {
                    TextStand own = Of(text);
                    return new TextStand(
                        own._position,
                        own._alignment,
                        own._mode,
                        own._rotation,
                        own.Height * factor,
                        own.WidthFactor
                    );
                }

                return new TextStand(
                    held.HasPosition ? held.Position : text.Position,
                    held.HasAlignment ? held.AlignmentPoint : text.AlignmentPoint,
                    held.HasHorizontalMode ? held.HorizontalMode : text.HorizontalMode,
                    held.HasRotation ? held.Rotation : text.Rotation,
                    text.Height * factor,
                    text.WidthFactor
                );
            }

            /// <summary>Puts a text in this place; its way up, which the text itself keeps, is left.</summary>
            internal void Give(DxfDBText text, double height, double widthFactor)
            {
                text.HorizontalMode = _mode;
                text.Rotation = _rotation;
                text.Height = height;
                text.WidthFactor = widthFactor;
                text.Position = _position;
                text.AlignmentPoint = text.IsDefaultAlignment ? GeoPoint3.Origin : _alignment;
            }
        }

        /// <summary>
        /// A TEXT as the current annotation scale shows it: itself where it has one representation, else a copy in no drawing
        /// with that scale's points, justification, turn and height.
        /// </summary>
        internal static DxfDBText ShownText(CadDocument document, DxfDBText text)
        {
            if (document == null || !(CurrentContext(document, text) is AnnotationScaleContextInfo current))
            {
                return text;
            }

            TextStand stands = TextStand.Read(document, text, current);
            var copy = (DxfDBText)text.Clone();
            stands.Give(copy, stands.Height, stands.WidthFactor);
            return copy;
        }

        /// <summary>Writes the points, justification across and turn a text has now into the context of one of its scales.</summary>
        internal static void WriteTextContext(DxfItem context, DxfDBText text)
        {
            var axes = new DxfOcsTransform.Axes(text.Normal);
            GeoPoint3 at = text.Position;
            GeoPoint3 by = text.IsDefaultAlignment ? GeoPoint3.Origin : text.AlignmentPoint;
            GeoVector3 first = axes.FromWorld(new GeoVector3(at.X, at.Y, at.Z));
            GeoVector3 second = axes.FromWorld(new GeoVector3(by.X, by.Y, by.Z));
            string Number(double value) => (value + 0.0).ToString("R", CultureInfo.InvariantCulture);
            WriteContextValues(
                context,
                "AcDbAnnotScaleObjectContextData",
                new Dictionary<int, string>
                {
                    [70] = ((int)text.HorizontalMode).ToString(CultureInfo.InvariantCulture),
                    [50] = Number(text.Rotation * 180.0 / Math.PI),
                    [10] = Number(first.X),
                    [20] = Number(first.Y),
                    [11] = Number(second.X),
                    [21] = Number(second.Y),
                }
            );
        }
    }
}
