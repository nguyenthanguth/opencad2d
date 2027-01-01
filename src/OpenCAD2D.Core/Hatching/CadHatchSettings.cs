using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What a hatch is filled with, as the Hatch Type box of AutoCAD's Hatch Creation tab offers it.</summary>
    public enum CadHatchType
    {
        /// <summary>A pattern of a pattern file, as ANSI31.</summary>
        Pattern,

        /// <summary>Lines of one angle and spacing made by the user, crossed where double (_USER).</summary>
        UserDefined,

        /// <summary>A solid fill (SOLID).</summary>
        Solid,

        /// <summary>A gradient of two colours.</summary>
        Gradient,
    }

    /// <summary>Where a hatch's pattern is laid from, as AutoCAD's HPORIGINMODE holds it.</summary>
    public enum CadHatchOriginMode
    {
        /// <summary>The origin given (<see cref="CadHatchSettings.OriginX"/> and <see cref="CadHatchSettings.OriginY"/>), nought nought as AutoCAD starts.</summary>
        Current,

        /// <summary>The bottom left corner of the box round the hatch's outer loops.</summary>
        BottomLeft,

        /// <summary>The bottom right corner of the box round the hatch's outer loops.</summary>
        BottomRight,

        /// <summary>The top right corner of the box round the hatch's outer loops.</summary>
        TopRight,

        /// <summary>The top left corner of the box round the hatch's outer loops.</summary>
        TopLeft,

        /// <summary>The middle of the box round the hatch's outer loops.</summary>
        Center,
    }

    /// <summary>
    /// The settings HATCH makes a hatch with and HATCHEDIT changes, as the Hatch Creation tab holds them: what it is filled with,
    /// the pattern, its angle and scale or spacing, the origin, the island style, whether it follows its objects, and the one
    /// colour or two of a gradient; and the layer, colour, background colour and transparency a new hatch takes in place of the
    /// current ones, and the widest gap a boundary is taken as closed over. AutoCAD's own start: ANSI31 at angle nought and
    /// scale 1, associative, the Outer island style (HPISLANDDETECTION 1), a gradient GR_LINEAR from ACI 5 (blue) to ACI 2 (yellow), no gap tolerance, the
    /// current layer and colour.
    /// </summary>
    public sealed class CadHatchSettings
    {
        private static readonly string[] GradientNamesOfAutoCad =
        {
            "GR_LINEAR",
            "GR_CYLIN",
            "GR_INVCYL",
            "GR_SPHER",
            "GR_INVSPH",
            "GR_HEMISP",
            "GR_INVHEM",
            "GR_CURVED",
            "GR_INVCUR",
        };
        private static readonly string[] GradientNamesOfDxf =
        {
            "LINEAR",
            "CYLINDER",
            "INVCYLINDER",
            "SPHERICAL",
            "INVSPHERICAL",
            "HEMISPHERICAL",
            "INVHEMISPHERICAL",
            "CURVED",
            "INVCURVED",
        };

        /// <summary>Gets the names of AutoCAD's nine gradients as its dialog gives them: GR_LINEAR, GR_CYLIN, GR_INVCYL, GR_SPHER, GR_INVSPH, GR_HEMISP, GR_INVHEM, GR_CURVED, GR_INVCUR.</summary>
        public static IReadOnlyList<string> GradientNames { get; } = Array.AsReadOnly(GradientNamesOfAutoCad);

        /// <summary>The fill's name as HPNAME was last given it with a leading underscore, or null.</summary>
        internal string GlobalName { get; set; }

        private CadHatchType _type = CadHatchType.Pattern;
        private CadHatchType _patternType = CadHatchType.Pattern;

        /// <summary>Gets or sets what the hatch is filled with.</summary>
        public CadHatchType Type
        {
            get => _type;
            set
            {
                _type = value;

                if (value != CadHatchType.Gradient)
                {
                    _patternType = value;
                }
            }
        }

        /// <summary>Gets the last non-gradient fill kind (Pattern, UserDefined, or Solid), kept apart from <see cref="CadHatchType.Gradient"/> so <c>HPNAME</c> matches AutoCAD 2021 after a gradient.</summary>
        internal CadHatchType PatternType => _patternType;

        /// <summary>Restores the full hatch fill choice (type, non-gradient pattern kind, pattern name/file, and gradient name) as one step for <c>HPNAME</c> undo/redo.</summary>
        internal void RestoreFillChoice(
            CadHatchType type,
            CadHatchType patternType,
            string patternName,
            string patternFile,
            string gradientName
        )
        {
            _type = type;
            _patternType = patternType;
            PatternName = patternName;
            PatternFile = patternFile;
            GradientName = gradientName;
        }

        /// <summary>Gets or sets the name of the pattern, as ANSI31.</summary>
        public string PatternName { get; set; } = "ANSI31";

        /// <summary>Gets or sets the group 2 name written for <see cref="CadHatchType.Solid"/> (<c>"SOLID"</c> or <c>"_SOLID"</c> when chosen via <c>_S</c>).</summary>
        internal string SolidPatternName { get; set; } = "SOLID";

        /// <summary>Gets or sets the group 2 name written for <see cref="CadHatchType.UserDefined"/> (<c>"_USER"</c> or <c>"_U"</c> when chosen via <c>_U</c>).</summary>
        internal string UserPatternName { get; set; } = "_USER";

        /// <summary>
        /// Gets or sets the file the pattern is of: a full path of a .pat file, or <see cref="CadPatternFile.BuiltInName"/>;
        /// null to take it from the presenter's own set, and from a file of the user's support folders only where that set has
        /// no pattern of the name. No file of AutoCAD's is looked for.
        /// </summary>
        public string PatternFile { get; set; }

        /// <summary>Gets or sets the angle of a pattern or user-defined hatch (<c>HPANG</c>), in degrees; a gradient fill uses <see cref="GradientAngle"/>.</summary>
        public double Angle
        {
            get => _angle;
            set => SetAngle(ref _angle, ref _angleKept, value);
        }

        /// <summary>Gets or sets the angle of a gradient fill (<c>GFANG</c>), in degrees, kept apart from <see cref="Angle"/>.</summary>
        public double GradientAngle
        {
            get => _gradientAngle;
            set => SetAngle(ref _gradientAngle, ref _gradientAngleKept, value);
        }

        private double _angle;
        private double _gradientAngle;

        // The radians a program set HPANG or GFANG to, which they read back bit for bit; null once the angle is another.
        private double? _angleKept;
        private double? _gradientAngleKept;

        private static void SetAngle(ref double degrees, ref double? kept, double value)
        {
            // Any other angle, however close: what was set is read back only while it is the angle.
            if (!value.Equals(degrees))
            {
                degrees = value;
                kept = null;
            }
        }

        /// <summary>
        /// Gets or sets <see cref="Angle"/> as HPANG holds it, in radians: 0.5 set reads 0.5, where the degrees, from nought up
        /// to 360 to nine places, would give 0.50000000000801.
        /// </summary>
        internal double AngleKept
        {
            get => _angleKept ?? _angle * Math.PI / 180.0;
            set
            {
                Angle = Degrees(value);
                _angleKept = value;
            }
        }

        /// <summary>Gets the radians a program set <see cref="Angle"/> to; null where the angle was given in degrees.</summary>
        internal double? AngleSet => _angleKept;

        /// <summary>Puts <see cref="Angle"/> back with the radians it was set in, as U and REDO do.</summary>
        internal void PutAngle(double degrees, double? radians)
        {
            _angle = degrees;
            _angleKept = radians;
        }

        /// <summary>Gets or sets <see cref="GradientAngle"/> as GFANG holds it, in radians, as <see cref="AngleKept"/>.</summary>
        internal double GradientAngleKept
        {
            get => _gradientAngleKept ?? _gradientAngle * Math.PI / 180.0;
            set
            {
                GradientAngle = Degrees(value);
                _gradientAngleKept = value;
            }
        }

        private static double Degrees(double radians) =>
            Math.Round(CadUnits.NormalizeAngle(radians) * 180.0 / Math.PI, 9);

        /// <summary>Gets or sets the scale of a pattern of a file: 2 draws its lines twice as far apart.</summary>
        public double Scale { get; set; } = 1.0;

        /// <summary>Gets or sets the spacing of the lines of a pattern made by the user.</summary>
        public double Spacing { get; set; } = 1.0;

        /// <summary>Gets or sets whether the lines of a pattern made by the user are crossed by as many square to them.</summary>
        public bool Double { get; set; }

        /// <summary>Gets or sets the x of the point the pattern is laid from.</summary>
        public double OriginX { get; set; }

        /// <summary>Gets or sets the y of the point the pattern is laid from.</summary>
        public double OriginY { get; set; }

        /// <summary>Gets or sets whether the hatch follows the objects its loops were made of (HPASSOC); true as AutoCAD starts.</summary>
        public bool Associative { get; set; } = true;

        /// <summary>Gets or sets which areas of islands within islands are filled: Outer as AutoCAD starts (HPISLANDDETECTION 1).</summary>
        public DxfHatchStyle IslandStyle { get; set; } = DxfHatchStyle.Outer;

        /// <summary>Gets or sets the gradient, by the name AutoCAD's dialog gives it: GR_LINEAR.</summary>
        public string GradientName { get; set; } = "GR_LINEAR";

        /// <summary>Gets or sets the first colour of a gradient: ACI 5 (blue), as GFCLR1 starts.</summary>
        public DxfColor GradientColor1 { get; set; } = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5);

        /// <summary>Gets or sets the second colour of a gradient: ACI 2 (yellow), as GFCLR2 starts.</summary>
        public DxfColor GradientColor2 { get; set; } = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2);

        /// <summary>Gets or sets whether a gradient is centred (its shift 0) rather than shifted (1, as GFSHIFT 1).</summary>
        public bool GradientCentered { get; set; } = true;

        /// <summary>
        /// Gets or sets whether a gradient runs from <see cref="GradientColor1"/> to its shade or tint (<see cref="GradientTint"/>)
        /// rather than to <see cref="GradientColor2"/>, as AutoCAD's Single color (GFCLRSTATE 1); false as it starts.
        /// </summary>
        public bool GradientOneColor { get; set; }

        /// <summary>
        /// Gets or sets how a gradient of one colour is shaded or tinted, from 0, black, through the colour's own hue at 0.5 to 1,
        /// white, as AutoCAD's GFCLRLUM; 1 as it starts. The second end of the gradient is the colour's hue and saturation at that
        /// lightness: red (255, 0, 0) at 0.25 ends in (128, 0, 0), at 0.75 in (255, 128, 128).
        /// </summary>
        public double GradientTint { get; set; } = 1.0;

        /// <summary>Gets or sets where the pattern is laid from: the origin given, or a corner or the middle of the box round the hatch (HPORIGINMODE).</summary>
        public CadHatchOriginMode OriginMode { get; set; }

        /// <summary>Gets or sets the colour a new hatch is drawn in; null for the current colour, as HPCOLOR's "." says.</summary>
        public DxfColor Color { get; set; }

        /// <summary>Gets or sets the colour behind the lines of a new hatch's pattern; null for none, as HPBACKGROUNDCOLOR's "." says.</summary>
        public DxfColor BackgroundColor { get; set; }

        private string _layer;

        /// <summary>The owning document's database accessor when these settings belong to an open document, so <see cref="Layer"/> stays backed by <c>HPLAYER</c> in <c>AcDbVariableDictionary</c>.</summary>
        internal Func<DxfDatabase> LayerDatabase { get; set; }

        /// <summary>Gets or sets the layer a new hatch is on; null for the current layer, as HPLAYER's "." says. A layer the drawing does not have yet is created when the hatch is made.</summary>
        public string Layer
        {
            get
            {
                DxfDatabase db = LayerDatabase?.Invoke();
                return db != null ? CadCommands.ReadDrawingLayerVariable(db, "HPLAYER", _layer) : _layer;
            }
            set
            {
                _layer = string.IsNullOrEmpty(value) || value == "." ? null : value;
                DxfDatabase db = LayerDatabase?.Invoke();

                if (db != null && CadCommands.CanWriteDictionaryVariable(db))
                {
                    db.SetVariable("HPLAYER", _layer ?? ".");
                }
            }
        }

        internal void SetLayerMemory(string value) => _layer = value;

        /// <summary>Gets or sets how much a new hatch lets show through; null for the current setting, as HPTRANSPARENCY's "." says.</summary>
        public DxfTransparency? Transparency { get; set; }

        /// <summary>
        /// Gets or sets whether a new hatch is annotative, as -HATCH's ANnotative asks: made annotative at the annotation scale of its
        /// space, so that its pattern is drawn at the scale of the view; false as AutoCAD starts.
        /// </summary>
        public bool Annotative { get; set; }

        /// <summary>Gets or sets the widest gap between two loose ends that a boundary is taken as closed over (HPGAPTOL), in drawing units; 0 for none, as AutoCAD starts.</summary>
        public double GapTolerance { get; set; }

        private static readonly PropertyInfo[] Settable = typeof(CadHatchSettings)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.GetIndexParameters().Length == 0)
            .ToArray();

        /// <summary>Whether every setting is as in <paramref name="other"/>, by which a preview kept knows it is still of these settings.</summary>
        internal bool SameAs(CadHatchSettings other) =>
            other != null && Settable.All(p => Equals(p.GetValue(this), p.GetValue(other)));

        /// <summary>Gets a copy.</summary>
        /// <returns>The copy.</returns>
        public CadHatchSettings Clone()
        {
            var copy = (CadHatchSettings)MemberwiseClone();
            copy._layer = Layer;
            copy.LayerDatabase = null;
            return copy;
        }

        /// <summary>
        /// Reads the settings of a hatch, as HATCHEDIT shows them: its type, pattern, angle in degrees, scale, spacing, double,
        /// island style and association, whether it is annotative, and its gradient's name, colours, one colour or two, tint and shift. The origin, layer,
        /// colour, background colour and transparency are not read back (they stay as a new hatch leaves them, null): a hatch
        /// keeps its origin in its lines' base points, and HATCHEDIT lays them again from the origin it is given.
        /// </summary>
        /// <param name="hatch">The hatch.</param>
        /// <returns>The settings.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the hatch is null.</exception>
        public static CadHatchSettings Of(DxfHatch hatch)
        {
            if (hatch == null)
            {
                throw new ArgumentNullException(nameof(hatch));
            }

            var settings = new CadHatchSettings
            {
                IslandStyle = hatch.HatchStyle,
                Associative = hatch.Associative,
                Annotative = hatch.Annotative == DxfAnnotativeStates.True,
            };

            if (hatch.IsGradient)
            {
                settings.Type = CadHatchType.Gradient;
                int known = Array.IndexOf(GradientNamesOfDxf, (hatch.GradientName ?? string.Empty).ToUpperInvariant());
                settings.GradientName = known >= 0 ? GradientNamesOfAutoCad[known] : GradientNamesOfAutoCad[0];
                settings.GradientAngle = hatch.GradientAngle * 180.0 / Math.PI;
                settings.GradientCentered = hatch.GradientShift == 0.0f;
                settings.GradientOneColor = hatch.GradientOneColorMode;
                settings.GradientTint = hatch.ShadeTintValue;
                DxfGradientColor[] colours = hatch.GetGradientColors();

                if (colours.Length > 0)
                {
                    settings.GradientColor1 = colours[0].Color;
                    settings.GradientColor2 = colours[colours.Length - 1].Color;
                }

                return settings;
            }

            if (hatch.IsSolidFill)
            {
                settings.Type = CadHatchType.Solid;
                settings.SolidPatternName = string.Equals(
                    hatch.PatternName,
                    "_SOLID",
                    StringComparison.OrdinalIgnoreCase
                )
                    ? "_SOLID"
                    : "SOLID";
                return settings;
            }

            settings.Angle = hatch.PatternAngle * 180.0 / Math.PI;

            if (hatch.PatternType == DxfHatchPatternType.UserDefined)
            {
                settings.Type = CadHatchType.UserDefined;
                settings.UserPatternName = string.Equals(hatch.PatternName, "_U", StringComparison.OrdinalIgnoreCase)
                    ? "_U"
                    : "_USER";
                settings.Spacing = hatch.PatternSpace;
                settings.Double = hatch.PatternDouble;
                return settings;
            }

            // A pattern of the presenter's own set is held under its name now, so a hatch written with a bare ISO name of before is
            // found by the Hatch Editor; one a file or the drawing defines keeps its own.
            settings.PatternName = (
                hatch.PatternType == DxfHatchPatternType.PreDefined
                    ? CadPatternFile.FindBuiltIn(hatch.PatternName)?.Name
                    : null
            ) ?? hatch.PatternName;
            settings.Scale = hatch.PatternScale;
            return settings;
        }

        /// <summary>
        /// Makes a drawing of a square hatched with these settings, for a dialog's preview drawn through the presenter's own
        /// display: 25 across times the scale of a pattern, ten spacings for lines of the user's, 25 for a fill; the pattern
        /// found as the source document finds it. A pattern that cannot be found or read leaves the square drawn by its edge.
        /// </summary>
        /// <param name="source">The document whose support folders the pattern is looked for in; null for the presenter's own set alone.</param>
        /// <returns>The drawing.</returns>
        public CadDocument Preview(CadDocument source)
        {
            var database = new DxfDatabase("AC1027");
            CadDocument document = CadDocument.From(database, "preview.dxf");
            document.SupportFolders = source == null ? Array.Empty<string>() : source.SupportFolders;
            document.SupportRoots = source?.SupportRoots ?? CadSupportFolders.Default;
            double side =
                Type == CadHatchType.Pattern ? 25.0 * Scale
                : Type == CadHatchType.UserDefined ? 10.0 * Spacing
                : 25.0;

            if (double.IsNaN(side) || double.IsInfinity(side) || side <= 0.0 || side > 1E12)
            {
                side = 25.0;
            }

            var hatch = new DxfHatch();
            database.ModelSpace.AppendEntity(hatch);

            try
            {
                ApplyTo(hatch, database, document);
            }
            catch (Exception e)
                when (e is ArgumentException
                    || e is InvalidOperationException
                    || e is System.IO.IOException
                    || e is UnauthorizedAccessException
                    || e is NotSupportedException
                )
            {
                GeometryHelperLog.Debug(
                    "CadHatchSettings: the preview of " + PatternName + " was not hatched (" + e.Message + ")."
                );
                // Reset from the default SOLID fill so a broken pattern leaves an unfilled boundary preview.
                hatch.SetHatchPattern(DxfHatchPatternType.CustomDefined, "UNAVAILABLE");
            }

            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[]
                {
                    new GeoPoint2(0, 0),
                    new GeoPoint2(side, 0),
                    new GeoPoint2(side, side),
                    new GeoPoint2(0, side),
                },
                null
            );
            return document;
        }

        /// <summary>
        /// The second end of a gradient of one colour as AutoCAD 2021 works it out (read from the colours it wrote for 45 pairs of
        /// colour and tint): the colour's hue, in whole degrees, and saturation at the lightness the tint is, in hue, saturation
        /// and lightness, each channel rounded half up. Red (255, 0, 0) at 0.25 gives (128, 0, 0); (100, 150, 50) at 0.9, (230, 242, 217); any grey at
        /// 0.4, a grey of 102; (255, 200, 200) at 0.5, a red of 255, since its saturation is full.
        /// </summary>
        internal static DxfColor Tinted(DxfColor colour, double tint) => DxfHatch.TintedColour(colour, tint);

        /// <summary>The name a gradient of AutoCAD's dialog is written under in a DXF: GR_CYLIN as CYLINDER.</summary>
        internal static string DxfGradientName(string name)
        {
            int known = Array.FindIndex(GradientNamesOfAutoCad, n =>
                string.Equals(n, name?.Trim(), StringComparison.OrdinalIgnoreCase)
            );
            return GradientNamesOfDxf[known < 0 ? 0 : known];
        }

        /// <summary>
        /// Gives a hatch of a drawing these settings, as AutoCAD writes them: a pattern by <see cref="DxfHatch.SetHatchPattern"/>,
        /// its angle and scale, given the lines (<see cref="DxfHatch.SetPatternDefinitions"/>) of the file the user picked, else
        /// of the presenter's own set, laid from the origin, else found in a file of the user's support folders; lines made by
        /// the user; a solid fill; a gradient of two colours. Returns the fault where the pattern is in none of them, the hatch
        /// then drawn by its name alone.
        /// </summary>
        internal string ApplyTo(DxfHatch hatch, DxfDatabase database, CadDocument document)
        {
            hatch.HatchStyle = IslandStyle;

            // The layer, colour and transparency of a new hatch where the settings give them, else the current ones it has.
            if (Layer != null)
            {
                if (hatch.IsResident)
                {
                    hatch.Layer = CadCenterMarks.LayerFor(database, Layer);
                }
                else if (database.LayerTable.Has(Layer))
                {
                    hatch.Layer = database.LayerTable[Layer].Name;
                }
            }

            if (Color != null)
            {
                hatch.Color = Color;
            }

            if (Transparency.HasValue)
            {
                hatch.Transparency = Transparency.Value;
            }

            if (BackgroundColor != null && Type != CadHatchType.Gradient)
            {
                hatch.BackgroundColor = BackgroundColor;
            }

            if (hatch.IsResident)
            {
                CadHatchOrigin.WriteOriginXData(hatch, new GeoPoint2(OriginX, OriginY));
            }

            switch (Type)
            {
                case CadHatchType.Solid:
                    SetPatternSafe(hatch, DxfHatchPatternType.PreDefined, SolidPatternName);
                    return null;
                case CadHatchType.Gradient:
                    hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, DxfGradientName(GradientName));

                    // AutoCAD writes two colours for a gradient of one colour too: the colour at 0 and its shade or tint at 1.
                    hatch.SetGradientColors(
                        new[]
                        {
                            new DxfGradientColor(GradientColor1, 0.0f),
                            new DxfGradientColor(
                                GradientOneColor ? Tinted(GradientColor1, GradientTint) : GradientColor2,
                                1.0f
                            ),
                        }
                    );
                    hatch.GradientOneColorMode = GradientOneColor;

                    if (GradientOneColor)
                    {
                        hatch.ShadeTintValue = (float)Math.Max(0.0, Math.Min(1.0, GradientTint));
                    }

                    hatch.GradientAngle = GradientAngle * Math.PI / 180.0;
                    hatch.GradientShift = GradientCentered ? 0.0f : 1.0f;

                    if (IslandStyle == DxfHatchStyle.Outer)
                    {
                        SetPatternNameGroup(hatch, "SOLID,_O");
                    }
                    else if (IslandStyle == DxfHatchStyle.Ignore)
                    {
                        SetPatternNameGroup(hatch, "SOLID,_I");
                    }

                    return null;
                case CadHatchType.UserDefined:
                    hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, UserPatternName);
                    hatch.PatternAngle = Angle * Math.PI / 180.0;
                    hatch.PatternSpace = Spacing;
                    hatch.PatternDouble = Double;
                    CadHatchOrigin.SetUserDefinedOrigin(hatch, OriginX, OriginY);
                    return null;
            }

            string name = (PatternName ?? string.Empty).Trim();

            if (name.Length == 0 || name.IndexOf('\n') >= 0 || name.IndexOf('\r') >= 0)
            {
                return CadTexts.Get("cmd.hatch-settings.a-pattern-must-have-a-name");
            }

            if (
                string.Equals(name, "SOLID", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "_SOLID", StringComparison.OrdinalIgnoreCase)
            )
            {
                SetPatternSafe(hatch, DxfHatchPatternType.PreDefined, name.ToUpperInvariant());
                return null;
            }

            bool own = CadPatternFile.IsBuiltInName(PatternFile);
            CadHatchPattern pattern = null;

            // A pattern of a file the user picked is read from it, as a custom pattern.
            if (PatternFile != null && !own)
            {
                try
                {
                    pattern = CadPatternFile
                        .Read(PatternFile)
                        .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                }
                catch (Exception e)
                    when (e is System.IO.IOException
                        || e is UnauthorizedAccessException
                        || e is ArgumentException
                        || e is NotSupportedException
                    )
                {
                    GeometryHelperLog.Debug(
                        "CadHatchSettings: pattern file " + PatternFile + " was not read (" + e.Message + ")."
                    );
                }
            }
            else if (
                PatternFile == null
                && hatch.PatternType == DxfHatchPatternType.CustomDefined
                && string.Equals(hatch.PatternName, name, StringComparison.OrdinalIgnoreCase)
            )
            {
                // Keep a custom pattern from the support path when editing settings without picking a new file,
                // even if its name collides with a built-in pattern.
                pattern = CadHatchOrigin.FindOnSupportPath(name, document);
            }

            bool custom = pattern != null;

            // Else the presenter's own set, the default (scaled to inches when MEASUREMENT is 0); the user's support folders only for a name it has not.
            pattern = pattern ?? CadPatternFile.InUnitsOf(CadPatternFile.FindBuiltIn(name), database);
            string path = own || pattern != null ? string.Empty : document.PatternSearchPath;

            if (!string.Equals(database.PatternSearchPath, path, StringComparison.Ordinal))
            {
                database.PatternSearchPath = path;
            }

            hatch.SetHatchPattern(
                custom ? DxfHatchPatternType.CustomDefined : DxfHatchPatternType.PreDefined,
                (custom || pattern == null ? name : pattern.Name).ToUpperInvariant()
            );
            hatch.PatternAngle = Angle * Math.PI / 180.0;
            hatch.PatternScale = Scale;

            if (pattern == null && hatch.NumberOfPatternDefinitions > 0)
            {
                CadHatchOrigin.ShiftLines(hatch, OriginX, OriginY);
                return null;
            }

            if (pattern == null)
            {
                return PatternNotFound(name);
            }

            hatch.SetPatternDefinitions(pattern.Place(Angle, Scale, OriginX, OriginY));
            return null;
        }

        /// <summary>What <see cref="ApplyTo"/> says of a pattern that is in no pattern file: it is drawn by its name alone.</summary>
        internal static string PatternNotFound(string name) =>
            CadTexts.Format("cmd.hatch-settings.the-pattern-is-in-no-pattern", name);

        /// <summary>
        /// Sets a hatch's pattern, handling AutoCAD's <c>_SOLID</c> alias (which GeometryHelper's
        /// <see cref="DxfHatch.SetHatchPattern"/> would otherwise treat as an empty pattern) and <c>_U</c>/<c>_USER</c>
        /// user-defined aliases.
        /// </summary>
        internal static void SetPatternSafe(DxfHatch hatch, DxfHatchPatternType type, string name)
        {
            if (
                string.Equals(name, "SOLID", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "_SOLID", StringComparison.OrdinalIgnoreCase)
            )
            {
                hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");

                if (string.Equals(name, "_SOLID", StringComparison.OrdinalIgnoreCase))
                {
                    SetPatternNameGroup(hatch, "_SOLID");
                }

                return;
            }

            if (
                string.Equals(name, "_USER", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "_U", StringComparison.OrdinalIgnoreCase)
            )
            {
                hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, name.ToUpperInvariant());
                return;
            }

            hatch.SetHatchPattern(type, name);
        }

        /// <summary>
        /// Whether a name is a pattern's: one of the presenter's own, one of a file of its name on the support path, or one the
        /// library finds in the pattern files of the folders (MYTWO of a user's acadiso.pat).
        /// </summary>
        internal static bool KnowsPattern(CadDocument document, string name)
        {
            if (CadPatternFile.FindBuiltIn(name) != null || CadHatchOrigin.FindOnSupportPath(name, document) != null)
            {
                return true;
            }

            if (document == null)
            {
                return false;
            }

            DxfDatabase database = document.Database;
            bool metric = CadHeaderDefaults.MeasurementOf(database) != DxfMeasurementValue.English;
            var files = new DxfPatterns(database.PatternSearchPath + ";" + document.PatternSearchPath);
            return files.Find(name, false, metric, out _) != null;
        }

        /// <summary>
        /// Sets a hatch's pattern as <see cref="SetPatternSafe"/> does, with the lines of its pattern file: the library lays
        /// those of a file on the support path, and the presenter's own are laid here where it lays none, at the hatch's angle
        /// and scale. ANSI31 given the name ANSI32 has its two lines, not none.
        /// </summary>
        internal static void SetPatternLaid(DxfHatch hatch, CadDocument document, DxfHatchPatternType type, string name)
        {
            if (document != null)
            {
                string path = CadPatternFile.FindBuiltIn(name) != null ? string.Empty : document.PatternSearchPath;

                if (!string.Equals(document.Database.PatternSearchPath, path, StringComparison.Ordinal))
                {
                    document.Database.PatternSearchPath = path;
                }
            }

            SetPatternSafe(hatch, type, name);

            if (
                !hatch.IsSolidFill
                && !hatch.IsGradient
                && hatch.NumberOfPatternDefinitions == 0
                && CadHatchOrigin.PatternOf(hatch, document) is CadHatchPattern pattern
            )
            {
                hatch.SetPatternDefinitions(
                    pattern.Place(hatch.PatternAngle * 180.0 / Math.PI, hatch.PatternScale, 0.0, 0.0)
                );
            }
        }

        /// <summary>Updates group 2 (pattern name) inside the <c>AcDbHatch</c> record without clearing solid/gradient flags.</summary>
        internal static void SetPatternNameGroup(DxfHatch hatch, string name)
        {
            int start = CadHatchOrigin.AcDbHatchStart(hatch, out DxfFile file, out IReadOnlyList<DxfTypedValue> groups);

            for (int i = start; i < groups.Count; i++)
            {
                if (groups[i].TypeCode == 2)
                {
                    file.SetValueAt(hatch.Item, i, name);
                    return;
                }
            }
        }
    }

    /// <summary>The hatch settings of a document: those HATCH makes the next hatch with, and those of the hatch HATCHEDIT changes.</summary>
    public sealed partial class CadDocument
    {
        private CadHatchSettings _hatchSettings = new CadHatchSettings();

        /// <summary>
        /// Gets or sets the settings HATCH makes the next hatch with, as AutoCAD keeps HPNAME, HPANG, HPSCALE and the rest for
        /// the drawing while it is open: ANSI31 at angle nought and scale 1 until set; the Hatch settings dialog sets them.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when the value is null.</exception>
        public CadHatchSettings HatchSettings
        {
            get
            {
                if (_hatchSettings.LayerDatabase == null)
                {
                    _hatchSettings.LayerDatabase = () => Database;
                }

                return _hatchSettings;
            }
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                if (ReferenceEquals(_hatchSettings, value))
                {
                    return;
                }

                if (_hatchSettings != null && _hatchSettings.LayerDatabase != null)
                {
                    _hatchSettings.SetLayerMemory(_hatchSettings.Layer);
                    _hatchSettings.LayerDatabase = null;
                }

                string layer = value.Layer;
                _hatchSettings = value;
                _hatchSettings.LayerDatabase = () => Database;

                if (
                    CadCommands.CanWriteDictionaryVariable(Database)
                    && !string.Equals(
                        CadCommands.ReadDrawingLayerVariable(Database, "HPLAYER", null),
                        layer,
                        StringComparison.Ordinal
                    )
                )
                {
                    Database.SetVariable("HPLAYER", layer ?? ".");
                }
            }
        }

        /// <summary>
        /// Gets or sets the settings of the hatch HATCHEDIT is changing while it asks the window for its dialog: read from the
        /// hatch before, applied by HATCHEDIT after, unless the window sets them to null, as Cancel does. Null at any other time.
        /// </summary>
        public CadHatchSettings HatchBeingEdited { get; set; }
    }
}
