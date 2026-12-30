using System;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A plot style named by its object, as AutoCAD's <c>PlotStyleDescriptor</c>: how it is named, and by
    /// <see cref="PlotStyleNameType.PlotStyleNameById"/> the placeholder of the drawing's plot style names, such as that of
    /// <c>Normal</c> in the dictionary of <see cref="Database.PlotStyleNameDictionaryId"/>.
    /// </summary>
    public struct PlotStyleDescriptor
    {
        private readonly ObjectId _id;
        private readonly PlotStyleNameType _type;

        /// <summary>Makes a descriptor.</summary>
        /// <param name="id">The object of the plot style, read for PlotStyleNameById alone.</param>
        /// <param name="type">How the plot style is named.</param>
        public PlotStyleDescriptor(ObjectId id, PlotStyleNameType type)
        {
            _id = id;
            _type = type;
        }

        /// <summary>Gets the object of the plot style; null unless it is named by its object.</summary>
        public readonly ObjectId Id => _id;

        /// <summary>Gets how the plot style is named.</summary>
        public readonly PlotStyleNameType Type => _type;

        /// <summary>Tells whether an object is a descriptor alike.</summary>
        /// <param name="unmanagedObjPtr">The object.</param>
        /// <returns>True where it names the same way, by the same object.</returns>
        public override readonly bool Equals(object unmanagedObjPtr) =>
            unmanagedObjPtr is PlotStyleDescriptor other && other._type == _type && other._id == _id;

        /// <summary>A code of the descriptor for a hashed collection.</summary>
        /// <returns>The code.</returns>
        public override readonly int GetHashCode() => (_id.GetHashCode() * 397) ^ (int)_type;

        /// <summary>Writes the object and the way it is named.</summary>
        /// <returns>The words, as <c>((0),PlotStyleNameByBlock)</c>.</returns>
        public override readonly string ToString() => ToString(null);

        /// <summary>Writes the object and the way it is named.</summary>
        /// <param name="provider">Not used: the words hold no number of a culture.</param>
        /// <returns>The words.</returns>
        public readonly string ToString(IFormatProvider provider) => "(" + _id + "," + _type + ")";

        /// <summary>Tells whether two descriptors are alike.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where they are.</returns>
        public static bool operator ==(PlotStyleDescriptor a, PlotStyleDescriptor b) => a.Equals(b);

        /// <summary>Tells whether two descriptors differ.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>True where they do.</returns>
        public static bool operator !=(PlotStyleDescriptor a, PlotStyleDescriptor b) => !a.Equals(b);
    }

    public sealed partial class Database
    {
        /// <summary>
        /// Gets or sets the plot style new entities are given; by layer where the drawing says nothing. A drawing whose plot
        /// styles go by colour takes each way of naming too, as AutoCAD 2021's does.
        /// </summary>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for PlotStyleNameById with no id, eNotThatKindOfClass for an id of no plot style name.
        /// </exception>
        public PlotStyleDescriptor PlotStyleNameId
        {
            get => IsEmpty ? default : Described(Wrapping.Made(() => Drawing.PlotStyleNameId));
            set
            {
                if (value.Type == PlotStyleNameType.PlotStyleNameById && value.Id.IsNull)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                DxfPlotStyleDescriptor wanted = Named(value);
                Variable(() => Drawing.PlotStyleNameId = wanted);
            }
        }

        internal PlotStyleDescriptor Described(DxfPlotStyleDescriptor held) =>
            new PlotStyleDescriptor(held.Id == null ? ObjectId.Null : IdOf(held.Id), (PlotStyleNameType)(int)held.Type);

        // The library's descriptor of ours: the object is read by id alone, and is a plot style name of this drawing.
        internal DxfPlotStyleDescriptor Named(PlotStyleDescriptor value) =>
            new DxfPlotStyleDescriptor(
                value.Type == PlotStyleNameType.PlotStyleNameById && !value.Id.IsNull
                    ? PlotStyleEntry(value.Id, ErrorStatus.NotThatKindOfClass).Value
                    : null,
                (DxfPlotStyleNameType)(int)value.Type
            );

        // The entry of the drawing's plot style names an id is of; what else is named is refused with the status given.
        internal (string Name, DxfDBObject Value) PlotStyleEntry(ObjectId id, ErrorStatus otherwise)
        {
            DxfDBObject found = ReferenceEquals(id.Database, this) ? Find(id.Number) : null;
            DxfDBDictionary names = Drawing.PlotStyleNameDictionary;

            if (found != null && names != null)
            {
                foreach (DxfDBDictionaryEntry entry in names)
                {
                    if (entry.Value?.Handle == found.Handle)
                    {
                        return (entry.Key, found);
                    }
                }
            }

            throw new Exception(otherwise);
        }

        // The id of a plot style name; null where the drawing has none of it.
        internal ObjectId PlotStyleId(string name)
        {
            DxfDBDictionary names = string.IsNullOrEmpty(name) ? null : Drawing.PlotStyleNameDictionary;
            return names != null && names.Contains(name) ? IdOf(names.GetAt(name)) : ObjectId.Null;
        }

        internal bool IsVisualStyle(DxfDBObject held) =>
            Drawing.VisualStyleDictionary?.Any(entry => ReferenceEquals(entry.Value, held)) == true;
    }

    public abstract partial class Entity
    {
        /// <summary>Gets or sets the plot style by its object; by layer for an entity that names none.</summary>
        /// <exception cref="Runtime.Exception">
        /// ePlotStyleInColorDependentMode in a drawing whose plot styles go by colour, eNotThatKindOfClass for an id of no
        /// plot style name, eNoDatabase setting one of an entity in no drawing.
        /// </exception>
        public PlotStyleDescriptor PlotStyleNameId
        {
            get => Home == null ? default : Home.Described(Wrapping.Made(() => ((DxfEntity)Dxf).PlotStyleNameId));
            set
            {
                Database drawing = Home ?? throw new Exception(ErrorStatus.NoDatabase);

                if (drawing.Drawing.PlotStyleMode)
                {
                    throw new Exception(ErrorStatus.PlotStyleInColorDependentMode);
                }

                DxfPlotStyleDescriptor wanted = drawing.Named(value);
                Change<DxfEntity>(e => e.PlotStyleNameId = wanted);
            }
        }
    }
}
