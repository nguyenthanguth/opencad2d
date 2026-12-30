using GeometryHelper.Dxf;
using OpenCAD2D.Geometry;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// An object of another program kept in the drawing, such as a range of a spreadsheet, as AutoCAD's <c>Ole2Frame</c>. It
    /// is read, moved, copied and erased; none is made.
    /// </summary>
    public partial class Ole2Frame : Entity
    {
        internal Ole2Frame(Database database, ulong handle)
            : base(database, handle) { }

        private DxfOle2Frame Own => (DxfOle2Frame)Dxf;

        /// <summary>Gets the upper left corner of the frame.</summary>
        public virtual Point3d Location => Wrapping.From(Own.Location);

        /// <summary>Gets or sets the width of the frame.</summary>
        public double WcsWidth
        {
            get => Own.WcsWidth;
            set => Change<DxfOle2Frame>(o => o.WcsWidth = value);
        }

        /// <summary>Gets or sets the height of the frame.</summary>
        public double WcsHeight
        {
            get => Own.WcsHeight;
            set => Change<DxfOle2Frame>(o => o.WcsHeight = value);
        }

        /// <summary>Gets the angle of the frame.</summary>
        public double Rotation => Own.Rotation;

        /// <summary>Gets or sets the width as a percentage of the size the object was placed at.</summary>
        public double ScaleWidth
        {
            get => Own.ScaleWidth;
            set => Change<DxfOle2Frame>(o => o.ScaleWidth = value);
        }

        /// <summary>Gets or sets the height as a percentage of the size the object was placed at.</summary>
        public double ScaleHeight
        {
            get => Own.ScaleHeight;
            set => Change<DxfOle2Frame>(o => o.ScaleHeight = value);
        }

        /// <summary>Gets or sets whether the width and height change together.</summary>
        public bool LockAspect
        {
            get => Own.LockAspect;
            set => Change<DxfOle2Frame>(o => o.LockAspect = value);
        }

        /// <summary>Gets or sets the quality the object is plotted in.</summary>
        public virtual byte OutputQuality
        {
            get => Own.OutputQuality;
            set => Change<DxfOle2Frame>(o => o.OutputQuality = value);
        }

        /// <summary>Gets the quality chosen by what the object is.</summary>
        public byte AutoOutputQuality => Own.AutoOutputQuality;

        /// <summary>Gets or sets the corners of the frame, which stands along x and y.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for corners that are no upright rectangle.</exception>
        public virtual Rectangle3d Position3d
        {
            get
            {
                DxfRectangle3d at = Own.Position3d;
                return new Rectangle3d(
                    Wrapping.From(at.UpperLeft),
                    Wrapping.From(at.UpperRight),
                    Wrapping.From(at.LowerLeft),
                    Wrapping.From(at.LowerRight)
                );
            }
            set =>
                Change<DxfOle2Frame>(o =>
                    o.Position3d = new DxfRectangle3d(
                        Wrapping.To(value.UpperLeft),
                        Wrapping.To(value.UpperRight),
                        Wrapping.To(value.LowerLeft),
                        Wrapping.To(value.LowerRight)
                    )
                );
        }

        /// <summary>Gets whether the object is linked, embedded or a picture.</summary>
        public virtual ItemType Type => (ItemType)Own.Type;

        /// <summary>Gets the name of the kind of object, as its program names it.</summary>
        public virtual string UserType => Own.UserType;

        /// <summary>Gets whether the object is linked to a file.</summary>
        public virtual bool IsLinked => Own.IsLinked;

        /// <summary>Gets the name of the linked file.</summary>
        public virtual string LinkName => Own.LinkName;

        /// <summary>Gets the path of the linked file.</summary>
        public virtual string LinkPath => Own.LinkPath;
    }
}
