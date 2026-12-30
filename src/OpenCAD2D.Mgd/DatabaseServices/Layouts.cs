using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Tolerance = OpenCAD2D.Geometry.Tolerance;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A print scale as two lengths, as AutoCAD's <c>CustomScale</c>: 1 and 50 is one unit of paper to 50 of the drawing.</summary>
    public struct CustomScale
    {
        /// <summary>Makes a scale.</summary>
        /// <param name="numerator">The length on paper.</param>
        /// <param name="denominator">The length in the drawing.</param>
        public CustomScale(double numerator, double denominator)
        {
            Numerator = numerator;
            Denominator = denominator;
        }

        /// <summary>Gets the length on paper.</summary>
        public double Numerator { get; }

        /// <summary>Gets the length in the drawing.</summary>
        public double Denominator { get; }

        /// <summary>Whether two scales are of the same two numbers.</summary>
        /// <param name="a">A scale.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they are.</returns>
        public static bool operator ==(CustomScale a, CustomScale b) =>
            a.Numerator.Equals(b.Numerator) && a.Denominator.Equals(b.Denominator);

        /// <summary>Whether two scales differ.</summary>
        /// <param name="a">A scale.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they differ.</returns>
        public static bool operator !=(CustomScale a, CustomScale b) => !(a == b);

        /// <summary>Whether two scales are of nearly the same two numbers.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(CustomScale a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Whether two scales are of the same two numbers within a tolerance.</summary>
        /// <param name="a">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(CustomScale a, Tolerance tolerance) =>
            Math.Abs(Numerator - a.Numerator) <= tolerance.EqualPoint
            && Math.Abs(Denominator - a.Denominator) <= tolerance.EqualPoint;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is CustomScale other && this == other;

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Numerator, Denominator);

        /// <inheritdoc/>
        public override string ToString() => ToString(CultureInfo.CurrentCulture);

        /// <summary>Gets the two numbers in words.</summary>
        /// <param name="provider">How numbers are written.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) =>
            "(" + Numerator.ToString(provider) + "," + Denominator.ToString(provider) + ")";
    }

    /// <summary>
    /// A page setup, as AutoCAD's <c>PlotSettings</c>: a named one of the drawing, one in no drawing to work on, or what a
    /// <see cref="Layout"/> has of its own. It is set through <see cref="PlotSettingsValidator"/>.
    /// </summary>
    public class PlotSettings : DBObject
    {
        /// <summary>Makes a page setup of a sheet in no drawing.</summary>
        /// <param name="modelType">True for model space, false for a layout.</param>
        public PlotSettings(bool modelType)
            : base(Made(modelType)) { }

        private protected PlotSettings(DxfPlotSettings own)
            : base(own) { }

        internal PlotSettings(Database database, ulong handle)
            : base(database, handle) { }

        // The library sets a page setup only where it is in a drawing, so one in no drawing is in a drawing of its own.
        private static DxfPlotSettings Made(bool modelType)
        {
            var own = new DxfDatabase("AC1032");

            if (own.PlotSettingsDictionary == null)
            {
                own.NamedObjectsDictionary.SetAt("ACAD_PLOTSETTINGS", new DxfDBDictionary());
            }

            var settings = new DxfPlotSettings();
            own.PlotSettingsDictionary.SetAt("*Scratch", settings);
            settings.PlotSettingsName = string.Empty;
            settings.ModelType = modelType;

            // As AutoCAD 2021 makes one, whatever the units of the drawing.
            settings.PlotPaperUnits = DxfPlotPaperUnit.Inches;
            settings.PlotType = modelType ? DxfPlotType.Display : DxfPlotType.Layout;
            settings.UseStandardScale = true;
            settings.StdScaleType = modelType ? DxfStdScaleType.ScaleToFit : DxfStdScaleType.StdScale1To1;
            settings.PlotPlotStyles = true;
            settings.PrintLineweights = true;
            return settings;
        }

        internal DxfPlotSettings Settings => (DxfPlotSettings)Dxf;

        internal void Write(Action<DxfPlotSettings> write) => Change(write);

        /// <summary>Gets or sets the name of the page setup.</summary>
        public string PlotSettingsName
        {
            get => Settings.PlotSettingsName ?? string.Empty;
            set => Write(s => s.PlotSettingsName = value ?? throw new Exception(ErrorStatus.InvalidInput));
        }

        /// <summary>Gets the name of the plot device.</summary>
        public string PlotConfigurationName => Settings.PlotConfigurationName ?? string.Empty;

        /// <summary>Gets the name of the sheet.</summary>
        public string CanonicalMediaName => Settings.CanonicalMediaName ?? string.Empty;

        /// <summary>Gets the named view that is plotted.</summary>
        public string PlotViewName => Settings.PlotViewName ?? string.Empty;

        /// <summary>Gets the name of the plot style table.</summary>
        public string CurrentStyleSheet => Settings.CurrentStyleSheet ?? string.Empty;

        /// <summary>Gets what is plotted.</summary>
        public PlotType PlotType => (PlotType)Settings.PlotType;

        /// <summary>Gets how the drawing is turned on the sheet.</summary>
        public PlotRotation PlotRotation => (PlotRotation)Settings.PlotRotation;

        /// <summary>Gets the units of the sheet.</summary>
        public PlotPaperUnit PlotPaperUnits => (PlotPaperUnit)Settings.PlotPaperUnits;

        /// <summary>Gets whether the page setup is one of model space.</summary>
        public bool ModelType => Settings.ModelType;

        /// <summary>Gets the size of the sheet, mm.</summary>
        public Point2d PlotPaperSize => new Point2d(Settings.PlotPaperSize.X, Settings.PlotPaperSize.Y);

        /// <summary>Gets the margins of the sheet, mm: left and bottom, then right and top.</summary>
        public Extents2d PlotPaperMargins => Of(Settings.PlotPaperMargins);

        /// <summary>Gets how far the plot is moved on the sheet, mm.</summary>
        public Point2d PlotOrigin => new Point2d(Settings.PlotOrigin.X, Settings.PlotOrigin.Y);

        /// <summary>Gets the window plotted, for <see cref="PlotType.Window"/>.</summary>
        public Extents2d PlotWindowArea => Of(Settings.PlotWindowArea);

        private static Extents2d Of(DxfExtents2d box) =>
            new Extents2d(box.MinPoint.X, box.MinPoint.Y, box.MaxPoint.X, box.MaxPoint.Y);

        /// <summary>Gets whether a standard scale is used.</summary>
        public bool UseStandardScale => Settings.UseStandardScale;

        /// <summary>Gets the standard scale.</summary>
        public StdScaleType StdScaleType => (StdScaleType)Settings.StdScaleType;

        /// <summary>Gets the standard scale as a number: paper over drawing.</summary>
        public double StdScale => Settings.StdScale;

        /// <summary>Gets the scale of its own.</summary>
        public CustomScale CustomPrintScale =>
            new CustomScale(Settings.CustomPrintScale.Numerator, Settings.CustomPrintScale.Denominator);

        /// <summary>Gets whether the plot is centred on the sheet.</summary>
        public bool PlotCentered => Settings.PlotCentered;

        // A setting the library only reads is written as its group.
        private void Group(int code, int value) =>
            Write(s =>
                CadViewRecordGroups.Set(
                    s,
                    new[] { new KeyValuePair<int, string>(code, value.ToString(CultureInfo.InvariantCulture)) }
                )
            );

        // A bit of group 70, the plot flags.
        private void Bit(int bit, bool value)
        {
            RequireWrite();
            int flags = int.Parse(CadViewRecordGroups.Get(Settings, 70) ?? "0", CultureInfo.InvariantCulture);
            Group(70, value ? flags | bit : flags & ~bit);
        }

        /// <summary>Gets or sets whether hidden lines are removed.</summary>
        public bool PlotHidden
        {
            get => Settings.PlotHidden;
            set => Bit(8, value);
        }

        /// <summary>Gets or sets whether the borders of viewports are plotted.</summary>
        public bool PlotViewportBorders
        {
            get => Settings.PlotViewportBorders;
            set => Bit(1, value);
        }

        /// <summary>Gets or sets whether the plot styles are shown on the layout.</summary>
        public bool ShowPlotStyles
        {
            get => Settings.ShowPlotStyles;
            set => Bit(2, value);
        }

        /// <summary>Gets or sets whether viewports are drawn before paper space.</summary>
        public bool DrawViewportsFirst
        {
            get => Settings.DrawViewportsFirst;
            set => Bit(512, value);
        }

        /// <summary>Gets or sets whether the plot styles are plotted.</summary>
        public bool PlotPlotStyles
        {
            get => Settings.PlotPlotStyles;
            set => Write(s => s.PlotPlotStyles = value);
        }

        /// <summary>Gets or sets whether lineweights follow the plot scale.</summary>
        public bool ScaleLineweights
        {
            get => Settings.ScaleLineweights;
            set => Write(s => s.ScaleLineweights = value);
        }

        /// <summary>Gets or sets whether lineweights are plotted.</summary>
        public bool PrintLineweights
        {
            get => Settings.PrintLineweights;
            set => Write(s => s.PrintLineweights = value);
        }

        /// <summary>
        /// Gets or sets how viewports are shaded: hidden turns <see cref="PlotHidden"/> on, the others off. A visual style
        /// or a render preset is eInvalidInput, as it needs the object it shades by (<see cref="SetShadePlot"/>).
        /// </summary>
        public PlotSettingsShadePlotType ShadePlot
        {
            get => (PlotSettingsShadePlotType)Settings.ShadePlot;
            set => SetShadePlot(value, ObjectId.Null);
        }

        /// <summary>
        /// Sets how viewports are shaded and by what: a visual style of the drawing for VisualStyle, an object of it for
        /// RenderPreset. The other ways take no object, and one given is dropped, as AutoCAD 2021 drops it.
        /// </summary>
        /// <param name="type">How they are shaded.</param>
        /// <param name="shadePlotId">The visual style or render preset.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for a visual style or render preset with no object of the drawing, a visual style that is none, or
        /// settings in no drawing.
        /// </exception>
        public void SetShadePlot(PlotSettingsShadePlotType type, ObjectId shadePlotId)
        {
            if (type < PlotSettingsShadePlotType.AsDisplayed || type > PlotSettingsShadePlotType.RenderPreset)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            DxfDBObject by = null;

            if (type is PlotSettingsShadePlotType.VisualStyle or PlotSettingsShadePlotType.RenderPreset)
            {
                by = (
                    Home != null && ReferenceEquals(shadePlotId.Database, Home) ? Home.Find(shadePlotId.Number) : null
                ) ?? throw new Exception(ErrorStatus.InvalidInput);
            }

            Write(s => s.SetShadePlot((DxfPlotSettingsShadePlotType)type, by));
        }

        /// <summary>Gets the visual style or render preset shaded by; null for none.</summary>
        public ObjectId ShadePlotId =>
            Home != null && Settings.ShadePlotId is DxfDBObject by ? Home.IdOf(by) : ObjectId.Null;

        /// <summary>Gets or sets whether objects are plotted with their transparency.</summary>
        public bool PlotTransparency
        {
            get => Settings.PlotTransparency;
            set => Write(s => s.PlotTransparency = value);
        }

        /// <summary>Gets whether viewports are plotted as a picture: rendered ones are.</summary>
        public bool PlotAsRaster =>
            Settings.ShadePlot is DxfPlotSettingsShadePlotType.Rendered or DxfPlotSettingsShadePlotType.RenderPreset;

        /// <summary>Gets whether viewports are plotted as wires: as displayed, or wireframe, with no hidden lines removed.</summary>
        public bool PlotWireframe =>
            Settings.ShadePlot == DxfPlotSettingsShadePlotType.Wireframe
            || (Settings.ShadePlot == DxfPlotSettingsShadePlotType.AsDisplayed && !Settings.PlotHidden);

        /// <summary>Gets or sets the quality of a shaded plot.</summary>
        public ShadePlotResLevel ShadePlotResLevel
        {
            get => (ShadePlotResLevel)Settings.ShadePlotResLevel;
            set => Group(77, (int)value);
        }

        /// <summary>Gets or sets the dots per inch of a shaded plot of the custom quality, 100 or more.</summary>
        public short ShadePlotCustomDpi
        {
            get => Settings.ShadePlotCustomDpi;
            set => Group(78, value >= 100 ? value : throw new Exception(ErrorStatus.InvalidInput));
        }

        /// <summary>Takes every setting of another page setup; a layout keeps its own name and block.</summary>
        /// <param name="source">The page setup.</param>
        public override void CopyFrom(RXObject source)
        {
            if (source is not PlotSettings other)
            {
                throw new Exception(ErrorStatus.NotThatKindOfClass);
            }

            Write(s => s.CopyFrom(other.Settings));
        }

        /// <summary>
        /// Puts the page setup into the drawing's page setups under its name; eDuplicateKey where one has it, and
        /// eInvalidInput for none.
        /// </summary>
        /// <param name="toWhichDatabase">The drawing.</param>
        public void AddToPlotSettingsDictionary(Database toWhichDatabase)
        {
            ArgumentNullException.ThrowIfNull(toWhichDatabase);

            if (Home != null)
            {
                throw new Exception(ErrorStatus.AlreadyInDB);
            }

            string name = PlotSettingsName;

            if (!SymbolUtilityServices.IsName(name, false))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            toWhichDatabase.AddPlotSettings(this, name);
        }
    }

    /// <summary>A layout: the sheet of a paper space, or model space's, as AutoCAD's <c>Layout</c>.</summary>
    public class Layout : PlotSettings
    {
        internal Layout(Database database, ulong handle)
            : base(database, handle) { }

        private DxfLayout Own => (DxfLayout)Dxf;

        /// <summary>Gets or sets the name, that of the tab; as <see cref="LayoutManager.RenameLayout"/>.</summary>
        public string LayoutName
        {
            get => Own.LayoutName;
            set
            {
                RequireWrite();
                new LayoutManager(Home).RenameLayout(Own.LayoutName, value);
            }
        }

        /// <summary>Gets or sets the place of the tab: model space's is 0.</summary>
        public int TabOrder
        {
            get => Own.TabOrder;
            set => Change<DxfLayout>(layout => CadLayouts.SetTabOrder(layout, value));
        }

        /// <summary>Gets whether the tab is selected.</summary>
        public bool TabSelected => Own.TabSelected;

        /// <summary>Gets the block of the layout's space.</summary>
        public ObjectId BlockTableRecordId =>
            Own.BlockTableRecord is DxfBlockTableRecord block ? Home.IdOf(block) : ObjectId.Null;

        /// <summary>Gets the limits of the sheet.</summary>
        public Extents2d Limits =>
            new Extents2d(Own.Limits.MinPoint.X, Own.Limits.MinPoint.Y, Own.Limits.MaxPoint.X, Own.Limits.MaxPoint.Y);

        /// <summary>Gets the box of what is in the space; eInvalidInput where it has none.</summary>
        public Extents3d Extents
        {
            get
            {
                GeoAabb3 box = Own.Extents;

                return !box.IsEmpty
                    ? new Extents3d(
                        new Point3d(box.Min.X, box.Min.Y, box.Min.Z),
                        new Point3d(box.Max.X, box.Max.Y, box.Max.Z)
                    )
                    : throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        /// <summary>Gets or sets whether annotative objects of every scale are shown.</summary>
        public bool AnnoAllVisible
        {
            get => CadLayouts.AnnoAllVisibleOf(Home.Drawing, Own);
            set => Change<DxfLayout>(layout => CadLayouts.SetAnnoAllVisible(Home.Drawing, layout, value));
        }

        /// <summary>Gets the viewports of the sheet, the sheet's own first; none where the layout was never shown.</summary>
        /// <returns>Their ids.</returns>
        public ObjectIdCollection GetViewports()
        {
            var ids = new ObjectIdCollection();

            foreach (DxfViewport viewport in Own.GetViewports())
            {
                ids.Add(Home.IdOf(viewport));
            }

            return ids;
        }

        /// <summary>Gives the sheet the viewport it is shown through, where it has none.</summary>
        /// <returns>The viewport.</returns>
        public ObjectId Initialize()
        {
            DxfViewport made = null;
            Change<DxfLayout>(layout => made = layout.Initialize());
            return made == null ? ObjectId.Null : Home.IdOf(made);
        }
    }
}
