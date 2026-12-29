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
    /// The pictures of dimensions drawn again: a dimension's own block (<c>*D7</c>) made anew from its points and the
    /// variables it reads, as the DIM commands make it, after its style changed; and the sample dimensions of the Dimension
    /// Style Manager's preview, made by the same builders, so that the preview and the dimensions agree.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// Draws a dimension's block anew from its points and the variables it reads now (its overrides, else its style's): a
        /// linear, aligned, ordinate, radius, jogged radius, diameter, angular or arc length dimension whose block is its own anonymous one, a linear one's
        /// jog of DIMJOGLINE with it. The entities of the block
        /// are erased and the new picture appended, broken again where the dimension keeps DIMBREAK's breaks (BREAKDATA), and the
        /// middle of the words at their default place and the measurement written into the dimension (groups 11 and 42), as
        /// AutoCAD writes them with the block it draws. False, and nothing changed, for another kind or a block not its own.
        /// A dimension that names no block, or an anonymous one that is not there, is given one of its own where
        /// <paramref name="database"/> is given.
        /// </summary>
        internal static bool Redraw(
            DxfDimension dimension,
            DxfDatabase database = null,
            HashSet<string> sharedPictures = null,
            Action give = null
        )
        {
            GeoVector3 normal = dimension.Normal;

            // A dimension whose plane stands out of the world's (a UCS turned about X) is turned into it, drawn there and turned
            // back: its block holds the system of its normal either way, and the turn leaves the block as it is.
            // So is a round or angular one seen from below (normal (0, 0, -1)): AutoCAD 2021 lays it out as its normal sees
            // it, its arc point two thirds of the way round in the world and its leader landing on that view's side.
            if (
                Math.Abs(normal.X) > Tolerance.Default.EqualVector
                || Math.Abs(normal.Y) > Tolerance.Default.EqualVector
                || (normal.Z < 0.0 && IsRoundOrAngular(dimension))
            )
            {
                Action keepAngles = KeptAngles(dimension);
                dimension.TransformBy(DxfDimension.Frame(normal, true));

                try
                {
                    return Redraw(dimension, database, sharedPictures, give);
                }
                finally
                {
                    dimension.TransformBy(DxfDimension.Frame(normal, false));
                    keepAngles();
                }
            }

            // A dimension drawn in a turned UCS (group 51) reads level, upright and left to right along that system's axes: it
            // is turned into the world's, drawn there and turned back. An ordinate one's builder reads group 51 itself.
            double turn = dimension.HorizontalRotation;

            if (!(dimension is DxfOrdinateDimension) && IsFiniteNumber(turn) && Math.Abs(Math.Sin(turn / 2.0)) > 1E-9)
            {
                return RedrawTurned(dimension, turn, database, sharedPictures, give);
            }

            // The pictures are laid out in the plane: the heights of the points and of the words are put back after, as
            // AutoCAD 2021 keeps them.
            GeoPoint3 words = dimension.TextPosition;
            GeoPoint3[] points = RecordPoints(dimension);
            bool drawn = RedrawInPlane(dimension, database, sharedPictures, give);

            bool flat = Math.Abs(words.Z) <= Tolerance.Default.EqualPoint;

            foreach (GeoPoint3 point in points)
            {
                flat &= Math.Abs(point.Z) <= Tolerance.Default.EqualPoint;
            }

            if (drawn && !flat)
            {
                KeepHeights(dimension, words.Z, points);
            }

            return drawn;
        }

        /// <summary>
        /// Runs a change of a dimension's points in the plane of its normal: one tilted or seen from below is turned into
        /// the world's plane, changed there and turned back, its angles kept.
        /// </summary>
        internal static void InItsPlane(DxfDimension dimension, Action<DxfDimension> change)
        {
            GeoVector3 normal = dimension.Normal;

            if (
                Math.Abs(normal.X) <= Tolerance.Default.EqualVector
                && Math.Abs(normal.Y) <= Tolerance.Default.EqualVector
                && normal.Z > 0.0
            )
            {
                change(dimension);
                return;
            }

            Action keepAngles = KeptAngles(dimension);
            dimension.TransformBy(DxfDimension.Frame(normal, true));

            try
            {
                change(dimension);
            }
            finally
            {
                dimension.TransformBy(DxfDimension.Frame(normal, false));
                keepAngles();
            }
        }

        private static bool IsRoundOrAngular(DxfDimension dimension) =>
            dimension is DxfLineAngularDimension2
            || dimension is DxfPoint3AngularDimension
            || dimension is DxfArcDimension
            || dimension is DxfRadialDimension
            || dimension is DxfDiametricDimension
            || dimension is DxfRadialDimensionLarge
            || dimension is DxfOrdinateDimension;

        /// <summary><c>Redraw</c> of a dimension turned about z by its group 51, and turned back with its picture.</summary>
        private static bool RedrawTurned(
            DxfDimension dimension,
            double turn,
            DxfDatabase database,
            HashSet<string> sharedPictures,
            Action give
        )
        {
            var back = GeoTransform3.RotationZ(-turn);
            Action keepAngles = KeptAngles(dimension);
            bool drawn = false;
            dimension.TransformBy(GeoTransform3.RotationZ(turn));
            dimension.HorizontalRotation = 0.0;

            try
            {
                drawn = Redraw(dimension, database, sharedPictures, give);
                return drawn;
            }
            finally
            {
                // A move takes a picture along only where it is the dimension's own (flag 32 of group 70): one drawn into a
                // block without that is turned back here.
                bool own = (
                    dimension.Item.File.ValueOf(dimension.Item, 70) is string flags
                    && int.TryParse(flags.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                    && (value & 32) != 0
                );
                dimension.TransformBy(back);
                dimension.HorizontalRotation = turn;
                keepAngles();

                if (drawn && !own)
                {
                    foreach (DxfEntity part in dimension.DimBlock.ToList())
                    {
                        part.TransformBy(back);
                    }
                }
            }
        }

        /// <summary>
        /// What puts back the angles of a dimension's record (groups 50, 51, 52 and 53) after it is turned and turned back: a turn
        /// writes an angle of 210 degrees as -150, and AutoCAD 2021 leaves it as it was.
        /// </summary>
        private static Action KeptAngles(DxfDimension dimension)
        {
            double words = dimension.TextRotation;
            double horizontal = dimension.HorizontalRotation;
            var rotated = dimension as DxfRotatedDimension;
            var aligned = dimension as DxfAlignedDimension;
            double rotation = rotated?.Rotation ?? 0.0;
            double oblique = rotated?.Oblique ?? aligned?.Oblique ?? 0.0;

            return () =>
            {
                dimension.TextRotation = words;
                dimension.HorizontalRotation = horizontal;

                if (rotated != null)
                {
                    rotated.Rotation = rotation;
                    rotated.Oblique = oblique;
                }
                else if (aligned != null)
                {
                    aligned.Oblique = oblique;
                }
            };
        }

        /// <summary>The points of a dimension's record beside the middle of its words, in the order <see cref="KeepHeights"/> puts them back.</summary>
        private static GeoPoint3[] RecordPoints(DxfDimension dimension)
        {
            switch (dimension)
            {
                case DxfRotatedDimension r:
                    return new[] { r.DimLinePoint, r.XLine1Point, r.XLine2Point };
                case DxfAlignedDimension a:
                    return new[] { a.DimLinePoint, a.XLine1Point, a.XLine2Point };
                case DxfRadialDimension r:
                    return new[] { r.Center, r.ChordPoint };
                case DxfDiametricDimension d:
                    return new[] { d.ChordPoint, d.FarChordPoint };
                case DxfPoint3AngularDimension a:
                    return new[] { a.CenterPoint, a.XLine1Point, a.XLine2Point, a.ArcPoint };
                case DxfLineAngularDimension2 a:
                    return new[] { a.ArcPoint, a.XLine1Start, a.XLine1End, a.XLine2Start, a.XLine2End };
                case DxfArcDimension a:
                    return new[] { a.CenterPoint, a.XLine1Point, a.XLine2Point, a.ArcPoint };
                case DxfRadialDimensionLarge j:
                    return new[] { j.Center, j.ChordPoint, j.OverrideCenter, j.JogPoint };
                case DxfOrdinateDimension o:
                    return new[] { o.Origin, o.DefiningPoint, o.LeaderEndPoint };
                default:
                    return new GeoPoint3[0];
            }
        }

        /// <summary>
        /// Puts back the heights a redrawn dimension's points had, and that of its words: a dimension at z 50 keeps group 10,
        /// 11, 13 and 14 at z 50. Its block holds what it draws at z 0, the dimension placing it at the height of its words
        /// (group 11), so a point on the Defpoints layer stands at the height of its point less that one, as AutoCAD 2021
        /// writes them.
        /// </summary>
        private static void KeepHeights(DxfDimension dimension, double words, GeoPoint3[] before)
        {
            GeoPoint3[] now = RecordPoints(dimension);
            GeoPoint3 At(int i) => new GeoPoint3(now[i].X, now[i].Y, before[i].Z);
            bool moved = false;

            for (int i = 0; i < before.Length; i++)
            {
                moved |= Math.Abs(now[i].Z - before[i].Z) > Tolerance.Default.EqualPoint;
            }

            if (moved)
            {
                switch (dimension)
                {
                    case DxfRotatedDimension r:
                        r.DimLinePoint = At(0);
                        break;
                    case DxfAlignedDimension a:
                        a.DimLinePoint = At(0);
                        break;
                    case DxfPoint3AngularDimension a:
                        a.ArcPoint = At(3);
                        break;
                    case DxfLineAngularDimension2 a:
                        a.ArcPoint = At(0);
                        break;
                    case DxfArcDimension a:
                        a.ArcPoint = At(3);
                        break;
                }
            }

            if (Math.Abs(dimension.TextPosition.Z - words) > Tolerance.Default.EqualPoint)
            {
                bool standard = dimension.UsingDefaultTextPosition;
                dimension.TextPosition = new GeoPoint3(dimension.TextPosition.X, dimension.TextPosition.Y, words);
                dimension.UsingDefaultTextPosition = standard;
            }

            foreach (DxfDBPoint node in dimension.DimBlock.OfType<DxfDBPoint>().ToList())
            {
                GeoPoint3 at = node.Position;
                double side = dimension.Normal.Z < 0.0 ? -1.0 : 1.0;

                foreach (GeoPoint3 point in now.Select((p, i) => At(i)))
                {
                    // The block of a mirrored dimension holds x turned over, and the height with it.
                    if (
                        Math.Abs(at.X - side * point.X) <= Tolerance.Default.EqualPoint
                        && Math.Abs(at.Y - point.Y) <= Tolerance.Default.EqualPoint
                    )
                    {
                        node.Position = new GeoPoint3(at.X, at.Y, side * (point.Z - words));
                        break;
                    }
                }
            }
        }

        private static bool RedrawInPlane(
            DxfDimension dimension,
            DxfDatabase database,
            HashSet<string> sharedPictures,
            Action give
        )
        {
            DxfBlockTableRecord block = dimension.DimBlock;

            // A record that names no block at all, or a picture that is not there: the empty block it is given now stays
            // where nothing can be drawn into it, and AutoCAD opens a file with such a block where it refuses one with none.
            // The name of a block of the user's that is not there yet is left as it is.
            // A block is made only once there is a picture for it, or first for an annotative dimension, whose contexts
            // name it. DrawMissingPictures passes how, for a block of the name that lacks the flag of an anonymous one too.
            bool lacks =
                database != null
                && (block == null || (give != null && !block.IsAnonymous))
                && NamesNoPicture(dimension);
            give = give ?? (() => GiveNewPicture(database, dimension));

            if (lacks && dimension.Annotative == DxfAnnotativeStates.True)
            {
                // One whose style nothing can be drawn with throws here, before anything of it is changed.
                DxfDimStyleTableRecord style = dimension.GetDimstyleData();
                Picture(dimension, style, style.Dimtxt);
                give();
                block = dimension.DimBlock;
                lacks = false;
            }

            if (!lacks && (block == null || !block.IsAnonymous))
            {
                return false;
            }

            if (dimension.Annotative == DxfAnnotativeStates.True && dimension.DimensionPictures().Count > 0)
            {
                return RedrawAnnotative(dimension, database, sharedPictures);
            }

            DxfDimStyleTableRecord data = dimension.GetDimstyleData();
            StandLineByWords(dimension, data);
            // Read before the old picture goes: only words put beside the landing it shows may move their point.
            bool stood =
                LandingDrawn(dimension) is GeoPoint2 start
                && Math.Abs(dimension.TextPosition.X - start.X) > Tolerance.Default.EqualPoint;
            List<DxfEntity> picture = Picture(dimension, data, data.Dimtxt);

            if (picture == null)
            {
                if (lacks)
                {
                    give();
                }

                return false;
            }

            if (lacks)
            {
                give();
                block = dimension.DimBlock;
            }
            else if (database != null)
            {
                OwnEmptyPicture(database, dimension, sharedPictures);
                block = dimension.DimBlock;
            }

            foreach (DxfEntity old in block.ToList())
            {
                old.Erase();
            }

            Recorded(dimension, picture);

            if (stood)
            {
                RecordPutWords(dimension, data, picture);
            }

            if (dimension.Normal.Z < 0.0)
            {
                PlacePictureInOcs(dimension.Normal, picture);
                ReadFromBelow(dimension, data, picture);
            }

            DropLineweights(dimension.Item.File, picture);
            Fill(block, picture);

            dimension.ClearDimBlockPosition();
            BreakAgain(dimension);
            return true;
        }

        /// <summary>Whether the record of a dimension that has no block names none, or an anonymous one (group 2).</summary>
        private static bool NamesNoPicture(DxfDimension dimension)
        {
            string name = dimension.Item.File.ValueOf(dimension.Item, 2)?.Trim();
            return string.IsNullOrEmpty(name) || name[0] == '*';
        }

        /// <summary>
        /// Draws the pictures a drawing just opened lacks, those of the dimensions of model space and the layouts, as AutoCAD
        /// 2021 draws them when it opens the file: the dimensions of R2018 written by another program with no group 2, say, or
        /// with an empty block and no dimension style (group 3). One inside a block definition or an external reference is left
        /// as it is, and so is any other empty block, which AutoCAD takes for the picture. A 3-point angular one with an empty
        /// block is drawn from a DXF. A picture of the file that is one dimension's alone is marked its own (flag 32 of group
        /// 70), so that a move takes it along. Nothing is marked changed and no undo step is made. A picture that cannot be
        /// drawn is logged, and the drawing opens without it.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="dxf">Whether it was read from a DXF of R13 or later, where an empty block can be no picture.</param>
        internal static void DrawMissingPictures(DxfDatabase database, bool dxf)
        {
            var missing = new List<DxfDimension>();
            var unmarked = new List<DxfDimension>();
            CollectMissingPictures(database.ModelSpace, dxf, missing, unmarked);

            foreach (DxfLayout layout in database.Layouts)
            {
                if (layout.BlockTableRecord != null && layout.BlockTableRecord != database.ModelSpace)
                {
                    CollectMissingPictures(layout.BlockTableRecord, dxf, missing, unmarked);
                }
            }

            if (missing.Count == 0 && unmarked.Count == 0)
            {
                return;
            }

            // A drawing of R12 opened as it is stored has no subclass markers, and is left as it is.
            if (database.File.HasMarkers && unmarked.Count > 0)
            {
                MarkOwnPictures(database, unmarked);
            }

            HashSet<string> sharedPictures =
                missing.Count > 0 ? CadPropertyEditor.SharedPictures(database) : new HashSet<string>();
            int last = -1;

            foreach (DxfDimension dimension in missing)
            {
                try
                {
                    // The mark of an arc length dimension is of the linetype Continuous, which AutoCAD adds to any drawing
                    // without it.
                    if (dimension is DxfArcDimension && database.File.TableItem("LTYPE") != null)
                    {
                        CadDrawingFile.AddContinuous(database);
                    }

                    void Give()
                    {
                        last = last < 0 ? LastPictureNumber(database) : last;

                        // A dimension that shared an empty block was given one the table named, which may be the next number.
                        do
                        {
                            last++;
                        } while (database.BlockTable.Has(PictureName(last)));

                        GiveMissingBlock(database, dimension, last);
                    }

                    // The block drawn is the dimension's own (flag 32 of group 70), as AutoCAD writes it: a move takes it along.
                    if (Redraw(dimension, database, sharedPictures, Give))
                    {
                        dimension.DimBlock = dimension.DimBlock;
                    }
                }
                catch (Exception exception)
                    when (!(exception is OperationCanceledException || exception is OutOfMemoryException))
                {
                    // A record with a value no picture can be drawn with, DIMDSEP a line feed say, is left without one: the
                    // drawing opens, as it does in AutoCAD 2021.
                    GeometryHelperLog.Warn(
                        "CadDocument: the picture of dimension " + dimension.Handle + " could not be drawn.",
                        exception
                    );

                    foreach (DxfEntity part in dimension.DimBlock?.ToList() ?? new List<DxfEntity>())
                    {
                        part.Erase();
                    }
                }
            }
        }

        /// <summary>
        /// Marks the picture of each dimension its own (flag 32 of group 70) where nothing else of the drawing is drawn by it:
        /// no other dimension, in a layout or a block, no INSERT and no annotation scale context of another dimension.
        /// </summary>
        private static void MarkOwnPictures(DxfDatabase database, List<DxfDimension> unmarked)
        {
            Dictionary<string, int> drawn = database.File.UsageOfRecords().Drawn;
            var ofOthers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfDimension dimension in CadPropertyEditor.ActiveDimensions(database))
            {
                string own = dimension.Item.File.ValueOf(dimension.Item, 2)?.Trim();

                foreach ((string Key, string Block, bool Default) context in ContextPictureNames(dimension))
                {
                    if (context.Block != null && !string.Equals(context.Block, own, StringComparison.OrdinalIgnoreCase))
                    {
                        ofOthers.Add(context.Block);
                    }
                }
            }

            foreach (DxfDimension dimension in unmarked)
            {
                DxfBlockTableRecord block = dimension.DimBlock;

                if (drawn.TryGetValue(block.Name, out int uses) && uses == 1 && !ofOthers.Contains(block.Name))
                {
                    dimension.DimBlock = block;
                }
            }
        }

        /// <summary>
        /// The highest number of a <c>*D</c> the drawing has a block of, or an INSERT, a dimension or one of its annotation
        /// scale contexts names. The table's own naming reads the whole file for each block while the file names blocks it has not:
        /// 41 s for 5 000 dimensions.
        /// </summary>
        private static int LastPictureNumber(DxfDatabase database)
        {
            int last = 0;

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                last = Math.Max(last, PictureNumber(block.Name));
            }

            foreach (string name in database.File.UsageOfRecords().Drawn.Keys)
            {
                last = Math.Max(last, PictureNumber(name));
            }

            foreach (DxfDimension dimension in CadPropertyEditor.ActiveDimensions(database))
            {
                foreach ((string Key, string Block, bool Default) context in ContextPictureNames(dimension))
                {
                    last = Math.Max(last, PictureNumber(context.Block));
                }
            }

            return last;
        }

        /// <summary>
        /// Gives a dimension an empty <c>*D</c> block of its own, named by the default one of its annotation scale contexts
        /// too.
        /// </summary>
        private static void GiveMissingBlock(DxfDatabase database, DxfDimension dimension, int number)
        {
            var own = new DxfBlockTableRecord { Name = PictureName(number), MadeFlags = 1 };
            database.BlockTable.AddAnonymous(own);
            dimension.DimBlock = own;

            foreach ((string Key, string Block, bool Default) context in ContextPictureNames(dimension).ToList())
            {
                if (context.Default)
                {
                    dimension.SetContextBlock(context.Key, own);
                }
            }
        }

        /// <summary>
        /// Each annotation scale context of a dimension: its key, the picture block it names (group 2) and whether it is the
        /// default (290).
        /// </summary>
        private static IEnumerable<(string Key, string Block, bool Default)> ContextPictureNames(DxfDimension dimension)
        {
            DxfDBDictionary contexts = DisplayBuilder.ScaleContextsOf(dimension);

            if (contexts == null)
            {
                yield break;
            }

            foreach (DxfDBDictionaryEntry entry in contexts)
            {
                DxfItem item = entry.Value?.Item;

                if (item == null)
                {
                    continue;
                }

                string marker = null;
                string block = null;
                bool isDefault = false;

                foreach (DxfTypedValue group in item.File.ObjectGroupsOf(item))
                {
                    if (group.TypeCode == 100)
                    {
                        marker = group.Value.Trim();
                    }
                    else if (group.TypeCode == 2 && marker == "AcDbDimensionObjectContextData")
                    {
                        block = group.Value.Trim();
                    }
                    else if (group.TypeCode == 290 && marker == "AcDbObjectContextData")
                    {
                        isDefault = group.Value.Trim() == "1";
                    }
                }

                yield return (entry.Key, block, isDefault);
            }
        }

        /// <summary>The name of an anonymous picture block of a number: <c>*D7</c>.</summary>
        private static string PictureName(int number) => "*D" + number.ToString(CultureInfo.InvariantCulture);

        /// <summary>The number of an anonymous picture block's name, 7 for <c>*D7</c>; 0 for any other name.</summary>
        private static int PictureNumber(string name) =>
            name != null
            && name.StartsWith("*D", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(name.Substring(2), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && number < 1000000000
                ? number
                : 0;

        private static void CollectMissingPictures(
            DxfBlockTableRecord space,
            bool dxf,
            List<DxfDimension> missing,
            List<DxfDimension> unmarked
        )
        {
            foreach (DxfEntity entity in space)
            {
                if (!(entity is DxfDimension dimension) || dimension.IsErased)
                {
                    continue;
                }

                DxfBlockTableRecord block = dimension.DimBlock;

                if (
                    block == null
                    || (
                        dxf
                        && (
                            dimension is DxfPoint3AngularDimension
                            || dimension.Item.File.ValueOf(dimension.Item, 3) == null
                        )
                        && !block.Any(part => !part.IsErased)
                    )
                )
                {
                    missing.Add(dimension);
                }
                else if (
                    block.IsAnonymous
                    && int.TryParse(dimension.Item.File.ValueOf(dimension.Item, 70), out int kind)
                    && (kind & 32) == 0
                )
                {
                    unmarked.Add(dimension);
                }
            }
        }

        /// <summary>
        /// Whether the picture drawn before is of the rim the radius or diameter has now: its block holds the definition point
        /// AutoCAD puts at the rim.
        /// </summary>
        private static bool RimDrawn(DxfDimension dimension)
        {
            GeoPoint3? rim =
                dimension is DxfRadialDimension radial ? radial.ChordPoint
                : dimension is DxfDiametricDimension diameter ? diameter.ChordPoint
                : (GeoPoint3?)null;

            return rim.HasValue
                && dimension.DimBlock != null
                && dimension
                    .DimBlock.OfType<DxfDBPoint>()
                    .Any(p => !p.IsErased && (P2(p.Position) - P2(rim.Value)).Length <= Tolerance.Default.EqualPoint);
        }

        /// <summary>
        /// Writes into a radius or a diameter whose words were put by hand (DIMTMOVE 0) the point its new picture stands them
        /// by (group 11), which is never nearer the start of their landing than the point they had, as AutoCAD 2021 does: "R15.00"
        /// standing next to its landing's start is moved out from 6.04 to 11.46 along it when its height goes from 2.5 to 5;
        /// words pulled 40 out stay there, and so do words whose height comes down again.
        /// </summary>
        private static void RecordPutWords(
            DxfDimension dimension,
            DxfDimStyleTableRecord style,
            List<DxfEntity> picture
        )
        {
            if (
                dimension.UsingDefaultTextPosition
                || style.Dimtmove != 0
                || !(dimension is DxfRadialDimension || dimension is DxfDiametricDimension)
                || !(RecordedPoint(picture) is GeoPoint3 recorded)
                // Words the style now turns along their line (DIMTIH or DIMTOH off) keep the point they had.
                || (
                    ExplicitTextRotation(dimension) == null
                    && picture
                        .OfType<DxfMText>()
                        .Any(words => Math.Abs(Math.Sin(words.Rotation)) > Tolerance.Default.EqualVector)
                )
            )
            {
                return;
            }

            var point = new GeoPoint3(recorded.X, recorded.Y, dimension.TextPosition.Z);

            if ((point - dimension.TextPosition).Length > Tolerance.Default.EqualPoint)
            {
                dimension.TextPosition = point;
                dimension.UsingDefaultTextPosition = false;
            }
        }

        /// <summary>The centre of a diameter dimension, the middle of its two points on the circle.</summary>
        private static GeoPoint3 MiddleOf(DxfDimension dimension)
        {
            var diameter = (DxfDiametricDimension)dimension;
            return diameter.ChordPoint + (diameter.FarChordPoint - diameter.ChordPoint) * 0.5;
        }

        /// <summary>
        /// Moves the dimension line point (group 10) of a linear or aligned dimension with level words put past an extension
        /// line to where its line runs through the start of their landing, as AutoCAD 2021 writes it with the picture it draws:
        /// new words or a new height move the line, and leave the words' point. See <see cref="TryLanding"/>.
        /// </summary>
        private static void StandLineByWords(DxfDimension dimension, DxfDimStyleTableRecord style)
        {
            if (
                dimension.UsingDefaultTextPosition
                || !(dimension is DxfRotatedDimension || dimension is DxfAlignedDimension)
                || ObliqueOf(dimension) != 0.0
            )
            {
                return;
            }

            GeoPoint2 p1;
            GeoPoint2 p2;
            GeoPoint3 onLine;

            if (dimension is DxfRotatedDimension rotated)
            {
                p1 = P2(rotated.XLine1Point);
                p2 = P2(rotated.XLine2Point);
                onLine = rotated.DimLinePoint;
            }
            else
            {
                var aligned = (DxfAlignedDimension)dimension;
                p1 = P2(aligned.XLine1Point);
                p2 = P2(aligned.XLine2Point);
                onLine = aligned.DimLinePoint;
            }

            double angle = LineAngleOf(dimension);

            if (
                !IsFinitePoint(P3(p1))
                || !IsFinitePoint(P3(p2))
                || !IsFinitePoint(onLine)
                || !IsFinitePoint(dimension.TextPosition)
                || !IsFiniteNumber(angle)
            )
            {
                return;
            }

            var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            GeoPoint2 q1 = Foot(p1, P2(onLine), along, 0.0);
            GeoPoint2 q2 = Foot(p2, P2(onLine), along, 0.0);
            Sizes(
                style,
                style.Dimscale,
                style.Dimtxt,
                out _,
                out double arrow,
                out double height,
                out double gap,
                out _,
                out _
            );
            string words = Formatted(dimension, Math.Abs(Dot(p2 - p1, along)), string.Empty);

            if (
                string.IsNullOrEmpty(words)
                || !TryLanding(
                    style,
                    P2(dimension.TextPosition),
                    q1,
                    q2,
                    along,
                    WordsWidth(style, words, height, out _),
                    gap,
                    arrow,
                    ExplicitTextRotation(dimension),
                    out Landing landing
                )
            )
            {
                return;
            }

            var across = new GeoVector2(-along.Y, along.X);
            double shift = Dot(landing.Bend - q1, across);

            if (Math.Abs(shift) <= Tolerance.Default.EqualPoint)
            {
                return;
            }

            GeoPoint2 moved = q2 + across * shift;
            var point = new GeoPoint3(moved.X, moved.Y, onLine.Z);

            if (dimension is DxfRotatedDimension turned)
            {
                turned.DimLinePoint = point;
            }
            else
            {
                ((DxfAlignedDimension)dimension).DimLinePoint = point;
            }
        }

        /// <summary>
        /// Whether moving a dimension in a drawing moves the entities of its picture block with it, as GeometryHelper's
        /// <c>TransformBy</c> does: for a dimension drawn by a block of its own (flag 32 of group 70) whose block is not placed
        /// by group 12. A dimension read with no flag 32, or with a group 12, is moved and its picture left where it was.
        /// </summary>
        private static bool LibraryMovesPicture(DxfDimension dimension)
        {
            if (!dimension.IsResident)
            {
                return false;
            }

            return int.TryParse(
                    dimension.Item.File.ValueOf(dimension.Item, 70)?.Trim(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out int kind
                )
                && (kind & 32) != 0
                && dimension.Item.File.ValueOf(dimension.Item, 12) == null;
        }

        private static void PlacePictureInOcs(GeoVector3 normal, List<DxfEntity> picture)
        {
            GeoTransform3 toOcs = DxfDimension.Frame(normal, true);

            foreach (DxfEntity entity in picture)
            {
                entity.TransformBy(toOcs);
            }
        }

        /// <summary>
        /// The words of a picture laid into the plane of a normal pointing down, as AutoCAD 2021 writes them there: an MTEXT of
        /// normal (0, 0, 1) in the block, read from the left or from below along the axes of the UCS it was made in (group 51),
        /// so that an aligned dimension from (0, 0) to (17.32, 10) of a UCS turned 180 about x reads at -30 degrees of it. Words
        /// given an angle of their own keep that angle.
        /// </summary>
        private static void ReadFromBelow(DxfDimension dimension, DxfDimStyleTableRecord style, List<DxfEntity> picture)
        {
            // An ordinate dimension reads its group 51 itself; any other is in its turned frame here, where the group is 0.
            // Seen in the plane of the normal, the x axis of that UCS stands at -51.
            double level = IsFiniteNumber(dimension.HorizontalRotation) ? dimension.HorizontalRotation : 0.0;
            var axis = new GeoVector2(Math.Cos(level), -Math.Sin(level));

            foreach (DxfMText words in picture.OfType<DxfMText>())
            {
                GeoVector3 direction = words.ReadingDirection;

                if (dimension.TextRotation != 0.0)
                {
                    direction = new GeoVector3(-direction.X, direction.Y, 0.0);
                }
                else
                {
                    double on = direction.X * axis.X + direction.Y * axis.Y;
                    double up = axis.X * direction.Y - axis.Y * direction.X;
                    bool readable =
                        on > Tolerance.Default.EqualVector || (on >= -Tolerance.Default.EqualVector && up > 0.0);

                    if (readable == style.Dimtxtdirection)
                    {
                        direction = new GeoVector3(-direction.X, -direction.Y, 0.0);
                    }
                }

                words.Normal = new GeoVector3(0.0, 0.0, 1.0);
                words.Direction = direction;
            }
        }

        /// <summary>
        /// Restores a mirrored plan dimension whose normal was turned over to (0, 0, -1) by a reflection back to the world
        /// XY plane (0, 0, 1), keeps its stored angles in [0, 2*pi), and reflects any oblique slant, matching AutoCAD 2021
        /// on MIRROR and on EXPLODE of a mirrored INSERT.
        /// </summary>
        internal static void UprightMirroredDimension(DxfDimension dimension)
        {
            dimension.Normal = new GeoVector3(0.0, 0.0, 1.0);
            NormalizeDimensionAngles(dimension, reflectOblique: true);
        }

        /// <summary>
        /// Records a dimension exploded from a block reference for redraw: a plan dimension from a mirrored INSERT whose
        /// normal was flipped to (0, 0, -1) is restored to (0, 0, 1) first (GeometryHelper's <c>Explode</c> already clears
        /// group 51 on 3D-uniform inserts and transforms it on 3D non-uniform ones, matching AutoCAD 2021).
        /// </summary>
        internal static void CollectExplodedDimension(
            DxfBlockReference insert,
            DxfEntity piece,
            List<DxfDimension> dimensions
        )
        {
            if (insert == null || !(piece is DxfDimension dimension))
            {
                return;
            }

            FollowExplodedContexts(dimension, insert);

            if (dimension.HasFlatNormal)
            {
                NormalizeDimensionAngles(dimension, reflectOblique: false);
                dimensions.Add(dimension);
                return;
            }

            GeoVector3 factors = insert.ScaleFactors;

            if (factors.X * factors.Y * factors.Z < 0.0 && IsFlippedFlatNormal(dimension.Normal))
            {
                UprightMirroredDimension(dimension);
                dimensions.Add(dimension);
            }
        }

        /// <summary>Redraws dimensions collected while exploding block references, scanning shared picture blocks once.</summary>
        internal static void RedrawExplodedDimensions(DxfDatabase database, List<DxfDimension> dimensions) =>
            RedrawDimensions(database, dimensions);

        /// <summary>Redraws a batch of dimensions, scanning shared picture blocks once.</summary>
        internal static void RedrawDimensions(DxfDatabase database, List<DxfDimension> dimensions)
        {
            if (dimensions.Count == 0)
            {
                return;
            }

            HashSet<string> sharedPictures = CadPropertyEditor.SharedPictures(database);

            foreach (DxfDimension dimension in dimensions)
            {
                Redraw(dimension, database, sharedPictures);
            }
        }

        /// <summary>
        /// Records a plan dimension whose picture was scaled, turned or mirrored by <paramref name="transform"/> for redraw.
        /// A scaled one, but one of R12 whose words are TEXT: AutoCAD 2021 writes what it now measures, its arrowheads and
        /// words the size the style says ("53.68" scaled by 0.5 reads "26.84"). A turned or mirrored one where the picture
        /// turned is not the one AutoCAD 2021 draws anew: words turned by group 53 (at <c>53 - 51</c>), words put by hand,
        /// words kept level (DIMTIH, DIMTOH) and words the turn left upside down ("40.00" turned 180). Else the turned
        /// picture stands, which costs no redraw. An annotative one that is only turned is recorded where group 53 is set.
        /// </summary>
        internal static void CollectTurnedDimension(
            DxfEntity entity,
            GeoTransform3 transform,
            Tolerance tolerance,
            List<DxfDimension> dimensions
        )
        {
            if (
                entity is DxfDimension dimension
                && dimension.HasFlatNormal
                && (
                    // A picture with no MTEXT in it (R12 writes TEXT) was not drawn as this draws: it is carried, as it was.
                    Resizes(transform, tolerance) && dimension.DimBlock?.OfType<DxfMText>().Any() != false
                    || Turns(transform, tolerance)
                        && (
                            dimension.TextRotation != 0.0
                            || dimension.Annotative != DxfAnnotativeStates.True && TurnedPictureIsWrong(dimension)
                        )
                )
            )
            {
                dimensions.Add(dimension);
            }
        }

        /// <summary>Whether a transformation takes the XY plane out of itself.</summary>
        private static bool Tilts(GeoTransform3 transform, Tolerance tolerance)
        {
            double z = transform.Transform(GeoPoint3.Origin).Z;
            return Math.Abs(transform.Transform(new GeoPoint3(1, 0, 0)).Z - z) > tolerance.EqualVector
                || Math.Abs(transform.Transform(new GeoPoint3(0, 1, 0)).Z - z) > tolerance.EqualVector;
        }

        /// <summary>Whether a transformation changes lengths in the XY plane, and is not only a move, a turn or a mirror.</summary>
        private static bool Resizes(GeoTransform3 transform, Tolerance tolerance)
        {
            if (transform == null)
            {
                return false;
            }

            GeoPoint3 origin = transform.Transform(GeoPoint3.Origin);
            GeoVector3 x = transform.Transform(new GeoPoint3(1, 0, 0)) - origin;
            return Math.Abs(x.Length - 1.0) > tolerance.EqualVector;
        }

        /// <summary>
        /// Erases the picture of a linear or aligned dimension about to be scaled, or turned with level words (DIMTIH,
        /// DIMTOH), at their default place and so sure to have it drawn anew, so that the move does not change what is then
        /// thrown away: ROTATE of 2,000 spent a fifth of its time on that. True where it did, and the dimension is to be
        /// redrawn; false, and nothing changed, for every other, which <see cref="CollectTurnedDimension"/> decides after
        /// the move as before.
        /// </summary>
        internal static bool EmptyToDrawAnew(
            DxfEntity entity,
            GeoTransform3 transform,
            Tolerance tolerance,
            Lazy<HashSet<string>> shared
        )
        {
            if (
                !(entity is DxfRotatedDimension || entity is DxfAlignedDimension)
                || !(entity is DxfDimension dimension)
                || !dimension.HasFlatNormal
                || !(Turns(transform, tolerance) || Resizes(transform, tolerance))
                // One tilted out of its plane (MIRROR3D, ALIGN in space) is carried there, as it was.
                || Tilts(transform, tolerance)
                || transform.GetDeterminant() < 0.0
                || dimension.Annotative == DxfAnnotativeStates.True
                || !dimension.UsingDefaultTextPosition
                || dimension.TextRotation != 0.0
            )
            {
                return false;
            }

            DxfBlockTableRecord block = dimension.DimBlock;

            // Only a picture of its own drawn as this draws one: R12's words are TEXT, and such a picture is carried.
            if (
                block == null
                || !block.IsAnonymous
                || !block.OfType<DxfMText>().Any()
                || shared.Value.Contains(block.Name)
            )
            {
                return false;
            }

            DxfDimStyleTableRecord data = dimension.GetDimstyleData();

            if (!(data.Dimtih || data.Dimtoh || Resizes(transform, tolerance)))
            {
                return false;
            }

            foreach (DxfEntity old in block.ToList())
            {
                old.Erase();
            }

            return true;
        }

        /// <summary>Whether the picture of a dimension just turned differs from the one drawn anew (see the caller).</summary>
        private static bool TurnedPictureIsWrong(DxfDimension dimension)
        {
            // An ordinate dimension measures along the world's axes however it was turned: its words and leader are anew.
            if (dimension.DimBlock == null || dimension is DxfOrdinateDimension)
            {
                return true;
            }

            // A picture with no MTEXT in it (R12 writes TEXT) was not drawn as this draws: it is carried, as it was.
            if (!dimension.DimBlock.OfType<DxfMText>().Any())
            {
                return false;
            }

            if (!dimension.UsingDefaultTextPosition)
            {
                return true;
            }

            foreach (DxfMText words in dimension.DimBlock.OfType<DxfMText>())
            {
                // Words reading from the left or from below have their direction in the right half plane, straight up included.
                double across = Math.Cos(words.Rotation);

                if (across < -UprightSlack || across <= UprightSlack && Math.Sin(words.Rotation) < 0.0)
                {
                    return true;
                }
            }

            DxfDimStyleTableRecord data = dimension.GetDimstyleData();
            return data.Dimtih || data.Dimtoh;
        }

        private static bool IsFlippedFlatNormal(GeoVector3 normal)
        {
            double slack = Tolerance.Default.EqualVector;
            return Math.Abs(normal.X) <= slack && Math.Abs(normal.Y) <= slack && Math.Abs(normal.Z + 1.0) <= slack;
        }

        private static void NormalizeDimensionAngles(DxfDimension dimension, bool reflectOblique)
        {
            if (dimension is DxfRotatedDimension rotated)
            {
                rotated.Rotation = WholeTurnRadians(rotated.Rotation);

                if (reflectOblique && rotated.Oblique != 0.0)
                {
                    rotated.Oblique = WholeTurnRadians(-rotated.Oblique);
                }
            }
            else if (dimension is DxfAlignedDimension aligned)
            {
                if (reflectOblique && aligned.Oblique != 0.0)
                {
                    aligned.Oblique = WholeTurnRadians(-aligned.Oblique);
                }
            }
            else if (dimension is DxfOrdinateDimension ordinate)
            {
                ordinate.HorizontalRotation = WholeTurnRadians(ordinate.HorizontalRotation);
            }
        }

        private static double WholeTurnRadians(double angle)
        {
            double turn = Turned(angle);
            return Math.Abs(turn) <= 1E-12 || Math.Abs(turn - 2.0 * Math.PI) <= 1E-12 ? 0.0 : turn;
        }

        /// <summary>
        /// The angle a dimension's explicit text rotation (group 53) draws at in the world XY plane: <c>TextRotation -
        /// HorizontalRotation</c> wrapped into <c>[0, 2*pi)</c>, matching AutoCAD 2021; null when no explicit rotation is set.
        /// </summary>
        private static double? ExplicitTextRotation(DxfDimension dimension)
        {
            if (dimension.TextRotation == 0.0)
            {
                return null;
            }

            double horizontal = IsFiniteNumber(dimension.HorizontalRotation) ? dimension.HorizontalRotation : 0.0;
            return WholeTurnRadians(dimension.TextRotation - horizontal);
        }

        /// <summary>
        /// The group 53 (<see cref="DxfDimension.TextRotation"/>) value that draws a dimension's text at
        /// <paramref name="worldAngle"/> in the world XY plane: <c>worldAngle + HorizontalRotation</c> wrapped into
        /// <c>[0, 2*pi)</c>, so <see cref="ExplicitTextRotation"/> (<c>53 - 51</c>) draws at <paramref name="worldAngle"/>;
        /// null clears group 53 to zero (the style's default).
        /// </summary>
        private static double StoredTextRotation(DxfDimension dimension, double? worldAngle)
        {
            if (!worldAngle.HasValue)
            {
                return 0.0;
            }

            double horizontal = IsFiniteNumber(dimension.HorizontalRotation) ? dimension.HorizontalRotation : 0.0;
            return WholeTurnRadians(worldAngle.Value + horizontal);
        }

        /// <summary>
        /// The picture of a dimension of the drawing from its points, as its command made it; null for a kind the commands do
        /// not make. The words are the measurement as the dimension writes it, put in place of the &lt;&gt; of its own text,
        /// dressed as its variables say (DIMTFILL's mask, DIMTXTDIRECTION; see <see cref="Dressed"/>).
        /// </summary>
        private static List<DxfEntity> Picture(DxfDimension dimension, DxfDimStyleTableRecord style, double textHeight)
        {
            if (!IsFinitePoint(dimension.TextPosition) || !IsFiniteNumber(dimension.TextRotation))
            {
                return null;
            }

            // A DIMLWD or DIMLWE that is no lineweight, which a file can hold, draws by layer, as AutoCAD 2021 draws it.
            if (dimension.Item.File.Database?.IsValidLineWeight((int)style.Dimlwd) == false)
            {
                style.Dimlwd = DxfLineWeight.ByLayer;
            }

            if (dimension.Item.File.Database?.IsValidLineWeight((int)style.Dimlwe) == false)
            {
                style.Dimlwe = DxfLineWeight.ByLayer;
            }

            List<DxfEntity> picture = KindPicture(dimension, style, textHeight);

            if (picture == null)
            {
                return null;
            }

            // Words moved by DIMTEDIT stand where they were put, and words turned by DIMEDIT or DIMTEDIT read at their angle. Those
            // of a linear dimension, a radius, a diameter or an angle are put by their picture about the point, which may be one of
            // its line or arc.
            DxfMText words = picture.OfType<DxfMText>().FirstOrDefault();
            bool laidOut = !(dimension is DxfOrdinateDimension);

            if (words != null && !dimension.UsingDefaultTextPosition && !laidOut)
            {
                // Words parted at \X are two texts about the point recorded for them, which move together, their box too.
                if (picture.OfType<DxfMText>().Skip(1).Any() && RecordedPoint(picture) is GeoPoint3 recorded)
                {
                    GeoVector3 shift = dimension.TextPosition - recorded;

                    foreach (DxfEntity part in picture.Skip(picture.IndexOf(words)))
                    {
                        if (part is DxfMText || part is DxfLine)
                        {
                            part.TransformBy(GeoTransform3.Translation(shift));
                        }
                    }
                }
                else
                {
                    words.Location = dimension.TextPosition;
                }
            }

            double? explicitTextRotation = ExplicitTextRotation(dimension);

            if (words != null && explicitTextRotation.HasValue)
            {
                words.Rotation = explicitTextRotation.Value;
            }

            // The box of a DIMGAP below nought goes with the words: the four sides after them drawn again about them.
            int index = words == null ? -1 : picture.IndexOf(words);

            if (
                style.Dimgap < 0.0
                && index >= 0
                && index + 4 < picture.Count
                && picture.Skip(index + 1).Take(4).All(e => e is DxfLine)
            )
            {
                double scale = PositiveScale(style.Dimscale);
                double width = WordsWidth(style, words.Contents, words.TextHeight, out double tall);
                List<DxfLine> sides = Frame(
                    P2(words.Location),
                    words.Rotation,
                    width,
                    tall,
                    Math.Abs(style.Dimgap) * scale
                );

                for (int i = 0; i < 4; i++)
                {
                    picture[index + 1 + i] = Tag(Lined(sides[i], style.Dimclrd, style.Dimlwd), CadStylePart.TextFrame);
                }
            }

            // An inspection dimension: its words in a frame between the label and the rate (DIMINSPECT).
            Inspected(dimension, style, picture, words);
            Dressed(style, picture);
            return picture;
        }

        private static List<DxfEntity> KindPicture(
            DxfDimension dimension,
            DxfDimStyleTableRecord style,
            double textHeight
        )
        {
            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                    return LinearPicture(
                        dimension,
                        style,
                        textHeight,
                        P2(rotated.XLine1Point),
                        P2(rotated.XLine2Point),
                        P2(rotated.DimLinePoint),
                        LineAngleOf(rotated)
                    );
                case DxfAlignedDimension aligned:
                    GeoPoint2 a = P2(aligned.XLine1Point);
                    GeoPoint2 b = P2(aligned.XLine2Point);
                    return LinearPicture(
                        dimension,
                        style,
                        textHeight,
                        a,
                        b,
                        P2(aligned.DimLinePoint),
                        Math.Atan2(b.Y - a.Y, b.X - a.X)
                    );
                case DxfOrdinateDimension ordinate:
                    return OrdinatePicture(dimension, style, textHeight, ordinate);
                case DxfRadialDimension radial:
                    return RadialPicture(dimension, style, textHeight, P2(radial.Center), P2(radial.ChordPoint), false);
                case DxfDiametricDimension diametric:
                    GeoPoint2 chord = P2(diametric.ChordPoint);
                    GeoPoint2 far = P2(diametric.FarChordPoint);
                    return RadialPicture(
                        dimension,
                        style,
                        textHeight,
                        new GeoPoint2((chord.X + far.X) / 2.0, (chord.Y + far.Y) / 2.0),
                        chord,
                        true
                    );
                case DxfPoint3AngularDimension three:
                    return AngularPicture(
                        dimension,
                        style,
                        textHeight,
                        null,
                        null,
                        P2(three.CenterPoint),
                        new[] { P2(three.XLine1Point), P2(three.XLine2Point) },
                        P2(three.ArcPoint)
                    );
                case DxfArcDimension arcLength:
                    return ArcLengthPicture(arcLength, style, textHeight, out _);
                case DxfRadialDimensionLarge jogged:
                    return JoggedPicture(jogged, style, textHeight);
                case DxfLineAngularDimension2 two:
                    var first = new DxfLine(two.XLine1Start, two.XLine1End);
                    var second = new DxfLine(two.XLine2Start, two.XLine2End);
                    return Meet(first, second, new Tolerance(1E-9, 1E-9), out GeoPoint2 vertex)
                        ? AngularPicture(
                            dimension,
                            style,
                            textHeight,
                            first,
                            second,
                            vertex,
                            new GeoPoint2[2],
                            P2(two.ArcPoint)
                        )
                        : null;
                default:
                    return null;
            }
        }

        internal static double PositiveScale(double scale) => scale > 0.0 && Guard.IsFinite(scale) ? scale : 1.0;

        private static bool IsFiniteNumber(double value) => Guard.IsFinite(value);

        private static bool IsFinitePoint(GeoPoint3 point) =>
            IsFiniteNumber(point.X) && IsFiniteNumber(point.Y) && IsFiniteNumber(point.Z);

        private static bool IsFiniteSpan(GeoPoint2 a, GeoPoint2 b) => IsFiniteNumber((b - a).Length);

        private static List<DxfEntity> LinearPicture(
            DxfDimension dimension,
            DxfDimStyleTableRecord style,
            double textHeight,
            GeoPoint2 p1,
            GeoPoint2 p2,
            GeoPoint2 onLine,
            double angle
        )
        {
            if (
                !IsFinitePoint(P3(p1))
                || !IsFinitePoint(P3(p2))
                || !IsFinitePoint(P3(onLine))
                || !IsFiniteNumber(angle)
                || !IsFiniteSpan(p1, p2)
                || !IsFiniteSpan(p1, onLine)
                || !IsFiniteSpan(p2, onLine)
            )
            {
                return null;
            }

            var along = new GeoVector2(Math.Cos(angle), Math.Sin(angle));
            double measured = Math.Abs((p2 - p1).X * along.X + (p2 - p1).Y * along.Y);
            double oblique = ObliqueOf(dimension);

            if (!IsFiniteNumber(oblique))
            {
                return null;
            }

            GeoPoint2 q1 = Foot(p1, onLine, along, oblique);
            GeoPoint2 q2 = Foot(p2, onLine, along, oblique);

            if (
                !IsFinitePoint(P3(q1))
                || !IsFinitePoint(P3(q2))
                || !IsFiniteSpan(p1, q1)
                || !IsFiniteSpan(p2, q2)
                || !IsFiniteSpan(q1, q2)
            )
            {
                return null;
            }

            string words = Formatted(dimension, measured, string.Empty);
            GeoPoint2? jog = JogOf(dimension);
            GeoPoint2? placed = dimension.UsingDefaultTextPosition ? (GeoPoint2?)null : P2(dimension.TextPosition);
            return Linear(
                style,
                style.Dimscale,
                textHeight,
                p1,
                p2,
                q1,
                q2,
                words,
                placed,
                jog,
                jog.HasValue ? JogHeight(dimension, style, textHeight) : 0.0,
                ExplicitTextRotation(dimension),
                dimension.FlipFirstArrow,
                dimension.FlipSecondArrow,
                angle,
                dimension.Normal.Z < 0.0
            );
        }

        /// <summary>
        /// The direction a linear dimension's extension lines run in, in radians from the x axis, as DIMEDIT Oblique slants them;
        /// nought for none, where they stand square to the dimension line. The dimension keeps the angle from its line (group
        /// 52, AutoCAD's Oblique), so this is the line's angle and that one together: AutoCAD 2021 gives an Oblique of 30 to a
        /// DIMLINEAR rotated 30 that DIMEDIT slants to 60, and draws its extension lines at 60.
        /// </summary>
        internal static double ObliqueOf(DxfDimension dimension)
        {
            double oblique =
                dimension is DxfRotatedDimension rotated ? rotated.Oblique
                : dimension is DxfAlignedDimension aligned ? aligned.Oblique
                : 0.0;

            if (oblique == 0.0)
            {
                return 0.0;
            }

            double direction = LineAngleOf(dimension) + (dimension.Normal.Z < 0.0 ? -oblique : oblique);
            return direction == 0.0 ? 2.0 * Math.PI : direction;
        }

        /// <summary>
        /// The angle of a linear dimension's line in radians from the world x axis, which its oblique angle is measured
        /// from: a rotated one's rotation (mirrored to <c>pi - Rotation</c> when <c>Normal.Z &lt; 0</c>), an aligned one's
        /// direction from its first extension line's origin to its second's.
        /// </summary>
        internal static double LineAngleOf(DxfDimension dimension)
        {
            switch (dimension)
            {
                case DxfRotatedDimension rotated:
                    return rotated.Normal.Z < 0.0 ? Math.PI - rotated.Rotation : rotated.Rotation;
                case DxfAlignedDimension aligned:
                    return Math.Atan2(
                        aligned.XLine2Point.Y - aligned.XLine1Point.Y,
                        aligned.XLine2Point.X - aligned.XLine1Point.X
                    );
                default:
                    return 0.0;
            }
        }

        /// <summary>
        /// Where the extension line from a point meets the dimension line through <paramref name="onLine"/> along
        /// <paramref name="along"/>: square to it, or along the oblique angle where one is set that is not along the line itself.
        /// </summary>
        internal static GeoPoint2 Foot(GeoPoint2 point, GeoPoint2 onLine, GeoVector2 along, double oblique)
        {
            if (oblique != 0.0)
            {
                var slant = new GeoVector2(Math.Cos(oblique), Math.Sin(oblique));
                double across = Cross(slant, along);

                if (Math.Abs(across) > 1E-9)
                {
                    double step = Cross(onLine - point, along) / across;

                    if (IsFiniteNumber(step))
                    {
                        GeoPoint2 hit = point + slant * step;

                        if (IsFiniteNumber(hit.X) && IsFiniteNumber(hit.Y))
                        {
                            return hit;
                        }
                    }
                }
            }

            return onLine + along * ((point - onLine).X * along.X + (point - onLine).Y * along.Y);
        }

        /// <summary>
        /// How wide and how high the words of a picture are, as AutoCAD 2021 measures them to lay the picture out: in the font of
        /// the style's text style (DIMTXSTY), as <see cref="CadDimensionWords"/> measures them; "R20" of arial.ttf 2.5 high is
        /// 5.965 wide and 2.553 high. Where the font is not measured, <paramref name="tall"/> is the height and the width 0.7
        /// of the height a letter, the codes %%c, %%d and %%p a letter each, as the diameter sign, the degree sign and
        /// plus-minus they stand for.
        /// </summary>
        internal static double WordsWidth(DxfDimStyleTableRecord style, string words, double height, out double tall)
        {
            DxfTextStyleTableRecord textStyle;

            try
            {
                textStyle = style?.Dimtxsty;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                textStyle = null;
            }

            if (CadDimensionWords.TryMeasure(textStyle, words, height, out double width, out tall))
            {
                return width;
            }

            tall = height;
            // The alignment code a dimension's words begin with takes no room.
            string letters = (words ?? string.Empty).Replace("\\A1;", string.Empty).Replace("\\A2;", string.Empty);

            foreach (string code in new[] { "%%c", "%%d", "%%p" })
            {
                letters = letters.Replace(code, "#").Replace(code.ToUpperInvariant(), "#");
            }

            return 0.7 * height * letters.Length;
        }

        /// <summary>
        /// The picture of a radius or a diameter. Where the words stand along the line is read from the text's place where it
        /// was moved (flag 128), and is the rim where it was not: words at their default place are laid out afresh as for a point
        /// on the rim, whatever block they stood in and whatever leader the record holds, as AutoCAD 2021 lays them out on MOVE (a
        /// radius of 30 at DIMSCALE 50 with group 40 of 12 and group 11 at (600, 200) stands with its words at (482.901, 71.466)
        /// after a MOVE of 10 and one back, the leader nought). Reading them back from the block fed the layout's own offset into
        /// the next one, and moved the words further along the line at every redraw. Words moved under DIMTMOVE 2 stand at the
        /// text's place itself.
        /// </summary>
        private static List<DxfEntity> RadialPicture(
            DxfDimension dimension,
            DxfDimStyleTableRecord style,
            double textHeight,
            GeoPoint2 center,
            GeoPoint2 chord,
            bool diameter
        )
        {
            if (
                !IsFinitePoint(P3(center))
                || !IsFinitePoint(P3(chord))
                || !IsFiniteSpan(center, chord)
                || !IsFiniteSpan(center, P2(dimension.TextPosition))
            )
            {
                return null;
            }

            double radius = (chord - center).Length;
            DxfMText words = dimension.DimBlock?.OfType<DxfMText>().FirstOrDefault();
            bool wordsUsable =
                words != null && IsFinitePoint(words.Location) && IsFiniteSpan(center, P2(words.Location));
            GeoVector2 toward =
                radius > 1E-12 ? chord - center
                : (P2(dimension.TextPosition) - center).Length > 1E-12 ? P2(dimension.TextPosition) - center
                : wordsUsable && (P2(words.Location) - center).Length > 1E-12 ? P2(words.Location) - center
                : new GeoVector2(1.0, 0.0);
            GeoVector2 outward = toward / toward.Length;
            // Words at their default place, as AutoCAD 2021 writes a radius or a diameter the fit or the room next to the rim put
            // them in (36 and 35), are laid out afresh as for a point on the rim.
            GeoPoint2? placed = dimension.UsingDefaultTextPosition ? (GeoPoint2?)null : P2(dimension.TextPosition);
            double reach =
                placed == null ? radius : (placed.Value - center).X * outward.X + (placed.Value - center).Y * outward.Y;
            // Words put off the line under DIMTMOVE 2 stand where they were put.
            bool free = !dimension.UsingDefaultTextPosition && dimension.Dimtmove == 2;
            // Level words put by hand stand beside the start of their landing, not on the radius's line: where the picture drawn
            // before shows that start, the line is put there again, and the words no nearer to it than they were.
            double stood = 0.0;

            if (placed.HasValue && !free && LandingDrawn(dimension) is GeoPoint2 bend)
            {
                reach = (bend - center).X * outward.X + (bend - center).Y * outward.Y;
                double run = placed.Value.X - bend.X;
                stood = Math.Abs(run) > Tolerance.Default.EqualPoint ? run : 0.0;
            }

            GeoPoint2 location = free ? placed.Value : center + outward * reach;
            GeoPoint2 far = center - outward * radius;
            return Radial(
                style,
                style.Dimscale,
                textHeight,
                center,
                radius,
                chord,
                far,
                location,
                diameter,
                Formatted(dimension, diameter ? 2.0 * radius : radius, DimensionPrefix(dimension)),
                !dimension.UsingDefaultTextPosition,
                free,
                outward,
                ExplicitTextRotation(dimension),
                stood
            );
        }

        /// <summary>
        /// The start of the level landing a radius or a diameter shows in the picture drawn before: a level line from the
        /// radius's line, the words' point (group 11) level with it. Null where the picture is of another rim (the circle grown
        /// or shrunk since) or shows no such landing, or group 11 was moved off its height. Of a dimension with no picture yet,
        /// the point of the radius's line at the height of the words' point.
        /// </summary>
        private static GeoPoint2? LandingDrawn(DxfDimension dimension)
        {
            if (!(dimension is DxfRadialDimension || dimension is DxfDiametricDimension))
            {
                return null;
            }

            // With no picture yet (DrawMissingPictures) the record alone tells it: AutoCAD 2021 draws the words at their point.
            bool drawn = dimension.DimBlock != null && dimension.DimBlock.Any(e => !e.IsErased);

            if (drawn && !RimDrawn(dimension))
            {
                return null;
            }

            GeoPoint2 chord = P2(
                dimension is DxfRadialDimension radial
                    ? radial.ChordPoint
                    : ((DxfDiametricDimension)dimension).ChordPoint
            );
            GeoPoint2 center = P2(dimension is DxfRadialDimension round ? round.Center : MiddleOf(dimension));
            double slack = Tolerance.Default.EqualPoint;

            if ((chord - center).Length <= slack)
            {
                return null;
            }

            GeoVector2 outward = (chord - center) / (chord - center).Length;
            double height = dimension.TextPosition.Y;

            if (!drawn)
            {
                return !dimension.UsingDefaultTextPosition && Math.Abs(outward.Y) > Tolerance.Default.EqualVector
                    ? center + outward * ((height - center.Y) / outward.Y)
                    : (GeoPoint2?)null;
            }

            foreach (DxfLine line in dimension.DimBlock.OfType<DxfLine>())
            {
                if (line.IsErased)
                {
                    continue;
                }

                GeoPoint2 start = P2(line.StartPoint);
                GeoPoint2 end = P2(line.EndPoint);

                foreach ((GeoPoint2 bend, GeoPoint2 other) in new[] { (start, end), (end, start) })
                {
                    if (
                        Math.Abs(other.X - bend.X) > slack
                        && Math.Abs(other.Y - bend.Y) <= slack
                        && Math.Abs(bend.Y - height) <= slack
                        && Math.Abs(Cross(outward, bend - center)) <= slack
                        && Math.Abs(outward.Y) > Tolerance.Default.EqualVector
                    )
                    {
                        return bend;
                    }
                }
            }

            // A picture with both dimension lines suppressed shows no landing: its level words, still at their point, tell it.
            if (
                Math.Abs(outward.Y) > Tolerance.Default.EqualVector
                && !dimension.DimBlock.Any(e => !e.IsErased && (e is DxfSolid || e is DxfBlockReference))
                && dimension.DimBlock.OfType<DxfMText>().FirstOrDefault(t => !t.IsErased) is DxfMText words
                && Math.Abs(Math.Sin(words.Rotation)) <= Tolerance.Default.EqualVector
                && Math.Abs(words.Location.X - dimension.TextPosition.X) <= slack
            )
            {
                return center + outward * ((height - center.Y) / outward.Y);
            }

            return null;
        }

        private static List<DxfEntity> AngularPicture(
            DxfDimension dimension,
            DxfDimStyleTableRecord style,
            double textHeight,
            DxfLine first,
            DxfLine second,
            GeoPoint2 vertex,
            GeoPoint2[] points,
            GeoPoint2 location
        )
        {
            if (
                !IsFinitePoint(P3(vertex))
                || !IsFinitePoint(P3(location))
                || !IsFiniteSpan(vertex, location)
                || points.Any(p => !IsFinitePoint(P3(p)) || !IsFiniteSpan(vertex, p))
            )
            {
                return null;
            }
            var rays = new GeoVector2[2];
            var near = new double[2];
            var far = new double[2];
            double radius = (location - vertex).Length;
            AngularSector(first, second, vertex, points, location, rays, near, far, out double from, out double sweep);

            // Three points along one ray, the arc on it, measure nothing and are drawn so (AngularSector).
            if ((sweep <= 1E-12 && first != null) || radius <= 1E-12)
            {
                return null;
            }

            GeoPoint2? placed = dimension.UsingDefaultTextPosition ? (GeoPoint2?)null : P2(dimension.TextPosition);
            List<DxfEntity> picture = AngularLaidOut(
                style,
                style.Dimscale,
                textHeight,
                vertex,
                radius,
                from,
                sweep,
                near,
                far,
                Formatted(dimension, sweep, string.Empty),
                placed,
                0.0,
                ExplicitTextRotation(dimension),
                out bool outside,
                out _,
                twoLines: FirstLineWay(dimension, vertex)
            );

            // Kept for Redraw and annotative scale contexts, whose arc point depends on whether the words fit.
            DxfMText words = picture?.OfType<DxfMText>().FirstOrDefault();

            if (words != null && sweep > 1E-12)
            {
                double oneThirdAngle = from + sweep / 3.0;
                double twoThirdsAngle = from + sweep * 2.0 / 3.0;
                bool twoThirds = outside;

                // Words justified to an extension line (DIMJUST 1 to 4) take the arc point to the other side of the angle,
                // whether they fit or not, as AutoCAD 2021 writes it: two thirds round for words by the first ray.
                if (style.Dimjust != 0)
                {
                    double around = Math.Atan2(words.Location.Y - vertex.Y, words.Location.X - vertex.X);
                    twoThirds = ApartRoundTheCircle(around, from) < ApartRoundTheCircle(around, from + sweep);
                }

                // Words placed by hand take a grip's arc point to the side of the end they are nearer.
                bool? byWords = null;

                if (placed.HasValue)
                {
                    double around = Math.Atan2(placed.Value.Y - vertex.Y, placed.Value.X - vertex.X);
                    byWords = ApartRoundTheCircle(around, from) < ApartRoundTheCircle(around, from + sweep);
                }

                ArcFits.Remove(words);
                ArcFits.Add(
                    words,
                    new ArcFit(
                        new GeoPoint2(
                            vertex.X + Math.Cos(oneThirdAngle) * radius,
                            vertex.Y + Math.Sin(oneThirdAngle) * radius
                        ),
                        new GeoPoint2(
                            vertex.X + Math.Cos(twoThirdsAngle) * radius,
                            vertex.Y + Math.Sin(twoThirdsAngle) * radius
                        ),
                        twoThirds,
                        Math.Max(1E-6, radius * sweep * 1E-6),
                        byWords
                    )
                );
            }

            return picture;
        }

        /// <summary>
        /// How wide the words of a radius or a diameter of the drawing are for a measurement (the radius, or the diameter), as its
        /// picture measures them: "R13.5000" of arial.ttf 0.18 high 0.14 wider than "R9.0000".
        /// </summary>
        internal static double RoundWordsWidth(DxfDimension dimension, double measured)
        {
            DxfDimStyleTableRecord data = dimension.GetDimstyleData();
            double scale = PositiveScale(data.Dimscale);
            return WordsWidth(
                data,
                Formatted(dimension, measured, DimensionPrefix(dimension)),
                WordsHeight(data, data.Dimtxt, scale),
                out _
            );
        }

        /// <summary>The words of a dimension of a drawing: the measurement as it writes it, in place of the &lt;&gt; of its own text.</summary>
        private static string Formatted(DxfDimension dimension, double measured, string prefix) =>
            FormatDimensionWords(dimension, measured, dimension.DimensionText, prefix);

        /// <summary>
        /// Draws the sample dimensions of the Dimension Style Manager's preview into model space of a drawing of its own, in a
        /// style of that drawing: a linear one of 32 across a part's top, a radius of 12 and an angle of 60 degrees, each a
        /// dimension with its block made as the DIM commands make it. The sample is drawn as many times bigger as the style's
        /// overall scale (DIMSCALE) says, nought taken for 1, as AutoCAD's preview is, so that words and arrowheads, which
        /// the scale grows, keep their proportions to it: at DIMSCALE 25 the part is 800 by 500 and its words read "800".
        /// </summary>
        internal static void DrawSamples(DxfDatabase database, DxfDimStyleTableRecord style)
        {
            double k = PositiveScale(style.Dimscale);
            var part = new[]
            {
                new GeoPoint2(0, 0),
                new GeoPoint2(32 * k, 0),
                new GeoPoint2(32 * k, 20 * k),
                new GeoPoint2(0, 20 * k),
            };

            for (int i = 0; i < part.Length; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(P3(part[i]), P3(part[(i + 1) % part.Length])));
            }

            var hole = new GeoPoint2(56 * k, 10 * k);
            database.ModelSpace.AppendEntity(new DxfCircle(P3(hole), new GeoVector3(0, 0, 1), 12.0 * k));
            database.ModelSpace.AppendEntity(
                new DxfLine(P3(new GeoPoint2(0, -40 * k)), P3(new GeoPoint2(36 * k, -40 * k)))
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(P3(new GeoPoint2(0, -40 * k)), P3(new GeoPoint2(18 * k, (-40 + 31.176914536239792) * k)))
            );

            Sample(
                database,
                style,
                new DxfRotatedDimension(
                    0.0,
                    P3(part[3]),
                    P3(part[2]),
                    P3(new GeoPoint2(16 * k, 32 * k)),
                    string.Empty,
                    null
                )
            );
            GeoVector2 toward = new GeoVector2(1, 1) / Math.Sqrt(2.0);
            GeoPoint2 chord = hole + toward * (12.0 * k);
            Sample(database, style, new DxfRadialDimension(P3(hole), P3(chord), 8.0 * k, string.Empty, null));
            Sample(
                database,
                style,
                new DxfPoint3AngularDimension(
                    P3(new GeoPoint2(0, -40 * k)),
                    P3(new GeoPoint2(36 * k, -40 * k)),
                    P3(new GeoPoint2(18 * k, (-40 + 31.176914536239792) * k)),
                    P3(new GeoPoint2(24 * k, -26 * k)),
                    string.Empty,
                    null
                )
            );
        }

        /// <summary>Adds one sample dimension with an empty block of its own, then draws its picture into the block.</summary>
        private static void Sample(DxfDatabase database, DxfDimStyleTableRecord style, DxfDimension dimension)
        {
            var block = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(block);
            dimension.DimensionStyle = style;
            dimension.DimBlock = block;

            // The radius's words stand out past the rim by its leader, where the sample's MTEXT would have put them.
            if (dimension is DxfRadialDimension radial)
            {
                GeoPoint2 center = P2(radial.Center);
                GeoPoint2 rim = P2(radial.ChordPoint);
                GeoVector2 outward = (rim - center) / (rim - center).Length;
                block.AppendEntity(
                    new DxfMText
                    {
                        Location = P3(rim + outward * radial.LeaderLength),
                        TextHeight = 1.0,
                        Contents = string.Empty,
                    }
                );
            }

            database.ModelSpace.AppendEntity(dimension);
            Redraw(dimension);
        }

        private static GeoPoint2 P2(GeoPoint3 point) => new GeoPoint2(point.X, point.Y);
    }
}
