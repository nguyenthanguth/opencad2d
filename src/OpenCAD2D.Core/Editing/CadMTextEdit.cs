using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What editing reads of an MTEXT's layout (<see cref="CadMTextLayout"/>): the box its grips stand at, and the TEXTs and
    /// LINEs EXPLODE breaks it into, each where the picture draws it.
    /// </summary>
    internal static class CadMTextEdit
    {
        /// <summary>
        /// The layout of an MTEXT of a drawing as the document showing the drawing draws it, in that document's fonts (with no
        /// document, with no font found); null for an MTEXT in no drawing.
        /// </summary>
        internal static CadMTextLayout LayoutOf(DxfMText text)
        {
            DxfDatabase database = text.IsResident ? text.Item.File.Database : null;

            if (database == null)
            {
                return null;
            }

            CadDocument document = CadDocument.Showing(database);
            return document != null ? document.LayoutOf(text) : new DisplayBuilder(database).LayoutOf(text);
        }

        /// <summary>The column (0 left, 1 centre, 2 right) and the row (0 top, 1 middle, 2 bottom) of an attachment point.</summary>
        internal static void Place(DxfMText text, out int column, out int row)
        {
            int attachment = (int)text.Attachment;
            attachment = attachment >= 1 && attachment <= 9 ? attachment - 1 : 0;
            column = attachment % 3;
            row = attachment / 3;
        }

        /// <summary>
        /// The box AutoCAD 2021 puts an MTEXT's grips at, in the MTEXT's own frame (its location at nought, x along its
        /// direction, y up): its defined width across, and down its defined height, or with none the height of its lines, set
        /// about the location as the attachment says. False for an MTEXT of no width, in columns, or in no drawing, which has
        /// the grip at its location alone.
        /// </summary>
        internal static bool TryGetGripBox(
            DxfMText text,
            out double left,
            out double bottom,
            out double right,
            out double top
        )
        {
            left = bottom = right = top = 0.0;
            double width = text.Width;

            if (!(width > 0.0) || text.ColumnType != DxfColumnType.NoColumns)
            {
                return false;
            }

            double high = text.Height;

            if (!(high > 0.0))
            {
                CadMTextLayout layout = LayoutOf(text);

                if (layout == null)
                {
                    return false;
                }

                high = layout.ActualHeight;
            }

            Place(text, out int column, out int row);
            left = -column * width / 2.0;
            right = left + width;
            top = row * high / 2.0;
            bottom = top - high;
            return true;
        }

        /// <summary>The way an MTEXT's lines run and the way up from them, in the plan, each of length one.</summary>
        internal static void Axes(DxfMText text, out GeoVector2 along, out GeoVector2 up)
        {
            GeoVector3 direction = text.ReadingDirection;
            double length = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y));
            along =
                length > 0.0 ? new GeoVector2(direction.X / length, direction.Y / length) : new GeoVector2(1.0, 0.0);

            // The normal crossed with the direction: to the left of it seen from above, to the right seen from below.
            up = text.Normal.Z < 0.0 ? new GeoVector2(along.Y, -along.X) : new GeoVector2(-along.Y, along.X);
        }

        /// <summary>
        /// The angle the editor in place stands at: the MTEXT's rotation where it lies in the plan. Of words tilted out of it,
        /// whose rotation is an angle in their own plane, the angle they are seen to run at, the editor flat and unslanted
        /// over them; nought where they run towards the eye.
        /// </summary>
        internal static double EditorRotation(DxfMText text)
        {
            GeoVector3 normal = text.Normal;

            if (
                Math.Abs(normal.X) <= GeometryHelper.Tolerance.Default.EqualVector
                && Math.Abs(normal.Y) <= GeometryHelper.Tolerance.Default.EqualVector
            )
            {
                return text.Rotation;
            }

            GeoVector3 direction = text.Direction;
            double seen = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y));
            return seen > GeometryHelper.Tolerance.Default.EqualVector ? Math.Atan2(direction.Y, direction.X) : 0.0;
        }

        /// <summary>
        /// Whether a normal points straight down, (0, 0, -1), to the tolerance: that of words mirrored in the plan, which
        /// run one way and have their top to the right of it.
        /// </summary>
        internal static bool FacesDown(GeoVector3 normal) =>
            normal.Z < 0.0
            && Math.Abs(normal.X) <= GeometryHelper.Tolerance.Default.EqualVector
            && Math.Abs(normal.Y) <= GeometryHelper.Tolerance.Default.EqualVector;

        /// <summary>
        /// The pieces EXPLODE makes of an MTEXT, as AutoCAD 2021 makes them: a TEXT for each run of letters of each line where
        /// the layout draws it, of its height, width factor and slant, in the MTEXT's turn and plane, a line under, over or
        /// through it written <c>%%U</c>, <c>%%O</c> or <c>%%K</c> before its letters, and a LINE for the bar of each stack;
        /// all with the MTEXT's layer, linetype and lineweight. A run in its own colour (<c>\C1;</c>, <c>\C256;</c> ByLayer,
        /// <c>\C0;</c> ByBlock, <c>\c16711680;</c> the true colour 0,0,255) is a TEXT of that colour, the rest of the MTEXT's. A
        /// run in an SHX font of its own (<c>\Ftxt.shx;</c>) is a TEXT of the style <c>MtXpl_txt_shx</c> of that font, which
        /// <paramref name="styles"/> is given (name and font file) for the drawing to have; the rest, a run in a TrueType font
        /// of its own too, is of the MTEXT's style, as AutoCAD 2021's <c>Explode</c> makes them (probed). Null for an MTEXT in
        /// no drawing or of no letters.
        /// </summary>
        internal static IReadOnlyList<DxfEntity> Explode(DxfMText text, IDictionary<string, string> styles)
        {
            CadMTextLayout layout = LayoutOf(text);

            // AutoCAD 2021 spreads no line of what it explodes: such a layout is laid out again, and not kept.
            if (layout != null && layout.HasSpreadLines)
            {
                DxfDatabase database = text.Item.File.Database;
                layout = CadDocument.Showing(database)?.ExplodingLayoutOf(text)
                    ?? new DisplayBuilder(database).LayoutOf(text, null, false, true);
            }

            if (layout == null || layout.Pieces.Count == 0)
            {
                return null;
            }

            GeoVector3 normal = text.Normal;
            GeoVector3 along = text.ReadingDirection;
            GeoVector3 up = normal.CrossProduct(along);
            double upLength = Math.Sqrt((up.X * up.X) + (up.Y * up.Y) + (up.Z * up.Z));
            double alongLength = Math.Sqrt((along.X * along.X) + (along.Y * along.Y) + (along.Z * along.Z));

            if (!(upLength > 0.0) || !(alongLength > 0.0))
            {
                return null;
            }

            GeoPoint3 location = text.Location;

            GeoPoint3 At(double x, double y)
            {
                double a = x / alongLength;
                double u = y / upLength;
                return new GeoPoint3(
                    location.X + (along.X * a) + (up.X * u),
                    location.Y + (along.Y * a) + (up.Y * u),
                    location.Z + (along.Z * a) + (up.Z * u)
                );
            }

            var pieces = new List<DxfEntity>(layout.Pieces.Count);
            string style = text.TextStyleName;
            double turn = text.Rotation;

            // A line of spaces alone is no TEXT, as AutoCAD 2021 makes none of "iiii \P \P aa"'s middle one.
            var written = new HashSet<int>(
                layout.Pieces.Where(p => !string.IsNullOrWhiteSpace(p.Text)).Select(p => p.Line)
            );

            foreach (CadMTextLayout.Piece piece in layout.Pieces)
            {
                if ((string.IsNullOrEmpty(piece.Text) && !piece.IsEmptyHalf) || !written.Contains(piece.Line))
                {
                    continue;
                }

                string marks =
                    (piece.Look.Underline ? "%%U" : string.Empty)
                    + (piece.Look.Overline ? "%%O" : string.Empty)
                    + (piece.Look.Strikethrough ? "%%K" : string.Empty);
                var made = new DxfDBText();
                made.SetPropertiesFrom(text);
                made.Normal = normal;
                made.Position = At(piece.X, piece.Y);
                made.Height = piece.Height;
                // AutoCAD 2021: every literal % of the exploded MTEXT becomes %%% in the TEXT so TEXT does not re-decode %% codes.
                string escaped = piece.Text.IndexOf('%') >= 0 ? piece.Text.Replace("%", "%%%") : piece.Text;
                made.TextString = marks + escaped;
                made.Rotation = turn;

                if (Math.Abs(piece.WidthFactor - 1.0) > 1E-9)
                {
                    made.WidthFactor = piece.WidthFactor;
                }

                if (Math.Abs(piece.Slant) > 1E-9)
                {
                    made.Oblique = piece.Slant;
                }

                if (piece.Look.Font != null && piece.Look.IsShx)
                {
                    string own = ExplodedStyleName(piece.Look.Font);
                    styles[own] = piece.Look.Font;
                    made.TextStyleName = own;
                }
                else if (!string.IsNullOrEmpty(style))
                {
                    made.TextStyleName = style;
                }

                if (piece.Look.TrueColor.HasValue)
                {
                    int rgb = piece.Look.TrueColor.Value;
                    made.Color = DxfColor.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                }
                else if (piece.Look.ColorIndex.HasValue)
                {
                    int index = piece.Look.ColorIndex.Value;
                    made.Color =
                        index <= 0 ? DxfColor.ByBlock
                        : index >= 256 ? DxfColor.ByLayer
                        : DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)index);
                }

                pieces.Add(made);
            }

            foreach (CadMTextLayout.Stroke stroke in layout.Strokes)
            {
                if (!stroke.IsBar)
                {
                    continue;
                }

                var bar = new DxfLine { StartPoint = At(stroke.X0, stroke.Y0), EndPoint = At(stroke.X1, stroke.Y1) };
                bar.SetPropertiesFrom(text);
                pieces.Add(bar);
            }

            return pieces.Count == 0 ? null : pieces;
        }

        /// <summary>
        /// The pieces EXPLODE makes of an MTEXT in columns, as AutoCAD 2021 makes them: an MTEXT a column that holds words,
        /// with those words, as wide as the column, as high as the column is set, and put at the column's left, middle or
        /// right, as the attachment says. A column that starts inside a paragraph has no first line indent:
        /// <c>\pxi3,l2,r1;</c> is <c>\pxl2,r1;</c> in its piece. No piece is annotative. Null for an MTEXT in no drawing or of
        /// no words, and for dynamic columns whose words fill one column only, which EXPLODE breaks into TEXTs at once.
        /// </summary>
        /// <remarks>
        /// The words are cut where the picture breaks its columns. AutoCAD 2021 cuts some columns of indented paragraphs
        /// elsewhere (9 of 50 made at random), which is not followed.
        /// </remarks>
        internal static IReadOnlyList<DxfEntity> SplitColumns(DxfMText text)
        {
            DxfDatabase database = text.IsResident ? text.Item.File.Database : null;

            if (database == null)
            {
                return null;
            }

            double styleWidth = 1.0;
            string styleName = string.IsNullOrEmpty(text.TextStyleName) ? "Standard" : text.TextStyleName;

            if (database.TextStyleTable.Has(styleName) && database.TextStyleTable[styleName].XScale > 0.0)
            {
                styleWidth = database.TextStyleTable[styleName].XScale;
            }

            Place(text, out int across, out _);
            char alignment = "lcr"[across];
            CadMTextEditor Open() =>
                new CadMTextEditor(text.Contents, text.TextHeight, null, styleWidth, defaultAlignment: alignment);

            CadMTextEditor words = Open();
            CadDocument document = CadDocument.Showing(database);
            CadMTextLayout layout =
                document != null
                    ? document.EditorLayoutOf(text, words.Content)
                    : new DisplayBuilder(database).EditorLayoutOf(text, words.Content);
            CadMTextLayout.PlaceMap map = layout.Places;
            int count = map.Line.Length - 1;

            // The first place of each column that holds one; the places of a column follow one another.
            var starts = new List<(int Column, int Place)>();

            for (int place = 0; place < count; place++)
            {
                int column = map.Lines[map.Line[place]].Column;

                if (starts.Count == 0 || column > starts[starts.Count - 1].Column)
                {
                    starts.Add((column, place));
                }
            }

            if (text.ColumnType == DxfColumnType.DynamicColumns && starts.Count < 2)
            {
                return null;
            }

            double width = text.ColumnWidth;
            double gutter = Math.Max(0.0, text.ColumnGutterWidth);
            int columns =
                text.ColumnType == DxfColumnType.StaticColumns
                    ? CadMTextLayout.ColumnsOf(text.ColumnCount)
                    : layout.ColumnCount;
            double fraction = across / 2.0;
            double left = -fraction * ((columns * width) + ((columns - 1) * gutter));
            GeoVector3 along = text.ReadingDirection;
            double length = Math.Sqrt((along.X * along.X) + (along.Y * along.Y) + (along.Z * along.Z));
            var pieces = new List<DxfEntity>(starts.Count);

            for (int i = 0; i < starts.Count; i++)
            {
                (int column, int first) = starts[i];
                int end = i + 1 < starts.Count ? starts[i + 1].Place : count;
                // The first piece is cut from the words laid out, which nothing reads after.
                CadMTextEditor part = i == 0 ? words : Open();
                int paragraph = part.ParagraphOf(first);
                CadMTextParagraphFormat format = part.FormatOf(paragraph);
                char aligned = part.OwnAlignmentOf(paragraph);

                // A column that starts inside a paragraph is not at its first line.
                if (first > 0 && part.TextAt(first - 1) != "\n")
                {
                    format = format.WithIndents(format.HangingIndent, format.HangingIndent, format.RightIndent);
                }

                if (end < count)
                {
                    part.Select(end, count - end);
                    part.Delete();
                }

                if (first > 0)
                {
                    part.Select(0, first);
                    part.Delete();
                }

                part.MoveTo(0);
                part.SetFormat(_ => format);

                if ("lcrjd".IndexOf(aligned) >= 0)
                {
                    part.SetAlignment(aligned);
                }

                var piece = (DxfMText)text.Clone();
                double x = (left + (column * (width + gutter)) + (fraction * width)) / (length > 0.0 ? length : 1.0);
                double height =
                    text.ColumnType == DxfColumnType.DynamicColumns && !text.ColumnAutoHeight
                        ? text.GetColumnHeight(column)
                        : text.Height;
                LeaveAnnotation(piece);
                piece.ColumnType = DxfColumnType.NoColumns;
                piece.Contents = part.Contents;
                piece.Width = width;
                piece.Height = height;
                GeoPoint3 location = text.Location;
                piece.Location = new GeoPoint3(
                    location.X + (along.X * x),
                    location.Y + (along.Y * x),
                    location.Z + (along.Z * x)
                );
                pieces.Add(piece);
            }

            return pieces.Count == 0 ? null : pieces;
        }

        // Takes the annotation off a clone that is in no drawing yet, where the setter of Annotative does nothing: its flag
        // and the places it keeps for its scales.
        private static void LeaveAnnotation(DxfMText piece)
        {
            if (piece.GetXDataForApplication("AcadAnnotative") != null)
            {
                piece.WriteXData(new[] { new DxfTypedValue(1001, "AcadAnnotative") }, false);
            }

            piece.ExtensionDictionary?.Remove("AcDbContextDataManager");
        }

        /// <summary>The style AutoCAD 2021's EXPLODE gives a run of an SHX font of its own: <c>MtXpl_txt_shx</c> for txt.shx.</summary>
        internal static string ExplodedStyleName(string font)
        {
            string source = font ?? string.Empty;
            var cleaned = new System.Text.StringBuilder("MtXpl_", source.Length + 6);

            foreach (char ch in source)
            {
                cleaned.Append(ch == '.' || char.IsControl(ch) || "<>/\\\":;?*|=,".IndexOf(ch) >= 0 ? '_' : ch);
            }

            return cleaned.ToString();
        }

        /// <summary>Adds to a drawing the styles of the runs of SHX fonts of their own <see cref="Explode"/> made TEXTs of, those it has not.</summary>
        internal static void AddExplodedStyles(DxfDatabase database, IDictionary<string, string> styles)
        {
            foreach (KeyValuePair<string, string> style in styles.OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                if (!database.TextStyleTable.Has(style.Key))
                {
                    database.TextStyleTable.Add(
                        new DxfTextStyleTableRecord { Name = style.Key, FileName = style.Value }
                    );
                }
            }
        }
    }
}
