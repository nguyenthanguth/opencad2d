using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The hatch commands, in AutoCAD's words: HATCH (points picked or objects selected, the settings by the window's dialog or
    /// typed), HATCHEDIT and BOUNDARY.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// HATCH: "Pick internal point or [Select objects/Undo/seTtings]:" until Enter, each point finding the area round it
        /// with its islands (<see cref="CadBoundaryFinder"/>); Select objects takes closed objects instead; seTtings shows the
        /// window's dialog, or asks the pattern typed. Enter makes one HATCH of every area, on the current layer unless the
        /// settings give another, in the document's <see cref="CadDocument.HatchSettings"/>, following its objects where the
        /// settings are associative (updating its loops when a boundary changes and dropping associativity when an outer
        /// boundary is erased, opened, or the hatch is transformed alone), one undo step. The hatch is drawn behind its boundary, or where -HATCH's DRaw order says, as AutoCAD's
        /// HPDRAWORDER of 3 does: it lies under the lowest object its loops are made of. A gap in the boundary is closed over
        /// where the settings' <see cref="CadHatchSettings.GapTolerance"/> reaches it. Select objects goes back to the point
        /// prompt, as AutoCAD's does; remove Boundaries and Origin, taken but not shown, are -HATCH's own questions, which the
        /// Hatch Creation tab starts; island detection, separate hatches, retained boundaries and the draw order are the ones
        /// -HATCH keeps. With HPDLGMODE 1 the window's Hatch dialog is shown first.
        /// </summary>
        private static IEnumerable<CadPrompt> Hatch(CadCommandContext c)
        {
            if (c.Session.RunsForLisp && !c.Session.InitDialogsRunning)
            {
                foreach (CadPrompt prompt in HatchClassic(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            foreach (CadPrompt prompt in HatchInteractive(c, false))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// Classic command-line HATCH used when invoked from AutoLISP <c>(command "_.HATCH" ...)</c>, matching AutoCAD 2021:
        /// asks pattern/scale/angle (or Solid / User defined / Gradient) via <see cref="HatchPropertiesTyped"/>, then
        /// "Select objects to define hatch boundary or &lt;direct hatch&gt;," -> "Select objects:" (empty Enter runs
        /// <see cref="HatchDrawBoundary"/>), and creates a non-associative hatch.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchClassic(CadCommandContext c)
        {
            CadHatchSettings settings = c.Document.HatchSettings.Clone();
            bool[] accepted = { true };

            foreach (CadPrompt prompt in HatchPropertiesTyped(c, settings, accepted))
            {
                yield return prompt;
            }

            if (!accepted[0])
            {
                yield break;
            }

            c.Document.HatchSettings = settings.Clone();
            var picks = new List<IReadOnlyList<CadBoundaryLoop>>();
            var run = new HatchRun();

            c.Write(CadTexts.Get("cmd.hatch.select-objects-to-define-hatch-boundary"));
            yield return CadPrompt.ForSelection();

            if (c.Input.Kind == CadInputKind.Selection && c.Input.Handles.Count > 0)
            {
                IReadOnlyList<CadBoundaryLoop> loops = LoopsOfSelected(c, out int passed);

                if (passed > 0)
                {
                    c.Write(
                        CadTexts.Plural(
                            "cmd.hatch.objects-are-not-closed-and-cannot",
                            passed,
                            passed.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        )
                    );
                }

                if (loops.Count > 0)
                {
                    picks.Add(loops);
                }
            }
            else if (
                c.Input.Kind == CadInputKind.None
                || (c.Input.Kind == CadInputKind.Selection && c.Input.Handles.Count == 0)
            )
            {
                foreach (CadPrompt prompt in HatchDrawBoundary(c, settings, run, picks))
                {
                    yield return prompt;
                }
            }

            if (picks.Count > 0)
            {
                CadHatchSettings classicSettings = settings.Clone();
                classicSettings.Associative = false;
                MakeHatches(
                    c,
                    picks,
                    classicSettings,
                    c.Remembered(HatchSeparateKey, 0.0) != 0.0,
                    false,
                    (int)c.Remembered(HatchOrderKey, 3.0),
                    run
                );
            }
        }

        private static IEnumerable<CadPrompt> HatchInteractive(CadCommandContext c, bool gradient)
        {
            var picks = new List<IReadOnlyList<CadBoundaryLoop>>();
            var run = new HatchRun();

            // The area last found under the cursor, kept while the cursor stays in it and the drawing is as it was, which the
            // display list (made anew on every patch or rebuild, even when the pick index updates in place) tells.
            IReadOnlyList<CadBoundaryLoop> region = null;
            DisplayList2 regionList = null;

            // The objects of the space as the moves of the cursor look at them, and what they were gathered for: the graph of the
            // drawing is traced once, however far the cursor goes over open space, while the drawing (its display list), the
            // view, the tolerance and HPGAPTOL stay as they were.
            CadBoundaryFinder.Scene scene = null;
            object sceneFor = null;

            CadBoundaryFinder.Scene SceneOf(DisplayList2 list)
            {
                DisplayBox? within = c.Session.WorkView?.VisibleBox;
                double gap = c.Document.HatchSettings.GapTolerance;
                double pixel = GapPixel(c);
                double climb = ClimbAllowed(c.Session);
                object key = (
                    list,
                    within?.MinX,
                    within?.MinY,
                    within?.MaxX,
                    within?.MaxY,
                    gap,
                    pixel,
                    climb,
                    c.Session.Tolerance
                );

                if (scene == null || !key.Equals(sceneFor))
                {
                    scene = CadBoundaryFinder.Scene.ForPoints(
                        c.Document,
                        c.Space,
                        c.Session.Tolerance,
                        within,
                        null,
                        gap,
                        pixel,
                        true,
                        climb
                    );
                    sceneFor = key;
                }

                return scene;
            }

            IEnumerable<DxfEntity> Previewed(CadInput input)
            {
                DisplayList2 list = c.Document.GetPickIndex(c.Space).List;

                if (region == null || !ReferenceEquals(list, regionList) || !Within(region, input.Point))
                {
                    regionList = list;
                    region = SceneOf(list).Find(input.Point);
                }

                if (region == null)
                {
                    return null;
                }

                CadHatchSettings settings = c.Document.HatchSettings;
                DxfHatch hatch = Current(c, new DxfHatch());
                string searched = c.Database.PatternSearchPath;
                var shown = new List<IReadOnlyList<CadBoundaryLoop>>(picks);

                if (!Specified(picks, region[0], c.Session.Tolerance))
                {
                    shown.Add(region);
                }

                try
                {
                    // From the origin and the angle the hatch made will be laid from: one hatch is made of all the areas, unless
                    // HPSEPARATE has each made of its own.
                    CadHatchSettings laid = InUcs(
                        c.Document,
                        WithOrigin(
                            settings,
                            c.Remembered(HatchSeparateKey, 0.0) != 0.0 ? region : KeptLoops(shown),
                            run.OriginOnce
                        ),
                        settings
                    );
                    laid.ApplyTo(hatch, c.Database, c.Document);

                    if (run.Carried != null && run.Carried.Matches(laid))
                    {
                        run.Carried.LayOn(hatch, laid.OriginX, laid.OriginY, c.Document);
                    }

                    TurnToUcs(c.Document, hatch, laid);
                }
                finally
                {
                    // The search path the settings set is the made hatch's to set, inside its undo step.
                    if (!string.Equals(c.Database.PatternSearchPath, searched, StringComparison.Ordinal))
                    {
                        c.Database.PatternSearchPath = searched;
                    }
                }

                AppendLoops(hatch, KeptLoops(shown));
                return new[] { hatch };
            }

            // HPDLGMODE 1 is the Hatch dialog first, as AutoCAD 2021 shows it; with no window to show it, none.
            if (c.Remembered(HatchDialogModeKey, 2.0) == 1.0)
            {
                foreach (CadPrompt prompt in HatchSettingsAsked(c, false))
                {
                    yield return prompt;
                }
            }

            while (true)
            {
                yield return (
                    gradient
                        ? CadPrompt
                            .ForPoint(HatchPointMessage, null, new[] { "Select objects", "remove Boundaries" })
                            .Hiding("Undo", "seTtings", "Origin", "Inherit properties") // not translated: keywords
                        : CadPrompt
                            .ForPoint(HatchPointMessage, null, new[] { "Select objects", "Undo", "seTtings" })
                            .Hiding("remove Boundaries", "Origin", "Inherit properties") // not translated: keywords
                ).Previewing(CadPreview.Making(c, Previewed));

                if (c.Input.IsPoint)
                {
                    c.Write(CadTexts.Get("cmd.hatch.analyzing-the-selected-data"));
                    c.Write(CadTexts.Get("cmd.hatch.analyzing-internal-islands"));
                    IReadOnlyList<CadBoundaryLoop> loops;

                    // Tracing the boundary of a large drawing takes long, and Esc stops it: nothing is written yet.
                    using (c.LongWork(CadTexts.Get("cmd.hatch.hatching")))
                    {
                        loops = CadBoundaryFinder.Find(
                            c.Document,
                            c.Space,
                            c.Input.Point,
                            c.Session.Tolerance,
                            c.Session.WorkView?.VisibleBox,
                            null,
                            c.Document.HatchSettings.GapTolerance,
                            GapPixel(c),
                            climb: ClimbAllowed(c.Session)
                        );
                    }

                    if (loops == null)
                    {
                        c.Write(CadTexts.Get("cmd.hatch.valid-hatch-boundary-not-found"));
                    }
                    else if (Specified(picks, loops[0], c.Session.Tolerance))
                    {
                        c.Write(CadTexts.Get("cmd.hatch.this-area-has-already-been-specified"));
                    }
                    else
                    {
                        // Island detection off (the Options panel's No island detection) keeps the outer loop alone.
                        picks.Add(
                            c.Remembered(HatchIslandsKey, 1.0) != 0.0 ? loops : loops.Where(l => l.Depth == 0).ToList()
                        );
                    }
                }
                else if (c.Input.Is("remove Boundaries"))
                {
                    foreach (CadPrompt prompt in HatchRemoveBoundaries(c, picks))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Origin"))
                {
                    // The Origin panel of the Hatch Creation tab: -HATCH's Origin, kept in the settings the hatch is made with.
                    foreach (CadPrompt prompt in HatchOrigin(c, c.Document.HatchSettings, run))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Inherit properties"))
                {
                    // The Match Properties of the Hatch Creation tab: the pattern, scale and angle of a hatch, and with HPINHERIT 1 its origin.
                    foreach (CadPrompt prompt in HatchInherit(c, run))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Undo"))
                {
                    if (picks.Count > 0)
                    {
                        picks.RemoveAt(picks.Count - 1);
                    }
                    else
                    {
                        c.Write(CadTexts.Get("cmd.common.nothing-to-undo"));
                    }
                }
                else if (c.Input.Is("seTtings"))
                {
                    foreach (CadPrompt prompt in HatchSettingsAsked(c))
                    {
                        yield return prompt;
                    }
                }
                else if (c.Input.Is("Select objects"))
                {
                    DropPickedTextIslands(picks);
                    yield return CadPrompt.ForSelection();
                    IReadOnlyList<CadBoundaryLoop> loops = LoopsOfSelected(c, out int passed);

                    if (passed > 0)
                    {
                        c.Write(
                            CadTexts.Plural(
                                "cmd.hatch.objects-are-not-closed-and-cannot",
                                passed,
                                passed.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            )
                        );
                    }

                    if (loops.Count > 0)
                    {
                        picks.Add(loops);
                    }
                }
                else
                {
                    break;
                }
            }

            if (picks.Count > 0)
            {
                // The Options panel's separate hatches, retained boundaries and draw order are the ones -HATCH keeps.
                MakeHatches(
                    c,
                    picks,
                    c.Document.HatchSettings,
                    c.Remembered(HatchSeparateKey, 0.0) != 0.0,
                    c.Remembered(HatchRetainKey, 0.0) != 0.0,
                    (int)c.Remembered(HatchOrderKey, 3.0),
                    run
                );
            }
        }

        /// <summary>
        /// "Select hatch object:" for a command that works on one hatch: the one object picked (a hatch selected before the command
        /// is taken instead, by <see cref="CadCommandContext.SelectOneFirst"/>), given to <paramref name="picked"/>; what is no
        /// hatch is refused in the words of the command, <paramref name="notAHatch"/>, and nothing is given.
        /// </summary>
        private static IEnumerable<CadPrompt> PickHatch(CadCommandContext c, string notAHatch, Action<DxfHatch> picked)
        {
            foreach (
                CadPrompt first in c.SelectOneFirst(
                    CadPrompt
                        .ForEntity(CadTexts.Get("cmd.hatch.select-hatch-object"))
                        .Expecting("Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon"),
                    e => e is DxfHatch
                )
            )
            {
                yield return first;
            }

            string handle = c.Input.Handles.FirstOrDefault();

            if (handle == null)
            {
                yield break;
            }

            if (c.Document.FindEntity(handle) is DxfHatch hatch)
            {
                picked(hatch);
            }
            else
            {
                c.Write(notAHatch);
            }
        }

        /// <summary>What Inherit Properties says of an object picked that is no hatch.</summary>
        private static readonly string NotAHatch = CadTexts.Get("cmd.hatch.selected-object-must-be-a-hatch");

        /// <summary>
        /// Inherit Properties, as the Hatch dialog's button and the tab's Match Properties run it: "Select hatch object:", then what
        /// the hatch picked is filled with taken for the hatches made next: its pattern, scale and angle, its lines' angle and
        /// spacing where the user made them, its gradient and the gradient's angle, or the solid fill alone, as
        /// <see cref="CadHatchSettings.Of"/> reads them (a pattern is taken from the presenter's own set or the support path, never
        /// from the file an earlier choice named, and a setting the kind of the hatch has no use for is left as it was). Told as
        /// AutoCAD tells it ("Inherited Properties: Name &lt;ANSI37&gt;, Scale &lt;2.0000&gt;, Angle &lt;45&gt;", the scale to 4 places as
        /// -HATCH's own scale prompt writes it, a factor and no length, the angle as AUPREC and AUNITS do). Where HPINHERIT is 1 the origin of the hatch picked is taken for this
        /// run's hatches; where 0 the origin an earlier inherit took is dropped (one the Origin option set stays) and the origin set is used. What is not a hatch is
        /// refused, and HATCH asks for a point again.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchInherit(CadCommandContext c, HatchRun run)
        {
            DxfHatch source = null;

            foreach (CadPrompt prompt in PickHatch(c, NotAHatch, hatch => source = hatch))
            {
                yield return prompt;
            }

            if (source == null)
            {
                yield break;
            }

            CadHatchSettings read = HatchSettingsOf(source, c.Document);
            CarriedPattern carried = CarriedOf(source, read, c.Document);

            if (carried != null && carried.IsEmpty)
            {
                c.Write(NoLinesToCarry(read.PatternName));
                yield break;
            }

            c.Document.HatchSettings = InheritedBy(c.Document.HatchSettings, read);
            run.Carried = carried;

            if (c.Remembered(HatchInheritKey, 0.0) != 0.0)
            {
                run.InheritOrigin(new GeoPoint2(read.OriginX, read.OriginY));
            }
            else if (run.OriginInherited)
            {
                // Only the origin an earlier inherit took is dropped; one the Origin option set stays.
                run.OriginOnce = null;
            }

            InheritedTold(c, read);
        }

        /// <summary>
        /// The pattern of a hatch picked for Inherit Properties that the presenter cannot lay from a file: a pattern that is not
        /// one of its own set (a custom pattern the drawing came with, or one of a file outside the support folders) is held by
        /// the lines of the hatch alone. Null where the pattern is laid by its name, as a built-in one is, or the hatch is no
        /// pattern; <see cref="CarriedPattern.IsEmpty"/> where the hatch holds no lines either.
        /// </summary>
        private static CarriedPattern CarriedOf(DxfHatch source, CadHatchSettings read, CadDocument document)
        {
            string name = (read.PatternName ?? string.Empty).Trim();

            if (read.Type != CadHatchType.Pattern || CadPatternFile.FindBuiltIn(name) != null)
            {
                return null;
            }

            return new CarriedPattern(source, read, document);
        }

        /// <summary>What Inherit Properties says of a pattern it can neither find nor copy: nothing is taken.</summary>
        private static string NoLinesToCarry(string name) =>
            CadTexts.Format("cmd.hatch.the-pattern-is-in-no-pattern", name);

        /// <summary>
        /// The lines of a hatch that hold a pattern the presenter has no file of, taken from it by Inherit Properties and laid on
        /// the hatches that take the pattern: the lines are kept as the source has them (its angle and scale), moved by what the
        /// origin of the hatch laid moves from the source's. The UCS turns them once, as it turns a pattern laid from a file:
        /// lines made with the UCS turned 45 degrees and carried under it run as the source's do, not 45 degrees further. Where
        /// the source's turn cannot be told (no file of the pattern), they are copied as they are.
        /// </summary>
        private sealed class CarriedPattern
        {
            private readonly List<DxfPatternDefinition> _lines = new List<DxfPatternDefinition>();
            private readonly DxfHatchPatternType _type;
            private readonly string _name;
            private readonly double _angle;
            private readonly double _scale;
            private readonly double _originX;
            private readonly double _originY;
            private readonly double? _turn;

            public CarriedPattern(DxfHatch source, CadHatchSettings read, CadDocument document)
            {
                // The turn of the UCS the source was made in is told where its pattern's file is found, and only there.
                _turn = CadHatchOrigin.TryTurnOf(source, CadHatchOrigin.PatternOf(source, document), out double turn)
                    ? turn
                    : (double?)null;

                // The lines of an annotative hatch are multiplied by 1 over the scale they are of (AutoCAD writes those of
                // CANNOSCALE; its default context's where they are of none):
                // taken back to the plain lines, they are multiplied again by whichever scale the hatch they go to is made at.
                double plain =
                    source.Annotative == DxfAnnotativeStates.True
                    && (source.PatternDefinitionsScale ?? CadProperties.DefaultContextScale(source))
                        is DxfAnnotationScale scale
                    && scale.Scale > 0.0
                        ? scale.Scale
                        : 1.0;

                for (int i = 0; i < source.NumberOfPatternDefinitions; i++)
                {
                    DxfPatternDefinition line = source.GetPatternDefinitionAt(i);
                    _lines.Add(
                        plain == 1.0
                            ? line
                            : new DxfPatternDefinition(
                                line.Angle,
                                line.BaseX * plain,
                                line.BaseY * plain,
                                line.OffsetX * plain,
                                line.OffsetY * plain,
                                line.GetDashes().Select(d => d * plain).ToArray()
                            )
                    );
                }

                _type = source.PatternType;
                _name = read.PatternName;
                _angle = read.Angle;
                _scale = read.Scale;
                _originX = read.OriginX;
                _originY = read.OriginY;
            }

            /// <summary>Gets whether the hatch the pattern is taken from holds no lines of it.</summary>
            public bool IsEmpty => _lines.Count == 0;

            /// <summary>
            /// Whether settings ask for this pattern as it was taken: of this name, angle and scale, which the lines kept are laid
            /// at; a pattern named again or turned or scaled since is laid by its name alone.
            /// </summary>
            public bool Matches(CadHatchSettings settings)
            {
                var tolerance = new Tolerance(1E-9, 1E-9, 1E-9);
                return settings.Type == CadHatchType.Pattern
                    && string.Equals(settings.PatternName, _name, StringComparison.OrdinalIgnoreCase)
                    && Math.Abs(settings.Angle - _angle) <= tolerance.EqualAngleRad * 180.0 / Math.PI
                    && Math.Abs(settings.Scale - _scale) <= tolerance.EqualPoint;
            }

            /// <summary>
            /// Gives a hatch the pattern's name and lines, laid from the origin (<paramref name="originX"/>, <paramref name="originY"/>)
            /// and without the turn of a UCS: the caller turns them to the UCS of <paramref name="document"/>.
            /// </summary>
            public void LayOn(DxfHatch hatch, double originX, double originY, CadDocument document)
            {
                hatch.SetHatchPattern(_type, _name.ToUpperInvariant());
                hatch.PatternAngle = _angle * Math.PI / 180.0;
                hatch.PatternScale = _scale;
                hatch.SetPatternDefinitions(_lines);
                CadHatchOrigin.TurnLines(
                    hatch,
                    -(_turn ?? document.Ucs.Working.Angle),
                    new GeoPoint2(_originX, _originY)
                );
                CadHatchOrigin.ShiftLines(hatch, originX - _originX, originY - _originY);
            }
        }

        /// <summary>
        /// What Inherit Properties makes of <paramref name="basis"/> given the settings of the hatch picked: the copy of the basis
        /// with the type of the source and what that kind of hatch holds taken from it (a pattern's name, scale and angle, the
        /// lines a user made, a gradient with its angle, or the solid fill alone), a setting the kind has no use for left as it
        /// was; the origin is not touched. The pattern file an earlier choice named is dropped, for the pattern is the source's.
        /// </summary>
        private static CadHatchSettings InheritedBy(CadHatchSettings basis, CadHatchSettings read)
        {
            CadHatchSettings settings = basis.Clone();
            settings.Type = read.Type;

            switch (read.Type)
            {
                case CadHatchType.Gradient:
                    settings.GradientName = read.GradientName;
                    settings.GradientAngle = read.GradientAngle;
                    settings.GradientCentered = read.GradientCentered;
                    settings.GradientOneColor = read.GradientOneColor;
                    settings.GradientTint = read.GradientTint;
                    settings.GradientColor1 = read.GradientColor1;
                    settings.GradientColor2 = read.GradientColor2;
                    break;
                case CadHatchType.Solid:
                    settings.SolidPatternName = read.SolidPatternName;
                    break;
                case CadHatchType.UserDefined:
                    settings.UserPatternName = read.UserPatternName;
                    settings.Angle = read.Angle;
                    settings.Spacing = read.Spacing;
                    settings.Double = read.Double;
                    break;
                default:
                    settings.PatternName = read.PatternName;
                    settings.PatternFile = null;
                    settings.Scale = read.Scale;
                    settings.Angle = read.Angle;
                    break;
            }

            return settings;
        }

        /// <summary>
        /// Tells what Inherit Properties took as AutoCAD tells it: "Inherited Properties: Name &lt;ANSI37&gt;, Scale &lt;2.0000&gt;,
        /// Angle &lt;45&gt;" for a pattern, the angle alone for any other kind.
        /// </summary>
        private static void InheritedTold(CadCommandContext c, CadHatchSettings read)
        {
            double angle = read.Type == CadHatchType.Gradient ? read.GradientAngle : read.Angle;
            string told = Counted(c, angle * Math.PI / 180.0);

            c.Write(
                read.Type == CadHatchType.Pattern
                    ? CadTexts.Format(
                        "cmd.hatch.inherited-properties-name-scale-angle",
                        read.PatternName,
                        Length(read.Scale),
                        told
                    )
                    : CadTexts.Format("cmd.hatch.inherited-properties-angle", told)
            );
        }

        /// <summary>
        /// The answer of the window's Hatch dialog closed by Click to set new origin; asked again, the point picked is its
        /// payload, or these words where none was.
        /// </summary>
        private static readonly string HatchOriginAnswer = CadTexts.Get("cmd.hatch.click-to-set-new-origin");

        /// <summary>
        /// The settings of HATCH: the window's dialog, closed and shown again around "Specify origin point:" for its Click to
        /// set new origin; with no window, the pattern and its scale and angle asked, unless <paramref name="typedWithNoWindow"/>
        /// is false (HPDLGMODE 1 shows the dialog at the start, and asks nothing where there is none).
        /// </summary>
        private static IEnumerable<CadPrompt> HatchSettingsAsked(CadCommandContext c, bool typedWithNoWindow = true)
        {
            CadUiRequestEventArgs asked = c.Session.Ask("HATCHSETTINGS", c.Document, null);

            // Click to set new origin closes the dialog: the point is asked and the dialog shown again with it, until it closes
            // otherwise. Esc at the point shows it again as it was.
            while (asked.Handled && asked.Answer == HatchOriginAnswer)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.hatch.specify-origin-point"));
                object picked = c.Input.IsPoint ? (object)c.Input.Point : null;
                asked = c.Session.Ask("HATCHSETTINGS", c.Document, picked ?? HatchOriginAnswer);
            }

            if (asked.Handled || !typedWithNoWindow)
            {
                yield break;
            }

            CadHatchSettings settings = c.Document.HatchSettings.Clone();

            foreach (CadPrompt prompt in HatchPropertiesTyped(c, settings))
            {
                yield return prompt;
            }

            c.Document.HatchSettings = settings;
        }

        /// <summary>
        /// The ? of -HATCH's pattern prompt as AutoCAD 2021 answers it: "Enter pattern(s) to list &lt;*&gt;:", then one line for
        /// each pattern that matches, SOLID first and the presenter's own set after it, the name padded to 16 characters, a
        /// dash and the description (<c>ANSI31          -  ANSI Iron, Brick, Stone masonry</c>). The answer is a list of names
        /// with wildcards, separated by commas, in either case.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchPatternsListed(CadCommandContext c)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.hatch.enter-pattern-s-to-list"), "*");
            string wanted = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().ToUpperInvariant() : "*";

            if (wanted.Length == 0)
            {
                wanted = "*";
            }

            bool Listed(string name) => Lisp.LispInterpreter.WildcardMatch(name.ToUpperInvariant(), wanted);

            if (Listed("SOLID"))
            {
                c.Write(CadTexts.Format("cmd.hatch.solid-fill", "SOLID".PadRight(16)));
            }

            foreach (CadHatchPattern pattern in CadPatternFile.BuiltIn)
            {
                if (Listed(pattern.Name))
                {
                    c.Write(pattern.Name.PadRight(16) + "-  " + pattern.Description);
                }
            }
        }

        /// <summary>
        /// The properties of a hatch asked as -HATCH asks them: "Enter a pattern name or [?/Solid/User defined/Gradient]", then
        /// for a pattern its scale and angle, for lines of the user's their angle, spacing and whether double, for a gradient its
        /// name; ? asks which patterns to list (<see cref="HatchPatternsListed"/>) and, where <paramref name="listEnds"/> is
        /// set (the Properties option of -HATCH), ends there with the settings as they were, back at the command's own prompt.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchPropertiesTyped(
            CadCommandContext c,
            CadHatchSettings settings,
            bool[] accepted = null,
            bool listEnds = false
        )
        {
            string offered =
                settings.Type == CadHatchType.Solid ? "Solid"
                : settings.Type == CadHatchType.UserDefined
                    ? (string.Equals(settings.UserPatternName, "_U", StringComparison.Ordinal) ? "_U" : "User defined") // not translated: a default the command takes as a keyword
                : settings.Type == CadHatchType.Gradient ? "Gradient"
                : settings.PatternName;

            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Get("cmd.hatch.enter-a-pattern-name-or"),
                    new[] { "?", "Solid", "User defined", "Gradient" },
                    offered
                );

                if (c.Input.Is("?"))
                {
                    foreach (CadPrompt prompt in HatchPatternsListed(c))
                    {
                        yield return prompt;
                    }

                    if (listEnds)
                    {
                        yield break;
                    }

                    continue;
                }

                if (c.Input.Kind == CadInputKind.Text)
                {
                    if (
                        !TryParseHatchPatternSpec(
                            c.Input.Text,
                            c.Document,
                            out CadHatchType parsedType,
                            out string parsedName,
                            out DxfHatchStyle? parsedStyle,
                            out bool badStyle
                        )
                    )
                    {
                        if (badStyle)
                        {
                            c.Write(CadTexts.Get("cmd.hatch.improper-hatch-style-must-be"));
                            c.Write(CadTexts.Format("cmd.hatch.n-normal-invert-in-odd-areas", new string(' ', 3)));
                            c.Write(CadTexts.Format("cmd.hatch.o-fill-outermost-areas", new string(' ', 3)));
                            c.Write(CadTexts.Format("cmd.hatch.i-fill-through-internal-structure", new string(' ', 3)));
                            continue;
                        }

                        c.Write(CadTexts.Get("cmd.hatch.pattern-file-not-found"));

                        if (accepted != null)
                        {
                            accepted[0] = false;
                        }

                        yield break;
                    }

                    if (parsedStyle.HasValue)
                    {
                        settings.IslandStyle = parsedStyle.Value;
                    }

                    if (parsedType == CadHatchType.Solid)
                    {
                        settings.Type = CadHatchType.Solid;
                        yield break;
                    }

                    if (parsedType == CadHatchType.UserDefined)
                    {
                        settings.Type = CadHatchType.UserDefined;
                        break;
                    }

                    settings.Type = CadHatchType.Pattern;
                    settings.PatternName = parsedName;
                    settings.PatternFile = null;
                    break;
                }

                break;
            }

            if (c.Input.Is("Solid"))
            {
                string raw = (c.Input.Typed ?? string.Empty).Trim();

                if (raw.Length > 0)
                {
                    settings.SolidPatternName = raw.StartsWith("_", StringComparison.Ordinal) ? "_SOLID" : "SOLID";
                }

                settings.Type = CadHatchType.Solid;
                yield break;
            }

            if (c.Input.Is("Gradient"))
            {
                settings.Type = CadHatchType.Gradient;

                while (true)
                {
                    yield return CadPrompt.ForKeywordOrText(
                        CadTexts.Get("cmd.hatch.enter-a-gradient-name-or"),
                        new[] { "?", "Single color", "Two color" },
                        settings.GradientName
                    );

                    if (c.Input.Is("?"))
                    {
                        c.Write(string.Join(", ", CadHatchSettings.GradientNames) + ".");
                        continue;
                    }

                    if (c.Input.Is("Single color") || c.Input.Is("Two color"))
                    {
                        // Either goes back to the first prompt with the gradient as it was: its name and angle are not asked again.
                        bool one = c.Input.Is("Single color");
                        settings.GradientOneColor = one;

                        foreach (CadPrompt prompt in GradientColorsTyped(c, settings, one))
                        {
                            yield return prompt;
                        }

                        yield break;
                    }

                    if (c.Input.Kind == CadInputKind.Text)
                    {
                        string name = CadHatchSettings.GradientNames.FirstOrDefault(n =>
                            string.Equals(n, c.Input.Text.Trim(), StringComparison.OrdinalIgnoreCase)
                        );

                        if (name == null)
                        {
                            c.Write(
                                CadTexts.Format(
                                    "cmd.hatch.unknown-gradient",
                                    string.Join(", ", CadHatchSettings.GradientNames)
                                )
                            );
                            continue;
                        }

                        settings.GradientName = name;
                    }

                    break;
                }

                yield return CadPrompt.ForAngle(
                    CadTexts.Get("cmd.hatch.specify-an-angle-for-the-gradient"),
                    null,
                    null,
                    Counted(c, settings.GradientAngle * Math.PI / 180.0)
                );

                if (c.Input.Kind == CadInputKind.Number)
                {
                    settings.GradientAngle = c.Input.Number * 180.0 / Math.PI;
                }

                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.hatch.center-the-gradient"),
                    new[] { "Yes", "No" },
                    settings.GradientCentered ? "Yes" : "No"
                );

                if (c.Input.Is("Yes") || c.Input.Is("No"))
                {
                    settings.GradientCentered = c.Input.Is("Yes");
                }

                yield break;
            }

            if (c.Input.Is("User defined"))
            {
                string raw = (c.Input.Typed ?? string.Empty).Trim();

                if (raw.Length > 0)
                {
                    settings.UserPatternName = string.Equals(raw, "_U", StringComparison.OrdinalIgnoreCase)
                        ? "_U"
                        : "_USER";
                }

                settings.Type = CadHatchType.UserDefined;
            }

            if (settings.Type == CadHatchType.Pattern)
            {
                while (true)
                {
                    yield return CadPrompt.ForDistance(
                        CadTexts.Get("cmd.hatch.specify-a-scale-for-the-pattern"),
                        null,
                        null,
                        Length(settings.Scale)
                    );

                    if (c.Input.Kind == CadInputKind.Number && c.Input.Number <= 1E-9)
                    {
                        c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                        continue;
                    }

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        settings.Scale = c.Input.Number;
                    }

                    break;
                }
            }

            yield return CadPrompt.ForAngle(
                settings.Type == CadHatchType.UserDefined
                    ? CadTexts.Get("cmd.hatch.specify-angle-for-crosshatch-lines")
                    : CadTexts.Get("cmd.hatch.specify-an-angle-for-the-pattern"),
                null,
                null,
                Counted(c, settings.Angle * Math.PI / 180.0)
            );

            if (c.Input.Kind == CadInputKind.Number)
            {
                settings.Angle = c.Input.Number * 180.0 / Math.PI;
            }

            if (settings.Type != CadHatchType.UserDefined)
            {
                yield break;
            }

            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.hatch.specify-spacing-between-the-lines"),
                    null,
                    null,
                    Length(c, settings.Spacing)
                );

                if (c.Input.Kind == CadInputKind.Number && c.Input.Number <= 1E-9)
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    continue;
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    settings.Spacing = c.Input.Number;
                }

                break;
            }

            yield return CadPrompt
                .ForKeyword(
                    CadTexts.Get("cmd.hatch.double-hatch-area"),
                    new[] { "Yes", "No" },
                    settings.Double ? "Y" : "N"
                )
                .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

            if (c.Input.Is("Yes") || c.Input.Is("No"))
            {
                settings.Double = c.Input.Is("Yes");
            }
        }

        /// <summary>
        /// Appends one hatch of the loops to the current space inside an edit: given the settings, the loops, and the objects
        /// of the loops where the settings are associative. Gives the fault of the pattern where it is in no file.
        /// </summary>
        private static DxfHatch AppendHatch(
            CadCommandContext c,
            CadEditScope s,
            List<CadBoundaryLoop> loops,
            CadHatchSettings settings,
            GeoPoint2? onceOrigin,
            HatchRun run,
            IReadOnlyDictionary<CadBoundaryLoop, IReadOnlyList<DxfEntity>> retained,
            out string fault
        )
        {
            DxfHatch hatch = s.Append(c.Space, Current(c, new DxfHatch()));
            CadHatchSettings laid = InUcs(s.Document, WithOrigin(settings, loops, onceOrigin), settings);
            fault = laid.ApplyTo(hatch, s.Database, s.Document);

            if (run?.Carried != null && run.Carried.Matches(laid))
            {
                // The lines an Inherit Properties took from a hatch whose pattern is in no file; the fault says it has none.
                run.Carried.LayOn(hatch, laid.OriginX, laid.OriginY, s.Document);
                fault = null;
            }

            TurnToUcs(s.Document, hatch, laid);

            AppendLoops(hatch, loops, run);
            AppendSeeds(hatch, loops);

            // Made in the plane of the UCS, as AutoCAD makes it, whatever the height of the objects that close the area: the loops
            // were found on the floor and keep their coordinates in the plane, which moves up.
            hatch.Elevation = DrawingElevation(c);

            if (settings.Associative)
            {
                var objects = new List<IReadOnlyList<DxfEntity>>();

                foreach (CadBoundaryLoop loop in loops)
                {
                    // A loop drawn or retained under HPBOUNDRETAIN follows the retained boundary entity(ies), where present.
                    objects.Add(
                        retained != null
                        && retained.TryGetValue(loop, out IReadOnlyList<DxfEntity> kept)
                        && kept.Count > 0
                            ? kept
                            : loop.Sources.Select(h => s.Document.FindEntity(h)).Where(e => e != null).ToList()
                    );
                }

                hatch.SetAssociatedObjects(objects);
            }

            // An annotative hatch is made once its loops are in, as its context holds them.
            if (settings.Annotative)
            {
                string why = MakeAnnotative(s.Database, hatch);
                fault = fault ?? why;
            }

            return hatch;
        }

        /// <summary>
        /// The size of a pixel of the view in drawing units, which the gap tolerance is widened by as AutoCAD 2021 does; nought
        /// where there is no view, as in a test.
        /// </summary>
        private static double GapPixel(CadCommandContext c) =>
            c.Session.WorkView is CadView view && view.PixelsPerUnit > 0.0 ? 1.0 / view.PixelsPerUnit : 0.0;

        /// <summary>The closed polyline of a loop, its corners and the bulges of its edges, as BOUNDARY makes it, at <paramref name="elevation"/>.</summary>
        private static DxfPolyline LoopPolyline(CadBoundaryLoop loop, double elevation = 0.0)
        {
            var polyline = new DxfPolyline { Elevation = elevation };

            for (int i = 0; i < loop.Vertices.Count; i++)
            {
                polyline.AddVertexAt(i, loop.Vertices[i], loop.Bulges[i], 0.0, 0.0);
            }

            polyline.Closed = true;
            return polyline;
        }

        /// <summary>
        /// The loops of the picks a hatch is made of, all of each pick's: AutoCAD 2021 stores every loop whatever the island style
        /// is (three squares one in another, 91 3 at HPISLANDDETECTION 0, 1 and 2) and the style in group 75 decides which areas
        /// are filled.
        /// </summary>
        private static List<CadBoundaryLoop> KeptLoops(List<IReadOnlyList<CadBoundaryLoop>> picks)
        {
            var loops = new List<CadBoundaryLoop>();

            // The loops of the objects selected in the picks before, by what they are made of: AutoCAD 2021 takes an object
            // selected twice once. The loops of one pick are all kept, the open lines of a block reference among them.
            var selected = new Dictionary<string, List<CadBoundaryLoop>>(StringComparer.OrdinalIgnoreCase);

            foreach (IReadOnlyList<CadBoundaryLoop> pick in picks)
            {
                var fresh = new List<KeyValuePair<string, CadBoundaryLoop>>();

                foreach (CadBoundaryLoop loop in pick)
                {
                    if (loop.Selected && !loop.IsTextbox && loop.Sources.Count > 0)
                    {
                        string sources = string.Join(
                            ",",
                            loop.Sources.OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                        );

                        if (
                            selected.TryGetValue(sources, out List<CadBoundaryLoop> before)
                            && before.Exists(k =>
                                k.Outline.Count == loop.Outline.Count
                                && Copies(k, loop, Tolerance.Default.EqualPoint)
                                && Copies(loop, k, Tolerance.Default.EqualPoint)
                            )
                        )
                        {
                            continue;
                        }

                        fresh.Add(new KeyValuePair<string, CadBoundaryLoop>(sources, loop));
                    }

                    loops.Add(loop);
                }

                foreach (KeyValuePair<string, CadBoundaryLoop> one in fresh)
                {
                    if (!selected.TryGetValue(one.Key, out List<CadBoundaryLoop> kept))
                    {
                        selected.Add(one.Key, kept = new List<CadBoundaryLoop>());
                    }

                    kept.Add(one.Value);
                }
            }

            return loops;
        }

        /// <summary>Adds boundary loops to a hatch without a draw-boundary run.</summary>
        internal static void AppendLoops(DxfHatch hatch, List<CadBoundaryLoop> loops) =>
            AppendLoops(hatch, loops, null);

        /// <summary>
        /// Adds the loops to a hatch, flagged as AutoCAD 2021 flags them: External for the outer loop of each pick, Outermost for
        /// one inside it, none for one inside that, with <see cref="DxfHatchLoopTypes.Derived"/> (and DXF group 47 pixel size)
        /// on loops derived by picking an internal point. A closed object selected is stored as its edges, as AutoCAD stores it:
        /// lines for the straight sides, arcs for the bulged ones, from the first vertex and the way the polyline runs, a circle
        /// as one arc round; a loop found round a point keeps its polyline (or exact analytic edges when ellipses/splines take
        /// part). A loop left open by draW boundary (those of <paramref name="run"/>) is a loop of edges flagged NotClosed, not
        /// closed across.
        /// </summary>
        private static void AppendLoops(DxfHatch hatch, List<CadBoundaryLoop> loops, HatchRun run)
        {
            bool anyDerived;

            if (hatch.Elevation == 0.0)
            {
                anyDerived = AppendLoopsOnFloor(hatch, loops, run);
            }
            else
            {
                // The loops are found on the floor, and a hatch refuses shapes out of its plane: they are made on a hatch of the
                // same normal at nought and move up with its plane, as the plane of this one stands, each keeping its edges.
                var floor = new DxfHatch { Normal = hatch.Normal };
                anyDerived = AppendLoopsOnFloor(floor, loops, run);
                floor.Elevation = hatch.Elevation;

                for (int i = 0; i < floor.NumberOfLoops; i++)
                {
                    hatch.AppendLoop(floor.GetLoopAt(i));
                }
            }

            if (anyDerived)
            {
                EnsurePixelSizeGroup(hatch);
            }
        }

        private static bool AppendLoopsOnFloor(DxfHatch hatch, List<CadBoundaryLoop> loops, HatchRun run)
        {
            bool anyDerived = false;

            foreach (CadBoundaryLoop loop in loops)
            {
                bool isDrawn = run != null && run.Drawn.Contains(loop);
                bool isPicked = !loop.Selected && !loop.IsOpen && !loop.IsTextbox && !isDrawn && loop.Flags == null;
                DxfHatchLoopTypes type = loop.Flags
                    ?? (
                        (
                            loop.Depth == 0 ? DxfHatchLoopTypes.External
                            : loop.Depth == 1 ? DxfHatchLoopTypes.Outermost
                            : DxfHatchLoopTypes.Default
                        ) | (isPicked ? DxfHatchLoopTypes.Derived : DxfHatchLoopTypes.Default)
                    );

                if ((type & DxfHatchLoopTypes.Derived) != 0)
                {
                    anyDerived = true;
                }

                if (loop.IsOpen && loop.Edges != null)
                {
                    hatch.AppendLoop(CadHatchBoundaries.BuildEdgeLoop(type | DxfHatchLoopTypes.NotClosed, loop.Edges));
                    continue;
                }

                if ((isDrawn && run.Open.Contains(loop)) || loop.IsOpen)
                {
                    try
                    {
                        var corners = loop.Vertices.Select(v => new GeoPoint3(v.X, v.Y, 0.0)).ToList();
                        var up = new GeoVector3(0.0, 0.0, 1.0);
                        var chain = new GeoPolylineArc3(corners, loop.Bulges, loop.Bulges.Select(b => up));
                        hatch.AppendLoop(new DxfHatchLoop(type | DxfHatchLoopTypes.NotClosed, new object[] { chain }));
                    }
                    catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { }

                    continue;
                }

                if (loop.Edges != null && loop.Edges.Count > 0)
                {
                    hatch.AppendLoop(CadHatchBoundaries.BuildEdgeLoop(type, loop.Edges));
                }
                else if (loop.Curve != null)
                {
                    hatch.AppendLoop(new DxfHatchLoop(type, new[] { loop.Curve }));
                }
                else if (!loop.Selected || !AppendEdges(hatch, type, loop))
                {
                    hatch.AppendLoop(type, loop.Vertices, loop.Bulges);
                }
            }

            return anyDerived;
        }

        /// <summary>
        /// Ensures DXF group 47 (pixel size) is present in <c>AcDbHatch</c> right before group 98 (seed points), as
        /// AutoCAD 2021 requires whenever a hatch carries a <see cref="DxfHatchLoopTypes.Derived"/> boundary loop.
        /// </summary>
        private static void EnsurePixelSizeGroup(DxfHatch hatch)
        {
            int start = CadHatchOrigin.AcDbHatchStart(hatch, out DxfFile file, out IReadOnlyList<DxfTypedValue> groups);
            int insertAt = groups.Count;

            for (int i = start; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;

                if (code == 47)
                {
                    return;
                }

                if (code == 98 || code == 450 || code == 100 || code == 1001)
                {
                    insertAt = i;
                    break;
                }
            }

            var tail = new List<KeyValuePair<int, string>>(groups.Count - insertAt + 1)
            {
                new KeyValuePair<int, string>(47, "1.0"),
            };

            // ReplaceTail keeps the extended data where it is: given here too, each application would stand twice, and AutoCAD
            // refuses a DWG that holds it so.
            for (int i = insertAt; i < groups.Count && groups[i].TypeCode < 1000; i++)
            {
                tail.Add(new KeyValuePair<int, string>(groups[i].TypeCode, groups[i].Value));
            }

            file.ReplaceTail(hatch.Item, insertAt, tail);
        }

        /// <summary>
        /// Adds a loop of corners and bulges as its edges, in the world on the floor: one circle for the two half circles a circle
        /// selected is, else the loop's own sides in its order. False, and nothing added, where the corners make no sides a hatch
        /// takes (the loop is then kept as a polyline).
        /// </summary>
        private static bool AppendEdges(DxfHatch hatch, DxfHatchLoopTypes type, CadBoundaryLoop loop)
        {
            var up = new GeoVector3(0.0, 0.0, 1.0);
            var corners = loop.Vertices.Select(v => new GeoPoint3(v.X, v.Y, 0.0)).ToList();

            try
            {
                object edge =
                    corners.Count == 2 && Math.Abs(loop.Bulges[0] - 1.0) < 1E-9 && Math.Abs(loop.Bulges[1] - 1.0) < 1E-9
                        ? new GeoCircle3(
                            new GeoPoint3(
                                (corners[0].X + corners[1].X) / 2.0,
                                (corners[0].Y + corners[1].Y) / 2.0,
                                0.0
                            ),
                            up,
                            corners[0].DistanceTo(corners[1]) / 2.0
                        )
                        : (object)new GeoPolygonArc3(corners, loop.Bulges, loop.Bulges.Select(b => up));
                hatch.AppendLoop(new DxfHatchLoop(type, new[] { edge }));
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>
        /// Gives a hatch its seed points as AutoCAD 2021 does: the point picked once for each loop it found, and for objects
        /// selected one point at the origin; none for the loops draW boundary drew.
        /// </summary>
        private static void AppendSeeds(DxfHatch hatch, List<CadBoundaryLoop> loops)
        {
            int before = hatch.NumSeedPoints;

            foreach (CadBoundaryLoop loop in loops)
            {
                if (loop.Seed is GeoPoint2 seed)
                {
                    hatch.AppendSeedPoint(seed);
                }
            }

            if (hatch.NumSeedPoints == before && loops.Exists(l => l.Selected))
            {
                hatch.AppendSeedPoint(new GeoPoint2(0.0, 0.0));
            }
        }

        /// <summary>
        /// Whether a point lies in the area of loops HATCH found: inside the outer loop and in none of its islands, so that the
        /// same loops are found round it.
        /// </summary>
        private static bool Within(IReadOnlyList<CadBoundaryLoop> loops, GeoPoint2 point)
        {
            foreach (CadBoundaryLoop loop in loops)
            {
                if (loop.Depth == 0 ? !loop.Contains(point) : loop.Contains(point))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// HATCHEDIT: "Select hatch object:", then the window's dialog on its settings, or its pattern typed, applied as one undo
        /// step. A hatch whose owner allows it no change of its own (a section hatch of a model drawing) is refused before
        /// anything is asked, in the owner's words.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchEdit(CadCommandContext c)
        {
            DxfHatch hatch = null;

            foreach (
                CadPrompt first in PickHatch(c, CadTexts.Get("cmd.hatch.selected-object-is-not-a-hatch"), picked =>
                    hatch = picked
                )
            )
            {
                yield return first;
            }

            if (hatch == null)
            {
                yield break;
            }

            string handle = hatch.Handle;

            if (CadLayerEditor.IsLocked(c.Database, hatch.Layer))
            {
                c.Write(CadCommandContext.LockedLine(1));
                yield break;
            }

            var planned = new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Hatch") };

            if (!c.Document.EditGate.Allows(c.Document, hatch, planned[0], out string reason))
            {
                c.Write(reason ?? CadTexts.Format("cmd.hatch.the-hatch-may-not-be-changed", handle));
                yield break;
            }

            CadHatchSettings settings = HatchSettingsOf(hatch, c.Document);
            c.Document.HatchBeingEdited = settings;

            try
            {
                CadUiRequestEventArgs asked = c.Session.Ask("HATCHEDIT", c.Document);

                // Click to set new origin closes the dialog here as it does in HATCH: the point is asked and the dialog shown again.
                while (asked.Handled && asked.Answer == HatchOriginAnswer)
                {
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.hatch.specify-origin-point"));
                    object picked = c.Input.IsPoint ? (object)c.Input.Point : null;
                    asked = c.Session.Ask("HATCHEDIT", c.Document, picked ?? HatchOriginAnswer);
                }

                if (asked.Handled)
                {
                    settings = c.Document.HatchBeingEdited;
                }
                else
                {
                    foreach (CadPrompt prompt in HatchPropertiesTyped(c, settings))
                    {
                        yield return prompt;
                    }
                }
            }
            finally
            {
                c.Document.HatchBeingEdited = null;
            }

            if (settings == null)
            {
                yield break;
            }

            string fault = null;
            CadEditResult result = c.Apply(planned, s => fault = ApplyEditedSettings(s, handle, settings));

            if (fault != null)
            {
                c.Write(fault);
            }

            if (!result.Succeeded && result.Message != null)
            {
                c.Write(result.Message);
            }
        }

        /// <summary>
        /// The settings a new hatch is laid from in the current UCS: HPORIGIN, a point of the UCS, taken into the world where no
        /// run or boundary names the origin itself. With the world UCS the settings as given.
        /// </summary>
        private static CadHatchSettings InUcs(CadDocument document, CadHatchSettings laid, CadHatchSettings asked)
        {
            CadUcs ucs = document.Ucs.Working;

            if (ucs.IsWorld || !ReferenceEquals(laid, asked))
            {
                return laid;
            }

            CadHatchSettings own = laid.Clone();
            GeoPoint2 origin = ucs.ToWorld(new GeoPoint2(laid.OriginX, laid.OriginY));
            own.OriginX = origin.X;
            own.OriginY = origin.Y;
            return own;
        }

        /// <summary>
        /// Turns the lines just laid by the angle of the UCS about their origin, the pattern angle left relative to the UCS, as
        /// AutoCAD 2021 makes a hatch: ANSI31 at 0 with the UCS turned 45 degrees has its lines upright.
        /// </summary>
        private static void TurnToUcs(CadDocument document, DxfHatch hatch, CadHatchSettings laid) =>
            CadHatchOrigin.TurnLines(hatch, document.Ucs.Working.Angle, new GeoPoint2(laid.OriginX, laid.OriginY));

        /// <summary>
        /// Gives a hatch of the drawing the settings an edit of it ends with, inside the edit: an annotative hatch whose pattern is
        /// laid again is made plain first and annotative again after, at the scale of its space, its other scales given back, as
        /// the lines of its contexts are those of the pattern it had; a hatch that no longer follows its objects is let go of
        /// them. Gives the fault of the pattern where it is in no file. A caller that holds the lines of a pattern that is in no
        /// file passes <paramref name="layLines"/>, which lays them on the hatch as the pattern is laid, before the hatch is made
        /// annotative again so that its lines are scaled as the rest are; the pattern is then no fault.
        /// </summary>
        internal static string ApplyEditedSettings(
            CadEditScope s,
            string handle,
            CadHatchSettings settings,
            Action<DxfHatch> layLines = null
        )
        {
            var edited = (DxfHatch)s.Document.FindEntity(handle);
            bool annotative = edited.Annotative == DxfAnnotativeStates.True;
            bool patternChanged =
                layLines != null
                || !SamePattern(CadHatchSettings.Of(edited), settings, new Tolerance(1E-9, 1E-9, 1E-9));

            List<DxfAnnotationScale> held =
                annotative && patternChanged && settings.Annotative
                    ? edited.GetContexts().OfType<DxfAnnotationScale>().ToList()
                    : new List<DxfAnnotationScale>();
            DxfAnnotationScale standing = held.Count > 0 ? CadProperties.DefaultContextScale(edited) : null;

            // The settings lay plain lines: an annotative hatch whose pattern stands keeps its own, moved with the origin.
            List<DxfPatternDefinition> kept = null;
            GeoPoint2 keptFrom = default;

            if (annotative && !patternChanged && settings.Annotative && edited.NumberOfPatternDefinitions > 0)
            {
                kept = Enumerable
                    .Range(0, edited.NumberOfPatternDefinitions)
                    .Select(i => edited.GetPatternDefinitionAt(i))
                    .ToList();
                keptFrom = CadHatchOrigin.Of(edited, s.Document);
            }

            if (annotative && (patternChanged || !settings.Annotative))
            {
                edited.Annotative = DxfAnnotativeStates.False;
            }

            // Lines laid anew take the angle of the current UCS; an edit that leaves the pattern keeps the turn they have.
            double turn = patternChanged
                ? s.Document.Ucs.Working.Angle
                : CadHatchOrigin.TurnOf(edited, CadHatchOrigin.PatternOf(edited, s.Document));
            string fault = settings.ApplyTo(edited, s.Database, s.Document);

            if (layLines != null)
            {
                layLines(edited);
                fault =
                    fault == CadHatchSettings.PatternNotFound((settings.PatternName ?? string.Empty).Trim())
                        ? null
                        : fault;
            }

            if (kept == null)
            {
                CadHatchOrigin.TurnLines(edited, turn, new GeoPoint2(settings.OriginX, settings.OriginY));
            }
            else
            {
                edited.SetPatternDefinitions(kept);
                CadHatchOrigin.ShiftLines(edited, settings.OriginX - keptFrom.X, settings.OriginY - keptFrom.Y);
            }

            if (settings.Annotative && edited.Annotative != DxfAnnotativeStates.True)
            {
                // At the default scale it had, not at CANNOSCALE, which an edit does not give it, as AutoCAD 2021 edits it.
                string current = s.Database.Cannoscale;

                if (standing != null)
                {
                    s.Database.Cannoscale = standing.Name;
                }

                fault = fault ?? MakeAnnotative(s.Database, edited);

                if (standing != null)
                {
                    s.Database.Cannoscale = current;
                }

                foreach (DxfAnnotationScale scale in held)
                {
                    if (edited.Annotative == DxfAnnotativeStates.True && !edited.HasContext(scale))
                    {
                        edited.AddContext(scale);
                    }
                }
            }

            if (!settings.Associative && edited.Associative)
            {
                edited.Associative = false;
            }

            return fault;
        }

        /// <summary>Whether two sets of settings lay the same pattern: the type, the pattern and its angle, scale, spacing, double, and the gradient.</summary>
        private static bool SamePattern(CadHatchSettings a, CadHatchSettings b, Tolerance tolerance) =>
            a.Type == b.Type
            && string.Equals(a.PatternName, b.PatternName, StringComparison.OrdinalIgnoreCase)
            && Math.Abs(
                (a.Type == CadHatchType.Gradient ? a.GradientAngle : a.Angle)
                    - (b.Type == CadHatchType.Gradient ? b.GradientAngle : b.Angle)
            )
                <= tolerance.EqualAngleRad * 180.0 / Math.PI
            && Math.Abs(a.Scale - b.Scale) <= tolerance.EqualPoint
            && Math.Abs(a.Spacing - b.Spacing) <= tolerance.EqualPoint
            && a.Double == b.Double
            && a.IslandStyle == b.IslandStyle
            && string.Equals(a.GradientName, b.GradientName, StringComparison.OrdinalIgnoreCase)
            && a.GradientColor1.Equals(b.GradientColor1)
            && a.GradientColor2.Equals(b.GradientColor2)
            && a.GradientOneColor == b.GradientOneColor
            && Math.Abs(a.GradientTint - b.GradientTint) <= tolerance.EqualPoint
            && a.GradientCentered == b.GradientCentered;

        /// <summary>
        /// BOUNDARY: the Boundary Creation dialog (CadCommands.BoundaryDialog.cs), then "Pick internal point:" until Enter,
        /// each point's area and its islands made closed polylines on the current layer, "BOUNDARY created 2 polylines"; an area
        /// with an ellipse or a spline in it is refused, as AutoCAD refuses it (see <see cref="BoundaryPoints"/>). One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> Boundary(CadCommandContext c) => BoundaryDialog(c);
    }
}
