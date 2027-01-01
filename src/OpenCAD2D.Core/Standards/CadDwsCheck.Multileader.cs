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

            Text(CadTexts.Get("cmd.dws-check.leader-type"), s => Pick(LeaderTypes, (int)s.LeaderLineType));
            Colour(CadTexts.Get("cmd.dws-check.leader-line-color"), s => s.LeaderLineColor);
            Text(CadTexts.Get("cmd.dws-check.leader-linetype"), s => s.LeaderLineLinetype?.Name ?? "ByBlock");
            Text(CadTexts.Get("cmd.dws-check.leader-lineweight"), s => WeightText(s.LeaderLineWeight));
            Text(CadTexts.Get("cmd.dws-check.mleader-content-type"), s => Pick(ContentTypes, (int)s.ContentType));
            Flag(CadTexts.Get("cmd.dws-check.enable-landing-gap"), s => s.EnableLanding);
            Real(CadTexts.Get("cmd.dws-check.landing-gap"), s => s.LandingGap);
            Flag(CadTexts.Get("cmd.dws-check.automatically-including-landing"), s => s.EnableDogleg);
            Real(CadTexts.Get("cmd.dws-check.landing-distance"), s => s.DoglegLength);
            Text(CadTexts.Get("cmd.dws-check.maximum-number-of-leader-segments"), s =>
                s.MaxLeaderSegmentsPoints.ToString(CultureInfo.InvariantCulture)
            );
            Text(CadTexts.Get("cmd.dws-check.first-segment-angle"), s => AngleText(s.FirstSegmentAngleConstraint));
            Text(CadTexts.Get("cmd.dws-check.second-segment-angle"), s => AngleText(s.SecondSegmentAngleConstraint));
            Flag("Annotative", s => s.Annotative == DxfAnnotativeStates.True);
            Real("Scale", s => s.Scale);
            Text(CadTexts.Get("cmd.dws-check.arrowhead-symbol"), s => s.ArrowSymbol?.Name ?? "None");
            Real(CadTexts.Get("cmd.dws-check.arrowhead-size"), s => s.ArrowSize);
            Real(CadTexts.Get("cmd.dws-check.break-size"), s => s.BreakSize);
            Text(CadTexts.Get("cmd.dws-check.default-mtext"), s => s.DefaultMText?.Contents ?? string.Empty);
            Text(CadTexts.Get("cmd.dws-check.text-style"), s => s.TextStyle?.Name ?? string.Empty);
            Text(CadTexts.Get("cmd.dws-check.text-angle"), s => Pick(TextAngles, (int)s.TextAngleType));
            Colour(CadTexts.Get("cmd.dws-check.text-color"), s => s.TextColor);
            Real(CadTexts.Get("cmd.dws-check.text-height"), s => s.TextHeight);
            Flag(CadTexts.Get("cmd.dws-check.frame-text"), s => s.EnableFrameText);
            Text(CadTexts.Get("cmd.dws-check.text-alignment"), s => Pick(Alignments, (int)s.TextAlignmentType));
            Flag(CadTexts.Get("cmd.dws-check.text-align-always-left"), s => s.TextAlignAlwaysLeft);
            Flag(CadTexts.Get("cmd.dws-check.extend-leader-to-text"), s => s.ExtendLeaderToText);
            Text(CadTexts.Get("cmd.dws-check.text-attachment-direction"), s =>
                Pick(Directions, (int)s.TextAttachmentDirection)
            );
            Attachment(CadTexts.Get("cmd.dws-check.left-attachment"), DxfLeaderDirectionType.LeftLeader);
            Attachment(CadTexts.Get("cmd.dws-check.right-attachment"), DxfLeaderDirectionType.RightLeader);
            Attachment(CadTexts.Get("cmd.dws-check.top-attachment"), DxfLeaderDirectionType.TopLeader);
            Attachment(CadTexts.Get("cmd.dws-check.bottom-attachment"), DxfLeaderDirectionType.BottomLeader);
            Text(CadTexts.Get("cmd.dws-check.source-block"), s => s.Block?.Name ?? "Unspecified");
            Colour(CadTexts.Get("cmd.dws-check.block-color"), s => s.BlockColor);
            Real(CadTexts.Get("cmd.dws-check.block-scale"), s => s.BlockScale.X);
            Flag(CadTexts.Get("cmd.dws-check.enable-block-rotation"), s => s.EnableBlockRotation);
            Real(CadTexts.Get("cmd.dws-check.block-rotation"), s => s.BlockRotation);
            Text(CadTexts.Get("cmd.dws-check.block-attachment"), s => Pick(Connections, (int)s.BlockConnectionType));
        }

        private static readonly string[] LeaderTypes = { "None", "Straight", "Spline" };
        private static readonly string[] ContentTypes = { "None", "Block", "Mtext", "Tolerance" };
        private static readonly string[] TextAngles =
        {
            CadTexts.Get("cmd.dws-check.as-inserted"),
            CadTexts.Get("cmd.dws-check.keep-horizontal"),
            CadTexts.Get("cmd.dws-check.always-right-reading"),
        };
        private static readonly string[] Alignments = { "Left", "Center", "Right" };
        private static readonly string[] Connections =
        {
            CadTexts.Get("cmd.dws-check.center-extents"),
            CadTexts.Get("cmd.dws-check.insertion-point"),
        };

        private static readonly string[] Directions =
        {
            CadTexts.Get("cmd.dws-check.leader-connection-horizontal-attachment"),
            CadTexts.Get("cmd.dws-check.leader-connection-vertical-attachment"),
        };

        private static readonly string[] Attachments =
        {
            CadTexts.Get("cmd.dws-check.top-of-top-line"),
            CadTexts.Get("cmd.dws-check.middle-of-top-line"),
            CadTexts.Get("cmd.dws-check.middle-of-text"),
            CadTexts.Get("cmd.dws-check.middle-of-bottom-line"),
            CadTexts.Get("cmd.dws-check.bottom-of-bottom-line"),
            CadTexts.Get("cmd.dws-check.underline-bottom-line"),
            CadTexts.Get("cmd.dws-check.bottom-of-top-line"),
            CadTexts.Get("cmd.dws-check.underline-top-line"),
            CadTexts.Get("cmd.dws-check.underline-all-text"),
            "Center",
            CadTexts.Get("cmd.dws-check.overline-and-center"),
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
