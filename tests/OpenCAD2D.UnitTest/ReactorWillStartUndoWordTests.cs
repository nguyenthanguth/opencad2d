using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a commandWillStart reactor draws is in the step of the command it starts, worded by the command: after it, U of
    /// AutoCAD 2021 writes LINE and takes back the reactor's line with the command's.
    /// </summary>
    public sealed class ReactorWillStartUndoWordTests
    {
        [Fact]
        public void UAfterACommandWhoseReactorDrew_WritesTheCommand()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "reactor.dxf");
            CadCommandSession session = Session(document);
            Run(
                session,
                "(vl-load-com)",
                "(defun cb (r a) (entmake (list (cons 0 \"LINE\") (list 10 0.0 5.0 0.0) (list 11 10.0 5.0 0.0))))",
                "(setq rr (vlr-command-reactor nil '((:vlr-commandWillStart . cb))))"
            );
            Run(session, "LINE", "0,2", "10,2", Enter);
            Run(session, "(vlr-remove-all)");
            Assert.Equal(2, document.ModelSpace.Block.OfType<DxfLine>().Count(l => !l.IsErased));

            Run(session, "U");

            Assert.DoesNotContain(document.ModelSpace.Block.OfType<DxfLine>(), l => !l.IsErased);
            Assert.Equal("LINE", session.History.Last(l => l.Length > 0 && !l.StartsWith("Command:")).Trim());
        }
    }
}
