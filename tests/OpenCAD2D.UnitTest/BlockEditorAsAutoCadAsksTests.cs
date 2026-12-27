using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The prompts and the Properties rows of the Block Editor as AutoCAD 2021's window has them: no action location, no
    /// base point type and no XY distance asked, no base location of a polar parameter, an action's overrides under
    /// Overrides.
    /// </summary>
    public sealed class BlockEditorAsAutoCadAsksTests
    {
        private static CadCommandSession Edit(out CadDocument document, out string[] lines)
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "PART", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var line = new DxfLine(new GeoPoint3(30, 20, 0), new GeoPoint3(60, 20, 0));
            block.AppendEntity(line);
            lines = new[] { line.Handle };
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 500, 0), block));
            document = CadDocument.From(db, "part.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "-BEDIT", "PART");
        }

        private static CadSelectionInfo Described(CadDocument document, int index) =>
            CadBlockAuthoring.Describe(document.BlockEditor.Elements[index]);

        private static string Rows(CadDocument document, int index) =>
            string.Join(
                "; ",
                Described(document, index)
                    .Groups.SelectMany(g =>
                        g.Rows.Select(r =>
                            g.Title + "/" + r.Label + "=" + r.Value + (r.IsReadOnly ? " (read only)" : string.Empty)
                        )
                    )
            );

        private static CadEditResult Set(CadDocument document, int index, string label, string text) =>
            CadBlockAuthoring.SetProperty(document, document.BlockEditor.Elements[index].Handle, label, text);

        [Theory]
        [InlineData("Scale")]
        [InlineData("Rotate")]
        public void AScaleAndARotateActionEndAtTheirObjects(string kind)
        {
            CadCommandSession session = Edit(out CadDocument document, out string[] lines);

            if (kind == "Scale")
            {
                Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -20));
            }
            else
            {
                Run(session, "BPARAMETER", "Rotation", P(0, 0), "50", "0", P(60, 60));
            }

            Run(session, "BACTION", kind, P(50, 0), lines, Enter);

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, l => l.StartsWith("Specify action location"));
            Assert.Equal(2, document.BlockEditor.Elements.Count);
            Assert.Equal(
                "Overrides/Base type=Dependent; Overrides/Base offset X=0.0000 (read only); "
                    + "Overrides/Base offset Y=0.0000 (read only); Misc/Action name="
                    + kind
                    + "; Misc/Action type="
                    + kind
                    + " (read only); Misc/Selection set=1 objects (read only)",
                Rows(document, 1)
            );

            Assert.True(Set(document, 1, "Base type", "Independent").Succeeded);
            Assert.True(Set(document, 1, "Base offset X", "5").Succeeded);
            Assert.True(Set(document, 1, "Base offset Y", "7").Succeeded);
            Assert.Contains("Overrides/Base offset X=5.0000; Overrides/Base offset Y=7.0000", Rows(document, 1));
            document.Undo();
            Assert.Contains("Overrides/Base offset X=5.0000; Overrides/Base offset Y=0.0000", Rows(document, 1));
            document.Redo();
            Assert.Contains("Overrides/Base offset Y=7.0000", Rows(document, 1));
            Assert.True(Set(document, 1, "Action name", "Turn").Succeeded);
            Assert.Contains("Misc/Action name=Turn", Rows(document, 1));
        }

        [Fact]
        public void AMoveOfAnXyParameterEndsAtItsObjectsAndHasItsDistanceTypeUnderOverrides()
        {
            CadCommandSession session = Edit(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Xy", P(0, 0), P(100, 50), P(50, -20));

            Run(session, "BACTION", "Move", P(50, 0), Enter, lines, Enter);

            Assert.False(session.IsRunning);
            Assert.Contains(session.History, l =>
                l.StartsWith(
                    "Specify parameter point to associate with action or enter [Base point/Second point/Xcorner/Ycorner] <Second>:"
                )
            );
            Assert.StartsWith(
                "Overrides/Distance type=XY Distance; Overrides/Distance multiplier=1.0000; Overrides/Angle offset=0.0000; ",
                Rows(document, 1)
            );
            Assert.True(Set(document, 1, "Distance type", "X Distance").Succeeded);
            document.Undo();
            Assert.Contains("Overrides/Distance type=XY Distance", Rows(document, 1));
        }

        [Fact]
        public void AScaleActionOfAnXyParameterHasAScaleType()
        {
            CadCommandSession session = Edit(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Xy", P(0, 0), P(100, 50), P(50, -20));
            Run(session, "BSAVE", "BCLOSE");

            // As a file of AutoCAD's holds it: BACTION does not make a scale of an XY parameter yet, so the library's writer
            // of a scale is given a parameter of the XY one's node.
            Run(session, "-BEDIT", "PART");
            string handle = document.BlockEditor.Elements[0].Handle;
            Run(session, "BCLOSE");
            DxfBlockTableRecord block = document.Database.BlockTable["PART"];
            object element = typeof(CadDocument)
                .Assembly.GetType("OpenCAD2D.CadBlockAuthoring", true)
                .GetMethod("Find", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { block, handle });
            object node = element
                .GetType()
                .GetProperty("Node", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)
                .GetValue(element);
            object parameter = typeof(DxfBlockLinearParameter)
                .GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)
                .Single()
                .Invoke(
                    new[]
                    {
                        block,
                        node,
                        handle,
                        "XY",
                        string.Empty,
                        new GeoPoint3(0, 0, 0),
                        new GeoPoint3(100, 50, 0),
                        0.0,
                        null,
                    }
                );
            MethodInfo add = typeof(DxfBlockTableRecord)
                .Assembly.GetType("GeometryHelper.Dxf.DxfDynamicBlockWriter", true)
                .GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                .Single(m =>
                    m.Name == "AddScale" && m.GetParameters()[0].ParameterType == typeof(DxfBlockLinearParameter)
                );
            add.Invoke(
                null,
                new[]
                {
                    parameter,
                    new List<DxfEntity> { block.OfType<DxfLine>().Single() },
                    (object)null,
                }
            );
            Run(session, "-BEDIT", "PART");

            Assert.StartsWith(
                "Overrides/Scale type=XY scale (read only); Overrides/Base type=Dependent; ",
                Rows(document, 1)
            );
        }

        [Fact]
        public void TwoActionsOfOneParameterStandApartAndArePickedByTheirBolts()
        {
            CadCommandSession session = Edit(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Linear", P(0, 0), P(100, 0), P(50, -20));

            Run(session, "BACTION", "Move", P(50, 0), Enter, lines, Enter);
            Run(session, "BACTION", "Scale", P(50, 0), lines, Enter);

            CadBlockEditor editor = document.BlockEditor;

            foreach (CadAuthoringElement action in editor.Elements.Where(e => !e.IsParameter))
            {
                CadAuthoringGlyph glyph = editor.Glyphs.Single(g => g.Handle == action.Handle);
                Assert.Equal(action.Handle, CadBlockAuthoring.ElementAt(editor, glyph.Bolt.Value, 0.5).Handle);
            }
        }

        [Fact]
        public void APolarParameterHasNoBaseLocation()
        {
            CadCommandSession session = Edit(out CadDocument document, out _);

            Run(session, "BPARAMETER", "Polar", P(0, 0), P(100, 0), P(50, -20));

            Assert.False(session.IsRunning);
            Assert.Contains(session.History, l =>
                l.StartsWith("Specify base point or [Name/Label/Chain/Description/Palette/Value set]:")
            );
            Assert.DoesNotContain("Base location", Rows(document, 0));

            Run(session, "BPARAMETER", "Linear", P(0, 30), P(100, 30), P(50, 60));
            Assert.Contains("Misc/Base location=Startpoint", Rows(document, 1));
        }

        [Fact]
        public void AMoveOfAPolarParameterFollowsItsStartPointUnlessToldOtherwise()
        {
            CadCommandSession session = Edit(out CadDocument document, out string[] lines);
            Run(session, "BPARAMETER", "Polar", P(0, 0), P(100, 0), P(50, -20));

            Run(session, "BACTION", "Move", P(50, 0), Enter, lines, Enter);

            Assert.False(session.IsRunning);
            Assert.Contains(session.History, l =>
                l.StartsWith(
                    "Specify parameter point to associate with action or enter [sTart point/Second point] <Start>:"
                )
            );
        }
    }
}
