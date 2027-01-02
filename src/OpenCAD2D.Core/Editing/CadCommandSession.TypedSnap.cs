using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// A point typed after an object snap override (END, MID, CEN typed, or chosen from the Shift+right-click menu), which AutoCAD
    /// 2021 takes as a click: the objects within the aperture of the point are looked at, and the snap point of any of them
    /// nearest the point is the answer, or "No Endpoint found for specified point." and the prompt is asked again.
    /// </summary>
    public sealed partial class CadCommandSession
    {
        /// <summary>What a point typed after an override came to.</summary>
        private enum TypedSnapResult
        {
            /// <summary>The point is the answer, snapped or as typed.</summary>
            Point,

            /// <summary>The snap found nothing: the words are said and the prompt is asked again.</summary>
            Missing,

            /// <summary>INT or APP found one object and asks " and" for the second.</summary>
            Asking,
        }

        /// <summary>
        /// Gets or sets the object snap taken for the next point alone (the window sets it with its own override): a point typed
        /// at a prompt for a point, at "Select objects:", at a prompt for one object, at a corner of a window and at a point of
        /// a fence or a polygon is snapped to the snap point of the object under it, within <see cref="SnapAperture"/>, as
        /// AutoCAD 2021 snaps it, the point of an object found however far from the typed point it lies: with END, an aperture
        /// of 1.3 and a line from (0, 0) to (100, 0), 30,1 gives (0, 0) and 70,1 gives (100, 0), but 50,3 gives "No Endpoint
        /// found for specified point." and then the words of the prompt it was typed at ("Invalid point.", "*Invalid
        /// selection*" at "Select objects:", "Invalid window specification." at a corner, "Invalid response." at a fence), and
        /// the prompt is asked again. The override is for one point: it is cleared once a point is typed. ENDpoint, MIDpoint,
        /// CENter, QUAdrant, NODe, INSert, NEArest, PERpendicular, TANgent and GCEnter are taken; INTersection and APPint take
        /// the crossing of two objects under the point, or where one lies there ask " and" for the second, answered by a point
        /// on it, and with the objects not crossing say "No Intersection found for specified point."; EXTension and PARallel,
        /// which need the cursor to rest on an object, find nothing at a point typed. Where a snap has no name in AutoCAD's
        /// words (NEArest, TANgent, GCEnter, APPint, EXTension, PARallel) it says "No found for specified point." NONe leaves
        /// the point as typed. Null for none.
        /// </summary>
        public CadSnapModes? SnapOverride
        {
            get => _snapOverride;
            set
            {
                _snapOverride = value;
                CustomSnapOverride = null;
            }
        }

        private CadSnapModes? _snapOverride;

        /// <summary>
        /// Gets or sets the object snap of a plugin taken for the next point typed alone, as the window sets it with its own
        /// override when the snap's keyword is typed or chosen: the objects within <see cref="SnapAperture"/> of the point, and
        /// those inside the block references among them, are given to the snap, and the point it gives nearest the point typed
        /// is the answer, however far; none gives "No Circle top found for specified point." and then the words of the prompt,
        /// as the built-in snaps do. Setting <see cref="SnapOverride"/>, to anything, ends it, and so does the point typed.
        /// Null for none.
        /// </summary>
        internal Plugins.CadCustomSnap CustomSnapOverride { get; set; }

        /// <summary>
        /// Takes a word typed through <see cref="FeedTyped"/> before the prompt does, and says whether it did: the window sets it
        /// to take an object snap word, END or _END, as the override of the next point. Null for none (a session with no window).
        /// </summary>
        internal Func<string, bool> TypedWordTaker { get; set; }

        /// <summary>
        /// Feeds a word as the command line takes it: an object snap word, END or _END, is the override of the next point
        /// (<see cref="TypedWordTaker"/>, or the session's built-in snap words when no window attaches one), any other is
        /// <see cref="Feed(string)"/>'s. The command line, a plugin's macro, a routine's <c>command</c>, a script and
        /// Remote type their words through it.
        /// </summary>
        /// <param name="text">The word.</param>
        /// <returns>Whether it was taken.</returns>
        internal bool FeedTyped(string text) =>
            (TypedWordTaker != null ? TypedWordTaker(text) : TakeBuiltInSnapOverride(text)) || Feed(text);

        /// <summary>One built-in AutoCAD object snap definition, shared by Core, WPF and AutoLISP.</summary>
        internal readonly struct BuiltInSnapWord
        {
            public BuiltInSnapWord(
                CadSnapKind kind,
                CadSnapModes mode,
                string keyword,
                string word,
                string shortName,
                string altWord = null
            )
            {
                Kind = kind;
                Mode = mode;
                Keyword = keyword;
                Word = word;
                ShortName = shortName;
                AltWord = altWord;
            }

            public CadSnapKind Kind { get; }
            public CadSnapModes Mode { get; }
            public string Keyword { get; }
            public string Word { get; }
            public string ShortName { get; }
            public string AltWord { get; }
        }

        // Single source of truth for AutoCAD's 14 object snap modes in Drafting Settings tab order (shared by Core, WPF, and AutoLISP).
        internal static readonly BuiltInSnapWord[] BuiltInSnapWords =
        {
            new BuiltInSnapWord(CadSnapKind.Endpoint, CadSnapModes.Endpoint, "END", "ENDPOINT", "End"),
            new BuiltInSnapWord(CadSnapKind.Midpoint, CadSnapModes.Midpoint, "MID", "MIDPOINT", "Mid"),
            new BuiltInSnapWord(CadSnapKind.Center, CadSnapModes.Center, "CEN", "CENTER", "Cen"),
            new BuiltInSnapWord(CadSnapKind.GeometricCenter, CadSnapModes.GeometricCenter, "GCE", "GCENTER", "Gcen"),
            new BuiltInSnapWord(CadSnapKind.Node, CadSnapModes.Node, "NOD", "NODE", "Node"),
            new BuiltInSnapWord(CadSnapKind.Quadrant, CadSnapModes.Quadrant, "QUA", "QUADRANT", "Quad"),
            new BuiltInSnapWord(CadSnapKind.Intersection, CadSnapModes.Intersection, "INT", "INTERSECTION", "Int"),
            new BuiltInSnapWord(CadSnapKind.Extension, CadSnapModes.Extension, "EXT", "EXTENSION", "Ext"),
            new BuiltInSnapWord(CadSnapKind.Insertion, CadSnapModes.Insertion, "INS", "INSERTION", "Ins"),
            new BuiltInSnapWord(CadSnapKind.Perpendicular, CadSnapModes.Perpendicular, "PER", "PERPENDICULAR", "Perp"),
            new BuiltInSnapWord(CadSnapKind.Tangent, CadSnapModes.Tangent, "TAN", "TANGENT", "Tan"),
            new BuiltInSnapWord(CadSnapKind.Nearest, CadSnapModes.Nearest, "NEA", "NEAREST", "Near"),
            new BuiltInSnapWord(
                CadSnapKind.ApparentIntersection,
                CadSnapModes.ApparentIntersection,
                "APP",
                "APPINT",
                "App Int", // not translated: a keyword
                "APPARENT"
            ),
            new BuiltInSnapWord(CadSnapKind.Parallel, CadSnapModes.Parallel, "PAR", "PARALLEL", "Par"),
        };

        // Same entries ordered by OSMODE bit value for -OSNAP's "Current osnap modes:" listing.
        private static readonly BuiltInSnapWord[] BuiltInSnapWordsByBit = BuiltInSnapWords
            .OrderBy(w => (int)w.Mode)
            .ToArray();

        /// <summary>Parses a single snap override word (e.g. END, _END, _NON, NONE, GCE); returns false when not a snap word.</summary>
        internal static bool TryParseSnapOverrideWord(string word, out CadSnapModes mode, out string keyword)
        {
            mode = CadSnapModes.None;
            keyword = "non";

            if (string.IsNullOrWhiteSpace(word))
            {
                return false;
            }

            string typed = word.Trim().ToUpperInvariant();

            if (typed.StartsWith("_", StringComparison.Ordinal))
            {
                typed = typed.Substring(1);
            }

            if (typed.Length >= 3 && "NONE".StartsWith(typed, StringComparison.Ordinal))
            {
                mode = CadSnapModes.None;
                keyword = "non";
                return true;
            }

            foreach (BuiltInSnapWord entry in BuiltInSnapWords)
            {
                if (
                    typed.Length >= 3
                    && typed.StartsWith(entry.Keyword, StringComparison.Ordinal)
                    && entry.Word.StartsWith(typed, StringComparison.Ordinal)
                )
                {
                    mode = entry.Mode;
                    keyword = entry.Keyword.ToLowerInvariant();
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Formats the command-line echo of an object snap override: <c>_end of</c>, <c>_per to</c>, or <c>_non</c>
        /// (AutoCAD 2021 prints no " of" after _NON).
        /// </summary>
        internal static string FormatSnapOverrideEcho(string promptText, CadSnapModes mode, string keyword = null)
        {
            if (mode == CadSnapModes.None)
            {
                return promptText + " _non";
            }

            if (string.IsNullOrEmpty(keyword))
            {
                foreach (BuiltInSnapWord entry in BuiltInSnapWords)
                {
                    if (entry.Mode == mode)
                    {
                        keyword = entry.Keyword.ToLowerInvariant();
                        break;
                    }
                }
            }

            bool saysTo =
                mode == CadSnapModes.Perpendicular
                || mode == CadSnapModes.Nearest
                || mode == CadSnapModes.Tangent
                || mode == CadSnapModes.Parallel;
            return promptText + " _" + (keyword ?? "non") + (saysTo ? " to" : " of");
        }

        /// <summary>Formats active snap modes in AutoCAD's -OSNAP short-name list (e.g. "End,Mid,Cen").</summary>
        internal static string FormatShortSnapModeList(CadSnapModes modes)
        {
            var names = new List<string>();

            foreach (BuiltInSnapWord entry in BuiltInSnapWordsByBit)
            {
                if ((modes & entry.Mode) == entry.Mode)
                {
                    names.Add(entry.ShortName);
                }
            }

            return string.Join(",", names);
        }

        /// <summary>Parses a comma-separated -OSNAP mode list (accepting NON/NONE, OFF, and all 14 snap modes).</summary>
        internal static bool TryParseSnapModeList(string text, out CadSnapModes modes)
        {
            modes = CadSnapModes.None;

            foreach (string token in text.Split(','))
            {
                string typed = token.Trim().ToUpperInvariant();

                if (typed.StartsWith("_", StringComparison.Ordinal))
                {
                    typed = typed.Substring(1);
                }

                if (typed == "OFF" || (typed.Length >= 3 && "NONE".StartsWith(typed, StringComparison.Ordinal)))
                {
                    continue;
                }

                if (!TryParseSnapOverrideWord(token, out CadSnapModes single, out _))
                {
                    return false;
                }

                modes |= single;
            }

            return true;
        }

        /// <summary>Built-in snap override handler used by Core sessions when no window attaches <see cref="TypedWordTaker"/>.</summary>
        private bool TakeBuiltInSnapOverride(string word)
        {
            if (
                Prompt == null
                || IsAskingSecondObject
                || !(
                    Prompt.Kind == CadPromptKind.Point
                    || Prompt.Kind == CadPromptKind.Distance
                    || Prompt.Kind == CadPromptKind.Angle
                    || Prompt.Kind == CadPromptKind.Selection
                    || Prompt.Kind == CadPromptKind.Entity
                )
                || Prompt.MatchKeyword(word) != null
            )
            {
                return false;
            }

            string trimmed = (word ?? string.Empty).Trim().ToUpperInvariant();

            if (trimmed.StartsWith("_", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(1);
            }

            // CIRCLE's Tan, Tan, Tan takes TAN itself rather than as an object snap override.
            if (trimmed == "TAN" && Prompt.AcceptsText && Current?.Name == "CIRCLE")
            {
                return false;
            }

            if (!TryParseSnapOverrideWord(word, out CadSnapModes mode, out string keyword))
            {
                return false;
            }

            SnapOverride = mode;
            Write(FormatSnapOverrideEcho(Prompt.Text, mode, keyword));
            return true;
        }

        /// <summary>
        /// A click after an object snap override where the snap found nothing, refused as AutoCAD 2021 refuses it: "No
        /// Endpoint found for specified point.", then the words of the prompt ("Point or option keyword required.", at a
        /// radius "Requires numeric radius, point on circumference, or \"D\"."), and the prompt asks again. A distance or an
        /// angle given by a click is refused as a point is. The click is taken as it is after NONe, at a prompt that takes no
        /// point and where no override is set.
        /// </summary>
        /// <returns>Whether the click was refused.</returns>
        internal bool RefuseSnapClick()
        {
            if (
                Prompt == null
                || (
                    Prompt.Kind != CadPromptKind.Point
                    && Prompt.Kind != CadPromptKind.Distance
                    && Prompt.Kind != CadPromptKind.Angle
                )
                || !SnapOverride.HasValue
                || !TryTypedKind(SnapOverride.Value, out _, out string name)
            )
            {
                return false;
            }

            SnapOverride = null;
            Write(NotFound(name));
            Invalid(RefusalFor());
            return true;
        }

        /// <summary>
        /// Gets or sets the aperture of the object snap in drawing units, 10 pixels over the zoom as the canvas sets it with the
        /// cursor: how near an object must lie to a point typed after an override (<see cref="SnapOverride"/>) to be snapped.
        /// </summary>
        public double SnapAperture { get; set; } = 6.0;

        /// <summary>
        /// Snaps a point typed after an object snap override. Where none is set, or it is NONe, the point stays.
        /// </summary>
        /// <param name="point">The point typed; the point snapped.</param>
        /// <param name="echo">The prompt and the point typed, written first where " and" is asked; null where it was written.</param>
        /// <param name="missing">The words said where the snap finds nothing ("No Endpoint found for specified point."); null otherwise.</param>
        /// <param name="allowRunning">Whether running OSMODE may apply under OSNAPCOORD when no explicit override is set.</param>
        /// <returns>Whether the point goes on, nothing was found, or the second object is asked for.</returns>
        private TypedSnapResult SnapTyped(
            ref GeoPoint2 point,
            string echo,
            out string missing,
            bool allowRunning = true
        ) => SnapTyped(ref point, echo, out missing, out _, allowRunning);

        private TypedSnapResult SnapTyped(
            ref GeoPoint2 point,
            string echo,
            out string missing,
            out CadSnapResult snapped,
            bool allowRunning = true
        )
        {
            missing = null;
            snapped = null;

            if (CustomSnapOverride != null)
            {
                Plugins.CadCustomSnap custom = CustomSnapOverride;
                CustomSnapOverride = null;
                return SnapTypedCustom(custom, ref point, out missing);
            }

            CadSnapModes? modes = SnapOverride;

            if (!modes.HasValue)
            {
                if (allowRunning)
                {
                    TryApplyRunningOsnap(ref point, out snapped);
                }

                return TypedSnapResult.Point;
            }

            SnapOverride = null;

            if (!TryTypedKind(modes.Value, out CadSnapKind kind, out string name))
            {
                return TypedSnapResult.Point;
            }

            missing = NotFound(name);

            // Extension and Parallel run from a point the cursor rested on: a point typed has none.
            if (kind == CadSnapKind.Extension || kind == CadSnapKind.Parallel)
            {
                return TypedSnapResult.Missing;
            }

            IReadOnlyList<string> near = Document
                .GetPickIndex(Document.WorkingSpace)
                .Pick(point.X, point.Y, Math.Max(SnapAperture, 1E-9));

            // Two-object deferred PER/TAN pair (e.g. LINE _TAN -> _TAN, _TAN -> _PER).
            if (Prompt?.DeferredFrom != null && (kind == CadSnapKind.Perpendicular || kind == CadSnapKind.Tangent))
            {
                snapped = CadCalcSnap.DeferredAt(this, kind, Prompt.DeferredFrom, near, point, SnapAperture);

                if (snapped == null)
                {
                    return TypedSnapResult.Missing;
                }

                point = snapped.Point;
                missing = null;
                return TypedSnapResult.Point;
            }

            GeoPoint2? from = null;

            if (kind == CadSnapKind.Perpendicular || kind == CadSnapKind.Tangent)
            {
                // With a base point and nothing under the pick in this space, the snap is measured from it below, where a
                // layout's viewports are looked through: CIRCLE 2P's second point on a line of the model.
                from = Prompt?.BasePoint ?? Prompt?.SnapFrom;

                if (Prompt != null && Prompt.SupportsDeferredSnap)
                {
                    CadSnapResult taken = CadCalcSnap.DeferredAt(this, kind, null, near, point, SnapAperture);

                    if (taken != null)
                    {
                        snapped = taken;
                        point = taken.Point;
                        missing = null;
                        return TypedSnapResult.Point;
                    }

                    if (near.Count > 0 || !from.HasValue)
                    {
                        return TypedSnapResult.Missing;
                    }
                }

                if (!from.HasValue)
                {
                    // Prompts without BasePoint, SnapFrom, or SupportsDeferredSnap (such as CIRCLE Ttr's tangent prompts)
                    // pass the typed pick through so the command resolves its own tangent constraint.
                    missing = null;
                    return TypedSnapResult.Point;
                }
            }
            GeoPoint2? best = null;
            string bestHandle = null;
            string bestSecondHandle = null;
            double nearest = double.MaxValue;

            if (kind == CadSnapKind.Intersection || kind == CadSnapKind.ApparentIntersection)
            {
                string[] objects = near.Take(8).ToArray();

                for (int i = 0; i < objects.Length; i++)
                {
                    // One object meets itself where it crosses itself, or at a vertex between two of its sides: taken only
                    // within the aperture, a point of one side asking for the second object as before.
                    GeoPoint2? own = CadCalcSnap.Itself(this, kind, objects[i], point, SnapAperture);

                    if (Consider(own, point, ref best, ref nearest))
                    {
                        bestHandle = objects[i];
                        bestSecondHandle = objects[i];
                    }

                    for (int j = i + 1; j < objects.Length; j++)
                    {
                        if (
                            Consider(
                                CadCalcSnap.Between(this, kind, objects[i], objects[j], point),
                                point,
                                ref best,
                                ref nearest
                            )
                        )
                        {
                            bestHandle = objects[i];
                            bestSecondHandle = objects[j];
                        }
                    }
                }
            }
            else
            {
                foreach (string handle in near)
                {
                    if (Consider(CadCalcSnap.Snap(this, kind, handle, point, from), point, ref best, ref nearest))
                    {
                        bestHandle = handle;
                        bestSecondHandle = null;
                    }
                }
            }

            // On a layout, the model space its viewports show is snapped to as well, the point taken to the sheet.
            foreach (GeoPoint2 shown in CadViewportSnap.TypedPoints(this, kind, point, from))
            {
                if (Consider(shown, point, ref best, ref nearest))
                {
                    bestHandle = null;
                    bestSecondHandle = null;
                }
            }

            if (best.HasValue)
            {
                point = best.Value;
                snapped =
                    bestHandle != null
                        ? new CadSnapResult(kind, best.Value, bestHandle) { SecondHandle = bestSecondHandle }
                        : null;
                missing = null;
                return TypedSnapResult.Point;
            }

            // One object under the point (and no viewport crossing found) asks for the second.
            if ((kind == CadSnapKind.Intersection || kind == CadSnapKind.ApparentIntersection) && near.Count == 1)
            {
                AskSecondObject(kind, near[0], echo);
                missing = null;
                return TypedSnapResult.Asking;
            }

            return TypedSnapResult.Missing;
        }

        /// <summary>
        /// Gets the snap a point takes where TAN or PER defers: at a prompt of <see cref="CadPrompt.SupportsDeferredSnap"/> the
        /// object under it, and after a deferred first point the pair of points on the two objects (LINE's second point). What
        /// <paramref name="found"/> an END or a MID gives stays; the tangent or perpendicular it measured from the base point
        /// does not, as AutoCAD 2021 measures none from there: CIRCLE 2P with TAN at its second point takes the object.
        /// </summary>
        /// <param name="found">The snap found without deferring; null for none.</param>
        /// <param name="modes">The snap modes in force.</param>
        /// <param name="point">The point typed or clicked.</param>
        /// <param name="aperture">How near an object must lie, in drawing units.</param>
        /// <returns>The deferred snap, or <paramref name="found"/>.</returns>
        internal CadSnapResult DeferredSnapAt(CadSnapResult found, CadSnapModes modes, GeoPoint2 point, double aperture)
        {
            CadPrompt prompt = Prompt;
            bool measured = found?.Kind == CadSnapKind.Perpendicular || found?.Kind == CadSnapKind.Tangent;

            if (
                prompt == null
                || (modes & (CadSnapModes.Perpendicular | CadSnapModes.Tangent)) == 0
                || (!prompt.SupportsDeferredSnap && prompt.DeferredFrom == null)
                || (found?.Handle != null && !measured)
            )
            {
                return found;
            }

            IReadOnlyList<string> near = Document
                .GetPickIndex(Document.WorkingSpace)
                .Pick(point.X, point.Y, Math.Max(aperture, 1E-9));

            foreach (CadSnapKind kind in new[] { CadSnapKind.Tangent, CadSnapKind.Perpendicular })
            {
                CadSnapModes mode = kind == CadSnapKind.Tangent ? CadSnapModes.Tangent : CadSnapModes.Perpendicular;

                if ((modes & mode) == 0)
                {
                    continue;
                }

                CadSnapResult taken = CadCalcSnap.DeferredAt(this, kind, prompt.DeferredFrom, near, point, aperture);

                // An ellipse or a spline after a base point is measured from it, which is the last point.
                if (taken != null && !(taken.FromLastPoint && prompt.DeferredFrom == null && measured))
                {
                    return taken;
                }
            }

            return found;
        }

        /// <summary>
        /// Applies running OSMODE to a typed coordinate when OSNAPCOORD allows it: 0 always, 1 never, 2 only during
        /// scripts and AutoLISP <c>(command)</c> calls (AutoCAD 2021). Leaves <paramref name="point"/> unchanged if no
        /// snap point is found or OSMODE has bit 16384 (OSNAP off) set.
        /// </summary>
        private void TryApplyRunningOsnap(ref GeoPoint2 point, out CadSnapResult snapped)
        {
            snapped = null;
            CadSystemVariable coordVar = Registry.FindVariable("OSNAPCOORD");
            double[] coordVals = coordVar?.GetNumbers(this);
            int osnapcoord = coordVals != null && coordVals.Length > 0 ? (int)coordVals[0] : 2;
            bool apply = osnapcoord == 0 || (osnapcoord == 2 && (_lispFeeding || _scriptFeeding));

            if (!apply || Prompt?.TouchesOnly == true)
            {
                return;
            }

            CadSystemVariable osmodeVar = Registry.FindVariable("OSMODE");
            double[] osmodeVals = osmodeVar?.GetNumbers(this);

            if (osmodeVals == null || osmodeVals.Length == 0)
            {
                return;
            }

            int osmode = (int)osmodeVals[0];

            if ((osmode & 16384) != 0)
            {
                return;
            }

            CadSnapModes running = (CadSnapModes)(osmode & 16383);

            if (running == CadSnapModes.None)
            {
                return;
            }

            CadSnapResult found = CadCalcSnap.SnapAtResult(this, running, point, Prompt?.BasePoint ?? Prompt?.SnapFrom);
            found = DeferredSnapAt(found, running, point, SnapAperture);

            if (found != null)
            {
                point = found.Point;
                snapped = found;
            }
        }

        /// <summary>
        /// Snaps a point typed after the keyword of a plugin's snap: the objects within the aperture of the point, and those
        /// inside the blocks among them, are given to the snap as for the cursor, the typed point as the cursor, and the point
        /// nearest the typed point is taken, however far. A finder that throws gives the words of nothing found, and a Warn;
        /// it is not switched off, which is the window's, for the cursor's snaps.
        /// </summary>
        private TypedSnapResult SnapTypedCustom(Plugins.CadCustomSnap snap, ref GeoPoint2 point, out string missing)
        {
            missing = NotFound(snap.Name);
            double aperture = Math.Max(SnapAperture, 1E-9);
            var handles = new List<string>(
                Document.GetPickIndex(Document.WorkingSpace).Pick(point.X, point.Y, aperture)
            );
            handles.Sort(StringComparer.Ordinal);
            GeoPoint2? best = null;
            double nearest = double.MaxValue;
            GeoPoint2 typed = point;

            try
            {
                ObjectSnap.AskFinder(
                    snap,
                    Document,
                    ObjectSnap.OffersFor(
                        Document.Database,
                        Document.FindEntity,
                        handles,
                        typed,
                        aperture,
                        new[] { snap }
                    ),
                    typed,
                    aperture,
                    Prompt?.BasePoint ?? Prompt?.SnapFrom,
                    (offer, found) =>
                    {
                        double away = (found - typed).Length;

                        // The first of two as near stays, as the built-in snaps keep it.
                        if (away < nearest)
                        {
                            best = found;
                            nearest = away;
                        }
                    },
                    isTyped: true
                );
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn(
                    "CadCommandSession: the snap " + snap.Keyword + " threw on a point typed and found none.",
                    exception
                );
                best = null;
            }

            if (!best.HasValue)
            {
                return TypedSnapResult.Missing;
            }

            point = best.Value;
            missing = null;
            return TypedSnapResult.Point;
        }

        /// <summary>Gets whether " and" is asked: INT or APP found one object and waits for a point on the second.</summary>
        internal bool IsAskingSecondObject =>
            _modifiers.Count > 0 && _modifiers[_modifiers.Count - 1].Kind == ModifierKind.Intersect;

        /// <summary>
        /// A point clicked while INTersection or APParent is the override, as AutoCAD 2021 takes a click: over one object alone
        /// it asks " and" for the second, as it does for a point typed (<see cref="SnapOverride"/>), written after the prompt
        /// the click answered; over two or none it asks nothing, the canvas's snap giving the crossing or the point.
        /// </summary>
        /// <param name="point">The point clicked, in the drawing.</param>
        /// <param name="aperture">The aperture of the object snap in drawing units, 10 pixels over the zoom.</param>
        /// <returns>Whether " and" is asked.</returns>
        internal bool ClickFirstObject(GeoPoint2 point, double aperture)
        {
            CadSnapModes? modes = SnapOverride;

            if (
                Prompt == null
                || !(modes == CadSnapModes.Intersection || modes == CadSnapModes.ApparentIntersection)
                || IsAskingSecondObject
            )
            {
                return false;
            }

            SnapAperture = aperture;
            IReadOnlyList<string> near = Document
                .GetPickIndex(Document.WorkingSpace)
                .Pick(point.X, point.Y, Math.Max(aperture, 1E-9));

            if (near.Count != 1)
            {
                return false;
            }

            SnapOverride = null;
            AskSecondObject(
                modes == CadSnapModes.Intersection ? CadSnapKind.Intersection : CadSnapKind.ApparentIntersection,
                near[0],
                Prompt.Text
            );
            return true;
        }

        /// <summary>Keeps a snap point where it lies nearer the point typed than the one kept; the first of two as near stays.</summary>
        private static bool Consider(GeoPoint2? found, GeoPoint2 point, ref GeoPoint2? best, ref double nearest)
        {
            if (found.HasValue && (found.Value - point).Length < nearest)
            {
                best = found;
                nearest = (found.Value - point).Length;
                return true;
            }

            return false;
        }

        /// <summary>The words AutoCAD says where a snap finds nothing under a point typed: "No Endpoint found for specified point."; "No found for specified point." for a snap it gives no name.</summary>
        private static string NotFound(string name) =>
            name.Length > 0
                ? CadTexts.Format("cmd.typed-snap.none-found", name)
                : CadTexts.Get("cmd.typed-snap.none-found-unnamed");

        /// <summary>
        /// INT or APP typed over one object: " and" asks for a second, whose point (typed or clicked) gives the crossing of the
        /// two; the prompt waiting is answered by that.
        /// </summary>
        private void AskSecondObject(CadSnapKind kind, string first, string echo)
        {
            Echo(echo);
            // The last point is kept in First: a point given at " and" that finds no crossing leaves it as it was, as AutoCAD does.
            _modifiers.Add(
                new PointModifier(ModifierKind.Intersect, null, Prompt)
                {
                    Snap = kind,
                    Object = first,
                    First = LastPoint,
                    FirstZ = LastPointZ,
                }
            );
            Prompt = CadPrompt.ForPoint(CadTexts.Join(" ", CadTexts.Get("cmd.typed-snap.and"))).WithoutColon();
            Changed();
        }

        /// <summary>
        /// The point typed or clicked at " and": the crossing of the object under it with the first, the one nearest the point
        /// where several lie there; none, and "No Intersection found for specified point." (or the words with no name for
        /// APP) is said and the prompt INT was typed at is refused as it refuses a point that is none.
        /// </summary>
        private bool TakeSecondObject(PointModifier asking, GeoPoint2 point)
        {
            PointModifier outermost = _modifiers[0];
            _modifiers.RemoveAt(_modifiers.Count - 1);
            Prompt = asking.Outer;
            GeoPoint2? best = null;
            string bestSecondHandle = null;
            double nearest = double.MaxValue;

            foreach (
                string handle in Document
                    .GetPickIndex(Document.WorkingSpace)
                    .Pick(point.X, point.Y, Math.Max(SnapAperture, 1E-9))
            )
            {
                if (
                    !string.Equals(handle, asking.Object, StringComparison.Ordinal)
                    && Consider(
                        CadCalcSnap.Between(this, asking.Snap, asking.Object, handle, point),
                        point,
                        ref best,
                        ref nearest
                    )
                )
                {
                    bestSecondHandle = handle;
                }
            }

            if (!best.HasValue)
            {
                SetLastPoint(new GeoPoint3(asking.First.Value.X, asking.First.Value.Y, asking.FirstZ));
                Write(NotFound(asking.Snap == CadSnapKind.Intersection ? "Intersection" : string.Empty));

                if (_option != null)
                {
                    return _option == "Window" || _option == "Crossing" || _option == "BOX"
                        ? InvalidWindow(null)
                        : Invalid(CadTexts.Get("cmd.typed-snap.invalid-response"));
                }

                if (ReferenceEquals(outermost.Outer, _windowFirst))
                {
                    return Invalid(CadTexts.Get("cmd.common.invalid-window"));
                }

                return RefuseAs(outermost.Outer, null);
            }

            CadSnapResult result = new CadSnapResult(asking.Snap, best.Value, asking.Object)
            {
                SecondHandle = bestSecondHandle,
            };

            if (_modifiers.Count > 0)
            {
                var snapInput = new CadInput(CadInputKind.Point, best.Value, 0.0, null, null) { Snap = result };
                SetLastPoint(new GeoPoint3(best.Value.X, best.Value.Y, CadCommands.PointElevation(this, snapInput)));
                return TakeModifierInput(snapInput);
            }

            _snapFed = result;

            try
            {
                return GivePoint(best.Value);
            }
            finally
            {
                _snapFed = null;
            }
        }

        /// <summary>The kind of snap a typed point takes, and the name AutoCAD says it by in "No Endpoint found for specified point.": none for NEArest, TANgent, GCEnter, APPint, EXTension and PARallel.</summary>
        private static bool TryTypedKind(CadSnapModes mode, out CadSnapKind kind, out string name)
        {
            kind = CadSnapKind.None;
            name = string.Empty;

            switch (mode)
            {
                case CadSnapModes.Endpoint:
                    kind = CadSnapKind.Endpoint;
                    name = "Endpoint";
                    break;
                case CadSnapModes.Midpoint:
                    kind = CadSnapKind.Midpoint;
                    name = "Midpoint";
                    break;
                case CadSnapModes.Center:
                    kind = CadSnapKind.Center;
                    name = "Center";
                    break;
                case CadSnapModes.Quadrant:
                    kind = CadSnapKind.Quadrant;
                    name = "Quadrant";
                    break;
                case CadSnapModes.Node:
                    kind = CadSnapKind.Node;
                    name = "Node";
                    break;
                case CadSnapModes.Insertion:
                    kind = CadSnapKind.Insertion;
                    name = "Insert";
                    break;
                case CadSnapModes.Intersection:
                    kind = CadSnapKind.Intersection;
                    name = "Intersection";
                    break;
                case CadSnapModes.Perpendicular:
                    kind = CadSnapKind.Perpendicular;
                    name = "Perpendicular";
                    break;
                case CadSnapModes.Nearest:
                    kind = CadSnapKind.Nearest;
                    break;
                case CadSnapModes.Tangent:
                    kind = CadSnapKind.Tangent;
                    break;
                case CadSnapModes.GeometricCenter:
                    kind = CadSnapKind.GeometricCenter;
                    break;
                case CadSnapModes.ApparentIntersection:
                    kind = CadSnapKind.ApparentIntersection;
                    break;
                case CadSnapModes.Extension:
                    kind = CadSnapKind.Extension;
                    break;
                case CadSnapModes.Parallel:
                    kind = CadSnapKind.Parallel;
                    break;
                default:
                    return false;
            }

            return true;
        }
    }
}
