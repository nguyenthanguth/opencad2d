using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector2d = OpenCAD2D.Geometry.Vector2d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// An area filled with a pattern, a solid colour or a gradient inside loops, as AutoCAD's <c>Hatch</c>. The usual way:
    /// add it to a block, <see cref="SetHatchPattern"/>, <see cref="Associative"/>, <see
    /// cref="AppendLoop(HatchLoopTypes, ObjectIdCollection)"/>, <see cref="EvaluateHatch"/>.
    /// </summary>
    public class Hatch : Entity
    {
        private static readonly string[] Gradients =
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

        // The scale, angle and doubling of a hatch with no lines to hold them (solid, or none yet): AutoCAD 2021 keeps them
        // for the pattern given next.
        private sealed class Held
        {
            internal double Scale = 1.0;
            internal double Angle;
            internal bool Double;
        }

        private static readonly ConditionalWeakTable<DxfHatch, Held> Kept = new ConditionalWeakTable<DxfHatch, Held>();

        /// <summary>Makes a hatch of no loops and no pattern, in no drawing.</summary>
        public Hatch()
            : base(new DxfHatch()) => _blank = true;

        internal Hatch(Database database, ulong handle)
            : base(database, handle) { }

        private DxfHatch Own => (DxfHatch)Dxf;

        private DxfDatabase Settings => Home?.Drawing ?? HostApplicationServices.WorkingDatabase?.Drawing;

        /// <summary>Gets the name of the pattern: "ANSI31", "SOLID", "_U" for lines of the user's, empty before one is set.</summary>
        public string PatternName => Unnamed ? string.Empty : Own.PatternName;

        /// <summary>Gets where the pattern comes from; UserDefined before one is set and for a gradient.</summary>
        public HatchPatternType PatternType =>
            Unnamed || Own.IsGradient ? HatchPatternType.UserDefined : (HatchPatternType)Own.PatternType;

        // A new hatch of the library is a solid fill; AutoCAD 2021's names no pattern until it is given one.
        private bool Unnamed => Home == null && _blank && Own.IsSolidFill && !Own.IsGradient;

        // True of a hatch made here and given no pattern yet; one of a drawing, or copied from a named one, is not.
        private bool _blank;

        private protected override DBObject AsCopied(DBObject copy)
        {
            if (copy is Hatch hatch)
            {
                hatch._blank = Unnamed;
            }

            return copy;
        }

        private bool Lineless => Own.IsSolidFill;

        /// <summary>Gets or sets the scale of the pattern, 1 at first; the spacing of the lines is the same number.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a scale of 0 or less.</exception>
        public double PatternScale
        {
            get =>
                Lineless ? Kept.GetOrCreateValue(Own).Scale
                : Own.PatternType == DxfHatchPatternType.UserDefined ? Own.PatternSpace
                : Own.PatternScale;
            set
            {
                Positive(value);
                Lines(
                    held => held.Scale = value,
                    h =>
                    {
                        if (h.PatternType == DxfHatchPatternType.UserDefined)
                        {
                            h.PatternSpace = value;
                        }
                        else
                        {
                            h.PatternScale = value;
                        }
                    }
                );
            }
        }

        /// <summary>Gets or sets the angle of the pattern, in radians.</summary>
        public double PatternAngle
        {
            get => Lineless ? Kept.GetOrCreateValue(Own).Angle : Own.PatternAngle;
            set => Lines(held => held.Angle = value, h => h.PatternAngle = value);
        }

        /// <summary>Gets or sets the spacing of the lines of a user's pattern: the same number as <see cref="PatternScale"/>.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a spacing of 0 or less.</exception>
        public double PatternSpace
        {
            get => PatternScale;
            set => PatternScale = value;
        }

        /// <summary>Gets or sets whether a user's pattern is drawn a second time at a right angle.</summary>
        public bool PatternDouble
        {
            get => Lineless ? Kept.GetOrCreateValue(Own).Double : Own.PatternDouble;
            set => Lines(held => held.Double = value, h => h.PatternDouble = value);
        }

        private void Lines(Action<Held> hold, Action<DxfHatch> write)
        {
            RequireWrite();

            if (Lineless)
            {
                hold(Kept.GetOrCreateValue(Own));
            }
            else
            {
                Change(write);
            }
        }

        /// <summary>
        /// Gets or sets how loops inside loops are filled: every other one, the outermost ring only, or all inside the outer
        /// loop.
        /// </summary>
        public HatchStyle HatchStyle
        {
            get => (HatchStyle)Own.HatchStyle;
            set => Change<DxfHatch>(h => h.HatchStyle = (DxfHatchStyle)value);
        }

        /// <summary>Gets or sets whether the hatch is a pattern or a gradient.</summary>
        public HatchObjectType HatchObjectType
        {
            get => (HatchObjectType)Own.HatchObjectType;
            set =>
                Change<DxfHatch>(h =>
                {
                    bool was = h.IsGradient;
                    h.HatchObjectType = (DxfHatchObjectType)value;

                    // A pattern made a gradient takes AutoCAD 2021's red to blue.
                    if (!was && h.IsGradient)
                    {
                        h.SetGradientColors(
                            new[]
                            {
                                new DxfGradientColor(Color.FromRgb(255, 0, 0).ToDxf(), 0.0f),
                                new DxfGradientColor(Color.FromRgb(0, 0, 255).ToDxf(), 1.0f),
                            }
                        );
                    }
                });
        }

        /// <summary>Gets whether the hatch is a gradient.</summary>
        public virtual bool IsGradient => Own.IsGradient;

        /// <summary>Gets whether the hatch is a pattern or a fill, not a gradient.</summary>
        public virtual bool IsHatch => Own.IsHatch;

        /// <summary>Gets whether the hatch is filled solid.</summary>
        public bool IsSolidFill => !Unnamed && Own.IsSolidFill;

        /// <summary>Gets or sets the height of the hatch's plane above the origin, along its normal.</summary>
        public double Elevation
        {
            get => Own.Elevation;
            set => Change<DxfHatch>(h => h.Elevation = value);
        }

        /// <summary>Gets or sets the normal of the hatch's plane.</summary>
        public Vector3d Normal
        {
            get => Wrapping.From(Own.Normal);
            set
            {
                if (value.Length >= 1e-5)
                {
                    Change<DxfHatch>(h => h.Normal = Wrapping.To(value.GetNormal()));
                }
            }
        }

        /// <summary>
        /// Gets or sets the point the pattern is laid from, (0, 0) at first. Set it before the pattern: the lines already laid
        /// stay where they are, as in AutoCAD 2021.
        /// </summary>
        public Point2d Origin
        {
            get =>
                CadHatchOrigin.TryReadOriginXData(Own, out GeoPoint2 origin)
                    ? Point2d.From(origin)
                    : new Point2d(0.0, 0.0);
            set => Change<DxfHatch>(h => CadHatchOrigin.WriteOriginXData(h, value.ToGeo()));
        }

        /// <summary>Gets or sets the colour behind the pattern; None at first.</summary>
        public Color BackgroundColor
        {
            get => Color.Of(Own.BackgroundColor);
            set
            {
                DxfColor color = (value ?? throw new NullReferenceException()).ToDxf();
                Change<DxfHatch>(h => h.BackgroundColor = color);
            }
        }

        /// <summary>
        /// Gets the filled area, holes taken away as <see cref="HatchStyle"/> says: a box 100 by 100 with a box 20 by 20
        /// inside has 9600.
        /// </summary>
        /// <exception cref="Runtime.Exception">eNotApplicable where no loop is flagged External.</exception>
        public double Area
        {
            get
            {
                DxfHatch hatch = Own;

                if (
                    !Enumerable
                        .Range(0, hatch.NumberOfLoops)
                        .Any(i => (hatch.LoopTypeAt(i) & DxfHatchLoopTypes.External) != 0)
                )
                {
                    throw new Exception(ErrorStatus.NotApplicable);
                }

                double area = 0.0;
                Refusals.Run(() => area = hatch.Area);
                return area;
            }
        }

        /// <summary>Gets the number of loops.</summary>
        public int NumberOfLoops => Own.NumberOfLoops;

        /// <summary>Gets the number of lines of the pattern's definition: 1 for ANSI31.</summary>
        public int NumberOfPatternDefinitions => Own.NumberOfPatternDefinitions;

        /// <summary>Gets the number of lines the pattern draws inside the loops.</summary>
        public int NumberOfHatchLines => Own.NumberOfHatchLines;

        /// <summary>Gets or sets whether the hatch follows the objects its loops were made of.</summary>
        public bool Associative
        {
            get => Own.Associative;
            set => Change<DxfHatch>(h => h.Associative = value);
        }

        /// <summary>
        /// Gives the hatch a pattern: a predefined one by its name ("ANSI31", "SOLID"), one of the user's ("_U"), or one of a
        /// file the drawing's support folders have. A null name is the user's.
        /// </summary>
        /// <param name="patternType">Where the pattern comes from.</param>
        /// <param name="patternName">Its name.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for a name that is found nowhere, eNotApplicable for a gradient.
        /// </exception>
        public void SetHatchPattern(HatchPatternType patternType, string patternName)
        {
            RequireWrite();

            if (Own.IsGradient)
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            if (patternName == null)
            {
                patternType = HatchPatternType.UserDefined;
                patternName = "_U";
            }

            string name = patternName.Trim().ToUpperInvariant();
            bool user = patternType == HatchPatternType.UserDefined;
            bool solid = !user && name == "SOLID";

            if (name.Length == 0 || (user && name != "_U" && name != "_USER"))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            DxfDatabase settings = Settings;
            CadHatchPattern built =
                user || solid
                    ? null
                    : CadPatternFile.InUnitsOf(CadPatternFile.FindBuiltIn(name), settings ?? new DxfDatabase("AC1032"));

            if (!user && !solid && built == null && settings?.PatternSearchPath is not { Length: > 0 })
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Point2d origin = Origin;
            double scale = PatternScale;
            double angle = PatternAngle;
            bool twice = PatternDouble;
            Change<DxfHatch>(h =>
            {
                h.SetHatchPattern((DxfHatchPatternType)patternType, user ? "_U" : name);
                Held held = Kept.GetOrCreateValue(h);
                (held.Scale, held.Angle, held.Double) = (scale, angle, twice);

                if (solid)
                {
                    return;
                }

                // Each write makes the record anew: only what differs is written.
                if (h.PatternAngle != angle)
                {
                    h.PatternAngle = angle;
                }

                if (h.PatternDouble != twice)
                {
                    h.PatternDouble = twice;
                }

                if (user)
                {
                    h.PatternSpace = scale;
                    return;
                }

                if (h.PatternScale != scale)
                {
                    h.PatternScale = scale;
                }

                if (built != null)
                {
                    h.SetPatternDefinitions(
                        built.Place(h.PatternAngle * 180.0 / Math.PI, h.PatternScale, origin.X, origin.Y)
                    );
                }
            });
            _blank = false;
        }

        /// <summary>Gets the box of the loops.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a hatch of no loops.</exception>
        public override Extents3d GeometricExtents =>
            Asked(() => Own.NumberOfLoops == 0 ? throw new Exception(ErrorStatus.InvalidInput) : base.GeometricExtents);

        /// <summary>Gets a line of the pattern's definition.</summary>
        /// <param name="index">From 0.</param>
        /// <returns>Its angle, base point, offset and dashes.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput past the last.</exception>
        public PatternDefinition GetPatternDefinitionAt(int index)
        {
            if (index < 0 || index >= Own.NumberOfPatternDefinitions)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            DxfPatternDefinition line = Own.GetPatternDefinitionAt(index);
            var dashes = new DoubleCollection();

            foreach (double dash in line.GetDashes())
            {
                dashes.Add(dash);
            }

            return new PatternDefinition(
                line.Angle,
                new Point2d(line.BaseX, line.BaseY),
                new Point2d(line.OffsetX, line.OffsetY),
                dashes
            );
        }

        /// <summary>
        /// Works the lines of the pattern out from the loops. Give the loops and the pattern first; an associative hatch's
        /// loops stay as they are.
        /// </summary>
        /// <param name="underEstimateNumLines">Kept as AutoCAD has it.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for a hatch of no loops in no drawing, eAmbiguousOutput for one in a drawing.
        /// </exception>
        public void EvaluateHatch(bool underEstimateNumLines)
        {
            if (Own.NumberOfLoops == 0)
            {
                throw new Exception(Home == null ? ErrorStatus.InvalidInput : ErrorStatus.AmbiguousOutput);
            }

            // AutoCAD 2021 works the lines out of a hatch open for read too: nothing of the drawing is written.
            DxfHatch hatch = Own;
            Refusals.Run(() => hatch.EvaluateHatch(underEstimateNumLines));
        }

        /// <summary>Gets a line of the pattern as it is drawn inside the loops.</summary>
        /// <param name="index">From 0.</param>
        /// <returns>The dash, from its start along its direction to its end.</returns>
        /// <exception cref="Runtime.Exception">eInvalidIndex past the last.</exception>
        public Line2d GetHatchLineDataAt(int index)
        {
            if (index < 0 || index >= Own.NumberOfHatchLines)
            {
                throw new Exception(ErrorStatus.InvalidIndex);
            }

            return From(Own.GetHatchLineDataAt(index));
        }

        /// <summary>Gets every line of the pattern as it is drawn.</summary>
        /// <returns>The dashes.</returns>
        public Line2dCollection GetHatchLinesData()
        {
            var lines = new Line2dCollection();

            foreach (GeoLine2 line in Own.GetHatchLinesData())
            {
                lines.Add(From(line));
            }

            return lines;
        }

        private static Line2d From(GeoLine2 line) =>
            new Line2d(Point2d.From(line.StartPoint), Point2d.From(line.EndPoint));

        /// <summary>Gets what is known of a loop: external, outermost, a polyline and the like; Default past the last.</summary>
        /// <param name="loopIndex">From 0.</param>
        /// <returns>The flags.</returns>
        public HatchLoopTypes LoopTypeAt(int loopIndex) =>
            loopIndex < 0 || loopIndex >= Own.NumberOfLoops
                ? HatchLoopTypes.Default
                : (HatchLoopTypes)Own.LoopTypeAt(loopIndex);

        /// <summary>Gets a loop: a polyline of vertices and bulges, or a list of edges in the hatch's plane.</summary>
        /// <param name="loopIndex">From 0.</param>
        /// <returns>The loop. An edge of part of an ellipse comes back as a spline.</returns>
        /// <exception cref="Runtime.Exception">eInvalidIndex past the last.</exception>
        public HatchLoop GetLoopAt(int loopIndex)
        {
            CheckLoop(loopIndex);
            DxfHatchLoop loop = null;
            Refusals.Run(() => loop = Own.GetLoopAt(loopIndex));
            return HatchEdges.From(loop, Matrix3d.WorldToPlane(Normal));
        }

        /// <summary>Adds a loop.</summary>
        /// <param name="hatchLoop">The loop; one of no edges adds nothing.</param>
        public void AppendLoop(HatchLoop hatchLoop) => InsertLoopAt(Own.NumberOfLoops, hatchLoop);

        /// <summary>
        /// Adds a loop made of entities: a circle, a closed polyline, spline or region alone, or curves that meet end to end.
        /// An associative hatch of a drawing follows them.
        /// </summary>
        /// <param name="loopType">What is known of the loop.</param>
        /// <param name="dbObjIds">The entities.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput where they close no loop.</exception>
        public void AppendLoop(HatchLoopTypes loopType, ObjectIdCollection dbObjIds) =>
            InsertLoopAt(Own.NumberOfLoops, loopType, dbObjIds);

        /// <summary>Adds a loop of a polyline.</summary>
        /// <param name="loopType">What is known of the loop.</param>
        /// <param name="vertexCollection">Its vertices in the hatch's plane.</param>
        /// <param name="bulgeCollection">The bulge of the segment from each; missing ones are 0.</param>
        public void AppendLoop(
            HatchLoopTypes loopType,
            Point2dCollection vertexCollection,
            DoubleCollection bulgeCollection
        )
        {
            ArgumentNullException.ThrowIfNull(vertexCollection);
            var points = new List<GeoPoint2>();
            var bulges = new List<double>();

            for (int i = 0; i < vertexCollection.Count; i++)
            {
                points.Add(vertexCollection[i].ToGeo());
                bulges.Add(bulgeCollection != null && i < bulgeCollection.Count ? bulgeCollection[i] : 0.0);
            }

            Change<DxfHatch>(h => h.AppendLoop((DxfHatchLoopTypes)loopType, points, bulges));
        }

        /// <summary>Adds a loop of edges given as curves of the hatch's plane.</summary>
        /// <param name="loopType">What is known of the loop.</param>
        /// <param name="edgePtrCollection">The edges.</param>
        /// <param name="edgeTypeCollection">The <see cref="HatchEdgeType"/> of each; the curves say it themselves.</param>
        public void AppendLoop(
            HatchLoopTypes loopType,
            Curve2dCollection edgePtrCollection,
            IntegerCollection edgeTypeCollection
        )
        {
            ArgumentNullException.ThrowIfNull(edgePtrCollection);
            var loop = new HatchLoop(loopType & ~HatchLoopTypes.Polyline);

            foreach (Curve2d edge in edgePtrCollection)
            {
                loop.Curves.Add(edge);
            }

            AppendLoop(loop);
        }

        /// <summary>Puts a loop in before another; past the last adds it at the end.</summary>
        /// <param name="loopIndex">From 0.</param>
        /// <param name="hatchLoop">The loop; one of no edges adds nothing.</param>
        public void InsertLoopAt(int loopIndex, HatchLoop hatchLoop)
        {
            ArgumentNullException.ThrowIfNull(hatchLoop);
            int at = Place(loopIndex);
            DxfHatchLoop made = HatchEdges.To(hatchLoop, Matrix3d.PlaneToWorld(Normal), Elevation);

            if (made != null)
            {
                Change<DxfHatch>(h => h.InsertLoopAt(at, made));
            }
        }

        /// <summary>Puts a loop of entities in before another.</summary>
        /// <param name="loopIndex">From 0.</param>
        /// <param name="loopType">What is known of the loop.</param>
        /// <param name="dbObjIds">The entities.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput where they close no loop.</exception>
        public void InsertLoopAt(int loopIndex, HatchLoopTypes loopType, ObjectIdCollection dbObjIds)
        {
            ArgumentNullException.ThrowIfNull(dbObjIds);
            RequireWrite();
            int at = Place(loopIndex);
            var entities = new List<DxfEntity>();

            foreach (ObjectId id in dbObjIds)
            {
                entities.Add(Bounding(id));
            }

            List<DxfHatchLoop> loops = null;
            Refusals.Run(() => loops = HatchEdges.Of((DxfHatchLoopTypes)loopType, entities));
            bool follows = Home != null && Own.Associative;

            Change<DxfHatch>(h =>
            {
                var followed = new List<IReadOnlyList<DxfEntity>>();

                for (int i = 0; follows && i < h.NumberOfLoops; i++)
                {
                    followed.Add(h.GetAssociatedObjectsAt(i).ToList());
                }

                for (int i = 0; i < loops.Count; i++)
                {
                    h.InsertLoopAt(at + i, loops[i]);

                    if (follows)
                    {
                        followed.Insert(at + i, entities);
                    }
                }

                if (follows)
                {
                    // The reactors they are given are taken back by U with the rest.
                    foreach (DxfEntity entity in entities)
                    {
                        Home.Changing(entity);
                    }

                    h.SetAssociatedObjects(followed);
                }
            });
        }

        /// <summary>Takes a loop out.</summary>
        /// <param name="loopIndex">From 0.</param>
        /// <exception cref="Runtime.Exception">eInvalidIndex past the last.</exception>
        public void RemoveLoopAt(int loopIndex)
        {
            CheckLoop(loopIndex);
            Change<DxfHatch>(h => h.RemoveLoopAt(loopIndex));
        }

        /// <summary>Gets the objects the hatch follows.</summary>
        /// <returns>Their ids, none for a hatch in no drawing.</returns>
        public ObjectIdCollection GetAssociatedObjectIds() => Ids(Home == null ? null : Own.GetAssociatedObjects());

        /// <summary>Gets the objects a loop follows.</summary>
        /// <param name="loopIndex">From 0.</param>
        /// <returns>Their ids.</returns>
        /// <exception cref="Runtime.Exception">eInvalidIndex past the last.</exception>
        public ObjectIdCollection GetAssociatedObjectIdsAt(int loopIndex)
        {
            CheckLoop(loopIndex);
            return Ids(Home == null ? null : Own.GetAssociatedObjectsAt(loopIndex));
        }

        /// <summary>Has the hatch follow no objects.</summary>
        public void RemoveAssociatedObjectIds() => Change<DxfHatch>(h => h.RemoveAssociatedObjects());

        /// <summary>Gets or sets the angle of the gradient, in radians.</summary>
        public double GradientAngle
        {
            get => Own.GradientAngle;
            set => Gradient(h => h.GradientAngle = value);
        }

        /// <summary>Gets or sets how far the gradient is moved from the middle, 0 to 1.</summary>
        public float GradientShift
        {
            get => Own.GradientShift;
            set => Gradient(h => h.GradientShift = Share(value));
        }

        /// <summary>Gets or sets the shade or tint of a gradient of one colour, 0 to 1.</summary>
        public float ShadeTintValue
        {
            get => Own.ShadeTintValue;
            set => Gradient(h => h.ShadeTintValue = Share(value));
        }

        /// <summary>Gets or sets whether the gradient goes from one colour to its own shade.</summary>
        public bool GradientOneColorMode
        {
            get => Own.GradientOneColorMode;
            set => Gradient(h => h.GradientOneColorMode = value);
        }

        /// <summary>Gets the name of the gradient: "LINEAR", "SPHERICAL" and the like; empty for none.</summary>
        public string GradientName => Own.GradientName;

        /// <summary>Gets whether the gradient is one of the built-in ones.</summary>
        public GradientPatternType GradientType => (GradientPatternType)Own.GradientType;

        /// <summary>Gives a gradient hatch its gradient; a pattern hatch is left as it is.</summary>
        /// <param name="gradientType">PreDefinedGradient.</param>
        /// <param name="gradientName">The name, "LINEAR" and the like.</param>
        /// <exception cref="Runtime.Exception">
        /// eNullHandle for a name there is no gradient of, eNotImplementedYet for a gradient of the user's.
        /// </exception>
        public void SetGradient(GradientPatternType gradientType, string gradientName)
        {
            if (gradientType != GradientPatternType.PreDefinedGradient)
            {
                throw new Exception(ErrorStatus.NotImplementedYet);
            }

            if (!Gradients.Contains(gradientName?.Trim().ToUpperInvariant()))
            {
                throw new Exception(ErrorStatus.NullHandle);
            }

            Gradient(h => h.SetGradient((DxfGradientPatternType)gradientType, gradientName.Trim().ToUpperInvariant()));
        }

        /// <summary>Gets the colours of the gradient and where each stands.</summary>
        /// <returns>The colour and its shade for a gradient of one colour; none for a pattern.</returns>
        public GradientColor[] GetGradientColors()
        {
            List<GradientColor> colors = Own.GetGradientColors()
                .Select(c => new GradientColor(Color.Of(c.Color), c.Value))
                .ToList();

            if (colors.Count == 1)
            {
                colors.Add(new GradientColor(EvaluateGradientColorAt(1.0f), 1.0f));
            }

            return colors.ToArray();
        }

        /// <summary>Gives a gradient hatch its two colours.</summary>
        /// <param name="value">The colours, at 0 and at 1.</param>
        public void SetGradientColors(GradientColor[] value)
        {
            ArgumentNullException.ThrowIfNull(value);

            if (value.Length != 2)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            DxfGradientColor[] colors = value
                .Select(c => new DxfGradientColor(c.get_Color().ToDxf(), c.get_Value()))
                .ToArray();
            Gradient(h => h.SetGradientColors(colors));
        }

        /// <summary>Gets the colour of the gradient at a place between its colours.</summary>
        /// <param name="value">0 to 1.</param>
        /// <returns>The colour.</returns>
        public Color EvaluateGradientColorAt(float value)
        {
            DxfColor color = default;
            Refusals.Run(() => color = Own.EvaluateGradientColorAt(value));
            return Color.Of(color);
        }

        // AutoCAD 2021 takes what is set of a gradient on a pattern hatch and keeps nothing of it.
        private void Gradient(Action<DxfHatch> write)
        {
            RequireWrite();

            if (Own.HatchObjectType == DxfHatchObjectType.GradientObject)
            {
                Change(write);
            }
        }

        private static float Share(float value) =>
            value >= 0.0f && value <= 1.0f ? value : throw new Exception(ErrorStatus.InvalidInput);

        private static void Positive(double value)
        {
            if (!(value > 0.0))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        private void CheckLoop(int index)
        {
            if (index < 0 || index >= Own.NumberOfLoops)
            {
                throw new Exception(ErrorStatus.InvalidIndex);
            }
        }

        private int Place(int index) =>
            index < 0 ? throw new Exception(ErrorStatus.InvalidIndex) : Math.Min(index, Own.NumberOfLoops);

        private DxfEntity Bounding(ObjectId id)
        {
            if (id.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            if (Home != null && !ReferenceEquals(id.Database, Home))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }

            if (id.IsErased)
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            return id.Database.Find(id.Number) as DxfEntity ?? throw new Exception(ErrorStatus.InvalidInput);
        }

        private ObjectIdCollection Ids(IReadOnlyList<DxfEntity> entities)
        {
            var ids = new ObjectIdCollection();

            foreach (DxfEntity entity in entities ?? Array.Empty<DxfEntity>())
            {
                ids.Add(Home.IdOf(entity));
            }

            return ids;
        }
    }

    /// <summary>A loop of a hatch: a polyline, or edges of a plane, as AutoCAD's <c>HatchLoop</c>.</summary>
    public sealed class HatchLoop
    {
        /// <summary>Makes a loop of nothing: a polyline where the type says <see cref="HatchLoopTypes.Polyline"/>.</summary>
        /// <param name="loopType">What is known of the loop.</param>
        public HatchLoop(HatchLoopTypes loopType)
        {
            LoopType = loopType;

            if (IsPolyline)
            {
                Polyline = new BulgeVertexCollection();
            }
            else
            {
                Curves = new Curve2dCollection();
            }
        }

        /// <summary>Gets what is known of the loop.</summary>
        public HatchLoopTypes LoopType { get; }

        /// <summary>Gets whether the loop is a polyline.</summary>
        public bool IsPolyline => (LoopType & HatchLoopTypes.Polyline) != 0;

        /// <summary>Gets the edges; null for a polyline.</summary>
        public Curve2dCollection Curves { get; }

        /// <summary>Gets the vertices and bulges; null for a loop of edges.</summary>
        public BulgeVertexCollection Polyline { get; }
    }

    /// <summary>One line of a hatch pattern's definition, as AutoCAD's <c>PatternDefinition</c>.</summary>
    public struct PatternDefinition
    {
        private readonly DoubleCollection _dashes;

        /// <summary>Makes a line of a pattern.</summary>
        /// <param name="patternAngle">Its angle, in radians.</param>
        /// <param name="basePoint">The point it runs through.</param>
        /// <param name="offsetVector">From one line to the next.</param>
        /// <param name="dashOffsets">The dashes, a gap below 0; none is a whole line.</param>
        public PatternDefinition(
            double patternAngle,
            Point2d basePoint,
            Point2d offsetVector,
            DoubleCollection dashOffsets
        )
        {
            Angle = patternAngle;
            BaseX = basePoint.X;
            BaseY = basePoint.Y;
            OffsetX = offsetVector.X;
            OffsetY = offsetVector.Y;
            _dashes = dashOffsets;
        }

        /// <summary>Gets the angle, in radians.</summary>
        public double Angle { get; }

        /// <summary>Gets the X of the point the line runs through.</summary>
        public double BaseX { get; }

        /// <summary>Gets the Y of the point the line runs through.</summary>
        public double BaseY { get; }

        /// <summary>Gets the X from one line to the next.</summary>
        public double OffsetX { get; }

        /// <summary>Gets the Y from one line to the next.</summary>
        public double OffsetY { get; }

        /// <summary>Gets the dashes.</summary>
        /// <returns>The lengths, a gap below 0.</returns>
        public DoubleCollection GetDashes() => _dashes;
    }

    /// <summary>A colour of a gradient and where it stands, as AutoCAD's <c>GradientColor</c>.</summary>
    public struct GradientColor
    {
        private readonly Color _color;
        private readonly float _value;

        /// <summary>Makes a colour of a gradient.</summary>
        /// <param name="color">The colour.</param>
        /// <param name="value">Where it stands, 0 to 1.</param>
        public GradientColor(Color color, float value)
        {
            _color = color;
            _value = value;
        }

        /// <summary>Gets the colour.</summary>
        /// <returns>The colour.</returns>
        public Color get_Color() => _color;

        /// <summary>Gets where the colour stands.</summary>
        /// <returns>0 to 1.</returns>
        public float get_Value() => _value;
    }
}
