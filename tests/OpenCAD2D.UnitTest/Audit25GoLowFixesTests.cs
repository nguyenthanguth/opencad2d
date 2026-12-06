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
    public class Audit25GoLowFixesTests
    {
        private sealed class RefuseEraseGate : ICadEditGate
        {
            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
            {
                if (record.Kind == CadEditRecordKind.Erased)
                {
                    reason = "Refused";
                    return false;
                }

                reason = null;
                return true;
            }
        }

        [Fact]
        public void Row115_Trim_EraseRefusedByGate_DoesNotPushEmptyUndoMark()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(20, 0), Enter);
            Run(session, "LINE", P(10, -5), P(10, 5), Enter);
            Run(session, "LINE", P(50, 0), P(60, 0), Enter);
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace).ToList();

            // Block erases via EditGate, then inside TRIM: first trim line 0 (valid), then try Quick-erase line 2 (refused),
            // then Undo once -> must undo the trim of line 0 (not consume an empty mark from the refused erase)!
            document.EditGate = new RefuseEraseGate();
            Run(session, "TRIM", P(15, 0), P(55, 0), "U", Enter);

            DxfLine first = (DxfLine)document.FindEntity(lines[0].Handle);
            Assert.Equal(20.0, first.EndPoint.X, 6);
        }

        [Fact]
        public void Row118_HatcheditEsc_GradientBadName_HatchBoundariesNoOp_AndMultiplePrefixed()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(10, 10));
            DxfPolyline rect = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Run(session, "-HATCH", "P", "SOLID", "S", new[] { rect.Handle }, Enter, Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));

            // Part 1: HATCHEDIT escaped while open must clear HatchBeingEdited.
            Run(session, "HATCHEDIT", new[] { hatch.Handle }, Esc);
            Assert.Null(document.HatchBeingEdited);

            // Part 2: -HATCH Properties -> Gradient -> unknown name must reprompt gradient name, not advance to angle.
            Run(session, "-HATCH", "P", "G", "NOT_A_GRADIENT", "GR_SPHER", "0", "Y", Esc);
            Assert.Equal("GR_SPHER", document.HatchSettings.GradientName);

            // Part 3: -HATCHEDIT separate Hatches on a single-area hatch must NOT create an empty undo step / IsModified.
            var cleanDb = DxfDatabase.Parse(document.Database.ToText());
            CadDocument clean = CadDocument.From(cleanDb, "hatch-noop.dxf");
            CadCommandSession cleanSession = Session(clean);
            DxfHatch cleanHatch = Assert.Single(All<DxfHatch>(clean.ModelSpace));
            Run(cleanSession, "-HATCHEDIT", new[] { cleanHatch.Handle }, Enter, "H");
            Assert.False(clean.CanUndo);
            Assert.False(clean.IsModified);

            // Part 4: MULTIPLE must accept _CIRCLE prefix and AutoLISP c: commands.
            Run(session, "MULTIPLE", "_CIRCLE", P(0, 0), "5", P(20, 0), "5", Esc);
            Assert.Equal(2, All<DxfCircle>(document.ModelSpace).Count());

            Run(session, "(defun c:mytestcmd () (princ \"OK\"))");
            Run(session, "MULTIPLE", "mytestcmd", Esc);
            Assert.DoesNotContain(session.History, h => h.Contains("Unknown command \"mytestcmd\""));
        }

        [Fact]
        public void Row120_Layiso_SetCurrentRefused_DoesNotTurnOffCurrentLayer()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "M", "A", "S", "0", Enter);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            DxfLine onZero = Assert.Single(All<DxfLine>(document.ModelSpace));
            Run(session, "-LAYER", "S", "A", Enter);
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            DxfLine onA = All<DxfLine>(document.ModelSpace).First(l => l.Handle != onZero.Handle);
            // Make layer "0" current, freeze "A" so SetCurrent("A") refuses, then isolate onA -> "0" must NOT be turned off if it stayed current?
            // Actually freeze "A" makes onA unselectable unless passed by handle; verify LAYISO checks SetCurrent result cleanly.
            Run(session, "-LAYER", "S", "0", "F", "A", Enter);
            Run(session, "LAYISO", new[] { onA.Handle }, Enter);
            Assert.False(document.Database.LayerTable["0"].IsOff);
        }
    }
}
