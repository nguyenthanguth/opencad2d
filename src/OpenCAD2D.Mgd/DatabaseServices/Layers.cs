using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// The table of layers. A hidden layer, one whose name begins with <c>*</c>, is walked only by
    /// <see cref="IncludingHidden"/>.
    /// </summary>
    [System.Reflection.DefaultMember("Item")]
    public sealed class LayerTable : SymbolTable
    {
        private bool _withHidden;

        internal LayerTable(Database database, ulong handle)
            : base(database, handle) { }

        /// <summary>Gets the table as one whose walk takes in the hidden layers.</summary>
        public LayerTable IncludingHidden =>
            new LayerTable(Home, Number)
            {
                _withHidden = true,
                IsReadEnabled = IsReadEnabled,
                IsWriteEnabled = IsWriteEnabled,
            };

        private protected override bool Walks(DxfSymbolTableRecord record) =>
            _withHidden || !record.Name.StartsWith('*');

        /// <summary>Walks the ids of the layers.</summary>
        /// <returns>The walker.</returns>
        public new SymbolTableEnumerator GetEnumerator() => base.GetEnumerator();

        /// <summary>
        /// Finds which layers something is drawn on, for <see cref="LayerTableRecord.IsUsed"/>. Here that property always
        /// says what is so now, so this only reads the drawing through.
        /// </summary>
        public void GenerateUsageData() => ((DxfLayerTable)Dxf).GenerateUsageData();
    }

    /// <summary>A layer.</summary>
    public class LayerTableRecord : SymbolTableRecord
    {
        // The application whose data keeps a layer's transparency.
        private const string Clear = "AcCmTransparency";

        // The linetype a layer in no drawing was given.
        private ObjectId _linetype;

        /// <summary>Makes a layer, in no drawing: <see cref="SymbolTable.Add"/> puts it in one.</summary>
        public LayerTableRecord()
            : base(new DxfLayerTableRecord()) { }

        internal LayerTableRecord(Database database, ulong handle)
            : base(database, handle) { }

        internal DxfLayerTableRecord Record => (DxfLayerTableRecord)Dxf;

        /// <summary>
        /// Gets or sets the colour of the layer, of an index or red, green and blue of its own; 7 as it is made. By layer and
        /// by block are taken and change nothing, as in AutoCAD 2021.
        /// </summary>
        public Color Color
        {
            get => Color.Of(Record.Color);
            set
            {
                EntityColor given = (value ?? throw new NullReferenceException()).EntityColor;

                if (given.IsByLayer || given.IsByBlock)
                {
                    return;
                }

                // A layer takes a colour of the index or a true colour in a drawing.
                DxfColor color =
                    given.IsByColor || (given.IsByAci && given.ColorIndex > 0)
                        ? value.ToDxf()
                        : throw new Exception(ErrorStatus.InvalidInput, "A layer of OpenCAD2D holds no such colour.");
                Write(layer => layer.Color = color);
            }
        }

        /// <summary>Gets <see cref="Color"/> as one number.</summary>
        public EntityColor EntityColor => Color.EntityColor;

        /// <summary>
        /// Gets or sets how much the layer's entities by layer let show through them: by layer where the layer says nothing,
        /// by block or an alpha from 0, clear, to 255, solid.
        /// </summary>
        public Transparency Transparency
        {
            get
            {
                foreach (DxfTypedValue data in Record.GetXDataForApplication(Clear) ?? Array.Empty<DxfTypedValue>())
                {
                    if (
                        data.TypeCode == 1071
                        && int.TryParse(data.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
                    )
                    {
                        return Transparency.OfNumber(number);
                    }
                }

                return new Transparency(TransparencyMethod.ByLayer);
            }
            set
            {
                // Refused before anything is written.
                value.ToDxf();
                var data = new List<DxfTypedValue> { new DxfTypedValue(1001, Clear) };

                if (!value.IsByLayer)
                {
                    data.Add(new DxfTypedValue(1071, value.Number.ToString(CultureInfo.InvariantCulture)));
                }

                Write(layer => layer.XData = data);
            }
        }

        /// <summary>Gets or sets whether the layer is switched off.</summary>
        public bool IsOff
        {
            get => Record.IsOff;
            set => Write(layer => layer.IsOff = value);
        }

        /// <summary>Gets or sets whether the layer is frozen; the current layer is set neither way (eInvalidLayer).</summary>
        public bool IsFrozen
        {
            get => Record.IsFrozen;
            set
            {
                if (Home != null && ObjectId == Home.Clayer)
                {
                    throw new Exception(ErrorStatus.InvalidLayer);
                }

                Write(layer => layer.IsFrozen = value);
            }
        }

        /// <summary>Gets or sets whether the layer is locked.</summary>
        public bool IsLocked
        {
            get => Record.IsLocked;
            set => Write(layer => layer.IsLocked = value);
        }

        /// <summary>Gets or sets whether the layer is plotted; the layer Defpoints never is (eInvalidInput).</summary>
        public bool IsPlottable
        {
            get => !IsDefpoints && Record.IsPlottable;
            set
            {
                if (value && IsDefpoints)
                {
                    throw new Exception(ErrorStatus.InvalidInput, "Defpoints is not plotted.");
                }

                Write(layer => layer.IsPlottable = value);
            }
        }

        private bool IsDefpoints => SymbolUtilityServices.IsLayerDefpointsName(Record.Name);

        /// <summary>Gets whether the layer is hidden, one whose name begins with <c>*</c>.</summary>
        public bool IsHidden => Record.Name?.StartsWith('*') == true;

        /// <summary>
        /// Gets or sets whether the layer is marked as reconciled. The mark is not saved with the drawing. A layer in no
        /// drawing is eNotInDatabase.
        /// </summary>
        public bool IsReconciled
        {
            get => Home != null && Home.Reconciled.Contains(Number);
            set
            {
                RequireWrite();

                if (Home == null)
                {
                    throw new Exception(ErrorStatus.NotInDatabase);
                }

                _ = value ? Home.Reconciled.Add(Number) : Home.Reconciled.Remove(Number);
            }
        }

        /// <summary>Gets or sets the lineweight; ByDIPs and a number that is no lineweight are eInvalidInput.</summary>
        public LineWeight LineWeight
        {
            get => (LineWeight)Record.LineWeight;
            set
            {
                if (value == LineWeight.ByDIPs || !Enum.IsDefined(value))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Write(layer => layer.LineWeight = (DxfLineWeight)value);
            }
        }

        /// <summary>
        /// Gets or sets the linetype. Null, ByLayer, ByBlock and what is no linetype of the drawing change nothing, as in
        /// AutoCAD 2021.
        /// </summary>
        public ObjectId LinetypeObjectId
        {
            get => Home == null ? _linetype : Home.LinetypeId(Record.LinetypeName);
            set
            {
                RequireWrite();

                if (
                    value.Database?.Find(value.Number) is not DxfLinetypeTableRecord linetype
                    || (Home != null && !ReferenceEquals(value.Database, Home))
                    || SymbolUtilityServices.IsLinetypeByLayerName(linetype.Name)
                    || SymbolUtilityServices.IsLinetypeByBlockName(linetype.Name)
                )
                {
                    return;
                }

                string name = linetype.Name;
                Write(layer => layer.LinetypeName = name);
                _linetype = value;
            }
        }

        /// <summary>
        /// Gets or sets the plot style's name. In a drawing of colour-dependent plot styles it is that of the colour, as
        /// <c>Color_7</c>, and is not set (ePlotStyleInColorDependentMode).
        /// </summary>
        public string PlotStyleName
        {
            get
            {
                Database database = Home ?? throw new Exception(ErrorStatus.NoDatabase);
                return database.PlotStyleMode
                    ? "Color_" + Color.ColorIndex.ToString(CultureInfo.InvariantCulture)
                    : Record.PlotStyleName ?? string.Empty;
            }
            set
            {
                Database database = Home ?? throw new Exception(ErrorStatus.NoDatabase);

                if (database.PlotStyleMode)
                {
                    throw new Exception(ErrorStatus.PlotStyleInColorDependentMode);
                }

                Write(layer => layer.PlotStyleName = value);
            }
        }

        /// <summary>
        /// Gets or sets the plot style by the id of its name in the drawing's plot style names; null where the drawing keeps
        /// none. A null id changes nothing, as in AutoCAD 2021.
        /// </summary>
        /// <exception cref="Runtime.Exception">
        /// eWrongObjectType for an id of no plot style name, ePlotStyleInColorDependentMode in a drawing whose plot styles go
        /// by colour.
        /// </exception>
        public ObjectId PlotStyleNameId
        {
            get
            {
                Database database = Home ?? throw new Exception(ErrorStatus.NoDatabase);
                return database.PlotStyleId(Record.PlotStyleName);
            }
            set
            {
                Database database = Home ?? throw new Exception(ErrorStatus.NoDatabase);

                if (database.PlotStyleMode)
                {
                    throw new Exception(ErrorStatus.PlotStyleInColorDependentMode);
                }

                if (value.IsNull)
                {
                    RequireWrite();
                    return;
                }

                string name = database.PlotStyleEntry(value, ErrorStatus.WrongObjectType).Name;
                Write(layer => layer.PlotStyleName = name);
            }
        }

        /// <summary>Gets or sets the words that describe the layer.</summary>
        public string Description
        {
            get => Record.Description ?? string.Empty;
            set => Write(layer => layer.Description = value ?? string.Empty);
        }

        /// <summary>Gets or sets whether the layer is frozen in the viewports made from now on.</summary>
        public bool ViewportVisibilityDefault
        {
            get => Record.ViewportVisibilityDefault;
            set => Write(layer => layer.ViewportVisibilityDefault = value);
        }

        /// <summary>Gets whether something of the drawing is on the layer, or it is one the drawing always keeps.</summary>
        public bool IsUsed => Home == null || Record.IsUsed;

        /// <summary>Gets whether any viewport draws the layer in a way of its own.</summary>
        public bool HasOverrides => Record.HasOverrides;

        /// <summary>Gets whether a viewport draws the layer in a way of its own.</summary>
        /// <param name="viewportId">The viewport.</param>
        /// <returns>True where it does.</returns>
        public bool HasViewportOverrides(ObjectId viewportId) =>
            viewportId.Database?.Find(viewportId.Number) is DxfViewport viewport
            && Record.HasViewportOverrides(viewport);

        /// <summary>Gets how a viewport draws the layer, to read and to set.</summary>
        /// <param name="viewportId">The viewport; an id of no viewport is eNotThatKindOfClass.</param>
        /// <returns>The overrides.</returns>
        public LayerViewportProperties GetViewportOverrides(ObjectId viewportId)
        {
            if (Home == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (viewportId.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            return viewportId.Database.Find(viewportId.Number) is DxfViewport
                ? new LayerViewportProperties(this, viewportId)
                : throw new Exception(ErrorStatus.NotThatKindOfClass);
        }

        /// <summary>Takes away what every viewport does its own way with the layer.</summary>
        public void RemoveAllOverrides() => Write(layer => layer.RemoveAllOverrides());

        internal void Write(Action<DxfLayerTableRecord> write) => Change(write);
    }

    /// <summary>
    /// How one viewport draws one layer, as AutoCAD's <c>LayerViewportProperties</c>: each property is the layer's own until
    /// it is set here. The layer is open for write to set any.
    /// </summary>
    public sealed class LayerViewportProperties
    {
        private readonly LayerTableRecord _layer;
        private readonly ObjectId _viewport;

        internal LayerViewportProperties(LayerTableRecord layer, ObjectId viewport)
        {
            _layer = layer;
            _viewport = viewport;
        }

        private DxfLayerViewportProperties Own =>
            _layer.Record.GetViewportOverrides((DxfViewport)_viewport.Database.Find(_viewport.Number));

        private void Write(Action<DxfLayerViewportProperties> write) => _layer.Write(_ => write(Own));

        /// <summary>Gets or sets the colour in the viewport.</summary>
        public Color Color
        {
            get => Color.Of(Own.Color);
            set
            {
                DxfColor color = (value ?? throw new NullReferenceException()).ToDxf();
                Write(own => own.Color = color);
            }
        }

        /// <summary>Gets or sets the linetype in the viewport.</summary>
        public ObjectId LinetypeObjectId
        {
            get => _viewport.Database.LinetypeId(Own.Linetype);
            set
            {
                if (value.Database?.Find(value.Number) is DxfLinetypeTableRecord linetype)
                {
                    string name = linetype.Name;
                    Write(own => own.Linetype = name);
                }
            }
        }

        /// <summary>Gets or sets the lineweight in the viewport.</summary>
        public LineWeight LineWeight
        {
            get => (LineWeight)Own.LineWeight;
            set => Write(own => own.LineWeight = (DxfLineWeight)value);
        }

        /// <summary>Gets or sets the transparency in the viewport.</summary>
        public Transparency Transparency
        {
            // As AutoCAD 2021: the layer's own, by layer where it says nothing, until the viewport has one.
            get => Own.IsTransparencyOverridden ? Transparency.Of(Own.Transparency) : _layer.Transparency;
            set
            {
                DxfTransparency transparency = value.ToDxf();
                Write(own => own.Transparency = transparency);
            }
        }

        /// <summary>Gets or sets the plot style's name in the viewport; set in a drawing of named plot styles only.</summary>
        public string PlotStyleName
        {
            get =>
                _viewport.Database.PlotStyleMode
                    ? "Color_" + Color.ColorIndex.ToString(CultureInfo.InvariantCulture)
                    : Own.PlotStyleName;
            set
            {
                if (_viewport.Database.PlotStyleMode)
                {
                    throw new Exception(ErrorStatus.PlotStyleInColorDependentMode);
                }

                Write(own => own.PlotStyleName = value);
            }
        }

        /// <summary>Gets or sets the plot style in the viewport by the id of its name; null where the drawing keeps none.</summary>
        /// <exception cref="Runtime.Exception">As for <see cref="LayerTableRecord.PlotStyleNameId"/>.</exception>
        public ObjectId PlotStyleNameId
        {
            get => _viewport.Database.PlotStyleId(Own.PlotStyleName);
            set
            {
                if (_viewport.Database.PlotStyleMode)
                {
                    throw new Exception(ErrorStatus.PlotStyleInColorDependentMode);
                }

                if (value.IsNull)
                {
                    return;
                }

                string name = _viewport.Database.PlotStyleEntry(value, ErrorStatus.WrongObjectType).Name;
                Write(own => own.PlotStyleName = name);
            }
        }

        /// <summary>Gets or sets whether the viewport has a colour of its own; set true, it takes the layer's.</summary>
        public bool IsColorOverridden
        {
            get => Own.IsColorOverridden;
            set => Write(value ? own => own.Color = own.Color : own => own.RemoveColorOverride());
        }

        /// <summary>Gets or sets whether the viewport has a linetype of its own.</summary>
        public bool IsLinetypeOverridden
        {
            get => Own.IsLinetypeOverridden;
            set => Write(value ? own => own.Linetype = own.Linetype : own => own.RemoveLinetypeOverride());
        }

        /// <summary>Gets or sets whether the viewport has a lineweight of its own.</summary>
        public bool IsLineWeightOverridden
        {
            get => Own.IsLineWeightOverridden;
            set => Write(value ? own => own.LineWeight = own.LineWeight : own => own.RemoveLineWeightOverride());
        }

        /// <summary>Gets or sets whether the viewport has a transparency of its own.</summary>
        public bool IsTransparencyOverridden
        {
            get => Own.IsTransparencyOverridden;
            set => Write(value ? own => own.Transparency = own.Transparency : own => own.RemoveTransparencyOverride());
        }

        /// <summary>Gets or sets whether the viewport has a plot style of its own.</summary>
        public bool IsPlotStyleOverridden
        {
            get => Own.IsPlotStyleOverridden;
            set => Write(value ? own => own.PlotStyleName = own.PlotStyleName : own => own.RemovePlotStyleOverride());
        }

        /// <summary>Takes away what the viewport does its own way with the layer.</summary>
        public void RemoveOverrides() =>
            Write(own =>
            {
                own.RemoveColorOverride();
                own.RemoveLinetypeOverride();
                own.RemoveLineWeightOverride();
                own.RemoveTransparencyOverride();
                own.RemovePlotStyleOverride();
            });
    }
}
