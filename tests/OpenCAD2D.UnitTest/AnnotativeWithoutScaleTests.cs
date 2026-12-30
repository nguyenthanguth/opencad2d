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
    /// An object marked annotative whose context data manager holds no annotation scale (no entry in
    /// ACDB_ANNOTATIONSCALES) is not drawn, as AutoCAD 2021 draws none: probed in accoreconsole with 30 cases,
    /// ANNOALLVISIBLE 0 and 1, any CANNOSCALE, in model space, paper space and blocks, in drawings of R2000 to R2018; AUDIT
    /// neither erases nor repairs one. One with no manager at all AutoCAD 2021 does not draw either; it is drawn here,
    /// because a copy into a drawing older than R2007 and a save as R12 leave the flag and no manager.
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
        private static readonly string[] Holds = { "manager", "scales", "views" };

        public static IEnumerable<object[]> NoManager() =>
            from kind in Kinds
            from holds in new[] { "none", "dictionary" }
            select new object[] { kind, holds };

        // A dimension of an empty list is drawn: see the last test of it below.
        public static IEnumerable<object[]> Cases() =>
            from kind in Kinds
            from holds in Holds
            where kind != "dimension" || holds != "scales"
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

        // The state the lossy copies of the next tests leave.
        [Theory]
        [MemberData(nameof(NoManager))]
        public void An_annotative_object_with_no_context_manager_is_drawn(string kind, string holds)
        {
            CadDocument document = Metric();
            DxfEntity entity = Make(document, kind);
            Mark(entity, holds);
            Assert.True(Drawn(document, entity));
        }

        // AutoCAD 2021 draws some of these and leaves others out, by no rule found: 1,003 and 586 of one drawing.
        [Fact]
        public void A_dimension_whose_list_of_scales_is_empty_is_drawn()
        {
            CadDocument document = Metric();
            DxfEntity entity = Make(document, "dimension");
            Mark(entity, "scales");
            Assert.True(Drawn(document, entity));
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

        // A hatch and a text made annotative at 1:1 in a drawing of R2018.
        private static CadDocument Annotated(out string[] handles)
        {
            CadDocument document = Metric();
            DxfEntity hatch = Make(document, "hatch");
            DxfEntity text = Make(document, "text");
            hatch.Annotative = DxfAnnotativeStates.True;
            text.Annotative = DxfAnnotativeStates.True;
            handles = new[] { hatch.Handle, text.Handle };
            return document;
        }

        private static void ShowsBoth(CadDocument document, string what)
        {
            document.Regen();
            DxfEntity[] made = document.Database.ModelSpace.Where(e => e is DxfHatch || e is DxfDBText).ToArray();
            Assert.Equal(2, made.Length);

            foreach (DxfEntity entity in made)
            {
                Assert.True(Shows(document, entity), what + ": " + entity.DxfName);
            }
        }

        [Theory]
        [InlineData("AC1015")]
        [InlineData("AC1018")]
        public void A_copy_pasted_into_an_older_drawing_is_drawn(string version)
        {
            CadDocument source = Annotated(out string[] handles);
            CadDocument target = CadDocument.From(new DxfDatabase(version), "older.dxf");
            var clipboard = new CadMemoryClipboard();
            CadCommandSession from = Session(source);
            from.Clipboard = clipboard;
            Run(from, "COPYCLIP", handles, Enter);
            CadCommandSession to = Session(target);
            to.Clipboard = clipboard;
            Run(to, "PASTECLIP", P(0, 0));
            ShowsBoth(target, version);
        }

        [Fact]
        public void A_copy_pasted_from_an_older_drawing_is_drawn()
        {
            CadDocument made = Annotated(out _);
            string path = Path.Combine(Path.GetTempPath(), "c68-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                made.SaveAs(path, "AC1018", null);
                CadDocument source = CadDocument.Open(path);
                CadDocument target = Metric();
                var clipboard = new CadMemoryClipboard();
                CadCommandSession from = Session(source);
                from.Clipboard = clipboard;
                Run(from, "COPYCLIP", source.Database.ModelSpace.Select(e => e.Handle).ToArray(), Enter);
                CadCommandSession to = Session(target);
                to.Clipboard = clipboard;
                Run(to, "PASTECLIP", P(0, 0));
                ShowsBoth(target, "from AC1018");

                foreach (DxfEntity entity in target.Database.ModelSpace.Where(e => e is DxfHatch || e is DxfDBText))
                {
                    Assert.Equal(DxfAnnotativeStates.True, entity.Annotative);
                    Assert.Equal("1:1", Assert.Single(entity.GetContexts()).Name);
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        // A DXF of R12 holds no scales: an object that said it is annotative would be drawn nowhere.
        [Fact]
        public void A_DXF_of_R12_says_its_objects_are_not_annotative()
        {
            CadDocument document = Annotated(out _);
            string path = Path.Combine(Path.GetTempPath(), "c68-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                document.SaveAs(path, "AC1009", null);
                CadDocument again = CadDocument.Open(path);
                Assert.All(again.Database.ModelSpace, e => Assert.NotEqual(DxfAnnotativeStates.True, e.Annotative));

                // As AutoCAD 2021 at SAVEFIDELITY 1: the flag stands with 0.
                Assert.Matches(
                    @"AnnotativeData\r?\n1002\r?\n\{\r?\n1070\r?\n *1\r?\n1070\r?\n *0\r?\n",
                    File.ReadAllText(path)
                );
                Assert.True(Drawn(again, again.Database.ModelSpace.OfType<DxfDBText>().Single()));

                // The drawing saved is as it was.
                Assert.All(document.Database.ModelSpace, e => Assert.Equal(DxfAnnotativeStates.True, e.Annotative));
            }
            finally
            {
                File.Delete(path);
            }
        }

        // The flag with no context manager hides an object in AutoCAD 2021, so none is written that way.
        [Theory]
        [InlineData(".dxf", "AC1018")]
        [InlineData(".dwg", "AC1018")]
        [InlineData(".dxf", "AC1032")]
        [InlineData(".dwg", "AC1032")]
        public void An_object_that_lost_its_scales_is_saved_as_not_annotative(string extension, string version)
        {
            CadDocument document = Metric();
            DxfEntity hatch = Make(document, "hatch");
            Mark(hatch, "none");
            DxfEntity hidden = Make(document, "text");
            Mark(hidden, "views");
            string path = Path.Combine(Path.GetTempPath(), "c68-" + Guid.NewGuid().ToString("N") + extension);

            try
            {
                document.SaveAs(path, version, null);
                Assert.Equal(DxfAnnotativeStates.True, hatch.Annotative);
                CadDocument again = CadDocument.Open(path);
                DxfHatch read = again.Database.ModelSpace.OfType<DxfHatch>().Single();
                Assert.Equal(DxfAnnotativeStates.False, read.Annotative);
                Assert.True(Drawn(again, read));

                // One AutoCAD 2021 wrote so, its manager there, is written as it was.
                DxfDBText text = again.Database.ModelSpace.OfType<DxfDBText>().Single();
                Assert.Equal(DxfAnnotativeStates.True, text.Annotative);
                Assert.False(Drawn(again, text));
            }
            finally
            {
                File.Delete(path);
            }
        }

        // AutoCAD 2021 brings such an object back by OBJECTSCALE Add; ERASE ALL takes it, seen or not, as AutoCAD's does.
        [Theory]
        [InlineData("hatch")]
        [InlineData("text")]
        public void OBJECTSCALE_Add_shows_it_again_and_ALL_takes_it(string kind)
        {
            CadDocument document = Metric();
            DxfEntity entity = Make(document, kind);
            Mark(entity, "views");
            Assert.False(Drawn(document, entity));

            CadCommandSession session = Session(document);
            Run(session, "-OBJECTSCALE", "ALL", Enter, "Add", "1:1", Enter);
            Assert.True(Shows(document, entity), string.Join("\n", session.History));
            Run(session, "U");
            Assert.False(Shows(document, entity));
            string handle = entity.Handle;
            Run(session, "ERASE", "ALL", Enter);
            Assert.True(document.FindEntity(handle)?.IsErased != false, string.Join("\n", session.History));
        }

        // AutoCAD 2021 takes the record of such an object for that of 1:1, whatever CANNOSCALE says.
        [Theory]
        [InlineData("1:1", "1:1", 20.0)]
        [InlineData("1:1", "1:2", 40.0)]
        [InlineData("1:50", "1:50", 1000.0)]
        public void OBJECTSCALE_Add_takes_the_height_it_holds_for_that_of_1_to_1(
            string current,
            string added,
            double height
        )
        {
            CadDocument document = Metric();
            var text = (DxfDBText)Make(document, "text");
            Mark(text, "views");
            CadCommandSession session = Session(document);
            Run(session, "CANNOSCALE", current);
            Run(session, "-OBJECTSCALE", "ALL", Enter, "Add", added, Enter);
            Assert.True(Shows(document, text), string.Join("\n", session.History));
            Assert.Equal(height, text.Height, 6);
            Assert.Equal(added, Assert.Single(text.GetContexts()).Name);
            Assert.Equal(current, document.Database.Cannoscale);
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
