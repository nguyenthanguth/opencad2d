using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entdel</c> twice of a LEADER with a note, as AutoCAD 2021 (accoreconsole): the leader is back with its link to the
    /// note that stands, and no second note is made.
    /// </summary>
    public sealed class LispEntdelLeaderTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        public void ASecondEntdel_BringsTheLeaderBackAloneOnItsNote()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "leader.dxf");
            CadCommandSession session = Run(Session(document), "LEADER", "0,0", "5,5", Enter, "Note", Enter);
            string note = document.Database.ModelSpace.OfType<DxfMText>().Single().Handle;

            session.Feed("(setq l (ssname (ssget \"_X\" '((0 . \"LEADER\"))) 0))");
            session.Feed("(progn (entdel l) (entdel l) (princ))");

            DxfMText only = document.Database.ModelSpace.OfType<DxfMText>().Single(t => !t.IsErased);
            DxfLeader leader = document.Database.ModelSpace.OfType<DxfLeader>().Single(l => !l.IsErased);
            Assert.Equal(note, only.Handle);
            Assert.Equal(note, leader.Annotation?.Handle);
            Assert.Equal(DxfAnnotationType.MText, leader.AnnoType);
        }
    }
}
