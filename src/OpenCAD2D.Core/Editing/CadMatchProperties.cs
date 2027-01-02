using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The properties MATCHPROP copies from its source, as the check boxes of AutoCAD's Property Settings dialog: the basic
    /// ones of every object and the special ones of an object of the source's kind. Material, Shadow display and Center
    /// object are not among them: the dialog shows them greyed, and Plot style too in a drawing whose plot styles are
    /// colour-dependent.
    /// </summary>
    [Flags]
    public enum CadMatchProperties
    {
        /// <summary>None.</summary>
        None = 0,

        /// <summary>The colour.</summary>
        Color = 1,

        /// <summary>The layer.</summary>
        Layer = 2,

        /// <summary>The linetype.</summary>
        Linetype = 4,

        /// <summary>The linetype scale.</summary>
        LinetypeScale = 8,

        /// <summary>The lineweight.</summary>
        Lineweight = 16,

        /// <summary>The transparency.</summary>
        Transparency = 32,

        /// <summary>The thickness, of a line, circle, arc, point, text, polyline or 2D solid.</summary>
        Thickness = 64,

        /// <summary>A dimension's, leader's or feature control frame's dimension style and its DSTYLE overrides.</summary>
        Dimension = 128,

        /// <summary>A text's, attribute definition's or MTEXT's style, height and rotation; a text's oblique, width factor and mirror flags; an MTEXT's width, attachment, line spacing and background mask.</summary>
        Text = 256,

        /// <summary>A hatch's pattern, its angle and its scale, or its spacing and whether it is double.</summary>
        Hatch = 512,

        /// <summary>A lightweight or 2D polyline's width, where the source's is one along its whole length, and its linetype generation.</summary>
        Polyline = 1024,

        /// <summary>A viewport's scale, display on/off state, shade plot mode and frozen layers (without copying display lock).</summary>
        Viewport = 2048,

        /// <summary>A table's table style.</summary>
        Table = 4096,

        /// <summary>A multileader's multileader style.</summary>
        Multileader = 8192,

        /// <summary>The plot style, in a drawing of named plot styles: the source's, or ByLayer where it names none.</summary>
        PlotStyle = 16384,

        /// <summary>Every property above, as AutoCAD checks them all until they are changed.</summary>
        All =
            Color
            | Layer
            | Linetype
            | LinetypeScale
            | Lineweight
            | Transparency
            | Thickness
            | PlotStyle
            | Dimension
            | Text
            | Hatch
            | Polyline
            | Viewport
            | Table
            | Multileader,
    }

    /// <summary>Copies the properties of one object onto another, as MATCHPROP does.</summary>
    internal static class CadPropertyMatcher
    {
        /// <summary>The default and maximum value of AutoCAD 2021's MATCHMODE (bits 0..17, 0x3FFFF).</summary>
        internal const int AllMode = 262143;

        // AutoCAD 2021 MATCHMODE bit masks, measured via accoreconsole + acmatch.crx (audit59 04a).
        private const int ModeColor = 1 << 0;
        private const int ModeLayer = 1 << 1;
        private const int ModeLinetype = 1 << 2;
        private const int ModeThickness = 1 << 3;
        private const int ModeLinetypeScale = 1 << 4;
        private const int ModeText = 1 << 5;
        private const int ModeDimension = 1 << 6;
        private const int ModeHatch = 1 << 7;
        private const int ModeLineweight = 1 << 8;
        private const int ModePlotStyle = 1 << 9;
        private const int ModePolyline = 1 << 10;
        private const int ModeViewport = 1 << 11;
        private const int ModeTable = 1 << 12;
        private const int ModeMaterial = 1 << 13;
        private const int ModeMultileader = 1 << 15;
        private const int ModeTransparency = 1 << 16;
        private const int ModeCenterObject = 1 << 17;

        private static readonly KeyValuePair<int, CadMatchProperties>[] ModeFlags =
        {
            new KeyValuePair<int, CadMatchProperties>(ModeColor, CadMatchProperties.Color),
            new KeyValuePair<int, CadMatchProperties>(ModeLayer, CadMatchProperties.Layer),
            new KeyValuePair<int, CadMatchProperties>(ModeLinetype, CadMatchProperties.Linetype),
            new KeyValuePair<int, CadMatchProperties>(ModeThickness, CadMatchProperties.Thickness),
            new KeyValuePair<int, CadMatchProperties>(ModeLinetypeScale, CadMatchProperties.LinetypeScale),
            new KeyValuePair<int, CadMatchProperties>(ModeText, CadMatchProperties.Text),
            new KeyValuePair<int, CadMatchProperties>(ModeDimension, CadMatchProperties.Dimension),
            new KeyValuePair<int, CadMatchProperties>(ModeHatch, CadMatchProperties.Hatch),
            new KeyValuePair<int, CadMatchProperties>(ModeLineweight, CadMatchProperties.Lineweight),
            new KeyValuePair<int, CadMatchProperties>(ModePlotStyle, CadMatchProperties.PlotStyle),
            new KeyValuePair<int, CadMatchProperties>(ModePolyline, CadMatchProperties.Polyline),
            new KeyValuePair<int, CadMatchProperties>(ModeViewport, CadMatchProperties.Viewport),
            new KeyValuePair<int, CadMatchProperties>(ModeTable, CadMatchProperties.Table),
            new KeyValuePair<int, CadMatchProperties>(ModeMultileader, CadMatchProperties.Multileader),
            new KeyValuePair<int, CadMatchProperties>(ModeTransparency, CadMatchProperties.Transparency),
        };

        /// <summary>The words of "Current active settings:", in AutoCAD 2021's exact order.</summary>
        private static readonly KeyValuePair<int, string>[] ModeWords =
        {
            new KeyValuePair<int, string>(ModeColor, "Color"),
            new KeyValuePair<int, string>(ModeLayer, "Layer"),
            new KeyValuePair<int, string>(ModeLinetype, "Ltype"),
            new KeyValuePair<int, string>(ModeLinetypeScale, "Ltscale"),
            new KeyValuePair<int, string>(ModeLineweight, "Lineweight"),
            new KeyValuePair<int, string>(ModeTransparency, "Transparency"),
            new KeyValuePair<int, string>(ModeThickness, "Thickness"),
            new KeyValuePair<int, string>(ModePlotStyle, "PlotStyle"),
            new KeyValuePair<int, string>(ModeDimension, "Dim"),
            new KeyValuePair<int, string>(ModeText, "Text"),
            new KeyValuePair<int, string>(ModeHatch, "Hatch"),
            new KeyValuePair<int, string>(ModePolyline, "Polyline"),
            new KeyValuePair<int, string>(ModeViewport, "Viewport"),
            new KeyValuePair<int, string>(ModeTable, "Table"),
            new KeyValuePair<int, string>(ModeMaterial, "Material"),
            new KeyValuePair<int, string>(ModeMultileader, "Multileader"),
            new KeyValuePair<int, string>(ModeCenterObject, "Center object"), // not translated: a list of property names, compared with
        };

        /// <summary>Maps AutoCAD's MATCHMODE bitmask to <see cref="CadMatchProperties"/> flags.</summary>
        internal static CadMatchProperties FromMode(int mode)
        {
            CadMatchProperties result = CadMatchProperties.None;

            foreach (KeyValuePair<int, CadMatchProperties> pair in ModeFlags)
            {
                if ((mode & pair.Key) != 0)
                {
                    result |= pair.Value;
                }
            }

            return result;
        }

        /// <summary>Maps <see cref="CadMatchProperties"/> flags to AutoCAD's MATCHMODE bitmask.</summary>
        internal static int ToMode(CadMatchProperties which)
        {
            int mode = 0;

            foreach (KeyValuePair<int, CadMatchProperties> pair in ModeFlags)
            {
                if ((which & pair.Value) != 0)
                {
                    mode |= pair.Key;
                }
            }

            return mode;
        }

        /// <summary>The settings as AutoCAD 2021 lists them after "Current active settings:  ", listing PlotStyle on CTB drawings too.</summary>
        internal static string Describe(int mode)
        {
            var words = new List<string>();

            foreach (KeyValuePair<int, string> word in ModeWords)
            {
                if ((mode & word.Key) != 0)
                {
                    words.Add(word.Value);
                }
            }

            return string.Join(" ", words);
        }

        /// <summary>Formats AutoCAD 2021's "Current active settings:  ..." line with two spaces after the colon.</summary>
        internal static string ActiveSettingsLine(int mode) =>
            CadTexts.Format("cmd.match-properties.current-active-settings", Describe(mode));

        /// <summary>
        /// Copies the properties chosen from one object of a drawing onto another. A match of one object onto many passes
        /// <paramref name="shares"/>, made once for them, so that a dimension's picture is not looked for in the whole drawing for each.
        /// </summary>
        internal static void Apply(
            DxfDatabase db,
            DxfEntity from,
            DxfEntity to,
            CadMatchProperties which,
            CadPictureShares shares = null
        )
        {
            if ((which & CadMatchProperties.Layer) != 0)
            {
                to.Layer = from.Layer;
            }

            if ((which & CadMatchProperties.Color) != 0)
            {
                to.Color = from.Color;
            }

            // A linetype of a reference is not passed on, as it cannot be given.
            if (
                (which & CadMatchProperties.Linetype) != 0
                && (!CadCommands.IsOfReference(from.Linetype) || CadLinetypes.CanBeGiven(db, from.Linetype))
            )
            {
                to.Linetype = from.Linetype;
            }

            if ((which & CadMatchProperties.LinetypeScale) != 0)
            {
                to.LinetypeScale = from.LinetypeScale;
            }

            if ((which & CadMatchProperties.Lineweight) != 0)
            {
                to.LineWeight = from.LineWeight;
            }

            if ((which & CadMatchProperties.Transparency) != 0 && !Equals(to.Transparency, from.Transparency))
            {
                to.Transparency = from.Transparency;
            }

            if ((which & CadMatchProperties.Thickness) != 0)
            {
                PropertyInfo source = Thickness(from);
                PropertyInfo target = Thickness(to);

                if (source != null && target != null)
                {
                    target.SetValue(to, source.GetValue(from));
                }
            }

            // A drawing whose plot styles are colour-dependent gives its objects none: the box is greyed there.
            if ((which & CadMatchProperties.PlotStyle) != 0 && !db.PlotStyleMode)
            {
                PlotStyle(from, to);
            }

            if ((which & CadMatchProperties.Dimension) != 0 && IsDimensionStyled(from) && IsDimensionStyled(to))
            {
                CadDimStyleEditor.Match(db, from, to, shares);
            }

            if ((which & CadMatchProperties.Text) != 0)
            {
                Text(db, from, to);
            }

            if ((which & CadMatchProperties.Hatch) != 0 && from is DxfHatch hatch && to is DxfHatch fill)
            {
                CadDocument document = CadDocument.Showing(db);
                hatch = document == null ? hatch : CadPropertyEditor.AtOwnSize(document, hatch);

                // The pattern of an annotative hatch is written at every scale, as the Properties palette writes it, one that
                // was solid too; a solid or a gradient is the record's alone, as AutoCAD 2021 leaves the lines at the scales.
                if (
                    document != null
                    && fill.Annotative == DxfAnnotativeStates.True
                    && !hatch.IsSolidFill
                    && !hatch.IsGradient
                )
                {
                    CadPropertyEditor.WriteHatchScales(document, fill, CadPropertyEditor.MatchedPattern, copy =>
                        Hatch(db, hatch, (DxfHatch)copy)
                    );
                }
                else
                {
                    Hatch(db, hatch, fill);
                }
            }

            if ((which & CadMatchProperties.Polyline) != 0 && IsPolyline2d(from) && IsPolyline2d(to))
            {
                Polyline(from, to);
            }

            if (
                (which & CadMatchProperties.Viewport) != 0
                && from is DxfViewport viewport
                && to is DxfViewport view
                && view.Id != 1
            )
            {
                view.On = viewport.On;
                CopyViewportShadePlot(db, viewport, view);
                double scale = viewport.CustomScale;

                if (viewport.Height > 0.0 && view.Height > 0.0 && scale > 0.0 && !double.IsInfinity(scale))
                {
                    view.CustomScale = scale;
                }

                view.ThawAllLayersInViewport();
                view.FreezeLayersInViewport(viewport.GetFrozenLayers());
            }

            if (
                (which & CadMatchProperties.Table) != 0
                && from is DxfTable table
                && to is DxfTable grid
                && table.TableStyle != null
                && !ReferenceEquals(table.TableStyle, grid.TableStyle)
            )
            {
                grid.TableStyle = table.TableStyle;
                CadTableEditor.Redraw(grid, CadDocument.Showing(db));
            }

            if (
                (which & CadMatchProperties.Multileader) != 0
                && from is DxfMLeader mleader
                && to is DxfMLeader leader
                && mleader.MLeaderStyle != null
            )
            {
                leader.MLeaderStyle = mleader.MLeaderStyle;
            }
        }

        /// <summary>
        /// The plot style of one object given to another of the same drawing, matching AutoCAD 2021: ByLayer clears groups
        /// 380 and 390, ByBlock writes 380 = 1 without 390, dictionary default keeps 380 = 2 without 390, and a named entry
        /// writes its group 390 handle without 380.
        /// </summary>
        private static void PlotStyle(DxfEntity from, DxfEntity to)
        {
            DxfFile source = from.Item.File;
            string type = source.CommonValueOf(from.Item, 380)?.Trim();
            string handle = source.CommonValueOf(from.Item, 390)?.Trim();

            if (type == "0")
            {
                type = null;
                handle = null;
            }
            else if (type == "1")
            {
                handle = null;
            }
            else if (!string.IsNullOrEmpty(handle))
            {
                type = null;
            }

            CadPropertyEditor.WritePlotStyle(to, type, handle);
        }

        private static PropertyInfo Thickness(DxfEntity entity)
        {
            PropertyInfo property = entity
                .GetType()
                .GetProperty("Thickness", BindingFlags.Public | BindingFlags.Instance);
            return property != null && property.PropertyType == typeof(double) && property.CanRead && property.CanWrite
                ? property
                : null;
        }

        private static bool IsDimensionStyled(DxfEntity entity) =>
            entity is DxfDimension || entity is DxfLeader || entity is DxfTolerance;

        private static bool IsPolyline2d(DxfEntity entity) => entity is DxfPolyline || entity is DxfPolyline2d;

        private static void CopyViewportShadePlot(DxfDatabase db, DxfViewport from, DxfViewport to)
        {
            DxfShadePlotType shade = from.ShadePlot;

            if (shade >= DxfShadePlotType.AsDisplayed && shade <= DxfShadePlotType.Rendered)
            {
                if (to.Item.File.Supports(1018))
                {
                    to.ShadePlot = shade;
                }
            }
            else if (
                (shade == DxfShadePlotType.VisualStyle || shade == DxfShadePlotType.RenderPreset)
                && to.Item.File.Supports(1021)
            )
            {
                string handle = from.Item.File.ValueOf(from.Item, 333)?.Trim();

                if (!string.IsNullOrEmpty(handle) && db.TryGetObject(handle, out DxfDBObject shadeObject))
                {
                    to.SetShadePlot(shade, shadeObject);
                }
            }

            // From R2004 on the shade plot sets the flag with it, and AutoCAD goes by the shade plot where the two disagree.
            if (!to.Item.File.Supports(1018))
            {
                to.HiddenLinesRemoved = from.HiddenLinesRemoved;
            }
        }

        /// <summary>
        /// Copies text properties between TEXT, ATTDEF and MTEXT as AutoCAD 2021 does: style, height and rotation across
        /// all pairs; oblique, width factor and mirror flags (group 71) between TEXT/ATTDEF; width, attachment, line spacing
        /// style/factor and background mask between MTEXTs.
        /// </summary>
        private static void Text(DxfDatabase db, DxfEntity from, DxfEntity to)
        {
            string style;
            double height;
            double rotation;

            switch (from)
            {
                case DxfDBText text:
                    style = text.TextStyleName;
                    height = text.Height;
                    rotation = text.Rotation;
                    break;
                case DxfMText mtext:
                    style = mtext.TextStyleName;
                    height = mtext.TextHeight;
                    rotation = mtext.Rotation;
                    break;
                default:
                    return;
            }

            bool known = !string.IsNullOrEmpty(style) && db.TextStyleTable.Has(style);

            switch (to)
            {
                case DxfDBText text:
                    if (known)
                    {
                        text.TextStyleName = style;
                    }

                    text.Height = height;

                    // The two points of an aligned or fitted text turn it.
                    if (!CadCommands.IsSpanned(text))
                    {
                        text.Rotation = rotation;
                    }

                    if (from is DxfDBText source)
                    {
                        text.Oblique = source.Oblique;
                        text.WidthFactor = source.WidthFactor;
                        text.IsMirroredInX = source.IsMirroredInX;
                        text.IsMirroredInY = source.IsMirroredInY;
                    }

                    break;
                case DxfMText mtext:
                    if (known)
                    {
                        mtext.TextStyleName = style;
                    }

                    mtext.TextHeight = height;
                    mtext.Rotation = rotation;

                    if (from is DxfMText sourceMText)
                    {
                        double width = sourceMText.Width;

                        if (width >= 0.0 && !double.IsInfinity(width))
                        {
                            mtext.Width = width;
                        }

                        mtext.Attachment = sourceMText.Attachment;
                        mtext.LineSpacingStyle = sourceMText.LineSpacingStyle;
                        double spacing = sourceMText.LineSpacingFactor;

                        if (spacing >= 0.25 && spacing <= 4.0)
                        {
                            mtext.LineSpacingFactor = spacing;
                        }

                        // A drawing older than R2000 has no background to give.
                        if (mtext.BackgroundFill || mtext.Item.File.Supports(1015))
                        {
                            CadMTextMask mask = CadMTextMask.Of(sourceMText);

                            if (mask.FillColor != null && !mask.FillColor.IsByAci && !mask.FillColor.IsByColor)
                            {
                                mask = new CadMTextMask(
                                    mask.UseMask,
                                    mask.OffsetFactor,
                                    mask.UseDrawingBackground,
                                    null
                                );
                            }

                            mask.ApplyTo(mtext);
                        }
                    }

                    break;
            }
        }

        /// <summary>
        /// The pattern, its angle and scale, or the spacing and double of one made by the user, the destination keeping its
        /// origin, as AutoCAD's MATCHPROP leaves the origin to HATCH's Inherit Properties; or the gradient, its name, angle,
        /// shift, tint and colours.
        /// </summary>
        private static void Hatch(DxfDatabase db, DxfHatch from, DxfHatch to)
        {
            if (from.IsGradient)
            {
                Gradient(from, to);
                return;
            }

            CadPropertyEditor.KeepOrigin(
                to,
                () =>
                {
                    CadHatchSettings.SetPatternLaid(to, CadDocument.Showing(db), from.PatternType, from.PatternName);

                    if (from.IsSolidFill)
                    {
                        return;
                    }

                    to.PatternAngle = from.PatternAngle;

                    if (from.PatternType == DxfHatchPatternType.UserDefined)
                    {
                        to.PatternSpace = from.PatternSpace;
                        to.PatternDouble = from.PatternDouble;
                    }
                    else
                    {
                        to.PatternScale = from.PatternScale;

                        // The lines of a custom pattern, or of one no file here holds, are the source's own.
                        if (
                            from.NumberOfPatternDefinitions > 0
                            && (
                                from.PatternType == DxfHatchPatternType.CustomDefined
                                || to.NumberOfPatternDefinitions == 0
                            )
                        )
                        {
                            to.SetPatternDefinitions(
                                Enumerable
                                    .Range(0, from.NumberOfPatternDefinitions)
                                    .Select(from.GetPatternDefinitionAt)
                                    .ToList()
                            );
                        }
                    }
                },
                CadDocument.Showing(db)
            );
        }

        /// <summary>A gradient given to a hatch, a pattern or another gradient, as the source has it.</summary>
        private static void Gradient(DxfHatch from, DxfHatch to)
        {
            to.SetGradient(from.GradientType, from.GradientName);
            to.GradientAngle = from.GradientAngle;
            to.GradientShift = from.GradientShift;
            to.GradientOneColorMode = from.GradientOneColorMode;
            to.ShadeTintValue = from.ShadeTintValue;
            DxfGradientColor[] colours = from.GetGradientColors();

            if (colours.Length == 1 || colours.Length == 2)
            {
                to.SetGradientColors(colours);
            }
        }

        /// <summary>The linetype generation, and the width where the source has one width all along, across LWPOLYLINE and heavy 2D POLYLINE.</summary>
        private static void Polyline(DxfEntity from, DxfEntity to)
        {
            bool plinegen = from is DxfPolyline lwFrom ? lwFrom.Plinegen : ((DxfPolyline2d)from).LinetypeGenerationOn;

            if (to is DxfPolyline lwTo)
            {
                lwTo.Plinegen = plinegen;
            }
            else if (to is DxfPolyline2d p2dTo)
            {
                p2dTo.LinetypeGenerationOn = plinegen;
            }
            else
            {
                return;
            }

            if (!TryGetConstantWidth(from, out double width))
            {
                return;
            }

            if (to is DxfPolyline targetLw)
            {
                for (int i = 0; i < targetLw.NumberOfVertices; i++)
                {
                    targetLw.SetStartWidthAt(i, width);
                    targetLw.SetEndWidthAt(i, width);
                }

                targetLw.ConstantWidth = width;
            }
            else if (to is DxfPolyline2d targetP2d)
            {
                targetP2d.ConstantWidth = width;
            }
        }

        private static bool TryGetConstantWidth(DxfEntity polyline, out double width)
        {
            double tolerance = Tolerance.Default.EqualPoint;

            if (polyline is DxfPolyline lw)
            {
                if (lw.NumberOfVertices == 0)
                {
                    width = 0.0;
                    return false;
                }

                width = lw.GetStartWidthAt(0);

                for (int i = 0; i < lw.NumberOfVertices; i++)
                {
                    if (
                        Math.Abs(lw.GetStartWidthAt(i) - width) > tolerance
                        || Math.Abs(lw.GetEndWidthAt(i) - width) > tolerance
                    )
                    {
                        return false;
                    }
                }

                return true;
            }

            if (polyline is DxfPolyline2d p2d)
            {
                bool any = false;
                width = 0.0;

                foreach (DxfVertex2d vertex in p2d)
                {
                    if (!any)
                    {
                        width = vertex.StartWidth;
                        any = true;
                    }

                    if (
                        Math.Abs(vertex.StartWidth - width) > tolerance
                        || Math.Abs(vertex.EndWidth - width) > tolerance
                    )
                    {
                        return false;
                    }
                }

                return any;
            }

            width = 0.0;
            return false;
        }
    }
}
