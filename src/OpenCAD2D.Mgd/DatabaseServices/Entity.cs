using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// An object that is drawn, as AutoCAD's <c>Entity</c>. A new one takes the current layer, colour, linetype and the other
    /// current properties of the drawing it is appended to, but for what was set on it before.
    /// </summary>
    public abstract partial class Entity : DBObject
    {
        // What was set while the entity was in no drawing, which the drawing's current values do not take the place of.
        [Flags]
        private protected enum Given
        {
            None = 0,
            Layer = 1,
            Color = 2,
            Linetype = 4,
            LinetypeScale = 8,
            Height = 16,

            // A copy of another entity: everything it has is given.
            All = 32,
            LineWeight = 64,
        }

        private protected Entity(DxfEntity own)
            : base(own) { }

        private protected Entity(Database database, ulong handle)
            : base(database, handle) { }

        private protected Given Set { get; set; }

        private DxfEntity Shape => (DxfEntity)Dxf;

        // A new entity names no layer and linetype until it is given one, and has colour 257, as AutoCAD 2021 reads them.
        private bool Unset(Given what) => Home == null && (Set & (what | Given.All)) == 0;

        internal void KeepsAll() => Set = Given.All;

        /// <summary>Gets or sets the name of the layer; one the drawing has, else eKeyNotFound.</summary>
        public string Layer
        {
            get => Unset(Given.Layer) ? string.Empty : Shape.Layer;
            set
            {
                Database drawing = Home ?? HostApplicationServices.WorkingDatabase;
                string name = drawing == null ? value : drawing.LayerName(value);
                Change<DxfEntity>(e => e.Layer = name);
                Set |= Given.Layer;
            }
        }

        /// <summary>Gets or sets the layer by its record's id.</summary>
        public ObjectId LayerId
        {
            get => Unset(Given.Layer) ? ObjectId.Null : Home?.LayerId(Shape.Layer) ?? ObjectId.Null;
            set
            {
                if (value.IsNull)
                {
                    throw new Exception(ErrorStatus.NullObjectId);
                }

                Database drawing = Home ?? HostApplicationServices.WorkingDatabase;

                if (drawing != null && !ReferenceEquals(value.Database, drawing))
                {
                    throw new Exception(ErrorStatus.WrongDatabase);
                }

                if (!(value.Database.Find(value.Number) is DxfLayerTableRecord record))
                {
                    throw new Exception(ErrorStatus.NotThatKindOfClass);
                }

                if (value.IsErased)
                {
                    throw new Exception(ErrorStatus.WasErased);
                }

                Change<DxfEntity>(e => e.Layer = record.Name);
                Set |= Given.Layer;
            }
        }

        /// <summary>Gets or sets the colour's number: 0 ByBlock, 1 to 255, 256 ByLayer.</summary>
        public int ColorIndex
        {
            get => Unset(Given.Color) ? 257 : Shape.ColorIndex;
            set
            {
                if (value < 0 || value > 256)
                {
                    throw new Exception(ErrorStatus.InvalidIndex);
                }

                Change<DxfEntity>(e => e.ColorIndex = value);
                Set |= Given.Color;
            }
        }

        /// <summary>
        /// Gets or sets the colour: of an index, red, green and blue of its own, by layer or by block. A new entity in no
        /// drawing has none (index 257) until it is given one, and then takes the drawing's <c>Cecolor</c>.
        /// </summary>
        public Color Color
        {
            get =>
                Unset(Given.Color) ? Color.FromEntityColor(new EntityColor(ColorMethod.None)) : Color.Of(Shape.Color);
            set
            {
                DxfColor color = (value ?? throw new NullReferenceException()).ToDxf();
                Change<DxfEntity>(e => Paint(e, color));
                Set |= Given.Color;
            }
        }

        /// <summary>Gets <see cref="Color"/> as one number.</summary>
        public EntityColor EntityColor => Color.EntityColor;

        /// <summary>
        /// Gets or sets how much lets show through the entity: by layer as it is made, by block, or an alpha from 0, clear,
        /// to 255, solid. A new entity by layer takes the drawing's <c>Cetransparency</c> where it is appended, as in AutoCAD.
        /// </summary>
        public Transparency Transparency
        {
            get => Transparency.Of(Shape.Transparency);
            set
            {
                DxfTransparency transparency = value.ToDxf();
                Change<DxfEntity>(e => e.Transparency = transparency);
            }
        }

        /// <summary>Gets or sets the linetype's name; one the drawing has, else eKeyNotFound.</summary>
        public string Linetype
        {
            get => Unset(Given.Linetype) ? string.Empty : Shape.Linetype;
            set
            {
                Database drawing = Home ?? HostApplicationServices.WorkingDatabase;
                string name = drawing == null ? value : drawing.LinetypeName(value);
                Change<DxfEntity>(e => e.Linetype = name);
                Set |= Given.Linetype;
            }
        }

        /// <summary>Gets or sets the scale of the linetype, 1 as it is made.</summary>
        public double LinetypeScale
        {
            get => Shape.LinetypeScale;
            set
            {
                if (value < 0.0)
                {
                    throw new Exception(ErrorStatus.NegativeValueNotAllowed);
                }

                Change<DxfEntity>(e => e.LinetypeScale = value);
                Set |= Given.LinetypeScale;
            }
        }

        /// <summary>Gets or sets whether the entity is shown.</summary>
        public bool Visible
        {
            get =>
                Overruled.First<VisibilityOverrule>(this) is { } first
                    ? first.Visibility(this) == Visibility.Visible
                    : VisibleOwn;
            set
            {
                if (Overruled.First<VisibilityOverrule>(this) is { } first)
                {
                    RequireWrite();
                    first.SetVisibility(this, value ? Visibility.Visible : Visibility.Invisible, true);
                    return;
                }

                VisibleOwn = value;
            }
        }

        internal bool VisibleOwn
        {
            get => Shape.Visible;
            set => Change<DxfEntity>(e => e.Visible = value);
        }

        /// <summary>Gets whether the entities inside a block reference are snapped to, as an <see cref="OsnapOverrule"/> says.</summary>
        /// <returns>True where no overrule says otherwise.</returns>
        public bool IsContentSnappable() => Overruled.First<OsnapOverrule>(this)?.IsContentSnappable(this) ?? true;

        /// <summary>Gets whether a drag of the entity moves a copy of it, as a <see cref="TransformOverrule"/> says.</summary>
        public virtual bool CloneMeForDragging =>
            Overruled.First<TransformOverrule>(this)?.CloneMeForDragging(this) ?? true;

        /// <summary>Gets the id of the block the entity is in, as <see cref="DBObject.OwnerId"/>.</summary>
        public ObjectId BlockId =>
            // An attribute's owner is its block reference; its block is the one the reference stands in.
            Home != null
            && Dxf is DxfAttributeReference { Owner: DxfBlockReference reference }
                ? Home.IdOf(reference.Owner as DxfDBObject)
                : OwnerId;

        // What a jig shows of the entity: one of a drawing as it is, a new one with the drawing's current values it would
        // take once appended, put on it until what was added to <paramref name="undo"/> runs. Not on a copy: that of an
        // insert in no drawing has lost its block.
        internal virtual IEnumerable<DxfEntity> Shown(DxfDatabase drawing, List<Action> undo)
        {
            var own = (DxfEntity)Dxf;

            if (Home == null && Set != Given.All)
            {
                string layer = own.Layer;
                DxfColor color = own.Color;
                string linetype = own.Linetype;
                double scale = own.LinetypeScale;
                DxfLineWeight weight = own.LineWeight;
                Action look = CadPropertyEditor.KeepLookGroups(own);
                undo.Add(() =>
                {
                    own.Layer = layer;
                    look();
                });
                CadCommands.CurrentIn(drawing, own);
                own.Layer = (Set & Given.Layer) != 0 ? layer : own.Layer;
                own.Color = (Set & Given.Color) != 0 ? color : own.Color;
                own.Linetype = (Set & Given.Linetype) != 0 ? linetype : own.Linetype;
                own.LinetypeScale = (Set & Given.LinetypeScale) != 0 ? scale : own.LinetypeScale;
                own.LineWeight = (Set & Given.LineWeight) != 0 ? weight : own.LineWeight;
            }

            return new[] { own };
        }

        // The current values of a drawing given to a new entity about to be appended to it, what was set kept.
        internal void TakeDefaults(Database drawing)
        {
            if (Set == Given.All)
            {
                return;
            }

            var entity = (DxfEntity)Dxf;
            string layer = (Set & Given.Layer) != 0 ? drawing.LayerName(entity.Layer) : null;
            string linetype = (Set & Given.Linetype) != 0 ? drawing.LinetypeName(entity.Linetype) : null;
            DxfColor color = entity.Color;
            DxfTransparency transparency = entity.Transparency;
            double scale = entity.LinetypeScale;
            DxfLineWeight weight = entity.LineWeight;
            CadCommands.CurrentIn(drawing.Drawing, entity);
            TakeOwnDefaults(drawing.Drawing);

            if (layer != null)
            {
                entity.Layer = layer;
            }

            if (linetype != null)
            {
                entity.Linetype = linetype;
            }

            if ((Set & Given.Color) != 0)
            {
                Paint(entity, color);
            }
            else
            {
                // The name of a current colour of a book goes with its true colour.
                CadBookColors.Name(entity, drawing.Drawing.CurrentColor.ColorName);
            }

            if (!transparency.IsByLayer)
            {
                entity.Transparency = transparency;
            }

            // AutoCAD 2021 gives an entity appended by code no CELTSCALE: it keeps the scale it was made with.
            entity.LinetypeScale = scale;

            if ((Set & Given.LineWeight) != 0)
            {
                entity.LineWeight = weight;
            }
        }

        private static void Paint(DxfEntity entity, DxfColor color)
        {
            entity.Color = color;
            CadBookColors.Name(entity, color.ColorName);
        }

        private protected virtual void TakeOwnDefaults(DxfDatabase drawing) { }

        // What SetDatabaseDefaults gives beyond what every entity has: a text's style and height.
        private protected virtual void TakeCurrentWords(DxfDatabase drawing) { }

        // Called before the entity is appended to a block of a drawing, for what it needs there first.
        internal virtual void Appending(Database drawing) { }
    }

    /// <summary>An entity of a class that has no wrapper of its own yet: it has what every entity has.</summary>
    internal sealed class OtherEntity : Entity
    {
        internal OtherEntity(Database database, ulong handle)
            : base(database, handle) { }
    }
}
