using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Vector2d = OpenCAD2D.Geometry.Vector2d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The table of linetypes.</summary>
    [System.Reflection.DefaultMember("Item")]
    public sealed class LinetypeTable : SymbolTable
    {
        internal LinetypeTable(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>
    /// A linetype: a pattern of dashes, gaps and dots that may hold a text or a shape, as AutoCAD's
    /// <c>LinetypeTableRecord</c>. A dash length above nought draws, below nought leaves a gap, nought draws a dot.
    /// </summary>
    public class LinetypeTableRecord : SymbolTableRecord
    {
        // The most dashes a linetype of a drawing has.
        private const int Most = 12;

        // The styles given to the dashes of a linetype in no drawing; asked for one at a time.
        private Dictionary<int, ObjectId> _styles;

        /// <summary>Makes a linetype with no dashes, in no drawing: <see cref="SymbolTable.Add"/> puts it in one.</summary>
        public LinetypeTableRecord()
            : base(new DxfLinetypeTableRecord()) { }

        internal LinetypeTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        private DxfLinetypeTableRecord Linetype => (DxfLinetypeTableRecord)Dxf;

        /// <summary>Gets or sets the picture of the pattern in characters.</summary>
        public string AsciiDescription
        {
            get => Linetype.AsciiDescription ?? string.Empty;
            set => Change<DxfLinetypeTableRecord>(l => l.AsciiDescription = value ?? string.Empty);
        }

        /// <summary>Gets or sets the words that describe the linetype.</summary>
        public string Comments
        {
            get => Linetype.Comments ?? string.Empty;
            set => Change<DxfLinetypeTableRecord>(l => l.Comments = value ?? string.Empty);
        }

        /// <summary>Gets or sets whether the pattern is scaled to end on a dash (alignment S, else A).</summary>
        public bool IsScaledToFit
        {
            get => Linetype.IsScaledToFit;
            set => Change<DxfLinetypeTableRecord>(l => l.IsScaledToFit = value);
        }

        /// <summary>Gets or sets the length of the pattern, drawing units; it is not worked out from the dashes.</summary>
        public double PatternLength
        {
            get => Linetype.PatternLength;
            set => Change<DxfLinetypeTableRecord>(l => l.PatternLength = value);
        }

        /// <summary>Gets or sets how many dashes the pattern has, 0 to 12; another number changes nothing.</summary>
        public int NumDashes
        {
            get => Linetype.NumDashes;
            set
            {
                RequireWrite();

                if (value >= 0 && value <= Most)
                {
                    Change<DxfLinetypeTableRecord>(l => l.NumDashes = value);
                }
            }
        }

        private T Read<T>(Func<DxfLinetypeTableRecord, T> read)
        {
            T value = default;
            DxfLinetypeTableRecord linetype = Linetype;
            Refusals.Run(() => value = read(linetype));
            return value;
        }

        // As AutoCAD 2021: what is set on a dash that is not there is not kept, and nothing is said.
        private void SetDash(int index, Action<DxfLinetypeTableRecord> write)
        {
            RequireWrite();

            if (index >= 0 && index < Linetype.NumDashes)
            {
                Change(write);
            }
        }

        /// <summary>Gets the length of a dash.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <returns>The length, drawing units.</returns>
        public double DashLengthAt(int index) => Read(l => l.DashLengthAt(index));

        /// <summary>Sets the length of a dash.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <param name="value">The length: above nought drawn, below a gap, nought a dot.</param>
        public void SetDashLengthAt(int index, double value) => SetDash(index, l => l.SetDashLengthAt(index, value));

        /// <summary>Gets the text style of a dash that holds a text or shape.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <returns>The style; null where there is none.</returns>
        public ObjectId ShapeStyleAt(int index)
        {
            if (Home == null)
            {
                return _styles?.GetValueOrDefault(index) ?? ObjectId.Null;
            }

            DxfTextStyleTableRecord style = Read(l => l.ShapeStyleAt(index));
            return style == null ? ObjectId.Null : Home.IdOf(style);
        }

        /// <summary>Gives a dash the text style its text or shape is drawn with; what is no text style changes nothing.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <param name="id">The style.</param>
        public void SetShapeStyleAt(int index, ObjectId id)
        {
            if (id.Database?.Find(id.Number) is DxfTextStyleTableRecord style)
            {
                SetDash(index, l => l.SetShapeStyleAt(index, style));

                if (Home == null)
                {
                    (_styles ??= new Dictionary<int, ObjectId>())[index] = id;
                }
            }
        }

        /// <summary>Gets the number of the shape of a dash; 0 for none.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <returns>The number.</returns>
        public int ShapeNumberAt(int index) => Read(l => l.ShapeNumberAt(index));

        /// <summary>Sets the number of the shape of a dash.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <param name="shapeNumber">The number in the style's shape file.</param>
        public void SetShapeNumberAt(int index, int shapeNumber) =>
            SetDash(index, l => l.SetShapeNumberAt(index, shapeNumber));

        /// <summary>Gets how far the text or shape of a dash stands from the dash's end.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <returns>The offset, along and across the line, drawing units.</returns>
        public Vector2d ShapeOffsetAt(int index)
        {
            GeoVector2 offset = Read(l => l.ShapeOffsetAt(index));
            return new Vector2d(offset.X, offset.Y);
        }

        /// <summary>Sets how far the text or shape of a dash stands from the dash's end.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <param name="offset">The offset.</param>
        public void SetShapeOffsetAt(int index, Vector2d offset) =>
            SetDash(index, l => l.SetShapeOffsetAt(index, new GeoVector2(offset.X, offset.Y)));

        /// <summary>Gets the angle of the text or shape of a dash, radians.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <returns>The angle.</returns>
        public double ShapeRotationAt(int index) => Read(l => l.ShapeRotationAt(index));

        /// <summary>Sets the angle of the text or shape of a dash, radians.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <param name="rotation">The angle.</param>
        public void SetShapeRotationAt(int index, double rotation) =>
            SetDash(index, l => l.SetShapeRotationAt(index, rotation));

        /// <summary>Gets the scale of the text or shape of a dash.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <returns>The scale.</returns>
        public double ShapeScaleAt(int index) => Read(l => l.ShapeScaleAt(index));

        /// <summary>Sets the scale of the text or shape of a dash.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <param name="scale">The scale.</param>
        public void SetShapeScaleAt(int index, double scale) => SetDash(index, l => l.SetShapeScaleAt(index, scale));

        /// <summary>Gets the text of a dash; eNotApplicable where it has none.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <returns>The text.</returns>
        public string TextAt(int index)
        {
            string text = Read(l => l.TextAt(index));
            return !string.IsNullOrEmpty(text) ? text : throw new Exception(ErrorStatus.NotApplicable);
        }

        /// <summary>Sets the text of a dash.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <param name="value">The text; null or empty takes it away.</param>
        public void SetTextAt(int index, string value) =>
            SetDash(index, l => l.SetTextAt(index, value ?? string.Empty));

        /// <summary>Gets whether the angle of a dash's text or shape is measured from the X axis and not from the line.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <returns>True where it is.</returns>
        public bool ShapeIsUcsOrientedAt(int index) => Read(l => l.ShapeIsUcsOrientedAt(index));

        /// <summary>Sets whether the angle of a dash's text or shape is measured from the X axis.</summary>
        /// <param name="index">The dash, from 0.</param>
        /// <param name="isOriented">True for the X axis, false for the line.</param>
        public void SetShapeIsUcsOrientedAt(int index, bool isOriented) =>
            SetDash(index, l => l.SetShapeIsUcsOrientedAt(index, isOriented));
    }
}
