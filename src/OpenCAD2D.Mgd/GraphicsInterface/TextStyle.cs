using System;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.GraphicsInterface
{
    /// <summary>
    /// How words drawn by a tool look, as AutoCAD's <c>TextStyle</c> of the graphics system. The words are drawn in the font
    /// of the drawing's text style of <see cref="StyleName"/>, the current one's where there is none of the name, at the
    /// height, width and slant given here.
    /// </summary>
    public sealed class TextStyle : RXObject
    {
        /// <summary>Makes a style of height 2.5, width 1 and tracking 1.</summary>
        public TextStyle()
            : base(true)
        {
            TextSize = 2.5;
            XScale = 1.0;
            TrackingPercent = 1.0;
            FileName = string.Empty;
            BigFontFileName = string.Empty;
            StyleName = string.Empty;
            Font = new FontDescriptor(string.Empty, false, false, 0, 0);
        }

        /// <summary>Makes a style.</summary>
        /// <param name="fontName">The font's file.</param>
        /// <param name="bigFontName">The big font's file.</param>
        /// <param name="textSize">The height.</param>
        /// <param name="x">The width factor.</param>
        /// <param name="obliqueAngle">The slant, in radians.</param>
        /// <param name="trackingPercent">The spacing of the letters.</param>
        /// <param name="isBackward">Whether mirrored left to right.</param>
        /// <param name="isUpsideDown">Whether upside down.</param>
        /// <param name="isVertical">Whether written downwards.</param>
        /// <param name="isOverLined">Whether overlined.</param>
        /// <param name="isUnderlined">Whether underlined.</param>
        /// <param name="isStrikethrough">Whether struck through.</param>
        /// <param name="styleName">The name of the drawing's style.</param>
        public TextStyle(
            string fontName,
            string bigFontName,
            double textSize,
            double x,
            double obliqueAngle,
            double trackingPercent,
            bool isBackward,
            bool isUpsideDown,
            bool isVertical,
            bool isOverLined,
            bool isUnderlined,
            bool isStrikethrough,
            string styleName
        )
            : this()
        {
            FileName = fontName ?? string.Empty;
            BigFontFileName = bigFontName ?? string.Empty;
            TextSize = textSize;
            XScale = x;
            ObliquingAngle = obliqueAngle;
            TrackingPercent = trackingPercent;
            Backward = isBackward;
            UpsideDown = isUpsideDown;
            Vertical = isVertical;
            Overlined = isOverLined;
            Underlined = isUnderlined;
            Strikethrough = isStrikethrough;
            StyleName = styleName ?? string.Empty;
        }

        /// <summary>Gets or sets the font's file.</summary>
        public string FileName { get; set; }

        /// <summary>Gets or sets the big font's file.</summary>
        public string BigFontFileName { get; set; }

        /// <summary>Gets or sets the height of the letters.</summary>
        public double TextSize { get; set; }

        /// <summary>Gets or sets the width factor.</summary>
        public double XScale { get; set; }

        /// <summary>Gets or sets the slant, in radians.</summary>
        public double ObliquingAngle { get; set; }

        /// <summary>Gets or sets the spacing of the letters, 1 as made.</summary>
        public double TrackingPercent { get; set; }

        /// <summary>Gets or sets whether the words are mirrored left to right.</summary>
        public bool Backward { get; set; }

        /// <summary>Gets or sets whether the words are upside down.</summary>
        public bool UpsideDown { get; set; }

        /// <summary>Gets or sets whether the words are written downwards.</summary>
        public bool Vertical { get; set; }

        /// <summary>Gets or sets whether the words are overlined.</summary>
        public bool Overlined { get; set; }

        /// <summary>Gets or sets whether the words are underlined.</summary>
        public bool Underlined { get; set; }

        /// <summary>Gets or sets whether the words are struck through.</summary>
        public bool Strikethrough { get; set; }

        /// <summary>Gets or sets the name of the drawing's text style whose font is used.</summary>
        public string StyleName { get; set; }

        /// <summary>Gets or sets the TrueType face.</summary>
        public FontDescriptor Font { get; set; }

        /// <summary>Takes a text style of the working drawing; eKeyNotFound where it has none of the name.</summary>
        /// <param name="AcDbStyleName">The name.</param>
        public void FromTextStyleTableRecord(string AcDbStyleName)
        {
            DxfDatabase drawing = HostApplicationServices.WorkingDatabase?.Drawing;

            if (drawing == null || string.IsNullOrEmpty(AcDbStyleName) || !drawing.TextStyleTable.Has(AcDbStyleName))
            {
                throw new Exception(ErrorStatus.KeyNotFound);
            }

            Take(drawing.TextStyleTable[AcDbStyleName]);
        }

        /// <summary>Takes a text style of a drawing.</summary>
        /// <param name="AcDbStyleId">Its id.</param>
        public void FromTextStyleTableRecord(ObjectId AcDbStyleId)
        {
            if (AcDbStyleId.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            Take(
                AcDbStyleId.Database.Find(AcDbStyleId.Number) as DxfTextStyleTableRecord
                    ?? throw new Exception(ErrorStatus.NotThatKindOfClass)
            );
        }

        // A style of no fixed height keeps the height last used, as AutoCAD 2021 gives Standard 2.5.
        private void Take(DxfTextStyleTableRecord record)
        {
            StyleName = record.Name;
            FileName = record.FileName ?? string.Empty;
            BigFontFileName = record.BigFontFileName ?? string.Empty;
            double size = record.TextSize > 0.0 ? record.TextSize : record.PriorSize;
            TextSize = size > 0.0 ? size : 2.5;
            XScale = record.XScale;
            ObliquingAngle = record.ObliquingAngle;
            Backward = (record.FlagBits & 2) != 0;
            UpsideDown = (record.FlagBits & 4) != 0;
            Vertical = record.IsVertical;
        }

        /// <summary>
        /// Gives the box of words drawn in the style from the origin: <c>A%%dB</c> at height 5 in the txt font is about
        /// 13 by 5, and 25 by 5 where <paramref name="raw"/> keeps the codes as written.
        /// </summary>
        /// <param name="value1">The words.</param>
        /// <param name="includeSpaces">Not used: spaces count.</param>
        /// <param name="raw">Whether the words are taken as written.</param>
        /// <param name="context">What draws; null for the working drawing.</param>
        /// <returns>The box.</returns>
        public Extents2d ExtentsBox(string value1, bool includeSpaces, bool raw, WorldDraw context)
        {
            Database database = context?.Context.Database ?? HostApplicationServices.WorkingDatabase;

            if (database?.Document == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            using var text = new DBText();
            Dress(text, database, value1, raw);
            var measured = (DxfDBText)text.Dxf;
            double width = database.Measured(() => database.Document.TextWidth(measured));
            return new Extents2d(new Point2d(0.0, 0.0), new Point2d(width, TextSize));
        }

        // A % stands for itself where the words are raw.
        internal static string Words(string message, bool raw) =>
            raw ? (message ?? string.Empty).Replace("%", "%%%") : message ?? string.Empty;

        // Puts the style and the words on a text to be drawn or measured.
        internal void Dress(DBText text, Database database, string message, bool raw)
        {
            DxfDatabase drawing = database?.Drawing;
            var entity = (DxfDBText)text.Dxf;

            if (drawing != null)
            {
                entity.TextStyleName =
                    !string.IsNullOrEmpty(StyleName) && drawing.TextStyleTable.Has(StyleName)
                        ? drawing.TextStyleTable[StyleName].Name
                        : drawing.Textstyle;
            }

            text.Height = TextSize > 0.0 ? TextSize : 2.5;
            text.WidthFactor = XScale > 0.0 ? XScale : 1.0;
            text.Oblique = ObliquingAngle;
            text.IsMirroredInX = Backward;
            text.IsMirroredInY = UpsideDown;
            text.TextString = Words(message, raw);
        }
    }
}
