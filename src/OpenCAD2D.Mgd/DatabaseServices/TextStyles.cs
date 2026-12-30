using System;
using GeometryHelper.Dxf;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The table of text styles.</summary>
    [System.Reflection.DefaultMember("Item")]
    public sealed class TextStyleTable : SymbolTable
    {
        internal TextStyleTable(Database database, ulong handle)
            : base(database, handle) { }
    }

    /// <summary>A text style, as AutoCAD's <c>TextStyleTableRecord</c>.</summary>
    public class TextStyleTableRecord : SymbolTableRecord
    {
        // The pitch and family AutoCAD gives the face of a TrueType file named to a style.
        private const int SwissVariable = 34;

        /// <summary>Makes a style, in no drawing: <see cref="SymbolTable.Add"/> puts it in one.</summary>
        public TextStyleTableRecord()
            : base(new DxfTextStyleTableRecord { FileName = string.Empty }) { }

        internal TextStyleTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        private DxfTextStyleTableRecord Style => (DxfTextStyleTableRecord)Dxf;

        /// <summary>Gets or sets the font file, as txt, romans.shx or arial.ttf; a TrueType file gives <see cref="Font"/>.</summary>
        public string FileName
        {
            get => Style.FileName;
            set
            {
                string file = value ?? string.Empty;
                DxfFontDescriptor face = default;

                if (
                    CadTrueTypeFonts.IsTrueTypePath(file)
                    && CadTrueTypeFonts.TryFaceOf(file, out string family, out bool bold, out bool italic)
                )
                {
                    face = new DxfFontDescriptor(family, bold, italic, 0, SwissVariable);
                }

                Change<DxfTextStyleTableRecord>(style =>
                {
                    style.FileName = file;
                    style.Font = face;
                });
            }
        }

        /// <summary>Gets or sets the big font file of an SHX style.</summary>
        public string BigFontFileName
        {
            get => Style.BigFontFileName;
            set => Change<DxfTextStyleTableRecord>(style => style.BigFontFileName = value ?? string.Empty);
        }

        /// <summary>Gets or sets the TrueType face; setting one sets <see cref="FileName"/> to its file.</summary>
        public virtual FontDescriptor Font
        {
            get
            {
                DxfFontDescriptor face = Style.Font;

                // A style of no TrueType face answers character set 1, as AutoCAD 2021 answers.
                return face.TypeFace.Length == 0
                    ? new FontDescriptor(string.Empty, false, false, 1, 0)
                    : new FontDescriptor(face.TypeFace, face.Bold, face.Italic, face.CharacterSet, face.PitchAndFamily);
            }
            set
            {
                DxfFontDescriptor face = Wrapping.Made(() =>
                    new DxfFontDescriptor(
                        value.TypeFace,
                        value.Bold,
                        value.Italic,
                        value.CharacterSet,
                        value.PitchAndFamily
                    )
                );
                string file = face.TypeFace.Length == 0 ? null : FileOf(face);
                Change<DxfTextStyleTableRecord>(style =>
                {
                    // The file first: another file takes the typeface away.
                    if (file != null)
                    {
                        style.FileName = file;
                    }

                    style.Font = face;
                });
            }
        }

        /// <summary>Gets or sets the fixed height of the style's texts; 0 for none.</summary>
        public double TextSize
        {
            get => Style.TextSize;
            set => Change<DxfTextStyleTableRecord>(style => style.TextSize = value);
        }

        /// <summary>Gets or sets the width factor of the style, above 0.</summary>
        public double XScale
        {
            get => Style.XScale;
            set => Change<DxfTextStyleTableRecord>(style => style.XScale = value);
        }

        /// <summary>Gets or sets the slant of the style, in radians, at most 85 degrees either way.</summary>
        public double ObliquingAngle
        {
            get => Style.ObliquingAngle;
            set => Change<DxfTextStyleTableRecord>(style => style.ObliquingAngle = value);
        }

        /// <summary>Gets or sets the height last used with the style.</summary>
        public double PriorSize
        {
            get => Style.PriorSize;
            set => Change<DxfTextStyleTableRecord>(style => style.PriorSize = value);
        }

        /// <summary>Gets or sets the flags of writing backwards (2) and upside down (4).</summary>
        public byte FlagBits
        {
            get => Style.FlagBits;
            set => Change<DxfTextStyleTableRecord>(style => style.FlagBits = value);
        }

        /// <summary>Gets or sets whether the record is one of a file of shapes.</summary>
        public bool IsShapeFile
        {
            get => Style.IsShapeFile;
            set => Change<DxfTextStyleTableRecord>(style => style.IsShapeFile = value);
        }

        /// <summary>Gets or sets whether the letters stand one below another.</summary>
        public bool IsVertical
        {
            get => Style.IsVertical;
            set => Change<DxfTextStyleTableRecord>(style => style.IsVertical = value);
        }

        private protected override string Named
        {
            get => Style.Name ?? string.Empty;
            set
            {
                if (value.Length == 0)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                if (Home != null && Home.HasOtherStyle(value, Style))
                {
                    throw new Exception(ErrorStatus.DuplicateRecordName);
                }

                Change<DxfTextStyleTableRecord>(style => style.Name = value);
            }
        }

        // The style of an id, of the drawing given where one is.
        internal static DxfTextStyleTableRecord Record(ObjectId id, Database drawing)
        {
            if (id.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            if (drawing != null && !ReferenceEquals(id.Database, drawing))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }

            return id.Database.Find(id.Number) as DxfTextStyleTableRecord
                ?? throw new Exception(ErrorStatus.NotThatKindOfClass);
        }

        // The file of a face, as -STYLE writes it.
        private static string FileOf(DxfFontDescriptor face)
        {
            string typed =
                face.TypeFace
                + (
                    face.Bold && face.Italic ? " Bold Italic"
                    : face.Bold ? " Bold"
                    : face.Italic ? " Italic"
                    : string.Empty
                );
            return CadTrueTypeFonts.TryResolveName(typed, out _, out _, out _, out string file)
                ? file
                : CadTrueTypeFonts.FileOf(face.TypeFace);
        }
    }
}
