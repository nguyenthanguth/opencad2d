using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>TCIRCLE, the Express Tools command: a circle, slot or rectangle round each text.</summary>
    internal static partial class CadCommands
    {
        private const string TCircleOffsetKey = "tcircle.offset";
        private const string TCircleShapeKey = "tcircle.shape";
        private const string TCircleSizeKey = "tcircle.size";
        private const string TCircleKeptKey = "tcircle.kept";

        private static readonly string[] TCircleShapes = { "Circles", "Slots", "Rectangles" };
        private static readonly string[] TCircleSizes = { "Constant", "Variable" };
        private static readonly string[] TCircleKept = { "Width", "Height", "Both" };

        /// <summary>
        /// TCIRCLE: round each text its box widened on each side by a factor of its height, as a circle through the corners, a
        /// slot with half circles on the two sides, or a rectangle, on the current layer. Constant gives every circle the
        /// largest radius, and every slot or rectangle the largest width, height or both.
        /// </summary>
        private static IEnumerable<CadPrompt> TCircle(CadCommandContext c)
        {
            c.Write("Select TEXT, MTEXT or ATTDEF objects...");

            foreach (CadPrompt prompt in c.SelectObjectsOf("Select objects", e => e is DxfMText || e is DxfDBText))
            {
                yield return prompt;
            }

            List<DxfEntity> texts = c
                .Selected.Select(h => c.Document.FindEntity(h))
                .Where(e => e != null && LiesUp(e))
                .ToList();

            if (texts.Count == 0)
            {
                c.Write("No valid objects selected.");
                yield break;
            }

            double offset = c.Remembered(TCircleOffsetKey, 0.35);

            while (true)
            {
                string places = "F" + Math.Max(0, Math.Min(8, (int)c.Database.Luprec));
                yield return CadPrompt.ForDistance(
                    "Enter distance offset factor",
                    defaultValue: offset.ToString(places, CultureInfo.InvariantCulture)
                );

                if (c.Input.IsNone)
                {
                    break;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (c.Input.Number > 0.0)
                {
                    offset = c.Input.Number;
                    break;
                }

                c.Write("Value must be positive and nonzero.");
            }

            c.Remember(TCircleOffsetKey, offset);
            int shape = (int)c.Remembered(TCircleShapeKey, 0.0);
            yield return CadPrompt.ForKeyword("Enclose text with", TCircleShapes, TCircleShapes[shape]);
            shape = Chosen(c, TCircleShapes, shape);

            if (shape < 0)
            {
                yield break;
            }

            c.Remember(TCircleShapeKey, shape);
            string plural = TCircleShapes[shape].ToLowerInvariant();
            int size = (int)c.Remembered(TCircleSizeKey, 1.0);
            yield return CadPrompt.ForKeyword(
                "Create " + plural + " of constant or variable size",
                TCircleSizes,
                TCircleSizes[size]
            );
            size = Chosen(c, TCircleSizes, size);

            if (size < 0)
            {
                yield break;
            }

            c.Remember(TCircleSizeKey, size);
            int kept = (int)c.Remembered(TCircleKeptKey, 2.0);

            if (size == 0 && shape != 0)
            {
                yield return CadPrompt.ForKeyword(
                    "Maintain constant " + plural.Substring(0, plural.Length - 1),
                    TCircleKept,
                    TCircleKept[kept]
                );
                kept = Chosen(c, TCircleKept, kept);

                if (kept < 0)
                {
                    yield break;
                }

                c.Remember(TCircleKeptKey, kept);
            }

            var frames = new List<WordBox>();

            foreach (DxfEntity text in texts)
            {
                if (TryWordBox(c.Document, text, out WordBox frame))
                {
                    frames.Add(frame);
                }
            }

            List<DxfEntity> made = Enclosing(frames, offset, shape, size == 0, kept);

            if (made.Count > 0)
            {
                c.Apply(null, s =>
                {
                    foreach (DxfEntity entity in made)
                    {
                        s.Append(c.Space, Current(c, entity));
                    }
                });
            }

            c.Write(made.Count.ToString(CultureInfo.InvariantCulture) + " " + TCircleShapes[shape] + " created.");
        }

        // What is drawn round each frame: the shapes TCircleShapes names, in that order.
        private static List<DxfEntity> Enclosing(
            IReadOnlyList<WordBox> frames,
            double offset,
            int shape,
            bool constant,
            int kept
        )
        {
            var made = new List<DxfEntity>(frames.Count);

            if (frames.Count == 0)
            {
                return made;
            }

            double Radius(WordBox f) =>
                Math.Sqrt(
                    Math.Pow(f.Width / 2.0 + offset * f.Height, 2.0) + Math.Pow(f.Tall / 2.0 + offset * f.Height, 2.0)
                );
            double radius = frames.Max(Radius);
            double width = frames.Max(f => f.Width + 2.0 * offset * f.Height);
            double tall = frames.Max(f => f.Tall + 2.0 * offset * f.Height);

            foreach (WordBox frame in frames)
            {
                if (shape == 0)
                {
                    GeoPoint2 middle = frame.Middle();
                    made.Add(
                        new DxfCircle(
                            new GeoPoint3(middle.X, middle.Y, frame.Elevation),
                            new GeoVector3(0, 0, 1),
                            constant ? radius : Radius(frame)
                        )
                    );
                    continue;
                }

                double sideways = offset * frame.Height;
                double upward = sideways;

                if (constant)
                {
                    // Kept: 0 Width, 1 Height, 2 Both.
                    sideways = kept == 1 ? sideways : (width - frame.Width) / 2.0;
                    upward = kept == 0 ? upward : (tall - frame.Tall) / 2.0;
                }

                GeoPoint2[] box = frame.Corners(sideways, upward);
                // Round the left side from the bottom, along the top, round the right side and back.
                double bulge = shape == 1 ? -1.0 : 0.0;
                var outline = new DxfPolyline();
                outline.AddVertexAt(0, box[0], bulge, 0.0, 0.0);
                outline.AddVertexAt(1, box[3], 0.0, 0.0, 0.0);
                outline.AddVertexAt(2, box[2], bulge, 0.0, 0.0);
                outline.AddVertexAt(3, box[1], 0.0, 0.0, 0.0);
                outline.Closed = true;
                outline.Elevation = frame.Elevation;
                made.Add(outline);
            }

            return made;
        }
    }
}
