using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The extended data of what the app writes holds each application once: AutoCAD 2021 refuses a DWG in which an object
    /// has two blocks of one application (ErrorStatus=53), as every hatch made round a picked point had of ACAD.
    /// </summary>
    public class HatchExtendedDataTests
    {
        private static CadDocument Circle()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "Drawing1.dwg");
            document.Database.ModelSpace.AppendEntity(
                new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 30)
            );
            return document;
        }

        private static List<string> Applications(DxfDBObject owner) =>
            owner.XData.Where(g => g.TypeCode == 1001).Select(g => g.Value).ToList();

        [Theory]
        [InlineData("-HATCH")]
        [InlineData("-HATCH", "P", "S")]
        [InlineData("-HATCH", "CO", "1", "3")]
        [InlineData("-HATCH", "P", "G", "S", "1", "2")]
        [InlineData("HATCH")]
        public void AHatchMadeRoundAPickedPoint_HoldsEachApplicationOfItsExtendedDataOnce(params string[] command)
        {
            CadDocument document = Circle();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, command.Cast<object>().ToArray());
            Run(session, P(50, 50), Enter);

            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            List<string> applications = Applications(hatch);
            Assert.Contains("ACAD", applications);
            Assert.Equal(applications.Distinct(StringComparer.OrdinalIgnoreCase), applications);
        }

        [Theory]
        [InlineData(".dwg")]
        [InlineData(".dxf")]
        public void AHatchSavedAndOpenedAgain_HoldsItsAcadDataOnce(string extension)
        {
            CadDocument document = Circle();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-HATCH", P(50, 50), Enter);

            string path = Path.Combine(Path.GetTempPath(), "ht1-" + Guid.NewGuid().ToString("N") + extension);

            try
            {
                document.SaveAs(path);
                CadDocument read = CadDocument.Open(path);

                DxfHatch hatch = Assert.Single(All<DxfHatch>(read.ModelSpace));
                Assert.Equal(new[] { "ACAD" }, Applications(hatch));
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>The drawing read again with extended data on every associativity network it has.</summary>
        private static CadDocument GiveTheNetworksData(CadDocument document, out int networks)
        {
            string text = document.Database.ToText().Replace("\r\n", "\n");
            networks = 0;

            // Every network is given the data: the space's own is the one a command lists its action in.
            for (int at = text.IndexOf("\n  0\nACDBASSOCNETWORK\n", StringComparison.Ordinal); at >= 0; networks++)
            {
                int end = text.IndexOf("\n  0\n", at + 5, StringComparison.Ordinal);
                text = text.Insert(end, "\n1001\nMYAPP\n1000\nKEEPME");
                at = text.IndexOf("\n  0\nACDBASSOCNETWORK\n", end, StringComparison.Ordinal);
            }

            Assert.True(networks > 0);
            return CadDocument.From(DxfDatabase.Parse(text), "network.dxf");
        }

        private static int Kept(CadDocument document) =>
            document.Database.ToText().Split(new[] { "KEEPME" }, StringSplitOptions.None).Length - 1;

        [Fact]
        public void AnArrayListedInANetworkWithExtendedData_LeavesThatDataOnce()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "CIRCLE", P(0, 0), "10");
            Run(session, "CIRCLE", P(40, 0), "10");
            Run(session, "CENTERMARK", P(10, 0), Enter);
            CadDocument read = GiveTheNetworksData(document, out int networks);
            CadCommandSession again = Session(read);
            again.Tolerance = Tolerance.Default;

            string circle = All<DxfCircle>(read.ModelSpace)[0].Handle;
            Run(again, "ARRAYRECT", new[] { circle }, Enter, Enter);

            Assert.Equal(networks, Kept(read));
        }

        [Fact]
        public void AConstraintTakenOutOfANetworkWithExtendedData_LeavesThatDataOnce()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(100, 10), Enter);
            Run(session, "GCHORIZONTAL", P(50, 5));
            Assert.Contains("ACDBASSOC2DCONSTRAINTGROUP\n  5", document.Database.ToText().Replace("\r\n", "\n"));
            CadDocument read = GiveTheNetworksData(document, out int networks);
            CadCommandSession again = Session(read);
            again.Tolerance = Tolerance.Default;

            Run(again, "DELCONSTRAINT", new[] { Assert.Single(All<DxfLine>(read.ModelSpace)).Handle }, Enter);

            Assert.DoesNotContain("ACDBASSOC2DCONSTRAINTGROUP\n  5", read.Database.ToText().Replace("\r\n", "\n"));
            Assert.Equal(networks, Kept(read));
        }
    }
}
