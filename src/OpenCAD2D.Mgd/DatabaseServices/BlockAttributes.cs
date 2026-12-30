using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// The definition of an attribute in a block, as AutoCAD's <c>AttributeDefinition</c>: a text whose
    /// <see cref="DBText.TextString"/> is the default value, with a tag and a prompt.
    /// </summary>
    public class AttributeDefinition : DBText
    {
        /// <summary>Makes an empty definition at the origin, in no drawing.</summary>
        public AttributeDefinition()
            : base(new DxfAttributeDefinition()) { }

        /// <summary>Makes a definition, in no drawing.</summary>
        /// <param name="position">Where it stands.</param>
        /// <param name="value">The default value.</param>
        /// <param name="tag">The name it is found by.</param>
        /// <param name="prompt">What INSERT asks.</param>
        /// <param name="style">The text style; no id takes the current one.</param>
        public AttributeDefinition(Point3d position, string value, string tag, string prompt, ObjectId style)
            : base(Make(position, value, tag, prompt, style)) => Styled(style);

        internal AttributeDefinition(Database database, ulong handle)
            : base(database, handle) { }

        private DxfAttributeDefinition Definition => (DxfAttributeDefinition)Dxf;

        /// <summary>
        /// Gets the box of the tag's words. A definition that is not constant and stands in a block, which draws nothing
        /// there, has none, as in AutoCAD 2021.
        /// </summary>
        /// <exception cref="Runtime.Exception">eNullExtents for a definition in a block that is not constant.</exception>
        public override Extents3d GeometricExtents =>
            Asked(() =>
                !Definition.Constant && !(Definition.Owner is DxfBlockTableRecord { IsLayout: true })
                    ? throw new Exception(ErrorStatus.NullExtents)
                    : base.GeometricExtents
            );

        /// <summary>Gets or sets the name attributes made of it are found by.</summary>
        public string Tag
        {
            get => Definition.Tag;
            set => Change<DxfAttributeDefinition>(definition => definition.Tag = value ?? string.Empty);
        }

        /// <summary>Gets or sets what INSERT asks for the value.</summary>
        public string Prompt
        {
            get => Definition.Prompt;
            set => Change<DxfAttributeDefinition>(definition => definition.Prompt = value ?? string.Empty);
        }

        /// <summary>Gets or sets whether the attributes are not shown.</summary>
        public bool Invisible
        {
            get => Definition.Invisible;
            set => Change<DxfAttributeDefinition>(definition => definition.Invisible = value);
        }

        /// <summary>Gets or sets whether the value is one for every insert: no attribute is made of it.</summary>
        public bool Constant
        {
            get => Definition.Constant;
            set => Change<DxfAttributeDefinition>(definition => definition.Constant = value);
        }

        /// <summary>Gets or sets whether INSERT asks to check the value.</summary>
        public bool Verifiable
        {
            get => Definition.Verifiable;
            set => Change<DxfAttributeDefinition>(definition => definition.Verifiable = value);
        }

        /// <summary>Gets or sets whether INSERT takes the default without asking.</summary>
        public bool Preset
        {
            get => Definition.Preset;
            set => Change<DxfAttributeDefinition>(definition => definition.Preset = value);
        }

        /// <summary>Gets or sets the length of a field of the value.</summary>
        public int FieldLength
        {
            get => Definition.FieldLength;
            set => Change<DxfAttributeDefinition>(definition => definition.FieldLength = value);
        }

        /// <summary>Gets or sets whether the attribute's place in the block reference is held.</summary>
        public bool LockPositionInBlock
        {
            get => Definition.LockPositionInBlock;
            set => Change<DxfAttributeDefinition>(definition => definition.LockPositionInBlock = value);
        }

        /// <summary>Gets or sets whether the value has several lines, kept as an MTEXT.</summary>
        public bool IsMTextAttributeDefinition
        {
            get => Definition.IsMTextAttributeDefinition;
            set => Change<DxfAttributeDefinition>(definition => definition.IsMTextAttributeDefinition = value);
        }

        /// <summary>Gets a copy of the MTEXT of a definition of several lines, or sets it.</summary>
        /// <exception cref="InvalidOperationException">The definition is of one line.</exception>
        public MText MTextAttributeDefinition
        {
            get =>
                Definition.IsMTextAttributeDefinition
                    ? (MText)Detached(Definition.MTextAttributeDefinition)
                    : throw new InvalidOperationException("The definition is of one line.");
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                var words = (DxfMText)value.Dxf;
                Change<DxfAttributeDefinition>(definition =>
                {
                    GeoPoint3 start = definition.Position;
                    definition.MTextAttributeDefinition = Laid(words, definition);
                    definition.Position = start;
                });
            }
        }

        /// <summary>Writes the MTEXT's words into the definition's text again.</summary>
        public void UpdateMTextAttributeDefinition() =>
            Change<DxfAttributeDefinition>(definition => definition.UpdateMTextAttributeDefinition());

        // The MTEXT of an attribute of several lines as AutoCAD 2021 keeps it, whatever the one given says: its words and
        // width kept, standing where the attribute's text does. A text on its baseline has the top of its first line a
        // height above it.
        internal static DxfMText Laid(DxfMText words, DxfDBText text)
        {
            DxfMText laid = null;
            Refusals.Run(() => laid = (DxfMText)words.Clone());
            DxfTextHorizontalMode along = text.HorizontalMode;
            bool onBase = text.VerticalMode == DxfTextVerticalMode.TextBase;
            bool fromStart =
                onBase
                && (
                    along == DxfTextHorizontalMode.TextLeft
                    || along == DxfTextHorizontalMode.TextAlign
                    || along == DxfTextHorizontalMode.TextFit
                );
            laid.Normal = text.Normal;
            laid.Rotation = text.Rotation;
            laid.TextHeight = text.Height;
            laid.TextStyleName = text.TextStyleName;
            laid.Attachment =
                !onBase ? (DxfAttachmentPoint)text.Justify
                : fromStart ? DxfAttachmentPoint.TopLeft
                : along == DxfTextHorizontalMode.TextRight ? DxfAttachmentPoint.TopRight
                : DxfAttachmentPoint.TopCenter;
            GeoPoint3 at = fromStart ? text.Position : text.AlignmentPoint;

            if (onBase)
            {
                Vector3d up = Wrapping.From(laid.Normal).CrossProduct(Wrapping.From(laid.Direction)).GetNormal();
                at = Wrapping.To(Wrapping.From(at) + (up * text.Height));
            }

            laid.Location = at;
            return laid;
        }

        private static DxfAttributeDefinition Make(
            Point3d position,
            string value,
            string tag,
            string prompt,
            ObjectId style
        )
        {
            DxfTextStyleTableRecord record = StyleOf(style);
            return Wrapping.Made(() =>
                new DxfAttributeDefinition(
                    Wrapping.To(position),
                    value ?? string.Empty,
                    tag ?? string.Empty,
                    prompt ?? string.Empty,
                    record
                )
            );
        }
    }

    /// <summary>
    /// The value of an attribute on one block reference, as AutoCAD's <c>AttributeReference</c>. Make one, give it the
    /// definition's look with <see cref="SetAttributeFromBlock(AttributeDefinition, Matrix3d)"/>, set its
    /// <see cref="DBText.TextString"/> and append it to <see cref="BlockReference.AttributeCollection"/>.
    /// </summary>
    public class AttributeReference : DBText
    {
        /// <summary>Makes an empty attribute, in no drawing.</summary>
        public AttributeReference()
            : base(new DxfAttributeReference()) { }

        /// <summary>Makes an attribute, in no drawing.</summary>
        /// <param name="position">Where it stands, in world coordinates.</param>
        /// <param name="value">The value.</param>
        /// <param name="tag">The name it is found by.</param>
        /// <param name="style">The text style; no id takes the current one.</param>
        public AttributeReference(Point3d position, string value, string tag, ObjectId style)
            : base(Make(position, value, tag, style)) => Styled(style);

        internal AttributeReference(Database database, ulong handle)
            : base(database, handle) { }

        private DxfAttributeReference Attribute => (DxfAttributeReference)Dxf;

        // The definition whose field the attribute takes once it is in a drawing; null once other words are given.
        private DxfAttributeDefinition _fieldOf;

        private protected override void Retyped() => _fieldOf = null;

        // The definition's field, as AutoCAD 2021's SetAttributeFromBlock brings it, given to the attribute in a drawing.
        internal void TakeField()
        {
            if (_fieldOf != null)
            {
                CadFields.Copy(_fieldOf, Attribute);
                _fieldOf = null;
            }
        }

        /// <summary>Gets or sets the name it is found by.</summary>
        public string Tag
        {
            get => Attribute.Tag;
            set => Change<DxfAttributeReference>(attribute => attribute.Tag = value ?? string.Empty);
        }

        /// <summary>Gets or sets whether it is not shown.</summary>
        public bool Invisible
        {
            get => Attribute.Invisible;
            set => Change<DxfAttributeReference>(attribute => attribute.Invisible = value);
        }

        /// <summary>Gets whether its value is constant.</summary>
        public bool IsConstant => Attribute.IsConstant;

        /// <summary>Gets whether its value was checked when it was inserted.</summary>
        public bool IsVerifiable => Attribute.IsVerifiable;

        /// <summary>Gets whether it takes its default without being asked.</summary>
        public bool IsPreset => Attribute.IsPreset;

        /// <summary>Gets or sets the length of a field of the value.</summary>
        public int FieldLength
        {
            get => Attribute.FieldLength;
            set => Change<DxfAttributeReference>(attribute => attribute.FieldLength = value);
        }

        /// <summary>Gets or sets whether its place in the block reference is held.</summary>
        public bool LockPositionInBlock
        {
            get => Attribute.LockPositionInBlock;
            set => Change<DxfAttributeReference>(attribute => attribute.LockPositionInBlock = value);
        }

        /// <summary>Gets or sets whether the value has several lines, kept as an MTEXT.</summary>
        public bool IsMTextAttribute
        {
            get => Attribute.IsMTextAttribute;
            set => Change<DxfAttributeReference>(attribute => attribute.IsMTextAttribute = value);
        }

        /// <summary>Gets a copy of the MTEXT of an attribute of several lines, or sets it.</summary>
        /// <exception cref="InvalidOperationException">The attribute is of one line.</exception>
        public MText MTextAttribute
        {
            get =>
                Attribute.IsMTextAttribute
                    ? (MText)Detached(Attribute.MTextAttribute)
                    : throw new InvalidOperationException("The attribute is of one line.");
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                var words = (DxfMText)value.Dxf;
                Change<DxfAttributeReference>(attribute =>
                {
                    GeoPoint3 start = attribute.Position;
                    attribute.MTextAttribute = AttributeDefinition.Laid(words, attribute);
                    attribute.Position = start;
                });
            }
        }

        /// <summary>Writes the MTEXT's words into the attribute's text again.</summary>
        public void UpdateMTextAttribute() =>
            Change<DxfAttributeReference>(attribute => attribute.UpdateMTextAttribute());

        /// <summary>
        /// Takes the look, place and default value of a definition, placed as the block is: what a tool does for each
        /// definition of a block it inserts.
        /// </summary>
        /// <param name="definition">The definition.</param>
        /// <param name="blockTransform">The reference's <see cref="BlockReference.BlockTransform"/>.</param>
        public void SetAttributeFromBlock(AttributeDefinition definition, Matrix3d blockTransform)
        {
            ArgumentNullException.ThrowIfNull(definition);
            var from = (DxfAttributeDefinition)definition.Dxf;
            Change<DxfAttributeReference>(attribute =>
                attribute.SetAttributeFromBlock(from, Wrapping.To(blockTransform))
            );
            _fieldOf = from;

            if (Home != null)
            {
                Home.OnOwner(TakeField);
            }

            KeepsAll();
            (Home ?? definition.Database ?? HostApplicationServices.WorkingDatabase)?.Place(Attribute);
        }

        /// <summary>
        /// Moves the attribute as a block placed by a transformation moves it, its value and size otherwise kept: what AutoCAD
        /// 2021's does. A new attribute, which has no size to move, is left as it is.
        /// </summary>
        /// <param name="blockTransform">The transformation.</param>
        public void SetAttributeFromBlock(Matrix3d blockTransform)
        {
            if (Height > 0.0)
            {
                TransformBy(blockTransform);
            }
            else
            {
                RequireWrite();
            }
        }

        private static DxfAttributeReference Make(Point3d position, string value, string tag, ObjectId style)
        {
            DxfTextStyleTableRecord record = StyleOf(style);
            return Wrapping.Made(() =>
                new DxfAttributeReference(Wrapping.To(position), value ?? string.Empty, tag ?? string.Empty, record)
            );
        }
    }
}
