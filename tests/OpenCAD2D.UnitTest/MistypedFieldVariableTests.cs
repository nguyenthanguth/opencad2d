using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A DIESEL field of a variable AutoCAD 2021 has not (its names as <c>SETVAR ?</c> lists them, with USERI1 to USERS5) shows
    /// <c>$(GETVAR,??)</c> where it is worked out again, though it showed words; one AutoCAD has but this app does not keeps them.
    /// </summary>
    public sealed class MistypedFieldVariableTests
    {
        [Theory]
        [InlineData("cdatx", " $(GETVAR,??) ")]
        [InlineData("users1", "shown")]
        [InlineData("Vsazebrasize", "shown")]
        public void AFieldThatShowedWords(string name, string expected)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "mistyped.dxf");
            var text = new DxfDBText
            {
                TextString = "x",
                Position = new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            document.Database.ModelSpace.AppendEntity(text);
            CadFields.Set(
                text,
                "%<\\AcDiesel $(getvar," + name + ")>%",
                new CadFieldContext(document) { Variable = n => "shown" }
            );
            Assert.Equal("shown", text.TextString);

            document.UpdateFields(CadFieldContexts.Regen, n => null);

            Assert.Equal(expected, text.TextString);
        }
    }
}
