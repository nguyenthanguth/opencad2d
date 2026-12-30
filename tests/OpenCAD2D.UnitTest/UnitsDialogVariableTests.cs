using System.Collections.Generic;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The variables Drawing Units changes are told once each at OK, INSUNITS among them, and none at Cancel.</summary>
    public class UnitsDialogVariableTests
    {
        [Theory]
        [InlineData(CadDialogAction.Ok, "INSUNITS LUPREC")]
        [InlineData(CadDialogAction.Cancel, "")]
        public void DrawingUnits_TellsWhatOkChanged_Once(CadDialogAction answer, string expected)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var told = new List<string>();
            session.SystemVariableChanged += (sender, name) => told.Add(name);
            session.UiRequested += (sender, e) =>
            {
                if (e.Payload is CadUnitsRequest request)
                {
                    request.LengthPrecision = request.LengthPrecision == 3 ? 2 : 3;
                    request.InsertionUnits =
                        request.InsertionUnits == DxfUnits.Meters ? DxfUnits.Millimeters : DxfUnits.Meters;
                    request.Action = answer;
                    e.Handled = true;
                }
            };

            session.Feed("UNITS");

            told.Sort(System.StringComparer.Ordinal);
            Assert.Equal(expected, string.Join(" ", told));
        }
    }
}
