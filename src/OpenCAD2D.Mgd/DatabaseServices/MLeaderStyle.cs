using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A multileader style, as AutoCAD's <c>MLeaderStyle</c>, kept in the drawing's dictionary ACAD_MLEADERSTYLE by its
    /// name.
    /// </summary>
    public class MLeaderStyle : DBObject
    {
        /// <summary>Makes a style, in no drawing: <see cref="PostMLeaderStyleToDb"/> puts it in one.</summary>
        public MLeaderStyle()
            : base(AsAutoCad()) { }

        // The values of a new style of AutoCAD 2021.
        private static DxfMLeaderStyle AsAutoCad()
        {
            DxfColor byLayer = Color.FromColorIndex(ColorMethod.ByLayer, 256).ToDxf();
            return new DxfMLeaderStyle
            {
                ArrowSize = 0.18,
                BreakSize = 0.125,
                DoglegLength = 2.0,
                LandingGap = 0.4,
                TextHeight = 0.2,
                LeaderLineColor = byLayer,
                TextColor = byLayer,
                BlockColor = byLayer,
                ExtendLeaderToText = true,
                TextAngleType = DxfTextAngleType.InsertAngle,
            };
        }

        internal MLeaderStyle(Database database, ulong handle)
            : base(database, handle) { }

        private DxfMLeaderStyle Style => (DxfMLeaderStyle)Dxf;

        /// <summary>Gets or sets the name, which the dictionary of styles keeps.</summary>
        /// <exception cref="Runtime.Exception">eOwnerNotSet for a style in no drawing.</exception>
        public string Name
        {
            get => Home == null ? throw new Exception(ErrorStatus.OwnerNotSet) : Style.Name ?? string.Empty;
            set
            {
                if (Home == null || string.IsNullOrEmpty(value))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                // The name is the key the dictionary keeps the style under.
                string now = Name;
                using Transaction tr = Home.TransactionManager.StartOpenCloseTransaction();
                ((DBDictionary)tr.GetObject(Home.MLeaderStyleDictionaryId, OpenMode.ForWrite)).SetName(now, value);
                tr.Commit();
            }
        }

        /// <summary>
        /// Gets or sets the words a new multileader of the style is offered: a copy of them, of the style's text height,
        /// empty where the style has none.
        /// </summary>
        public MText DefaultMText
        {
            get
            {
                var style = (DxfMLeaderStyle)Dxf;
                var words = (MText)Detached(style.DefaultMText ?? new DxfMText());

                if (style.TextHeight > 0.0)
                {
                    words.TextHeight = style.TextHeight;
                }

                return words;
            }
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                var words = (DxfMText)value.Dxf;
                Change<DxfMLeaderStyle>(o => o.DefaultMText = words);
            }
        }

        /// <summary>Gets or sets the size of the arrowheads.</summary>
        public double ArrowSize
        {
            get => Style.ArrowSize;
            set => Change<DxfMLeaderStyle>(o => o.ArrowSize = value);
        }

        /// <summary>Gets or sets the block of the arrowheads; the null id for the closed filled one.</summary>
        public ObjectId ArrowSymbolId
        {
            get => IdOf(Style.ArrowSymbol);
            set
            {
                DxfBlockTableRecord record = Wrapping.Record<DxfBlockTableRecord>(value, Home);
                Change<DxfMLeaderStyle>(o => o.ArrowSymbol = record);
            }
        }

        /// <summary>Gets or sets the colour of the block.</summary>
        public Color BlockColor
        {
            get => Color.Of(Style.BlockColor);
            set => Change<DxfMLeaderStyle>(o => o.BlockColor = value.ToDxf());
        }

        /// <summary>Gets or sets where a leader meets the block.</summary>
        public BlockConnectionType BlockConnectionType
        {
            get => (BlockConnectionType)Style.BlockConnectionType;
            set => Change<DxfMLeaderStyle>(o => o.BlockConnectionType = (DxfBlockConnectionType)value);
        }

        /// <summary>Gets or sets the scale of the block.</summary>
        public Scale3d BlockScale
        {
            get => Scaled(Style.BlockScale);
            set => Change<DxfMLeaderStyle>(o => o.BlockScale = new GeoVector3(value.X, value.Y, value.Z));
        }

        /// <summary>Gets or sets the length of the dogleg.</summary>
        public double DoglegLength
        {
            get => Style.DoglegLength;
            set => Change<DxfMLeaderStyle>(o => o.DoglegLength = value);
        }

        /// <summary>Gets or sets whether a dogleg is drawn.</summary>
        public bool EnableDogleg
        {
            get => Style.EnableDogleg;
            set => Change<DxfMLeaderStyle>(o => o.EnableDogleg = value);
        }

        /// <summary>Gets or sets whether a frame is drawn round the words.</summary>
        public bool EnableFrameText
        {
            get => Style.EnableFrameText;
            set => Change<DxfMLeaderStyle>(o => o.EnableFrameText = value);
        }

        /// <summary>Gets or sets whether the leaders land.</summary>
        public bool EnableLanding
        {
            get => Style.EnableLanding;
            set => Change<DxfMLeaderStyle>(o => o.EnableLanding = value);
        }

        /// <summary>Gets or sets whether the leaders run to the words.</summary>
        public bool ExtendLeaderToText
        {
            get => Style.ExtendLeaderToText;
            set => Change<DxfMLeaderStyle>(o => o.ExtendLeaderToText = value);
        }

        /// <summary>Gets or sets the gap between the landing and the content.</summary>
        public double LandingGap
        {
            get => Style.LandingGap;
            set => Change<DxfMLeaderStyle>(o => o.LandingGap = value);
        }

        /// <summary>Gets or sets the colour of the leader lines.</summary>
        public Color LeaderLineColor
        {
            get => Color.Of(Style.LeaderLineColor);
            set => Change<DxfMLeaderStyle>(o => o.LeaderLineColor = value.ToDxf());
        }

        /// <summary>Gets or sets whether the lines are straight, splines or not drawn.</summary>
        public LeaderType LeaderLineType
        {
            get => (LeaderType)Style.LeaderLineType;
            set => Change<DxfMLeaderStyle>(o => o.LeaderLineType = (DxfLeaderType)value);
        }

        /// <summary>Gets or sets the lineweight of the leader lines.</summary>
        public LineWeight LeaderLineWeight
        {
            get => (LineWeight)Style.LeaderLineWeight;
            set => Change<DxfMLeaderStyle>(o => o.LeaderLineWeight = (DxfLineWeight)value);
        }

        /// <summary>Gets or sets the overall scale of the sizes.</summary>
        public double Scale
        {
            get => Style.Scale;
            set => Change<DxfMLeaderStyle>(o => o.Scale = value);
        }

        /// <summary>Gets or sets how the words turn.</summary>
        public TextAngleType TextAngleType
        {
            get => (TextAngleType)Style.TextAngleType;
            set => Change<DxfMLeaderStyle>(o => o.TextAngleType = (DxfTextAngleType)value);
        }

        /// <summary>Gets or sets whether the leaders come from the sides or from above and below.</summary>
        public TextAttachmentDirection TextAttachmentDirection
        {
            get => (TextAttachmentDirection)Style.TextAttachmentDirection;
            set => Change<DxfMLeaderStyle>(o => o.TextAttachmentDirection = (DxfTextAttachmentDirection)value);
        }

        /// <summary>Gets or sets the colour of the words.</summary>
        public Color TextColor
        {
            get => Color.Of(Style.TextColor);
            set => Change<DxfMLeaderStyle>(o => o.TextColor = value.ToDxf());
        }

        /// <summary>Gets or sets the height of the words.</summary>
        public double TextHeight
        {
            get => Style.TextHeight;
            set => Change<DxfMLeaderStyle>(o => o.TextHeight = value);
        }

        /// <summary>Gets the turn of the block, in radians.</summary>
        public double BlockRotation => Style.BlockRotation;

        /// <summary>Gets whether the block turns by the style.</summary>
        public bool EnableBlockRotation => Style.EnableBlockRotation;

        /// <summary>Gets or sets the block shown as content.</summary>
        public ObjectId BlockId
        {
            get => IdOf(Style.Block);
            set
            {
                DxfBlockTableRecord record = Wrapping.Record<DxfBlockTableRecord>(value, Home);
                Change<DxfMLeaderStyle>(o => o.Block = record);
            }
        }

        /// <summary>Gets or sets the length of a break.</summary>
        public double BreakSize
        {
            get => Style.BreakSize;
            set => Change<DxfMLeaderStyle>(o => o.BreakSize = value);
        }

        /// <summary>Gets or sets what the leaders point to.</summary>
        public ContentType ContentType
        {
            get => (ContentType)Style.ContentType;
            set => Change<DxfMLeaderStyle>(o => o.ContentType = (DxfContentType)value);
        }

        /// <summary>Gets or sets how many points a leader is given at most.</summary>
        public int MaxLeaderSegmentsPoints
        {
            get => Style.MaxLeaderSegmentsPoints;
            set => Change<DxfMLeaderStyle>(o => o.MaxLeaderSegmentsPoints = value);
        }

        /// <summary>Gets or sets the angle the first segment keeps.</summary>
        public AngleConstraint FirstSegmentAngleConstraint
        {
            get => (AngleConstraint)Style.FirstSegmentAngleConstraint;
            set => Change<DxfMLeaderStyle>(o => o.FirstSegmentAngleConstraint = (DxfAngleConstraint)value);
        }

        /// <summary>Gets or sets the angle the second segment keeps.</summary>
        public AngleConstraint SecondSegmentAngleConstraint
        {
            get => (AngleConstraint)Style.SecondSegmentAngleConstraint;
            set => Change<DxfMLeaderStyle>(o => o.SecondSegmentAngleConstraint = (DxfAngleConstraint)value);
        }

        /// <summary>Gets or sets the linetype of the leader lines.</summary>
        public ObjectId LeaderLineTypeId
        {
            get => IdOf(Style.LeaderLineLinetype);
            set
            {
                DxfLinetypeTableRecord record = Wrapping.Record<DxfLinetypeTableRecord>(value, Home);
                Change<DxfMLeaderStyle>(o => o.LeaderLineLinetype = record);
            }
        }

        /// <summary>Gets or sets whether the words are always aligned left.</summary>
        public bool TextAlignAlwaysLeft
        {
            get => Style.TextAlignAlwaysLeft;
            set => Change<DxfMLeaderStyle>(o => o.TextAlignAlwaysLeft = value);
        }

        /// <summary>Gets or sets the text style of the words.</summary>
        public ObjectId TextStyleId
        {
            get => IdOf(Style.TextStyle);
            set
            {
                DxfTextStyleTableRecord record = Wrapping.Record<DxfTextStyleTableRecord>(value, Home);
                Change<DxfMLeaderStyle>(o => o.TextStyle = record);
            }
        }

        /// <summary>Gets where the leaders from one side meet the words.</summary>
        /// <param name="leaderDirection">The side.</param>
        /// <returns>The attachment.</returns>
        public TextAttachmentType GetTextAttachmentType(LeaderDirectionType leaderDirection) =>
            (TextAttachmentType)Style.GetTextAttachmentType((DxfLeaderDirectionType)leaderDirection);

        /// <summary>Sets where the leaders from one side meet the words.</summary>
        /// <param name="textAttachmentType">The attachment.</param>
        /// <param name="leaderDirection">The side.</param>
        public void SetTextAttachmentType(TextAttachmentType textAttachmentType, LeaderDirectionType leaderDirection) =>
            Change<DxfMLeaderStyle>(s =>
                s.SetTextAttachmentType(
                    (DxfTextAttachmentType)textAttachmentType,
                    (DxfLeaderDirectionType)leaderDirection
                )
            );

        /// <summary>Gets where the leaders meet the words.</summary>
        public TextAttachmentType TextAttachmentType
        {
            get => (TextAttachmentType)Style.TextAttachmentType;
            set => SetTextAttachmentType(value, LeaderDirectionType.LeftLeader);
        }

        /// <summary>Puts the style into a drawing's dictionary of styles under a name.</summary>
        /// <param name="db">The drawing.</param>
        /// <param name="styleName">The name.</param>
        /// <returns>The style's id.</returns>
        /// <exception cref="Runtime.Exception">eDuplicateKey for a name in use.</exception>
        public ObjectId PostMLeaderStyleToDb(Database db, string styleName)
        {
            ArgumentNullException.ThrowIfNull(db);

            // A drawing read from a file may have no dictionary of styles yet, which AutoCAD makes as it reads.
            if (db.MLeaderStyleDictionaryId.IsNull)
            {
                using Transaction first = db.TransactionManager.StartOpenCloseTransaction();
                var named = (DBDictionary)first.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForWrite);
                named.SetAt("ACAD_MLEADERSTYLE", new DBDictionary());
                first.Commit();
            }

            using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            var styles = (DBDictionary)tr.GetObject(db.MLeaderStyleDictionaryId, OpenMode.ForWrite);

            if (styles.Contains(styleName))
            {
                throw new Exception(ErrorStatus.DuplicateKey);
            }

            ObjectId id = styles.SetAt(styleName, this);
            tr.Commit();
            return id;
        }

        private static Scale3d Scaled(GeoVector3 scale) => new(scale.X, scale.Y, scale.Z);

        private ObjectId IdOf(DxfDBObject record) =>
            record == null
                ? ObjectId.Null
                : (Home ?? HostApplicationServices.WorkingDatabase)?.IdOf(record) ?? ObjectId.Null;
    }
}
