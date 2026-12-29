using System;
using System.IO;
using OpenCAD2D.MgdNames;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A line of a table that is wrong is refused with its file and number, not written into C# that does not build or
    /// that says something else than the line.
    /// </summary>
    public sealed class TableTests
    {
        private const string Class = "class\tDatabaseServices.Sample\tEntity\t-\tDxfSample\t-\t-\tA sample.\t-\n";

        private const string Size = "property\tSize\tdouble\t-\tSize\t-\t-\tGets the size.\t-\n";

        private static string Made(string table, string text)
        {
            string library = Path.Combine(Path.GetTempPath(), "mgdnames-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(library, "Tables", "Enums"));
            Directory.CreateDirectory(Path.Combine(library, "DatabaseServices"));
            try
            {
                File.WriteAllText(
                    Path.Combine(library, "DatabaseServices", "Wrapping.cs"),
                    "internal static void Direction(Vector3d normal) { }\n"
                );
                File.WriteAllText(Path.Combine(library, "Tables", table), text);
                return string.Concat(Generator.Generate(library).Values);
            }
            finally
            {
                Directory.Delete(library, true);
            }
        }

        [Theory]
        [InlineData("method\tM\tdouble\tPoint3dpoint\tM\t-\t-\tA method.\t-")]
        [InlineData("method\tGet Size\tdouble\t-\tM\t-\t-\tA method.\t-")]
        [InlineData("ctor\tSampel\t-\t-\tnew DxfSample()\t-\t-\tA constructor.\t-")]
        [InlineData("ctor\tSample\t-\t-\tDxfSample()\t-\t-\tA constructor.\t-")]
        [InlineData("property\tWidth\tdouble\tint at\tWidth\t-\t-\tA width.\t-")]
        [InlineData("property\tWidth\tdouble\t-\t-\t-\t-\tA width.\t-")]
        [InlineData("property\tWidth\tvoid\t-\tWidth\t-\t-\tA width.\t-")]
        [InlineData("property\tWidth\tdouble\t-\tWidth\tDirektion\t-\tA width.\t-")]
        [InlineData("property\tWidth\tdouble\t-\tWidth\t-\t-\t\t-")]
        [InlineData("property\tWidth\tdouble\t-\tWidth\t-\t-\tWider than a < b.\t-")]
        [InlineData("property\tWidth\tdouble\t-\tWidth\t-\tA <c>unit.\tA width.\t-")]
        [InlineData("property\tSize\tdouble\t-\tSize\t-\t-\tGets the size again.\t-")]
        [InlineData("class\tDatabaseServices.Sample\tEntity\t-\tDxfSample\t-\t-\tA sample.\t-")]
        [InlineData("class\tOther\tEntity\t-\tDxfOther\t-\t-\tA sample.\t-")]
        public void AWrongLineOfTheWrapperTable_IsRefusedWithItsNumber(string line)
        {
            InvalidDataException refused = Assert.Throws<InvalidDataException>(() =>
                Made("Wrappers.tsv", Class + Size + line + "\n")
            );

            Assert.Contains("Wrappers.tsv:3", refused.Message);
        }

        [Theory]
        [InlineData("enum\tOther\tint\tflags\tA kind.")]
        [InlineData("enum\tOther\tInt32\t-\tA kind.")]
        [InlineData("enum\tKind\tint\t-\tA kind again.")]
        [InlineData("v\tB\ttwo")]
        [InlineData("v\tB\t40000")]
        [InlineData("v\tA\t2")]
        [InlineData("v\t2B\t2")]
        [InlineData("v\tB\t2\tWords\tObsolete")]
        [InlineData("holder\tOuter\tpublic thing")]
        public void AWrongLineOfAnEnumTable_IsRefusedWithItsNumber(string line)
        {
            InvalidDataException refused = Assert.Throws<InvalidDataException>(() =>
                Made(Path.Combine("Enums", "OpenCAD2D.Sample.tsv"), "enum\tKind\tshort\t-\tA kind.\nv\tA\t1\n" + line)
            );

            Assert.Contains("OpenCAD2D.Sample.tsv:3", refused.Message);
        }

        [Fact]
        public void AGetLine_IsAPropertyThatIsOnlyRead()
        {
            string made = Made("Wrappers.tsv", Class + "get\tArea\tdouble\t-\tArea\t-\t-\tGets the area.\t-\n");

            Assert.Contains("public double Area => ((DxfSample)Dxf).Area;\n", made);
            Assert.DoesNotContain("Change<", made);
        }

        [Fact]
        public void AnEnumOfTwoNames_IsCastBothWays()
        {
            string made = Made(
                "Wrappers.tsv",
                Class
                    + "property\tStyle\tHatchStyle=DxfHatchStyle\t-\tStyle\t-\t-\tThe style.\t-\n"
                    + "method\tUse\tvoid\tHatchStyle=DxfHatchStyle style\tUse\t-\t-\tUses it.\t-\n"
            );

            Assert.Contains("public HatchStyle Style\n", made);
            Assert.Contains("get => (HatchStyle)((DxfSample)Dxf).Style;\n", made);
            Assert.Contains("Change<DxfSample>(o => o.Style = (DxfHatchStyle)value)", made);
            Assert.Contains("public void Use(HatchStyle style)\n", made);
            Assert.Contains("Change<DxfSample>(o => o.Use((DxfHatchStyle)style));\n", made);
        }

        // What writes to an object goes through Change, which refuses one open for read and keeps the undo.
        [Fact]
        public void AVoidMethod_WritesThroughChange_AndItsPointsAreConverted()
        {
            string made = Made(
                "Wrappers.tsv",
                Class + "method\tMoveTo\tvoid\tPoint3d point, int at\tMoveTo\t-\t-\tMoves it.\t-\n"
            );

            Assert.Contains("Change<DxfSample>(o => o.MoveTo(Wrapping.To(point), at));\n", made);
            Assert.DoesNotContain("<returns>", made);
            Assert.DoesNotContain(
                "return ",
                made.Substring(made.IndexOf("MoveTo(Point3d", StringComparison.Ordinal))[..80]
            );
        }
    }
}
