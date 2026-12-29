using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.DatabaseServices
{
    public sealed partial class Database
    {
        /// <summary>Gets the current dimension style with the drawing's variables over it, as a style in no drawing.</summary>
        /// <returns>The data, its name empty.</returns>
        public DimStyleTableRecord GetDimstyleData() => DataOf(Drawing.GetDimstyleData());

        /// <summary>Writes the variables of a dimension style into the drawing's; the current style stays.</summary>
        /// <param name="style">The data.</param>
        public void SetDimstyleData(DimStyleTableRecord style)
        {
            ArgumentNullException.ThrowIfNull(style);
            var data = (DxfDimStyleTableRecord)style.Dxf;
            Variable(() => Drawing.SetDimstyleData(data));
        }

        /// <summary>Gets the style a child style belongs to (<c>Standard$4</c> is of <c>Standard</c>); a parent is its own.</summary>
        /// <param name="childStyle">The child style.</param>
        /// <returns>The parent's id.</returns>
        public ObjectId GetDimensionStyleParentId(ObjectId childStyle)
        {
            string name = Named<DxfDimStyleTableRecord>(childStyle).Name;
            int dollar = name.LastIndexOf('$');
            return dollar > 0 && Drawing.DimStyleTable.Has(name.Substring(0, dollar))
                ? IdOf(Drawing.DimStyleTable[name.Substring(0, dollar)])
                : childStyle;
        }

        /// <summary>Gets the child style of a kind of dimension, or the parent where it has none.</summary>
        /// <param name="classDescriptor">The kind of dimension, or of a leader.</param>
        /// <param name="parentStyle">The parent style.</param>
        /// <returns>The id of the style the kind is drawn with.</returns>
        public ObjectId GetDimensionStyleChildId(RXClass classDescriptor, ObjectId parentStyle)
        {
            ArgumentNullException.ThrowIfNull(classDescriptor);
            string parent = Named<DxfDimStyleTableRecord>(parentStyle).Name;
            string child = ChildName(classDescriptor, parent);
            return child != null && Drawing.DimStyleTable.Has(child) ? IdOf(Drawing.DimStyleTable[child]) : parentStyle;
        }

        /// <summary>Gets the variables a new dimension of a kind takes: the current style's child, or the drawing's.</summary>
        /// <param name="classDescriptor">The kind of dimension, or of a leader.</param>
        /// <returns>The data.</returns>
        public DimStyleTableRecord GetDimensionStyleChildData(RXClass classDescriptor)
        {
            ArgumentNullException.ThrowIfNull(classDescriptor);
            string child = ChildName(classDescriptor, Drawing.Dimstyle);
            return child != null && Drawing.DimStyleTable.Has(child)
                ? DataOf(Drawing.DimStyleTable[child])
                : GetDimstyleData();
        }

        // The suffixes AutoCAD gives the child styles.
        private static string ChildName(RXClass kind, string parent)
        {
            string suffix = kind.Name switch
            {
                "AcDbRotatedDimension" or "AcDbAlignedDimension" => "$0",
                "AcDb2LineAngularDimension" or "AcDb3PointAngularDimension" => "$2",
                "AcDbDiametricDimension" => "$3",
                "AcDbRadialDimension" => "$4",
                "AcDbOrdinateDimension" => "$6",
                "AcDbLeader" => "$7",
                _ => null,
            };
            return suffix == null ? null : parent + suffix;
        }

        private DimStyleTableRecord DataOf(DxfDimStyleTableRecord record)
        {
            record.Name = string.Empty;
            var data = (DimStyleTableRecord)DBObject.Detached(record);
            data.NamedIn(this);
            return data;
        }
    }
}
