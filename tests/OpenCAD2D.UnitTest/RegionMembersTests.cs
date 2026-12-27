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

        [Fact]
        public void DumpObject_ShowsTheRegionsMembers()
        {
            Drawing(out CadCommandSession session);
            int from = session.History.Count;

            Run(session, "(vlax-dump-object o)");

            string printed = string.Join("\n", session.History.Skip(from));
            Assert.Contains("Area (RO) = 100.0", printed);
            Assert.Contains("Centroid (RO) = ", printed);
            Assert.Contains("Normal (RO) = ", printed);
            Assert.Contains("Perimeter (RO) = 40.0", printed);
        }

        // Two faces, each with a hole, one region: 30 by 20 less a circle of radius 4, and 20 by 10 less one of radius 2.
        private static CadCommandSession Bodies()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), "bodies.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(
                session,
                "(progn (defun one (x y w h cx cy rad / a) (command \"RECTANG\" (list x y) (list (+ x w) (+ y h))) (command \"REGION\" (entlast) \"\") (setq a (entlast)) (command \"CIRCLE\" (list cx cy) rad) (command \"REGION\" (entlast) \"\") (command \"SUBTRACT\" a \"\" (entlast) \"\") a) (princ))",
                "(progn (setq a (one 0 0 30 20 22 10 4) b (one 50 0 20 10 60 5 2)) (command \"UNION\" a b \"\") (princ))",
                "(progn (vl-load-com) (setq r (entlast) o (vlax-ename->vla-object r)) (princ))"
            );
            return session;
        }

        [Fact]
        public void ARegionOfSeveralBodiesWithHoles_HasTheirSumAndOneCentroid()
        {
            CadCommandSession session = Bodies();

            Assert.Equal("\"737.168147\"", Value(session, "(rtos (vla-get-Area o) 2 6)"));
            Assert.Equal("\"197.699112\"", Value(session, "(rtos (vla-get-Perimeter o) 2 6)"));
            Assert.Equal("\"25.964466 8.728691\"", Value(session, Pair));
            Run(session, "(command \"UCS\" \"Z\" \"90\")");
            Assert.Equal("\"8.728691 -25.964466\"", Value(session, Pair));
        }

        private const string Pair = "(apply '(lambda (x y) (strcat (rtos x 2 6) \" \" (rtos y 2 6))) " + Centroid + ")";

        [Fact]
        public void ATiltedRegion_HasNoCentroidInTheWorldUcs()
        {
            // 30 by 20 less a circle of radius 4 at (22, 10), turned 30 degrees about the X axis.
            var normal = new GeoVector3(0, -0.5, Math.Sqrt(0.75));
            var database = new DxfDatabase("AC1032");
            var outline = new DxfPolyline { Closed = true, Normal = normal };

            foreach ((double x, double y) in new[] { (0.0, 0.0), (30.0, 0.0), (30.0, 20.0), (0.0, 20.0) })
            {
                outline.AddVertexAt(outline.NumberOfVertices, new GeoPoint2(x, y), 0, 0, 0);
            }

            database.ModelSpace.AppendEntity(outline);
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(22, 10 * Math.Sqrt(0.75), 5), normal, 4));
            CadDocument document = CadDocument.From(database, "tilted.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(
                session,
                "(progn (command \"REGION\" (ssget \"_X\") \"\") (princ))",
                "(progn (setq a (ssname (ssget \"_X\") 0) b (ssname (ssget \"_X\") 1)) (vl-load-com) (if (< (vla-get-Area (vlax-ename->vla-object a)) (vla-get-Area (vlax-ename->vla-object b))) (setq r b b a a r)) (command \"SUBTRACT\" a \"\" b \"\") (princ))",
                "(progn (setq r a o (vlax-ename->vla-object r)) (princ))"
            );

            Assert.Equal("\"549.734518\"", Value(session, "(rtos (vla-get-Area o) 2 6)"));
            Assert.Equal("\"125.132741\"", Value(session, "(rtos (vla-get-Perimeter o) 2 6)"));
            Assert.EndsWith("Region is not on the UCS plane", Value(session, "(vla-get-Centroid o)"));
        }

        [Fact]
        public void TheFields_FollowTheRegionAtTheNextRegen()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            DxfUnknownEntity region = document.ModelSpace.Block.OfType<DxfUnknownEntity>().Single();
            var text = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
            };
            document.Database.ModelSpace.AppendEntity(text);
            CadFields.Set(
                text,
                "%<\\AcObjProp Object(%<\\_ObjId " + Convert.ToUInt64(region.Handle, 16) + ">%).Centroid>%",
                CadCommands.FieldContext(session, CadFieldContexts.Demand)
            );

            Run(session, "(command \"MOVE\" r \"\" \"0,0\" \"100,0\")", "REGEN");

            Assert.Equal("115.000000, 25.000000", text.Contents);
            Run(session, "(command \"MOVE\" r \"\" \"100,0\" \"0,0\")", "REGEN");
            Assert.Equal("15.000000, 25.000000", text.Contents);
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
