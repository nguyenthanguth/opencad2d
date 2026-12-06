using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit40 row 7: WIPEOUTFRAME reads AcDbVariableDictionary first (as AutoCAD 2021 writes it),
    /// falls back to ACAD_WIPEOUT_VARS when absent, and writing keeps both in step through save/reopen and undo.
    /// </summary>
    public sealed class PlotAudit40WipeoutTests
    {
        private static CadDocument DrawingWithWipeout()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "WIPEOUT", P(0, 0), P(100, 0), P(100, 50), P(0, 50), "C");
            return doc;
        }

        /// <summary>Inserts an AutoCAD 2021 AcDbVariableDictionary entry for WIPEOUTFRAME into DXF text.</summary>
        private static string WithAutoCadWipeoutFrameDictVar(string dxfText, string value)
        {
            string text = dxfText.Replace("\r\n", "\n");
            string classes = "  0\nSECTION\n  2\nCLASSES\n";
            Assert.Contains(classes, text);

            if (!text.Contains("DICTIONARYVAR"))
            {
                text = text.Replace(
                    classes,
                    classes
                        + "  0\nCLASS\n  1\nDICTIONARYVAR\n  2\nAcDbDictionaryVar\n  3\nObjectDBX Classes\n"
                        + " 90\n0\n 91\n1\n280\n0\n281\n0\n"
                );
            }

            const string dictHandle = "F101";
            const string varHandle = "F102";
            const string newSeed = "F110";

            int seedIndex = text.IndexOf("$HANDSEED\n  5\n", StringComparison.Ordinal);
            Assert.True(seedIndex >= 0);
            int seedStart = seedIndex + "$HANDSEED\n  5\n".Length;
            int seedEnd = text.IndexOf('\n', seedStart);
            text = text.Substring(0, seedStart) + newSeed + text.Substring(seedEnd);

            int objectsStart = text.IndexOf("  0\nSECTION\n  2\nOBJECTS\n", StringComparison.Ordinal);
            Assert.True(objectsStart >= 0);
            int rootTag = text.IndexOf("  0\nDICTIONARY\n  5\n", objectsStart, StringComparison.Ordinal);
            Assert.True(rootTag >= 0);
            int rootStart = rootTag + "  0\nDICTIONARY\n  5\n".Length;
            int rootEnd = text.IndexOf('\n', rootStart);
            string rootHandle = text.Substring(rootStart, rootEnd - rootStart).Trim();
            int afterRoot = text.IndexOf("\n  0\n", rootEnd, StringComparison.Ordinal);
            Assert.True(afterRoot >= 0);
            text =
                text.Substring(0, afterRoot)
                + "\n  3\nAcDbVariableDictionary\n350\n"
                + dictHandle
                + text.Substring(afterRoot);

            int objectsEnd = text.IndexOf("  0\nENDSEC\n", objectsStart, StringComparison.Ordinal);
            Assert.True(objectsEnd >= 0);
            string added =
                "  0\nDICTIONARY\n  5\n"
                + dictHandle
                + "\n102\n{ACAD_REACTORS\n330\n"
                + rootHandle
                + "\n102\n}\n330\n"
                + rootHandle
                + "\n100\nAcDbDictionary\n281\n1\n"
                + "  3\nWIPEOUTFRAME\n350\n"
                + varHandle
                + "\n"
                + "  0\nDICTIONARYVAR\n  5\n"
                + varHandle
                + "\n102\n{ACAD_REACTORS\n330\n"
                + dictHandle
                + "\n102\n}\n330\n"
                + dictHandle
                + "\n100\nDictionaryVariables\n280\n0\n  1\n"
                + value
                + "\n";
            return text.Insert(objectsEnd, added);
        }

        private static string ReadDictVar(DxfDatabase db, string name)
        {
            DxfDBDictionary named = db.NamedObjectsDictionary;

            if (named == null || !named.Contains("AcDbVariableDictionary"))
            {
                return null;
            }

            if (!(named["AcDbVariableDictionary"] is DxfDBDictionary vars) || !vars.Contains(name))
            {
                return null;
            }

            string handle = vars[name]?.Handle;

            if (string.IsNullOrEmpty(handle))
            {
                return null;
            }

            string text = db.ToText().Replace("\r\n", "\n");
            string tag = "  0\nDICTIONARYVAR\n  5\n" + handle + "\n";
            int at = text.IndexOf(tag, StringComparison.Ordinal);

            if (at < 0)
            {
                return null;
            }

            int next = text.IndexOf("\n  0\n", at + tag.Length, StringComparison.Ordinal);
            string block = next > at ? text.Substring(at, next - at) : text.Substring(at);
            int valTag = block.IndexOf("\n  1\n", StringComparison.Ordinal);

            if (valTag < 0)
            {
                return null;
            }

            int valStart = valTag + "\n  1\n".Length;
            int valEnd = block.IndexOf('\n', valStart);
            return (
                valEnd > valStart ? block.Substring(valStart, valEnd - valStart) : block.Substring(valStart)
            ).Trim();
        }

        [Fact]
        public void Row7_AutoCadDxfWithAcDbVariableDictionaryWipeoutFrame2_AndWipeoutVars1_DoesNotPlotFrame()
        {
            CadDocument doc = DrawingWithWipeout();

            // Simulate AutoCAD 2021 after WIPEOUTFRAME 2: ACAD_WIPEOUT_VARS keeps group 70 = 1 (ShowFrames = true),
            // while AcDbVariableDictionary["WIPEOUTFRAME"] holds "2".
            DxfWipeoutVariables.GetWipeoutVariables(doc.Database).ShowFrames = true;
            string dxfText = WithAutoCadWipeoutFrameDictVar(doc.Database.ToText(), "2");

            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(dxfText), "acad-wf2.dxf");
            CadCommandSession session = Session(reopened);

            Assert.Equal(2, CadCommands.WipeoutFrameOf(session));

            DisplayList2 list = reopened.GetDisplay(reopened.ModelSpace);
            DisplayPolyline2 frame = Assert.Single(list.Items.OfType<DisplayPolyline2>());
            Assert.True(
                frame.IsNotPlotted,
                "Wipeout frame must be marked IsNotPlotted when AcDbVariableDictionary WIPEOUTFRAME=2."
            );
            Assert.True(CadProperties.FramesShown(reopened.Database));
        }

        [Fact]
        public void Row7_AcDbVariableDictionaryWipeoutFrame0_OverridesWipeoutVars1()
        {
            CadDocument doc = DrawingWithWipeout();
            DxfWipeoutVariables.GetWipeoutVariables(doc.Database).ShowFrames = true;
            string dxfText = WithAutoCadWipeoutFrameDictVar(doc.Database.ToText(), "0");

            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(dxfText), "acad-wf0.dxf");

            Assert.Equal(0, CadCommands.WipeoutFrameOf(Session(reopened)));
            Assert.False(CadProperties.FramesShown(reopened.Database));
            Assert.Empty(reopened.GetDisplay(reopened.ModelSpace).Items.OfType<DisplayPolyline2>());
        }

        [Fact]
        public void Row7_WritingWipeoutFrame_KeepsAcDbVariableDictionaryAndWipeoutVarsInStep_ThroughSaveAndUndo()
        {
            CadDocument doc = DrawingWithWipeout();
            CadCommandSession session = Session(doc);

            Run(session, "WIPEOUTFRAME", "2");
            Assert.Equal("2", ReadDictVar(doc.Database, "WIPEOUTFRAME"));
            Assert.True(DxfWipeoutVariables.GetWipeoutVariables(doc.Database).ShowFrames);
            DisplayPolyline2 frame2 = Assert.Single(doc.GetDisplay(doc.ModelSpace).Items.OfType<DisplayPolyline2>());
            Assert.True(frame2.IsNotPlotted);

            // Round-trip through DXF text keeps WIPEOUTFRAME = 2 without needing session memory.
            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(doc.Database.ToText()), "wf2-roundtrip.dxf");
            Assert.Equal("2", ReadDictVar(reopened.Database, "WIPEOUTFRAME"));
            Assert.Equal(2, CadCommands.WipeoutFrameOf(Session(reopened)));
            Assert.True(
                Assert.Single(reopened.GetDisplay(reopened.ModelSpace).Items.OfType<DisplayPolyline2>()).IsNotPlotted
            );

            // Setting to 0 updates both.
            Run(session, "WIPEOUTFRAME", "0");
            Assert.Equal("0", ReadDictVar(doc.Database, "WIPEOUTFRAME"));
            Assert.False(DxfWipeoutVariables.GetWipeoutVariables(doc.Database).ShowFrames);
            Assert.Empty(doc.GetDisplay(doc.ModelSpace).Items.OfType<DisplayPolyline2>());

            // Undo restores 2 in both.
            Assert.True(doc.Undo());
            Assert.Equal("2", ReadDictVar(doc.Database, "WIPEOUTFRAME"));
            Assert.True(DxfWipeoutVariables.GetWipeoutVariables(doc.Database).ShowFrames);
            Assert.Equal(2, CadCommands.WipeoutFrameOf(session));
            Assert.True(Assert.Single(doc.GetDisplay(doc.ModelSpace).Items.OfType<DisplayPolyline2>()).IsNotPlotted);
        }
    }
}
