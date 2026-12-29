using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Matrix3d = OpenCAD2D.Geometry.Matrix3d;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The file and sheet an underlay shows, as AutoCAD's <c>UnderlayDefinition</c>.</summary>
    public abstract class UnderlayDefinition : DBObject
    {
        private protected UnderlayDefinition(DxfDBObject own)
            : base(own) { }

        private protected UnderlayDefinition(Database database, ulong handle)
            : base(database, handle) { }

        private string _source = string.Empty;
        private string _item = string.Empty;

        // PDF is the one kind of underlay the library reads.
        private DxfPdfDefinition Own => (DxfPdfDefinition)Dxf;

        /// <summary>Gets or sets the path of the file.</summary>
        public string SourceFileName
        {
            get => Home == null ? _source : Own.SourceFileName;
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                RequireWrite();

                if (Home == null)
                {
                    _source = value;
                    Fresh();
                }
                else
                {
                    Change<DxfPdfDefinition>(d => d.SourceFileName = value);
                }
            }
        }

        /// <summary>Gets or sets the sheet: a PDF's page number, chosen before the definition is added.</summary>
        public string ItemName
        {
            get => Home == null ? _item : Own.ItemName;
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                RequireWrite();

                if (Home != null)
                {
                    throw new Exception(
                        ErrorStatus.NotImplementedYet,
                        "A page is chosen before the definition is added."
                    );
                }

                _item = value;
                Fresh();
            }
        }

        /// <summary>Gets whether the underlay is shown.</summary>
        public bool Loaded => Own.IsLoaded && File.Exists(SourceFileName);

        /// <summary>Gets the file that is there to be read; empty where it is not.</summary>
        public string ActiveFileName => File.Exists(SourceFileName) ? SourceFileName : string.Empty;

        /// <summary>Has the underlay shown.</summary>
        /// <param name="password">The file's password; not asked.</param>
        /// <exception cref="Runtime.Exception">eFileAccessErr where there is no file.</exception>
        public void Load(string password)
        {
            RequireWrite();

            if (!File.Exists(SourceFileName))
            {
                throw new Exception(ErrorStatus.FileAccessErr);
            }

            Change<DxfPdfDefinition>(d => d.IsLoaded = true);
        }

        /// <summary>Has the underlay not shown.</summary>
        public void Unload() => Change<DxfPdfDefinition>(d => d.IsLoaded = false);

        // The library takes a page at the making alone.
        private void Fresh()
        {
            bool loaded = Own.IsLoaded;
            var made = new DxfPdfDefinition(_source.Length == 0 ? "none" : _source, _item.Length == 0 ? "1" : _item);
            made.IsLoaded = loaded;
            Remake(made);
        }

        /// <summary>Gets the name of the named objects dictionary's entry a kind of definition is kept in.</summary>
        /// <param name="underlayDefinitionType">The kind: <see cref="PdfDefinition"/>.</param>
        /// <returns>"ACAD_PDFDEFINITIONS".</returns>
        public static string GetDictionaryKey(Type underlayDefinitionType)
        {
            ArgumentNullException.ThrowIfNull(underlayDefinitionType);
            return underlayDefinitionType == typeof(PdfDefinition)
                ? "ACAD_PDFDEFINITIONS"
                : throw new Exception(ErrorStatus.InvalidInput);
        }
    }

    /// <summary>The PDF page an underlay shows, as AutoCAD's <c>PdfDefinition</c>.</summary>
    public class PdfDefinition : UnderlayDefinition
    {
        /// <summary>Makes a definition of no file, in no drawing.</summary>
        public PdfDefinition()
            : base(new DxfPdfDefinition("none", "1")) { }

        internal PdfDefinition(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>A sheet of another file drawn under the drawing, as AutoCAD's <c>UnderlayReference</c>.</summary>
    public abstract class UnderlayReference : Entity
    {
        private protected UnderlayReference(DxfEntity own)
            : base(own) { }

        private protected UnderlayReference(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets the least contrast: 0.</summary>
        public static int ContrastLowerLimit => 0;

        /// <summary>Gets the most contrast: 100.</summary>
        public static int ContrastUpperLimit => 100;

        /// <summary>Gets the contrast AutoCAD 2021 gives as the default: 75.</summary>
        public static int DefaultContrast => 75;

        /// <summary>Gets the least fade: 0.</summary>
        public static int FadeLowerLimit => 0;

        /// <summary>Gets the most fade: 100.</summary>
        public static int FadeUpperLimit => 100;

        /// <summary>Gets the fade AutoCAD 2021 gives as the default: 25.</summary>
        public static int DefaultFade => 25;

        private DxfPdfUnderlay Own => (DxfPdfUnderlay)Dxf;

        private ObjectId _definition;

        // A copy is in no drawing, where the definition is known by the id alone.
        private protected override DBObject AsCopied(DBObject copy)
        {
            if (copy is UnderlayReference underlay)
            {
                underlay._definition = DefinitionId;
            }

            return copy;
        }

        /// <summary>Gets or sets the definition; null while there is none.</summary>
        public ObjectId DefinitionId
        {
            get => Home != null && Own.Definition is { } definition ? Home.IdOf(definition) : _definition;
            set
            {
                if (value.IsNull)
                {
                    throw new Exception(ErrorStatus.NullObjectId);
                }

                var definition =
                    value.Database.Find(value.Number) as DxfPdfDefinition
                    ?? throw new Exception(ErrorStatus.NotThatKindOfClass);
                Change<DxfPdfUnderlay>(u => u.SetDefinition(definition));
                _definition = value;
            }
        }

        /// <summary>Gets or sets the lower left corner of the sheet.</summary>
        public Point3d Position
        {
            get => Wrapping.From(Own.Position);
            set => Change<DxfPdfUnderlay>(u => u.Position = Wrapping.To(value));
        }

        /// <summary>Gets or sets the scales of the sheet, a unit of the file's an inch.</summary>
        public Scale3d ScaleFactors
        {
            get
            {
                GeoVector3 scale = Own.ScaleFactors;
                return new Scale3d(scale.X, scale.Y, scale.Z);
            }
            set => Change<DxfPdfUnderlay>(u => u.ScaleFactors = new GeoVector3(value.X, value.Y, value.Z));
        }

        /// <summary>Gets or sets the angle of the sheet, in radians.</summary>
        public double Rotation
        {
            get => Own.Rotation;
            set => Change<DxfPdfUnderlay>(u => u.Rotation = value);
        }

        /// <summary>Gets or sets the normal of the sheet's plane.</summary>
        public Vector3d Normal
        {
            get => Wrapping.From(Own.Normal);
            set => Change<DxfPdfUnderlay>(u => u.Normal = Wrapping.To(value));
        }

        /// <summary>Gets what takes the sheet to the world.</summary>
        public Matrix3d Transform => Wrapping.From(Own.Transform);

        /// <summary>Gets the name the definition has in its dictionary.</summary>
        public string Name => Own.Name ?? string.Empty;

        /// <summary>Gets or sets the path of the definition's file.</summary>
        public string Path
        {
            get => Own.Path;
            set => Change<DxfPdfUnderlay>(u => u.Definition.SourceFileName = value);
        }

        /// <summary>Gets the page shown.</summary>
        public string NameOfSheet => Own.NameOfSheet;

        /// <summary>Gets or sets whether the underlay is shown.</summary>
        public bool IsOn
        {
            get => Own.IsOn;
            set => Change<DxfPdfUnderlay>(u => u.IsOn = value);
        }

        /// <summary>Gets or sets whether the underlay is cut to its boundary.</summary>
        public bool IsClipped
        {
            get => Own.IsClipped;
            set => Change<DxfPdfUnderlay>(u => u.IsClipped = value);
        }

        /// <summary>Gets or sets whether what is outside the boundary is what shows.</summary>
        public bool IsClipInverted
        {
            get => Own.IsClipInverted;
            set => Change<DxfPdfUnderlay>(u => u.IsClipInverted = value);
        }

        /// <summary>Gets or sets whether the sheet is drawn in one colour.</summary>
        public bool Monochrome
        {
            get => Own.Monochrome;
            set => Change<DxfPdfUnderlay>(u => u.Monochrome = value);
        }

        /// <summary>Gets or sets whether the colours are turned to be seen on the background.</summary>
        public bool AdjustColorForBackground
        {
            get => Own.AdjustColorForBackground;
            set => Change<DxfPdfUnderlay>(u => u.AdjustColorForBackground = value);
        }

        /// <summary>Gets or sets the contrast, 0 to 100; a number outside is not taken, as AutoCAD 2021 takes none.</summary>
        public int Contrast
        {
            get => Own.Contrast;
            set
            {
                RequireWrite();

                if (value >= ContrastLowerLimit && value <= ContrastUpperLimit)
                {
                    Change<DxfPdfUnderlay>(u => u.Contrast = value);
                }
            }
        }

        /// <summary>Gets or sets the fade, 0 to 100; a number outside is not taken.</summary>
        public int Fade
        {
            get => Own.Fade;
            set
            {
                RequireWrite();

                if (value >= FadeLowerLimit && value <= FadeUpperLimit)
                {
                    Change<DxfPdfUnderlay>(u => u.Fade = value);
                }
            }
        }

        /// <summary>Gets the clip boundary in the sheet's units.</summary>
        /// <returns>The points: two opposite corners of a rectangle, or a polygon's.</returns>
        public Point2d[] GetClipBoundary() => Own.GetClipBoundary().Select(Point2d.From).ToArray();

        /// <summary>Cuts the underlay to a boundary in the sheet's units; no points takes it away.</summary>
        /// <param name="points">Two opposite corners, or three or more of a polygon.</param>
        public void SetClipBoundary(Point2d[] points)
        {
            ArgumentNullException.ThrowIfNull(points);
            var corners = points.Select(p => p.ToGeo()).ToList();

            if (corners.Count == 0)
            {
                // AutoCAD 2021 leaves what is inverted so; the library takes it away with the boundary.
                Change<DxfPdfUnderlay>(u =>
                {
                    bool inverted = u.IsClipInverted;
                    u.ClearClipBoundary();
                    u.IsClipInverted = inverted;
                });
            }
            else
            {
                Change<DxfPdfUnderlay>(u => u.SetClipBoundary(corners));
            }
        }
    }

    /// <summary>A PDF page drawn under the drawing, as AutoCAD's <c>PdfReference</c>.</summary>
    public class PdfReference : UnderlayReference
    {
        // The library's underlay is made of a definition of a drawing: one kept in a drawing of our own stands for none
        // until one is given.
        private static readonly Lazy<DxfPdfDefinition> None = new Lazy<DxfPdfDefinition>(() =>
        {
            var spare = new DxfDatabase("AC1032");
            var made = new DxfPdfDefinition("none", "1");
            DxfPdfDefinition.CreatePdfDictionary(spare).SetAt("none", made);
            return made;
        });

        /// <summary>Makes an underlay of no definition, in no drawing.</summary>
        public PdfReference()
            : base(new DxfPdfUnderlay(None.Value)) { }

        // An underlay never given a definition is not put in a drawing: it would take the spare one along.
        internal void RequireSheet()
        {
            if (Home == null && ReferenceEquals(((DxfPdfUnderlay)Dxf).Definition, None.Value))
            {
                throw new Exception(
                    ErrorStatus.NotApplicable,
                    "Give the underlay its DefinitionId before appending it."
                );
            }
        }

        internal PdfReference(Database database, ulong handle)
            : base(database, handle) { }
    }
}
