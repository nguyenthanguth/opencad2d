using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The rows of Properties on annotative objects of the scales 1:1 (the default) and 1:2, on multileaders, hatches, ellipses
    /// and closed polylines, as AutoCAD 2021 sets them (probed in its console, package an2).
    /// </summary>
    public class PropertiesAnnotativeKindsTests
    {
        private static CadDocument Scaled()
        {
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "S2", FileName = "romans.shx" });
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double d in new[] { 1.0, 2.0 })
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:" + d.ToString("0"),
                        PaperUnits = 1,
                        DrawingUnits = d,
                    }
                );
            }

            document.Database.Cannoscale = "1:1";
            return document;
        }

        /// <summary>The object made annotative at 1:1 and given 1:2, the current scale then the one asked.</summary>
        private static T Annotate<T>(CadDocument document, T entity, string current)
            where T : DxfEntity
        {
            var scale = (DxfAnnotationScale)
                document.Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES").GetContext("1:2");
            entity.Annotative = DxfAnnotativeStates.True;
            entity.AddContext(scale);
            document.Database.Cannoscale = current;
            return entity;
        }

        private static DxfDBText Text(CadDocument document, string current)
        {
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "ABC",
                Height = 2.5,
            };
            document.Database.ModelSpace.AppendEntity(text);
            return Annotate(document, text, current);
        }

        /// <summary>Gives a hatch the lines of ANSI31 at its own size, as HATCH does from the pattern file.</summary>
        private static void Ansi31(DxfHatch hatch)
        {
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            hatch.SetPatternDefinitions(CadPatternFile.FindBuiltIn("ANSI31").Place(0.0, 1.0, 0.0, 0.0));
        }

        private static DxfHatch Hatch(CadDocument document, string current)
        {
            var hatch = new DxfHatch();
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(40, 0), new GeoPoint2(40, 40), new GeoPoint2(0, 40) },
                null
            );
            document.Database.ModelSpace.AppendEntity(hatch);
            Ansi31(hatch);
            return Annotate(document, hatch, current);
        }

        private static DxfDimension Dimension(CadDocument document, string current)
        {
            Run(Session(document), "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Set(document, dimension, "Annotative", "Yes");
            Run(Session(document), "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:2", Enter);
            document.Database.Cannoscale = current;
            return Entity<DxfDimension>(document, dimension.Handle);
        }

        private static DxfMLeader MLeader(CadDocument document, string current, string words = "Note")
        {
            CadMLeaderStyleEditor.Find(document.Database, CadMLeaderStyleEditor.Current(document.Database)).Annotative =
                DxfAnnotativeStates.True;
            Run(Session(document), "MLEADER", P(0, 0), P(30, 20), words);
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Run(Session(document), "-OBJECTSCALE", new[] { mleader.Handle }, Enter, "A", "1:2", Enter);
            document.Database.Cannoscale = current;
            return mleader;
        }

        private static void Set(CadDocument document, DxfEntity entity, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { entity.Handle }, label, value);
            Assert.True(result.Succeeded, result.Message);
        }

        private static string Refused(CadDocument document, DxfEntity entity, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { entity.Handle }, label, value);
            Assert.False(result.Succeeded);
            return result.Message;
        }

        private static string Row(CadDocument document, DxfEntity entity, string label) =>
            CadProperties.RowValue(document, entity, label);

        private static double Number(string value) => double.Parse(value, CultureInfo.InvariantCulture);

        /// <summary>The groups of the context object of an entity's scale 1:n, or of its view context.</summary>
        private static List<KeyValuePair<int, string>> Context(
            CadDocument document,
            DxfEntity entity,
            int n,
            string collection = "ACDB_ANNOTATIONSCALES"
        )
        {
            var manager = (DxfDBDictionary)entity.ExtensionDictionary.GetAt("AcDbContextDataManager");
            var entries = (DxfDBDictionary)manager.GetAt(collection);
            string scale = ScaleHandle(document, n);
            string[] lines = document.Database.ToText().Replace("\r\n", "\n").Split('\n');

            foreach (DxfDBDictionaryEntry entry in entries)
            {
                List<KeyValuePair<int, string>> groups = Object(lines, entry.Value.Handle);

                if (groups.Any(g => g.Key == 340 && g.Value == scale))
                {
                    return groups;
                }
            }

            return null;
        }

        /// <summary>The handle of the SCALE of the drawing's list of that name.</summary>
        private static string ScaleHandle(CadDocument document, int n)
        {
            string name = "1:" + n.ToString(CultureInfo.InvariantCulture);
            string[] lines = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            string handle = null;
            string type = null;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string value = lines[i + 1].Trim();

                if (code == "0")
                {
                    type = value;
                }
                else if (code == "5")
                {
                    handle = value;
                }
                else if (code == "300" && type == "SCALE" && value == name)
                {
                    return handle;
                }
            }

            throw new InvalidOperationException("No scale " + name);
        }

        private static List<KeyValuePair<int, string>> Object(string[] lines, string handle)
        {
            var groups = new List<KeyValuePair<int, string>>();
            bool found = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                int code = int.Parse(lines[i].Trim(), CultureInfo.InvariantCulture);
                string value = lines[i + 1].Trim();

                if (code == 0)
                {
                    if (found)
                    {
                        break;
                    }

                    groups.Clear();
                }

                found |= code == 5 && value == handle;
                groups.Add(new KeyValuePair<int, string>(code, value));
            }

            return groups;
        }

        private static List<KeyValuePair<int, string>> Record(CadDocument document, DxfEntity entity) =>
            Object(document.Database.ToText().Replace("\r\n", "\n").Split('\n'), entity.Handle);

        private static double First(List<KeyValuePair<int, string>> groups, int code, int after = 0)
        {
            int from = after == 0 ? 0 : groups.FindIndex(g => g.Key == after);
            return Number(groups.Skip(from).First(g => g.Key == code).Value);
        }

        private static string All(List<KeyValuePair<int, string>> groups) =>
            string.Join("|", groups.Select(g => g.Key + "=" + g.Value));

        /// <summary>What the presenter draws of the model space at a scale.</summary>
        private static string Drawn(CadDocument document, string scale)
        {
            string current = document.Database.Cannoscale;
            document.Database.Cannoscale = scale;
            DisplayList2 list = new DisplayBuilder(document.Database).Build(document.Database.ModelSpace, true);
            document.Database.Cannoscale = current;
            return string.Join(
                "|",
                list.Items.Select(item =>
                {
                    IEnumerable<double> numbers =
                        item is DisplaySegments2 lines ? lines.Xy
                        : item is DisplayText2 text ? new[] { text.X, text.Y, text.Height }
                        : new[] { item.Bounds.MinX, item.Bounds.MinY, item.Bounds.MaxX, item.Bounds.MaxY };
                    return item.GetType().Name
                        + " "
                        + string.Join(
                            ",",
                            numbers.Select(v => Math.Round(v, 4).ToString(CultureInfo.InvariantCulture))
                        );
                })
            );
        }

        [Theory]
        [InlineData("1:1")]
        [InlineData("1:2")]
        public void MultileaderTextHeight_IsWrittenAtEveryScale_InOneUndoStep(string current)
        {
            CadDocument document = Scaled();
            DxfMLeader mleader = MLeader(document, current);
            string two = All(Context(document, mleader, 2));
            string drawnOne = Drawn(document, "1:1");
            string drawnTwo = Drawn(document, "1:2");

            Set(document, mleader, "Text height", "5");

            Assert.Equal(5.0, First(Context(document, mleader, 1), 41), 9);
            Assert.Equal(10.0, First(Context(document, mleader, 2), 41), 9);
            Assert.Equal(5.0, Number(Row(document, mleader, "Text height")));
            Assert.NotEqual(drawnOne, Drawn(document, "1:1"));
            Assert.NotEqual(drawnTwo, Drawn(document, "1:2"));
            Assert.True(document.Undo());
            Assert.Equal(two, All(Context(document, Entity<DxfMLeader>(document, mleader.Handle), 2)));
        }

        [Theory]
        [InlineData("1:1", 1, 2)]
        [InlineData("1:2", 2, 1)]
        public void MultileaderJustifyAndAttachments_AreThoseOfTheScaleShownAlone(string current, int shown, int other)
        {
            CadDocument document = Scaled();
            DxfMLeader mleader = MLeader(document, current);
            string kept = All(Context(document, mleader, other));

            Set(document, mleader, "Justify", "Center");
            Set(document, mleader, "Left Attachment", "Top of top line");
            Set(document, mleader, "Right Attachment", "Bottom of bottom line");

            List<KeyValuePair<int, string>> context = Context(document, mleader, shown);
            Assert.Equal(1.0, First(context, 176));
            Assert.Equal((double)(int)DxfTextAttachmentType.AttachmentTopOfTop, First(context, 174));
            Assert.Equal((double)(int)DxfTextAttachmentType.AttachmentBottomOfBottom, First(context, 175));
            Assert.Equal(kept, All(Context(document, mleader, other)));
            Assert.Equal("Center", Row(document, mleader, "Justify"));
            Assert.Equal("Top of top line", Row(document, mleader, "Left Attachment"));
        }

        [Fact]
        public void AnAttachmentAlreadySetAtOneScale_IsStillSetAtTheOther()
        {
            CadDocument document = Scaled();
            DxfMLeader mleader = MLeader(document, "1:2");
            Set(document, mleader, "Left Attachment", "Top of top line");
            double was = First(Context(document, mleader, 1), 174);
            document.Database.Cannoscale = "1:1";
            Assert.NotEqual("Top of top line", Row(document, mleader, "Left Attachment"));

            Set(document, mleader, "Left Attachment", "Top of top line");

            Assert.NotEqual(was, First(Context(document, mleader, 1), 174));
            Assert.Equal(
                (double)(int)DxfTextAttachmentType.AttachmentTopOfTop,
                First(Context(document, mleader, 1), 174)
            );
        }

        [Theory]
        [InlineData("1:1")]
        [InlineData("1:2")]
        public void MultileaderSizes_ReachBothScales_EachAtItsOwnSize(string current)
        {
            CadDocument document = Scaled();
            DxfMLeader mleader = MLeader(document, current);

            Set(document, mleader, "Arrowhead Size", "3");
            Set(document, mleader, "Landing distance", "5");
            Set(document, mleader, "Landing gap", "1.5");

            foreach (int n in new[] { 1, 2 })
            {
                List<KeyValuePair<int, string>> context = Context(document, mleader, n);
                Assert.Equal(3.0 * n, First(context, 140), 9);
                Assert.Equal(1.5 * n, First(context, 145), 9);
                Assert.Equal(5.0 * n, First(context, 40, 302), 9);
            }
        }

        [Fact]
        public void HorizontalLandingNo_TakesTheDoglegOffAndKeepsTheLanding()
        {
            CadDocument document = Scaled();
            DxfMLeader mleader = MLeader(document, "1:1");

            Set(document, mleader, "Horizontal landing", "No");

            Assert.False(mleader.EnableDogleg);
            Assert.True(mleader.EnableLanding);
            Assert.Equal("No", Row(document, mleader, "Horizontal landing"));
        }

        [Fact]
        public void VerticalAttachment_PutsTheLandingUnderTheMiddleOfTheWords_AndHorizontalPutsItBack()
        {
            CadDocument document = Scaled();
            DxfMLeader mleader = MLeader(document, "1:2");
            string one = All(Context(document, mleader, 1));
            List<KeyValuePair<int, string>> before = Context(document, mleader, 2);
            double[] based = { First(before, 10), First(before, 20) };
            double[] leader = { First(before, 10, 302), First(before, 20, 302) };
            double left = First(before, 12);
            double top = First(before, 22);
            double gap = First(before, 145);

            Set(document, mleader, "Attachment type", "Vertical");

            List<KeyValuePair<int, string>> after = Context(document, mleader, 2);
            Assert.True(
                First(after, 10) > left + gap,
                "base " + First(after, 10) + " left " + left + " gap " + gap + " " + All(after)
            );
            Assert.True(First(after, 20) < top - gap, "The content base stands below the words.");
            Assert.Equal(First(after, 10), First(after, 10, 302), 9);
            Assert.Equal(First(after, 20), First(after, 20, 302), 9);
            Assert.Equal(1.0, First(after, 271, 302));
            Assert.Equal(left, First(after, 12), 9);
            Assert.Equal(top, First(after, 22), 9);
            Assert.Equal(one, All(Context(document, mleader, 1)));
            Assert.Equal("Vertical", Row(document, mleader, "Attachment type"));

            Set(document, mleader, "Attachment type", "Horizontal");

            List<KeyValuePair<int, string>> back = Context(document, mleader, 2);
            Assert.Equal(based[0], First(back, 10), 6);
            Assert.Equal(based[1], First(back, 20), 6);
            Assert.Equal(leader[0], First(back, 10, 302), 6);
            Assert.Equal(leader[1], First(back, 20, 302), 6);
            Assert.Equal(0.0, First(back, 271, 302));
        }

        [Fact]
        public void VerticalAttachmentOfAPlainMultileader_MovesTheLandingUnderItsWords_AndTheSameAgainMovesNothing()
        {
            CadDocument document = Scaled();
            Run(Session(document), "MLEADER", P(0, 0), P(30, 20), "Note");
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            string start = All(Record(document, mleader));
            Set(document, mleader, "Attachment type", "Horizontal");
            Assert.Equal(30.0, First(Record(document, mleader), 10, 302), 9);
            List<KeyValuePair<int, string>> before = Record(document, mleader);

            Set(document, mleader, "Attachment type", "Vertical");

            List<KeyValuePair<int, string>> after = Record(document, mleader);
            double gap = First(before, 145);
            double top = First(before, 22);
            Assert.True(First(after, 20, 300) < top - gap);
            Assert.Equal(First(before, 12), First(after, 12), 9);
            Assert.Equal(top, First(after, 22), 9);
            Assert.NotEqual(start, All(after));
        }

        [Fact]
        public void TheOverallScaleOfAnAnnotativeMultileaderOrDimension_IsRefused_AndOnlyRead()
        {
            CadDocument document = Scaled();
            DxfDimension dimension = Dimension(document, "1:1");
            DxfMLeader mleader = MLeader(document, "1:1");

            Refused(document, mleader, "Overall scale", "3");
            Refused(document, dimension, "Dim scale overall", "3");

            foreach (
                (DxfEntity entity, string label) in new (DxfEntity, string)[]
                {
                    (mleader, "Overall scale"),
                    (dimension, "Dim scale overall"),
                }
            )
            {
                Assert.True(
                    CadProperties
                        .Describe(document, null, new[] { entity.Handle })
                        .Groups.SelectMany(g => g.Rows)
                        .Single(r => r.Label == label)
                        .IsReadOnly
                );
            }
        }

        [Theory]
        [InlineData("1:1", 1)]
        [InlineData("1:2", 2)]
        public void HatchAngle_IsTurnedAtBothScales_EachAtItsOwnSpacing(string current, int shown)
        {
            CadDocument document = Scaled();
            DxfHatch hatch = Hatch(document, current);
            string drawnOne = Drawn(document, "1:1");
            string drawnTwo = Drawn(document, "1:2");

            Set(document, hatch, "Angle", "30");

            foreach (int n in new[] { 1, 2 })
            {
                List<KeyValuePair<int, string>> context = Context(document, hatch, n);
                Assert.Equal(75.0, First(context, 53), 9);
                double spacing = Math.Sqrt(Math.Pow(First(context, 45), 2) + Math.Pow(First(context, 46), 2));
                Assert.Equal(3.175 * n, spacing, 6);
                Assert.Equal(Math.Cos(Math.PI / 6.0), First(context, 10, 40), 9);
                Assert.Equal(0.5, First(context, 20, 40), 9);
            }

            Assert.Equal(First(Context(document, hatch, shown), 45), First(Record(document, hatch), 45), 9);
            Assert.NotEqual(drawnOne, Drawn(document, "1:1"));
            Assert.NotEqual(drawnTwo, Drawn(document, "1:2"));
            Assert.True(document.Undo());
            hatch = Entity<DxfHatch>(document, hatch.Handle);
            Assert.Equal(45.0, First(Context(document, hatch, 2), 53), 9);
            Assert.Equal(drawnTwo, Drawn(document, "1:2"));
        }

        [Fact]
        public void HatchScaleOriginAndPatternName_AreWrittenAtBothScales()
        {
            CadDocument document = Scaled();
            DxfHatch hatch = Hatch(document, "1:2");

            double Spacing(int n)
            {
                List<KeyValuePair<int, string>> context = Context(document, hatch, n);
                return Math.Sqrt(Math.Pow(First(context, 45), 2) + Math.Pow(First(context, 46), 2));
            }

            Set(document, hatch, "Scale", "2");
            Assert.Equal(6.35, Spacing(1), 6);
            Assert.Equal(12.7, Spacing(2), 6);

            Set(document, hatch, "Origin X", "203");
            Assert.Equal(203.0, First(Context(document, hatch, 1), 43), 9);
            Assert.Equal(203.0, First(Context(document, hatch, 2), 43), 9);
            Assert.Equal(12.7, Spacing(2), 6);

            Set(document, hatch, "Pattern name", "ANSI32");
            Assert.Equal(2.0, First(Context(document, hatch, 1), 78));
            Assert.Equal(2.0, First(Context(document, hatch, 2), 78));
            Assert.Equal(2.0 * Spacing(1), Spacing(2), 6);
            Assert.Equal(203.0, First(Context(document, hatch, 1), 43), 9);
            Assert.Equal(First(Context(document, hatch, 2), 45), First(Record(document, hatch), 45), 9);
        }

        [Fact]
        public void AHatchPatternNoFileHolds_IsRefused()
        {
            CadDocument document = Scaled();
            DxfHatch hatch = Hatch(document, "1:1");

            Assert.Contains("Unknown pattern name.", Refused(document, hatch, "Pattern name", "NOSUCH"));
            Assert.Equal("ANSI31", hatch.PatternName);
        }

        [Fact]
        public void TextPosition_IsMovedAtTheScaleShownAlone()
        {
            CadDocument document = Scaled();
            DxfDBText text = Text(document, "1:2");
            string one = All(Context(document, text, 1));
            string record = All(Record(document, text));
            string drawnOne = Drawn(document, "1:1");

            Set(document, text, "Position X", "30");

            Assert.Equal(30.0, First(Context(document, text, 2), 10), 9);
            Assert.Equal(one, All(Context(document, text, 1)));
            Assert.Equal(record, All(Record(document, text)));
            Assert.Equal(drawnOne, Drawn(document, "1:1"));
            Assert.Equal(30.0, Number(Row(document, text, "Position X")));
            document.Database.Cannoscale = "1:1";
            Assert.Equal(0.0, Number(Row(document, text, "Position X")));

            Set(document, text, "Position Y", "8");

            Assert.Equal(8.0, First(Context(document, text, 1), 20), 9);
            Assert.Equal(8.0, text.Position.Y, 9);
            Assert.Equal(0.0, First(Context(document, text, 2), 20), 9);
        }

        [Theory]
        [InlineData("Text position X", "70")]
        [InlineData("Text rotation", "30")]
        public void DimensionWords_AreChangedAtTheScaleShownAlone(string label, string value)
        {
            CadDocument document = Scaled();
            DxfDimension dimension = Dimension(document, "1:2");
            string one = All(Context(document, dimension, 1));
            double at = dimension.TextPosition.X;
            double line = First(Record(document, dimension), 20);
            string drawnOne = Drawn(document, "1:1");
            string drawnTwo = Drawn(document, "1:2");

            Set(document, dimension, label, value);

            Assert.Equal(one, All(Context(document, dimension, 1)));
            Assert.Equal(drawnOne, Drawn(document, "1:1"));
            Assert.NotEqual(drawnTwo, Drawn(document, "1:2"));
            Assert.Equal(Number(value), Number(Row(document, dimension, label)), 9);
            Assert.Equal(at, dimension.TextPosition.X, 9);
            Assert.Equal(line, First(Record(document, dimension), 20), 9);
            Assert.True(document.Undo());
            Assert.Equal(drawnTwo, Drawn(document, "1:2"));
        }

        [Fact]
        public void AStyleThatIsNotAnnotative_LeavesATextAsTheCurrentScaleShowsIt()
        {
            CadDocument document = Scaled();
            DxfDBText text = Text(document, "1:2");
            Set(document, text, "Position X", "30");

            Set(document, text, "Style", "S2");

            Assert.NotEqual(DxfAnnotativeStates.True, text.Annotative);
            Assert.Equal(30.0, text.Position.X, 9);
            Assert.Equal(5.0, text.Height, 9);
            Assert.True(document.Undo());
            text = Entity<DxfDBText>(document, text.Handle);
            Assert.Equal(DxfAnnotativeStates.True, text.Annotative);
            Assert.Equal(2.5, text.Height, 9);
        }

        [Fact]
        public void AStyleThatIsNotAnnotative_LeavesADimensionWithTheStylesOverallScale()
        {
            CadDocument document = Scaled();
            document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "D2" });
            DxfDimension dimension = Dimension(document, "1:2");

            Set(document, dimension, "Dim style", "D2");

            Assert.NotEqual(DxfAnnotativeStates.True, dimension.Annotative);
            Assert.Equal("D2", dimension.DimensionStyleName);
            Assert.Equal(1.0, dimension.Dimscale, 9);
        }

        [Fact]
        public void MajorRadius_KeepsTheMinorRadius_AndIsNotLessThanIt()
        {
            CadDocument document = Blank();
            var ellipse = new DxfEllipse();
            ellipse.Set(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), new GeoVector3(20, 0, 0), 0.5, 0.5, 3.0);
            document.Database.ModelSpace.AppendEntity(ellipse);

            Refused(document, ellipse, "Major radius", "5");
            Set(document, ellipse, "Major radius", "30");

            Assert.Equal(30.0, ellipse.MajorRadius, 9);
            Assert.Equal(10.0, ellipse.MinorRadius, 9);
            Assert.Equal(0.5, ellipse.StartAngle, 9);
            Assert.Equal(3.0, ellipse.EndAngle, 9);

            Set(document, ellipse, "Major radius", "10");
            Assert.Equal(1.0, ellipse.RadiusRatio, 9);
        }

        [Fact]
        public void OpeningTheBoundaryOfAHatchMadeFromObjects_KeepsItAssociative()
        {
            CadDocument document = Blank();
            Run(Session(document), "RECTANG", P(0, 0), P(100, 60));
            DxfPolyline rectangle = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            // A pattern: AutoCAD 2021 takes the association of a SOLID fill that nothing closes away.
            Run(Session(document), "-HATCH", "P", "ANSI31", "1", "0", "S", new[] { rectangle.Handle }, Enter, Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.True(hatch.Associative);

            Set(document, rectangle, "Closed", "No");

            hatch = Entity<DxfHatch>(document, hatch.Handle);
            Assert.True(hatch.Associative);
            Assert.True(hatch.GetLoopAt(0).LoopType.HasFlag(DxfHatchLoopTypes.NotClosed));
            Assert.Equal(rectangle.Handle, Assert.Single(hatch.GetAssociatedObjectsAt(0)).Handle);
        }

        [Fact]
        public void OpeningTheBoundaryOfAHatchPickedInside_DisassociatesIt()
        {
            CadDocument document = Blank();
            Run(Session(document), "RECTANG", P(0, 0), P(100, 60));
            DxfPolyline rectangle = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Run(Session(document), "-HATCH", P(50, 30), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.True(hatch.Associative);

            Set(document, rectangle, "Closed", "No");

            Assert.False(Entity<DxfHatch>(document, hatch.Handle).Associative);
        }

        /// <summary>Words above the dimension line, as the drawings AutoCAD was probed with have them (DIMTAD 1).</summary>
        private static DxfDimension Above(CadDocument document, string current)
        {
            document.Database.DimStyleTable["Standard"].Dimtad = 1;
            StandardCurrent(document.Database);
            return Dimension(document, current);
        }

        [Fact]
        public void TextPositionOfADimension_MovedAgain_KeepsTheLineWhereTheFirstMovePutIt()
        {
            CadDocument document = Scaled();
            DxfDimension dimension = Above(document, "1:2");
            double words = First(Context(document, dimension, 2), 20, 100);
            double y = Number(Row(document, dimension, "Text position Y"));
            string record = All(Record(document, dimension));

            foreach (string x in new[] { "70", "65", "60" })
            {
                Set(document, dimension, "Text position X", x);

                List<KeyValuePair<int, string>> context = Context(document, dimension, 2);
                Assert.Equal(words, First(context, 21), 9);
                Assert.Equal(words, DimensionWordsY(context), 9);
                Assert.Equal(y, Number(Row(document, dimension, "Text position Y")), 4);
                Assert.Equal(record, All(Record(document, dimension)));
            }
        }

        private static double DimensionWordsY(List<KeyValuePair<int, string>> context) =>
            Number(context.SkipWhile(g => g.Value != "AcDbDimensionObjectContextData").First(g => g.Key == 20).Value);

        [Fact]
        public void TextPositionThenRotationOrStyle_KeepTheLineOfTheScaleShown()
        {
            CadDocument document = Scaled();
            document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "D2" });
            DxfDimension dimension = Above(document, "1:2");
            double words = DimensionWordsY(Context(document, dimension, 2));
            Set(document, dimension, "Text position X", "70");

            Set(document, dimension, "Text rotation", "30");

            Assert.Equal(words, First(Context(document, dimension, 2), 21), 9);
            Assert.Equal(words, DimensionWordsY(Context(document, dimension, 2)), 9);

            Set(document, dimension, "Dim style", "D2");

            Assert.Equal(words, First(Record(document, dimension), 20), 9);
            Assert.Equal(words, First(Record(document, dimension), 21), 9);

            // The overall scale of the scale left is no override of the dimension's own.
            Assert.DoesNotContain("DSTYLE", All(Record(document, dimension)));
        }

        [Fact]
        public void TextPositionYAtTheDefaultScale_ReadsThePlaceGiven_AfterAMoveAlongX()
        {
            CadDocument document = Scaled();
            DxfDimension dimension = Above(document, "1:1");
            string y = Row(document, dimension, "Text position Y");
            double words = DimensionWordsY(Context(document, dimension, 1));

            Set(document, dimension, "Text position X", "70");

            Assert.Equal(y, Row(document, dimension, "Text position Y"));
            Assert.Equal(words, First(Context(document, dimension, 1), 21), 9);
            Assert.Equal(words, First(Record(document, dimension), 20), 9);
        }

        [Theory]
        [InlineData("DIMRADIUS")]
        [InlineData("DIMDIAMETER")]
        public void TextPositionOfARadiusOrDiameter_IsMovedAtTheScaleShownAlone(string command)
        {
            CadDocument document = Scaled();
            Run(Session(document), "CIRCLE", P(0, 0), "20");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Run(Session(document), command, new[] { circle.Handle }, P(40, 10));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Set(document, dimension, "Annotative", "Yes");
            Run(Session(document), "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:2", Enter);
            document.Database.Cannoscale = "1:2";
            dimension = Entity<DxfDimension>(document, dimension.Handle);
            string one = All(Context(document, dimension, 1));
            string record = All(Record(document, dimension));
            string y = Row(document, dimension, "Text position Y");

            Set(document, dimension, "Text position X", "50");
            Set(document, dimension, "Text position X", "55");

            Assert.Equal(55.0, Number(Row(document, dimension, "Text position X")), 4);
            Assert.Equal(y, Row(document, dimension, "Text position Y"));
            Assert.Equal(one, All(Context(document, dimension, 1)));
            Assert.Equal(record, All(Record(document, dimension)));
        }

        [Theory]
        [InlineData("Spacing", "1.5")]
        [InlineData("Double", "Yes")]
        [InlineData("Angle", "30")]
        public void UserDefinedHatch_IsWrittenAtEachScalesSize(string label, string value)
        {
            CadDocument document = Scaled();
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            hatch.PatternSpace = 1.0;
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(40, 0), new GeoPoint2(40, 40), new GeoPoint2(0, 40) },
                null
            );
            document.Database.ModelSpace.AppendEntity(hatch);
            hatch = Annotate(document, hatch, "1:2");

            Set(document, hatch, label, value);

            double Spacing(int n) =>
                Math.Sqrt(
                    Math.Pow(First(Context(document, hatch, n), 45), 2)
                        + Math.Pow(First(Context(document, hatch, n), 46), 2)
                );

            Assert.Equal(2.0 * Spacing(1), Spacing(2), 9);
            Assert.Equal(label == "Spacing" ? 1.5 : Spacing(1), Spacing(1), 9);
            Assert.Equal(label == "Double" ? 2.0 : 1.0, First(Context(document, hatch, 1), 78));
        }

        private static DxfHatch PlainHatch(CadDocument document, string pattern, double x = 0.0)
        {
            Run(Session(document), "RECTANG", P(x, 0), P(x + 40, 40));
            DxfPolyline rectangle = All<DxfPolyline>(document.ModelSpace).Last();
            document.HatchSettings.PatternName = pattern;
            Run(Session(document), "-HATCH", "S", new[] { rectangle.Handle }, Enter, Enter);
            return All<DxfHatch>(document.ModelSpace).Last();
        }

        [Theory]
        [InlineData("ANSI32", 2)]
        [InlineData("ANSI37", 2)]
        [InlineData("BRICK", 3)]
        public void PatternNameOfAPlainHatch_LaysThePatternsLines(string name, int least)
        {
            CadDocument document = Blank();
            DxfHatch hatch = PlainHatch(document, "ANSI31");

            Set(document, hatch, "Pattern name", name);

            Assert.True(hatch.NumberOfPatternDefinitions >= least - 1, "lines " + hatch.NumberOfPatternDefinitions);
            Assert.NotEqual(0, hatch.NumberOfPatternDefinitions);
        }

        [Fact]
        public void TypePredefinedAfterUserDefined_AndMatchProperties_LayThePatternsLines()
        {
            CadDocument document = Blank();
            DxfHatch hatch = PlainHatch(document, "ANSI31");
            Set(document, hatch, "Type", "User defined");

            Set(document, hatch, "Type", "Predefined");

            Assert.Equal(1, hatch.NumberOfPatternDefinitions);
            DxfHatch source = PlainHatch(document, "ANSI32", 100.0);
            Run(Session(document), "MATCHPROP", new[] { source.Handle }, new[] { hatch.Handle }, Enter);
            hatch = Entity<DxfHatch>(document, hatch.Handle);
            Assert.Equal("ANSI32", hatch.PatternName);
            Assert.Equal(2, hatch.NumberOfPatternDefinitions);
        }

        [Fact]
        public void MatchPropertiesOfACustomPattern_CopiesItsLines()
        {
            CadDocument document = Blank();
            DxfHatch source = PlainHatch(document, "ANSI31");
            DxfHatch target = PlainHatch(document, "ANSI31", 100.0);
            source.SetHatchPattern(DxfHatchPatternType.CustomDefined, "NOWHERE");
            source.SetPatternDefinitions(CadPatternFile.FindBuiltIn("ANSI37").Place(10.0, 1.0, 0.0, 0.0));

            Run(Session(document), "MATCHPROP", new[] { source.Handle }, new[] { target.Handle }, Enter);

            target = Entity<DxfHatch>(document, target.Handle);
            Assert.Equal("NOWHERE", target.PatternName);
            Assert.Equal(2, target.NumberOfPatternDefinitions);
            Assert.Equal(source.GetPatternDefinitionAt(0).Angle, target.GetPatternDefinitionAt(0).Angle, 9);
        }

        private static double Apart(DxfHatch hatch)
        {
            var line = hatch.GetPatternDefinitionAt(0);
            return Math.Sqrt((line.OffsetX * line.OffsetX) + (line.OffsetY * line.OffsetY));
        }

        // The pattern is copied at its own size, not at that of the scale the source is shown at.
        [Theory]
        [InlineData("NOWHERE", "1:1")]
        [InlineData("NOWHERE", "1:2")]
        public void MatchPropertiesFromAnAnnotativeHatch_CopiesItsLinesAtTheirOwnSize(string name, string current)
        {
            CadDocument document = Scaled();

            // The annotative hatches first: an entity appended by hand is not found after a command has run.
            DxfHatch source = Hatch(document, "1:1");
            DxfHatch annotative = Hatch(document, "1:1");
            document.Database.Cannoscale = current;
            DxfHatch plain = PlainHatch(document, "ANSI31", 100.0);
            plain.SetHatchPattern(DxfHatchPatternType.CustomDefined, name);
            plain.SetPatternDefinitions(CadPatternFile.FindBuiltIn("ANSI31").Place(0.0, 2.0, 0.0, 0.0));
            double own = Apart(plain);
            Run(Session(document), "MATCHPROP", new[] { plain.Handle }, new[] { source.Handle }, Enter);
            DxfHatch other = PlainHatch(document, "ANSI31", 200.0);

            Run(
                Session(document),
                "MATCHPROP",
                new[] { source.Handle },
                new[] { annotative.Handle, other.Handle },
                Enter
            );

            double Spacing(int n) =>
                Math.Sqrt(
                    Math.Pow(First(Context(document, annotative, n), 45), 2)
                        + Math.Pow(First(Context(document, annotative, n), 46), 2)
                );
            Assert.Equal(name, Entity<DxfHatch>(document, other.Handle).PatternName);
            Assert.Equal(own, Spacing(1), 9);
            Assert.Equal(2.0 * own, Spacing(2), 9);
            Assert.Equal(own, Apart(Entity<DxfHatch>(document, other.Handle)), 9);
        }

        [Theory]
        [InlineData("SINGLE", 1)]
        [InlineData("MYTWO", 2)]
        public void PatternsOfTheSupportFolders_AreTaken_AndTheirLinesLaid(string name, int lines)
        {
            string folder = Path.Combine(Path.GetTempPath(), "an2-pat-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                File.WriteAllText(Path.Combine(folder, "acadiso.pat"), "*MYTWO,mine\n0, 0,0, 0,5\n90, 0,0, 0,5\n");
                File.WriteAllText(Path.Combine(folder, "SINGLE.pat"), "*SINGLE,alone\n60, 0,0, 0,4\n");
                CadDocument document = Blank();
                document.SupportFolders = new[] { folder };
                DxfHatch hatch = PlainHatch(document, "ANSI31");

                Set(document, hatch, "Pattern name", name);

                Assert.Equal(lines, hatch.NumberOfPatternDefinitions);
                Assert.Equal(name, PlainHatch(document, name, 100.0).PatternName);
                Run(Session(document), "HPNAME", "ANSI31");
                Run(Session(document), "HPNAME", name);
                Assert.Equal(name, document.HatchSettings.PatternName);

                DxfHatch target = PlainHatch(document, "ANSI31", 200.0);
                Run(Session(document), "MATCHPROP", new[] { hatch.Handle }, new[] { target.Handle }, Enter);
                Assert.Equal(lines, Entity<DxfHatch>(document, target.Handle).NumberOfPatternDefinitions);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void Justify_MovesTheWordsPointByHalfTheWidth_TheWordsStayingWhereTheyAre(bool annotative, bool wide)
        {
            CadDocument document = Scaled();
            DxfMLeader mleader;

            if (annotative)
            {
                mleader = MLeader(document, "1:2");
            }
            else
            {
                Run(Session(document), "MLEADER", P(0, 0), P(30, 20), "Note");
                mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            }

            if (wide)
            {
                Set(document, mleader, "Defined width", "20");
            }

            List<KeyValuePair<int, string>> Words() =>
                annotative ? Context(document, mleader, 2) : Record(document, mleader);

            double[] Ink()
            {
                DisplayList2 list = new DisplayBuilder(document.Database).Build(document.Database.ModelSpace, true);
                DisplayText2 text = list.Items.OfType<DisplayText2>().Single();
                return new[] { text.Bounds.MinX, text.Bounds.MaxX };
            }

            double at = First(Words(), 12);
            double[] ink = Ink();

            Set(document, mleader, "Justify", "Center");

            double middle = First(Words(), 12);
            Assert.True(middle > at);
            Assert.Equal(ink[0], Ink()[0], 2);
            Assert.Equal(ink[1], Ink()[1], 2);

            Set(document, mleader, "Justify", "Right");
            Assert.Equal(at + 2.0 * (middle - at), First(Words(), 12), 9);

            Set(document, mleader, "Justify", "Left");
            Assert.Equal(at, First(Words(), 12), 9);
        }

        [Fact]
        public void HorizontalAttachment_TakesTheSideTheArrowIsOn()
        {
            CadDocument document = Scaled();
            DxfMLeader mleader = MLeader(document, "1:2");
            List<KeyValuePair<int, string>> before = Context(document, mleader, 2);
            double leader = First(before, 10, 302);
            Set(document, mleader, "Attachment type", "Vertical");

            // AutoCAD turns the dogleg's direction (11) over in the vertical state.
            document = Turned(document, mleader, 2);
            document.Database.Cannoscale = "1:2";
            mleader = Entity<DxfMLeader>(document, mleader.Handle);
            Set(document, mleader, "Attachment type", "Horizontal");

            Assert.Equal(leader, First(Context(document, mleader, 2), 10, 302), 6);
            Assert.Equal(1.0, First(Context(document, mleader, 2), 11, 302), 9);
            Assert.DoesNotContain(Context(document, mleader, 2), g =>
                g.Value.StartsWith("-0", StringComparison.Ordinal) && Number(g.Value) == 0.0
            );
        }

        /// <summary>The drawing read again with the dogleg direction (11) of the leader of a scale's context turned to (-1, 0).</summary>
        private static CadDocument Turned(CadDocument document, DxfMLeader mleader, int n)
        {
            string context = Context(document, mleader, n).First(g => g.Key == 5).Value;
            string[] lines = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            bool found = false;
            bool leader = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                found = code == "0" ? false : found || code == "5" && lines[i + 1].Trim() == context;
                leader = found && (leader || code == "302");

                if (leader && code == "11")
                {
                    lines[i + 1] = "-1.0";
                    break;
                }
            }

            return CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)), "turned.dxf");
        }

        [Fact]
        public void AMultileaderStyleThatIsNotAnnotative_TakesTheScalesOff()
        {
            CadDocument document = Scaled();
            DxfMLeader mleader = MLeader(document, "1:2");
            Assert.True(CadMLeaderStyleEditor.Add(document, "Plain", "Standard").Succeeded);
            DxfMLeaderStyle plain = CadMLeaderStyleEditor.Find(document.Database, "Plain");
            plain.Annotative = DxfAnnotativeStates.False;
            double height = First(Context(document, mleader, 1), 41);

            Set(document, mleader, "Multileader style", "Plain");

            Assert.NotEqual(DxfAnnotativeStates.True, mleader.Annotative);
            Assert.Equal(height, First(Record(document, mleader), 41), 9);
        }

        [Fact]
        public void AnnotativeNo_LeavesATextAsTheCurrentScaleShowsIt()
        {
            CadDocument document = Scaled();
            DxfDBText text = Text(document, "1:2");

            Set(document, text, "Annotative", "No");

            Assert.Equal(5.0, text.Height, 9);
            Assert.True(document.Undo());
            Assert.Equal(2.5, Entity<DxfDBText>(document, text.Handle).Height, 9);
        }

        [Fact]
        public void AMultileaderMadeNotAnnotative_IsLeftAsTheCurrentScaleShowsIt()
        {
            CadDocument document = Scaled();
            DxfMLeader mleader = MLeader(document, "1:2");
            double height = First(Context(document, mleader, 2), 41);

            Set(document, mleader, "Annotative", "No");

            Assert.NotEqual(DxfAnnotativeStates.True, mleader.Annotative);
            Assert.Equal(height, First(Record(document, mleader), 41), 9);
        }

        [Fact]
        public void WordsPlacedAtAScale_StayWhereTheyAre_WhenTheDimensionIsMadeNotAnnotative()
        {
            CadDocument document = Scaled();
            DxfDimension dimension = Above(document, "1:2");
            double words = DimensionWordsY(Context(document, dimension, 2));
            Set(document, dimension, "Text position X", "70");

            Set(document, dimension, "Annotative", "No");

            Assert.Equal(160.0, First(Record(document, dimension), 70));
            Assert.Equal(words, First(Record(document, dimension), 20), 9);
            Assert.Equal(70.0, First(Record(document, dimension), 11), 9);
            Assert.Equal(words, First(Record(document, dimension), 21), 9);

            Set(document, dimension, "Arrow size", "3");

            Assert.Equal(70.0, First(Record(document, dimension), 11), 9);
            Assert.Equal(words, First(Record(document, dimension), 21), 9);
        }

        [Theory]
        [InlineData("Dim style", "D2")]
        [InlineData("Annotative", "No")]
        public void AnAlignedDimensionsPlacedWords_SurviveItsLeavingTheScales(string label, string value)
        {
            CadDocument document = Scaled();
            document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "D2" });
            Run(Session(document), "DIMALIGNED", P(0, 0), P(100, 40), P(30, 60));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Set(document, dimension, "Annotative", "Yes");
            Run(Session(document), "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:2", Enter);
            document.Database.Cannoscale = "1:2";
            dimension = Entity<DxfDimension>(document, dimension.Handle);
            Set(document, dimension, "Text position X", "20");
            Set(document, dimension, "Text position X", "25");
            double y = Number(Row(document, dimension, "Text position Y"));
            string before = All(Record(document, dimension));

            Set(document, dimension, label, value);

            Assert.Equal(161.0, First(Record(document, dimension), 70));
            Assert.Equal(25.0, First(Record(document, dimension), 11), 9);
            Assert.Equal(y, First(Record(document, dimension), 21), 3);
            string after = All(Record(document, dimension));
            Assert.True(document.Undo());
            Assert.Equal(before, All(Record(document, Entity<DxfDimension>(document, dimension.Handle))));
            Assert.True(document.Redo());
            Assert.Equal(after, All(Record(document, Entity<DxfDimension>(document, dimension.Handle))));
        }

        [Fact]
        public void TextPositionOfAnOrdinate_MovesTheLeaderEndWithTheWords()
        {
            CadDocument document = Scaled();
            Run(Session(document), "DIMORDINATE", P(10, 0), "X", P(30, 40));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Set(document, dimension, "Annotative", "Yes");
            Run(Session(document), "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:2", Enter);
            document.Database.Cannoscale = "1:2";
            dimension = Entity<DxfDimension>(document, dimension.Handle);
            List<KeyValuePair<int, string>> was = Context(document, dimension, 2);
            string one = All(Context(document, dimension, 1));
            string record = All(Record(document, dimension));

            Set(document, dimension, "Text position X", "45");
            Set(document, dimension, "Text position X", "50");

            List<KeyValuePair<int, string>> now = Context(document, dimension, 2);
            double moved = 50.0 - First(was, 10, 100);
            Assert.Equal(First(was, 12) + moved, First(now, 12), 9);
            Assert.Equal(First(was, 22), First(now, 22), 9);
            Assert.Equal(one, All(Context(document, dimension, 1)));
            Assert.Equal(record, All(Record(document, dimension)));
        }

        [Theory]
        [InlineData("ANSI32", 1.0, 2)]
        [InlineData("ANSI31", 2.0, 1)]
        [InlineData("ANSI31", 1.0, 1)]
        public void MatchPropertiesOntoAnAnnotativeHatch_WritesEveryScale(string pattern, double scale, int lines)
        {
            CadDocument document = Scaled();
            DxfHatch hatch = Hatch(document, "1:2");
            document.HatchSettings.Scale = scale;
            DxfHatch source = PlainHatch(document, pattern, 100.0);
            string one = All(Context(document, hatch, 1));
            string two = All(Context(document, hatch, 2));
            string record = All(Record(document, hatch));
            string drawn = Drawn(document, "1:2");

            Run(Session(document), "MATCHPROP", new[] { source.Handle }, new[] { hatch.Handle }, Enter);

            hatch = Entity<DxfHatch>(document, hatch.Handle);

            double Spacing(int n) =>
                Math.Sqrt(
                    Math.Pow(First(Context(document, hatch, n), 45), 2)
                        + Math.Pow(First(Context(document, hatch, n), 46), 2)
                );

            Assert.Equal(lines, First(Context(document, hatch, 1), 78));
            Assert.Equal(lines, First(Context(document, hatch, 2), 78));
            Assert.Equal(2.0 * Spacing(1), Spacing(2), 9);
            double step = source.GetPatternDefinitionAt(0).OffsetY;
            double across = source.GetPatternDefinitionAt(0).OffsetX;
            Assert.Equal(Math.Sqrt(step * step + across * across), Spacing(1), 9);

            if (pattern == "ANSI31" && scale == 1.0)
            {
                Assert.Equal(two, All(Context(document, hatch, 2)));
                Assert.Equal(record, All(Record(document, hatch)));
            }
            else
            {
                Assert.NotEqual(drawn, Drawn(document, "1:2"));
                Assert.True(document.Undo());
                Assert.Equal(one, All(Context(document, Entity<DxfHatch>(document, hatch.Handle), 1)));
                Assert.Equal(two, All(Context(document, Entity<DxfHatch>(document, hatch.Handle), 2)));
            }
        }

        [Fact]
        public void APlainAndAnAnnotativeHatch_AreBothTurned()
        {
            CadDocument document = Scaled();
            DxfHatch annotative = Hatch(document, "1:2");
            var plain = new DxfHatch();
            plain.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(50, 0), new GeoPoint2(90, 0), new GeoPoint2(90, 40) },
                null
            );
            document.Database.ModelSpace.AppendEntity(plain);
            Ansi31(plain);

            CadEditResult result = CadPropertyEditor.Set(
                document,
                new[] { annotative.Handle, plain.Handle },
                "Angle",
                "30"
            );

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal(75.0, First(Record(document, plain), 53), 9);
            Assert.Equal(75.0, First(Context(document, annotative, 1), 53), 9);
        }
    }
}
