using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A dynamic INSERT drawn otherwise than its values give, of a block with a HATCH, is not reshaped by the library: whoever
    /// sets it is told why, and the drawing and its undo steps stay as they were.
    /// </summary>
    public class DrawnOffInsertRefusalTests
    {
        private const string Why = "is drawn otherwise than its values give";

        private static CadDocument Scene(out DxfBlockReference insert, out DxfLine drawn)
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "OC_PANEL", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            var edge = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0));
            block.AppendEntity(edge);
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(20, 0), new GeoPoint2(20, 20), new GeoPoint2(0, 20) },
                new[] { 0.0, 0.0, 0.0, 0.0 }
            );
            block.AppendEntity(hatch);
            DxfBlockLinearParameter width = block.AddLinearParameter(
                "Width",
                "Overall width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                DxfBlockParameterValueSet.List(new[] { 100.0, 150, 200 })
            );
            block.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 60), new DxfEntity[] { edge });
            var made = new DxfBlockReference(new GeoPoint3(1000, 500, 0), block);
            db.ModelSpace.AppendEntity(made);
            CadDocument document = CadDocument.From(db, "panel.dxf");
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { made.Handle }, "Width", "200").Succeeded);
            insert = (DxfBlockReference)document.FindEntity(made.Handle);

            // The block drawn is moved off what the values give, and saved so: the library tells only a block as a file holds it.
            DxfLine line = db.BlockTable[insert.Name].OfType<DxfLine>().Single();
            line.StartPoint = new GeoPoint3(130, 0, 0);
            line.EndPoint = new GeoPoint3(130, 50, 0);
            string path = Path.Combine(Path.GetTempPath(), "drawnoff-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                document.SaveAs(path, "AC1032", null);
                document = CadDocument.Open(path);
            }
            finally
            {
                File.Delete(path);
            }

            insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            drawn = document.Database.BlockTable[insert.Name].OfType<DxfLine>().Single();
            return document;
        }

        private static void Untouched(CadDocument document, DxfBlockReference insert, DxfLine drawn, CadUndoStep step)
        {
            Assert.Same(step, document.NextUndo);
            Assert.Equal(130.0, drawn.StartPoint.X, 6);
            Assert.Equal(
                200.0,
                (double)
                    ((DxfBlockReference)document.FindEntity(insert.Handle))
                        .DynamicBlockReferencePropertyCollection.First(p => p.PropertyName == "Width")
                        .Value,
                6
            );
        }

        [Fact]
        public void Properties_SaysWhy_AndMakesNoStep()
        {
            CadDocument document = Scene(out DxfBlockReference insert, out DxfLine drawn);
            CadUndoStep step = document.NextUndo;

            CadEditResult result = CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "Width", "150");

            Assert.False(result.Succeeded);
            Assert.Contains(Why, result.Message);
            Untouched(document, insert, drawn, step);
        }

        [Fact]
        public void AGripDrag_SaysWhy_AndMakesNoStep()
        {
            CadDocument document = Scene(out DxfBlockReference insert, out DxfLine drawn);
            CadUndoStep step = document.NextUndo;
            CadGrip grip = CadGrips.Of(insert).First(g => g.Custom != null && g.Custom.PropertyNames.Contains("Width"));

            CadEditResult result = CadDynamicBlocks.Drag(document, insert.Handle, grip, P(1150, 500));

            Assert.False(result.Succeeded);
            Assert.Contains(Why, result.Message);
            Untouched(document, insert, drawn, step);
        }

        [Fact]
        public void Lisp_SaysWhy_AndLeavesTheDrawing()
        {
            CadDocument document = Scene(out DxfBlockReference insert, out DxfLine drawn);
            CadCommandSession session = Session(document);
            CadUndoStep step = document.NextUndo;
            session.Feed("(vl-load-com)");

            string said = LispEntityTests.Value(
                session,
                "(vla-put-value (car (vlax-safearray->list (vlax-variant-value (vla-getdynamicblockproperties "
                    + "(vlax-ename->vla-object (handent \""
                    + insert.Handle
                    + "\")))))) (vlax-make-variant 150.0 vlax-vbDouble))"
            );

            Assert.Contains(Why, said);

            // AutoLISP keeps a step of its form, with nothing done in it: U leaves the drawing as it is.
            if (document.NextUndo != step)
            {
                Run(session, "U");
            }

            drawn = document.Database.BlockTable[insert.Name].OfType<DxfLine>().Single();
            Untouched(document, insert, drawn, document.NextUndo);
        }

        [Fact]
        public void AProgramsEdit_SaysWhy_AndMakesNoStep()
        {
            CadDocument document = Scene(out DxfBlockReference insert, out DxfLine drawn);
            CadUndoStep step = document.NextUndo;

            Exception refused = Assert.ThrowsAny<Exception>(() =>
                CadMake.Run(
                    document,
                    "set_dynamic_property",
                    new CadMakeArgs().Set("handles", new[] { insert.Handle }).Set("name", "Width").Set("value", "150")
                )
            );

            Assert.Contains(Why, refused.Message);
            Untouched(document, insert, drawn, step);
        }
    }
}
