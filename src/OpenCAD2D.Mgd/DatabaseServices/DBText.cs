using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A single line of text, as AutoCAD's <c>DBText</c>. A new one takes TEXTSIZE and TEXTSTYLE of the drawing it is appended to.</summary>
    public class DBText : Entity
    {
        /// <summary>Makes an empty text at the origin, in no drawing.</summary>
        public DBText()
            : base(new DxfDBText()) { }

        internal DBText(Database database, ulong handle)
            : base(database, handle) { }

        private DxfDBText Text => (DxfDBText)Dxf;

        /// <summary>Gets or sets the words.</summary>
        public string TextString
        {
            get => Text.TextString;
            set => Change<DxfDBText>(text => text.TextString = value ?? string.Empty);
        }

        /// <summary>Gets or sets the point the text starts at.</summary>
        public Point3d Position
        {
            get
            {
                GeoPoint3 point = Text.Position;
                return new Point3d(point.X, point.Y, point.Z);
            }
            set => Change<DxfDBText>(text => text.Position = new GeoPoint3(value.X, value.Y, value.Z));
        }

        /// <summary>Gets or sets the height of the capitals, above 0; 0 before a new text is appended.</summary>
        public double Height
        {
            get => Home == null && (Set & Given.Height) == 0 ? 0.0 : Text.Height;
            set
            {
                Positive(value);
                Change<DxfDBText>(text => text.Height = value);
                Set |= Given.Height;
            }
        }

        /// <summary>Gets or sets the turn of the text, in radians counter-clockwise from the x axis.</summary>
        public double Rotation
        {
            get => Text.Rotation;
            set => Change<DxfDBText>(text => text.Rotation = value);
        }

        /// <summary>Gets or sets how wide the letters are against their height, above 0.</summary>
        public double WidthFactor
        {
            get => Text.WidthFactor;
            set
            {
                Positive(value);
                Change<DxfDBText>(text => text.WidthFactor = value);
            }
        }

        /// <summary>Gets the name of the text style.</summary>
        public string TextStyleName => Text.TextStyleName;

        private protected override void TakeOwnDefaults(DxfDatabase drawing)
        {
            DxfDBText text = Text;

            if ((Set & Given.Height) == 0 && drawing.Textsize > 0.0)
            {
                text.Height = drawing.Textsize;
            }

            text.TextStyleName = drawing.Textstyle;
        }

        private static void Positive(double value)
        {
            if (!(value > 0.0))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }
    }
}
