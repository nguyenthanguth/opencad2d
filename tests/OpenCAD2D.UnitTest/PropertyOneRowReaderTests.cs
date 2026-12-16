using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The one row a change in the Properties palette or Quick Select asks of an object is written alone, not with the dozens
    /// of rows of its group: the value of a row read alone is the one the whole description shows, for every kind of
    /// object, and the same drawing's edit and Quick Select give the same objects and values as the whole description would.
    /// </summary>
    public class PropertyOneRowReaderTests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        /// <summary>
        /// A drawing of R2013 with an object of each of the kinds the palette describes beside its General rows, each with its
        /// own colour, layer, linetype, scale, lineweight and transparency, and a polyline of four vertices.
        /// </summary>
        private static CadDocument ManyKinds()
        {
            CadDocument document = OleFrameDisplayTests.Drawing(out DxfOle2Frame frame);
            DxfDatabase database = document.Database;
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", ColorIndex = 1 });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Notes", ColorIndex = 2 });
            database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASHED" });
            frame.Layer = "Notes";
            frame.Color = DxfColor.FromRgb(10, 200, 30);

            var added = new List<DxfEntity>
            {
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(300, 400, 25)),
                new DxfCircle(new GeoPoint3(10, 20, 0), GeoVector3.ZAxis, 12.5),
                new DxfArc(new GeoPoint3(50, 50, 0), 20.0, 0.3, 2.2),
                new DxfEllipse(new GeoPoint3(600, -300, 0), GeoVector3.ZAxis, new GeoVector3(0, 100, 0), 0.5, 0.5, 2.1),
                new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[]
                    {
                        new GeoPoint3(0, 0, 0),
                        new GeoPoint3(30, 0, 0),
                        new GeoPoint3(30, 20, 0),
                        new GeoPoint3(5, 25, 0),
                    },
                    5.0,
                    false,
                    0.0,
                    0.0,
                    null
                ),
                new DxfDBPoint(new GeoPoint3(50, 60, 0)),
                new DxfSolid(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(100, 0, 0),
                    new GeoPoint3(0, 50, 0),
                    new GeoPoint3(100, 50, 0)
                ),
                new DxfSpline(
                    2,
                    false,
                    false,
                    false,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(50, 100, 0), new GeoPoint3(100, 0, 0) },
                    new[] { 0.0, 0, 0, 1, 1, 1 },
                    null,
                    0,
                    0
                ),
                new DxfMText
                {
                    Location = new GeoPoint3(5, 5, 0),
                    TextHeight = 2.5,
                    Width = 80.0,
                    Contents = "Plate 12 x 300",
                },
                new DxfAttributeDefinition(new GeoPoint3(0, 5, 0), "1", "NO", "Number", null),
            };

            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            hatch.PatternSpace = 3.175;
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(30, 0), new GeoPoint2(30, 20), new GeoPoint2(0, 20) },
                null
            );
            added.Add(hatch);

            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 200, 0),
                Height = 5.0,
                TextString = "NOTE",
                Rotation = 0.4,
                WidthFactor = 0.8,
            };
            added.Add(text);

            var block = new DxfBlockTableRecord { Name = "PLATE" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            added.Add(new DxfBlockReference(new GeoPoint3(70, 80, 0), block) { Rotation = 0.7 });

            for (int i = 0; i < added.Count; i++)
            {
                DxfEntity entity = added[i];
                entity.Layer =
                    i % 3 == 0 ? "Steel"
                    : i % 3 == 1 ? "Notes"
                    : "0";
                entity.Color =
                    i % 4 == 0 ? DxfColor.FromRgb(255, 128, 0)
                    : i % 4 == 1 ? DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5)
                    : i % 4 == 2 ? DxfColor.FromColorIndex(DxfColorMethod.ByBlock, 0)
                    : DxfColor.FromColorIndex(DxfColorMethod.ByLayer, 256);
                entity.Linetype = i % 2 == 0 ? "DASHED" : "Continuous";
                entity.LinetypeScale = 1.0 + i * 0.25;
                entity.LineWeight = i % 2 == 0 ? DxfLineWeight.LineWeight025 : DxfLineWeight.LineWeight050;
                entity.Transparency = new DxfTransparency((byte)(100 + i));
                database.ModelSpace.AppendEntity(entity);
            }

            var insert = (DxfBlockReference)added.Last();
            insert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference
                {
                    Tag = "T",
                    TextString = "V",
                    Position = new GeoPoint3(70, 83, 0),
                    Height = 2.0,
                }
            );
            Run(Session(document), "DIMLINEAR", P(0, -20), P(30, -20), P(15, -30));
            return document;
        }

        private static List<DxfEntity> Everything(CadDocument document) =>
            document.ModelSpace.Block.Where(e => e.Handle != null).ToList();

        /// <summary>The first row of a label in what the palette shows of one object, as the palette is read: null where it has none.</summary>
        private static string Shown(CadSelectionInfo info, string label) =>
            info.Groups.SelectMany(g => g.Rows).FirstOrDefault(r => r.Label == label)?.Value;

        [Fact]
        public void ARowReadAlone_IsTheRowTheWholeDescriptionShows_ForEveryKindAndEveryRow()
        {
            CadDocument document = ManyKinds();
            document.Selection.CurrentVertex = 3;
            var different = new List<string>();
            int rows = 0;

            foreach (DxfEntity entity in Everything(document))
            {
                CadSelectionInfo info = CadProperties.Describe(document, null, new[] { entity.Handle });

                foreach (string label in info.Groups.SelectMany(g => g.Rows).Select(r => r.Label).Distinct())
                {
                    string alone = CadProperties.RowValue(document, entity, label);
                    rows++;

                    if (alone != Shown(info, label))
                    {
                        different.Add(
                            info.Label + " " + label + ": [" + alone + "] and not [" + Shown(info, label) + "]"
                        );
                    }
                }

                Assert.Null(CadProperties.RowValue(document, entity, "A row no kind has"));
            }

            Assert.Empty(different);
            Assert.True(rows > 300, rows + " rows read: the drawing should show many kinds.");
        }

        [Fact]
        public void ARowReadAloneForQuickSelect_IsTheRowTheWholeReaderShows_OfGeneralRowsAndOfTheKind()
        {
            CadDocument document = ManyKinds();
            Func<DxfEntity, bool, List<CadPropertyRow>> whole = CadProperties.RowReader(document.Database);
            Func<DxfEntity, string, bool, string> alone = CadProperties.ValueReader(document.Database);
            var different = new List<string>();

            foreach (DxfEntity entity in Everything(document))
            {
                foreach (bool own in new[] { false, true })
                {
                    List<CadPropertyRow> rows = whole(entity, own);

                    foreach (
                        string label in rows.Select(r => r.Label).Concat(new[] { "Length", "No such row" }).Distinct()
                    )
                    {
                        string expected = rows.FirstOrDefault(r => r.Label == label)?.Value;

                        if (alone(entity, label, own) != expected)
                        {
                            different.Add(CadProperties.KindOf(entity) + " " + label + " own=" + own);
                        }
                    }
                }
            }

            Assert.Empty(different);
        }

        [Fact]
        public void ARowReadAlone_ForAPolylineIsTheVertexTheSelectionIsAt()
        {
            CadDocument document = ManyKinds();
            DxfEntity polyline = Everything(document).OfType<DxfPolyline2d>().Single();
            document.Selection.CurrentVertex = 3;

            Assert.Equal("30.0000", CadProperties.RowValue(document, polyline, "Vertex X"));
            Assert.Equal("20.0000", CadProperties.RowValue(document, polyline, "Vertex Y"));
            document.Selection.CurrentVertex = 4;
            Assert.Equal("5.0000", CadProperties.RowValue(document, polyline, "Vertex X"));
        }

        [Fact]
        public void ARowChangedInEveryObjectAtOnce_IsGivenBackByOneUndo_AsEachObjectHadIt()
        {
            foreach (
                string[] change in new[]
                {
                    new[] { "Color", "Red" },
                    new[] { "Layer", "Steel" },
                    new[] { "Linetype", "DASHED" },
                    new[] { "Linetype scale", "3.5" },
                    new[] { "Lineweight", "0.35 mm" },
                    new[] { "Transparency", "40" },
                }
            )
            {
                CadDocument document = ManyKinds();
                List<string> handles = Everything(document).Select(e => e.Handle).ToList();
                Dictionary<string, string> before = Row(document, handles, change[0]);
                Assert.True(before.Values.Distinct().Count() > 1, change[0] + " is the same in every object.");

                CadEditResult result = CadPropertyEditor.Set(document, handles, change[0], change[1]);

                Assert.True(result.Succeeded, change[0] + ": " + result.Message);
                Assert.True(document.Undo());
                Assert.Equal(before, Row(document, handles, change[0]));
            }
        }

        private static Dictionary<string, string> Row(CadDocument document, List<string> handles, string label) =>
            handles.ToDictionary(
                h => h,
                h => Shown(CadProperties.Describe(document, null, new[] { h }), label),
                StringComparer.Ordinal
            );

        [Theory]
        [InlineData("Multiple", "Layer", CadQuickSelectOperator.EqualTo, "Steel")]
        [InlineData("Multiple", "Color", CadQuickSelectOperator.EqualTo, "ByLayer")]
        [InlineData("Multiple", "Linetype", CadQuickSelectOperator.NotEqualTo, "DASHED")]
        [InlineData("Multiple", "Lineweight", CadQuickSelectOperator.EqualTo, "0.25 mm")]
        [InlineData("Multiple", "Linetype scale", CadQuickSelectOperator.GreaterThan, "2")]
        [InlineData("Line", "Length", CadQuickSelectOperator.GreaterThan, "20")]
        [InlineData("Circle", "Radius", CadQuickSelectOperator.LessThan, "20")]
        [InlineData("Multiple", "Contents", CadQuickSelectOperator.Wildcard, "*late*")]
        [InlineData("Multiple", "Thickness", CadQuickSelectOperator.GreaterThan, "-1")]
        [InlineData("Multiple", "Area", CadQuickSelectOperator.GreaterThan, "100")]
        public void QuickSelect_GivesTheObjectsTheWholeDescriptionOfEachWouldGive(
            string type,
            string property,
            CadQuickSelectOperator op,
            string value
        )
        {
            CadDocument document = ManyKinds();
            var quick = new CadQuickSelect(document);
            string objectType = type == "Multiple" ? CadQuickSelect.Multiple : type;

            IReadOnlyList<string> found = quick.Match(objectType, property, op, value, true, Tol);

            // What the description of each object alone shows, compared as the dialog compares it.
            double wanted = double.TryParse(
                value,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double n
            )
                ? n
                : 0.0;
            var expected = new List<string>();

            foreach (DxfEntity entity in Everything(document))
            {
                if (type != "Multiple" && CadProperties.KindOf(entity) != type)
                {
                    continue;
                }

                string shown = Shown(CadProperties.Describe(document, null, new[] { entity.Handle }), property);

                if (shown == null)
                {
                    continue;
                }

                double number = double.TryParse(
                    shown,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out double parsed
                )
                    ? parsed
                    : double.NaN;
                bool matches;

                switch (op)
                {
                    case CadQuickSelectOperator.EqualTo:
                        matches = string.Equals(shown.Trim(), value, StringComparison.OrdinalIgnoreCase);
                        break;
                    case CadQuickSelectOperator.NotEqualTo:
                        matches = !string.Equals(shown.Trim(), value, StringComparison.OrdinalIgnoreCase);
                        break;
                    case CadQuickSelectOperator.GreaterThan:
                        matches = !double.IsNaN(number) && number - wanted > Tol.EqualPoint;
                        break;
                    case CadQuickSelectOperator.LessThan:
                        matches = !double.IsNaN(number) && wanted - number > Tol.EqualPoint;
                        break;
                    default:
                        matches = shown.IndexOf("late", StringComparison.OrdinalIgnoreCase) >= 0;
                        break;
                }

                if (matches)
                {
                    expected.Add(entity.Handle);
                }
            }

            expected.Sort(StringComparer.OrdinalIgnoreCase);
            Assert.NotEmpty(expected);
            Assert.Equal(expected, found.ToList());
        }
    }
}
