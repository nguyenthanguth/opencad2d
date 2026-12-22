using System;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The writers of the rows of a TEXT and an attribute definition that move more than one value.</summary>
    public static partial class CadPropertyEditor
    {
        /// <summary>
        /// Gives a text a style as the Style row of AutoCAD 2021's Properties, CHANGE and MCP's edit_text do: the style's width
        /// factor, obliquing angle, backwards and upside down, and its height where the style has a fixed one. A text 5 high of
        /// width factor 0.5 given a style 7 high of width factor 0.8 is 7 high and 0.8 wide. An annotative style makes the text
        /// annotative and its height a paper height, 3 being 150 in the model at 1:50; a plain style makes an annotative text
        /// plain.
        /// </summary>
        internal static void ApplyStyle(DxfDatabase db, DxfDBText text, string name)
        {
            text.TextStyleName = name;

            // A drawing may be written with a style it has no record of, which the text keeps.
            if (!db.TextStyleTable.Has(name))
            {
                return;
            }

            DxfTextStyleTableRecord style = db.TextStyleTable[name];
            text.IsMirroredInX = (style.FlagBits & 2) != 0;
            text.IsMirroredInY = (style.FlagBits & 4) != 0;

            if (style.XScale > 0.0)
            {
                text.WidthFactor = style.XScale;
            }

            text.Oblique = style.ObliquingAngle;

            if (style.Annotative == DxfAnnotativeStates.True || text.Annotative == DxfAnnotativeStates.True)
            {
                CadCommands.TryUpdateFromStyle(db, text, Tolerance.Default, true);
            }
            else if (style.TextSize > 0.0)
            {
                text.Height = style.TextSize;
            }

            if (CadCommands.IsSpanned(text))
            {
                CadCommands.RefitSpanned(CadDocument.Showing(db), text);
            }
        }

        /// <summary>
        /// Gives a text a style (<see cref="ApplyStyle"/>) as the Style row does: an annotative one of several scales keeps the
        /// words of the current scale by their point, and one made plain is left as that scale shows it.
        /// </summary>
        internal static void GiveStyle(CadDocument document, DxfDBText text, string name)
        {
            Action<DxfEntity> each = e => ApplyStyle(document.Database, (DxfDBText)e, name);

            if (!WriteAnnotative(document, "Style", name, text, each))
            {
                each(text);
            }
        }

        /// <summary>
        /// Writes a text backwards or upside down, or not: an aligned or fitted one written backwards is turned half round, as
        /// AutoCAD 2021 turns it. A justified one is placed anew by the edit (<see cref="CadCommands.RealignIfDriven"/>).
        /// </summary>
        private static void Mirror(DxfDatabase db, DxfDBText text, bool backward, bool on)
        {
            if (backward)
            {
                text.IsMirroredInX = on;
            }
            else
            {
                text.IsMirroredInY = on;
            }

            if (CadCommands.IsSpanned(text))
            {
                CadCommands.RefitSpanned(CadDocument.Showing(db), text);
            }
        }

        /// <summary>
        /// Moves a text by its Position row. An aligned or fitted one moves the first end of its baseline alone and is fitted
        /// again, as AutoCAD 2021 does; its Z moves the whole text.
        /// </summary>
        private static void MovePosition(DxfDatabase db, DxfDBText text, string label, double value)
        {
            GeoVector3 by = text.Position.GetVectorTo(Moved(text.Position, label, value));

            if (CadCommands.IsSpanned(text) && !label.EndsWith("Z", StringComparison.Ordinal))
            {
                text.Position = Moved(text.Position, label, value);
                CadCommands.RefitSpanned(CadDocument.Showing(db), text);
                return;
            }

            Shift(text, by.X, by.Y, by.Z);
        }

        /// <summary>
        /// Moves the alignment point of a text by its Text alignment row: a justified one follows it, an aligned or fitted one
        /// is fitted again to its two points; its Z moves the whole text.
        /// </summary>
        private static void MoveAlignment(DxfDatabase db, DxfDBText text, string label, double value)
        {
            if (label.EndsWith("Z", StringComparison.Ordinal))
            {
                Shift(text, 0.0, 0.0, value - text.AlignmentPoint.Z);
                return;
            }

            text.AlignmentPoint = Moved(text.AlignmentPoint, label, value);

            if (CadCommands.IsSpanned(text))
            {
                CadCommands.RefitSpanned(CadDocument.Showing(db), text);
            }
            else
            {
                CadCommands.RealignDbText(CadDocument.Showing(db), text);
            }
        }
    }
}
