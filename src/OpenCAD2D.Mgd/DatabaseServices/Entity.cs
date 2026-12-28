using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// An object that is drawn, as AutoCAD's <c>Entity</c>. A new one takes the current layer, colour, linetype and the other
    /// current properties of the drawing it is appended to, but for what was set on it before.
    /// </summary>
    public abstract class Entity : DBObject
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
        }

        private protected Entity(DxfEntity own)
            : base(own) { }

        private protected Entity(Database database, ulong handle)
            : base(database, handle) { }

        private protected Given Set { get; set; }

        private DxfEntity Shape => (DxfEntity)Dxf;

        // A new entity names no layer and linetype until it is given one, and has colour 257, as AutoCAD 2021 reads them.
        private bool Unset(Given what) => Home == null && (Set & what) == 0;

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
            get => Shape.Visible;
            set => Change<DxfEntity>(e => e.Visible = value);
        }

        /// <summary>Gets the id of the block the entity is in, as <see cref="DBObject.OwnerId"/>.</summary>
        public ObjectId BlockId => OwnerId;

        // The current values of a drawing given to a new entity about to be appended to it, what was set kept.
        internal void TakeDefaults(Database drawing)
        {
            var entity = (DxfEntity)Dxf;
            string layer = (Set & Given.Layer) != 0 ? drawing.LayerName(entity.Layer) : null;
            string linetype = (Set & Given.Linetype) != 0 ? drawing.LinetypeName(entity.Linetype) : null;
            int color = entity.ColorIndex;
            double scale = entity.LinetypeScale;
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
                entity.ColorIndex = color;
            }

            if ((Set & Given.LinetypeScale) != 0)
            {
                entity.LinetypeScale = scale;
            }
        }

        private protected virtual void TakeOwnDefaults(DxfDatabase drawing) { }
    }

    /// <summary>An entity of a class that has no wrapper of its own yet: it has what every entity has.</summary>
    internal sealed class OtherEntity : Entity
    {
        internal OtherEntity(Database database, ulong handle)
            : base(database, handle) { }
    }
}
