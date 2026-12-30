using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A paragraph of text, as AutoCAD's <c>MText</c>: <see cref="Contents"/> with its codes, wrapped at
    /// <see cref="Width"/> and held by one of nine points at <see cref="Location"/>.
    /// </summary>
    public class MText : Entity
    {
        // AutoCAD 2021 takes a line spacing from a quarter to four times.
        private const double TightestSpacing = 0.25;
        private const double WidestSpacing = 4.0;

        private bool _styled;
        private Database _styles;

        /// <summary>Makes an empty text at the origin, in no drawing.</summary>
        public MText()
            : base(new DxfMText()) { }

        internal MText(Database database, ulong handle)
            : base(database, handle) { }

        private DxfMText Body => (DxfMText)Dxf;

        /// <summary>Gets the box of the words, with the letters of their font.</summary>
        public override Extents3d GeometricExtents =>
            Asked(() => (Home ?? _styles)?.Measured(() => base.GeometricExtents) ?? base.GeometricExtents);

        /// <summary>
        /// Gets or sets the words with their format codes, as {\H4;big}\Pnext. A line break given as a character becomes
        /// the code <c>\P</c>.
        /// </summary>
        public string Contents
        {
            get => Body.Contents;
            set
            {
                string words = (value ?? string.Empty).ReplaceLineEndings(@"\P");
                Change<DxfMText>(text =>
                {
                    // Other words take the field away.
                    if (!string.Equals(text.Contents, words, StringComparison.Ordinal))
                    {
                        CadFields.ReplaceWords(text, words);
                    }
                });
            }
        }

        /// <summary>Gets the words as they are shown, the codes left out, each line ended by a carriage return and line feed.</summary>
        public string Text => Body.Text.ReplaceLineEndings("\r\n");

        /// <summary>Gets or sets where the attachment point stands.</summary>
        public Point3d Location
        {
            get => Wrapping.From(Body.Location);
            set => Change<DxfMText>(text => text.Location = Wrapping.To(value));
        }

        /// <summary>Gets or sets the height of the capitals, above 0; 0 before a new text is given one or appended.</summary>
        public double TextHeight
        {
            get => Home == null && (Set & (Given.Height | Given.All)) == 0 ? 0.0 : Body.TextHeight;
            set
            {
                if (!(value > 0.0))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Change<DxfMText>(text => text.TextHeight = value);
                Set |= Given.Height;
            }
        }

        /// <summary>Gets or sets the width the words are wrapped at; 0 wraps at line ends only.</summary>
        public double Width
        {
            get => Body.Width;
            set => Change<DxfMText>(text => text.Width = value);
        }

        /// <summary>Gets or sets the height of the frame, where one is given; 0 for none.</summary>
        public double Height
        {
            get => Body.Height;
            set => Change<DxfMText>(text => text.Height = value);
        }

        /// <summary>Gets the width the words take.</summary>
        public double ActualWidth => Measure(() => Body.ActualWidth);

        /// <summary>Gets the height the words take.</summary>
        public double ActualHeight => Measure(() => Body.ActualHeight);

        /// <summary>Gets or sets the turn, in radians.</summary>
        public double Rotation
        {
            get => Body.Rotation;
            set => Change<DxfMText>(text => text.Rotation = value);
        }

        /// <summary>Gets or sets the direction the lines run.</summary>
        public Vector3d Direction
        {
            get => Wrapping.From(Body.Direction);
            set
            {
                Wrapping.Direction(value);
                Change<DxfMText>(text => text.Direction = Wrapping.To(value));
            }
        }

        /// <summary>Gets or sets the normal of the text's plane.</summary>
        public Vector3d Normal
        {
            get => Wrapping.From(Body.Normal);
            set
            {
                Wrapping.Direction(value);
                Change<DxfMText>(text => text.Normal = Wrapping.To(value));
            }
        }

        /// <summary>Gets or sets which of nine points of the frame stands at <see cref="Location"/>, which stays.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a point of a baseline, which only a line of text has.</exception>
        public AttachmentPoint Attachment
        {
            get => (AttachmentPoint)Body.Attachment;
            set
            {
                Framed(value);
                Change<DxfMText>(text => text.Attachment = (DxfAttachmentPoint)value);
            }
        }

        /// <summary>Gives the text another attachment point and moves <see cref="Location"/> to it, the words staying.</summary>
        /// <param name="value">The attachment point.</param>
        public void SetAttachmentMovingLocation(AttachmentPoint value)
        {
            Framed(value);
            Change<DxfMText>(text => text.SetAttachmentMovingLocation((DxfAttachmentPoint)value));
        }

        /// <summary>Gets or sets the direction the letters and lines run.</summary>
        public FlowDirection FlowDirection
        {
            get => (FlowDirection)Body.FlowDirection;
            set => Change<DxfMText>(text => text.FlowDirection = (DxfFlowDirection)value);
        }

        /// <summary>Gets or sets how the line spacing holds.</summary>
        public LineSpacingStyle LineSpacingStyle
        {
            get => (LineSpacingStyle)Body.LineSpacingStyle;
            set => Change<DxfMText>(text => text.LineSpacingStyle = (DxfLineSpacingStyle)value);
        }

        /// <summary>Gets or sets the line spacing, from 0.25 to 4 times single.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput outside 0.25 to 4.</exception>
        public double LineSpacingFactor
        {
            get => Body.LineSpacingFactor;
            set
            {
                if (!(value >= TightestSpacing && value <= WidestSpacing))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Change<DxfMText>(text => text.LineSpacingFactor = value);
            }
        }

        /// <summary>Gets or sets the distance from one baseline to the next.</summary>
        public double LineSpaceDistance
        {
            get => Body.LineSpaceDistance;
            set => Change<DxfMText>(text => text.LineSpaceDistance = value);
        }

        /// <summary>Gets the name of the text style; a text in no drawing that was given none has none to name.</summary>
        /// <exception cref="Runtime.Exception">eNullObjectId for a text in no drawing that was given no style.</exception>
        public string TextStyleName => Unstyled ? throw new Exception(ErrorStatus.NullObjectId) : Body.TextStyleName;

        private bool Unstyled => Home == null && !_styled && Set == Given.None;

        /// <summary>Gets or sets the text style by its record's id.</summary>
        /// <exception cref="Runtime.Exception">eNotThatKindOfClass for an id of no text style.</exception>
        public ObjectId TextStyleId
        {
            get
            {
                Database drawing = Home ?? _styles;
                return drawing == null || Unstyled ? ObjectId.Null : drawing.TextStyleId(Body.TextStyleName);
            }
            set
            {
                if (value.IsNull)
                {
                    RequireWrite();
                    return;
                }

                string name = TextStyleTableRecord.Record(value, Home).Name;
                Change<DxfMText>(text => text.TextStyleName = name);
                _styled = true;
                _styles = value.Database;
            }
        }

        /// <summary>Gets or sets whether the frame is filled behind the words.</summary>
        public bool BackgroundFill
        {
            get => Body.BackgroundFill;
            set =>
                Change<DxfMText>(text =>
                {
                    // A fill turned on is of the drawing window's colour, as AutoCAD 2021 turns one on.
                    bool turned = value && !text.BackgroundFill;
                    text.BackgroundFill = value;

                    if (turned)
                    {
                        text.UseBackgroundColor = true;
                    }
                });
        }

        /// <summary>Gets or sets whether the fill is the drawing window's colour.</summary>
        public bool UseBackgroundColor
        {
            get => Filled.UseBackgroundColor;
            set => Change<DxfMText>(text => text.UseBackgroundColor = value);
        }

        /// <summary>Gets or sets how far past the words the fill runs, 1 to 5 text heights.</summary>
        public double BackgroundScaleFactor
        {
            get => Filled.BackgroundScaleFactor;
            set => Change<DxfMText>(text => text.BackgroundScaleFactor = value);
        }

        /// <summary>Gets or sets the colour of the fill.</summary>
        public Color BackgroundFillColor
        {
            get => Color.Of(Filled.BackgroundFillColor);
            set
            {
                DxfColor color = (value ?? throw new NullReferenceException()).ToDxf();
                Change<DxfMText>(text => text.BackgroundFillColor = color);
            }
        }

        /// <summary>Gets or sets how much lets show through the fill.</summary>
        public Transparency BackgroundTransparency
        {
            get => Transparency.Of(Filled.BackgroundTransparency);
            set
            {
                DxfTransparency transparency = value.ToDxf();
                Change<DxfMText>(text => text.BackgroundTransparency = transparency);
            }
        }

        // What a fill has is not to be read of a text without one.
        private DxfMText Filled => Body.BackgroundFill ? Body : throw new Exception(ErrorStatus.NotApplicable);

        /// <summary>Gets or sets whether a frame is drawn about the words.</summary>
        public bool ShowBorders
        {
            get => Body.ShowBorders;
            set => Change<DxfMText>(text => text.ShowBorders = value);
        }

        /// <summary>Gets or sets whether the words run in one column, in columns of a number, or of a height.</summary>
        public ColumnType ColumnType
        {
            get => (ColumnType)Body.ColumnType;
            set => Change<DxfMText>(text => text.ColumnType = (DxfColumnType)value);
        }

        // What columns have is not to be read of a text without any.
        private DxfMText Columns =>
            Body.ColumnType != DxfColumnType.NoColumns ? Body : throw new Exception(ErrorStatus.NotApplicable);

        /// <summary>Gets or sets how many columns there are.</summary>
        public int ColumnCount
        {
            get => Columns.ColumnCount;
            set => Change<DxfMText>(text => text.ColumnCount = value);
        }

        /// <summary>Gets or sets the width of a column.</summary>
        public double ColumnWidth
        {
            get => Columns.ColumnWidth;
            set => Change<DxfMText>(text => text.ColumnWidth = value);
        }

        /// <summary>Gets or sets the space between two columns.</summary>
        public double ColumnGutterWidth
        {
            get => Columns.ColumnGutterWidth;
            set => Change<DxfMText>(text => text.ColumnGutterWidth = value);
        }

        /// <summary>Gets or sets whether the columns take their height from the frame.</summary>
        public bool ColumnAutoHeight
        {
            get => Columns.ColumnAutoHeight;
            set => Change<DxfMText>(text => text.ColumnAutoHeight = value);
        }

        /// <summary>Gets or sets whether the columns run the other way.</summary>
        public bool ColumnFlowReversed
        {
            get => Columns.ColumnFlowReversed;
            set => Change<DxfMText>(text => text.ColumnFlowReversed = value);
        }

        /// <summary>Gets the height of a column.</summary>
        /// <param name="index">Which, from 0.</param>
        /// <returns>The height.</returns>
        public double GetColumnHeight(int index)
        {
            double height = 0.0;
            DxfMText columns = Columns;
            Refusals.Run(() => height = columns.GetColumnHeight(index));
            return height;
        }

        /// <summary>Sets the height of a column.</summary>
        /// <param name="index">Which, from 0.</param>
        /// <param name="height">The height.</param>
        public void SetColumnHeight(int index, double height) =>
            Change<DxfMText>(text => text.SetColumnHeight(index, height));

        /// <summary>Puts the words in a number of columns.</summary>
        /// <param name="width">The width of a column.</param>
        /// <param name="gutter">The space between two.</param>
        /// <param name="count">How many.</param>
        public void SetStaticColumns(double width, double gutter, int count) =>
            Change<DxfMText>(text => text.SetStaticColumns(width, gutter, count));

        /// <summary>Puts the words in columns of a height.</summary>
        /// <param name="width">The width of a column.</param>
        /// <param name="gutter">The space between two.</param>
        /// <param name="auto_height">Whether the height is that of the frame.</param>
        public void SetDynamicColumns(double width, double gutter, bool auto_height) =>
            Change<DxfMText>(text => text.SetDynamicColumns(width, gutter, auto_height));

        /// <summary>Gets the corners of the frame: top left, top right, bottom left, bottom right.</summary>
        /// <returns>The four points, in world coordinates.</returns>
        public Point3dCollection GetBoundingPoints()
        {
            DxfMText text = Body;
            double width = text.Width > 0.0 ? text.Width : ActualWidth;
            double height = ActualHeight;
            int attachment = (int)text.Attachment - 1;
            Vector3d along = Wrapping.From(text.Direction).GetNormal();
            Vector3d up = Wrapping.From(text.Normal).GetNormal().CrossProduct(along);
            Point3d corner =
                Wrapping.From(text.Location)
                - (along * (width * (attachment % 3) / 2.0))
                + (up * (height * (attachment / 3) / 2.0));
            Point3d below = corner - (up * height);
            return new Point3dCollection(new[] { corner, corner + (along * width), below, below + (along * width) });
        }

        /// <summary>Gets or sets the words as RTF.</summary>
        public string ContentsRTF
        {
            get => Body.ContentsRTF;
            set => Change<DxfMText>(text => text.ContentsRTF = value ?? string.Empty);
        }

        /// <summary>Sets the words from RTF.</summary>
        /// <param name="value">The RTF.</param>
        /// <returns>The library's answer: 0 where it was read.</returns>
        public int SetContentsRtf(string value)
        {
            int answer = 0;
            Change<DxfMText>(text => answer = text.SetContentsRtf(value ?? string.Empty));
            return answer;
        }

        // Dimension.FieldToMText: the words the dimension's field shows, and the field.
        internal void TakeFieldOf(DxfDimension dimension) =>
            Change<DxfMText>(words =>
            {
                words.Contents = dimension.DimensionText;
                dimension.FieldToMText(words);
            });

        /// <summary>Gets the words with the codes of their fields in place of what the fields show.</summary>
        /// <returns>The words.</returns>
#pragma warning disable IDE1006 // AutoCAD's name begins with a small letter.
        public string getMTextWithFieldCodes() =>
            Home != null && Body.GetField() != null ? CadFields.CodesOf(Body) : Body.GetMTextWithFieldCodes();
#pragma warning restore IDE1006

        /// <summary>Makes what the fields of the text show its words, and takes the fields away.</summary>
        public void ConvertFieldToText() => Change<DxfMText>(text => text.ConvertFieldToText());

        /// <summary>Gets <c>\A</c>, the code of the alignment in a line.</summary>
        public static string AlignChange => DxfMText.AlignChange;

        /// <summary>Gets <c>{</c>, the start of a group.</summary>
        public static string BlockBegin => DxfMText.BlockBegin;

        /// <summary>Gets <c>}</c>, the end of a group.</summary>
        public static string BlockEnd => DxfMText.BlockEnd;

        /// <summary>Gets <c>\C</c>, the code of a colour.</summary>
        public static string ColorChange => DxfMText.ColorChange;

        /// <summary>Gets <c>\F</c>, the code of a font.</summary>
        public static string FontChange => DxfMText.FontChange;

        /// <summary>Gets <c>\H</c>, the code of a height.</summary>
        public static string HeightChange => DxfMText.HeightChange;

        /// <summary>Gets <c>\p</c>, which AutoCAD 2021 gives as the code of a line break.</summary>
        public static string LineBreak => @"\p";

        /// <summary>Gets <c>\~</c>, a space no line is wrapped at.</summary>
        public static string NonBreakSpace => DxfMText.NonBreakSpace;

        /// <summary>Gets <c>\Q</c>, the code of a slant.</summary>
        public static string ObliqueChange => DxfMText.ObliqueChange;

        /// <summary>Gets <c>\o</c>, which ends an overline.</summary>
        public static string OverlineOff => DxfMText.OverlineOff;

        /// <summary>Gets <c>\O</c>, which starts an overline.</summary>
        public static string OverlineOn => DxfMText.OverlineOn;

        /// <summary>Gets <c>\P</c>, the end of a paragraph.</summary>
        public static string ParagraphBreak => DxfMText.ParagraphBreak;

        /// <summary>Gets <c>\S</c>, the code of a stacked fraction.</summary>
        public static string StackStart => DxfMText.StackStart;

        /// <summary>Gets <c>\k</c>, which ends a line through.</summary>
        public static string StrikethroughOff => DxfMText.StrikethroughOff;

        /// <summary>Gets <c>\K</c>, which starts a line through.</summary>
        public static string StrikethroughOn => DxfMText.StrikethroughOn;

        /// <summary>Gets <c>\T</c>, the code of the space between letters.</summary>
        public static string TrackChange => DxfMText.TrackChange;

        /// <summary>Gets <c>\l</c>, which ends an underline.</summary>
        public static string UnderlineOff => DxfMText.UnderlineOff;

        /// <summary>Gets <c>\L</c>, which starts an underline.</summary>
        public static string UnderlineOn => DxfMText.UnderlineOn;

        /// <summary>Gets <c>\W</c>, the code of a width factor.</summary>
        public static string WidthChange => DxfMText.WidthChange;

        private protected override void TakeOwnDefaults(DxfDatabase drawing)
        {
            DxfMText text = Body;

            if ((Set & Given.Height) == 0 && drawing.Textsize > 0.0)
            {
                text.TextHeight = drawing.Textsize;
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
            Change<DxfMText>(text =>
            {
                text.TextStyleName = drawing.Textstyle;

                if (!given && drawing.Textsize > 0.0)
                {
                    text.TextHeight = drawing.Textsize;
                }
            });
            _styled = true;
            Set |= Given.Height;
        }

        private T Measure<T>(Func<T> read)
        {
            Database drawing = Home ?? _styles ?? HostApplicationServices.WorkingDatabase;
            return drawing == null ? read() : drawing.Measured(read);
        }

        private static void Framed(AttachmentPoint value)
        {
            if (value < AttachmentPoint.TopLeft || value > AttachmentPoint.BottomRight)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }
    }
}
