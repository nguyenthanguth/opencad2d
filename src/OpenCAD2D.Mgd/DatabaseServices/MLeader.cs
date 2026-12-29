using System;
using System.Collections;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Plane = OpenCAD2D.Geometry.Plane;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A multileader, as AutoCAD's <c>MLeader</c>: one content, words or a block, and leaders of one or more lines to it.
    /// </summary>
    public class MLeader : Entity
    {
        /// <summary>Makes a multileader with no content and no leaders, in no drawing.</summary>
        public MLeader()
            : base(new DxfMLeader()) { }

        internal MLeader(Database database, ulong handle)
            : base(database, handle) { }

        private DxfMLeader Leading => (DxfMLeader)Dxf;

        /// <summary>Gets or sets the size of the arrowheads.</summary>
        public double ArrowSize
        {
            get => Leading.ArrowSize;
            set => Change<DxfMLeader>(o => o.ArrowSize = value);
        }

        /// <summary>Gets or sets the block of the arrowheads; the null id for the closed filled one.</summary>
        public ObjectId ArrowSymbolId
        {
            get => IdOf(Leading.ArrowSymbol);
            set
            {
                DxfBlockTableRecord record = Wrapping.Record<DxfBlockTableRecord>(value, Home);
                Change<DxfMLeader>(o => o.ArrowSymbol = record);
            }
        }

        /// <summary>Gets or sets the colour of the block.</summary>
        public Color BlockColor
        {
            get => Color.Of(Leading.BlockColor);
            set => Change<DxfMLeader>(o => o.BlockColor = value.ToDxf());
        }

        /// <summary>Gets or sets where a leader meets the block.</summary>
        public BlockConnectionType BlockConnectionType
        {
            get => (BlockConnectionType)Leading.BlockConnectionType;
            set => Change<DxfMLeader>(o => o.BlockConnectionType = (DxfBlockConnectionType)value);
        }

        /// <summary>Gets or sets the turn of the block, in radians.</summary>
        public double BlockRotation
        {
            get => Leading.BlockRotation;
            set => Change<DxfMLeader>(o => o.BlockRotation = value);
        }

        /// <summary>Gets or sets the scale of the block.</summary>
        public Scale3d BlockScale
        {
            get => Scaled(Leading.BlockScale);
            set => Change<DxfMLeader>(o => o.BlockScale = new GeoVector3(value.X, value.Y, value.Z));
        }

        /// <summary>Gets or sets the length of the dogleg.</summary>
        public double DoglegLength
        {
            get => Leading.DoglegLength;
            set => Change<DxfMLeader>(o => o.DoglegLength = value);
        }

        /// <summary>Gets or sets whether a dogleg is drawn.</summary>
        public bool EnableDogleg
        {
            get => Leading.EnableDogleg;
            set => Change<DxfMLeader>(o => o.EnableDogleg = value);
        }

        /// <summary>Gets or sets whether a frame is drawn round the words.</summary>
        public bool EnableFrameText
        {
            get => Leading.EnableFrameText;
            set => Change<DxfMLeader>(o => o.EnableFrameText = value);
        }

        /// <summary>Gets or sets whether the leaders land.</summary>
        public bool EnableLanding
        {
            get => Leading.EnableLanding;
            set => Change<DxfMLeader>(o => o.EnableLanding = value);
        }

        /// <summary>Gets or sets whether the leaders run to the words.</summary>
        public bool ExtendLeaderToText
        {
            get => Leading.ExtendLeaderToText;
            set => Change<DxfMLeader>(o => o.ExtendLeaderToText = value);
        }

        /// <summary>Gets or sets the gap between the landing and the content.</summary>
        public double LandingGap
        {
            get => Leading.LandingGap;
            set => Change<DxfMLeader>(o => o.LandingGap = value);
        }

        /// <summary>Gets or sets the colour of the leader lines.</summary>
        public Color LeaderLineColor
        {
            get => Color.Of(Leading.LeaderLineColor);
            set => Change<DxfMLeader>(o => o.LeaderLineColor = value.ToDxf());
        }

        /// <summary>Gets or sets whether the lines are straight, splines or not drawn.</summary>
        public LeaderType LeaderLineType
        {
            get => (LeaderType)Leading.LeaderLineType;
            set => Change<DxfMLeader>(o => o.LeaderLineType = (DxfLeaderType)value);
        }

        /// <summary>Gets or sets the lineweight of the leader lines.</summary>
        public LineWeight LeaderLineWeight
        {
            get => (LineWeight)Leading.LeaderLineWeight;
            set => Change<DxfMLeader>(o => o.LeaderLineWeight = (DxfLineWeight)value);
        }

        /// <summary>Gets or sets the overall scale of the sizes.</summary>
        public double Scale
        {
            get => Leading.Scale;
            set => Change<DxfMLeader>(o => o.Scale = value);
        }

        /// <summary>Gets or sets how the lines of the words are aligned.</summary>
        public TextAlignmentType TextAlignmentType
        {
            get => (TextAlignmentType)Leading.TextAlignmentType;
            set => Change<DxfMLeader>(o => o.TextAlignmentType = (DxfTextAlignmentType)value);
        }

        /// <summary>Gets or sets how the words turn.</summary>
        public TextAngleType TextAngleType
        {
            get => (TextAngleType)Leading.TextAngleType;
            set => Change<DxfMLeader>(o => o.TextAngleType = (DxfTextAngleType)value);
        }

        /// <summary>Gets or sets whether the leaders come from the sides or from above and below.</summary>
        public TextAttachmentDirection TextAttachmentDirection
        {
            get => (TextAttachmentDirection)Leading.TextAttachmentDirection;
            set => Change<DxfMLeader>(o => o.TextAttachmentDirection = (DxfTextAttachmentDirection)value);
        }

        /// <summary>Gets or sets the colour of the words.</summary>
        public Color TextColor
        {
            get => Color.Of(Leading.TextColor);
            set => Change<DxfMLeader>(o => o.TextColor = value.ToDxf());
        }

        /// <summary>Gets or sets the height of the words.</summary>
        public double TextHeight
        {
            get => Leading.TextHeight;
            set => Change<DxfMLeader>(o => o.TextHeight = value);
        }

        /// <summary>Gets or sets the block shown as content.</summary>
        public ObjectId BlockContentId
        {
            get => IdOf(Leading.BlockContent);
            set
            {
                DxfBlockTableRecord record = Wrapping.Record<DxfBlockTableRecord>(value, Home);
                Change<DxfMLeader>(o => o.BlockContent = record);
            }
        }

        /// <summary>Gets or sets where the block stands.</summary>
        public Point3d BlockPosition
        {
            get => Wrapping.From(Leading.BlockPosition);
            set => Change<DxfMLeader>(o => o.BlockPosition = Wrapping.To(value));
        }

        /// <summary>Gets or sets where the words stand.</summary>
        public Point3d TextLocation
        {
            get => Wrapping.From(Leading.TextLocation);
            set => Change<DxfMLeader>(o => o.TextLocation = Wrapping.To(value));
        }

        /// <summary>Gets or sets whether the multileader is annotative.</summary>
        public bool EnableAnnotationScale
        {
            get => Leading.EnableAnnotationScale;
            set => Change<DxfMLeader>(o => o.EnableAnnotationScale = value);
        }

        /// <summary>Gets or sets what the leaders point to.</summary>
        public ContentType ContentType
        {
            get => (ContentType)Leading.ContentType;
            set => Change<DxfMLeader>(o => o.ContentType = (DxfContentType)value);
        }

        /// <summary>Gets or sets where the leaders meet the words.</summary>
        public TextAttachmentType TextAttachmentType
        {
            get => (TextAttachmentType)Leading.TextAttachmentType;
            set => Change<DxfMLeader>(o => o.TextAttachmentType = (DxfTextAttachmentType)value);
        }

        /// <summary>Gets or sets the multileader style; one of this drawing.</summary>
        public ObjectId MLeaderStyle
        {
            get
            {
                Database drawing = Home;
                string name = Leading.MLeaderStyle;
                return
                    drawing?.Drawing.MLeaderStyleDictionary is DxfDBDictionary styles
                    && !string.IsNullOrEmpty(name)
                    && styles.Contains(name)
                    ? drawing.IdOf(styles.GetAt(name))
                    : ObjectId.Null;
            }
            set
            {
                if (value.IsNull)
                {
                    throw new Exception(ErrorStatus.NullObjectId);
                }

                if (value.Database.Find(value.Number) is not DxfMLeaderStyle style)
                {
                    throw new Exception(ErrorStatus.NotThatKindOfClass);
                }

                Change<DxfMLeader>(l => l.MLeaderStyle = style.Name);
            }
        }

        /// <summary>Gets or sets the words of the content: a copy, in no drawing, so that a change is set back.</summary>
        /// <exception cref="InvalidOperationException">The content is not words.</exception>
        public MText MText
        {
            get =>
                Leading.ContentType == DxfContentType.MTextContent && Leading.MText is DxfMText words
                    ? (MText)Detached(words)
                    : throw new InvalidOperationException("The multileader's content is not words.");
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                var words = (DxfMText)value.Dxf;
                Change<DxfMLeader>(l => l.MText = words);
            }
        }

        /// <summary>Gets the value the multileader gives an attribute of its block, placed as the block places it.</summary>
        /// <param name="attDefId">The definition, an ATTDEF of the block.</param>
        /// <returns>An attribute in no drawing.</returns>
        /// <exception cref="Runtime.Exception">
        /// eNullObjectId where the content is no block, eInvalidInput for the null id, eKeyNotFound for an id of no
        /// attribute of the block.
        /// </exception>
        public AttributeReference GetBlockAttribute(ObjectId attDefId)
        {
            DxfBlockTableRecord block = Content ?? throw new Exception(ErrorStatus.NullObjectId);
            DxfAttributeDefinition definition = Definition(attDefId, block);
            var placed = new DxfBlockReference(Leading.BlockPosition, block)
            {
                ScaleFactors = Leading.BlockScale,
                Rotation = Leading.BlockRotation,
                Normal = Leading.Normal,
            };
            var attribute = new DxfAttributeReference();
            Refusals.Run(() =>
            {
                attribute.SetAttributeFromBlock(definition, placed.BlockTransform);
                attribute.TextString = Leading.GetBlockAttribute(definition).TextString;
            });
            return (AttributeReference)Detached(attribute);
        }

        /// <summary>Gives an attribute of the block a value: the words of the attribute given.</summary>
        /// <param name="attDefId">The definition, an ATTDEF of the block.</param>
        /// <param name="attributeValue">The attribute whose words are taken.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput where the content is no block or for the null id, eKeyNotFound for an id of no attribute of the
        /// block.
        /// </exception>
        public void SetBlockAttribute(ObjectId attDefId, AttributeReference attributeValue)
        {
            DxfBlockTableRecord block = Content ?? throw new Exception(ErrorStatus.InvalidInput);
            DxfAttributeDefinition definition = Definition(attDefId, block);
            ArgumentNullException.ThrowIfNull(attributeValue);
            var value = (DxfAttributeReference)attributeValue.Dxf;
            Change<DxfMLeader>(l => l.SetBlockAttribute(definition, value));
        }

        private DxfBlockTableRecord Content =>
            Leading.ContentType == DxfContentType.BlockContent ? Leading.BlockContent : null;

        private DxfAttributeDefinition Definition(ObjectId id, DxfBlockTableRecord block)
        {
            if (id.IsNull)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            return
                Home.Find(id.Number) is DxfAttributeDefinition definition
                && block.Any(e => ReferenceEquals(e, definition))
                ? definition
                : throw new Exception(ErrorStatus.KeyNotFound);
        }

        /// <summary>Gets the normal of the multileader's plane.</summary>
        public virtual Vector3d Normal => Wrapping.From(Leading.Normal);

        /// <summary>Puts the multileader onto a plane.</summary>
        /// <param name="value">The plane.</param>
        public virtual void SetPlane(Plane value)
        {
            ArgumentNullException.ThrowIfNull(value);
            var plane = new GeoPlane3(Wrapping.To(value.PointOnPlane), Wrapping.To(value.Normal));
            Change<DxfMLeader>(l => l.SetPlane(plane));
        }

        /// <summary>Gets whether there is a content to show.</summary>
        /// <returns>True where there is.</returns>
        public bool HasContent() => Leading.HasContent();

        /// <summary>Gets how many leaders there are.</summary>
        public int LeaderCount => Leading.LeaderCount;

        /// <summary>Gets how many leader lines there are.</summary>
        public int LeaderLineCount => Leading.LeaderLineCount;

        /// <summary>Gets the indexes of the leaders.</summary>
        /// <returns>The indexes, as numbers.</returns>
        public ArrayList GetLeaderIndexes() => new ArrayList(Leading.GetLeaderIndexes().ToArray());

        /// <summary>Gets the indexes of the lines of a leader.</summary>
        /// <param name="leaderIndex">The leader.</param>
        /// <returns>The indexes, as numbers.</returns>
        public ArrayList GetLeaderLineIndexes(int leaderIndex) =>
            new ArrayList(Indexed(() => Leading.GetLeaderLineIndexes(leaderIndex)).ToArray());

        /// <summary>Gets the leader a line belongs to.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <returns>The leader's index.</returns>
        public int GetLeaderIndex(int leaderLineIndex) => Indexed(() => Leading.GetLeaderIndex(leaderLineIndex));

        /// <summary>Gets how many vertices a line has.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <returns>The number.</returns>
        public int VerticesCount(int leaderLineIndex) => Indexed(() => Leading.VerticesCount(leaderLineIndex));

        /// <summary>Gets a vertex of a line.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <param name="index">The vertex, from the arrowhead.</param>
        /// <returns>The vertex in world coordinates.</returns>
        public Point3d GetVertex(int leaderLineIndex, int index) =>
            Indexed(() => Wrapping.From(Leading.GetVertex(leaderLineIndex, index)));

        /// <summary>Gets where a line's arrowhead is.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <returns>The point.</returns>
        public Point3d GetFirstVertex(int leaderLineIndex) =>
            Indexed(() => Wrapping.From(Leading.GetFirstVertex(leaderLineIndex)));

        /// <summary>Gets where a line ends.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <returns>The point.</returns>
        public Point3d GetLastVertex(int leaderLineIndex) =>
            Indexed(() => Wrapping.From(Leading.GetLastVertex(leaderLineIndex)));

        /// <summary>Moves a vertex of a line.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <param name="index">The vertex.</param>
        /// <param name="point">Where it goes.</param>
        public void SetVertex(int leaderLineIndex, int index, Point3d point) =>
            Line(l => l.SetVertex(leaderLineIndex, index, Wrapping.To(point)));

        /// <summary>Moves a line's arrowhead.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <param name="point">Where it goes.</param>
        public void SetFirstVertex(int leaderLineIndex, Point3d point) =>
            Line(l => l.SetFirstVertex(leaderLineIndex, Wrapping.To(point)));

        /// <summary>Moves the end of a line.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <param name="point">Where it goes.</param>
        public void SetLastVertex(int leaderLineIndex, Point3d point) =>
            Line(l => l.SetLastVertex(leaderLineIndex, Wrapping.To(point)));

        /// <summary>Adds a vertex before the arrowhead, which it becomes.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <param name="point">The vertex.</param>
        public void AddFirstVertex(int leaderLineIndex, Point3d point) =>
            Line(l => l.AddFirstVertex(leaderLineIndex, Wrapping.To(point)));

        /// <summary>Adds a vertex at the end of a line.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <param name="point">The vertex.</param>
        public void AddLastVertex(int leaderLineIndex, Point3d point) =>
            Line(l => l.AddLastVertex(leaderLineIndex, Wrapping.To(point)));

        /// <summary>Takes a line's arrowhead vertex away.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        public void RemoveFirstVertex(int leaderLineIndex) => Line(l => l.RemoveFirstVertex(leaderLineIndex));

        /// <summary>Takes a line's last vertex away.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        public void RemoveLastVertex(int leaderLineIndex) => Line(l => l.RemoveLastVertex(leaderLineIndex));

        /// <summary>Adds a leader with no lines.</summary>
        /// <returns>The leader's index.</returns>
        public int AddLeader()
        {
            int made = 0;
            Line(l => made = l.AddLeader());
            return made;
        }

        /// <summary>Adds a line with no vertices to a leader.</summary>
        /// <param name="leaderIndex">The leader.</param>
        /// <returns>The line's index.</returns>
        public int AddLeaderLine(int leaderIndex)
        {
            int made = 0;
            Line(l => made = l.AddLeaderLine(leaderIndex));
            return made;
        }

        /// <summary>Adds a line from a point to the content.</summary>
        /// <param name="point">Where its arrowhead goes.</param>
        /// <returns>The line's index.</returns>
        public int AddLeaderLine(Point3d point)
        {
            int made = 0;
            Line(l => made = l.AddLeaderLine(Wrapping.To(point)));
            return made;
        }

        /// <summary>Takes a leader away with its lines.</summary>
        /// <param name="index">The leader.</param>
        public void RemoveLeader(int index) => Line(l => l.RemoveLeader(index));

        /// <summary>Takes a line away.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        public void RemoveLeaderLine(int leaderLineIndex) => Line(l => l.RemoveLeaderLine(leaderLineIndex));

        /// <summary>Moves the whole multileader, or the content with the doglegs.</summary>
        /// <param name="vec">How far.</param>
        /// <param name="type">What moves.</param>
        public void MoveMLeader(Vector3d vec, MoveType type) =>
            Line(l => l.MoveMLeader(Wrapping.To(vec), (DxfMoveType)type));

        /// <summary>Gets the direction of a leader's dogleg.</summary>
        /// <param name="leaderIndex">The leader.</param>
        /// <returns>The direction.</returns>
        public Vector3d GetDogleg(int leaderIndex) => Indexed(() => Wrapping.From(Leading.GetDogleg(leaderIndex)));

        /// <summary>Sets the direction of a leader's dogleg.</summary>
        /// <param name="leaderIndex">The leader.</param>
        /// <param name="vector">The direction.</param>
        public void SetDogleg(int leaderIndex, Vector3d vector) =>
            Line(l => l.SetDogleg(leaderIndex, Wrapping.To(vector)));

        /// <summary>Gets the length of a leader's dogleg.</summary>
        /// <param name="leaderIndex">The leader.</param>
        /// <returns>The length.</returns>
        public double GetDoglegLength(int leaderIndex) => Indexed(() => Leading.GetDoglegLength(leaderIndex));

        /// <summary>Sets the length of a leader's dogleg.</summary>
        /// <param name="leaderIndex">The leader.</param>
        /// <param name="doglegLength">The length.</param>
        public void SetDoglegLength(int leaderIndex, double doglegLength) =>
            Line(l => l.SetDoglegLength(leaderIndex, doglegLength));

        /// <summary>Gets whether a line is straight, a spline or not drawn.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <returns>The kind.</returns>
        public LeaderType GetLeaderLineType(int leaderLineIndex) =>
            Indexed(() => (LeaderType)Leading.GetLeaderLineType(leaderLineIndex));

        /// <summary>Sets whether a line is straight, a spline or not drawn.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <param name="leaderLineType">The kind.</param>
        public void SetLeaderLineType(int leaderLineIndex, LeaderType leaderLineType) =>
            Line(l => l.SetLeaderLineType(leaderLineIndex, (DxfLeaderType)leaderLineType));

        /// <summary>Gets the colour of a line.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <returns>The colour.</returns>
        public Color GetLeaderLineColor(int leaderLineIndex) =>
            Indexed(() => Color.Of(Leading.GetLeaderLineColor(leaderLineIndex)));

        /// <summary>Sets the colour of a line.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <param name="leaderLineTypeId">The colour, named as AutoCAD names it.</param>
        public void SetLeaderLineColor(int leaderLineIndex, Color leaderLineTypeId)
        {
            ArgumentNullException.ThrowIfNull(leaderLineTypeId);
            Line(l => l.SetLeaderLineColor(leaderLineIndex, leaderLineTypeId.ToDxf()));
        }

        /// <summary>Gets the lineweight of a line.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <returns>The lineweight.</returns>
        public LineWeight GetLeaderLineWeight(int leaderLineIndex) =>
            Indexed(() => (LineWeight)Leading.GetLeaderLineWeight(leaderLineIndex));

        /// <summary>Sets the lineweight of a line.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <param name="leaderLineWeight">The lineweight.</param>
        public void SetLeaderLineWeight(int leaderLineIndex, LineWeight leaderLineWeight) =>
            Line(l => l.SetLeaderLineWeight(leaderLineIndex, (DxfLineWeight)leaderLineWeight));

        /// <summary>Gets the arrowhead size of a line.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <returns>The size.</returns>
        public double GetArrowSize(int leaderLineIndex) => Indexed(() => Leading.GetArrowSize(leaderLineIndex));

        /// <summary>Sets the arrowhead size of a line.</summary>
        /// <param name="leaderLineIndex">The line.</param>
        /// <param name="arrowSize">The size.</param>
        public void SetArrowSize(int leaderLineIndex, double arrowSize) =>
            Line(l => l.SetArrowSize(leaderLineIndex, arrowSize));

        /// <summary>Gets where the leaders from one side meet the words.</summary>
        /// <param name="leaderDirection">The side.</param>
        /// <returns>The attachment.</returns>
        public TextAttachmentType GetTextAttachmentType(LeaderDirectionType leaderDirection) =>
            (TextAttachmentType)Leading.GetTextAttachmentType((DxfLeaderDirectionType)leaderDirection);

        /// <summary>Sets where the leaders from one side meet the words.</summary>
        /// <param name="textAttachmentType">The attachment.</param>
        /// <param name="leaderDirection">The side.</param>
        public void SetTextAttachmentType(TextAttachmentType textAttachmentType, LeaderDirectionType leaderDirection) =>
            Line(l =>
                l.SetTextAttachmentType(
                    (DxfTextAttachmentType)textAttachmentType,
                    (DxfLeaderDirectionType)leaderDirection
                )
            );

        /// <summary>Takes a multileader style's values for what the multileader overrides of its own.</summary>
        /// <param name="mleaderStyle">The style written into, in no drawing or open for write.</param>
        public void getOverridedMLeaderStyle(MLeaderStyle mleaderStyle)
        {
            ArgumentNullException.ThrowIfNull(mleaderStyle);
            var into = (DxfMLeaderStyle)mleaderStyle.Dxf;
            Refusals.Run(() => Leading.GetOverridedMLeaderStyle(into));
        }

        private static Scale3d Scaled(GeoVector3 scale) => new(scale.X, scale.Y, scale.Z);

        private ObjectId IdOf(DxfDBObject record) =>
            record == null
                ? ObjectId.Null
                : (Home ?? HostApplicationServices.WorkingDatabase)?.IdOf(record) ?? ObjectId.Null;

        private void Line(Action<DxfMLeader> write) => Change<DxfMLeader>(l => Numbered(() => write(l)));

        private static T Indexed<T>(Func<T> read)
        {
            T answer = default;
            Refusals.Run(() => Numbered(() => answer = read()));
            return answer;
        }

        // A leader or a line of a number there is none of is eInvalidIndex, as AutoCAD 2021.
        private static void Numbered(Action call)
        {
            try
            {
                call();
            }
            catch (ArgumentOutOfRangeException)
            {
                throw new Exception(ErrorStatus.InvalidIndex);
            }
        }
    }
}
