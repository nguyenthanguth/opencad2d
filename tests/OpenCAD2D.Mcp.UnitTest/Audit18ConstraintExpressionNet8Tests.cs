using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// Regression test on .NET 8 for audit18 #103: overflowing numeric literals like 1e309 must be rejected
    /// instead of evaluating 1 / 1e309 to 0.0.
    /// </summary>
    public class Audit18ConstraintExpressionNet8Tests
    {
        [Fact]
        public void Parameters_OverflowingLiteralInDivision_IsRejectedOnNet8()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "net8expr.dxf");
            var session = new CadCommandSession(doc);

            session.Feed("-PARAMETERS");
            session.Feed("New");
            session.Feed("p1");
            session.Feed("1/1e309");

            CadParameterRow[] rows = CadParameters.Rows(doc).ToArray();
            Assert.DoesNotContain(rows, r => string.Equals(r.Name, "p1", StringComparison.OrdinalIgnoreCase));
        }
    }
}
