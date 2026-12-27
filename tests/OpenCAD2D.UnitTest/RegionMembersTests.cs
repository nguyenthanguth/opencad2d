using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A region's own members in LISP and fields, as AutoCAD 2021 gave them (accoreconsole with a .NET probe, 2026-12-28) for
    /// the square from (10, 20) to (20, 30): Area, Perimeter, Centroid in the UCS, the names of <c>dumpallproperties</c> and
    /// the Centroid field.
    /// </summary>
    public sealed class RegionMembersTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadDocument Drawing(out CadCommandSession session)
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), "region.dxf");
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(
                session,
                "(progn (command \"RECTANG\" \"10,20\" \"20,30\") (command \"REGION\" (entlast) \"\") (princ))"
            );
            Run(session, "(progn (vl-load-com) (setq r (entlast) o (vlax-ename->vla-object r)) (princ))");
            return document;
        }

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private const string Centroid = "(vlax-safearray->list (vlax-variant-value (vla-get-Centroid o)))";

        [Fact]
        public void AreaPerimeterAndCentroid_AreRead()
        {
            Drawing(out CadCommandSession session);

            Assert.Equal("100.0", Value(session, "(vla-get-Area o)"));
            Assert.Equal("40.0", Value(session, "(vla-get-Perimeter o)"));
            Assert.Equal("(15.0 25.0)", Value(session, Centroid));
        }

        [Theory]
        [InlineData("(command \"UCS\" \"M\" \"5,5,0\")", "(10.0 20.0)")]
        [InlineData("(command \"UCS\" \"Z\" \"90\")", "(25.0 -15.0)")]
        public void Centroid_IsInTheUcs(string ucs, string expected)
        {
            Drawing(out CadCommandSession session);
            Run(session, ucs);

            Assert.Equal(expected, Value(session, Centroid));
        }

        [Fact]
        public void Centroid_OffTheUcsPlane_IsRefused()
        {
            Drawing(out CadCommandSession session);
            Run(session, "(command \"UCS\" \"M\" \"0,0,5\")");

            Assert.EndsWith("Region is not on the UCS plane", Value(session, "(vla-get-Centroid o)"));
        }

        [Theory]
        [InlineData("(list (vlax-property-available-p o 'Area) (vlax-property-available-p o 'Area T))", "(T nil)")]
        [InlineData(
            "(list (vlax-property-available-p o 'Perimeter) (vlax-property-available-p o 'Perimeter T))",
            "(T nil)"
        )]
        [InlineData(
            "(list (vlax-property-available-p o 'Centroid) (vlax-property-available-p o 'Centroid T))",
            "(T nil)"
        )]
        [InlineData("(getpropertyvalue r \"Area\")", "100.0")]
        [InlineData("(getpropertyvalue r \"Perimeter\")", "40.0")]
        [InlineData("(ispropertyreadonly r \"Area\")", "1")]
        public void Properties_AreThere(string form, string expected)
        {
            Drawing(out CadCommandSession session);

            Assert.Equal(expected, Value(session, form));
        }

        [Fact]
        public void DumpAllProperties_NamesTheRegionsOwn()
        {
            Drawing(out CadCommandSession session);
            int from = session.History.Count;

            Run(session, "(dumpallproperties r)");

            string printed = string.Join("\n", session.History.Skip(from));
            Assert.Contains("Area (type: double)  (RO)  (LocalName: Area) = 100.000000\n", printed);
            Assert.Contains("Perimeter (type: double)  (RO)  (LocalName: Perimeter) = 40.000000\n", printed);
            Assert.Contains("Normal/Z (type: double)  (RO)  (LocalName: Normal Z) = 1.000000\n", printed);
            Assert.Contains("TrimmedArea (type: double)  (RO) = 0.000000\n", printed);
            Assert.DoesNotContain("Centroid", printed);
        }

        [Theory]
        [InlineData(null, "", "15.000000, 25.000000")]
        [InlineData(null, " \\f \"%lu2%pr2\"", "15.00, 25.00")]
        [InlineData(null, " \\f \"%pt1%pr2\"", "15.000000")]
        [InlineData("(command \"UCS\" \"M\" \"5,5,0\")", "", "10.000000, 20.000000")]
        [InlineData("(command \"UCS\" \"M\" \"0,0,5\")", "", "####")]
        public void CentroidField_IsInTheUcs(string ucs, string format, string expected)
        {
            CadDocument document = Drawing(out CadCommandSession session);

            if (ucs != null)
            {
                Run(session, ucs);
            }

            DxfUnknownEntity region = document.ModelSpace.Block.OfType<DxfUnknownEntity>().Single();
            var text = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            document.Database.ModelSpace.AppendEntity(text);
            ulong id = Convert.ToUInt64(region.Handle, 16);

            CadFields.Set(
                text,
                "%<\\AcObjProp Object(%<\\_ObjId " + id + ">%).Centroid" + format + ">%",
                CadCommands.FieldContext(session, CadFieldContexts.Demand)
            );

            Assert.Equal(expected, text.Contents);
        }
    }
}
