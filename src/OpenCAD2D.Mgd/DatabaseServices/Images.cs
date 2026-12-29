using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Matrix3d = OpenCAD2D.Geometry.Matrix3d;
using Path = System.IO.Path;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector2d = OpenCAD2D.Geometry.Vector2d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A picture in a drawing, as AutoCAD's <c>Image</c>: the base of <see cref="RasterImage"/>.</summary>
    public class Image : Entity
    {
        private protected Image(DxfEntity own)
            : base(own) { }

        private protected Image(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>
    /// A picture file shown in a drawing, as AutoCAD's <c>RasterImage</c>: add its <see cref="RasterImageDef"/> to the
    /// drawing's image dictionary, set <see cref="ImageDefId"/> and <see cref="Orientation"/>, append it, then
    /// <see cref="AssociateRasterDef"/>.
    /// </summary>
    public class RasterImage : Image
    {
        /// <summary>Makes an image of no picture, in no drawing.</summary>
        public RasterImage()
            : base(Blank()) { }

        private protected RasterImage(DxfEntity own)
            : base(own) { }

        internal RasterImage(Database database, ulong handle)
            : base(database, handle) { }

        private DxfRasterImage Own => (DxfRasterImage)Dxf;

        // The library's image is made of a definition of a drawing: one of a square pixel, kept in a drawing of our own,
        // stands for none until one is given.
        private static readonly Lazy<DxfRasterImageDef> None = new Lazy<DxfRasterImageDef>(() =>
        {
            var spare = new DxfDatabase("AC1032");
            var made = new DxfRasterImageDef("none", new GeoVector2(1.0, 1.0));
            DxfRasterImageDef.CreateImageDictionary(spare).SetAt("none", made);
            return made;
        });

        private static DxfRasterImage Blank() => new DxfRasterImage(None.Value);

        // An image that was never given a picture is not put in a drawing: it would take the spare definition along.
        internal void RequirePicture()
        {
            if (this is not Wipeout && Home == null && ReferenceEquals(Own.ImageDef, None.Value))
            {
                throw new Exception(ErrorStatus.NotApplicable, "Give the image its ImageDefId before appending it.");
            }
        }

        /// <summary>Gets or sets the image definition; null while there is none.</summary>
        public virtual ObjectId ImageDefId
        {
            get =>
                Home != null && Own.ImageDef is { Handle: not null } definition ? Home.IdOf(definition) : _definition;
            set
            {
                if (value.IsNull)
                {
                    throw new Exception(ErrorStatus.NullObjectId);
                }

                var definition =
                    value.Database.Find(value.Number) as DxfRasterImageDef
                    ?? throw new Exception(ErrorStatus.NotThatKindOfClass);
                Change<DxfRasterImage>(i => i.AssociateRasterDef(definition));
                _definition = value;
            }
        }

        private ObjectId _definition;

        // A copy is in no drawing, where the definition is known by the id alone.
        private protected override DBObject AsCopied(DBObject copy)
        {
            if (copy is RasterImage image && copy is not Wipeout)
            {
                image._definition = ImageDefId;
            }

            return copy;
        }

        /// <summary>Has no plane to give, as AutoCAD 2021 gives none of an image.</summary>
        /// <returns>Nothing.</returns>
        /// <exception cref="Runtime.Exception">eNotApplicable.</exception>
        public override Plane GetPlane() => throw new Exception(ErrorStatus.NotApplicable);

        /// <summary>Takes the picture of a definition that is in the image dictionary.</summary>
        /// <param name="definition">The definition.</param>
        public virtual void AssociateRasterDef(RasterImageDef definition)
        {
            ArgumentNullException.ThrowIfNull(definition);
            ImageDefId = definition.ObjectId;
        }

        /// <summary>Gets the name the definition has in the image dictionary; setting it renames the definition.</summary>
        public string Name
        {
            get => Own.Name ?? string.Empty;
            set => Change<DxfRasterImage>(i => i.Name = value);
        }

        /// <summary>Gets the path of the picture file.</summary>
        public string Path => Own.Path ?? string.Empty;

        /// <summary>Gets or sets the corner the picture starts at and its two sides.</summary>
        public virtual CoordinateSystem3d Orientation
        {
            get
            {
                Own.GetOrientation(out GeoPoint3 origin, out GeoVector3 u, out GeoVector3 v);
                return new CoordinateSystem3d(Wrapping.From(origin), Wrapping.From(u), Wrapping.From(v));
            }
            set
            {
                GeoPoint3 origin = Wrapping.To(value.Origin);
                GeoVector3 u = Wrapping.To(value.Xaxis);
                GeoVector3 v = Wrapping.To(value.Yaxis);
                Change<DxfRasterImage>(i => i.SetOrientation(origin, u, v));
            }
        }

        /// <summary>Gets the corner opposite the one the picture starts at, as AutoCAD 2021 gives it.</summary>
        public Point3d Position
        {
            get
            {
                CoordinateSystem3d frame = Orientation;
                return frame.Origin + frame.Xaxis + frame.Yaxis;
            }
        }

        /// <summary>Gets the length of the side along the picture's width.</summary>
        public double Width => Own.Width;

        /// <summary>Gets the length of the side along the picture's height.</summary>
        public double Height => Own.Height;

        /// <summary>Gets the pixels across.</summary>
        public double ImageWidth => Own.ImageWidth;

        /// <summary>Gets the pixels up.</summary>
        public double ImageHeight => Own.ImageHeight;

        /// <summary>Gets the pixels across and up.</summary>
        /// <param name="getCachedValue">Whether the image's own count, not the definition's.</param>
        /// <returns>The pixels.</returns>
        public virtual Vector2d ImageSize(bool getCachedValue)
        {
            GeoVector2 size = Own.ImageSize(getCachedValue);
            return new Vector2d(size.X, size.Y);
        }

        /// <summary>Gets or sets the angle of the bottom edge, in radians.</summary>
        public double Rotation
        {
            get => Own.Rotation;
            set => Change<DxfRasterImage>(i => i.Rotation = value);
        }

        /// <summary>Gets the insertion scales: the width, and the height over the pixels' shape.</summary>
        public virtual Vector2d Scale => new Vector2d(Width, Height * ImageWidth / ImageHeight);

        /// <summary>Gets what takes a point of the picture, in pixels down from its top left, to the world.</summary>
        public virtual Matrix3d PixelToModelTransform => Wrapping.From(Own.PixelToModelTransform);

        /// <summary>Gets or sets how the image is shown.</summary>
        public virtual ImageDisplayOptions DisplayOptions
        {
            get => (ImageDisplayOptions)Own.DisplayOptions;
            set => Change<DxfRasterImage>(i => i.DisplayOptions = (DxfImageDisplayOptions)value);
        }

        /// <summary>Gets or sets whether the picture is shown, or its frame alone.</summary>
        public bool ShowImage
        {
            get => Own.ShowImage;
            set => Change<DxfRasterImage>(i => i.ShowImage = value);
        }

        /// <summary>Gets or sets whether the picture's transparent pixels show what is under.</summary>
        public bool ImageTransparency
        {
            get => Own.ImageTransparency;
            set => Change<DxfRasterImage>(i => i.ImageTransparency = value);
        }

        /// <summary>Gets or sets whether the image is cut to its boundary.</summary>
        public virtual bool IsClipped
        {
            get => Own.IsClipped;
            set => Change<DxfRasterImage>(i => i.IsClipped = value);
        }

        /// <summary>Gets or sets the brightness, 0 to 100, 50 at first.</summary>
        public virtual byte Brightness
        {
            get => Own.Brightness;
            set => Change<DxfRasterImage>(i => i.Brightness = Percent(value));
        }

        /// <summary>Gets or sets the contrast, 0 to 100, 50 at first.</summary>
        public virtual byte Contrast
        {
            get => Own.Contrast;
            set => Change<DxfRasterImage>(i => i.Contrast = Percent(value));
        }

        /// <summary>Gets or sets the fade, 0 to 100, 0 at first.</summary>
        public virtual byte Fade
        {
            get => Own.Fade;
            set => Change<DxfRasterImage>(i => i.Fade = Percent(value));
        }

        /// <summary>Gets the shape of the clip boundary.</summary>
        public virtual ClipBoundaryType ClipBoundaryType =>
            this is not Wipeout && Home == null && ReferenceEquals(Own.ImageDef, None.Value)
                ? ClipBoundaryType.Invalid
                : (ClipBoundaryType)Own.ClipBoundaryType;

        /// <summary>Gets the clip boundary in pixels, closed.</summary>
        /// <returns>The points.</returns>
        public virtual Point2dCollection GetClipBoundary()
        {
            var points = new Point2dCollection();

            foreach (GeoPoint2 point in Own.GetClipBoundary())
            {
                points.Add(Point2d.From(point));
            }

            return points;
        }

        /// <summary>
        /// Cuts the image to a boundary given in pixels: a rectangle of five points, or a polygon, both closed.
        /// </summary>
        /// <param name="type">Rectangle or Poly.</param>
        /// <param name="clipBoundaryVertices">The points, the first again at the end.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for a boundary that is not closed.</exception>
        public virtual void SetClipBoundary(ClipBoundaryType type, Point2dCollection clipBoundaryVertices)
        {
            ArgumentNullException.ThrowIfNull(clipBoundaryVertices);
            List<GeoPoint2> points = clipBoundaryVertices.Cast<Point2d>().Select(p => p.ToGeo()).ToList();

            if (
                (type != ClipBoundaryType.Rectangle && type != ClipBoundaryType.Poly)
                || points.Count < 4
                || (type == ClipBoundaryType.Rectangle && points.Count != 5)
                || points[0].DistanceTo(points[^1]) > GeometryHelper.Tolerance.Default.EqualPoint
            )
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Change<DxfRasterImage>(i => i.SetClipBoundary((DxfClipBoundaryType)type, points));
        }

        /// <summary>Makes the boundary the whole picture.</summary>
        public virtual void SetClipBoundaryToWholeImage() =>
            Change<DxfRasterImage>(i => i.SetClipBoundaryToWholeImage());

        /// <summary>Gets the corners of what is shown, closed.</summary>
        /// <returns>The points.</returns>
        public virtual Point3dCollection GetVertices()
        {
            var points = new Point3dCollection();

            foreach (GeoPoint3 point in Own.GetVertices())
            {
                points.Add(Wrapping.From(point));
            }

            return points;
        }

        private static byte Percent(byte value) => value <= 100 ? value : throw new Exception(ErrorStatus.InvalidInput);
    }

    /// <summary>An area that hides what is under it, as AutoCAD's <c>Wipeout</c>.</summary>
    public class Wipeout : RasterImage
    {
        /// <summary>Makes a wipeout of nothing, in no drawing: <see cref="SetFrom"/> gives it its area.</summary>
        public Wipeout()
            : base(new DxfWipeout()) { }

        internal Wipeout(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets whether the drawing shows the frames of wipeouts.</summary>
        public bool HasFrame =>
            Home != null && DxfWipeoutVariables.GetWipeoutVariables(Home.Drawing)?.ShowFrames != false;

        /// <summary>Gives the wipeout its area: points of a plane through the origin, the first again at the end.</summary>
        /// <param name="points">The corners, three or more, closed.</param>
        /// <param name="normal">The normal of the plane.</param>
        /// <exception cref="Runtime.Exception">eNullExtents for points that enclose nothing.</exception>
        public void SetFrom(Point2dCollection points, Vector3d normal)
        {
            ArgumentNullException.ThrowIfNull(points);
            List<GeoPoint2> corners = points.Cast<Point2d>().Select(p => p.ToGeo()).ToList();

            if (!Encloses(corners))
            {
                throw new Exception(ErrorStatus.NullExtents);
            }

            // AutoCAD 2021 takes corners that do not come back to the first and closes them.
            if (corners[0].DistanceTo(corners[^1]) > GeometryHelper.Tolerance.Default.EqualPoint)
            {
                corners.Add(corners[0]);
            }

            Change<DxfWipeout>(w => w.SetFrom(corners, Wrapping.To(normal)));
        }

        // Whether some corner stands off the line from the first to the one farthest from it.
        private static bool Encloses(List<GeoPoint2> corners)
        {
            double close = GeometryHelper.Tolerance.Default.EqualPoint;

            if (corners.Count < 3)
            {
                return false;
            }

            GeoPoint2 first = corners[0];
            GeoPoint2 far = corners.MaxBy(first.DistanceTo);
            double length = first.DistanceTo(far);
            return length > close
                && corners.Exists(c =>
                    Math.Abs((far.X - first.X) * (c.Y - first.Y) - (far.Y - first.Y) * (c.X - first.X)) / length > close
                );
        }
    }

    /// <summary>
    /// The picture file of an image, kept in the drawing's image dictionary, as AutoCAD's <c>RasterImageDef</c>. Its file's
    /// pixels are read where the file is set.
    /// </summary>
    public class RasterImageDef : DBObject
    {
        /// <summary>Makes a definition of no file, in no drawing.</summary>
        public RasterImageDef()
            : base(new DxfRasterImageDef("none", new GeoVector2(1.0, 1.0))) { }

        internal RasterImageDef(Database database, ulong handle)
            : base(database, handle) { }

        private DxfRasterImageDef Own => (DxfRasterImageDef)Dxf;

        private bool _given;

        private bool Has => Home != null || _given;

        /// <summary>
        /// Gets or sets the path of the picture file, kept as it is written. Setting it reads the picture's pixels and
        /// resolution; ".\\pic.png" is looked for in the folder of the drawing, as AutoCAD 2021 does.
        /// </summary>
        /// <exception cref="Runtime.Exception">eFileAccessErr for a file that is no readable picture.</exception>
        public virtual string SourceFileName
        {
            get => Has ? Own.SourceFileName : string.Empty;
            set
            {
                ArgumentNullException.ThrowIfNull(value);

                if (
                    !CadImageFile.TryRead(
                        Found(value),
                        out int width,
                        out int height,
                        out double millimetresX,
                        out double millimetresY
                    )
                )
                {
                    throw new Exception(ErrorStatus.FileAccessErr);
                }

                RequireWrite();

                if (Home != null)
                {
                    Change<DxfRasterImageDef>(d => d.SourceFileName = value);
                    return;
                }

                var made = new DxfRasterImageDef(value, new GeoVector2(width, height));
                double perPixel = 1.0 / width;
                made.ResolutionMMPerPixel =
                    millimetresX > 0.0 && millimetresY > 0.0
                        ? new GeoVector2(millimetresX, millimetresY)
                        : new GeoVector2(perPixel, perPixel);
                made.IsLoaded = false;
                Remake(made);
                _given = true;
            }
        }

        /// <summary>Gets or sets the file the picture is read from: <see cref="SourceFileName"/> where it is there.</summary>
        public virtual string ActiveFileName
        {
            get => Found(SourceFileName) is var file && File.Exists(file) ? file : string.Empty;
            set => SourceFileName = value;
        }

        // A path that is not a full one is one from the folder of the drawing, where there is such a file.
        private string Found(string path)
        {
            string folder = (Home ?? HostApplicationServices.WorkingDatabase)?.Filename;
            string there = Path.IsPathRooted(path)
                ? null
                : CadDataSource.Resolve(path, string.IsNullOrEmpty(folder) ? null : Path.GetDirectoryName(folder));
            return there != null && File.Exists(there) ? there : path;
        }

        /// <summary>Gets the pixels across and up.</summary>
        public virtual Vector2d Size
        {
            get
            {
                GeoVector2 size = Has ? Own.Size : default;
                return new Vector2d(size.X, size.Y);
            }
        }

        /// <summary>Gets or sets the millimetres a pixel is across and up.</summary>
        public virtual Vector2d ResolutionMMPerPixel
        {
            get
            {
                GeoVector2 value = Has ? Own.ResolutionMMPerPixel : default;
                return new Vector2d(value.X, value.Y);
            }
            set => Change<DxfRasterImageDef>(d => d.ResolutionMMPerPixel = new GeoVector2(value.X, value.Y));
        }

        /// <summary>Gets or sets the unit the resolution is of.</summary>
        public virtual Unit ResolutionUnits
        {
            get => (Unit)Own.ResolutionUnits;
            set => Change<DxfRasterImageDef>(d => d.ResolutionUnits = (DxfUnit)value);
        }

        /// <summary>Gets whether the picture is to be read.</summary>
        public virtual bool IsLoaded => Has && Own.IsLoaded;

        /// <summary>Has the picture read.</summary>
        /// <exception cref="Runtime.Exception">eFileAccessErr where there is no file.</exception>
        public virtual void Load()
        {
            RequireWrite();

            if (!File.Exists(Found(SourceFileName)))
            {
                throw new Exception(ErrorStatus.FileAccessErr);
            }

            Loaded(true);
        }

        /// <summary>Has the picture not read.</summary>
        /// <param name="modifyDatabase">Whether the drawing keeps it so.</param>
        public virtual void Unload(bool modifyDatabase)
        {
            RequireWrite();

            if (modifyDatabase)
            {
                Loaded(false);
            }
        }

        // The library takes this of a definition in no drawing alone; one in a drawing is read as the drawing has it.
        private void Loaded(bool loaded)
        {
            if (Home == null)
            {
                Own.IsLoaded = loaded;
            }
        }

        /// <summary>Gets how many images show the definition.</summary>
        /// <param name="locked">Whether one of them is on a locked layer.</param>
        /// <returns>The count.</returns>
        public virtual int GetEntityCount(out bool locked)
        {
            bool held = false;
            int count = Home == null ? 0 : Own.GetEntityCount(out held);
            locked = held;
            return count;
        }

        /// <summary>Gets the drawing's image dictionary.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>Its id; null where the drawing has none.</returns>
        public static ObjectId GetImageDictionary(Database database)
        {
            ArgumentNullException.ThrowIfNull(database);
            DxfDBDictionary found = DxfRasterImageDef.GetImageDictionary(database.Drawing);
            return found == null ? ObjectId.Null : database.IdOf(found);
        }

        /// <summary>Gets the drawing's image dictionary, made where it has none.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>Its id.</returns>
        public static ObjectId CreateImageDictionary(Database database)
        {
            ObjectId found = GetImageDictionary(database);

            if (!found.IsNull)
            {
                return found;
            }

            var made = new DBDictionary();
            using (Transaction tr = database.TransactionManager.StartTransaction())
            {
                var root = (DBDictionary)tr.GetObject(database.NamedObjectsDictionaryId, OpenMode.ForWrite);
                root.SetAt("ACAD_IMAGE_DICT", made);
                tr.AddNewlyCreatedDBObject(made, true);
                tr.Commit();
            }

            return made.ObjectId;
        }

        /// <summary>Gets a name for a picture file that the image dictionary does not have yet: "pic", then "pic_1".</summary>
        /// <param name="imageDictionary">The dictionary.</param>
        /// <param name="newImagePathName">The file.</param>
        /// <returns>The name.</returns>
        public static string SuggestName(DBDictionary imageDictionary, string newImagePathName)
        {
            ArgumentNullException.ThrowIfNull(imageDictionary);
            ArgumentNullException.ThrowIfNull(newImagePathName);
            string name = Path.GetFileNameWithoutExtension(newImagePathName);
            string free = name;

            for (int i = 1; imageDictionary.Contains(free); i++)
            {
                free = name + "_" + i;
            }

            return free;
        }
    }

    /// <summary>What a drawing keeps of how its images are shown, as AutoCAD's <c>RasterVariables</c>.</summary>
    public class RasterVariables : DBObject
    {
        internal RasterVariables(Database database, ulong handle)
            : base(database, handle) { }

        private DxfRasterVariables Own => (DxfRasterVariables)Dxf;

        /// <summary>Gets or sets whether the frames of images are shown.</summary>
        public virtual FrameSetting ImageFrame
        {
            get => (FrameSetting)Own.ImageFrame;
            set => Change<DxfRasterVariables>(v => v.ImageFrame = (DxfFrameSetting)value);
        }

        /// <summary>Gets or sets the quality images are shown in.</summary>
        public virtual ImageQuality ImageQuality
        {
            get => (ImageQuality)Own.ImageQuality;
            set => Change<DxfRasterVariables>(v => v.ImageQuality = (DxfImageQuality)value);
        }

        /// <summary>Gets or sets the unit images are scaled in.</summary>
        public virtual Unit UserScale
        {
            get => (Unit)Own.UserScale;
            set => Change<DxfRasterVariables>(v => v.UserScale = (DxfUnit)value);
        }
    }
}
