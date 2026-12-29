using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// The variables that name a block, a linetype or a text style are read and written by the objects' ids; an object in no
    /// drawing keeps them with the drawing the id is of.
    /// </summary>
    public abstract partial class Dimension
    {
        // The drawing of the ids given while the dimension is in no drawing.
        private Database _named;

        // A dimension made with the null id and no working drawing takes the drawing's style and variables when appended.
        private bool _takesCurrent;

        // Given its style's values while in no drawing, to be read there: what the style says itself is no override once
        // the dimension is drawn.
        private bool _seeded;

        // Appended and not drawn yet.
        private bool _undrawn;

        private protected Dimension(DxfDimension own)
            : base(own) { }

        private DxfDimension Dim => (DxfDimension)Dxf;

        private Database Naming => Home ?? _named ?? HostApplicationServices.WorkingDatabase;

        // ---- What a new dimension is given ----

        private protected static ObjectId Current => HostApplicationServices.WorkingDatabase?.Dimstyle ?? ObjectId.Null;

        // With the null id the dimension takes the current style and the drawing's variables over it, as AutoCAD 2021 does
        // as it is made: what is written after is kept. With no working drawing it takes them when it is appended.
        private protected void Style(ObjectId style)
        {
            if (!style.IsNull)
            {
                Name(style);
            }
            else if (HostApplicationServices.WorkingDatabase is Database current && !current.Dimstyle.IsNull)
            {
                Name(current.Dimstyle);
                DxfDimStyleTableRecord variables = current.Drawing.GetDimstyleData();
                Change<DxfDimension>(d => d.SetDimstyleData(variables));
            }
            else
            {
                _takesCurrent = true;
            }
        }

        private void Name(ObjectId style)
        {
            if (!(style.Database.Find(style.Number) is DxfDimStyleTableRecord record))
            {
                throw new Exception(ErrorStatus.NotThatKindOfClass);
            }

            _named = style.Database;
            Change<DxfDimension>(d =>
            {
                d.DimensionStyleName = record.Name;

                // The library reads a style only for a dimension in a drawing.
                if (Home == null)
                {
                    d.SetDimstyleData(record);
                    _seeded = true;
                }
            });
        }

        // The copy of a dimension that reads a style reads it too.
        private protected override void ClonedFrom(DBObject source)
        {
            var original = (Dimension)source;
            _named = original.Naming;

            if (original.Home != null || original._seeded)
            {
                DxfDimStyleTableRecord read = original.Dim.GetDimstyleData();
                Dim.SetDimstyleData(read);
                _seeded = true;
            }
        }

        private void DropSeeded(DxfDimension dimension)
        {
            if (_seeded)
            {
                DxfDimStyleTableRecord read = dimension.GetDimstyleData();

                if (dimension.SetFromStyle())
                {
                    dimension.SetDimstyleData(read);
                }

                _seeded = false;
            }
        }

        private protected override void TakeOwnDefaults(DxfDatabase drawing)
        {
            if (_takesCurrent)
            {
                _takesCurrent = false;
                Dim.DimensionStyleName = drawing.Dimstyle;
                Dim.SetDimstyleData(drawing.GetDimstyleData());
                _seeded = true;
            }
        }

        // A dimension is shown by its picture as its values make it now: the block it has, if any, is of the values before.
        internal override IEnumerable<DxfEntity> Shown(DxfDatabase drawing, List<Action> undo)
        {
            var probe = (DxfDimension)base.Shown(drawing, undo).First().Clone();

            if (Home == null)
            {
                PlaceWords(probe);
            }

            SetPoints(probe);
            return CadCommands.LoosePicture(probe) ?? (IEnumerable<DxfEntity>)Array.Empty<DxfEntity>();
        }

        // A dimension is drawn by an anonymous block of its own, which it is given before it is appended.
        internal override void Appending(Database drawing)
        {
            var picture = new DxfBlockTableRecord { Name = "*D" };
            // No reference names the new block yet: nothing of the window is to draw again for it.
            var change = new CadEditRecord(CadEditRecordKind.TableChanged, null, newValue: picture.Name)
            {
                DrawsNothing = true,
            };
            drawing.Write(change, () => Refusals.Run(() => drawing.Drawing.BlockTable.Add(picture)));
            Dim.DimBlock = picture;
            _undrawn = true;
        }

        /// <summary>Gets the box round the dimension's picture.</summary>
        /// <exception cref="Runtime.Exception">eInvalidExtents before the picture is drawn.</exception>
        public override Extents3d GeometricExtents =>
            Asked(() =>
                Home != null && Dim.DimBlock is DxfBlockTableRecord block && block.Count > 0
                    ? base.GeometricExtents
                    : throw new Exception(ErrorStatus.InvalidExtents)
            );

        // ---- The measurement and the words ----

        /// <summary>Gets what the dimension measures: a length in drawing units, or an angle in radians.</summary>
        public double Measurement => Dim.Measurement;

        /// <summary>Gets or sets the words given in place of the measurement; <c>&lt;&gt;</c> stands for it, empty for it alone.</summary>
        public string DimensionText
        {
            get => Dim.DimensionText ?? string.Empty;
            set => Change<DxfDimension>(d => d.DimensionText = value ?? string.Empty);
        }

        /// <summary>Gets or sets where the middle of the words stands; its height is the dimension's elevation.</summary>
        public Point3d TextPosition
        {
            get => Wrapping.From(Dim.TextPosition);
            set => Change<DxfDimension>(d => d.TextPosition = Wrapping.To(value));
        }

        /// <summary>Gets or sets whether the words stand where the style puts them.</summary>
        public bool UsingDefaultTextPosition
        {
            get => Dim.UsingDefaultTextPosition;
            set => Change<DxfDimension>(d => d.UsingDefaultTextPosition = value);
        }

        /// <summary>Gets or sets the turn of the words in radians, 0 to 2 pi; 0 for the style's.</summary>
        public double TextRotation
        {
            get => Dim.TextRotation;
            set => Change<DxfDimension>(d => d.TextRotation = Turn(value));
        }

        /// <summary>Gets or sets the turn of the X axis the dimension was drawn with, in radians, 0 to 2 pi.</summary>
        public double HorizontalRotation
        {
            get => Dim.HorizontalRotation;
            set => Change<DxfDimension>(d => d.HorizontalRotation = Turn(value));
        }

        private protected static double Turn(double angle)
        {
            double turned = angle % (2.0 * Math.PI);
            return turned < 0.0 ? turned + (2.0 * Math.PI) : turned;
        }

        /// <summary>Gets or sets the normal of the dimension's plane, at length 1.</summary>
        /// <exception cref="Runtime.Exception">eDegenerateGeometry for a vector of no length.</exception>
        public Vector3d Normal
        {
            get => Wrapping.From(Dim.Normal);
            set
            {
                Wrapping.Direction(value);
                Change<DxfDimension>(d => d.Normal = Wrapping.To(value));
            }
        }

        /// <summary>Gets or sets how high the dimension's plane is along its normal.</summary>
        public double Elevation
        {
            get => Dim.Elevation;
            set => Change<DxfDimension>(d => d.Elevation = value);
        }

        /// <summary>Gets or sets which point of the words stands at <see cref="TextPosition"/>.</summary>
        public AttachmentPoint TextAttachment
        {
            get => (AttachmentPoint)Dim.TextAttachment;
            set => Change<DxfDimension>(d => d.TextAttachment = (DxfAttachmentPoint)value);
        }

        /// <summary>Gets or sets how the lines of the words are spaced.</summary>
        public LineSpacingStyle TextLineSpacingStyle
        {
            get => (LineSpacingStyle)Dim.TextLineSpacingStyle;
            set => Change<DxfDimension>(d => d.TextLineSpacingStyle = (DxfLineSpacingStyle)value);
        }

        /// <summary>Gets or sets the factor of the space between the lines of the words.</summary>
        public double TextLineSpacingFactor
        {
            get => Dim.TextLineSpacingFactor;
            set => Change<DxfDimension>(d => d.TextLineSpacingFactor = value);
        }

        /// <summary>Gives the dimension's words the field of a multiline text, and what the field shows.</summary>
        /// <param name="dimMText">The text, of the dimension's drawing.</param>
        /// <exception cref="Runtime.Exception">
        /// eKeyNotFound for a text with no field, eNoDatabase for a dimension in no drawing, eWrongDatabase for one of
        /// another.
        /// </exception>
        public void FieldFromMText(MText dimMText)
        {
            ArgumentNullException.ThrowIfNull(dimMText);

            if (!dimMText.HasFields)
            {
                throw new Exception(ErrorStatus.KeyNotFound);
            }

            SharesDrawing(dimMText);
            var words = (DxfMText)dimMText.Dxf;
            Change<DxfDimension>(d =>
            {
                d.DimensionText = words.Contents;
                d.FieldFromMText(words);
            });
        }

        /// <summary>Gives a multiline text the field of the dimension's words, and what the field shows.</summary>
        /// <param name="dimMText">The text, of the dimension's drawing and open for write.</param>
        /// <exception cref="Runtime.Exception">
        /// eKeyNotFound for a dimension with no field, eNoDatabase for a text in no drawing, which cannot hold one.
        /// </exception>
        public void FieldToMText(MText dimMText)
        {
            ArgumentNullException.ThrowIfNull(dimMText);

            if (!HasFields)
            {
                throw new Exception(ErrorStatus.KeyNotFound);
            }

            SharesDrawing(dimMText);
            var own = (DxfDimension)Dxf;
            dimMText.TakeFieldOf(own);
        }

        /// <summary>Takes the field of the dimension's words away, what it showed kept.</summary>
        /// <exception cref="Runtime.Exception">eNotApplicable for a dimension with no field.</exception>
        public void RemoveTextField()
        {
            if (!HasFields)
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            Change<DxfDimension>(d => d.RemoveTextField());
        }

        private void SharesDrawing(MText text)
        {
            if (Home == null || text.Home == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (!ReferenceEquals(text.Home, Home))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }
        }

        /// <summary>Gets the words a measurement is shown as, with the dimension's variables.</summary>
        /// <param name="measurement">The measurement.</param>
        /// <param name="dimensionText">The words given, <c>&lt;&gt;</c> for the measurement; empty for it alone.</param>
        /// <returns>The contents of the multiline text, as AutoCAD 2021 writes them.</returns>
        public string FormatMeasurement(double measurement, string dimensionText)
        {
            string typed = dimensionText ?? string.Empty;

            // One space asks for no words.
            if (typed == " ")
            {
                return typed;
            }

            string words = CadCommands
                .FormatDimensionWords(Dim, measurement, typed, CadCommands.DimensionPrefix(Dim))
                .Replace("\u00B0", "\\U+00B0");
            return words.StartsWith("\\A1;", StringComparison.Ordinal) ? words : "\\A1;" + words;
        }

        // ---- The style ----

        /// <summary>Gets or sets the dimension style; the null id gives the current one.</summary>
        public ObjectId DimensionStyle
        {
            get
            {
                string name = Dim.DimensionStyleName;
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

                if (Home != null && !ReferenceEquals(value.Database, Home))
                {
                    throw new Exception(ErrorStatus.WrongDatabase);
                }

                Name(value);
                _takesCurrent = false;
            }
        }

        /// <summary>Gets or sets the dimension style by its name.</summary>
        /// <exception cref="Runtime.Exception">eNullObjectPointer for a name of no style.</exception>
        public virtual string DimensionStyleName
        {
            get => Dim.DimensionStyleName;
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

                Name(drawing.IdOf(drawing.Drawing.DimStyleTable[value]));
                _takesCurrent = false;
            }
        }

        /// <summary>Gets the variables the dimension is drawn with, as a dimension style in no drawing.</summary>
        /// <returns>The data.</returns>
        public DimStyleTableRecord GetDimstyleData()
        {
            DxfDimStyleTableRecord own = Dim.GetDimstyleData();
            own.Name = string.Empty;
            var data = (DimStyleTableRecord)Detached(own);
            data.NamedIn(Naming);
            return data;
        }

        /// <summary>Writes the variables of a dimension style as overrides of the dimension, its style kept.</summary>
        /// <param name="style">The data.</param>
        public void SetDimstyleData(DimStyleTableRecord style)
        {
            ArgumentNullException.ThrowIfNull(style);
            var data = (DxfDimStyleTableRecord)style.Dxf;
            Change<DxfDimension>(d => d.SetDimstyleData(data));
        }

        /// <summary>Gets or sets the colour of the dimension lines (DIMCLRD); one of red, green and blue is kept as the nearest of the index.</summary>
        public virtual Color Dimclrd
        {
            get => Color.Of(Dim.Dimclrd);
            set => Change<DxfDimension>(d => d.Dimclrd = Indexed(value));
        }

        /// <summary>Gets or sets the colour of the extension lines (DIMCLRE); one of red, green and blue is kept as the nearest of the index.</summary>
        public virtual Color Dimclre
        {
            get => Color.Of(Dim.Dimclre);
            set => Change<DxfDimension>(d => d.Dimclre = Indexed(value));
        }

        /// <summary>Gets or sets the colour of the words (DIMCLRT); one of red, green and blue is kept as the nearest of the index.</summary>
        public virtual Color Dimclrt
        {
            get => Color.Of(Dim.Dimclrt);
            set => Change<DxfDimension>(d => d.Dimclrt = Indexed(value));
        }

        /// <summary>Gets or sets the colour of the fill behind the words (DIMTFILLCLR); one of red, green and blue is kept as the nearest of the index.</summary>
        public virtual Color Dimtfillclr
        {
            get => Color.Of(Dim.Dimtfillclr);
            set => Change<DxfDimension>(d => d.Dimtfillclr = Indexed(value));
        }

        internal static DxfColor Indexed(Color value) =>
            (
                value.ColorMethod == ColorMethod.ByColor
                    ? Color.FromColorIndex(ColorMethod.ByAci, value.ColorIndex)
                    : value
            ).ToDxf();

        // ---- The variables that name an object ----

        /// <summary>Gets or sets the text style of the words.</summary>
        public virtual ObjectId TextStyleId
        {
            get => IdOf(Dim.TextStyle);
            set => Reference<DxfTextStyleTableRecord>(value, (d, record) => d.TextStyle = record);
        }

        /// <summary>Gets or sets the block of both arrowheads; the null id for the closed filled one.</summary>
        public ObjectId Dimblk
        {
            get => IdOf(Dim.Dimblk);
            set => Reference<DxfBlockTableRecord>(value, (d, record) => d.Dimblk = record);
        }

        /// <summary>Gets or sets the block of the first arrowhead, where DIMSAH is on.</summary>
        public ObjectId Dimblk1
        {
            get => IdOf(Dim.Dimblk1);
            set => Reference<DxfBlockTableRecord>(value, (d, record) => d.Dimblk1 = record);
        }

        /// <summary>Gets or sets the block of the second arrowhead, where DIMSAH is on.</summary>
        public ObjectId Dimblk2
        {
            get => IdOf(Dim.Dimblk2);
            set => Reference<DxfBlockTableRecord>(value, (d, record) => d.Dimblk2 = record);
        }

        /// <summary>Gets or sets the block of the arrowhead of a leader.</summary>
        public virtual ObjectId Dimldrblk
        {
            get => IdOf(Dim.Dimldrblk);
            set => Reference<DxfBlockTableRecord>(value, (d, record) => d.Dimldrblk = record);
        }

        /// <summary>Gets or sets the linetype of the dimension lines.</summary>
        public virtual ObjectId Dimltype
        {
            get => IdOf(Dim.Dimltype);
            set => Reference<DxfLinetypeTableRecord>(value, (d, record) => d.Dimltype = record);
        }

        /// <summary>Gets or sets the linetype of the first extension line.</summary>
        public virtual ObjectId Dimltex1
        {
            get => IdOf(Dim.Dimltex1);
            set => Reference<DxfLinetypeTableRecord>(value, (d, record) => d.Dimltex1 = record);
        }

        /// <summary>Gets or sets the linetype of the second extension line.</summary>
        public virtual ObjectId Dimltex2
        {
            get => IdOf(Dim.Dimltex2);
            set => Reference<DxfLinetypeTableRecord>(value, (d, record) => d.Dimltex2 = record);
        }

        private ObjectId IdOf(DxfDBObject record) =>
            record == null ? ObjectId.Null : Naming?.IdOf(record) ?? ObjectId.Null;

        private void Reference<T>(ObjectId value, Action<DxfDimension, T> write)
            where T : DxfDBObject
        {
            // The null id on a dimension that names none changes nothing.
            T record = Wrapping.Record<T>(value, Home);
            _named = value.Database ?? _named;
            Change<DxfDimension>(d => write(d, record));
        }

        // ---- The picture ----

        /// <summary>Gets or sets the block that holds the dimension's picture; the null id before it is drawn.</summary>
        public ObjectId DimBlockId
        {
            get
            {
                DxfBlockTableRecord block = Dim.DimBlock;
                return block == null || (_undrawn && block.Count == 0) ? ObjectId.Null : IdOf(block);
            }
            set
            {
                if (value.IsNull)
                {
                    return;
                }

                DxfBlockTableRecord block = Wrapping.Record<DxfBlockTableRecord>(value, Home);
                Change<DxfDimension>(d => d.DimBlock = block);
                Home?.ForgetPictures();
                Home?.ForgetPicturesOnAbort();
            }
        }

        /// <summary>Gets where the dimension's picture is inserted.</summary>
        public Point3d DimBlockPosition => Wrapping.From(Dim.DimBlockPosition);

        /// <summary>Gets the size of the centre mark, DIMCEN without its sign.</summary>
        public virtual double CenterMarkSize => Math.Abs(Dim.Dimcen);

        /// <summary>Gets whether the centre is marked with a cross, with lines or not at all.</summary>
        public virtual DimensionCenterMarkType CenterMarkType => (DimensionCenterMarkType)Dim.CenterMarkType;

        /// <summary>Draws the dimension's picture anew; a dimension in no drawing has none to draw.</summary>
        /// <param name="forceUpdate">Taken for AutoCAD's sake: the picture is drawn either way.</param>
        public void RecomputeDimensionBlock(bool forceUpdate) => GenerateLayout();

        /// <summary>Draws the dimension's picture anew, open for write; one in no drawing has none to draw.</summary>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput where no picture can be drawn with the values, a decimal separator of a line break say; a commit
        /// is not refused by it, the picture is left as it was.
        /// </exception>
        public void GenerateLayout()
        {
            RequireWrite();

            if (Home != null)
            {
                Draw();
            }
        }

        // The picture follows what was written, when the object is closed.
        private protected override void Closing()
        {
            if (Home != null && !IsErased && IsChanged)
            {
                // AutoCAD 2021 refuses no commit for a dimension it cannot draw, and neither is the tool's other work to be
                // lost for one.
                try
                {
                    Draw();
                }
                catch (System.Exception e) when (!(e is OperationCanceledException or OutOfMemoryException))
                {
                    GeometryHelperLog.Warn("Dimension: a picture could not be drawn.", e);
                }
            }
        }

        private void Draw()
        {
            Database drawing = Home;
            var dimension = (DxfDimension)Dxf;
            drawing.OnOwner(() =>
            {
                drawing.Changing(dimension);
                DxfBlockTableRecord before = dimension.DimBlock;
                CadPictureShares shares = null;

                // A picture just given to the dimension is its own.
                HashSet<string> shared = _undrawn
                    ? new HashSet<string>()
                    : drawing.SharedPicture(dimension, out shares);

                Refusals.Run(() =>
                {
                    if (_undrawn)
                    {
                        DropSeeded(dimension);
                        PlaceWords(dimension);
                    }

                    SetPoints(dimension);
                    CadCommands.Redraw(dimension, drawing.Drawing, shared);
                });

                if (shares != null && !ReferenceEquals(before, dimension.DimBlock))
                {
                    shares.Moved(dimension);
                    drawing.ForgetPicturesOnAbort();
                }
                _undrawn = false;
            });
        }

        // ---- The words about the measurement ----

        // AutoCAD 2021 keeps the mark of the measurement when the last words beside it are taken away.
        private void Part(
            Func<DxfDimension, string> read,
            Action<DxfDimension, string> write,
            Action<DxfDimension> part,
            string mark
        ) =>
            Change<DxfDimension>(d =>
            {
                string before = read(d);
                part(d);

                if (!string.IsNullOrEmpty(before) && string.IsNullOrEmpty(read(d)))
                {
                    write(d, mark);
                }
            });

        /// <summary>Gets or sets the words round the measurement, <c>&lt;&gt;</c> standing for it (DIMPOST).</summary>
        public virtual string Dimpost
        {
            get => Dim.Dimpost ?? string.Empty;
            set => Change<DxfDimension>(d => d.Dimpost = value ?? string.Empty);
        }

        /// <summary>Gets or sets the words round the measurement in other units, <c>[]</c> standing for it (DIMAPOST).</summary>
        public virtual string Dimapost
        {
            get => Dim.Dimapost ?? string.Empty;
            set => Change<DxfDimension>(d => d.Dimapost = value ?? string.Empty);
        }

        /// <summary>Gets or sets the words after the metres (DIMMZS).</summary>
        public virtual string Dimmzs
        {
            get => Dim.Dimmzs ?? string.Empty;
            set => Change<DxfDimension>(d => d.Dimmzs = value ?? string.Empty);
        }

        /// <summary>Gets or sets the words after the metres of the other units (DIMALTMZS).</summary>
        public virtual string Dimaltmzs
        {
            get => Dim.Dimaltmzs ?? string.Empty;
            set => Change<DxfDimension>(d => d.Dimaltmzs = value ?? string.Empty);
        }

        /// <summary>Gets or sets the words before the measurement, the part of DIMPOST before <c>&lt;&gt;</c>.</summary>
        public virtual string Prefix
        {
            get => Dim.Prefix ?? string.Empty;
            set => Part(d => d.Dimpost, (d, post) => d.Dimpost = post, d => d.Prefix = value ?? string.Empty, "<>");
        }

        /// <summary>Gets or sets the words after the measurement, the part of DIMPOST after <c>&lt;&gt;</c>.</summary>
        public virtual string Suffix
        {
            get => Dim.Suffix ?? string.Empty;
            set => Part(d => d.Dimpost, (d, post) => d.Dimpost = post, d => d.Suffix = value ?? string.Empty, "<>");
        }

        /// <summary>Gets or sets the words before the measurement in other units.</summary>
        public virtual string AlternatePrefix
        {
            get => Dim.AlternatePrefix ?? string.Empty;
            set =>
                Part(
                    d => d.Dimapost,
                    (d, post) => d.Dimapost = post,
                    d => d.AlternatePrefix = value ?? string.Empty,
                    "[]"
                );
        }

        /// <summary>Gets or sets the words after the measurement in other units.</summary>
        public virtual string AlternateSuffix
        {
            get => Dim.AlternateSuffix ?? string.Empty;
            set =>
                Part(
                    d => d.Dimapost,
                    (d, post) => d.Dimapost = post,
                    d => d.AlternateSuffix = value ?? string.Empty,
                    "[]"
                );
        }
    }
}
