using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A feature control frame of a geometric tolerance, as AutoCAD's <c>FeatureControlFrame</c>.</summary>
    public class FeatureControlFrame : Entity
    {
        private Database _named;

        /// <summary>Makes an empty frame at the origin, in no drawing, of the current dimension style.</summary>
        public FeatureControlFrame()
            : base(new DxfTolerance())
        {
            string current = HostApplicationServices.WorkingDatabase?.Drawing.Dimstyle;

            if (current != null)
            {
                Frame.DimensionStyleName = current;
            }
        }

        /// <summary>Makes a frame, in no drawing.</summary>
        /// <param name="codes">What it says, with AutoCAD's codes for the symbols and <c>%%v</c> between the boxes.</param>
        /// <param name="insertionPoint">The middle of its left side, in world coordinates.</param>
        /// <param name="normalVector">The normal of its plane.</param>
        /// <param name="x">The direction it runs.</param>
        public FeatureControlFrame(string codes, Point3d insertionPoint, Vector3d normalVector, Vector3d x)
            : this()
        {
            Text = codes;
            Location = insertionPoint;
            SetOrientation(normalVector, x);
        }

        internal FeatureControlFrame(Database database, ulong handle)
            : base(database, handle) { }

        private DxfTolerance Frame => (DxfTolerance)Dxf;

        private Database Naming => Home ?? _named ?? HostApplicationServices.WorkingDatabase;

        /// <summary>Gets or sets what the frame says, with AutoCAD's codes.</summary>
        public virtual string Text
        {
            get => Frame.Text ?? string.Empty;
            set => Change<DxfTolerance>(t => t.Text = value ?? string.Empty);
        }

        /// <summary>Gets or sets the middle of the frame's left side.</summary>
        public virtual Point3d Location
        {
            get => Wrapping.From(Frame.Location);
            set => Change<DxfTolerance>(t => t.Location = Wrapping.To(value));
        }

        /// <summary>Gets the direction the frame runs.</summary>
        public virtual Vector3d Direction => Wrapping.From(Frame.Direction);

        /// <summary>Gets the normal of the frame's plane.</summary>
        public virtual Vector3d Normal => Wrapping.From(Frame.Normal);

        /// <summary>Turns the frame: its plane's normal and the direction it runs; parallel ones change nothing.</summary>
        /// <param name="norm">The normal.</param>
        /// <param name="dir">The direction.</param>
        public virtual void SetOrientation(Vector3d norm, Vector3d dir)
        {
            RequireWrite();

            if (norm.CrossProduct(dir).IsZeroLength())
            {
                return;
            }

            Change<DxfTolerance>(t =>
            {
                t.Normal = Wrapping.To(norm.GetNormal());
                t.Direction = Wrapping.To(dir.GetNormal());
            });
        }

        /// <summary>Gets or sets the dimension style; the null id gives the current one.</summary>
        public ObjectId DimensionStyle
        {
            get
            {
                string name = Frame.DimensionStyleName;
                Database drawing = Naming;
                return drawing != null && !string.IsNullOrEmpty(name) && drawing.Drawing.DimStyleTable.Has(name)
                    ? drawing.IdOf(drawing.Drawing.DimStyleTable[name])
                    : ObjectId.Null;
            }
            set
            {
                if (value.IsNull)
                {
                    value = Naming?.Dimstyle ?? ObjectId.Null;
                }

                DxfDimStyleTableRecord record = Wrapping.Record<DxfDimStyleTableRecord>(value, Home);

                if (record != null)
                {
                    _named = value.Database;
                    Change<DxfTolerance>(t => t.DimensionStyleName = record.Name);
                }
            }
        }

        /// <summary>Gets or sets the dimension style by its name.</summary>
        /// <exception cref="Runtime.Exception">eNullObjectPointer for a name of no style.</exception>
        public string DimensionStyleName
        {
            get => Frame.DimensionStyleName;
            set
            {
                if (value == null)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Database drawing = Naming;

                if (drawing == null || value.Length == 0 || !drawing.Drawing.DimStyleTable.Has(value))
                {
                    throw new Exception(ErrorStatus.NullObjectPointer);
                }

                DimensionStyle = drawing.IdOf(drawing.Drawing.DimStyleTable[value]);
            }
        }

        /// <summary>Gets the variables the frame is drawn with, as a dimension style in no drawing.</summary>
        /// <returns>The data.</returns>
        public DimStyleTableRecord GetDimstyleData()
        {
            DxfDimStyleTableRecord own = Frame.GetDimstyleData();
            own.Name = string.Empty;
            var data = (DimStyleTableRecord)Detached(own);
            data.NamedIn(Naming);
            return data;
        }

        /// <summary>Gets the four corners of the frame: top left, top right, bottom right, bottom left.</summary>
        /// <returns>The corners in world coordinates.</returns>
        public virtual Point3dCollection GetBoundingPoints()
        {
            GeoPoint3 at = Frame.Location;
            GeoVector3 along = Frame.Direction;
            GeoVector3 normal = Frame.Normal;
            var up = new GeoVector3(
                (normal.Y * along.Z) - (normal.Z * along.Y),
                (normal.Z * along.X) - (normal.X * along.Z),
                (normal.X * along.Y) - (normal.Y * along.X)
            );
            DxfDimStyleTableRecord style = Frame.GetDimstyleData();
            double half = style.Dimtxt * CadCommands.PositiveScale(style.Dimscale);
            double width = 0.0;

            // The width from the box in the world: a frame turned takes w |cos| + 2 h |sin| along X, and so along Y.
            if (!string.IsNullOrEmpty(Frame.Text))
            {
                GeoAabb3 box = Frame.GeometricExtents;
                double x = Math.Abs(along.X);
                double y = Math.Abs(along.Y);
                width =
                    x >= y
                        ? (box.Max.X - box.Min.X - (2.0 * half * y)) / x
                        : (box.Max.Y - box.Min.Y - (2.0 * half * x)) / y;
            }

            GeoPoint3 right = at + (along * width);
            var corners = new[] { at + (up * half), right + (up * half), right - (up * half), at - (up * half) };
            return new Point3dCollection(corners.Select(Wrapping.From).ToArray());
        }

        /// <summary>Gets the outline of the frame, as <see cref="GetBoundingPoints"/>.</summary>
        /// <returns>The corners in world coordinates.</returns>
        public virtual Point3dCollection GetBoundingPolyline() => GetBoundingPoints();
    }
}
