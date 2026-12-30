using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A single line of text, as AutoCAD's <c>DBText</c>. A new one takes TEXTSIZE and TEXTSTYLE of the drawing it is
    /// appended to. A justified one is placed about its <see cref="AlignmentPoint"/>.
    /// </summary>
    public class DBText : Entity
    {
        // A slant beyond this is refused, as AutoCAD 2021 refuses it.
        private const double MostOblique = 85.0 * Math.PI / 180.0;

        // Whether a style was given, which the drawing's current one then does not take the place of.
        private bool _styled;

        // The drawing of a given style, for its id while the text is in none.
        private Database _styles;

        /// <summary>Makes an empty text at the origin, in no drawing.</summary>
        public DBText()
            : base(new DxfDBText()) { }

        private protected DBText(DxfDBText own)
            : base(own) { }

        internal DBText(Database database, ulong handle)
            : base(database, handle) { }

        private DxfDBText Text => (DxfDBText)Dxf;

        /// <summary>Gets the box of the words, with the letters of their font.</summary>
        public override Extents3d GeometricExtents =>
            Asked(() => (Home ?? _styles)?.Measured(() => base.GeometricExtents) ?? base.GeometricExtents);

        /// <summary>Gets or sets the words. Other words take the field of the text away, as in AutoCAD 2021.</summary>
        public string TextString
        {
            get => Text.TextString;
            set
            {
                string words = value ?? string.Empty;
                Change<DxfDBText>(text =>
                {
                    if (!string.Equals(text.TextString, words, StringComparison.Ordinal))
                    {
                        CadFields.ReplaceWords(text, words);
                        Retyped();
                    }
                });
            }
        }

        // Other words were given to the text.
        private protected virtual void Retyped() { }

        /// <summary>Gets or sets the point the text starts at.</summary>
        public Point3d Position
        {
            get => Wrapping.From(Text.Position);
            set
            {
                Change<DxfDBText>(text => text.Position = Wrapping.To(value));

                // A justified text is placed about its alignment point again, as the drawing AutoCAD 2021 saves has it.
                if (Home != null && !IsDefaultAlignment)
                {
                    Home.Place(Text);
                }
            }
        }

        /// <summary>
        /// Gets or sets the point a justified text is held by; (0, 0, 0) for a text left on its baseline, whose alignment
        /// point is not set.
        /// </summary>
        /// <exception cref="Runtime.Exception">eNotApplicable for a text left on its baseline.</exception>
        public Point3d AlignmentPoint
        {
            get => LeftOnBase ? Point3d.Origin : Wrapping.From(Text.AlignmentPoint);
            set
            {
                if (LeftOnBase)
                {
                    throw new Exception(ErrorStatus.NotApplicable);
                }

                Change<DxfDBText>(text => text.AlignmentPoint = Wrapping.To(value));
            }
        }

        private bool LeftOnBase =>
            Text.HorizontalMode == DxfTextHorizontalMode.TextLeft && Text.VerticalMode == DxfTextVerticalMode.TextBase;

        /// <summary>
        /// Gets whether the text is placed by <see cref="Position"/>: left on its baseline, or justified about the middle
        /// (<see cref="TextHorizontalMode.TextMid"/>), as AutoCAD 2021 answers.
        /// </summary>
        public bool IsDefaultAlignment => LeftOnBase || Text.HorizontalMode == DxfTextHorizontalMode.TextMid;

        /// <summary>Gets or sets which point of the text its alignment point is.</summary>
        public AttachmentPoint Justify
        {
            get => (AttachmentPoint)Text.Justify;
            set => Change<DxfDBText>(text => text.Justify = (DxfAttachmentPoint)value);
        }

        /// <summary>Gets or sets how the text is placed along its baseline.</summary>
        public TextHorizontalMode HorizontalMode
        {
            get => (TextHorizontalMode)Text.HorizontalMode;
            set => Change<DxfDBText>(text => text.HorizontalMode = (DxfTextHorizontalMode)value);
        }

        /// <summary>Gets or sets how the text is placed across its baseline.</summary>
        public TextVerticalMode VerticalMode
        {
            get => (TextVerticalMode)Text.VerticalMode;
            set => Change<DxfDBText>(text => text.VerticalMode = (DxfTextVerticalMode)value);
        }

        /// <summary>Places a justified text about its alignment point again, with the letters of its font.</summary>
        /// <param name="alternateDatabaseToUse">The drawing whose styles are read, for a text in none.</param>
        public virtual void AdjustAlignment(Database alternateDatabaseToUse)
        {
            RequireWrite();
            // In a drawing opened in the background AutoCAD 2021 moves nothing unless it is the working one.
            CadDocument document = Home?.Document
                ?? (
                    Home != null && ReferenceEquals(HostApplicationServices.WorkingDatabase, Home) ? Home.Scratch : null
                );

            if (document != null)
            {
                Change<DxfDBText>(text => CadCommands.RealignDbText(document, text));
            }
        }

        /// <summary>Gets or sets the height of the capitals, above 0; 0 before a new text is appended.</summary>
        public double Height
        {
            get => Home == null && (Set & (Given.Height | Given.All)) == 0 ? 0.0 : Text.Height;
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

        /// <summary>
        /// Gets or sets the slant of the letters, in radians from 0 to two pi: -0.3 reads 5.983; at most 85 degrees either way.
        /// </summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a slant beyond 85 degrees.</exception>
        public double Oblique
        {
            get
            {
                double slant = Text.Oblique;
                return slant < 0.0 ? slant + (2.0 * Math.PI) : slant;
            }
            set
            {
                double slant = Math.IEEERemainder(value, 2.0 * Math.PI);

                if (!(Math.Abs(slant) <= MostOblique + 1e-10))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Change<DxfDBText>(text => text.Oblique = slant);
            }
        }

        /// <summary>Gets or sets how far the text is drawn out along its normal.</summary>
        public double Thickness
        {
            get => Text.Thickness;
            set => Change<DxfDBText>(text => text.Thickness = value);
        }

        /// <summary>Gets or sets the normal of the text's plane.</summary>
        public Vector3d Normal
        {
            get => Wrapping.From(Text.Normal);
            set
            {
                Wrapping.Direction(value);
                Change<DxfDBText>(text => text.Normal = Wrapping.To(value));
            }
        }

        /// <summary>Gets or sets whether the text is written backwards.</summary>
        public bool IsMirroredInX
        {
            get => Text.IsMirroredInX;
            set => Change<DxfDBText>(text => text.IsMirroredInX = value);
        }

        /// <summary>Gets or sets whether the text is written upside down.</summary>
        public bool IsMirroredInY
        {
            get => Text.IsMirroredInY;
            set => Change<DxfDBText>(text => text.IsMirroredInY = value);
        }

        /// <summary>Gets the name of the text style; a text in no drawing that was given none has none to name.</summary>
        /// <exception cref="Runtime.Exception">eNullObjectId for a text in no drawing that was given no style.</exception>
        public string TextStyleName =>
            Home == null && !_styled && Set == Given.None
                ? throw new Exception(ErrorStatus.NullObjectId)
                : Text.TextStyleName;

        /// <summary>
        /// Gets or sets the text style by its record's id; no id before a new text is given one or appended. The style's
        /// width factor, slant and height are not taken, as AutoCAD's API takes none of them.
        /// </summary>
        /// <exception cref="Runtime.Exception">eNotThatKindOfClass for an id of no text style.</exception>
        public ObjectId TextStyleId
        {
            get
            {
                Database drawing = Home ?? _styles;

                if (drawing == null || (Home == null && !_styled && Set == Given.None))
                {
                    return ObjectId.Null;
                }

                return drawing.TextStyleId(Text.TextStyleName);
            }
            set
            {
                // No style is taken and changes nothing, as in AutoCAD 2021.
                if (value.IsNull)
                {
                    RequireWrite();
                    return;
                }

                DxfTextStyleTableRecord style = TextStyleTableRecord.Record(value, Home);
                string name = style.Name;
                Change<DxfDBText>(text => text.TextStyleName = name);
                _styled = true;
                _styles = value.Database;
            }
        }

        /// <summary>Gets the words with the codes of their fields in place of what the fields show.</summary>
        /// <returns>The words.</returns>
#pragma warning disable IDE1006 // AutoCAD's name begins with a small letter.
        public string getTextWithFieldCodes() =>
            Home != null && Text.GetField() != null ? CadFields.CodesOf(Text) : Text.GetTextWithFieldCodes();
#pragma warning restore IDE1006

        /// <summary>Makes what the fields of the text show its words, and takes the fields away.</summary>
        public void ConvertFieldToText() => Change<DxfDBText>(text => text.ConvertFieldToText());

        private protected override void TakeOwnDefaults(DxfDatabase drawing)
        {
            DxfDBText text = Text;

            if ((Set & Given.Height) == 0 && drawing.Textsize > 0.0)
            {
                text.Height = drawing.Textsize;
            }

            if (!_styled)
            {
                text.TextStyleName = drawing.Textstyle;
            }
        }

        // As AutoCAD 2021: the current style, and TEXTSIZE where no height is given, a style of fixed height or not.
        private protected override void TakeCurrentWords(DxfDatabase drawing)
        {
            bool given = (Set & Given.Height) != 0;
            Change<DxfDBText>(text =>
            {
                text.TextStyleName = drawing.Textstyle;

                if (!given && drawing.Textsize > 0.0)
                {
                    text.Height = drawing.Textsize;
                }
            });
            _styled = true;
            Set |= Given.Height;
        }

        private static void Positive(double value)
        {
            if (!(value > 0.0))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        // A style given to a new text by its constructor.
        private protected void Styled(ObjectId style)
        {
            if (!style.IsNull)
            {
                _styled = true;
                _styles = style.Database;
            }
        }

        private protected static DxfTextStyleTableRecord StyleOf(ObjectId style) =>
            style.IsNull ? null : TextStyleTableRecord.Record(style, null);
    }
}
