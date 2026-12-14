using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXPLODE and XPLODE of an external reference, worded as AutoCAD 2021's console words them (2026-12-14, an xref attached
    /// at 0,0): EXPLODE says "1 was an external reference." right at Select objects and "None found." at Enter; XPLODE counts
    /// it invalid ("1 objects found. 1 invalid.") and ends without asking for an option.
    /// </summary>
    public sealed class ExplodeXrefTests
    {
        private static CadDocument Drawing(out DxfBlockReference xref)
        {
            var database = new DxfDatabase("AC1027");
            xref = new DxfBlockReference(new GeoPoint3(0, 0, 0), database.AttachXref(".\\grid.dxf", "grid"));
            database.ModelSpace.AppendEntity(xref);
            return CadDocument.From(database, "explode-xref.dxf");
        }

        [Fact]
        public void ExplodeOfAnExternalReference_SaysItWasOne_AndNoneFoundAtEnter()
        {
            CadDocument document = Drawing(out DxfBlockReference xref);
            CadCommandSession session = Session(document);

            Run(session, "EXPLODE", new[] { xref.Handle });

            Assert.Contains("1 was an external reference.", session.History);
            Assert.DoesNotContain("1 was not able to be exploded.", session.History);
            Run(session, Enter);
            Assert.Equal("None found.", session.History[session.History.Count - 1]);
            Assert.NotNull(document.FindEntity(xref.Handle));
        }

        [Fact]
        public void ExplodeOfAnExternalReferenceSelectedBeforehand_SaysItWasOne()
        {
            CadDocument document = Drawing(out DxfBlockReference xref);
            document.Selection.Set(new[] { xref.Handle });
            CadCommandSession session = Session(document);

            Run(session, "EXPLODE");

            Assert.Contains("1 was an external reference.", session.History);
            Assert.DoesNotContain("1 was not able to be exploded.", session.History);
        }

        [Fact]
        public void XplodeOfAnExternalReference_CountsItInvalid_AndAsksNothingMore()
        {
            CadDocument document = Drawing(out DxfBlockReference xref);
            CadCommandSession session = Session(document);

            Run(session, "XPLODE", new[] { xref.Handle }, Enter);

            Assert.Contains("1 objects found. 1 invalid.", session.History);
            Assert.False(session.IsRunning);
        }
    }
}
