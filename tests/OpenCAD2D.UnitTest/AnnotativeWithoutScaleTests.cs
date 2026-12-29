using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An object marked annotative that holds no annotation scale (no entry in ACDB_ANNOTATIONSCALES) is not drawn, as
    /// AutoCAD 2021 draws none: probed in accoreconsole with 30 cases, ANNOALLVISIBLE 0 and 1, any CANNOSCALE, in model
    /// space, paper space and blocks, in drawings of R2000 to R2018; AUDIT neither erases nor repairs one.
    /// </summary>
    public class AnnotativeWithoutScaleTests
    {
        private static readonly string[] Kinds =
        {
            "hatch",
            "solid",
            "text",
            "mtext",
            "dimension",
            "mleader",
            "leader",
            "tolerance",
            "attdef",
        };

        // What the object holds: nothing at all, an extension dictionary alone, an empty context manager, an empty collection
        // of scales, the view contexts alone (the hatches of a drawing met in the field).
        private static readonly string[] Holds = { "none", "dictionary", "manager", "scales", "views" };

        public static IEnumerable<object[]> Cases() =>
            from kind in Kinds
            from holds in Holds
            select new object[] { kind, holds };

        public static IEnumerable<object[]> AllKinds() => Kinds.Select(kind => new object[] { kind });

        private static CadDocument Metric() => CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");

        private static DxfEntity Make(CadDocument document, string kind)
        {
            DxfBlockTableRecord space = document.Database.ModelSpace;

            switch (kind)
            {
                case "hatch":
                case "solid":
                    var hatch = new DxfHatch();
                    hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, kind == "solid" ? "SOLID" : "ANSI31");

                    if (kind == "hatch")
                    {
                        hatch.SetPatternDefinitions(
                            new[]
                            {
                                new DxfPatternDefinition(Math.PI / 4.0, 0.0, 0.0, -10.0, 10.0, Array.Empty<double>()),
                            }
                        );
                    }

                    hatch.AppendLoop(
                        DxfHatchLoopTypes.External,
                        new[]
                        {
                            new GeoPoint2(0, 0),
                            new GeoPoint2(100, 0),
                            new GeoPoint2(100, 100),
                            new GeoPoint2(0, 100),
                        },
                        new[] { 0.0, 0.0, 0.0, 0.0 }
                    );
                    space.AppendEntity(hatch);
                    return hatch;
                case "text":
                    var text = new DxfDBText { TextString = "ABC", Height = 20.0 };
                    space.AppendEntity(text);
                    return text;
                case "mtext":
                    var mtext = new DxfMText { Contents = "ABC", TextHeight = 20.0 };
                    space.AppendEntity(mtext);
                    return mtext;
                case "dimension":
                    Run(Session(document), "DIMLINEAR", P(0, 0), P(100, 0), P(50, 40));
                    return space.OfType<DxfDimension>().Last();
                case "mleader":
                    Run(Session(document), "MLEADER", P(0, 0), P(80, 80), "ABC", Enter, Enter);
                    return space.OfType<DxfMLeader>().Last();
                case "leader":
                    var leader = new DxfLeader();
                    leader.AppendVertex(new GeoPoint3(0, 0, 0));
                    leader.AppendVertex(new GeoPoint3(80, 80, 0));
                    space.AppendEntity(leader);
                    return leader;
                case "tolerance":
                    var tolerance = new DxfTolerance { Text = "{\\Fgdt;j}%%v1%%v%%v%%v" };
                    space.AppendEntity(tolerance);
                    return tolerance;
                default:
                    var attribute = new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "V", "TAG", "Prompt", null)
                    {
                        Height = 20.0,
                    };
                    space.AppendEntity(attribute);
                    return attribute;
            }
        }

        // Marks an object annotative as a file does, with no scale: AutoCAD's own flag, and what else the object holds.
        private static void Mark(DxfEntity entity, string holds, bool annotative = true)
        {
            if (entity is DxfMLeader mleader)
            {
                mleader.EnableAnnotationScale = annotative;
            }
            else
            {
                entity.XData = new[]
                {
                    new DxfTypedValue(1001, "AcadAnnotative"),
                    new DxfTypedValue(1000, "AnnotativeData"),
                    new DxfTypedValue(1002, "{"),
                    new DxfTypedValue(1070, "1"),
                    new DxfTypedValue(1070, annotative ? "1" : "0"),
                    new DxfTypedValue(1002, "}"),
                };
            }

            if (holds == "none")
            {
                return;
            }

            if (entity.ExtensionDictionary == null)
            {
                entity.CreateExtensionDictionary();
            }

            if (holds == "dictionary")
            {
                return;
            }

            entity.ExtensionDictionary.SetAt("AcDbContextDataManager", new DxfDBDictionary());
            var manager = (DxfDBDictionary)entity.ExtensionDictionary.GetAt("AcDbContextDataManager");

            if (holds == "scales")
            {
                manager.SetAt("ACDB_ANNOTATIONSCALES", new DxfDBDictionary());
            }
            else if (holds == "views")
            {
                manager.SetAt("ACDB_ANNOTATIONSCALE_VIEW_COLLECTION", new DxfDBDictionary());
            }
        }

        private static bool Drawn(CadDocument document, DxfEntity entity)
        {
            document.Regen();
            return document
                .GetDisplay(document.ModelSpace)
                .Items.Any(item => string.Equals(item.Handle, entity.Handle, StringComparison.OrdinalIgnoreCase));
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void An_annotative_object_with_no_scale_is_not_drawn(string kind, string holds)
        {
            CadDocument document = Metric();
            DxfEntity entity = Make(document, kind);
            Assert.True(Drawn(document, entity), "the plain object is drawn");
            Mark(entity, holds);
            Assert.Equal(DxfAnnotativeStates.True, entity.Annotative);

            foreach (bool all in new[] { true, false })
            {
                document.Database.AnnoAllVisible = all;
                Assert.False(Drawn(document, entity), "ANNOALLVISIBLE " + all);
            }
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void An_object_whose_flag_says_not_annotative_is_drawn(string kind, string holds)
        {
            CadDocument document = Metric();
            DxfEntity entity = Make(document, kind);
            Mark(entity, holds, annotative: false);
            Assert.True(Drawn(document, entity));
        }

        [Theory]
        [InlineData("hatch")]
        [InlineData("solid")]
        [InlineData("text")]
        [InlineData("mtext")]
        [InlineData("mleader")]
        public void An_annotative_object_of_a_scale_is_drawn(string kind)
        {
            CadDocument document = Metric();
            DxfEntity entity = Make(document, kind);
            entity.Annotative = DxfAnnotativeStates.True;

            foreach (bool all in new[] { true, false })
            {
                document.Database.AnnoAllVisible = all;
                Assert.True(Drawn(document, entity), "ANNOALLVISIBLE " + all);
            }
        }

        [Theory]
        [InlineData("hatch")]
        [InlineData("text")]
        public void One_in_a_block_is_not_drawn_either_and_the_rest_of_the_block_is(string kind)
        {
            CadDocument document = Metric();
            var block = new DxfBlockTableRecord { Name = "B" };
            document.Database.BlockTable.Add(block);
            DxfEntity made = Make(document, kind);
            DxfEntity inside = made.Clone();
            made.Erase();
            block.AppendEntity(inside);
            Mark(inside, "views");
            block.AppendEntity(new DxfLine(new GeoPoint3(0, -50, 0), new GeoPoint3(100, -50, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(1000, 0, 0), block);
            document.Database.ModelSpace.AppendEntity(insert);
            document.Regen();

            DisplayBox drawn = document.GetDisplay(document.ModelSpace).ExtentsBounds;
            Assert.Equal(-50.0, drawn.MinY, 6);
            Assert.Equal(-50.0, drawn.MaxY, 6);
        }

        [Fact]
        public void The_extents_leave_it_out_and_a_file_keeps_it_as_it_was()
        {
            CadDocument document = Metric();
            document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(500, 500, 0), new GeoPoint3(600, 600, 0))
            );
            DxfEntity hatch = Make(document, "hatch");
            Mark(hatch, "views");
            document.Regen();
            Assert.Equal(500.0, document.GetDisplay(document.ModelSpace).ExtentsBounds.MinX, 6);

            foreach (string extension in new[] { ".dxf", ".dwg" })
            {
                string path = Path.Combine(Path.GetTempPath(), "c68-" + Guid.NewGuid().ToString("N") + extension);

                try
                {
                    document.SaveAs(path, "AC1032", null);
                    CadDocument again = CadDocument.Open(path);
                    DxfHatch read = again.Database.ModelSpace.OfType<DxfHatch>().Single();
                    Assert.Equal(DxfAnnotativeStates.True, read.Annotative);
                    Assert.False(Drawn(again, read), extension);
                }
                finally
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public void Made_not_annotative_it_shows_and_undo_hides_it_again()
        {
            CadDocument document = Metric();
            DxfEntity hatch = Make(document, "hatch");
            Mark(hatch, "views");
            Assert.False(Drawn(document, hatch));

            CadCommandSession session = Session(document);
            Run(session, "CHPROP", new[] { hatch.Handle }, Enter, "Annotative", "No", Enter);
            Assert.True(Shows(document, hatch), string.Join("\n", session.History));
            Run(session, "U");
            Assert.False(Shows(document, hatch));
            Run(session, "REDO");
            Assert.True(Shows(document, hatch));
        }

        private static bool Shows(CadDocument document, DxfEntity entity) =>
            document
                .GetDisplay(document.ModelSpace)
                .Items.Any(item => string.Equals(item.Handle, entity.Handle, StringComparison.OrdinalIgnoreCase));
    }
}
