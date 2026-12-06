using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// <c>textbox</c>, which AutoCAD has before <c>vl-load-com</c> and the ActiveX bounding box of a text shares its measure
    /// with: the box of a text's words in the document's fonts, as the DXF layer measures them for <c>GeometricExtents</c>
    /// (check F1a of the DXF layer: the ink of the line for an SHX font, the pen's run for a TrueType one).
    /// </summary>
    internal sealed partial class LispActiveX
    {
        private void RegisterTextBox() => Lisp.Define("TEXTBOX", 1, 1, a => Lisp.OnOwner(() => TextBox(a[0])));

        /// <summary>
        /// <c>(textbox elist)</c> of a TEXT, ATTRIB, ATTDEF or MTEXT (AutoCAD 2021, GUI g2, probe3-details and probe8-r19-r112):
        /// the lower left and upper right corners of its words (an ATTDEF's tag, group 2) as though it stood unturned at its
        /// insertion point, relative to that point. Respects group overrides in <paramref name="list"/> and finds entities inside
        /// block definitions as well as model and paper space. Non-lists throw <c>bad argument type: consp</c>; lists with
        /// invalid DXF groups throw <c>bad DXF group</c>.
        /// </summary>
        private object TextBox(object list)
        {
            if (!(list is LispCons))
            {
                throw LispInterpreter.TypeError("consp", list);
            }

            if (!LispEntityData.TryRead(list, out List<KeyValuePair<int, object>> groups))
            {
                object cell = list;

                while (cell is LispCons item)
                {
                    if (!(item.Car is LispCons pair) || !(pair.Car is int))
                    {
                        throw new LispException("bad DXF group: " + LispInterpreter.Print(item.Car, true));
                    }

                    if (!LispEntityData.TryRead(new LispCons(item.Car, null), out _))
                    {
                        throw new LispException("bad DXF group: " + LispInterpreter.Print(item.Car, true));
                    }

                    cell = item.Cdr;
                }

                throw new LispException("bad DXF group: " + LispInterpreter.Print(cell, true));
            }

            GeoPoint3 at;
            DxfEntity copy;

            if (groups.Where(g => g.Key == -1).Select(g => g.Value).FirstOrDefault() is LispEntityName name)
            {
                string handle = State.Resolve(name.Handle);
                DxfItem found = LispDrawing.FindItem(Document, handle);

                if (found == null || IsNonEntityObject(handle, found))
                {
                    return null;
                }

                DxfEntity entity = DxfEntity.Of(found);

                // The words are measured on a copy turned back to nought with any alist overrides applied, as the entity is not touched.
                try
                {
                    copy = entity?.Clone();

                    if (copy is DxfDBText text)
                    {
                        ApplyTextOverrides(text, groups);
                        text.Rotation = 0.0;
                        at = text.Position;
                    }
                    else if (copy is DxfMText mtext)
                    {
                        ApplyMTextOverrides(mtext, groups);
                        mtext.Rotation = 0.0;
                        at = mtext.Location;
                    }
                    else
                    {
                        return null;
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException || exception is ArgumentException)
                {
                    return null;
                }
            }
            else if (!TryBuildSyntheticText(groups, out copy, out at))
            {
                return null;
            }

            GeoAabb3 box;

            try
            {
                using (Measuring())
                {
                    box = copy.GeometricExtents;
                }
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            if (box.IsEmpty || (box.Max - box.Min).Length <= Tolerance.Default.EqualPoint)
            {
                return null;
            }

            GeoPoint3 low = box.Min;
            GeoPoint3 high = box.Max;
            return LispInterpreter.ListOf(
                new object[]
                {
                    LispInterpreter.ListOf(new object[] { low.X - at.X + 0.0, low.Y - at.Y + 0.0, low.Z - at.Z + 0.0 }),
                    LispInterpreter.ListOf(
                        new object[] { high.X - at.X + 0.0, high.Y - at.Y + 0.0, high.Z - at.Z + 0.0 }
                    ),
                }
            );
        }

        private bool TryBuildSyntheticText(List<KeyValuePair<int, object>> groups, out DxfEntity copy, out GeoPoint3 at)
        {
            copy = null;
            at = GeoPoint3.Origin;
            string kind = null;
            string explicitStyle = null;

            foreach (KeyValuePair<int, object> group in groups)
            {
                if (group.Key == 0 && group.Value is string typeName)
                {
                    kind = typeName.Trim().ToUpperInvariant();
                }
                else if (group.Key == 7 && group.Value is string styleName)
                {
                    explicitStyle = styleName;
                }
            }

            if (explicitStyle != null && !Document.Database.TextStyleTable.Has(explicitStyle))
            {
                return false;
            }

            if (kind != null && kind != "TEXT" && kind != "ATTRIB" && kind != "ATTDEF" && kind != "MTEXT")
            {
                return false;
            }

            double defaultHeight = Document.Database.Textsize > 0.0 ? Document.Database.Textsize : 2.5;
            string defaultStyle = Document.Database.Textstyle;

            if (string.IsNullOrEmpty(defaultStyle) || !Document.Database.TextStyleTable.Has(defaultStyle))
            {
                defaultStyle = "Standard";
            }

            try
            {
                if (kind == "MTEXT")
                {
                    var mtext = (DxfMText)DxfEntity.Of(Document.Database.File.CopyOf(new DxfMText().Item));
                    mtext.TextHeight = defaultHeight;
                    mtext.TextStyleName = defaultStyle;
                    ApplyMTextOverrides(mtext, groups);

                    if (string.IsNullOrEmpty(mtext.Contents))
                    {
                        return false;
                    }

                    mtext.Rotation = 0.0;
                    copy = mtext;
                    at = mtext.Location;
                    return true;
                }

                DxfDBText template = kind == "ATTDEF" ? (DxfDBText)new DxfAttributeDefinition() : new DxfDBText();
                var text = (DxfDBText)DxfEntity.Of(Document.Database.File.CopyOf(template.Item));
                text.Height = defaultHeight;
                text.TextStyleName = defaultStyle;
                ApplyTextOverrides(text, groups);

                if (string.IsNullOrEmpty(text.TextString))
                {
                    return false;
                }

                text.Rotation = 0.0;
                copy = text;
                at = text.Position;
                return true;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                return false;
            }
        }

        private void ApplyTextOverrides(DxfDBText text, List<KeyValuePair<int, object>> groups)
        {
            // AutoCAD 2021 (probe8-r19-r112): textbox on an ATTDEF measures its tag (group 2), not its default value (group 1).
            bool isAttDef = text is DxfAttributeDefinition;
            string tag = text is DxfAttributeDefinition attdef ? attdef.Tag : null;

            foreach (KeyValuePair<int, object> group in groups)
            {
                switch (group.Key)
                {
                    case 1 when !isAttDef && group.Value is string words:
                        text.TextString = words;
                        break;
                    case 2 when isAttDef && group.Value is string tagWords:
                        tag = tagWords;
                        break;
                    case 40 when TryFiniteDouble(group.Value, out double height) && height > 0.0:
                        text.Height = height;
                        break;
                    case 41 when TryFiniteDouble(group.Value, out double width) && width > 0.0:
                        text.WidthFactor = width;
                        break;
                    case 51 when TryFiniteDouble(group.Value, out double oblique):
                        text.Oblique = oblique;
                        break;
                    case 7 when group.Value is string style && Document.Database.TextStyleTable.Has(style):
                        text.TextStyleName = Document.Database.TextStyleTable[style].Name;
                        break;
                }
            }

            if (isAttDef)
            {
                text.TextString = tag ?? string.Empty;
            }
        }

        private void ApplyMTextOverrides(DxfMText mtext, List<KeyValuePair<int, object>> groups)
        {
            StringBuilder chunks = null;
            string tail = null;

            foreach (KeyValuePair<int, object> group in groups)
            {
                switch (group.Key)
                {
                    case 3 when group.Value is string chunk:
                        (chunks ?? (chunks = new StringBuilder())).Append(chunk);
                        break;
                    case 1 when group.Value is string words:
                        tail = words;
                        break;
                    case 40 when TryFiniteDouble(group.Value, out double height) && height > 0.0:
                        mtext.TextHeight = height;
                        break;
                    case 41 when TryFiniteDouble(group.Value, out double width) && width >= 0.0:
                        mtext.Width = width;
                        break;
                    case 7 when group.Value is string style && Document.Database.TextStyleTable.Has(style):
                        mtext.TextStyleName = Document.Database.TextStyleTable[style].Name;
                        break;
                }
            }

            if (chunks != null || tail != null)
            {
                mtext.Contents = (chunks != null ? chunks.ToString() : string.Empty) + (tail ?? string.Empty);
            }
        }

        private static bool TryFiniteDouble(object value, out double number)
        {
            number =
                value is double real ? real
                : value is int whole ? whole
                : double.NaN;
            return !double.IsNaN(number) && !double.IsInfinity(number);
        }
    }
}
