using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The review of C71: a layer of an external reference told to be as it is keeps no override, and the drawing that a save
    /// writes is the one saved last. AutoCAD 2021 (accoreconsole): DBMOD 0 after ON, Color 7, LWeight Default and Thaw of
    /// grid|a1 already so, and its AcXRefLayerPropertyOverride stays 0; a colour that changes reads 1.
    /// </summary>
    public sealed class ReviewC71DbmodTests
    {
        private static CadDocument WithXrefLayer(out CadCommandSession session)
        {
            string text = CadTemplate.CreateMetric().ToText();
            int table = text.IndexOf("  0\nTABLE\n  2\nLAYER\n", StringComparison.Ordinal);
            int end = text.IndexOf("  0\nENDTAB\n", table, StringComparison.Ordinal);
            const string Record =
                "  0\nLAYER\n  5\nFFF1\n330\n2\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n  2\ngrid|G\n 70\n48\n 62\n3\n  6\nContinuous\n370\n-3\n";
            CadDocument document = CadDocument.From(DxfDatabase.Parse(text.Insert(end, Record)), "host.dxf");
            Assert.True(document.Database.LayerTable["grid|G"].IsDependent);
            session = Session(document);
            return document;
        }

        [Theory]
        [InlineData("(command \"_.-LAYER\" \"_ON\" \"grid|G\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_T\" \"grid|G\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_U\" \"grid|G\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_C\" \"3\" \"grid|G\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_L\" \"Continuous\" \"grid|G\" \"\")")]
        [InlineData("(command \"_.-LAYER\" \"_LW\" \"Default\" \"grid|G\" \"\")")]
        public void ALayerOfAnExternalReferenceToldToBeAsItIsIsNotMarked(string command)
        {
            CadDocument document = WithXrefLayer(out CadCommandSession session);
            string before = document.Database.LayerTable["grid|G"].XData?.Count().ToString() ?? "none";

            Run(session, command);

            Assert.False(document.IsModified);
            Assert.Equal(before, document.Database.LayerTable["grid|G"].XData?.Count().ToString() ?? "none");
        }

        [Fact]
        public void OneThatChangesIsMarkedStill()
        {
            CadDocument document = WithXrefLayer(out CadCommandSession session);

            Run(session, "(command \"_.-LAYER\" \"_C\" \"1\" \"grid|G\" \"\")");

            Assert.True(document.IsModified);
            Assert.Contains(document.Database.LayerTable["grid|G"].XData, v => v.TypeCode == 1071);
        }
    }
}
