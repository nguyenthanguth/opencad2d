using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    // Multileader styles, AutoCAD 2021's fifth standards plug-in: the properties it compares, in its words, and its fix.
    public static partial class CadDwsCheck
    {
        private static void MultileaderRows(List<Row> rows, DxfMLeaderStyle own, DxfMLeaderStyle standard)
        {
            void Text(string property, Func<DxfMLeaderStyle, string> read) =>
                rows.Add(Words(property, read(own), read(standard), true));

            void Real(string property, Func<DxfMLeaderStyle, double> read)
            {
                Row row = Number(property, read(own), read(standard), "R");
                row.Current = read(own).ToString("G6", CultureInfo.InvariantCulture);
                row.Standard = read(standard).ToString("G6", CultureInfo.InvariantCulture);
                rows.Add(row);
            }

            void Flag(string property, Func<DxfMLeaderStyle, bool> read) => Text(property, s => YesNo(read(s)));

            void Colour(string property, Func<DxfMLeaderStyle, DxfColor> read) =>
                Text(property, s => ColorText(read(s)));

            void Attachment(string property, DxfLeaderDirectionType side) =>
                Text(property, s => AttachmentText(s.GetTextAttachmentType(side)));

            Text("Leader type", s => Pick(LeaderTypes, (int)s.LeaderLineType));
            Colour("Leader line color", s => s.LeaderLineColor);
            Text("Leader linetype", s => s.LeaderLineLinetype?.Name ?? "ByBlock");
            Text("Leader lineweight", s => WeightText(s.LeaderLineWeight));
            Text("MLeader Content Type", s => Pick(ContentTypes, (int)s.ContentType));
            Flag("Enable landing gap", s => s.EnableLanding);
            Real("Landing gap", s => s.LandingGap);
            Flag("Automatically including landing", s => s.EnableDogleg);
            Real("Landing distance", s => s.DoglegLength);
            Text("Maximum number of leader segments", s =>
                s.MaxLeaderSegmentsPoints.ToString(CultureInfo.InvariantCulture)
            );
            Text("First segment angle", s => AngleText(s.FirstSegmentAngleConstraint));
            Text("Second segment angle", s => AngleText(s.SecondSegmentAngleConstraint));
            Flag("Annotative", s => s.Annotative == DxfAnnotativeStates.True);
            Real("Scale", s => s.Scale);
            Text("Arrowhead symbol", s => s.ArrowSymbol?.Name ?? "None");
            Real("Arrowhead size", s => s.ArrowSize);
            Real("Break size", s => s.BreakSize);
            Text("Default Mtext", s => s.DefaultMText?.Contents ?? string.Empty);
            Text("Text style", s => s.TextStyle?.Name ?? string.Empty);
            Text("Text angle", s => Pick(TextAngles, (int)s.TextAngleType));
            Colour("Text color", s => s.TextColor);
            Real("Text height", s => s.TextHeight);
            Flag("Frame text", s => s.EnableFrameText);
            Text("Text alignment", s => Pick(Alignments, (int)s.TextAlignmentType));
            Flag("Text align always left", s => s.TextAlignAlwaysLeft);
            Flag("Extend leader to text", s => s.ExtendLeaderToText);
            Text("Text attachment direction", s => Pick(Directions, (int)s.TextAttachmentDirection));
            Attachment("Left attachment", DxfLeaderDirectionType.LeftLeader);
            Attachment("Right attachment", DxfLeaderDirectionType.RightLeader);
            Attachment("Top attachment", DxfLeaderDirectionType.TopLeader);
            Attachment("Bottom attachment", DxfLeaderDirectionType.BottomLeader);
            Text("Source block", s => s.Block?.Name ?? "Unspecified");
            Colour("Block color", s => s.BlockColor);
            Real("Block scale", s => s.BlockScale.X);
            Flag("Enable block rotation", s => s.EnableBlockRotation);
            Real("Block rotation", s => s.BlockRotation);
            Text("Block attachment", s => Pick(Connections, (int)s.BlockConnectionType));
        }

        private static readonly string[] LeaderTypes = { "None", "Straight", "Spline" };
        private static readonly string[] ContentTypes = { "None", "Block", "Mtext", "Tolerance" };
        private static readonly string[] TextAngles = { "As inserted", "Keep horizontal", "Always right-reading" };
        private static readonly string[] Alignments = { "Left", "Center", "Right" };
        private static readonly string[] Connections = { "Center extents", "Insertion point" };

        private static readonly string[] Directions =
        {
            "Leader connection: horizontal attachment",
            "Leader connection: vertical attachment",
        };

        private static readonly string[] Attachments =
        {
            "Top of top line",
            "Middle of top line",
            "Middle of text",
            "Middle of bottom line",
            "Bottom of bottom line",
            "Underline bottom line",
            "Bottom of top line",
            "Underline top line",
            "Underline all text",
            "Center",
            "Overline and center",
        };

        private static string Pick(string[] words, int at) =>
            at >= 0 && at < words.Length ? words[at] : at.ToString(CultureInfo.InvariantCulture);

        private static string AttachmentText(DxfTextAttachmentType type) => Pick(Attachments, (int)type);

        private static string AngleText(DxfAngleConstraint angle)
        {
            switch (angle)
            {
                case DxfAngleConstraint.DegreesAny:
                    return "0";
                case DxfAngleConstraint.Degrees015:
                    return "15";
                case DxfAngleConstraint.Degrees030:
                    return "30";
                case DxfAngleConstraint.Degrees045:
                    return "45";
                case DxfAngleConstraint.Degrees060:
                    return "60";
                case DxfAngleConstraint.Degrees090:
                    return "90";
                default:
                    return "Horizontal";
            }
        }

        // Whether a multileader still looks as its style has it, so that it is to follow the style's change.
        private static bool Follows(DxfMLeader leader, DxfMLeaderStyle style)
        {
            var held = new DxfMLeaderStyle();
            leader.GetOverridedMLeaderStyle(held);
            var rows = new List<Row>();
            MultileaderRows(rows, held, style);

            // What a multileader holds no value of its own for, or writes scaled, is not asked of it.
            return rows.Where(r => r.Changed)
                .All(r => r.Property == "Annotative" || r.Property == "Default Mtext" || r.Property == "Break size");
        }

        /// <summary>
        /// Brings the multileader style of a name from a standards file, with what it names, as a multileader of it copied
        /// into the drawing brings it; nothing where the drawing has the name.
        /// </summary>
        private static void BringMultileaderStyle(DxfDatabase database, DxfDatabase source, string name)
        {
            if (database.MLeaderStyleDictionary?.Contains(name) == true)
            {
                return;
            }

            var sample = new DxfMLeader();
            source.ModelSpace.AppendEntity(sample);

            try
            {
                sample.MLeaderStyle = name;

                foreach (DxfEntity copy in source.WblockCloneObjects(new DxfEntity[] { sample }, database.ModelSpace))
                {
                    copy.Erase();
                }
            }
            finally
            {
                sample.Erase();
            }
        }

        // A multileader holds the handles of its style's linetype and text style itself. Given another style and its own
        // back, it takes them anew where it overrides none, as AutoCAD 2021 has its multileaders follow a replaced record.
        private static void TakeStylesAnew(DxfDatabase database, Func<DxfMLeaderStyle, bool> named)
        {
            DxfDBDictionary styles = database.MLeaderStyleDictionary;

            if (styles == null)
            {
                return;
            }

            List<DxfMLeader> leaders = Entities(database).OfType<DxfMLeader>().ToList();

            if (leaders.Count == 0)
            {
                return;
            }

            const string aside = "$dws";
            styles.SetAt(aside, new DxfMLeaderStyle());

            try
            {
                foreach (DxfMLeader leader in leaders)
                {
                    string name = leader.MLeaderStyle;

                    if (name != null && styles.GetAt(name) is DxfMLeaderStyle style && named(style))
                    {
                        leader.MLeaderStyle = aside;
                        leader.MLeaderStyle = name;
                    }
                }
            }
            finally
            {
                styles.Remove(aside);
            }
        }

        // The style of a name given the standard's properties (the same name), or its multileaders given to another (by
        // another name), which is brought from the standards file where the drawing has none of it.
        private static void FixMultileaderStyle(DxfDatabase database, string name, CadDwsReplacement replacement)
        {
            DxfDBDictionary styles = database.MLeaderStyleDictionary;
            bool same = string.Equals(name, replacement.Name, StringComparison.OrdinalIgnoreCase);
            var old = (DxfMLeaderStyle)styles.GetAt(name);
            List<DxfMLeader> leaders = Entities(database)
                .OfType<DxfMLeader>()
                .Where(l => Is(l.MLeaderStyle, name))
                .ToList();
            List<DxfMLeader> following = leaders.Where(l => Follows(l, old)).ToList();
            bool current = Is(database.MLeaderstyle, name);
            string from = name;

            if (same)
            {
                from = name + "$dws";

                while (styles.Contains(from))
                {
                    from += "$";
                }

                styles.SetName(name, from);
            }

            BringMultileaderStyle(database, replacement.Source, replacement.Name);
            string made = styles.NameAt(styles.GetAt(replacement.Name));

            foreach (DxfMLeader leader in leaders)
            {
                leader.MLeaderStyle = made;
            }

            foreach (DxfMLeader leader in following)
            {
                leader.SetFromStyle();
            }

            if (current)
            {
                database.MLeaderstyle = made;
            }

            try
            {
                styles.Remove(from);
            }
            catch (InvalidOperationException exception)
            {
                GeometryHelperLog.Warn(
                    "CadDwsCheck: the multileader style " + name + " is still used and kept.",
                    exception
                );
            }
        }
    }
}
