using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A constraint of direction on an ellipse as AutoCAD 2021 writes it (accoreconsole): it ties a helper line on the major
    /// axis, held to the ellipse by a dependency of its own and two help parameters, and no constraint ties the ellipse's node
    /// itself, which AutoCAD drops the whole network for.
    /// </summary>
    public class ConstraintOnEllipseAxisTests
    {
        private static CadDocument Horizontal(out DxfEllipse ellipse)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "ELLIPSE", "Center", P(0, 0), P(10, 2), "5");
            Run(session, "GCHORIZONTAL", P(10, 2));
            ellipse = All<DxfEllipse>(document.ModelSpace).Single();
            return document;
        }

        private static CadConstraintSet SetOf(CadDocument document) =>
            CadConstraintStore.Read(document.Database, document.ModelSpace.Block, document.FindEntity);

        // The values of a DXF's groups in the order of the file, each trimmed.
        private static List<string> Values(string dxf) =>
            dxf.Split('\n').Where((_, i) => i % 2 == 1).Select(v => v.Trim()).ToList();

        [Fact]
        public void TheConstraintTiesALineOnTheMajorAxis_AndIsReadAsOneOfTheEllipse()
        {
            CadDocument document = Horizontal(out DxfEllipse ellipse);

            List<string> values = Values(document.Database.ToText());

            int subent = values.IndexOf("AcDbAssocSimplePersSubentId");
            Assert.True(subent > 0);
            Assert.Equal(new[] { "1", "6", "-90", "0", "0" }, values.Skip(subent + 1).Take(5));
            Assert.Contains("AcConstrainedBoundedLine", values);
            Assert.Equal(2, values.Count(v => v == "AcHelpParameter"));
            CadConstraintSet set = SetOf(document);
            Assert.Null(set.Unread);
            Assert.Equal(ellipse.Handle, Assert.Single(set.Geometric).Refs.Single().Handle);
            Assert.Equal(ellipse.Center.X, set.Cached[ellipse.Handle][0], 6);
            Assert.Equal(ellipse.RadiusRatio, set.Cached[ellipse.Handle][4], 6);
        }

        [Theory]
        [InlineData("dxf")]
        [InlineData("dwg")]
        public void ASavedDrawing_IsReadWithTheConstraint(string kind)
        {
            CadDocument document = Horizontal(out _);
            string path = Path.GetTempFileName() + "." + kind;

            try
            {
                if (kind == "dwg")
                {
                    DwgWriter.Write(document.Database, path);
                }
                else
                {
                    document.Database.Save(path, "AC1024");
                }

                CadConstraintSet set = SetOf(CadDocument.Open(path));

                Assert.Null(set.Unread);
                Assert.Equal("Horizontal", Assert.Single(set.Geometric).Label);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ALineOnTheMinorAxis_IsLeftUnread_NotTakenForTheMajorOne()
        {
            CadDocument document = Horizontal(out _);
            string[] lines = document.Database.ToText().Split('\n');
            int subent = System.Array.FindIndex(lines, l => l.Trim() == "AcDbAssocSimplePersSubentId");
            Assert.Equal("-90", lines[subent + 6].Trim());
            lines[subent + 6] = "-91";

            CadConstraintSet set = SetOf(CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)), "minor.dxf"));

            Assert.Contains("minor axis", set.Unread);
        }
    }
}
