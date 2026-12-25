using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// REFEDIT of a LEADER picked without its note: the note comes into the working set with it, as it does from an external
    /// reference, so that the leader saved back still points at it.
    /// </summary>
    public sealed class RefEditLeaderNoteTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheLeaderPickedAlone_KeepsItsNoteWhenTheEditIsClosed(bool save)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "leader.dxf");
            CadCommandSession session = Run(Session(document), "LEADER", "0,0", "5,5", Enter, "Note", Enter);
            Run(session, "BLOCK", "B", "0,0", "ALL", Enter);
            Run(session, "INSERT", "B", "0,0", "1", "1", "0");
            string insert = document.Database.ModelSpace.OfType<DxfBlockReference>().Single(i => !i.IsErased).Handle;
            DxfBlockTableRecord block = document.Database.BlockTable["B"];
            string leader = block.OfType<DxfLeader>().Single().Handle;

            Assert.True(document.OpenRefEdit(new[] { insert }, new[] { leader }).Succeeded);
            Assert.True(document.CloseRefEdit(save).Succeeded);

            DxfLeader kept = block.OfType<DxfLeader>().Single(l => !l.IsErased);
            DxfMText note = block.OfType<DxfMText>().Single(t => !t.IsErased);
            Assert.Equal(note.Handle, kept.Annotation?.Handle);
        }
    }
}
