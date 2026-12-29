using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.GraphicsInterface
{
    // What the shapes drawn next look like. Of a jig and a transient, what was not set is the drawing's current, as for any
    // new entity; of an overrule, it is that of the object overruled.
    internal sealed class ShapeTraits : DrawableTraits
    {
        private short _color = 256;
        private EntityColor _trueColor = EntityColor.FromIndex(256);
        private ObjectId _layer;
        private ObjectId _linetype;
        private double _scale = 1.0;
        private LineWeight _weight = LineWeight.ByLayer;
        private Transparency _transparency;
        private FillType _fill = FillType.FillNever;
        private bool _colored;
        private bool _true;
        private bool _layered;
        private bool _lined;
        private bool _scaled;
        private bool _weighed;
        private bool _seen;

        // The object overruled, whose look is taken where nothing else was set.
        private DxfEntity _from;

        // The overrules after the one asked, for SetAttributes of the base.
        internal OverruleChain Chain { get; set; }

        // Whether anything was set since the object's look was taken.
        internal bool Changed => _colored || _true || _layered || _lined || _scaled || _weighed || _seen;

        // Takes the look of the object to read, with nothing of it set.
        internal void StartFrom(Entity entity)
        {
            SetupForEntity(entity);
            _from = (DxfEntity)entity.Dxf;
            _colored = _true = _layered = _lined = _scaled = _weighed = _seen = false;
        }

        public override short Color
        {
            get => _color;
            set
            {
                _color = value;
                _colored = true;
                _true = false;
            }
        }

        public override EntityColor TrueColor
        {
            get => _trueColor;
            set
            {
                _trueColor = value;
                _true = true;
                _colored = false;
            }
        }

        public override ObjectId Layer
        {
            get => _layer;
            set
            {
                _layer = value;
                _layered = true;
            }
        }

        public override ObjectId LineType
        {
            get => _linetype;
            set
            {
                _linetype = value;
                _lined = true;
            }
        }

        public override double LineTypeScale
        {
            get => _scale;
            set
            {
                _scale = value;
                _scaled = true;
            }
        }

        public override LineWeight LineWeight
        {
            get => _weight;
            set
            {
                _weight = value;
                _weighed = true;
            }
        }

        public override Transparency Transparency
        {
            get => _transparency;
            set
            {
                _transparency = value;
                _seen = true;
            }
        }

        public override FillType FillType
        {
            get => _fill;
            set => _fill = value;
        }

        // Puts the look on an entity: what was set, and, for a shape of an overrule, what is the object's.
        internal void Dress(DxfEntity entity, bool shape)
        {
            if (shape && _from != null)
            {
                entity.Layer = _from.Layer;
                entity.Color = _from.Color;
                entity.Linetype = _from.Linetype;
                entity.LinetypeScale = _from.LinetypeScale;
                entity.LineWeight = _from.LineWeight;
                entity.Transparency = _from.Transparency;
            }

            if (_colored)
            {
                if (_color < 0 || _color > 256)
                {
                    throw new Exception(Runtime.ErrorStatus.InvalidIndex);
                }

                entity.ColorIndex = _color;
            }
            else if (_true)
            {
                entity.Color = Colors.Color.FromEntityColor(_trueColor).ToDxf();
            }

            if (_layered && !_layer.IsNull && _layer.Database.Find(_layer.Number) is DxfLayerTableRecord layer)
            {
                entity.Layer = layer.Name;
            }

            if (_lined && !_linetype.IsNull && _linetype.Database.Find(_linetype.Number) is DxfLinetypeTableRecord line)
            {
                entity.Linetype = line.Name;
            }

            if (_scaled)
            {
                entity.LinetypeScale = _scale;
            }

            if (_weighed)
            {
                entity.LineWeight = (DxfLineWeight)(int)_weight;
            }

            if (_seen)
            {
                entity.Transparency = _transparency.ToDxf();
            }
        }
    }
}
