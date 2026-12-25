using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TCIRCLE, the Express Tools command: its boxes and shapes against AutoCAD 2021's console, texts of Arial 5 high and an
    /// offset factor of 0.35 (its acettxt.lsp run there). Ink of TrueType letters agrees within 0.15.
    /// </summary>
    public class TCircleTests
    {
        private const double Near15 = 0.15;

        private static CadDocument Arial(out DxfDBText hello, out DxfDBText turned, out DxfMText lines)
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "AR", FileName = "arial.ttf" });
            var a = new DxfDBText
            {
                TextString = "Hello gyp",
                Position = new GeoPoint3(10, 20, 0),
                Height = 5.0,
                TextStyleName = "AR",
            };
            var b = new DxfDBText
            {
                TextString = "AB",
                Position = new GeoPoint3(100, 20, 0),
                Height = 5.0,
                Rotation = Math.PI / 6.0,
                TextStyleName = "AR",
            };
            var m = new DxfMText
            {
                Contents = @"two\Plines here",
                Location = new GeoPoint3(200, 20, 0),
                TextHeight = 5.0,
                Width = 100.0,
                Attachment = DxfAttachmentPoint.MiddleCenter,
                TextStyleName = "AR",
            };
            CadEditResult drawn = document.ApplyEdit("draw", null, s =>
            {
                s.Append(document.ModelSpace, a);
                s.Append(document.ModelSpace, b);
                s.Append(document.ModelSpace, m);
            });
            Assert.True(drawn.Succeeded, drawn.Message);
            hello = a;
            turned = b;
            lines = m;
            return document;
        }

        private static List<DxfCircle> Circles(CadDocument document) => All<DxfCircle>(document.ModelSpace);

        private static List<DxfPolyline> Outlines(CadDocument document) => All<DxfPolyline>(document.ModelSpace);

        private static void AssertAt(double x, double y, GeoPoint2 at)
        {
            Assert.InRange(at.X, x - Near15, x + Near15);
            Assert.InRange(at.Y, y - Near15, y + Near15);
        }

        private static GeoPoint2 Corner(DxfPolyline outline, int at) => outline.GetPoint2dAt(at);

        [Fact]
        public void TCircle_VariableCirclesRoundEachText_ThroughTheCornersOfItsBox()
        {
            CadDocument document = Arial(out DxfDBText hello, out DxfDBText turned, out DxfMText lines);
            CadCommandSession session = Session(document);

            Run(session, "TCIRCLE", new[] { hello.Handle, turned.Handle, lines.Handle }, Enter);
            Assert.Equal("Enter distance offset factor <0.3500>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enclose text with [Circles/Slots/Rectangles] <Circles>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal(
                "Create circles of constant or variable size [Constant/Variable] <Variable>:",
                session.PromptText
            );
            Run(session, Enter);

            List<DxfCircle> made = Circles(document);
            Assert.Equal(3, made.Count);
            Assert.Contains("3 Circles created.", session.History);
            AssertAt(24.6999, 21.765, new GeoPoint2(made[0].Center.X, made[0].Center.Y));
            Assert.InRange(made[0].Radius, 16.6541 - Near15, 16.6541 + Near15);
            AssertAt(102.619, 24.399, new GeoPoint2(made[1].Center.X, made[1].Center.Y));
            Assert.InRange(made[1].Radius, 7.54007 - Near15, 7.54007 + Near15);
            AssertAt(200.0, 20.0, new GeoPoint2(made[2].Center.X, made[2].Center.Y));
            Assert.InRange(made[2].Radius, 18.5635 - Near15, 18.5635 + Near15);
            AssertReopens(document);
        }

        [Fact]
        public void TCircle_SlotsHaveHalfCirclesAtTheSides_AndRunFromAutoLisp()
        {
            CadDocument document = Arial(out DxfDBText hello, out _, out _);

            Run(Session(document), "(command \"TCIRCLE\" (ssget \"X\") \"\" \"0.35\" \"Slots\" \"Variable\")");

            List<DxfPolyline> made = Outlines(document);
            Assert.Equal(3, made.Count);
            DxfPolyline slot = made[0];
            Assert.True(slot.Closed);
            AssertAt(8.80935, 16.78, Corner(slot, 0));
            AssertAt(8.80935, 26.75, Corner(slot, 1));
            AssertAt(40.5904, 26.75, Corner(slot, 2));
            AssertAt(40.5904, 16.78, Corner(slot, 3));
            Assert.Equal(new[] { -1.0, 0.0, -1.0, 0.0 }, Enumerable.Range(0, 4).Select(slot.GetBulgeAt));
            Assert.Equal(hello.Position.Z, slot.Elevation);
        }

        [Fact]
        public void TCircle_ConstantRectanglesTakeTheLargestWidthAndHeight()
        {
            CadDocument document = Arial(out DxfDBText hello, out DxfDBText turned, out DxfMText lines);
            CadCommandSession session = Session(document);

            Run(session, "TCIRCLE", new[] { hello.Handle, turned.Handle, lines.Handle }, Enter, Enter, "R", "C");
            Assert.Equal("Maintain constant rectangle [Width/Height/Both] <Both>:", session.PromptText);
            Run(session, Enter);

            List<DxfPolyline> made = Outlines(document);
            Assert.Equal(3, made.Count);
            // 33.05 by 16.915: the MTEXT's, the largest of the three.
            foreach (DxfPolyline rectangle in made)
            {
                Assert.InRange((Corner(rectangle, 3) - Corner(rectangle, 0)).Length, 33.05 - Near15, 33.05 + Near15);
                Assert.InRange((Corner(rectangle, 1) - Corner(rectangle, 0)).Length, 16.915 - Near15, 16.915 + Near15);
            }

            Assert.Contains("3 Rectangles created.", session.History);
        }

        [Fact]
        public void TCircle_IsOneUndoStep_KeepsItsAnswers_AndRefusesAZeroFactor()
        {
            CadDocument document = Arial(out DxfDBText hello, out DxfDBText turned, out _);
            CadCommandSession session = Session(document);

            Run(session, "TCIRCLE", new[] { hello.Handle, turned.Handle }, Enter, "0");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Run(session, "1", "Slots", "Constant", "Width");
            Assert.Equal(2, Outlines(document).Count);
            document.Undo();
            Assert.Empty(Outlines(document));

            Run(session, "TCIRCLE", new[] { hello.Handle }, Enter);
            Assert.Equal("Enter distance offset factor <1.0000>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enclose text with [Circles/Slots/Rectangles] <Slots>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void TCircle_LeavesLockedLayersAndSaysWhereThereIsNothing()
        {
            CadDocument document = Arial(out DxfDBText hello, out _, out _);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L" });
            document.ApplyEdit("lock", null, s =>
            {
                hello.Layer = "L";
                s.Database.LayerTable["L"].IsLocked = true;
            });
            CadCommandSession session = Session(document);

            Run(session, "TCIRCLE", new[] { hello.Handle }, Enter);

            Assert.Contains("No valid objects selected.", session.History);
            Assert.Empty(Circles(document));
        }
    }
}
