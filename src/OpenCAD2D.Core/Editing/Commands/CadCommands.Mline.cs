using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Multilines, as AutoCAD 2021 asks for them: MLINE here, MLEDIT in CadCommands.MlineEdit.cs and MLSTYLE in
    /// CadCommands.MlineStyle.cs, with the variables CMLJUST, CMLSCALE and CMLSTYLE. The prompts and the records were read
    /// from AutoCAD 2021's accoreconsole.
    /// </summary>
    internal static partial class CadCommands
    {
        internal static void AddMlineTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("MLINE", Mline));
            registry.Add(new CadCommand("MLEDIT", MlineEditDialog));
            registry.Add(new CadCommand("-MLEDIT", MlineEdit));
            registry.Add(new CadCommand("MLSTYLE", MlineStyleDialog));

            // How new multilines stand on the points picked, their scale and their style.
            registry.AddVariable(
                CadSystemVariable.Whole(
                    "CMLJUST",
                    true,
                    0,
                    2,
                    s => s.Document.Database.Cmljust,
                    (c, v) => c.Database.Cmljust = v
                )
            );
            registry.AddVariable(
                CadSystemVariable.Number(
                    "CMLSCALE",
                    true,
                    CadSystemVariable.RealBound.Finite,
                    false,
                    s => s.Document.Database.Cmlscale,
                    (c, v) => c.Database.Cmlscale = v
                )
            );
            registry.AddVariable(
                CadSystemVariable.Text(
                    "CMLSTYLE",
                    true,
                    s => CurrentMlineStyleName(s.Document.Database),
                    CurrentMlineStyleSet
                )
            );
        }

        /// <summary>
        /// MLINE: "Current settings: Justification = Top, Scale = 20.00, Style = STANDARD", then "Specify start point or
        /// [Justification/Scale/STyle]:", each option asking its question and coming back; then "Specify next point:", with
        /// Undo from the second point on and Close from the third, until Enter. The multiline is drawn, under the cursor, as the
        /// points so far and the cursor make it, and made when the command ends.
        /// </summary>
        private static IEnumerable<CadPrompt> Mline(CadCommandContext c)
        {
            var points = new List<GeoPoint2>();

            while (true)
            {
                DxfMlineStyle current = CurrentOrApartMlineStyle(c.Database);

                if (current == null)
                {
                    c.Write(CadTexts.Get("cmd.mline.the-multiline-style-the-header-names"));
                    yield break;
                }

                c.Write(
                    CadTexts.Format(
                        "cmd.mline.current-settings-justification-scale-style",
                        JustificationName(c.Database.Cmljust),
                        MlineScaleText(c.Database.Cmlscale),
                        current.Name
                    )
                );
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.common.specify-start-point"),
                    null,
                    new[] { "Justification", "Scale", "STyle" }
                );

                if (c.Input.Is("Justification"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.mline.enter-justification-type"),
                        new[] { "Top", "Zero", "Bottom" },
                        JustificationName(c.Database.Cmljust).ToLowerInvariant()
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        int value =
                            c.Input.Is("Zero") ? 1
                            : c.Input.Is("Bottom") ? 2
                            : 0;
                        SetMlineSetting(
                            c,
                            "$CMLJUST",
                            JustificationName(c.Database.Cmljust),
                            JustificationName(value),
                            d => d.Cmljust = value
                        );
                    }

                    continue;
                }

                if (c.Input.Is("Scale"))
                {
                    yield return CadPrompt.ForDistance(
                        CadTexts.Get("cmd.mline.enter-mline-scale"),
                        null,
                        null,
                        MlineScaleText(c.Database.Cmlscale)
                    );

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        double value = c.Input.Number;
                        SetHeader(c, "$CMLSCALE", c.Database.Cmlscale, value, d => d.Cmlscale = value);
                    }

                    continue;
                }

                if (c.Input.Is("STyle"))
                {
                    while (true)
                    {
                        // A style's name ends at a space here, as AutoCAD 2021 reads "ml a" as "ml" and then "a".
                        yield return CadPrompt
                            .ForString(CadTexts.Prompt("cmd.mline.enter-mline-style-name-or", "[?]", null))
                            .EndingAtSpace();
                        string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                        if (typed.Length == 0)
                        {
                            break;
                        }

                        if (typed == "?")
                        {
                            ListMlineStyles(c);
                            continue;
                        }

                        DxfMlineStyle found = FindOrApartMlineStyle(c.Database, typed);

                        if (found != null)
                        {
                            SetMlineStyleByName(c, found.Name);
                            break;
                        }
                    }

                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                // A style of no element, as AutoCAD 2021 keeps one, draws nothing and no multiline is made of it.
                if (CurrentOrApartMlineStyle(c.Database) is { } drawn && drawn.Elements.Count == 0)
                {
                    c.Write(CadTexts.Format("cmd.mline.the-multiline-style-has-no-element", drawn.Name));
                    yield break;
                }

                points.Add(c.Input.Point);
                break;
            }

            double elevation = PointElevation(c);
            DxfMlineStyle style = CurrentOrApartMlineStyle(c.Database);
            var just = (DxfMlineJustification)c.Database.Cmljust;
            double scale = c.Database.Cmlscale;

            while (true)
            {
                var placed = new List<GeoPoint2>(points);
                string[] keywords =
                    points.Count >= 3 ? new[] { "Close", "Undo" }
                    : points.Count == 2 ? new[] { "Undo" }
                    : null;
                CadPrompt next = CadPrompt
                    .ForPoint(CadTexts.Get("cmd.common.specify-next-point"), points[points.Count - 1], keywords)
                    .Refusing(CadTexts.Get("cmd.common.2d-point-or-option"))
                    .Previewing(
                        CadPreview.Making(c, input =>
                            MlinePreview(c, style, just, scale, placed, input.Point, elevation)
                        )
                    );

                if (points.Count == 1)
                {
                    // AutoCAD 2021 accepts _U / U / Undo silently at "Specify next point:" and keeps the start point.
                    next = next.Hiding("Undo");
                }

                yield return next;

                if (c.Input.Is("Undo"))
                {
                    if (points.Count > 1)
                    {
                        points.RemoveAt(points.Count - 1);
                        c.Session.SetLastPoint(P3(points[points.Count - 1], elevation));
                    }

                    continue;
                }

                if (c.Input.Is("Close"))
                {
                    while (
                        points.Count > 2
                        && (points[points.Count - 1] - points[0]).Length <= c.Session.Tolerance.EqualPoint
                    )
                    {
                        points.RemoveAt(points.Count - 1);
                    }

                    if (points.Count >= 3)
                    {
                        AppendMline(c, style, just, scale, points, true, elevation);
                    }
                    else if (points.Count == 2)
                    {
                        AppendMline(c, style, just, scale, points, false, elevation);
                    }

                    yield break;
                }

                if (c.Input.IsPoint)
                {
                    if ((c.Input.Point - points[points.Count - 1]).Length > c.Session.Tolerance.EqualPoint)
                    {
                        points.Add(c.Input.Point);
                    }

                    continue;
                }

                if (points.Count >= 2)
                {
                    AppendMline(c, style, just, scale, points, false, elevation);
                }

                yield break;
            }
        }

        /// <summary>
        /// The lines and arcs a multiline is drawn as, with the look of an entity: what EXPLODE gives of one that is in no
        /// drawing yet, its style being one of a drawing.
        /// </summary>
        /// <param name="builder">The multiline.</param>
        /// <param name="look">The entity whose layer, colour and linetype the pieces take.</param>
        internal static IReadOnlyList<DxfEntity> MlinePieces(DxfMlineBuilder builder, DxfEntity look)
        {
            DxfUnknownEntity built = builder.Build();
            built.SetPropertiesFrom(look);
            return builder.Explode(built);
        }

        /// <summary>A multiline of the style, justification and scale through the points, not yet in a drawing, with the current look.</summary>
        private static DxfMlineBuilder MlineBuilder(
            DxfMlineStyle style,
            DxfMlineJustification justification,
            double scale,
            IReadOnlyList<GeoPoint2> points,
            bool closed,
            double elevation
        )
        {
            var builder = new DxfMlineBuilder(style)
            {
                Scale = scale,
                Justification = justification,
                IsClosed = closed,
            };

            foreach (GeoPoint2 point in points)
            {
                builder.Points.Add(P3(point, elevation));
            }

            return builder;
        }

        private static void AppendMline(
            CadCommandContext c,
            DxfMlineStyle style,
            DxfMlineJustification justification,
            double scale,
            IReadOnlyList<GeoPoint2> points,
            bool closed,
            double elevation
        )
        {
            string styleName = style.Name;
            c.Apply(WithStandardMlineStyleRecord(c.Database), s =>
            {
                EnsureStandardMlineStyle(s.Database);
                DxfMlineStyle inDrawing = FindMlineStyle(s.Database, styleName) ?? style;
                s.Append(
                    c.Space,
                    Current(c, MlineBuilder(inDrawing, justification, scale, points, closed, elevation).Build())
                );
            });
        }

        /// <summary>The multiline the points so far and the cursor make, as the lines and arcs it breaks into, for the preview.</summary>
        private static IEnumerable<DxfEntity> MlinePreview(
            CadCommandContext c,
            DxfMlineStyle style,
            DxfMlineJustification justification,
            double scale,
            List<GeoPoint2> placed,
            GeoPoint2 cursor,
            double elevation
        )
        {
            var through = new List<GeoPoint2>(placed);

            if ((cursor - placed[placed.Count - 1]).Length > c.Session.Tolerance.EqualPoint)
            {
                through.Add(cursor);
            }

            if (through.Count < 2)
            {
                return Array.Empty<DxfEntity>();
            }

            DxfMlineBuilder builder = MlineBuilder(style, justification, scale, through, false, elevation);
            return builder.Explode(Current(c, builder.Build()));
        }

        /// <summary>A scratch drawing holding the default STANDARD multiline style, for previews and queries before a drawing has one.</summary>
        private static DxfDatabase StandardMlineStyleApartDatabase()
        {
            var database = new DxfDatabase("AC1027");
            database.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            return database;
        }

        /// <summary>The default STANDARD multiline style made apart from the drawing, so reading or previewing it writes nothing.</summary>
        private static DxfMlineStyle StandardMlineStyleApart() =>
            StandardMlineStyleApartDatabase().MLStyleDictionary.GetAt("Standard") as DxfMlineStyle;

        private static bool HasStandardMlineStyle(DxfDatabase database) =>
            database.MLStyleDictionary != null && database.MLStyleDictionary.Contains("Standard");

        internal static void EnsureStandardMlineStyle(DxfDatabase database)
        {
            if (!HasStandardMlineStyle(database))
            {
                database.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            }
        }

        private static IReadOnlyList<CadEditRecord> WithStandardMlineStyleRecord(
            DxfDatabase database,
            params CadEditRecord[] records
        )
        {
            if (HasStandardMlineStyle(database))
            {
                return records;
            }

            var planned = new List<CadEditRecord>(1 + (records?.Length ?? 0))
            {
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Multiline styles", null, "STANDARD"), // not translated: the name of an edit, read by programs
            };

            if (records != null)
            {
                planned.AddRange(records);
            }

            return planned;
        }

        private static string HeaderMlineStyleName(DxfDatabase database)
        {
            IReadOnlyList<DxfTypedValue> header = database.File.HeaderOf("$CMLSTYLE");
            string named = header != null && header.Count > 0 ? header[0].Value?.Trim() : null;
            return string.IsNullOrEmpty(named) ? "Standard" : named;
        }

        private static DxfMlineStyle CurrentOrApartMlineStyle(DxfDatabase database)
        {
            DxfMlineStyle current = CurrentMlineStyle(database);

            if (current != null)
            {
                return current;
            }

            return
                database.NamedObjectsDictionary != null
                && string.Equals(HeaderMlineStyleName(database), "Standard", StringComparison.OrdinalIgnoreCase)
                ? StandardMlineStyleApart()
                : null;
        }

        private static DxfMlineStyle FindOrApartMlineStyle(DxfDatabase database, string name)
        {
            DxfMlineStyle found = FindMlineStyle(database, name);

            if (found != null)
            {
                return found;
            }

            return
                database.NamedObjectsDictionary != null
                && string.Equals(name, "Standard", StringComparison.OrdinalIgnoreCase)
                ? StandardMlineStyleApart()
                : null;
        }

        /// <summary>The style new multilines take, the one the header names; null where the drawing has none of that name.</summary>
        internal static DxfMlineStyle CurrentMlineStyle(DxfDatabase database) => database.CmlstyleID as DxfMlineStyle;

        private static string CurrentMlineStyleName(DxfDatabase database) =>
            CurrentMlineStyle(database)?.Name ?? "STANDARD";

        /// <summary>The style of a name in the drawing's dictionary of multiline styles, letters of either case the same; null for none.</summary>
        internal static DxfMlineStyle FindMlineStyle(DxfDatabase database, string name)
        {
            DxfDBDictionary styles = database.MLStyleDictionary;
            return styles != null && styles.Contains(name) ? styles.GetAt(name) as DxfMlineStyle : null;
        }

        /// <summary>The name of the multiline style a name finds, by its entry in the dictionary.</summary>
        private static string MlineStyleKey(DxfDatabase database, DxfMlineStyle style) =>
            database.MLStyleDictionary.NameAt(style);

        private static string JustificationName(int value) =>
            value == 1 ? "Zero"
            : value == 2 ? "Bottom"
            : "Top";

        private static string MlineScaleText(double value) =>
            (Math.Abs(value) < 5E-3 ? 0.0 : value).ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>Makes a style the one new multilines take, one undo step.</summary>
        private static void SetMlineStyle(CadCommandContext c, DxfMlineStyle style)
        {
            DxfMlineStyle before = CurrentMlineStyle(c.Database);
            string old = before == null ? string.Empty : MlineStyleKey(c.Database, before);
            string now = MlineStyleKey(c.Database, style);

            SetMlineSetting(c, "$CMLSTYLE", old, now, d => d.CmlstyleID = style);
        }

        /// <summary>Makes a named style the one new multilines take, adding STANDARD first if needed; no edit where it is current already.</summary>
        private static void SetMlineStyleByName(CadCommandContext c, string name)
        {
            DxfMlineStyle before = CurrentMlineStyle(c.Database);
            string old =
                before != null ? MlineStyleKey(c.Database, before)
                : c.Database.NamedObjectsDictionary != null
                && string.Equals(HeaderMlineStyleName(c.Database), "Standard", StringComparison.OrdinalIgnoreCase)
                    ? "Standard"
                : string.Empty;
            DxfMlineStyle existing = FindMlineStyle(c.Database, name);
            string now = existing != null ? MlineStyleKey(c.Database, existing) : "Standard";

            if (string.Equals(old, now, StringComparison.Ordinal))
            {
                return;
            }

            string target = name;
            c.Apply(
                WithStandardMlineStyleRecord(
                    c.Database,
                    new CadEditRecord(CadEditRecordKind.SettingChanged, null, "$CMLSTYLE", old, now)
                ),
                s =>
                {
                    EnsureStandardMlineStyle(s.Database);
                    DxfMlineStyle chosen = FindMlineStyle(s.Database, target);

                    if (chosen != null)
                    {
                        s.Database.CmlstyleID = chosen;
                    }
                }
            );
        }

        /// <summary>Sets a header variable of multilines as a step of undo, as every setting is.</summary>
        private static void SetMlineSetting(
            CadCommandContext c,
            string name,
            string old,
            string now,
            Action<DxfDatabase> set
        )
        {
            if (!string.Equals(old, now, StringComparison.Ordinal))
            {
                c.Apply(new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, name, old, now) }, s =>
                    set(s.Database)
                );
            }
        }

        /// <summary>CMLSTYLE set by SETVAR: a style of the drawing, letters of either case the same; one it has not is refused.</summary>
        private static string CurrentMlineStyleSet(CadCommandContext c, string typed)
        {
            string trimmed = typed.Trim();
            DxfMlineStyle found = FindOrApartMlineStyle(c.Database, trimmed);

            if (found == null)
            {
                return CadTexts.Format("cmd.mline.cannot-find-multiline-style", typed);
            }

            SetMlineStyleByName(c, trimmed);
            return null;
        }

        /// <summary>The list of styles the "?" of MLINE's style option writes: "Loaded mline styles:", a header and a line for each.</summary>
        private static void ListMlineStyles(CadCommandContext c)
        {
            c.Write(string.Empty);
            c.Write(CadTexts.Get("cmd.mline.loaded-mline-styles"));
            c.Write(string.Empty);
            c.Write(CadTexts.Format("cmd.mline.name-description", new string(' ', 6)));
            c.Write("---------------- ------------------");

            foreach (DxfMlineStyle style in MlineStyles(c.Database))
            {
                string name = style.Name;
                c.Write(style.Description.Length == 0 ? name : name.PadRight(17) + style.Description);
            }

            c.Write(string.Empty);
        }

        /// <summary>The styles of the drawing by name, letters of either case the same, two of one name in the order of the dictionary.</summary>
        private static List<DxfMlineStyle> MlineStyles(DxfDatabase database)
        {
            var styles = new List<DxfMlineStyle>();

            if (database.MLStyleDictionary != null)
            {
                foreach (DxfDBDictionaryEntry entry in database.MLStyleDictionary)
                {
                    if (entry.Value is DxfMlineStyle style)
                    {
                        styles.Add(style);
                    }
                }
            }

            if (database.NamedObjectsDictionary != null && !HasStandardMlineStyle(database))
            {
                styles.Add(StandardMlineStyleApart());
            }

            return styles
                .Select((style, index) => new { style, index })
                .OrderBy(s => s.style.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.index)
                .Select(s => s.style)
                .ToList();
        }
    }
}
