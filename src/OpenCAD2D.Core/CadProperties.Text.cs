using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    public static partial class CadProperties
    {
        /// <summary>
        /// The Text alignment X, Y and Z rows of a TEXT or an attribute definition: the point a justified one is held by, or the
        /// second end of an aligned or fitted one; nought and read-only for one justified Left, as AutoCAD 2021 gives them.
        /// </summary>
        private static IEnumerable<CadPropertyRow> TextAlignmentRows(DxfDBText text, Formats f)
        {
            bool left = text.IsDefaultAlignment;
            GeoPoint3 Held() => left ? GeoPoint3.Origin : f.Point(text.AlignmentPoint);
            CadPropertyRow Row(string label, Func<double> value) =>
                new CadPropertyRow(label, RowText(label, () => Length(value())), left);

            yield return Row(Word.TextAlignmentX, () => Held().X);
            yield return Row(Word.TextAlignmentY, () => Held().Y);
            yield return Row(Word.TextAlignmentZ, () => Held().Z);
        }
    }
}
