using System;
using System.Collections.Generic;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A copy written by MCP's save_as or by Remote is told to the save events as a save is.</summary>
    public sealed class SaveCopyEventsTests
    {
        [Fact]
        public void ToldAsCopy_TellsTheReactorsAndTheHandlers_AndLeavesTheDrawingAsItWas()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "(vl-load-com)");
            Run(session, "(defun b (r a) (setq lg (cons (list \"begin\" (car a)) lg)))");
            Run(session, "(defun c (r a) (setq lg (cons (list \"complete\" (car a)) lg)))");
            Run(session, "(vlr-dwg-reactor nil '((:vlr-beginSave . b) (:vlr-saveComplete . c)))");
            var told = new List<string>();
            document.BeginSave += (s, e) => told.Add("begin " + e.FileName);
            document.SaveComplete += (s, e) => told.Add("complete " + e.FileName);
            string path = Path.Combine(Path.GetTempPath(), "copy-" + Guid.NewGuid().ToString("N") + ".dxf");

            int written = document.ToldAsCopy(path, () => 7);

            Assert.Equal(7, written);
            Assert.Equal(new[] { "begin " + path, "complete " + path }, told);
            Run(session, "(length lg)");
            Assert.Equal("2", session.History[session.History.Count - 1]);
            Assert.True(document.IsModified);
        }

        [Fact]
        public void ToldAsCopy_ThatFails_TellsAbortSave()
        {
            CadDocument document = Blank();
            int aborted = 0;
            document.AbortSave += (s, e) => aborted++;

            Assert.Throws<IOException>(() => document.ToldAsCopy<int>("x.dxf", () => throw new IOException("no disk")));
            Assert.Equal(1, aborted);
        }
    }
}
