using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What the Modify Multileader Style dialog sets of a multileader style, its three tabs: Leader Format (the type, colour,
    /// linetype and lineweight of the leaders, the arrowhead and its size, the break size), Leader Structure (the most points
    /// of a leader, the angles of its segments, the landing and its distance, the scale) and Content (the type, the default
    /// text, the text style, angle, colour and height, the justification and frame, and where the leaders meet the text).
    /// </summary>
    /// <remarks>A new style of the presenter is metric: arrows 2.5, break 3.75, landing 8, text 2.5 high, a landing gap of 2.</remarks>
    public sealed class CadMLeaderStyleSettings
    {
        /// <summary>Gets or sets how the leaders are drawn: straight, splined or not drawn.</summary>
        public DxfLeaderType LeaderType { get; set; } = DxfLeaderType.StraightLeader;

        /// <summary>Gets or sets the colour of the leaders.</summary>
        public DxfColor LeaderColor { get; set; } = DxfColor.ByBlock;

        /// <summary>Gets or sets the name of the linetype of the leaders: ByBlock, ByLayer or one of the drawing's.</summary>
        public string LeaderLinetype { get; set; } = "ByBlock";

        /// <summary>Gets or sets the lineweight of the leaders.</summary>
        public DxfLineWeight LeaderLineweight { get; set; } = DxfLineWeight.ByBlock;

        /// <summary>Gets or sets the arrowhead, by the name <see cref="CadArrowheads.Names"/> gives it: Closed filled, Dot, Open 30.</summary>
        public string Arrowhead { get; set; } = CadArrowheads.ClosedFilled;

        /// <summary>Gets or sets the size of the arrowhead.</summary>
        public double ArrowSize { get; set; } = 2.5;

        /// <summary>Gets or sets the size of the gap a leader is broken by (DIMBREAK).</summary>
        public double BreakSize { get; set; } = 3.75;

        /// <summary>Gets or sets the most points a leader is drawn through; 0 for no limit.</summary>
        public int MaxLeaderPoints { get; set; } = 2;

        /// <summary>Gets or sets the angle the first segment of a leader is kept to.</summary>
        public DxfAngleConstraint FirstSegmentAngle { get; set; } = DxfAngleConstraint.DegreesAny;

        /// <summary>Gets or sets the angle the second segment of a leader is kept to.</summary>
        public DxfAngleConstraint SecondSegmentAngle { get; set; } = DxfAngleConstraint.DegreesAny;

        /// <summary>Gets or sets whether a leader ends in a landing.</summary>
        public bool IncludeLanding { get; set; } = true;

        /// <summary>Gets or sets whether the landing is of the distance set (<see cref="LandingDistance"/>).</summary>
        public bool SetLandingDistance { get; set; } = true;

        /// <summary>Gets or sets the distance of the landing.</summary>
        public double LandingDistance { get; set; } = 8.0;

        /// <summary>Gets or sets whether the style is annotative (group 296 of the style, as AutoCAD 2021 writes it).</summary>
        public bool Annotative { get; set; }

        /// <summary>Gets or sets the scale of the multileaders; 0 for Scale multileaders to layout.</summary>
        public double Scale { get; set; } = 1.0;

        /// <summary>Gets or sets what the leaders point to: words, a block (<see cref="BlockName"/>) or nothing.</summary>
        public DxfContentType ContentType { get; set; } = DxfContentType.MTextContent;

        /// <summary>Gets or sets the name of the block the leaders point to, one of the drawing's; empty for none.</summary>
        public string BlockName { get; set; } = string.Empty;

        /// <summary>Gets or sets where the leaders meet the block: its box (Center extents) or its insertion point.</summary>
        public DxfBlockConnectionType BlockConnection { get; set; } = DxfBlockConnectionType.ConnectExtents;

        /// <summary>Gets or sets the colour of the block.</summary>
        public DxfColor BlockColor { get; set; } = DxfColor.ByBlock;

        /// <summary>Gets or sets the scale of the block, the same each way.</summary>
        public double BlockScale { get; set; } = 1.0;

        /// <summary>Gets or sets the default text; empty for none.</summary>
        public string DefaultText { get; set; } = string.Empty;

        /// <summary>Gets or sets the name of the text style.</summary>
        public string TextStyle { get; set; } = "Standard";

        /// <summary>Gets or sets how the text is turned.</summary>
        public DxfTextAngleType TextAngle { get; set; } = DxfTextAngleType.HorizontalAngle;

        /// <summary>Gets or sets the colour of the text.</summary>
        public DxfColor TextColor { get; set; } = DxfColor.ByBlock;

        /// <summary>Gets or sets the height of the text.</summary>
        public double TextHeight { get; set; } = 2.5;

        /// <summary>Gets or sets whether the text is always left justified.</summary>
        public bool AlwaysLeftJustify { get; set; }

        /// <summary>Gets or sets whether a frame is drawn round the text.</summary>
        public bool FrameText { get; set; }

        /// <summary>Gets or sets which sides of the text the leaders meet: the left and right (horizontal) or the top and bottom (vertical).</summary>
        public DxfTextAttachmentDirection AttachmentDirection { get; set; } =
            DxfTextAttachmentDirection.AttachmentHorizontal;

        /// <summary>Gets or sets where a leader on the left meets the text.</summary>
        public DxfTextAttachmentType LeftAttachment { get; set; } = DxfTextAttachmentType.AttachmentMiddleOfTop;

        /// <summary>Gets or sets where a leader on the right meets the text.</summary>
        public DxfTextAttachmentType RightAttachment { get; set; } = DxfTextAttachmentType.AttachmentMiddleOfTop;

        /// <summary>Gets or sets where a leader at the top meets the text.</summary>
        public DxfTextAttachmentType TopAttachment { get; set; } = DxfTextAttachmentType.AttachmentCenter;

        /// <summary>Gets or sets where a leader at the bottom meets the text.</summary>
        public DxfTextAttachmentType BottomAttachment { get; set; } = DxfTextAttachmentType.AttachmentCenter;

        /// <summary>Gets or sets the gap between the landing and the text.</summary>
        public double LandingGap { get; set; } = 2.0;

        /// <summary>Gets or sets whether a leader runs on to the text (R2013 and later).</summary>
        public bool ExtendLeaderToText { get; set; }

        /// <summary>Reads the settings of a style.</summary>
        /// <param name="style">The style.</param>
        /// <returns>Its settings.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the style is null.</exception>
        public static CadMLeaderStyleSettings Of(DxfMLeaderStyle style)
        {
            if (style == null)
            {
                throw new ArgumentNullException(nameof(style));
            }

            DxfLinetypeTableRecord linetype = style.LeaderLineLinetype;
            return new CadMLeaderStyleSettings
            {
                LeaderType = style.LeaderLineType,
                LeaderColor = style.LeaderLineColor,
                LeaderLinetype = linetype == null ? "ByBlock" : linetype.Name,
                LeaderLineweight = style.LeaderLineWeight,
                Arrowhead =
                    style.ArrowSymbol == null ? CadArrowheads.ClosedFilled : CadArrowheads.NameOf(style.ArrowSymbol),
                ArrowSize = style.ArrowSize,
                BreakSize = style.BreakSize,
                MaxLeaderPoints = style.MaxLeaderSegmentsPoints,
                FirstSegmentAngle = style.FirstSegmentAngleConstraint,
                SecondSegmentAngle = style.SecondSegmentAngleConstraint,
                IncludeLanding = style.EnableLanding,
                SetLandingDistance = style.EnableDogleg,
                LandingDistance = style.DoglegLength,
                Annotative = style.Annotative == DxfAnnotativeStates.True,
                Scale = style.Scale,
                ContentType = style.ContentType,
                BlockName = style.Block?.Name ?? string.Empty,
                BlockConnection = style.BlockConnectionType,
                BlockColor = style.BlockColor,
                BlockScale = style.BlockScale.X,
                DefaultText = style.DefaultMText?.Contents ?? string.Empty,
                TextStyle = style.TextStyle?.Name ?? "Standard",
                TextAngle = style.TextAngleType,
                TextColor = style.TextColor,
                TextHeight = style.TextHeight,
                AlwaysLeftJustify = style.TextAlignAlwaysLeft,
                FrameText = style.EnableFrameText,
                AttachmentDirection = style.TextAttachmentDirection,
                LeftAttachment = style.GetTextAttachmentType(DxfLeaderDirectionType.LeftLeader),
                RightAttachment = style.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader),
                TopAttachment = style.GetTextAttachmentType(DxfLeaderDirectionType.TopLeader),
                BottomAttachment = style.GetTextAttachmentType(DxfLeaderDirectionType.BottomLeader),
                LandingGap = style.LandingGap,
                ExtendLeaderToText = style.ExtendLeaderToText,
            };
        }

        /// <summary>Gets a copy of the settings.</summary>
        /// <returns>The copy.</returns>
        public CadMLeaderStyleSettings Clone() => (CadMLeaderStyleSettings)MemberwiseClone();

        /// <summary>Gets whether two settings write the same style.</summary>
        /// <param name="other">The other.</param>
        /// <returns>True where every value is the same, names of either case alike.</returns>
        public bool SameAs(CadMLeaderStyleSettings other) =>
            other != null
            && LeaderType == other.LeaderType
            && SameColor(LeaderColor, other.LeaderColor)
            && string.Equals(LeaderLinetype, other.LeaderLinetype, StringComparison.OrdinalIgnoreCase)
            && LeaderLineweight == other.LeaderLineweight
            && string.Equals(
                string.IsNullOrEmpty(Arrowhead) ? CadArrowheads.ClosedFilled : Arrowhead,
                string.IsNullOrEmpty(other.Arrowhead) ? CadArrowheads.ClosedFilled : other.Arrowhead,
                StringComparison.OrdinalIgnoreCase
            )
            && ArrowSize.Equals(other.ArrowSize)
            && BreakSize.Equals(other.BreakSize)
            && MaxLeaderPoints == other.MaxLeaderPoints
            && FirstSegmentAngle == other.FirstSegmentAngle
            && SecondSegmentAngle == other.SecondSegmentAngle
            && IncludeLanding == other.IncludeLanding
            && SetLandingDistance == other.SetLandingDistance
            && LandingDistance.Equals(other.LandingDistance)
            && Annotative == other.Annotative
            && Scale.Equals(other.Scale)
            && ContentType == other.ContentType
            && string.Equals(
                BlockName ?? string.Empty,
                other.BlockName ?? string.Empty,
                StringComparison.OrdinalIgnoreCase
            )
            && BlockConnection == other.BlockConnection
            && SameColor(BlockColor, other.BlockColor)
            && BlockScale.Equals(other.BlockScale)
            && string.Equals(DefaultText ?? string.Empty, other.DefaultText ?? string.Empty, StringComparison.Ordinal)
            && string.Equals(TextStyle, other.TextStyle, StringComparison.OrdinalIgnoreCase)
            && TextAngle == other.TextAngle
            && SameColor(TextColor, other.TextColor)
            && TextHeight.Equals(other.TextHeight)
            && AlwaysLeftJustify == other.AlwaysLeftJustify
            && FrameText == other.FrameText
            && AttachmentDirection == other.AttachmentDirection
            && LeftAttachment == other.LeftAttachment
            && RightAttachment == other.RightAttachment
            && TopAttachment == other.TopAttachment
            && BottomAttachment == other.BottomAttachment
            && LandingGap.Equals(other.LandingGap)
            && ExtendLeaderToText == other.ExtendLeaderToText;

        internal static bool SameColor(DxfColor a, DxfColor b) =>
            a == null
                ? b == null
                : b != null
                    && a.ColorMethod == b.ColorMethod
                    && a.ColorIndex == b.ColorIndex
                    && (a.ColorMethod != DxfColorMethod.ByColor || a.ColorValue == b.ColorValue);
    }

    /// <summary>
    /// The edits of the multileader styles, as AutoCAD's Multileader Style Manager (MLEADERSTYLE) makes them: each one undo
    /// step through <see cref="CadDocument.ApplyEdit"/>, refused where AutoCAD refuses it. A style changed gives its values to
    /// every multileader of it, but those a multileader has of its own.
    /// </summary>
    public static partial class CadMLeaderStyleEditor
    {
        /// <summary>
        /// Gets the multileader styles of a drawing, by name, letters of either case alike first: the entries of its dictionary
        /// ACAD_MLEADERSTYLE that are styles; none where it has none.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The names.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static IReadOnlyList<string> Styles(DxfDatabase database)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            var names = new List<string>();

            try
            {
                DxfDBDictionary styles = database.MLeaderStyleDictionary;

                if (styles != null)
                {
                    foreach (DxfDBDictionaryEntry entry in styles)
                    {
                        if (entry.Value is DxfMLeaderStyle)
                        {
                            names.Add(entry.Key);
                        }
                    }
                }
            }
            catch (InvalidOperationException exception)
            {
                GeometryHelperLog.Debug(
                    "CadMLeaderStyleEditor: the multileader styles were not read: " + exception.Message
                );
            }

            SortStyleNames(names);
            return names;
        }

        /// <summary>Sorts style names case-insensitively with an ordinal tie-break.</summary>
        internal static void SortStyleNames(List<string> names) =>
            names.Sort(
                (a, b) =>
                {
                    int byCase = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    return byCase != 0 ? byCase : string.CompareOrdinal(a, b);
                }
            );

        /// <summary>Finds a typed entry in a style dictionary by trimmed name.</summary>
        internal static T FindInDictionary<T>(DxfDBDictionary styles, string name)
            where T : class =>
            styles != null && name != null && styles.Contains(name.Trim()) ? styles[name.Trim()] as T : null;

        /// <summary>Gets the style of a name; null where the drawing has none.</summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">The name, letters of either case the same.</param>
        /// <returns>The style, or null.</returns>
        public static DxfMLeaderStyle Find(DxfDatabase database, string name) =>
            FindInDictionary<DxfMLeaderStyle>(database?.MLeaderStyleDictionary, name);

        private static string RawCurrent(DxfDatabase database)
        {
            try
            {
                return database.MLeaderstyle;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                return null;
            }
        }

        /// <summary>Gets the name of the current multileader style (CMLEADERSTYLE), as the dictionary spells it; Standard where the drawing names none it has.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The name.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static string Current(DxfDatabase database)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            DxfMLeaderStyle style = Find(database, RawCurrent(database));
            return style != null ? style.Name : "Standard";
        }

        /// <summary>
        /// Gets the handles of the multileaders drawn in a style: those of model space, the layouts and the blocks that name it,
        /// in the order of the blocks and their entities, as AutoCAD counts what keeps a style from being deleted.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">The style's name.</param>
        /// <returns>The handles.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static IReadOnlyList<string> Uses(DxfDatabase database, string name)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            return MLeadersIn(database, name).Select(m => m.Handle).ToList();
        }

        /// <summary>The multileaders drawn in a style, in the order of the blocks and their entities.</summary>
        private static List<DxfMLeader> MLeadersIn(DxfDatabase database, string name)
        {
            var found = new List<DxfMLeader>();
            string set = Find(database, name)?.Name;

            if (set == null)
            {
                return found;
            }

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                foreach (DxfEntity entity in block)
                {
                    if (
                        entity is DxfMLeader mleader
                        && string.Equals(StyleName(mleader), set, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        found.Add(mleader);
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// Makes a style current (CMLEADERSTYLE), as Set Current does, and gives MLEADERSCALE the style's scale, as AutoCAD 2021
        /// does each time the variable is set, to the style already current too: with MLEADERSCALE set to 2, a style of scale 5
        /// made current gives 5 again. An annotative style gives its scale too, which the variable reads as nought while the style
        /// is annotative (<see cref="ScaleVariable"/>). Refused where the drawing has no such style, or
        /// cannot hold the variables: a drawing with no CLASSES section to list DICTIONARYVAR in.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult SetCurrent(CadDocument document, string name)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            DxfMLeaderStyle style = Find(document.Database, name);

            if (style == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("cmd.common.no-mleader-style", name));
            }

            string set = style.Name;
            string raw = RawCurrent(document.Database);
            string old = Current(document.Database);
            double scale = style.Scale;
            double oldScale = document.Database.MLeaderscale;
            var planned = new List<CadEditRecord>();

            if (!string.Equals(raw, set, StringComparison.Ordinal))
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.SettingChanged, null, "CMLEADERSTYLE", old, set));
            }

            if (!scale.Equals(oldScale))
            {
                planned.Add(
                    new CadEditRecord(
                        CadEditRecordKind.SettingChanged,
                        null,
                        "MLEADERSCALE",
                        oldScale.ToString("R", CultureInfo.InvariantCulture),
                        scale.ToString("R", CultureInfo.InvariantCulture)
                    )
                );
            }

            if (planned.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            CadEditResult result = document.ApplyEdit("MLEADERSTYLE", planned, s =>
            {
                if (!string.Equals(RawCurrent(s.Database), set, StringComparison.Ordinal))
                {
                    s.Database.MLeaderstyle = set;
                }

                s.Database.MLeaderscale = scale;
            });
            return result.Succeeded
                ? result
                : CadEditResult.Refuse(
                    CadTexts.Format("error.mleader-style-editor.cannot-be-made-current", set, result.Message)
                );
        }

        /// <summary>Why a name cannot be given to a new dictionary style, in the words Add refuses it in; null where it can.</summary>
        internal static string WhyNotNewStyleName(string name, bool table, bool exists)
        {
            string trimmed = (name ?? string.Empty).Trim();

            if (trimmed.Length == 0)
            {
                return table
                    ? CadTexts.Get("error.mleader-style-editor.a-table-style-needs-a-name")
                    : CadTexts.Get("error.mleader-style-editor.a-multileader-style-needs-a-name");
            }

            if (!CadLayerEditor.IsLayerName(trimmed))
            {
                return CadTexts.Format("error.mleader-style-editor.the-name-has-a-letter-autocad", trimmed);
            }

            return !exists ? null
                : table ? CadTexts.Format("error.table-style-editor.table-style-already-exists", trimmed)
                : CadTexts.Format("error.mleader-style-editor.multileader-style-already-exists", trimmed);
        }

        /// <summary>Why a name cannot be given to a new style, in the words Add refuses it in: empty, with a letter AutoCAD does not take, or taken; null where it can.</summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">The name.</param>
        /// <returns>The reason, or null.</returns>
        internal static string WhyNotNew(DxfDatabase database, string name) =>
            WhyNotNewStyleName(name, false, Find(database, (name ?? string.Empty).Trim()) != null);

        /// <summary>
        /// Adds a style, as New of the Multileader Style Manager: a copy of the settings of another (Start with), under a name
        /// no style of the drawing has, letters of either case the same; the dictionary ACAD_MLEADERSTYLE made where the drawing
        /// has none, and the named object dictionary first where the drawing was written without it. A copy of an annotative
        /// style is annotative, as AutoCAD's New starts from the style's Annotative box.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The new name, as Detail notes.</param>
        /// <param name="from">The style whose settings it takes; where null or none, those of <see cref="StartingSettings"/>.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult Add(CadDocument document, string name, string from)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            string trimmed = (name ?? string.Empty).Trim();
            string why = WhyNotNew(document.Database, name);

            if (why != null)
            {
                return CadEditResult.Refuse(why);
            }

            CadMLeaderStyleSettings settings = StartingSettings(document.Database, from);
            document.EnsureNamedObjectsDictionary();

            if (document.Database.NamedObjectsDictionary == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Get("error.mleader-style-editor.this-drawing-format-does-not-support")
                );
            }

            // A multileader points at its style by handle: a style made is read by none, unless it is Standard, which a
            // multileader of a drawing that has none may name: those that name it are drawn again.
            bool standard = string.Equals(trimmed, "Standard", StringComparison.OrdinalIgnoreCase);
            var made = new CadEditRecord(CadEditRecordKind.TableChanged, null, "New multileader style", null, trimmed) // not translated: the name of an edit, read by programs
            {
                DrawsNothing = !standard,
            };
            return document.ApplyEdit("MLEADERSTYLE", new[] { made }, s =>
            {
                var style = new DxfMLeaderStyle();
                Dictionary(s.Database).SetAt(trimmed, style);
                Write(s.Database, style, settings);

                if (standard)
                {
                    TellReadersOf(s, made);
                }
            });
        }

        /// <summary>
        /// The settings a new style starts with: those of the style <paramref name="from"/>; where that is null or names none,
        /// those of the current style, as AutoCAD's New offers it under Start with; and in a drawing with no style, or where
        /// <paramref name="from"/> is a Standard the drawing lacks, those of the Standard AutoCAD gives it, text and arrows 4 in
        /// millimetres and 0.18 in inches.
        /// </summary>
        internal static CadMLeaderStyleSettings StartingSettings(DxfDatabase database, string from)
        {
            DxfMLeaderStyle source = string.IsNullOrEmpty(from) ? null : Find(database, from);

            if (source == null && !string.Equals(from, "Standard", StringComparison.OrdinalIgnoreCase))
            {
                source = Find(database, Current(database));
            }

            return source == null ? StandardSettings(database) : CadMLeaderStyleSettings.Of(source);
        }

        /// <summary>
        /// Writes the settings into a style, as OK of the Modify Multileader Style dialog, and gives every multileader of the
        /// style its values, those it has of its own kept (a value that differed from the style's before). Nothing is written,
        /// and nothing refused, where they are the style's already. MLEADERSCALE is left as it is, as AutoCAD 2021 leaves it
        /// for a new scale of the current style (measured in accoreconsole): a style that becomes annotative makes it read
        /// nought, and read what it held before once the style is not annotative (<see cref="ScaleVariable"/>).
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <param name="settings">The settings.</param>
        /// <returns>What came of it; refused for a text height not above nought, a size below nought, a text style or a linetype the drawing has not.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the settings are null.</exception>
        public static CadEditResult Apply(CadDocument document, string name, CadMLeaderStyleSettings settings)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            DxfMLeaderStyle style = Find(document.Database, name);

            if (style == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("cmd.common.no-mleader-style", name));
            }

            CadMLeaderStyleSettings old = CadMLeaderStyleSettings.Of(style);

            if (old.SameAs(settings))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            string wrong = Check(document.Database, settings);

            if (wrong != null)
            {
                return CadEditResult.Refuse(wrong);
            }

            string set = style.Name;
            List<DxfMLeader> uses = MLeadersIn(document.Database, set);
            var planned = new List<CadEditRecord>
            {
                // The multileaders drawn in the style follow as records of their own: only they are drawn again.
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Multileader style " + set, null, set) // not translated: the name of an edit, read by programs
                {
                    Redrawn = Array.Empty<CadEditRecord>(),
                },
            };
            PlanReaders(document, uses, "Multileader style", set, planned); // not translated: written into the drawing, or the name of an edit

            return document.ApplyEdit("MLEADERSTYLE", planned, s =>
            {
                Write(s.Database, Find(s.Database, set), settings);

                foreach (DxfMLeader mleader in uses)
                {
                    if (!s.IsHandled(mleader.Handle))
                    {
                        Restyle(mleader, old);
                    }
                }
            });
        }

        /// <summary>
        /// Deletes a style, as Delete of the Multileader Style Manager: refused for Standard, the current style and a style a
        /// multileader is drawn in, as AutoCAD greys Delete for them.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult Delete(CadDocument document, string name)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            string reason = WhyNotDeleted(document.Database, name);

            if (reason != null)
            {
                return CadEditResult.Refuse(reason);
            }

            string set = Find(document.Database, name).Name;
            return document.ApplyEdit(
                "MLEADERSTYLE",
                new[]
                {
                    // Only a style no multileader is drawn in is deleted.
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Delete multileader style", set, null) // not translated: the name of an edit, read by programs
                    {
                        DrawsNothing = true,
                    },
                },
                s => s.Database.MLeaderStyleDictionary.Remove(set)
            );
        }

        /// <summary>
        /// Renames a style with the multileaders drawn in it, as -RENAME multileadeRstyle does: the entry of the dictionary
        /// ACAD_MLEADERSTYLE takes the new name, which the multileaders follow since they point at the style by its handle, and
        /// the current style (CMLEADERSTYLE) names it where it was the one renamed. Standard keeps its name.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name, letters of either case the same.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>What came of it; the name it has already is done with nothing written.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult Rename(CadDocument document, string name, string newName)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            DxfMLeaderStyle style = Find(document.Database, name);

            if (style == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("cmd.common.no-mleader-style", (name ?? string.Empty)));
            }

            string set = style.Name;
            string wanted = (newName ?? string.Empty).Trim();

            if (string.Equals(set, "Standard", StringComparison.OrdinalIgnoreCase))
            {
                return CadEditResult.Refuse(
                    CadTexts.Get("error.mleader-style-editor.the-standard-style-cannot-be-renamed")
                );
            }

            if (!CadLayerEditor.IsLayerName(wanted))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.mleader-style-editor.invalid-multileader-style-name"));
            }

            if (string.Equals(wanted, set, StringComparison.Ordinal))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            if (
                !string.Equals(wanted, set, StringComparison.OrdinalIgnoreCase)
                && document.Database.MLeaderStyleDictionary.Contains(wanted)
            )
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.mleader-style-editor.multileader-style-already-exists", wanted)
                );
            }

            bool current = string.Equals(Current(document.Database), set, StringComparison.Ordinal);
            return document.ApplyEdit(
                "RENAME",
                new[]
                {
                    // The multileaders point at the style by its handle: nothing drawn names it.
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rename multileader style", set, wanted) // not translated: the name of an edit, read by programs
                    {
                        DrawsNothing = true,
                    },
                },
                s =>
                {
                    s.Database.MLeaderStyleDictionary.SetName(set, wanted);

                    if (current)
                    {
                        s.Database.MLeaderstyle = wanted;
                    }
                }
            );
        }

        /// <summary>Gets why a style may not be deleted, as Delete is greyed: Standard, the current style, a style a multileader uses; null where it may.</summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">The style's name.</param>
        /// <returns>The reason, or null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static string WhyNotDeleted(DxfDatabase database, string name)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            DxfMLeaderStyle style = Find(database, name);

            if (style == null)
            {
                return CadTexts.Format("cmd.common.no-mleader-style", name);
            }

            if (string.Equals(style.Name, "Standard", StringComparison.OrdinalIgnoreCase))
            {
                return CadTexts.Get("error.mleader-style-editor.the-standard-multileader-style-cannot-be");
            }

            if (string.Equals(style.Name, Current(database), StringComparison.OrdinalIgnoreCase))
            {
                return CadTexts.Get("error.mleader-style-editor.the-current-multileader-style-cannot-be");
            }

            int uses = Uses(database, style.Name).Count;
            return uses > 0
                ? CadTexts.Plural("error.mleader-style-editor.is-in-use-by-multileaders-and", uses, style.Name)
                : null;
        }

        /// <summary>
        /// Adds the Standard of the drawing's units (<see cref="MakeStandard(DxfDatabase, bool)"/>) where the drawing has no
        /// multileader style of that name, as AutoCAD's drawing always has it; one undo step, nothing where it has one. The
        /// current style stays as it is where it names a style the drawing has, else Standard is made current.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult AddStandard(CadDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (Find(document.Database, "Standard") != null)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            document.EnsureNamedObjectsDictionary();

            if (document.Database.NamedObjectsDictionary == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Get("error.mleader-style-editor.this-drawing-format-does-not-support")
                );
            }

            CadEditRecord made = NewStandardRecord();
            return document.ApplyEdit("MLEADERSTYLE", new[] { made }, s =>
            {
                string previous = RawCurrent(s.Database);
                MakeStandard(s.Database);

                // The current style stays where it names a style the drawing has; Standard is current only where it names none.
                if (!string.IsNullOrEmpty(previous) && Find(s.Database, previous) != null)
                {
                    s.Database.MLeaderstyle = previous;
                }

                TellReadersOf(s, made);
            });
        }

        private static CadMLeaderStyleSettings StandardSettings(DxfDatabase database, bool template = false)
        {
            var settings = new CadMLeaderStyleSettings();

            if (database.Measurement != DxfMeasurementValue.English)
            {
                // acadiso.dwt's Standard keeps the landing 8 and the break 3.75 of the settings; a drawing read with no style is
                // given AutoCAD's no-style Standard, whose landing and break are the imperial ones even in millimetres.
                settings.ArrowSize = 4.0;
                settings.TextHeight = 4.0;

                if (!template)
                {
                    settings.LandingDistance = 0.36;
                    settings.BreakSize = 0.125;
                }
            }
            else
            {
                settings.ArrowSize = 0.18;
                settings.BreakSize = 0.125;
                settings.LandingDistance = 0.36;
                settings.TextHeight = 0.18;
                settings.LandingGap = 0.09;
            }

            if (!template)
            {
                settings.RightAttachment = DxfTextAttachmentType.AttachmentBottomOfTopLine;
            }

            settings.TextStyle = CadTextStyleEditor.DefaultOrCurrent(database);
            return settings;
        }

        /// <summary>
        /// Makes the multileader style Standard and makes it current, for MLEADER in a drawing with no style to draw in, as
        /// AutoCAD 2021's drawing always has one. A drawing made with no template (<paramref name="template"/> false) is given
        /// the Standard AutoCAD gives a drawing it reads with no style, as measured in accoreconsole: text and arrows 4 in
        /// millimetres (MEASUREMENT 1) or 0.18 in inches, a landing of 0.36 and a break of 0.125 in both, a gap of 2 or 0.09, and the
        /// right attachment 178 = 6 (underline top line). A new drawing of the presenter's template (<paramref name="template"/>
        /// true) is given AutoCAD's templates' Standard: acadiso.dwt's in millimetres (text and arrows 4, landing 8, gap 2,
        /// break 3.75), acad.dwt's in inches (text and arrows 0.18, landing 0.36, gap 0.09, break 0.125), both with the right
        /// attachment 178 = 1 (middle of the top line). The template's drawing also holds the style Annotative, as AutoCAD's two
        /// templates do (measured in accoreconsole): Standard of the same values, made annotative. Both are described "Standard"
        /// (group 3) with an align space (group 46) of 4 in millimetres and 0.18 in inches, as the templates have them.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="template">Whether it is a new drawing of the presenter's own template, which takes the template's Standard and Annotative.</param>
        internal static void MakeStandard(DxfDatabase database, bool template = false)
        {
            if (database.NamedObjectsDictionary == null)
            {
                return;
            }

            var style = new DxfMLeaderStyle();
            Dictionary(database).SetAt("Standard", style);
            Write(database, style, StandardSettings(database, template));

            if (template)
            {
                CadMLeaderStyleSettings annotative = StandardSettings(database, true);
                annotative.Annotative = true;
                var made = new DxfMLeaderStyle();
                Dictionary(database).SetAt("Annotative", made);
                Write(database, made, annotative);
                DescribeAsTemplates(database, style);
                DescribeAsTemplates(database, made);
            }

            database.MLeaderstyle = "Standard";
        }

        /// <summary>
        /// Writes the description and the align space of AutoCAD's templates into a style of a new drawing: the library has no
        /// property for either, so their groups 3 and 46 are set in the record.
        /// </summary>
        private static void DescribeAsTemplates(DxfDatabase database, DxfMLeaderStyle style) =>
            style.Item.File.SetValues(
                style.Item,
                new[]
                {
                    new KeyValuePair<int, string>(3, "Standard"),
                    new KeyValuePair<int, string>(
                        46,
                        database.Measurement == DxfMeasurementValue.English ? "0.18" : "4.0"
                    ),
                },
                new[] { 3, 46 },
                false
            );

        /// <summary>
        /// The record of the style Standard made where the drawing has none (MLEADER's first multileader, the Manager's New,
        /// MCP's <c>add_mleader</c>). A multileader names its style by handle, so none of the drawing can read a style that was
        /// not there: the record draws again only the multileaders that name it once it is made (<see cref="TellReadersOf"/>),
        /// which are none, and no display list is dropped.
        /// </summary>
        internal static CadEditRecord NewStandardRecord() =>
            new CadEditRecord(CadEditRecordKind.TableChanged, null, "New multileader style", null, "Standard"); // not translated: the name of an edit, read by programs

        /// <summary>
        /// Sets <see cref="CadEditRecord.Redrawn"/> of the record of the style Standard made, once the edit has made it: the
        /// multileaders that name it, in a space or in a block, as <see cref="ReadersOf"/> finds them.
        /// </summary>
        /// <param name="scope">The edit's scope.</param>
        /// <param name="made">The record, <see cref="NewStandardRecord"/> or the record of a style of the name Standard.</param>
        internal static void TellReadersOf(CadEditScope scope, CadEditRecord made) =>
            made.Redrawn = ReadersOf(scope.Document, "Standard", made.Property);

        /// <summary>
        /// Makes the multileader style Standard as <see cref="MakeStandard(DxfDatabase, bool)"/> does, in an edit whose record is
        /// <paramref name="made"/>, and tells the record which multileaders read it.
        /// </summary>
        internal static void MakeStandard(CadEditScope scope, CadEditRecord made)
        {
            MakeStandard(scope.Database);
            TellReadersOf(scope, made);
        }

        /// <summary>
        /// The multileaders of every space and block that name a style, as the records of <see cref="CadEditRecord.Redrawn"/>: each
        /// one in a space as itself, each one in a block as the INSERTs that draw the block.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The style's name.</param>
        /// <param name="label">The words of the edit the records carry.</param>
        internal static List<CadEditRecord> ReadersOf(CadDocument document, string name, string label)
        {
            var reading = new List<KeyValuePair<DxfBlockTableRecord, DxfEntity>>();

            foreach (DxfBlockTableRecord block in document.Database.BlockTable)
            {
                foreach (DxfEntity entity in block)
                {
                    if (
                        entity is DxfMLeader mleader
                        && string.Equals(StyleName(mleader), name, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        reading.Add(new KeyValuePair<DxfBlockTableRecord, DxfEntity>(block, mleader));
                    }
                }
            }

            return CadDimStyleEditor.Redrawn(document, reading, label, false);
        }

        /// <summary>The Standard <see cref="MakeStandard(DxfDatabase, bool)"/> adds, made apart from the drawing, as a preview lays out a multileader in it.</summary>
        internal static DxfMLeaderStyle StandardApart(DxfDatabase database)
        {
            CadMLeaderStyleSettings settings = StandardSettings(database);
            var style = new DxfMLeaderStyle
            {
                ArrowSize = settings.ArrowSize,
                BreakSize = settings.BreakSize,
                DoglegLength = settings.LandingDistance,
                TextHeight = settings.TextHeight,
                LandingGap = settings.LandingGap,
            };
            style.SetTextAttachmentType(settings.LeftAttachment, DxfLeaderDirectionType.LeftLeader);
            style.SetTextAttachmentType(settings.RightAttachment, DxfLeaderDirectionType.RightLeader);
            return style;
        }

        /// <summary>
        /// The MLEADERSCALE a style gives when it is made current, as AutoCAD 2021 sets it: the style's scale, nought for an
        /// annotative style.
        /// </summary>
        internal static double ScaleOf(DxfMLeaderStyle style) =>
            style.Annotative == DxfAnnotativeStates.True ? 0.0 : style.Scale;

        /// <summary>
        /// MLEADERSCALE as AutoCAD 2021 reads it: the value the drawing keeps (<see cref="DxfDatabase.MLeaderscale"/>, set by the
        /// variable and by Set Current), nought while the current style is annotative. The kept value is not lost then: ticking
        /// Annotative off gives it back, and a file keeps it (measured in accoreconsole: with 4 set and the current style
        /// annotative, <c>getvar</c> says 0 and the saved DICTIONARYVAR says 4).
        /// </summary>
        /// <param name="database">The drawing.</param>
        internal static double ScaleVariable(DxfDatabase database) =>
            CurrentIsAnnotative(database) ? 0.0 : database.MLeaderscale;

        /// <summary>Whether the current multileader style (CMLEADERSTYLE) is annotative: the one MLEADERSCALE then reads as nought.</summary>
        /// <param name="database">The drawing.</param>
        internal static bool CurrentIsAnnotative(DxfDatabase database) =>
            Find(database, RawCurrent(database))?.Annotative == DxfAnnotativeStates.True;

        /// <summary>
        /// The scale MLEADER gives a new multileader, as AutoCAD 2021 gives it: MLEADERSCALE where it is above nought, whatever
        /// the style's scale; with nought, one over the scale of the viewport it is drawn through where its style is not
        /// annotative (2 through a viewport of 1:2), else 1.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="style">The style it is drawn in.</param>
        /// <param name="through">The viewport model space is worked through; null for none.</param>
        internal static double NewScale(DxfDatabase database, DxfMLeaderStyle style, DxfViewport through)
        {
            double set = ScaleVariable(database);

            if (set > 0.0 && !double.IsInfinity(set))
            {
                return set;
            }

            double paper = through == null ? 0.0 : through.CustomScale;
            return style.Annotative != DxfAnnotativeStates.True && paper > 0.0 && !double.IsInfinity(1.0 / paper)
                ? 1.0 / paper
                : 1.0;
        }

        /// <summary>
        /// Makes a multileader in a style as MLEADER draws one, not yet added: its arrow at a point, its words of the style's
        /// height times the scale with their landing at another, the landing gap, the dogleg and the arrows the style's; added
        /// to the drawing, it is to be given the rest of the style by <see cref="DxfMLeader.SetFromStyle"/>.
        /// </summary>
        /// <param name="style">The style.</param>
        /// <param name="scale">The scale, above nought.</param>
        /// <param name="arrow">Where the arrow points.</param>
        /// <param name="landing">Where the leader lands.</param>
        /// <param name="words">The words; null or empty for a style of no content.</param>
        /// <returns>The multileader.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the style is null.</exception>
        internal static DxfMLeader Make(
            DxfMLeaderStyle style,
            double scale,
            GeoPoint3 arrow,
            GeoPoint3 landing,
            string words
        )
        {
            if (style == null)
            {
                throw new ArgumentNullException(nameof(style));
            }

            var mleader = new DxfMLeader();

            if (scale != 1.0)
            {
                mleader.Scale = scale;
            }

            mleader.EnableLanding = style.EnableLanding;
            mleader.EnableDogleg = style.EnableDogleg;
            mleader.LandingGap = style.LandingGap;
            mleader.DoglegLength = style.DoglegLength;
            mleader.ArrowSize = style.ArrowSize;

            if (!string.IsNullOrEmpty(words))
            {
                // The words stand past the dogleg (when enabled) and the gap, to the right of a landing on the right of the arrow
                // and to the left (held at their right) of one on its left, as AutoCAD 2021 sets them (probe GHAQ): a landing at
                // (150, 150) of a style with a dogleg of 0.36 and a gap of 0.09 has the words held at (150.45, 150.09). Land puts them there.
                double side = landing.X >= arrow.X ? 1.0 : -1.0;
                double dogleg = style.EnableDogleg ? style.DoglegLength : 0.0;
                double back = (style.LandingGap + dogleg) * scale;
                mleader.MText = new DxfMText
                {
                    Contents = words,
                    Location = new GeoPoint3(
                        landing.X + side * back,
                        landing.Y + style.TextHeight * scale / 2.0,
                        landing.Z
                    ),
                    TextHeight = style.TextHeight * scale,
                    Attachment = side > 0.0 ? DxfAttachmentPoint.TopLeft : DxfAttachmentPoint.TopRight,
                };
                return mleader;
            }

            // A style of a block is given its leader once the block is placed (PlaceBlock). One of no content is landed at the
            // landing, its dogleg away from the arrow, as AutoCAD 2021's MLEADER lands it (probe xref-bind: leader 10 at the
            // landing, 11 along +x for a landing on the right).
            if (style.ContentType != DxfContentType.BlockContent || style.Block == null)
            {
                int line = mleader.AddLeaderLine(landing);
                mleader.AddFirstVertex(line, arrow);
                mleader.SetDogleg(
                    mleader.GetLeaderIndex(line),
                    new GeoVector3(landing.X >= arrow.X ? 1.0 : -1.0, 0.0, 0.0)
                );
            }

            return mleader;
        }

        /// <summary>A multileader made by <see cref="Make"/> and, where it holds words, given its leader and landed by <see cref="LandWords"/>, as the preview draws it.</summary>
        internal static DxfMLeader MakeLanded(
            DxfMLeaderStyle style,
            double scale,
            GeoPoint3 arrow,
            GeoPoint3 landing,
            string words,
            DxfDatabase database = null
        )
        {
            DxfMLeader mleader = Make(style, scale, arrow, landing, words);
            LandWords(mleader, arrow, landing, database, style);
            return mleader;
        }

        /// <summary>
        /// The angle step in degrees for a <see cref="DxfAngleConstraint"/> (15, 30, 45, 60, 90, 180; 0 for <see cref="DxfAngleConstraint.DegreesAny"/>).
        /// </summary>
        internal static double ConstraintDegrees(DxfAngleConstraint constraint)
        {
            switch (constraint)
            {
                case DxfAngleConstraint.Degrees015:
                    return 15.0;
                case DxfAngleConstraint.Degrees030:
                    return 30.0;
                case DxfAngleConstraint.Degrees045:
                    return 45.0;
                case DxfAngleConstraint.Degrees060:
                    return 60.0;
                case DxfAngleConstraint.Degrees090:
                    return 90.0;
                case DxfAngleConstraint.DegreesHorz:
                    return 180.0;
                default:
                    return 0.0;
            }
        }

        /// <summary>Counts unescaped <c>\P</c> paragraph breaks in MText contents.</summary>
        internal static int ParagraphBreaks(string contents)
        {
            int breaks = 0;

            for (int i = 0; contents != null && i + 1 < contents.Length; i++)
            {
                if (contents[i] == '\\')
                {
                    if (contents[i + 1] == 'P')
                    {
                        breaks++;
                    }

                    i++;
                }
            }

            return breaks;
        }

        /// <summary>
        /// Measures multileader MText words using <see cref="CadDimensionWords"/>, returning true when the
        /// drawing's font produced a measurement (<paramref name="tall"/> being its ink-box <c>ActualHeight</c> and
        /// <paramref name="depth"/> its last line's baseline depth, as AutoCAD 2021's MLEADER uses). When the font cannot
        /// be read, falls back to the 0.7 × height per character width estimate (matching <see cref="CadDimensionWords"/>)
        /// with zero <paramref name="tall"/> and <paramref name="depth"/> and returns false.
        /// </summary>
        internal static bool MeasureMLeaderWords(
            DxfDatabase database,
            string textStyleName,
            string contents,
            double height,
            out double width,
            out double tall,
            out double depth
        )
        {
            width = 0.0;
            tall = 0.0;
            depth = 0.0;
            string font = string.IsNullOrEmpty(textStyleName) ? "Standard" : textStyleName;
            DxfTextStyleTableRecord textStyle =
                database != null && database.TextStyleTable.Has(font) ? database.TextStyleTable[font] : null;

            if (
                textStyle != null
                && CadDimensionWords.TryMeasure(textStyle, contents, height, out width, out tall, out _, out depth)
            )
            {
                return true;
            }

            width = EstimateWordsWidth(contents, height, textStyle);
            tall = 0.0;
            depth = 0.0;
            return false;
        }

        private static double EstimateWordsWidth(string contents, double height, DxfTextStyleTableRecord textStyle)
        {
            if (string.IsNullOrEmpty(contents) || !(height > 0.0) || double.IsInfinity(height))
            {
                return 0.0;
            }

            double factor = 1.0;

            if (textStyle != null)
            {
                try
                {
                    if (textStyle.XScale > 0.0 && !double.IsInfinity(textStyle.XScale))
                    {
                        factor = textStyle.XScale;
                    }
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException || exception is ArgumentException)
                {
                    factor = 1.0;
                }
            }

            CadMTextContent parsed = CadMTextContent.Parse(contents, height, factor);
            int maxChars = 0;

            foreach (CadMTextParagraph paragraph in parsed.Paragraphs)
            {
                int count = 0;

                foreach (CadMTextRun run in paragraph.Runs)
                {
                    if (!string.IsNullOrEmpty(run.Text))
                    {
                        count += run.Text.Length;
                    }
                }

                if (count > maxChars)
                {
                    maxChars = count;
                }
            }

            return 0.7 * height * factor * maxChars;
        }

        /// <summary>
        /// Total height of MText with paragraph breaks and optional last-line descender <paramref name="depth"/>,
        /// using the font-measured ink-box height <paramref name="measuredTall"/> when available at default line spacing,
        /// also returning <paramref name="baseStack"/> (height plus paragraph spacing without descender).
        /// </summary>
        internal static double TextStackHeight(
            string contents,
            double height,
            double lineSpacingFactor,
            double depth,
            out double baseStack,
            double measuredTall = 0.0
        )
        {
            double spacing = lineSpacingFactor >= 0.25 && lineSpacingFactor <= 4.0 ? lineSpacingFactor : 1.0;
            double descender = depth > 0.0 ? depth : 0.0;

            if (measuredTall > 0.0 && Math.Abs(spacing - 1.0) <= 1E-9)
            {
                baseStack = Math.Max(height, measuredTall - descender);
                return measuredTall;
            }

            int breaks = ParagraphBreaks(contents);
            baseStack = height + (breaks * 5.0 / 3.0 * height * spacing);
            return baseStack + descender;
        }

        /// <summary>
        /// Vertical distance from the top of MText down to where a horizontal leader lands for <paramref name="attachment"/>,
        /// matching AutoCAD 2021 across all 9 side attachment types (0..8) for single- and multi-line text.
        /// </summary>
        internal static double TextAttachmentBelow(
            DxfTextAttachmentType attachment,
            string contents,
            double height,
            double lineSpacingFactor,
            double depth,
            double measuredTall = 0.0
        )
        {
            double whole = TextStackHeight(
                contents,
                height,
                lineSpacingFactor,
                depth,
                out double baseStack,
                measuredTall
            );
            double descender = depth > 0.0 ? depth : 0.0;
            double line = height + descender;

            switch (attachment)
            {
                case DxfTextAttachmentType.AttachmentTopOfTop:
                    return 0.0;
                case DxfTextAttachmentType.AttachmentMiddleOfTop:
                    return line / 2.0;
                case DxfTextAttachmentType.AttachmentMiddle:
                    return whole / 2.0;
                case DxfTextAttachmentType.AttachmentMiddleOfBottom:
                    return whole - (line / 2.0);
                case DxfTextAttachmentType.AttachmentBottomOfBottom:
                    return whole;
                case DxfTextAttachmentType.AttachmentBottomLine:
                    return baseStack + Math.Max(descender, height / 5.0);
                case DxfTextAttachmentType.AttachmentBottomOfTopLine:
                case DxfTextAttachmentType.AttachmentAllLine:
                    return height + Math.Max(descender, height / 5.0);
                case DxfTextAttachmentType.AttachmentBottomOfTop:
                    return line;
                default:
                    return line / 2.0;
            }
        }

        /// <summary>
        /// Gives a multileader of words, made by <see cref="Make"/>, its leader and lands it as AutoCAD 2021's MLEADER does:
        /// horizontally with dogleg, gap, left/right attachment offset, underline-all (<c>\L</c>), and
        /// <see cref="DxfMLeaderStyle.TextAlignAlwaysLeft"/>; or vertically (<see cref="DxfTextAttachmentDirection.AttachmentVertical"/>)
        /// with no horizontal dogleg, <c>CONTEXT_DATA</c> base point (group 10) at the landing (above) or below the text less
        /// the gap (below), and text centred (or left-aligned when <c>TextAlignAlwaysLeft</c> is set) above or below the landing.
        /// </summary>
        internal static void LandWords(
            DxfMLeader mleader,
            GeoPoint3 arrow,
            GeoPoint3 landing,
            DxfDatabase database = null,
            DxfMLeaderStyle style = null,
            GeoPoint3? sideReference = null,
            Tolerance? tolerance = null
        )
        {
            DxfMText words = mleader.MText;

            if (words == null)
            {
                return;
            }

            DxfMLeaderStyle resolved = style
                ?? (
                    database != null && !string.IsNullOrEmpty(mleader.MLeaderStyle)
                        ? Find(database, mleader.MLeaderStyle)
                        : null
                );
            bool alwaysLeft = resolved != null && resolved.TextAlignAlwaysLeft;
            DxfTextAttachmentDirection direction =
                mleader.IsResident || resolved == null
                    ? mleader.TextAttachmentDirection
                    : resolved.TextAttachmentDirection;
            double height = words.TextHeight;
            MeasureMLeaderWords(
                database,
                words.TextStyleName,
                words.Contents,
                height,
                out double width,
                out double tall,
                out double depth
            );
            GeoPoint3 approach = sideReference ?? arrow;
            double equalPoint = (tolerance ?? Tolerance.Default).EqualPoint;

            if (direction == DxfTextAttachmentDirection.AttachmentVertical)
            {
                if (!mleader.IsResident && mleader.TextAttachmentDirection != direction)
                {
                    mleader.TextAttachmentDirection = direction;
                }

                bool above = landing.Y >= approach.Y - equalPoint;
                double gap = mleader.LandingGap * mleader.Scale;
                double whole = TextStackHeight(words.Contents, height, words.LineSpacingFactor, depth, out _, tall);
                double textX = alwaysLeft ? landing.X - (width / 2.0) : landing.X;
                double textY = above ? landing.Y + gap + whole : landing.Y - gap;
                var contentBase = new GeoPoint3(
                    landing.X,
                    above ? landing.Y : landing.Y - (2.0 * gap) - whole,
                    landing.Z
                );
                var textLocation = new GeoPoint3(textX, textY, landing.Z);
                words.Attachment = alwaysLeft ? DxfAttachmentPoint.TopLeft : DxfAttachmentPoint.TopCenter;

                // Depends on GeometryHelper DxfMLeader.MText/Based semantics while loose (no leaders) and vertical (271 != 0):
                // clearing MText first makes the first assignment (first = true) write CONTEXT_DATA 10 = contentBase,
                // and the second assignment (had = true) updates MText 12 = textLocation without moving 10 (probe2b:105/223/577).
                words.Location = contentBase;
                mleader.MText = null;
                mleader.MText = words;
                words.Location = textLocation;
                mleader.MText = words;

                int leader = mleader.AddLeader();
                int line = mleader.AddLeaderLine(leader);
                mleader.AddFirstVertex(line, landing);
                mleader.AddFirstVertex(line, arrow);

                if (!above)
                {
                    mleader.SetDogleg(leader, new GeoVector3(-1.0, 0.0, 0.0));
                }

                return;
            }

            double side = landing.X >= approach.X - equalPoint ? 1.0 : -1.0;
            DxfLeaderDirectionType leaderSide =
                side > 0.0 ? DxfLeaderDirectionType.LeftLeader : DxfLeaderDirectionType.RightLeader;
            DxfTextAttachmentType attachment =
                mleader.IsResident || resolved == null
                    ? mleader.GetTextAttachmentType(leaderSide)
                    : resolved.GetTextAttachmentType(leaderSide);

            if (
                attachment == DxfTextAttachmentType.AttachmentAllLine
                && !string.IsNullOrEmpty(words.Contents)
                && !words.Contents.StartsWith("\\L", StringComparison.Ordinal)
            )
            {
                words.Contents = "\\L" + words.Contents;
            }

            double below = TextAttachmentBelow(
                attachment,
                words.Contents,
                height,
                words.LineSpacingFactor,
                depth,
                tall
            );
            double dogleg = mleader.EnableDogleg ? mleader.DoglegLength : 0.0;
            double back = (mleader.LandingGap + dogleg) * mleader.Scale;
            double horizontalX;

            if (side > 0.0)
            {
                horizontalX = landing.X + back;
                words.Attachment = DxfAttachmentPoint.TopLeft;
            }
            else if (alwaysLeft)
            {
                horizontalX = landing.X - back - width;
                words.Attachment = DxfAttachmentPoint.TopLeft;
            }
            else
            {
                horizontalX = landing.X - back;
                words.Attachment = DxfAttachmentPoint.TopRight;
            }

            words.Location = new GeoPoint3(horizontalX, landing.Y + below, landing.Z);
            mleader.MText = words;
            mleader.AddMadeLeader(arrow, landing, new GeoVector3(side, 0.0, 0.0));
        }

        /// <summary>
        /// Places the block of a multileader of block content, appended, as AutoCAD 2021's MLEADER places it, and gives it its
        /// leader from the arrow: the block's box, scaled, met on its side towards the arrow at the end of the dogleg from the
        /// landing, its middle on the landing's line; the circle of radius 5 of TAG, landed at (20, 10, 0) with a dogleg of 0.36
        /// from an arrow at the origin, is placed at (25.36, 10, 0), as AutoCAD 2021 placed it.
        /// </summary>
        internal static void PlaceBlock(
            DxfMLeader mleader,
            DxfBlockTableRecord block,
            GeoPoint3 arrow,
            GeoPoint3 landing
        )
        {
            mleader.BlockContent = block;
            double side = landing.X >= arrow.X ? 1.0 : -1.0;
            double scale = mleader.BlockScale.X * mleader.Scale;
            double dogleg = mleader.EnableDogleg ? mleader.DoglegLength * mleader.Scale : 0.0;

            if (mleader.BlockConnectionType == DxfBlockConnectionType.ConnectBase)
            {
                mleader.BlockPosition = new GeoPoint3(landing.X + side * dogleg, landing.Y, landing.Z);
                mleader.AddLeaderLine(arrow);
                return;
            }

            double minX = 0.0;
            double maxX = 0.0;
            double minY = 0.0;
            double maxY = 0.0;
            bool boxed = false;

            foreach (DxfEntity entity in block)
            {
                GeoAabb3 box;

                try
                {
                    box = entity.GeometricExtents;
                }
                catch (InvalidOperationException)
                {
                    continue;
                }

                // The attribute definitions are not drawn: the values the multileader gives them are.
                if (entity is DxfAttributeDefinition)
                {
                    continue;
                }

                minX = boxed ? Math.Min(minX, box.Min.X) : box.Min.X;
                maxX = boxed ? Math.Max(maxX, box.Max.X) : box.Max.X;
                minY = boxed ? Math.Min(minY, box.Min.Y) : box.Min.Y;
                maxY = boxed ? Math.Max(maxY, box.Max.Y) : box.Max.Y;
                boxed = true;
            }

            double meet = side > 0.0 ? minX : maxX;
            mleader.BlockPosition = new GeoPoint3(
                landing.X + side * dogleg - scale * meet,
                landing.Y - scale * (minY + maxY) / 2.0,
                landing.Z
            );
            mleader.AddLeaderLine(arrow);
        }

        /// <summary>Adds the presenter's metric Standard where the drawing has no multileader style of that name; within an edit.</summary>
        internal static void EnsureStandard(DxfDatabase database)
        {
            if (Find(database, "Standard") != null || database.NamedObjectsDictionary == null)
            {
                return;
            }

            var style = new DxfMLeaderStyle();
            Dictionary(database).SetAt("Standard", style);
            Write(database, style, new CadMLeaderStyleSettings());
        }

        /// <summary>
        /// Makes the sample multileader of the Manager's preview: a drawing of its own whose one style, Standard, has the
        /// settings (its text style Standard given the font of the one they name in the drawing edited, its leaders ByBlock),
        /// and a multileader of the words "Default Text" in it, its arrow at the origin and its landing 6 by 4 text heights up
        /// to the right, made as MLEADER makes one; with no landing where the settings leave it out (its dogleg not drawn, the
        /// leader line running on to the words).
        /// </summary>
        /// <param name="source">The drawing edited, whose text style's font the words take; null for Standard's own.</param>
        /// <param name="settings">The settings of the style.</param>
        /// <returns>The drawing of the sample; of no multileader where the settings do not make a style.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public static DxfDatabase Sample(DxfDatabase source, CadMLeaderStyleSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            var database = new DxfDatabase("AC1027");

            try
            {
                CadTextStyleEditor.CopyPreviewTextStyle(database, source, settings.TextStyle, "Standard");

                var style = new DxfMLeaderStyle();
                Dictionary(database).SetAt("Standard", style);
                CadMLeaderStyleSettings shown = settings.Clone();
                shown.TextStyle = "Standard";
                shown.LeaderLinetype = "ByBlock";

                // The block of a style of block content copied in, to be drawn at the landing.
                if (
                    shown.ContentType == DxfContentType.BlockContent
                    && source != null
                    && !string.IsNullOrEmpty(shown.BlockName)
                    && source.BlockTable.Has(shown.BlockName)
                )
                {
                    CadSymbolCopy.BlockDefinition(database, source, shown.BlockName);
                }
                else
                {
                    shown.BlockName = string.Empty;
                }

                // A user arrow, a block of the drawing edited, copied in to be drawn at the arrow.
                if (CadArrowheads.BlockOf(shown.Arrowhead) == null)
                {
                    CadSymbolCopy.BlockDefinition(database, source, shown.Arrowhead);
                }

                Write(database, style, shown);

                double size =
                    settings.TextHeight > 0.0 && !double.IsInfinity(settings.TextHeight) ? settings.TextHeight : 2.5;
                string words = settings.ContentType == DxfContentType.MTextContent ? "Default Text" : null; // not translated: written into the drawing, or the name of an edit
                DxfMLeader mleader = Make(
                    style,
                    style.Scale > 0.0 && !double.IsInfinity(style.Scale) ? style.Scale : 1.0,
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(6.0 * size, 4.0 * size, 0),
                    words
                );
                database.ModelSpace.AppendEntity(mleader);

                DxfBlockTableRecord shownBlock = style.ContentType == DxfContentType.BlockContent ? style.Block : null;

                if (shownBlock != null)
                {
                    mleader.BlockContent = shownBlock;
                }

                mleader.SetFromStyle();

                // A style that leaves the landing out draws none, as AutoCAD's MLEADER does: the leader line runs on to the words or block.
                if (!settings.IncludeLanding)
                {
                    mleader.EnableDogleg = false;
                }

                if (words != null)
                {
                    LandWords(mleader, new GeoPoint3(0, 0, 0), new GeoPoint3(6.0 * size, 4.0 * size, 0), database);
                }

                if (shownBlock != null)
                {
                    PlaceBlock(mleader, shownBlock, new GeoPoint3(0, 0, 0), new GeoPoint3(6.0 * size, 4.0 * size, 0));
                }
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                GeometryHelperLog.Debug(
                    "CadMLeaderStyleEditor: the sample multileader was not made: " + exception.Message
                );
            }

            return database;
        }

        /// <summary>Why settings cannot be written into a drawing; null where they can.</summary>
        private static string Check(DxfDatabase database, CadMLeaderStyleSettings settings)
        {
            bool Size(double value) => value >= 0.0 && !double.IsInfinity(value);

            if (!(settings.TextHeight > 0.0) || double.IsInfinity(settings.TextHeight))
            {
                return CadTexts.Get("cmd.mleader-style-editor.text-height-must-be-a-number");
            }

            if (
                !Size(settings.ArrowSize)
                || !Size(settings.BreakSize)
                || !Size(settings.LandingDistance)
                || !Size(settings.LandingGap)
                || !Size(settings.Scale)
            )
            {
                return CadTexts.Get("cmd.mleader-style-editor.sizes-and-the-scale-must-be");
            }

            if (settings.MaxLeaderPoints != 0 && settings.MaxLeaderPoints < 2)
            {
                return CadTexts.Get("cmd.mleader-style-editor.maximum-leader-points-must-be-2");
            }

            if (!database.TextStyleTable.Has(settings.TextStyle ?? string.Empty))
            {
                return CadTexts.Format("cmd.common.no-text-style", settings.TextStyle);
            }

            if (!database.LinetypeTable.Has(settings.LeaderLinetype ?? string.Empty))
            {
                return CadTexts.Format("cmd.mleader-style-editor.the-drawing-has-no-linetype", settings.LeaderLinetype);
            }

            if (
                !string.IsNullOrEmpty(settings.Arrowhead)
                && !string.Equals(settings.Arrowhead, CadArrowheads.ClosedFilled, StringComparison.OrdinalIgnoreCase)
                && CadArrowheads.BlockOf(settings.Arrowhead) == null
                && (!database.BlockTable.Has(settings.Arrowhead) || database.BlockTable[settings.Arrowhead].IsLayout)
            )
            {
                return CadTexts.Format("cmd.common.no-arrowhead", settings.Arrowhead);
            }

            if (settings.ContentType == DxfContentType.BlockContent)
            {
                if (!string.IsNullOrEmpty(settings.BlockName))
                {
                    if (!database.BlockTable.Has(settings.BlockName))
                    {
                        return CadTexts.Format("cmd.mleader-style-editor.the-drawing-has-no-block", settings.BlockName);
                    }

                    if (database.BlockTable[settings.BlockName].IsLayout)
                    {
                        return CadTexts.Get("cmd.mleader-style-editor.a-layout-block-cannot-be-used");
                    }
                }

                if (!(settings.BlockScale > 0.0) || double.IsInfinity(settings.BlockScale))
                {
                    return CadTexts.Get("cmd.mleader-style-editor.the-scale-of-the-block-must");
                }
            }

            return null;
        }

        /// <summary>
        /// Plans the entities a style change reaches. One in a space is a record of its own, as the gate and the display read it. One
        /// in a block definition is in no space to be found by its handle: its block is one record, and only the references to the
        /// block are drawn again (<see cref="CadEditRecord.RedrawsUsersOfBlock"/>), as AutoCAD shows the change in every INSERT. An
        /// entity of the block the Block Editor is open on is found by its handle, in the editor's space, and is in a block
        /// definition all the same: it is a record of its own and its block is a record too, so that the INSERTs are drawn again
        /// at once.
        /// </summary>
        internal static void PlanReaders(
            CadDocument document,
            IEnumerable<DxfEntity> readers,
            string label,
            string set,
            List<CadEditRecord> planned
        )
        {
            var blocks = new List<string>();

            foreach (DxfEntity reader in readers)
            {
                bool inSpace = document.FindEntity(reader.Handle) != null;

                if (inSpace)
                {
                    planned.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, reader.Handle, label, set, set));
                }

                // The block the Block Editor is open on is a space and a block both (<Current Drawing> is model space itself, which
                // no INSERT draws): what draws it is drawn again too.
                CadSpace holder = inSpace ? document.FindSpace(reader.Handle) : null;

                if (
                    inSpace
                    && !(CadDimStyleEditor.IsEditors(document, holder) && !document.BlockEditor.IsCurrentDrawing)
                )
                {
                    continue;
                }

                string block = reader.Item.Space?.Block?.Name;

                if (!string.IsNullOrEmpty(block) && !blocks.Contains(block, StringComparer.OrdinalIgnoreCase))
                {
                    blocks.Add(block);
                    planned.Add(
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, label, null, block)
                        {
                            RedrawsUsersOfBlock = true,
                        }
                    );
                }
            }
        }

        /// <summary>Gets or creates a named style dictionary under the named objects dictionary.</summary>
        internal static DxfDBDictionary EnsureStyleDictionary(
            DxfDatabase database,
            string key,
            Func<DxfDatabase, DxfDBDictionary> read,
            string kind
        )
        {
            DxfDBDictionary existing = read(database);

            if (existing != null)
            {
                return existing;
            }

            if (database.NamedObjectsDictionary == null)
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.mleader-style-editor.the-drawing-has-no-named-objects", kind)
                );
            }

            database.NamedObjectsDictionary.SetAt(key, new DxfDBDictionary());
            return read(database);
        }

        /// <summary>The dictionary of multileader styles, made where the drawing has none.</summary>
        private static DxfDBDictionary Dictionary(DxfDatabase database) =>
            EnsureStyleDictionary(database, "ACAD_MLEADERSTYLE", db => db.MLeaderStyleDictionary, "multileader");

        /// <summary>The name of the style a multileader names (its 340); null where it names none of its drawing's.</summary>
        private static string StyleName(DxfMLeader mleader)
        {
            try
            {
                return mleader.MLeaderStyle;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>
        /// Gives a multileader the values of its style, those it had of its own kept: a size, a colour or a type that differed
        /// from the old settings of the style is written again after <see cref="DxfMLeader.SetFromStyle"/>, as an override.
        /// </summary>
        private static void Restyle(DxfMLeader mleader, CadMLeaderStyleSettings old)
        {
            double scale = mleader.Scale;
            double arrow = mleader.ArrowSize;
            double dogleg = mleader.DoglegLength;
            double gap = mleader.LandingGap;
            double height = mleader.TextHeight;
            DxfBlockTableRecord arrowSymbol = mleader.ArrowSymbol;
            bool enableLanding = mleader.EnableLanding;
            bool enableDogleg = mleader.EnableDogleg;
            DxfColor leaderColor = mleader.LeaderLineColor;
            DxfColor textColor = mleader.TextColor;
            DxfLeaderType type = mleader.LeaderLineType;
            DxfLineWeight weight = mleader.LeaderLineWeight;
            bool frame = mleader.EnableFrameText;
            string textStyle = mleader.ContentType == DxfContentType.MTextContent ? mleader.MText?.TextStyleName : null;
            DxfTextAngleType textAngle = mleader.TextAngleType;
            DxfTextAttachmentDirection attachmentDirection = mleader.TextAttachmentDirection;
            DxfTextAttachmentType leftAttachment = mleader.GetTextAttachmentType(DxfLeaderDirectionType.LeftLeader);
            DxfTextAttachmentType rightAttachment = mleader.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader);
            DxfTextAttachmentType topAttachment = mleader.GetTextAttachmentType(DxfLeaderDirectionType.TopLeader);
            DxfTextAttachmentType bottomAttachment = mleader.GetTextAttachmentType(DxfLeaderDirectionType.BottomLeader);
            DxfColor blockColor = mleader.BlockColor;
            GeoVector3 blockScale = mleader.BlockScale;
            DxfBlockConnectionType blockConnection = mleader.BlockConnectionType;

            if (!mleader.SetFromStyle())
            {
                return;
            }

            if (old.Scale > 0.0 && !scale.Equals(old.Scale) && scale > 0.0 && !double.IsInfinity(scale))
            {
                mleader.Scale = scale;
            }

            if (!arrow.Equals(old.ArrowSize))
            {
                mleader.ArrowSize = arrow;
            }

            if (!dogleg.Equals(old.LandingDistance))
            {
                mleader.DoglegLength = dogleg;
            }

            if (!gap.Equals(old.LandingGap))
            {
                mleader.LandingGap = gap;
            }

            if (!height.Equals(old.TextHeight))
            {
                mleader.TextHeight = height;
            }

            if (!string.Equals(CadArrowheads.NameOf(arrowSymbol), old.Arrowhead, StringComparison.OrdinalIgnoreCase))
            {
                mleader.ArrowSymbol = arrowSymbol;
            }

            if (enableLanding != old.IncludeLanding)
            {
                mleader.EnableLanding = enableLanding;
            }

            if (enableDogleg != old.SetLandingDistance)
            {
                mleader.EnableDogleg = enableDogleg;
            }

            if (!CadMLeaderStyleSettings.SameColor(leaderColor, old.LeaderColor))
            {
                mleader.LeaderLineColor = leaderColor;
            }

            if (!CadMLeaderStyleSettings.SameColor(textColor, old.TextColor))
            {
                mleader.TextColor = textColor;
            }

            if (type != old.LeaderType)
            {
                mleader.LeaderLineType = type;
            }

            if (weight != old.LeaderLineweight)
            {
                mleader.LeaderLineWeight = weight;
            }

            if (frame != old.FrameText)
            {
                mleader.EnableFrameText = frame;
            }

            if (
                !string.IsNullOrEmpty(textStyle)
                && !string.Equals(textStyle, old.TextStyle, StringComparison.OrdinalIgnoreCase)
                && mleader.ContentType == DxfContentType.MTextContent
                && mleader.MText != null
            )
            {
                DxfMText words = mleader.MText;
                words.TextStyleName = textStyle;
                mleader.MText = words;
            }

            if (textAngle != old.TextAngle)
            {
                mleader.TextAngleType = textAngle;
            }

            if (attachmentDirection != old.AttachmentDirection)
            {
                mleader.TextAttachmentDirection = attachmentDirection;
            }

            if (leftAttachment != old.LeftAttachment)
            {
                mleader.SetTextAttachmentType(leftAttachment, DxfLeaderDirectionType.LeftLeader);
            }

            if (rightAttachment != old.RightAttachment)
            {
                mleader.SetTextAttachmentType(rightAttachment, DxfLeaderDirectionType.RightLeader);
            }

            if (topAttachment != old.TopAttachment)
            {
                mleader.SetTextAttachmentType(topAttachment, DxfLeaderDirectionType.TopLeader);
            }

            if (bottomAttachment != old.BottomAttachment)
            {
                mleader.SetTextAttachmentType(bottomAttachment, DxfLeaderDirectionType.BottomLeader);
            }

            if (!CadMLeaderStyleSettings.SameColor(blockColor, old.BlockColor))
            {
                mleader.BlockColor = blockColor;
            }

            if (
                blockScale.IsValid
                && blockScale.X != 0.0
                && blockScale.Y != 0.0
                && blockScale.Z != 0.0
                && (
                    !blockScale.X.Equals(old.BlockScale)
                    || !blockScale.Y.Equals(old.BlockScale)
                    || !blockScale.Z.Equals(old.BlockScale)
                )
            )
            {
                mleader.BlockScale = blockScale;
            }

            if (blockConnection != old.BlockConnection)
            {
                mleader.BlockConnectionType = blockConnection;
            }
        }

        /// <summary>Writes settings into a style of a drawing: every value the dialog sets, the arrowhead's block made where the drawing has none.</summary>
        private static void Write(DxfDatabase database, DxfMLeaderStyle style, CadMLeaderStyleSettings settings)
        {
            style.LeaderLineType = settings.LeaderType;
            style.LeaderLineColor = settings.LeaderColor ?? DxfColor.ByBlock;
            style.LeaderLineLinetype = database.LinetypeTable.Has(settings.LeaderLinetype ?? string.Empty)
                ? database.LinetypeTable[settings.LeaderLinetype]
                : null;
            style.LeaderLineWeight = settings.LeaderLineweight;
            style.ArrowSymbol =
                string.Equals(settings.Arrowhead, CadArrowheads.ClosedFilled, StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrEmpty(settings.Arrowhead)
                    ? null
                    : CadArrowheads.Ensure(database, settings.Arrowhead);
            style.ArrowSize = settings.ArrowSize;
            style.BreakSize = settings.BreakSize;
            style.MaxLeaderSegmentsPoints = settings.MaxLeaderPoints;
            style.FirstSegmentAngleConstraint = settings.FirstSegmentAngle;
            style.SecondSegmentAngleConstraint = settings.SecondSegmentAngle;
            style.EnableLanding = settings.IncludeLanding;
            style.EnableDogleg = settings.SetLandingDistance;
            style.DoglegLength = settings.LandingDistance;
            style.Scale = settings.Scale;
            style.ContentType = settings.ContentType;

            // The block's values written for a style of block content alone, as the dialog shows them for it alone.
            if (settings.ContentType == DxfContentType.BlockContent)
            {
                style.Block =
                    !string.IsNullOrEmpty(settings.BlockName) && database.BlockTable.Has(settings.BlockName)
                        ? database.BlockTable[settings.BlockName]
                        : null;
                style.BlockConnectionType = settings.BlockConnection;
                style.BlockColor = settings.BlockColor ?? DxfColor.ByBlock;

                if (settings.BlockScale > 0.0 && !double.IsInfinity(settings.BlockScale))
                {
                    style.BlockScale = new GeoVector3(settings.BlockScale, settings.BlockScale, settings.BlockScale);
                }
            }
            style.DefaultMText = string.IsNullOrEmpty(settings.DefaultText)
                ? null
                : new DxfMText { Contents = settings.DefaultText };
            string textStyleName = settings.TextStyle ?? string.Empty;

            if (database.TextStyleTable.Has(textStyleName))
            {
                style.TextStyle = database.TextStyleTable[textStyleName];
            }
            else
            {
                string fallback = CadTextStyleEditor.DefaultOrCurrent(database);

                if (database.TextStyleTable.Has(fallback))
                {
                    style.TextStyle = database.TextStyleTable[fallback];
                }
            }
            style.TextAngleType = settings.TextAngle;
            style.TextColor = settings.TextColor ?? DxfColor.ByBlock;
            style.TextHeight = settings.TextHeight;
            style.TextAlignAlwaysLeft = settings.AlwaysLeftJustify;
            style.EnableFrameText = settings.FrameText;
            style.TextAttachmentDirection = settings.AttachmentDirection;
            style.SetTextAttachmentType(settings.LeftAttachment, DxfLeaderDirectionType.LeftLeader);
            style.SetTextAttachmentType(settings.RightAttachment, DxfLeaderDirectionType.RightLeader);
            style.SetTextAttachmentType(settings.TopAttachment, DxfLeaderDirectionType.TopLeader);
            style.SetTextAttachmentType(settings.BottomAttachment, DxfLeaderDirectionType.BottomLeader);
            style.LandingGap = settings.LandingGap;
            style.Annotative = settings.Annotative ? DxfAnnotativeStates.True : DxfAnnotativeStates.False;

            if (string.CompareOrdinal(database.Version ?? string.Empty, "AC1027") >= 0)
            {
                style.ExtendLeaderToText = settings.ExtendLeaderToText;
            }
        }
    }
}
