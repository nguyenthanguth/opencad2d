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
    /// What is drawn under the cursor while a command waits equals what the click makes (the INSERT rotation drag counts its
    /// angle as the click does), and the system variables that set that drawing, DRAGMODE, COMMANDPREVIEW and the dynamic
    /// input variables of AutoCAD 2021, are variables a routine can read and set.
    /// </summary>
    public class PreviewAuditPv1Tests
    {
        private static CadDocument WithBlock()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "pv1.dxf");
            DxfDatabase db = document.Database;
            var block = new DxfBlockTableRecord { Name = "B", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return document;
        }

        private static double TurnOf(Affine2 placed) =>
            Math.Atan2(placed.Y(1, 0) - placed.Y(0, 0), placed.X(1, 0) - placed.X(0, 0));

        [Theory]
        [InlineData(0.0, 90.0, 0.0, 100.0, 0.0)]
        [InlineData(0.0, 90.0, 100.0, 0.0, -90.0)]
        [InlineData(0.0, 0.0, 0.0, 100.0, 90.0)]
        [InlineData(30.0, 90.0, 0.0, 100.0, 0.0)]
        [InlineData(30.0, 0.0, 100.0, 0.0, 0.0)]
        public void TheRotationDrag_TurnsAsTheClickDoes_UnderAngbaseAndUcs(
            double ucsTurn,
            double angbase,
            double x,
            double y,
            double expectedDegrees
        )
        {
            CadDocument document = WithBlock();
            document.Database.Angbase = angbase * Math.PI / 180.0;
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            if (ucsTurn != 0.0)
            {
                Run(session, "UCS", "Z", ucsTurn.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            Run(session, "-INSERT", "B", P(0, 0), "1", Enter);
            Assert.StartsWith("Specify rotation angle", session.PromptText);

            // The pick is a point at the angle given in the user coordinate system.
            double a = (ucsTurn + Math.Atan2(y, x) * 180.0 / Math.PI) * Math.PI / 180.0;
            GeoPoint2 pick = P(100.0 * Math.Cos(a), 100.0 * Math.Sin(a));
            double dragged = TurnOf(session.Prompt.Drag.Transform(pick));
            Run(session, pick);

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            double expected = (ucsTurn + expectedDegrees) * Math.PI / 180.0;
            Assert.Equal(Math.Sin(expected), Math.Sin(insert.Rotation), 9);
            Assert.Equal(Math.Cos(expected), Math.Cos(insert.Rotation), 9);
            Assert.Equal(Math.Sin(insert.Rotation), Math.Sin(dragged), 9);
            Assert.Equal(Math.Cos(insert.Rotation), Math.Cos(dragged), 9);
        }

        // DRAGMODE 1 drags only where DRAG is typed, and there is no DRAG keyword: it drags nothing, as AutoCAD does without it.
        [Theory]
        [InlineData("0")]
        [InlineData("1")]
        public void TheRotationDrag_WithDragmodeZeroOrOne_IsNotCarried(string mode)
        {
            CadDocument document = WithBlock();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "SETVAR", "DRAGMODE", mode);
            Assert.False(session.DragsObjects);
            Run(session, "-INSERT", "B");

            Assert.StartsWith("Specify insertion point", session.PromptText);
            Assert.Null(session.Prompt.Drag);
        }

        [Fact]
        public void Dragmode_IsAVariable_ThatLispSetsAndReads_AndSetvarRefusesOutsideItsRange()
        {
            CadCommandSession session = Session(Blank());
            Assert.Equal("2", Run(session, "(getvar \"DRAGMODE\")").History.Last().Trim());
            Assert.Equal("0", Run(session, "(setvar \"DRAGMODE\" 0)").History.Last().Trim());
            Assert.Equal("0", Run(session, "(getvar \"DRAGMODE\")").History.Last().Trim());
            Assert.False(session.DragsObjects);

            Run(session, "SETVAR", "DRAGMODE", "3");
            Assert.Equal("Requires an integer between 0 and 2.", session.History.Last());
            Run(session, Esc);
            Run(session, "(setvar \"DRAGMODE\" 1)");
            Assert.False(session.DragsObjects);
            Run(session, "(setvar \"DRAGMODE\" 2)");
            Assert.True(session.DragsObjects);
        }

        // The start, the least and the greatest value of each variable, as AutoCAD 2021 gives them (accoreconsole and the window).
        public static IEnumerable<object[]> PreviewVariables() =>
            new[]
            {
                new object[] { "DRAGMODE", 2, 0, 2 },
                new object[] { "DRAGP1", 5000, 0, 32767 },
                new object[] { "DRAGP2", 10, 0, 32767 },
                new object[] { "SELECTIONEFFECT", 1, 0, 1 },
                new object[] { "SELECTIONAREA", 1, 0, 1 },
                new object[] { "SELECTIONAREAOPACITY", 25, 0, 100 },
                new object[] { "COMMANDPREVIEW", 1, 0, 1 },
                new object[] { "PREVIEWCREATIONTRANSPARENCY", 60, 0, 90 },
                new object[] { "DYNPIFORMAT", 0, 0, 1 },
                new object[] { "DYNPICOORDS", 0, 0, 1 },
                new object[] { "DYNPIVIS", 1, 0, 2 },
                new object[] { "DYNDIVIS", 1, 0, 2 },
                new object[] { "DYNDIGRIP", 31, 0, 31 },
                new object[] { "DYNTOOLTIPS", 1, 0, 1 },
                new object[] { "DYNINFOTIPS", 1, 0, 1 },
            };

        [Theory]
        [MemberData(nameof(PreviewVariables))]
        public void ThePreviewAndDynamicInputVariables_StartAsAutoCADStartsThem_AndRefuseAsItDoes(
            string name,
            int start,
            int least,
            int most
        )
        {
            CadCommandSession session = Session(Blank());
            CadSystemVariable variable = session.Registry.FindVariable(name);
            Assert.NotNull(variable);
            Assert.Equal(CadVariableStorage.App, variable.Storage);
            Assert.Equal(start.ToString(), Run(session, "(getvar \"" + name + "\")").History.Last().Trim());

            Assert.Equal(most.ToString(), Run(session, "(setvar \"" + name + "\" " + most + ")").History.Last().Trim());
            Assert.Equal(most.ToString(), Run(session, "(getvar \"" + name + "\")").History.Last().Trim());
            Run(session, "(setvar \"" + name + "\" " + least + ")");
            Assert.Equal(least.ToString(), Run(session, "(getvar \"" + name + "\")").History.Last().Trim());

            string refusal =
                most == least + 1
                    ? "Requires " + least + " or " + most + " only."
                    : "Requires an integer between " + least + " and " + most + ".";
            Run(session, "SETVAR", name, (most + 1).ToString());
            Assert.Equal(refusal, session.History.Last());
            Run(session, Esc);
        }

        [Fact]
        public void TheResultPreviews_OfOffsetFilletChamferAndBlend_AreLeftOut_WithCommandpreviewZero()
        {
            foreach (string mode in new[] { "1", "0" })
            {
                foreach (string command in new[] { "OFFSET", "FILLET", "CHAMFER", "BLEND" })
                {
                    CadDocument document = Blank();
                    CadCommandSession session = Session(document);
                    session.Tolerance = Tolerance.Default;
                    Run(session, "SETVAR", "COMMANDPREVIEW", mode);
                    Run(session, "LINE", P(0, 0), P(100, 0), Enter, "LINE", P(50, 20), P(50, 100), Enter);
                    string first = All<DxfLine>(document.ModelSpace)[0].Handle;

                    if (command == "OFFSET")
                    {
                        Run(session, "OFFSET", "10", new[] { first });
                        Assert.StartsWith("Specify point on side to offset", session.PromptText);
                    }
                    else
                    {
                        Run(session, command, new[] { first });
                        Assert.StartsWith("Select second", session.PromptText);
                    }

                    Assert.Equal(mode == "1", session.Prompt.Preview != null);
                    Run(session, Esc);
                }
            }
        }

        [Fact]
        public void PreviewEffect_IsNotAVariable_AsInAutoCAD2021()
        {
            CadCommandSession session = Session(Blank());
            Assert.Null(session.Registry.FindVariable("PREVIEWEFFECT"));
        }

        [Fact]
        public void TrimsPreview_IsLeftOut_WithCommandpreviewZero()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(-50, 0), P(100, 0), Enter, "LINE", P(0, -50), P(0, 100), Enter, "TRIM");
            Assert.NotNull(session.Prompt.Preview);
            Run(session, Esc);

            Run(session, "SETVAR", "COMMANDPREVIEW", "0", "TRIM");
            Assert.StartsWith("Select object to trim", session.PromptText);
            Assert.Null(session.Prompt.Preview);
            Run(session, Esc);

            // A preview of an object about to be made is not the result of a command: CIRCLE keeps its preview.
            Run(session, "CIRCLE", P(0, 0));
            Assert.NotNull(session.Prompt.Preview);
        }
    }
}
