namespace OpenCAD2D
{
    /// <content>The words of the rows, asked for once.</content>
    public static partial class CadProperties
    {
        // Rows are made for every object chosen, thousands at a time, and a text asked for by its key costs a look-up
        // each time: a box 30 by 20 by 10 has some thirty rows, 40,000 lines chosen have 400,000.
        private static class Word
        {
            internal static readonly string APrefixOrSuffixIsOn = CadTexts.Get(
                "cmd.properties.a-prefix-or-suffix-is-on"
            );
            internal static readonly string Above = CadTexts.Get("cmd.properties.above");
            internal static readonly string AboveDimensionText = CadTexts.Get("cmd.properties.above-dimension-text");
            internal static readonly string AdjustColorsForBackground = CadTexts.Get(
                "prop.properties.adjust-colors-for-background"
            );
            internal static readonly string Aligned = CadTexts.Get("cmd.properties.aligned");
            internal static readonly string AlignedDimension = CadTexts.Get("cmd.properties.aligned-dimension");
            internal static readonly string All = CadTexts.Get("prop.properties.all");
            internal static readonly string AllowExploding = CadTexts.Get("prop.properties.allow-exploding");
            internal static readonly string AltEnabled = CadTexts.Get("cmd.properties.alt-enabled");
            internal static readonly string AltFormat = CadTexts.Get("cmd.properties.alt-format");
            internal static readonly string AltPrecision = CadTexts.Get("cmd.properties.alt-precision");
            internal static readonly string AltPrefix = CadTexts.Get("cmd.properties.alt-prefix");
            internal static readonly string AltRound = CadTexts.Get("cmd.properties.alt-round");
            internal static readonly string AltScaleFactor = CadTexts.Get("cmd.properties.alt-scale-factor");
            internal static readonly string AltSubUnitsScale = CadTexts.Get("cmd.properties.alt-sub-units-scale");
            internal static readonly string AltSuffix = CadTexts.Get("cmd.properties.alt-suffix");
            internal static readonly string AltSuppressLeadingZeros = CadTexts.Get(
                "cmd.properties.alt-suppress-leading-zeros"
            );
            internal static readonly string AltSuppressTrailingZeros = CadTexts.Get(
                "cmd.properties.alt-suppress-trailing-zeros"
            );
            internal static readonly string AltSuppressZeroFeet = CadTexts.Get("cmd.properties.alt-suppress-zero-feet");
            internal static readonly string AltSuppressZeroInches = CadTexts.Get(
                "cmd.properties.alt-suppress-zero-inches"
            );
            internal static readonly string AltTolerancePrecision = CadTexts.Get(
                "cmd.properties.alt-tolerance-precision"
            );
            internal static readonly string AltToleranceSuppressLeadingZeros = CadTexts.Get(
                "cmd.properties.alt-tolerance-suppress-leading-zeros"
            );
            internal static readonly string AltToleranceSuppressTrailingZeros = CadTexts.Get(
                "cmd.properties.alt-tolerance-suppress-trailing-zeros"
            );
            internal static readonly string AltToleranceSuppressZeroFeet = CadTexts.Get(
                "cmd.properties.alt-tolerance-suppress-zero-feet"
            );
            internal static readonly string AltToleranceSuppressZeroInches = CadTexts.Get(
                "cmd.properties.alt-tolerance-suppress-zero-inches"
            );
            internal static readonly string AlternateUnits = CadTexts.Get("cmd.properties.alternate-units");
            internal static readonly string Angle = CadTexts.Get("prop.properties.angle");
            internal static readonly string AngleFormat = CadTexts.Get("cmd.properties.angle-format");
            internal static readonly string AngularDimension = CadTexts.Get("cmd.properties.angular-dimension");
            internal static readonly string AnnotationScale = CadTexts.Get("prop.properties.annotation-scale");
            internal static readonly string Annotative = CadTexts.Get("prop.properties.annotative");
            internal static readonly string AnnotativeScale = CadTexts.Get("prop.properties.annotative-scale");
            internal static readonly string Arc = CadTexts.Get("cmd.properties.arc");
            internal static readonly string ArcDimension = CadTexts.Get("cmd.properties.arc-dimension");
            internal static readonly string ArcLength = CadTexts.Get("prop.properties.arc-length");
            internal static readonly string ArcLengthSymbol = CadTexts.Get("cmd.properties.arc-length-symbol");
            internal static readonly string Architectural = CadTexts.Get("cmd.properties.architectural");
            internal static readonly string ArchitecturalStacked = CadTexts.Get("cmd.properties.architectural-stacked");
            internal static readonly string Area = CadTexts.Get("prop.properties.area");
            internal static readonly string Arrow = CadTexts.Get("prop.properties.arrow");
            internal static readonly string Arrow1 = CadTexts.Get("cmd.properties.arrow-1");
            internal static readonly string Arrow2 = CadTexts.Get("cmd.properties.arrow-2");
            internal static readonly string ArrowSize = CadTexts.Get("cmd.properties.arrow-size");
            internal static readonly string ArrowSize2 = CadTexts.Get("prop.properties.arrow-size");
            internal static readonly string Arrowhead = CadTexts.Get("prop.properties.arrowhead");
            internal static readonly string ArrowheadSize = CadTexts.Get("prop.properties.arrowhead-size");
            internal static readonly string Arrows = CadTexts.Get("cmd.properties.arrows");
            internal static readonly string AsDisplayed = CadTexts.Get("cmd.properties.as-displayed");
            internal static readonly string Associative = CadTexts.Get("cmd.properties.associative");
            internal static readonly string Associative2 = CadTexts.Get("prop.properties.associative");
            internal static readonly string AtExtLine1 = CadTexts.Get("cmd.properties.at-ext-line-1");
            internal static readonly string AtExtLine2 = CadTexts.Get("cmd.properties.at-ext-line-2");
            internal static readonly string AtLeast = CadTexts.Get("cmd.properties.at-least");
            internal static readonly string Attachment = CadTexts.Get("prop.properties.attachment");
            internal static readonly string AttachmentType = CadTexts.Get("prop.properties.attachment-type");
            internal static readonly string Attribute = CadTexts.Get("cmd.properties.attribute");
            internal static readonly string AttributeDefinition = CadTexts.Get("cmd.properties.attribute-definition");
            internal static readonly string Attributes = CadTexts.Get("prop.properties.attributes");
            internal static readonly string Background = CadTexts.Get("cmd.properties.background");
            internal static readonly string BackgroundColor = CadTexts.Get("prop.properties.background-color");
            internal static readonly string BackgroundMask = CadTexts.Get("prop.properties.background-mask");
            internal static readonly string BackgroundTransparency = CadTexts.Get(
                "prop.properties.background-transparency"
            );
            internal static readonly string Backward = CadTexts.Get("prop.properties.backward");
            internal static readonly string BaseRadius = CadTexts.Get("prop.properties.base-radius");
            internal static readonly string Basepoint = CadTexts.Get("prop.properties.basepoint");
            internal static readonly string Basic = CadTexts.Get("cmd.properties.basic");
            internal static readonly string Below = CadTexts.Get("cmd.properties.below");
            internal static readonly string BestFit = CadTexts.Get("cmd.properties.best-fit");
            internal static readonly string Block = CadTexts.Get("cmd.properties.block");
            internal static readonly string Block2 = CadTexts.Get("prop.properties.block");
            internal static readonly string BlockColor = CadTexts.Get("prop.properties.block-color");
            internal static readonly string BlockReference = CadTexts.Get("cmd.properties.block-reference");
            internal static readonly string BlockRotation = CadTexts.Get("prop.properties.block-rotation");
            internal static readonly string BlockScale = CadTexts.Get("prop.properties.block-scale");
            internal static readonly string BlockUnit = CadTexts.Get("prop.properties.block-unit");
            internal static readonly string Blue = CadTexts.Get("cmd.properties.blue");
            internal static readonly string Body = CadTexts.Get("cmd.properties.body");
            internal static readonly string BothTextAndArrows = CadTexts.Get("cmd.properties.both-text-and-arrows");
            internal static readonly string Bottom = CadTexts.Get("cmd.properties.bottom");
            internal static readonly string BottomAttachment = CadTexts.Get("prop.properties.bottom-attachment");
            internal static readonly string BottomCenter = CadTexts.Get("cmd.properties.bottom-center");
            internal static readonly string BottomLeft = CadTexts.Get("cmd.properties.bottom-left");
            internal static readonly string BottomOfBottomLine = CadTexts.Get("cmd.properties.bottom-of-bottom-line");
            internal static readonly string BottomOfTopLine = CadTexts.Get("cmd.properties.bottom-of-top-line");
            internal static readonly string BottomRight = CadTexts.Get("cmd.properties.bottom-right");
            internal static readonly string BottomToTop = CadTexts.Get("cmd.properties.bottom-to-top");
            internal static readonly string BreakDirection = CadTexts.Get("prop.properties.break-direction");
            internal static readonly string Brightness = CadTexts.Get("prop.properties.brightness");
            internal static readonly string ByStyle = CadTexts.Get("cmd.properties.by-style");
            internal static readonly string Center = CadTexts.Get("cmd.properties.center");
            internal static readonly string CenterExtents = CadTexts.Get("cmd.properties.center-extents");
            internal static readonly string CenterLocationOverrideX = CadTexts.Get(
                "cmd.properties.center-location-override-x"
            );
            internal static readonly string CenterLocationOverrideY = CadTexts.Get(
                "cmd.properties.center-location-override-y"
            );
            internal static readonly string CenterMark = CadTexts.Get("cmd.properties.center-mark");
            internal static readonly string CenterMarkSize = CadTexts.Get("cmd.properties.center-mark-size");
            internal static readonly string CenterX = CadTexts.Get("prop.properties.center-x");
            internal static readonly string CenterY = CadTexts.Get("prop.properties.center-y");
            internal static readonly string CenterZ = CadTexts.Get("prop.properties.center-z");
            internal static readonly string Centered = CadTexts.Get("cmd.properties.centered");
            internal static readonly string Centered2 = CadTexts.Get("prop.properties.centered");
            internal static readonly string Circle = CadTexts.Get("cmd.properties.circle");
            internal static readonly string Circumference = CadTexts.Get("prop.properties.circumference");
            internal static readonly string Clipped = CadTexts.Get("prop.properties.clipped");
            internal static readonly string Closed = CadTexts.Get("prop.properties.closed");
            internal static readonly string Color2 = CadTexts.Get("prop.properties.color-2");
            internal static readonly string ColorDependent = CadTexts.Get("cmd.properties.color-dependent");
            internal static readonly string Columns = CadTexts.Get("prop.properties.columns");
            internal static readonly string ColumnsOfText = CadTexts.Get("prop.properties.mtext.columns");
            internal static readonly string Constant = CadTexts.Get("prop.properties.constant");
            internal static readonly string Constrain = CadTexts.Get("prop.properties.constrain");
            internal static readonly string ContentType = CadTexts.Get("prop.properties.content-type");
            internal static readonly string Contents = CadTexts.Get("prop.properties.contents");
            internal static readonly string Contrast = CadTexts.Get("prop.properties.contrast");
            internal static readonly string ControlPoints = CadTexts.Get("prop.properties.control-points");
            internal static readonly string ControlVertices = CadTexts.Get("cmd.properties.control-vertices");
            internal static readonly string Counterclockwise = CadTexts.Get("prop.properties.counterclockwise");
            internal static readonly string Cubic = CadTexts.Get("cmd.properties.cubic");
            internal static readonly string CurrentVertex = CadTexts.Get("prop.properties.current-vertex");
            internal static readonly string CurveFit = CadTexts.Get("cmd.properties.curve-fit");
            internal static readonly string Curved = CadTexts.Get("cmd.properties.curved");
            internal static readonly string Custom = CadTexts.Get("cmd.properties.custom");
            internal static readonly string CustomGroup = CadTexts.Get("prop.properties.custom-group");
            internal static readonly string CustomScale = CadTexts.Get("prop.properties.custom-scale");
            internal static readonly string Cyan = CadTexts.Get("cmd.properties.cyan");
            internal static readonly string Cylinder = CadTexts.Get("cmd.properties.cylinder");
            internal static readonly string Decimal = CadTexts.Get("cmd.properties.decimal");
            internal static readonly string DecimalDegrees = CadTexts.Get("cmd.properties.decimal-degrees");
            internal static readonly string DecimalSeparator = CadTexts.Get("cmd.properties.decimal-separator");
            internal static readonly string DecimalSeparatorIsAPeriodA = CadTexts.Get(
                "cmd.properties.decimal-separator-is-a-period-a"
            );
            internal static readonly string DecimalSeparators = CadTexts.Get("cmd.properties.decimal-separators");
            internal static readonly string Default = CadTexts.Get("cmd.properties.default");
            internal static readonly string DefinedHeight = CadTexts.Get("prop.properties.defined-height");
            internal static readonly string DefinedWidth = CadTexts.Get("prop.properties.defined-width");
            internal static readonly string Degree = CadTexts.Get("prop.properties.degree");
            internal static readonly string DegreesMinutesSeconds = CadTexts.Get(
                "cmd.properties.degrees-minutes-seconds"
            );
            internal static readonly string DeltaX = CadTexts.Get("prop.properties.delta-x");
            internal static readonly string DeltaY = CadTexts.Get("prop.properties.delta-y");
            internal static readonly string DeltaZ = CadTexts.Get("prop.properties.delta-z");
            internal static readonly string Description = CadTexts.Get("prop.properties.description");
            internal static readonly string Deviation = CadTexts.Get("cmd.properties.deviation");
            internal static readonly string Diagonal = CadTexts.Get("cmd.properties.diagonal");
            internal static readonly string Diameter = CadTexts.Get("prop.properties.diameter");
            internal static readonly string DiametricDimension = CadTexts.Get("cmd.properties.diametric-dimension");
            internal static readonly string DimLine = CadTexts.Get("cmd.properties.dim-line");
            internal static readonly string DimLine1 = CadTexts.Get("cmd.properties.dim-line-1");
            internal static readonly string DimLine2 = CadTexts.Get("cmd.properties.dim-line-2");
            internal static readonly string DimLineColor = CadTexts.Get("cmd.properties.dim-line-color");
            internal static readonly string DimLineColor2 = CadTexts.Get("prop.properties.dim-line-color");
            internal static readonly string DimLineExt = CadTexts.Get("cmd.properties.dim-line-ext");
            internal static readonly string DimLineForced = CadTexts.Get("cmd.properties.dim-line-forced");
            internal static readonly string DimLineInside = CadTexts.Get("cmd.properties.dim-line-inside");
            internal static readonly string DimLineLinetype = CadTexts.Get("cmd.properties.dim-line-linetype");
            internal static readonly string DimLineLineweight = CadTexts.Get("cmd.properties.dim-line-lineweight");
            internal static readonly string DimLineLineweight2 = CadTexts.Get("prop.properties.dim-line-lineweight");
            internal static readonly string DimPrefix = CadTexts.Get("cmd.properties.dim-prefix");
            internal static readonly string DimRoundoff = CadTexts.Get("cmd.properties.dim-roundoff");
            internal static readonly string DimScaleLinear = CadTexts.Get("cmd.properties.dim-scale-linear");
            internal static readonly string DimScaleLinearIsANon = CadTexts.Get(
                "cmd.properties.dim-scale-linear-is-a-non"
            );
            internal static readonly string DimScaleLinearIsANumber = CadTexts.Get(
                "cmd.properties.dim-scale-linear-is-a-number"
            );
            internal static readonly string DimScaleOverall = CadTexts.Get("cmd.properties.dim-scale-overall");
            internal static readonly string DimScaleOverall2 = CadTexts.Get("prop.properties.dim-scale-overall");
            internal static readonly string DimStyle = CadTexts.Get("cmd.properties.dim-style");
            internal static readonly string DimStyle2 = CadTexts.Get("prop.properties.dim-style");
            internal static readonly string DimSubUnitsScale = CadTexts.Get("cmd.properties.dim-sub-units-scale");
            internal static readonly string DimSuffix = CadTexts.Get("cmd.properties.dim-suffix");
            internal static readonly string DimUnits = CadTexts.Get("cmd.properties.dim-units");
            internal static readonly string Direction = CadTexts.Get("prop.properties.direction");
            internal static readonly string DirectionVector = CadTexts.Get("prop.properties.direction-vector");
            internal static readonly string Disabled = CadTexts.Get("cmd.properties.disabled");
            internal static readonly string DisplayLocked = CadTexts.Get("prop.properties.display-locked");
            internal static readonly string Double = CadTexts.Get("prop.properties.double");
            internal static readonly string Down = CadTexts.Get("cmd.properties.down");
            internal static readonly string Dynamic = CadTexts.Get("cmd.properties.dynamic");
            internal static readonly string Edge1 = CadTexts.Get("prop.properties.edge-1");
            internal static readonly string Edge2 = CadTexts.Get("prop.properties.edge-2");
            internal static readonly string Edge3 = CadTexts.Get("prop.properties.edge-3");
            internal static readonly string Edge4 = CadTexts.Get("prop.properties.edge-4");
            internal static readonly string Elevation = CadTexts.Get("prop.properties.elevation");
            internal static readonly string Ellipse = CadTexts.Get("cmd.properties.ellipse");
            internal static readonly string Embedded = CadTexts.Get("cmd.properties.embedded");
            internal static readonly string Enabled = CadTexts.Get("prop.properties.enabled");
            internal static readonly string Enabled2 = CadTexts.Get("cmd.properties.enabled");
            internal static readonly string End = CadTexts.Get("prop.properties.end");
            internal static readonly string EndAngle = CadTexts.Get("prop.properties.end-angle");
            internal static readonly string EndSegmentWidth = CadTexts.Get("prop.properties.end-segment-width");
            internal static readonly string EndX = CadTexts.Get("prop.properties.end-x");
            internal static readonly string EndY = CadTexts.Get("prop.properties.end-y");
            internal static readonly string EndZ = CadTexts.Get("prop.properties.end-z");
            internal static readonly string Engineering = CadTexts.Get("cmd.properties.engineering");
            internal static readonly string Exactly = CadTexts.Get("cmd.properties.exactly");
            internal static readonly string ExtLine1 = CadTexts.Get("cmd.properties.ext-line-1");
            internal static readonly string ExtLine1Linetype = CadTexts.Get("cmd.properties.ext-line-1-linetype");
            internal static readonly string ExtLine2 = CadTexts.Get("cmd.properties.ext-line-2");
            internal static readonly string ExtLine2Linetype = CadTexts.Get("cmd.properties.ext-line-2-linetype");
            internal static readonly string ExtLineColor = CadTexts.Get("cmd.properties.ext-line-color");
            internal static readonly string ExtLineExt = CadTexts.Get("cmd.properties.ext-line-ext");
            internal static readonly string ExtLineFixed = CadTexts.Get("cmd.properties.ext-line-fixed");
            internal static readonly string ExtLineFixedLength = CadTexts.Get("cmd.properties.ext-line-fixed-length");
            internal static readonly string ExtLineLineweight = CadTexts.Get("cmd.properties.ext-line-lineweight");
            internal static readonly string ExtLineOffset = CadTexts.Get("cmd.properties.ext-line-offset");
            internal static readonly string ExtendLeaderToText = CadTexts.Get("prop.properties.extend-leader-to-text");
            internal static readonly string ExtrudedSurface = CadTexts.Get("cmd.properties.extruded-surface");
            internal static readonly string Fade = CadTexts.Get("prop.properties.fade");
            internal static readonly string FillColor = CadTexts.Get("cmd.properties.fill-color");
            internal static readonly string Fit = CadTexts.Get("cmd.properties.fit");
            internal static readonly string FitMethod = CadTexts.Get("cmd.properties-method.fit");
            internal static readonly string FitJustify = CadTexts.Get("cmd.properties-justify.fit");
            internal static readonly string Fit2 = CadTexts.Get("prop.properties.fit");
            internal static readonly string FitSmooth = CadTexts.Get("prop.properties.fit-smooth");
            internal static readonly string FitPoints = CadTexts.Get("prop.properties.fit-points");
            internal static readonly string FitTolerance = CadTexts.Get("prop.properties.fit-tolerance");
            internal static readonly string Fractional = CadTexts.Get("cmd.properties.fractional");
            internal static readonly string FractionalStacked = CadTexts.Get("cmd.properties.fractional-stacked");
            internal static readonly string FractionalType = CadTexts.Get("cmd.properties.fractional-type");
            internal static readonly string Frame = CadTexts.Get("prop.properties.frame");
            internal static readonly string General = CadTexts.Get("prop.properties.general");
            internal static readonly string Geometry = CadTexts.Get("prop.properties.geometry");
            internal static readonly string Geometry2 = CadTexts.Get("cmd.properties.geometry");
            internal static readonly string GlobalWidth = CadTexts.Get("prop.properties.global-width");
            internal static readonly string Gradians = CadTexts.Get("cmd.properties.gradians");
            internal static readonly string GradientName = CadTexts.Get("prop.properties.gradient-name");
            internal static readonly string Green = CadTexts.Get("cmd.properties.green");
            internal static readonly string Hatch = CadTexts.Get("cmd.properties.hatch");
            internal static readonly string Height = CadTexts.Get("cmd.properties.height");
            internal static readonly string Height2 = CadTexts.Get("prop.properties.height");
            internal static readonly string Helix = CadTexts.Get("cmd.properties.helix");
            internal static readonly string Hemispherical = CadTexts.Get("cmd.properties.hemispherical");
            internal static readonly string Hidden = CadTexts.Get("cmd.properties.hidden");
            internal static readonly string HighGraphicsEGPhotograph = CadTexts.Get(
                "cmd.properties.high-graphics-e-g-photograph"
            );
            internal static readonly string History = CadTexts.Get("prop.properties.history");
            internal static readonly string Horizontal = CadTexts.Get("cmd.properties.horizontal");
            internal static readonly string HorizontalLanding = CadTexts.Get("prop.properties.horizontal-landing");
            internal static readonly string Hyperlink = CadTexts.Get("prop.properties.hyperlink");
            internal static readonly string Ignore = CadTexts.Get("cmd.properties.ignore");
            internal static readonly string ImageAdjust = CadTexts.Get("prop.properties.image-adjust");
            internal static readonly string InsertionPoint = CadTexts.Get("prop.properties.insertion-point");
            internal static readonly string InsertionPoint2 = CadTexts.Get("cmd.properties.insertion-point");
            internal static readonly string InvertedCurved = CadTexts.Get("cmd.properties.inverted-curved");
            internal static readonly string InvertedCylinder = CadTexts.Get("cmd.properties.inverted-cylinder");
            internal static readonly string InvertedHemispherical = CadTexts.Get(
                "cmd.properties.inverted-hemispherical"
            );
            internal static readonly string InvertedSpherical = CadTexts.Get("cmd.properties.inverted-spherical");
            internal static readonly string Invisible = CadTexts.Get("prop.properties.invisible");
            internal static readonly string IslandDetection = CadTexts.Get("prop.properties.island-detection");
            internal static readonly string IsoPenWidth = CadTexts.Get("prop.properties.iso-pen-width");
            internal static readonly string JogAngle = CadTexts.Get("cmd.properties.jog-angle");
            internal static readonly string JogAngleIsFrom5To = CadTexts.Get("cmd.properties.jog-angle-is-from-5-to");
            internal static readonly string JogLocationX = CadTexts.Get("cmd.properties.jog-location-x");
            internal static readonly string JogLocationY = CadTexts.Get("cmd.properties.jog-location-y");
            internal static readonly string Justify = CadTexts.Get("prop.properties.justify");
            internal static readonly string KnotParameterization = CadTexts.Get(
                "prop.properties.knot-parameterization"
            );
            internal static readonly string LandingDistance = CadTexts.Get("prop.properties.landing-distance");
            internal static readonly string LandingGap = CadTexts.Get("prop.properties.landing-gap");
            internal static readonly string Layer = CadTexts.Get("prop.properties.layer");
            internal static readonly string LayerPropertyOverrides = CadTexts.Get(
                "prop.properties.layer-property-overrides"
            );
            internal static readonly string Layout = CadTexts.Get("cmd.properties.layout");
            internal static readonly string Leader = CadTexts.Get("cmd.properties.leader");
            internal static readonly string LeaderColor = CadTexts.Get("prop.properties.leader-color");
            internal static readonly string LeaderLinetype = CadTexts.Get("prop.properties.leader-linetype");
            internal static readonly string LeaderLineweight = CadTexts.Get("prop.properties.leader-lineweight");
            internal static readonly string LeaderType = CadTexts.Get("prop.properties.leader-type");
            internal static readonly string Leaders = CadTexts.Get("cmd.properties.leaders");
            internal static readonly string Left = CadTexts.Get("cmd.properties.left");
            internal static readonly string LeftAttachment = CadTexts.Get("prop.properties.left-attachment");
            internal static readonly string LeftToRight = CadTexts.Get("cmd.properties.left-to-right");
            internal static readonly string LeftToRight2 = CadTexts.Get("cmd.properties.left-to-right-2");
            internal static readonly string LegacyHidden = CadTexts.Get("cmd.properties.legacy-hidden");
            internal static readonly string LegacyWireframe = CadTexts.Get("cmd.properties.legacy-wireframe");
            internal static readonly string Length = CadTexts.Get("prop.properties.length");
            internal static readonly string Limits = CadTexts.Get("cmd.properties.limits");
            internal static readonly string Line = CadTexts.Get("cmd.properties.line");
            internal static readonly string CentreLine = CadTexts.Get("cmd.properties-choice.line");
            internal static readonly string LineSpaceDistance = CadTexts.Get("prop.properties.line-space-distance");
            internal static readonly string LineSpaceFactor = CadTexts.Get("prop.properties.line-space-factor");
            internal static readonly string LineSpaceStyle = CadTexts.Get("prop.properties.line-space-style");
            internal static readonly string Linear = CadTexts.Get("cmd.properties.linear");
            internal static readonly string LinesArrows = CadTexts.Get("cmd.properties.lines-arrows");
            internal static readonly string LinesArrows2 = CadTexts.Get("prop.properties.lines-arrows");
            internal static readonly string Linetype = CadTexts.Get("prop.properties.linetype");
            internal static readonly string LinetypeGeneration = CadTexts.Get("prop.properties.linetype-generation");
            internal static readonly string LinetypeScale = CadTexts.Get("prop.properties.linetype-scale");
            internal static readonly string LinetypeScale2 = CadTexts.Get("cmd.properties.linetype-scale");
            internal static readonly string Lineweight = CadTexts.Get("prop.properties.lineweight");
            internal static readonly string Linked = CadTexts.Get("cmd.properties.linked");
            internal static readonly string LockAspect = CadTexts.Get("prop.properties.lock-aspect");
            internal static readonly string LockPosition = CadTexts.Get("prop.properties.lock-position");
            internal static readonly string LoftedSurface = CadTexts.Get("cmd.properties.lofted-surface");
            internal static readonly string LowGraphicsEGColorText = CadTexts.Get(
                "cmd.properties.low-graphics-e-g-color-text"
            );
            internal static readonly string Magenta = CadTexts.Get("cmd.properties.magenta");
            internal static readonly string MajorAxisVectorX = CadTexts.Get("prop.properties.major-axis-vector-x");
            internal static readonly string MajorAxisVectorY = CadTexts.Get("prop.properties.major-axis-vector-y");
            internal static readonly string MajorAxisVectorZ = CadTexts.Get("prop.properties.major-axis-vector-z");
            internal static readonly string MajorRadius = CadTexts.Get("prop.properties.major-radius");
            internal static readonly string ManualHeights = CadTexts.Get("prop.properties.manual-heights");
            internal static readonly string ManualPositions = CadTexts.Get("prop.properties.manual-positions");
            internal static readonly string Mark = CadTexts.Get("cmd.properties.mark");
            internal static readonly string MaximumX = CadTexts.Get("prop.properties.maximum-x");
            internal static readonly string MaximumY = CadTexts.Get("prop.properties.maximum-y");
            internal static readonly string MaximumZ = CadTexts.Get("prop.properties.maximum-z");
            internal static readonly string Measurement = CadTexts.Get("cmd.properties.measurement");
            internal static readonly string Method = CadTexts.Get("prop.properties.method");
            internal static readonly string Middle = CadTexts.Get("cmd.properties.middle");
            internal static readonly string MiddleCenter = CadTexts.Get("cmd.properties.middle-center");
            internal static readonly string MiddleLeft = CadTexts.Get("cmd.properties.middle-left");
            internal static readonly string MiddleOfBottomLine = CadTexts.Get("cmd.properties.middle-of-bottom-line");
            internal static readonly string MiddleOfMultiLineText = CadTexts.Get(
                "cmd.properties.middle-of-multi-line-text"
            );
            internal static readonly string MiddleOfText = CadTexts.Get("cmd.properties.middle-of-text");
            internal static readonly string MiddleOfTopLine = CadTexts.Get("cmd.properties.middle-of-top-line");
            internal static readonly string MiddleRight = CadTexts.Get("cmd.properties.middle-right");
            internal static readonly string MinimumX = CadTexts.Get("prop.properties.minimum-x");
            internal static readonly string MinimumY = CadTexts.Get("prop.properties.minimum-y");
            internal static readonly string MinimumZ = CadTexts.Get("prop.properties.minimum-z");
            internal static readonly string MinorAxisVectorX = CadTexts.Get("prop.properties.minor-axis-vector-x");
            internal static readonly string MinorAxisVectorY = CadTexts.Get("prop.properties.minor-axis-vector-y");
            internal static readonly string MinorAxisVectorZ = CadTexts.Get("prop.properties.minor-axis-vector-z");
            internal static readonly string MinorRadius = CadTexts.Get("prop.properties.minor-radius");
            internal static readonly string MinsertBlock = CadTexts.Get("cmd.properties.minsert-block");
            internal static readonly string Misc = CadTexts.Get("cmd.properties.misc");
            internal static readonly string Misc2 = CadTexts.Get("prop.properties.misc");
            internal static readonly string Mline = CadTexts.Get("cmd.properties.mline");
            internal static readonly string MlineJustification = CadTexts.Get("prop.properties.mline-justification");
            internal static readonly string MlineScale = CadTexts.Get("prop.properties.mline-scale");
            internal static readonly string MlineStyle = CadTexts.Get("prop.properties.mline-style");
            internal static readonly string Model = CadTexts.Get("cmd.properties.model");
            internal static readonly string ModelDefinedHeight = CadTexts.Get("prop.properties.model-defined-height");
            internal static readonly string ModelTextHeight = CadTexts.Get("prop.properties.model-text-height");
            internal static readonly string Monochrome = CadTexts.Get("prop.properties.monochrome");
            internal static readonly string MonochromeEGSpreadsheet = CadTexts.Get(
                "cmd.properties.monochrome-e-g-spreadsheet"
            );
            internal static readonly string MoveDimLineWithText = CadTexts.Get(
                "cmd.properties.move-dim-line-with-text"
            );
            internal static readonly string MoveTextAddLeader = CadTexts.Get("cmd.properties.move-text-add-leader");
            internal static readonly string MoveTextNoLeader = CadTexts.Get("cmd.properties.move-text-no-leader");
            internal static readonly string Mtext = CadTexts.Get("cmd.properties.mtext");
            internal static readonly string Mtext2 = CadTexts.Get("cmd.properties.mtext-2");
            internal static readonly string Multileader = CadTexts.Get("cmd.properties.multileader");
            internal static readonly string MultileaderStyle = CadTexts.Get("prop.properties.multileader-style");
            internal static readonly string MultipleLines = CadTexts.Get("prop.properties.multiple-lines");
            internal static readonly string Name = CadTexts.Get("prop.properties.name");
            internal static readonly string Named = CadTexts.Get("cmd.properties.named");
            internal static readonly string No = CadTexts.Get("cmd.properties.no");
            internal static readonly string NoSelection = CadTexts.Get("cmd.properties.no-selection");
            internal static readonly string None = CadTexts.Get("cmd.properties.none");
            internal static readonly string Normal = CadTexts.Get("cmd.properties.normal");
            internal static readonly string NormalX = CadTexts.Get("prop.properties.normal-x");
            internal static readonly string NormalY = CadTexts.Get("prop.properties.normal-y");
            internal static readonly string NormalZ = CadTexts.Get("prop.properties.normal-z");
            internal static readonly string NotAvailable = CadTexts.Get("cmd.properties.not-available");
            internal static readonly string NotStacked = CadTexts.Get("cmd.properties.not-stacked");
            internal static readonly string NurbsSurface = CadTexts.Get("cmd.properties.nurbs-surface");
            internal static readonly string Obliquing = CadTexts.Get("prop.properties.obliquing");
            internal static readonly string Of2dPolyline = CadTexts.Get("cmd.properties.2d-polyline");
            internal static readonly string Of3dFace = CadTexts.Get("cmd.properties.3d-face");
            internal static readonly string Of3dPolyline = CadTexts.Get("cmd.properties.3d-polyline");
            internal static readonly string Of3dSolid = CadTexts.Get("cmd.properties.3d-solid");
            internal static readonly string Off = CadTexts.Get("cmd.properties.off");
            internal static readonly string OleObject = CadTexts.Get("cmd.properties.ole-object");
            internal static readonly string On = CadTexts.Get("cmd.properties.on");
            internal static readonly string On2 = CadTexts.Get("prop.properties.on");
            internal static readonly string OperationalSymbols = CadTexts.Get("cmd.properties.operational-symbols");
            internal static readonly string OrdinateDimension = CadTexts.Get("cmd.properties.ordinate-dimension");
            internal static readonly string OriginX = CadTexts.Get("prop.properties.origin-x");
            internal static readonly string OriginY = CadTexts.Get("prop.properties.origin-y");
            internal static readonly string Outer = CadTexts.Get("cmd.properties.outer");
            internal static readonly string Outside = CadTexts.Get("cmd.properties.outside");
            internal static readonly string OverExtLine1 = CadTexts.Get("cmd.properties.over-ext-line-1");
            internal static readonly string OverExtLine2 = CadTexts.Get("cmd.properties.over-ext-line-2");
            internal static readonly string OverallScale = CadTexts.Get("prop.properties.overall-scale");
            internal static readonly string OverlineAndCenter = CadTexts.Get("cmd.properties.overline-and-center");
            internal static readonly string PageNumber = CadTexts.Get("prop.properties.page-number");
            internal static readonly string PaperDefinedHeight = CadTexts.Get("prop.properties.paper-defined-height");
            internal static readonly string PaperTextHeight = CadTexts.Get("prop.properties.paper-text-height");
            internal static readonly string Path = CadTexts.Get("prop.properties.path");
            internal static readonly string Pattern = CadTexts.Get("prop.properties.pattern");
            internal static readonly string PatternName = CadTexts.Get("prop.properties.pattern-name");
            internal static readonly string PdfUnderlay = CadTexts.Get("cmd.properties.pdf-underlay");
            internal static readonly string Perimeter = CadTexts.Get("prop.properties.perimeter");
            internal static readonly string Periodic = CadTexts.Get("prop.properties.periodic");
            internal static readonly string Planar = CadTexts.Get("prop.properties.planar");
            internal static readonly string PlaneSurface = CadTexts.Get("cmd.properties.plane-surface");
            internal static readonly string PlotQuality = CadTexts.Get("prop.properties.plot-quality");
            internal static readonly string PlotStyle = CadTexts.Get("prop.properties.plot-style");
            internal static readonly string PlotStyle2 = CadTexts.Get("cmd.properties.plot-style");
            internal static readonly string PlotStyleTable = CadTexts.Get("prop.properties.plot-style-table");
            internal static readonly string PlotTableAttachedTo = CadTexts.Get(
                "prop.properties.plot-table-attached-to"
            );
            internal static readonly string PlotTableType = CadTexts.Get("prop.properties.plot-table-type");
            internal static readonly string Point = CadTexts.Get("cmd.properties.point");
            internal static readonly string Polyline = CadTexts.Get("cmd.properties.polyline");
            internal static readonly string Position = CadTexts.Get("prop.properties.position");
            internal static readonly string PositionX = CadTexts.Get("prop.properties.position-x");
            internal static readonly string PositionY = CadTexts.Get("prop.properties.position-y");
            internal static readonly string PositionZ = CadTexts.Get("prop.properties.position-z");
            internal static readonly string PrecedingDimensionText = CadTexts.Get(
                "cmd.properties.preceding-dimension-text"
            );
            internal static readonly string Precision = CadTexts.Get("cmd.properties.precision");
            internal static readonly string Predefined = CadTexts.Get("cmd.properties.predefined");
            internal static readonly string Preset = CadTexts.Get("prop.properties.preset");
            internal static readonly string PrimaryUnits = CadTexts.Get("cmd.properties.primary-units");
            internal static readonly string Prompt = CadTexts.Get("prop.properties.prompt");
            internal static readonly string Quadratic = CadTexts.Get("cmd.properties.quadratic");
            internal static readonly string RadialDimension = CadTexts.Get("cmd.properties.radial-dimension");
            internal static readonly string RadialDimensionLarge = CadTexts.Get(
                "cmd.properties.radial-dimension-large"
            );
            internal static readonly string Radians = CadTexts.Get("cmd.properties.radians");
            internal static readonly string Radius = CadTexts.Get("prop.properties.radius");
            internal static readonly string RadiusRatio = CadTexts.Get("prop.properties.radius-ratio");
            internal static readonly string RasterImage = CadTexts.Get("cmd.properties.raster-image");
            internal static readonly string Ray = CadTexts.Get("cmd.properties.ray");
            internal static readonly string Record = CadTexts.Get("cmd.properties.record");
            internal static readonly string RecordHistory = CadTexts.Get("prop.properties.record-history");
            internal static readonly string Red = CadTexts.Get("cmd.properties.red");
            internal static readonly string Region = CadTexts.Get("cmd.properties.region");
            internal static readonly string RenderPreset = CadTexts.Get("cmd.properties.render-preset");
            internal static readonly string Rendered = CadTexts.Get("cmd.properties.rendered");
            internal static readonly string RepeatBottomLabels = CadTexts.Get("prop.properties.repeat-bottom-labels");
            internal static readonly string RepeatTopLabels = CadTexts.Get("prop.properties.repeat-top-labels");
            internal static readonly string RevolvedSurface = CadTexts.Get("cmd.properties.revolved-surface");
            internal static readonly string Right = CadTexts.Get("cmd.properties.right");
            internal static readonly string RightAttachment = CadTexts.Get("prop.properties.right-attachment");
            internal static readonly string RightToLeft = CadTexts.Get("cmd.properties.right-to-left");
            internal static readonly string RightToLeft2 = CadTexts.Get("cmd.properties.right-to-left-2");
            internal static readonly string RotatedDimension = CadTexts.Get("cmd.properties.rotated-dimension");
            internal static readonly string Rotation = CadTexts.Get("prop.properties.rotation");
            internal static readonly string Rows = CadTexts.Get("prop.properties.rows");
            internal static readonly string SavedPath = CadTexts.Get("prop.properties.saved-path");
            internal static readonly string Scale = CadTexts.Get("prop.properties.scale");
            internal static readonly string ScaleHeight = CadTexts.Get("prop.properties.scale-height");
            internal static readonly string ScaleToFit = CadTexts.Get("cmd.properties.scale-to-fit");
            internal static readonly string ScaleUniformly = CadTexts.Get("prop.properties.scale-uniformly");
            internal static readonly string ScaleWidth = CadTexts.Get("prop.properties.scale-width");
            internal static readonly string ScaleX = CadTexts.Get("prop.properties.scale-x");
            internal static readonly string ScaleY = CadTexts.Get("prop.properties.scale-y");
            internal static readonly string ScaleZ = CadTexts.Get("prop.properties.scale-z");
            internal static readonly string Scientific = CadTexts.Get("cmd.properties.scientific");
            internal static readonly string SecondPoint = CadTexts.Get("prop.properties.second-point");
            internal static readonly string ShadePlot = CadTexts.Get("prop.properties.shade-plot");
            internal static readonly string ShowClipped = CadTexts.Get("prop.properties.show-clipped");
            internal static readonly string ShowExtLine = CadTexts.Get("cmd.properties.show-ext-line");
            internal static readonly string ShowHistory = CadTexts.Get("prop.properties.show-history");
            internal static readonly string ShowImage = CadTexts.Get("prop.properties.show-image");
            internal static readonly string ShowUnderlay = CadTexts.Get("prop.properties.show-underlay");
            internal static readonly string Sides = CadTexts.Get("prop.properties.sides");
            internal static readonly string Solid = CadTexts.Get("cmd.properties.solid");
            internal static readonly string SolidHistory = CadTexts.Get("cmd.properties.solid-history");
            internal static readonly string SolidHistory2 = CadTexts.Get("prop.properties.solid-history");
            internal static readonly string SolidType = CadTexts.Get("prop.properties.solid-type");
            internal static readonly string SourceApplication = CadTexts.Get("prop.properties.source-application");
            internal static readonly string SourceBlock = CadTexts.Get("prop.properties.source-block");
            internal static readonly string Space = CadTexts.Get("cmd.properties.space");
            internal static readonly string Spacing = CadTexts.Get("prop.properties.spacing");
            internal static readonly string Spherical = CadTexts.Get("cmd.properties.spherical");
            internal static readonly string Spline = CadTexts.Get("cmd.properties.spline");
            internal static readonly string StandardScale = CadTexts.Get("prop.properties.standard-scale");
            internal static readonly string Start = CadTexts.Get("prop.properties.start");
            internal static readonly string StartAngle = CadTexts.Get("prop.properties.start-angle");
            internal static readonly string StartSegmentWidth = CadTexts.Get("prop.properties.start-segment-width");
            internal static readonly string StartX = CadTexts.Get("prop.properties.start-x");
            internal static readonly string StartY = CadTexts.Get("prop.properties.start-y");
            internal static readonly string StartZ = CadTexts.Get("prop.properties.start-z");
            internal static readonly string Static = CadTexts.Get("cmd.properties.static");
            internal static readonly string Straight = CadTexts.Get("cmd.properties.straight");
            internal static readonly string Style = CadTexts.Get("prop.properties.style");
            internal static readonly string SuppressLeadingZeros = CadTexts.Get(
                "cmd.properties.suppress-leading-zeros"
            );
            internal static readonly string SuppressTrailingZeros = CadTexts.Get(
                "cmd.properties.suppress-trailing-zeros"
            );
            internal static readonly string SuppressZeroFeet = CadTexts.Get("cmd.properties.suppress-zero-feet");
            internal static readonly string SuppressZeroInches = CadTexts.Get("cmd.properties.suppress-zero-inches");
            internal static readonly string Surface = CadTexts.Get("cmd.properties.surface");
            internal static readonly string SweptSurface = CadTexts.Get("cmd.properties.swept-surface");
            internal static readonly string Symmetrical = CadTexts.Get("cmd.properties.symmetrical");
            internal static readonly string Table = CadTexts.Get("prop.properties.table");
            internal static readonly string Table2 = CadTexts.Get("cmd.properties.table");
            internal static readonly string TableBreakHeight = CadTexts.Get("prop.properties.table-break-height");
            internal static readonly string TableBreaks = CadTexts.Get("prop.properties.table-breaks");
            internal static readonly string TableHeight = CadTexts.Get("prop.properties.table-height");
            internal static readonly string TableStyle = CadTexts.Get("prop.properties.table-style");
            internal static readonly string TableWidth = CadTexts.Get("prop.properties.table-width");
            internal static readonly string Tag = CadTexts.Get("prop.properties.tag");
            internal static readonly string Text = CadTexts.Get("cmd.properties.text");
            internal static readonly string Text2 = CadTexts.Get("prop.properties.text");
            internal static readonly string TextAlignmentX = CadTexts.Get("prop.properties.text-alignment-x");
            internal static readonly string TextAlignmentY = CadTexts.Get("prop.properties.text-alignment-y");
            internal static readonly string TextAlignmentZ = CadTexts.Get("prop.properties.text-alignment-z");
            internal static readonly string TextColor = CadTexts.Get("cmd.properties.text-color");
            internal static readonly string TextColor2 = CadTexts.Get("prop.properties.text-color");
            internal static readonly string TextFrame = CadTexts.Get("prop.properties.text-frame");
            internal static readonly string TextHeight = CadTexts.Get("cmd.properties.text-height");
            internal static readonly string TextHeight2 = CadTexts.Get("prop.properties.text-height");
            internal static readonly string TextInside = CadTexts.Get("cmd.properties.text-inside");
            internal static readonly string TextInsideAlign = CadTexts.Get("cmd.properties.text-inside-align");
            internal static readonly string TextMovement = CadTexts.Get("cmd.properties.text-movement");
            internal static readonly string TextOffset = CadTexts.Get("cmd.properties.text-offset");
            internal static readonly string TextOffset2 = CadTexts.Get("prop.properties.text-offset");
            internal static readonly string TextOutsideAlign = CadTexts.Get("cmd.properties.text-outside-align");
            internal static readonly string TextOverride = CadTexts.Get("prop.properties.text-override");
            internal static readonly string TextOverride2 = CadTexts.Get("cmd.properties.text-override");
            internal static readonly string TextPosHor = CadTexts.Get("cmd.properties.text-pos-hor");
            internal static readonly string TextPosVert = CadTexts.Get("cmd.properties.text-pos-vert");
            internal static readonly string TextPosVert2 = CadTexts.Get("prop.properties.text-pos-vert");
            internal static readonly string TextPositionX = CadTexts.Get("cmd.properties.text-position-x");
            internal static readonly string TextPositionY = CadTexts.Get("cmd.properties.text-position-y");
            internal static readonly string TextRotation = CadTexts.Get("cmd.properties.text-rotation");
            internal static readonly string TextStyle = CadTexts.Get("cmd.properties.text-style");
            internal static readonly string TextStyle2 = CadTexts.Get("prop.properties.text-style");
            internal static readonly string TextViewDirection = CadTexts.Get("cmd.properties.text-view-direction");
            internal static readonly string TextViewDirectionIsLeftTo = CadTexts.Get(
                "cmd.properties.text-view-direction-is-left-to"
            );
            internal static readonly string Thickness = CadTexts.Get("prop.properties.thickness");
            internal static readonly string ToleranceAlignment = CadTexts.Get("cmd.properties.tolerance-alignment");
            internal static readonly string ToleranceDisplay = CadTexts.Get("cmd.properties.tolerance-display");
            internal static readonly string ToleranceLimitLower = CadTexts.Get("cmd.properties.tolerance-limit-lower");
            internal static readonly string ToleranceLimitUpper = CadTexts.Get("cmd.properties.tolerance-limit-upper");
            internal static readonly string TolerancePosVert = CadTexts.Get("cmd.properties.tolerance-pos-vert");
            internal static readonly string TolerancePrecision = CadTexts.Get("cmd.properties.tolerance-precision");
            internal static readonly string ToleranceSuppressLeadingZeros = CadTexts.Get(
                "cmd.properties.tolerance-suppress-leading-zeros"
            );
            internal static readonly string ToleranceSuppressTrailingZeros = CadTexts.Get(
                "cmd.properties.tolerance-suppress-trailing-zeros"
            );
            internal static readonly string ToleranceSuppressZeroFeet = CadTexts.Get(
                "cmd.properties.tolerance-suppress-zero-feet"
            );
            internal static readonly string ToleranceSuppressZeroInches = CadTexts.Get(
                "cmd.properties.tolerance-suppress-zero-inches"
            );
            internal static readonly string ToleranceTextHeight = CadTexts.Get("cmd.properties.tolerance-text-height");
            internal static readonly string Tolerances = CadTexts.Get("cmd.properties.tolerances");
            internal static readonly string Top = CadTexts.Get("cmd.properties.top");
            internal static readonly string TopAttachment = CadTexts.Get("prop.properties.top-attachment");
            internal static readonly string TopCenter = CadTexts.Get("cmd.properties.top-center");
            internal static readonly string TopLeft = CadTexts.Get("cmd.properties.top-left");
            internal static readonly string TopOfTopLine = CadTexts.Get("cmd.properties.top-of-top-line");
            internal static readonly string TopRadius = CadTexts.Get("prop.properties.top-radius");
            internal static readonly string TopRight = CadTexts.Get("cmd.properties.top-right");
            internal static readonly string TopToBottom = CadTexts.Get("cmd.properties.top-to-bottom");
            internal static readonly string TotalAngle = CadTexts.Get("prop.properties.total-angle");
            internal static readonly string TotalLength = CadTexts.Get("prop.properties.total-length");
            internal static readonly string Transparency = CadTexts.Get("prop.properties.transparency");
            internal static readonly string TurnHeight = CadTexts.Get("cmd.properties.turn-height");
            internal static readonly string TurnHeight2 = CadTexts.Get("prop.properties.turn-height");
            internal static readonly string TurnSlope = CadTexts.Get("prop.properties.turn-slope");
            internal static readonly string Turns = CadTexts.Get("cmd.properties.turns");
            internal static readonly string Turns2 = CadTexts.Get("prop.properties.turns");
            internal static readonly string Type = CadTexts.Get("prop.properties.type");
            internal static readonly string UcsIconAtOrigin = CadTexts.Get("prop.properties.ucs-icon-at-origin");
            internal static readonly string UcsIconOn = CadTexts.Get("prop.properties.ucs-icon-on");
            internal static readonly string UcsPerViewport = CadTexts.Get("prop.properties.ucs-per-viewport");
            internal static readonly string UnderlayAdjust = CadTexts.Get("prop.properties.underlay-adjust");
            internal static readonly string UnderlineAllText = CadTexts.Get("cmd.properties.underline-all-text");
            internal static readonly string UnderlineAndCenter = CadTexts.Get("cmd.properties.underline-and-center");
            internal static readonly string UnderlineBottomLine = CadTexts.Get("cmd.properties.underline-bottom-line");
            internal static readonly string UnderlineTopLine = CadTexts.Get("cmd.properties.underline-top-line");
            internal static readonly string UnitFactor = CadTexts.Get("prop.properties.unit-factor");
            internal static readonly string Units = CadTexts.Get("prop.properties.units");
            internal static readonly string Up = CadTexts.Get("cmd.properties.up");
            internal static readonly string UpsideDown = CadTexts.Get("prop.properties.upside-down");
            internal static readonly string UserDefined = CadTexts.Get("cmd.properties.user-defined");
            internal static readonly string Value = CadTexts.Get("prop.properties.value");
            internal static readonly string Verify = CadTexts.Get("prop.properties.verify");
            internal static readonly string Vertex = CadTexts.Get("prop.properties.vertex");
            internal static readonly string VertexX = CadTexts.Get("prop.properties.vertex-x");
            internal static readonly string VertexY = CadTexts.Get("prop.properties.vertex-y");
            internal static readonly string Vertical = CadTexts.Get("cmd.properties.vertical");
            internal static readonly string Vertices = CadTexts.Get("prop.properties.vertices");
            internal static readonly string View = CadTexts.Get("prop.properties.view");
            internal static readonly string Viewport = CadTexts.Get("cmd.properties.viewport");
            internal static readonly string Visible = CadTexts.Get("cmd.properties.visible");
            internal static readonly string VisualStyle = CadTexts.Get("prop.properties.visual-style");
            internal static readonly string VisualStyle2 = CadTexts.Get("cmd.properties.visual-style");
            internal static readonly string White = CadTexts.Get("cmd.properties.white");
            internal static readonly string Width = CadTexts.Get("prop.properties.width");
            internal static readonly string WidthFactor = CadTexts.Get("prop.properties.width-factor");
            internal static readonly string WindowsDesktop = CadTexts.Get("cmd.properties.windows-desktop");
            internal static readonly string Wipeout = CadTexts.Get("cmd.properties.wipeout");
            internal static readonly string Xline = CadTexts.Get("cmd.properties.xline");
            internal static readonly string Yellow = CadTexts.Get("cmd.properties.yellow");
            internal static readonly string Yes = CadTexts.Get("cmd.properties.yes");
            internal static readonly string Zero = CadTexts.Get("cmd.properties.zero");
        }
    }
}
