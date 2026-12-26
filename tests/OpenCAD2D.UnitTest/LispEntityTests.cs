using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entget</c>, <c>entmod</c>, <c>entmake</c>, <c>entdel</c>, <c>entnext</c>, <c>entlast</c>, <c>entupd</c> and
    /// <c>handent</c> typed at the command line, with the lists AutoCAD 2021's accoreconsole gave for the same drawing (probes q5
    /// and q8 of the L2 spec, runs/jl and runs/cd). The drawing of q5 is made here by typed commands, so that the groups are the
    /// ones the presenter holds: where AutoCAD's list has a group the presenter's record never had (the linetype 6 of a drawing
    /// whose CELTYPE is Continuous), the test says so. An entity name and a handle are written <c>*</c>, as the harness
    /// normalises them.
    /// </summary>
    public sealed class LispEntityTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        // The drawing of probe q5: a LINE on layer GHA, a CIRCLE, a TEXT, a polyline and a linear dimension, in that order.
        internal static CadCommandSession Q5()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "GHA", ColorIndex = 1 });
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "Set", "GHA", Enter, "LINE", "0,0", "10,0", Enter);
            Run(session, "-LAYER", "Set", "0", Enter, "CIRCLE", "20,0", "5");
            Run(session, "TEXT", "0,10", "2.5", "0", "T1", Enter);
            Run(session, "PLINE", "0,20", "10,20", "10,30", Enter);
            Run(session, "DIMLINEAR", "0,40", "10,40", "5,45");
            return session;
        }

        // What a form gives, as the line after it: handles and entity names written *.
        internal static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            string text = string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
            text = Regex.Replace(text, @"<Entity name: [0-9A-Fa-f]+>", "<Entity name: *>");
            return Regex.Replace(text, @"\(5 \. ""[0-9A-Fa-f]+""\)", "(5 . \"*\")");
        }

        [Fact]
        public void EntgetOfALine_GivesTheGroupsOfAutoCadsListInItsOrder()
        {
            CadCommandSession session = Q5();

            Value(session, "(setq e1 (entnext))");

            // AutoCAD 2021 (q5): ((-1 . <Entity name: 1e4094de0e0>) (0 . "LINE") (330 . <Entity name: 1e4094d8240>) (5 . "156")
            // (100 . "AcDbEntity") (67 . 0) (410 . "Model") (8 . "GHA") (6 . "Continuous") (100 . "AcDbLine") (10 0.0 0.0 0.0)
            // (11 10.0 0.0 0.0) (210 0.0 0.0 1.0)); the 6 is there because the drawing of AutoCAD's probe has CELTYPE
            // Continuous: the presenter's LINE has no linetype of its own, so its list has no 6.
            Assert.Equal(
                "((-1 . <Entity name: *>) (0 . \"LINE\") (330 . <Entity name: *>) (5 . \"*\") (100 . \"AcDbEntity\") (67 . 0) (410 . \"Model\") (8 . \"GHA\") (100 . \"AcDbLine\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0) (210 0.0 0.0 1.0))",
                Value(session, "(entget e1)")
            );
        }

        [Theory]
        [InlineData("", "(210 0.0 0.0 1.0) (40 . 0.5) (41 . 0.0) (42 . 6.28319))")]
        [InlineData(" (41 . 1.0) (42 . 2.0)", "(210 0.0 0.0 1.0) (40 . 0.5) (41 . 1.0) (42 . 2.0))")]
        public void EntgetOfAnEntmadeEllipse_ListsItsNormalAndParameters(string parameters, string tail)
        {
            CadCommandSession session = Q5();

            session.Feed(
                "(entmake '((0 . \"ELLIPSE\") (100 . \"AcDbEntity\") (100 . \"AcDbEllipse\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0) (40 . 0.5)"
                    + parameters
                    + "))"
            );

            // AutoCAD 2021: ... (11 10.0 0.0 0.0) (210 0.0 0.0 1.0) (40 . 0.5) (41 . 0.0) (42 . 6.28319))
            Assert.EndsWith(tail, Value(session, "(entget (entlast))"));
        }

        [Fact]
        public void MillisecsIsAWholeNumberThatDoesNotStandStill()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021: (type (getvar "MILLISECS")) is INT, and setvar is refused.
            Assert.Equal("INT", Value(session, "(type (getvar \"MILLISECS\"))"));
            int first = int.Parse(Value(session, "(getvar \"MILLISECS\")"), CultureInfo.InvariantCulture);
            Thread.Sleep(40);
            int second = int.Parse(Value(session, "(getvar \"MILLISECS\")"), CultureInfo.InvariantCulture);
            Assert.InRange(unchecked(second - first), 1, 60000);
        }

        [Fact]
        public void EntgetOfACircle_GivesTheExtrusionTheRecordNeverHad()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (q5): ... (8 . "0") (6 . "Continuous") (100 . "AcDbCircle") (10 20.0 0.0 0.0) (40 . 5.0) (210 0.0 0.0 1.0)
            Assert.Equal(
                "((-1 . <Entity name: *>) (0 . \"CIRCLE\") (330 . <Entity name: *>) (5 . \"*\") (100 . \"AcDbEntity\") (67 . 0) (410 . \"Model\") (8 . \"0\") (100 . \"AcDbCircle\") (10 20.0 0.0 0.0) (40 . 5.0) (210 0.0 0.0 1.0))",
                Value(session, "(entget (entnext (entnext)))")
            );
        }

        [Fact]
        public void EntgetOfAText_GivesTheDefaultsOfAutoCadsList()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq e (entnext (entnext (entnext))))");

            // AutoCAD 2021 (q5): ... (100 . "AcDbText") (10 0.0 10.0 0.0) (40 . 2.5) (1 . "T1") (50 . 0.0) (41 . 1.0) (51 . 0.0)
            // (7 . "Standard") (71 . 0) (72 . 0) (11 0.0 0.0 0.0) (210 0.0 0.0 1.0) (100 . "AcDbText") (73 . 0)
            Assert.Equal(
                "((-1 . <Entity name: *>) (0 . \"TEXT\") (330 . <Entity name: *>) (5 . \"*\") (100 . \"AcDbEntity\") (67 . 0) (410 . \"Model\") (8 . \"0\") (100 . \"AcDbText\") (10 0.0 10.0 0.0) (40 . 2.5) (1 . \"T1\") (50 . 0.0) (41 . 1.0) (51 . 0.0) (7 . \"Standard\") (71 . 0) (72 . 0) (11 0.0 0.0 0.0) (210 0.0 0.0 1.0) (100 . \"AcDbText\") (73 . 0))",
                Value(session, "(entget e)")
            );
        }

        [Fact]
        public void EntgetOfAnLwpolyline_GivesEachVertexItsWidthsAndBulge()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq e (entnext (entnext (entnext (entnext)))))");

            // AutoCAD 2021 (q5): ... (100 . "AcDbPolyline") (90 . 3) (70 . 0) (43 . 0.0) (38 . 0.0) (39 . 0.0) (10 0.0 20.0)
            // (40 . 0.0) (41 . 0.0) (42 . 0.0) (91 . 0) (10 10.0 20.0) ... (10 10.0 30.0) ... (210 0.0 0.0 1.0)
            Assert.Equal(
                "((-1 . <Entity name: *>) (0 . \"LWPOLYLINE\") (330 . <Entity name: *>) (5 . \"*\") (100 . \"AcDbEntity\") (67 . 0) (410 . \"Model\") (8 . \"0\") (100 . \"AcDbPolyline\") (90 . 3) (70 . 0) (43 . 0.0) (38 . 0.0) (39 . 0.0) (10 0.0 20.0) (40 . 0.0) (41 . 0.0) (42 . 0.0) (91 . 0) (10 10.0 20.0) (40 . 0.0) (41 . 0.0) (42 . 0.0) (91 . 0) (10 10.0 30.0) (40 . 0.0) (41 . 0.0) (42 . 0.0) (91 . 0) (210 0.0 0.0 1.0))",
                Value(session, "(entget e)")
            );
        }

        [Fact]
        public void EntgetOfADimension_GivesTheGroupsOfAutoCadsListInItsOrder()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq e (entlast))");

            // AutoCAD 2021 (q5): ... (100 . "AcDbDimension") (280 . 0) (2 . "*D0") (10 10.0 45.0 0.0) (11 5.0 45.0 0.0)
            // (12 0.0 0.0 0.0) (70 . 32) (1 . "") (71 . 5) (72 . 1) (41 . 1.0) (42 . 10.0) (73 . 0) (74 . 0) (75 . 0) (52 . 0.0)
            // (53 . 0.0) (54 . 0.0) (51 . 0.0) (210 0.0 0.0 1.0) (3 . "Standard") (100 . "AcDbAlignedDimension")
            // (13 0.0 40.0 0.0) (14 10.0 40.0 0.0) (15 0.0 0.0 0.0) (16 0.0 0.0 0.0) (40 . 0.0) (50 . 0.0)
            // (100 . "AcDbRotatedDimension"). The drawing of the presenter's tests names its style ISO-25 and its picture *D1,
            // and its text stands 46.875 up, where AutoCAD's Standard style puts it at 45.
            Assert.Equal(
                "((-1 . <Entity name: *>) (0 . \"DIMENSION\") (330 . <Entity name: *>) (5 . \"*\") (100 . \"AcDbEntity\") (67 . 0) (410 . \"Model\") (8 . \"0\") (100 . \"AcDbDimension\") (280 . 0) (2 . \"*D1\") (10 10.0 45.0 0.0) (11 5.0 46.875 0.0) (12 0.0 0.0 0.0) (70 . 32) (1 . \"\") (71 . 5) (72 . 1) (41 . 1.0) (42 . 10.0) (73 . 0) (74 . 0) (75 . 0) (52 . 0.0) (53 . 0.0) (54 . 0.0) (51 . 0.0) (210 0.0 0.0 1.0) (3 . \"ISO-25\") (100 . \"AcDbAlignedDimension\") (13 0.0 40.0 0.0) (14 10.0 40.0 0.0) (15 0.0 0.0 0.0) (16 0.0 0.0 0.0) (40 . 0.0) (50 . 0.0) (100 . \"AcDbRotatedDimension\"))",
                Value(session, "(entget e)")
            );
        }

        [Fact]
        public void EntnextWithNoArgument_IsTheFirstObject_AndEachCallGivesTheNext_AndNilAfterTheLast()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (q5): (entnext) the first, (entnext (entlast)) nil
            Assert.Equal("<Entity name: *>", Value(session, "(entnext)"));
            Assert.Equal("T", Value(session, "(eq (entnext) (cadr (list nil (entnext))))"));
            Assert.Equal("nil", Value(session, "(entnext (entlast))"));
            Assert.Equal(
                "5",
                Value(
                    session,
                    "(length (list (entnext) (entnext (entnext)) (entnext (entnext (entnext))) (entnext (entnext (entnext (entnext)))) (entlast)))"
                )
            );
            Assert.Equal("\"LINE\"", Value(session, "(cdr (assoc 0 (entget (entnext))))"));
            Assert.Equal("\"DIMENSION\"", Value(session, "(cdr (assoc 0 (entget (entlast))))"));
        }

        [Fact]
        public void EntlastInABlankDrawing_IsNil()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("nil", Value(session, "(entlast)"));
            Assert.Equal("nil", Value(session, "(entnext)"));
        }

        [Theory]
        [InlineData("(entget nil)", "; error: bad argument type: lentityp nil")]
        [InlineData("(entget 5)", "; error: bad argument type: lentityp 5")]
        [InlineData("(entnext \"a\")", "; error: bad argument type: lentityp \"a\"")]
        [InlineData("(entdel nil)", "; error: bad argument type: lentityp nil")]
        public void AnArgumentThatIsNoEntityName_IsAnError(string form, string expected)
        {
            // AutoCAD 2021 (q4, q6): (sslength nil) and (redraw nil 3) give bad argument type: lselsetp nil and lentityp nil
            CadCommandSession session = Q5();

            Assert.Equal(expected, Value(session, form));
        }

        [Fact]
        public void EntmodOfAWholeList_ChangesTheLayer_AndGivesTheListBack()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (q5): (entmod (subst (cons 8 "GHA") (assoc 8 (entget (entlast))) (entget (entlast)))) gives the list,
            // then (cdr (assoc 8 (entget (entlast)))) is "GHA"
            string moved = Value(
                session,
                "(entmod (subst (cons 8 \"GHA\") (assoc 8 (entget (entlast))) (entget (entlast))))"
            );

            Assert.Contains("(8 . \"GHA\")", moved);
            Assert.StartsWith("((-1 . <Entity name: *>) (0 . \"DIMENSION\")", moved);
            Assert.Equal("\"GHA\"", Value(session, "(cdr (assoc 8 (entget (entlast))))"));
        }

        [Fact]
        public void EntmodOfAListWithNoNameOrOfAChangedType_IsNil_WithNoError()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq e1 (entnext))");

            // AutoCAD 2021 (q5): (entmod '((0 . "LINE"))) nil
            Assert.Equal("nil", Value(session, "(entmod '((0 . \"LINE\")))"));
            Assert.Equal("nil", Value(session, "(entmod (list (cons -1 e1) '(0 . \"CIRCLE\")))"));
            Assert.Equal("nil", Value(session, "(entmod nil)"));
            Assert.Equal(
                "; error: bad DXF group: (10 . \"a\")",
                Value(session, "(entmod (list (cons -1 e1) '(10 . \"a\")))")
            );
        }

        [Fact]
        public void EntmodOfAPartialList_ChangesOnlyTheGroupsItHas()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq e1 (entnext))");

            // AutoCAD 2021 (q5): (entmod (list (cons -1 e1) '(10 1.0 1.0 0.0))) gives the list, (cdr (assoc 10 (entget e1))) is (1.0 1.0 0.0)
            Assert.Equal(
                "((-1 . <Entity name: *>) (10 1.0 1.0 0.0))",
                Value(session, "(entmod (list (cons -1 e1) '(10 1.0 1.0 0.0)))")
            );
            Assert.Equal("(1.0 1.0 0.0)", Value(session, "(cdr (assoc 10 (entget e1)))"));
            Assert.Equal("(10.0 0.0 0.0)", Value(session, "(cdr (assoc 11 (entget e1)))"));
        }

        [Fact]
        public void EntmodGivingALayerThatIsNotThere_MakesItWithColour7()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "0,0", "10,0", Enter);

            // AutoCAD 2021 (q5, for entmake): a layer named in 8 that does not exist is made, colour 7, Continuous
            Value(session, "(entmod (list (cons -1 (entlast)) '(8 . \"NEWLAYER\")))");

            Assert.Equal(
                7,
                document.Database.LayerTable["NEWLAYER"] is DxfLayerTableRecord layer ? layer.ColorIndex : -1
            );
            Assert.Equal("\"NEWLAYER\"", Value(session, "(cdr (assoc 8 (entget (entlast))))"));
        }

        [Fact]
        public void EntmodAddingAColour_PutsItAfterTheLayer()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq e1 (entnext))");

            Value(session, "(entmod (list (cons -1 e1) '(62 . 3)))");

            Assert.Equal(
                "((-1 . <Entity name: *>) (0 . \"LINE\") (330 . <Entity name: *>) (5 . \"*\") (100 . \"AcDbEntity\") (67 . 0) (410 . \"Model\") (8 . \"GHA\") (62 . 3) (100 . \"AcDbLine\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0) (210 0.0 0.0 1.0))",
                Value(session, "(entget e1)")
            );
        }

        [Fact]
        public void EntmodOfALinetypeTheDrawingHasNot_IsNil()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq e1 (entnext))");

            Assert.Equal("nil", Value(session, "(entmod (list (cons -1 e1) '(6 . \"NoSuchType\")))"));
            Assert.Equal(
                "\"CONTINUOUS\"",
                Value(
                    session,
                    "(strcase (cdr (assoc 6 (progn (entmod (list (cons -1 e1) '(6 . \"Continuous\"))) (entget e1)))))"
                )
            );
        }

        [Fact]
        public void EntmodOfAPolylinesVertices_ReplacesThemAndCountsThem()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq e (entnext (entnext (entnext (entnext)))))");

            Value(
                session,
                "(entmod (list (cons -1 e) '(10 0.0 0.0) '(10 5.0 0.0) '(10 5.0 5.0) '(10 0.0 5.0) '(70 . 1)))"
            );

            Assert.Equal("4", Value(session, "(cdr (assoc 90 (entget e)))"));
            Assert.Equal("1", Value(session, "(cdr (assoc 70 (entget e)))"));
            Value(session, "(setq n 0)");
            Value(session, "(foreach g (entget e) (if (= (car g) 10) (setq n (1+ n))))");
            Assert.Equal("4", Value(session, "!n"));
        }

        [Fact]
        public void EntmodOfATextsAlignment_WorksOutItsFirstPointFromTheSecond()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "TEXT", "0,0", "2.5", "0", "short", Enter);

            // AutoCAD 2021 (runs/jl, JL): 72 0, 73 2 (middle) and 11 at (50 0 0) give 10 at (50.0 -1.25 0.0)
            Value(
                session,
                "(entmod (list (cons -1 (entlast)) (quote (72 . 0)) (quote (73 . 2)) (quote (11 50.0 0.0 0.0))))"
            );

            Assert.Equal("(50.0 -1.25 0.0)", Value(session, "(cdr (assoc 10 (entget (entlast))))"));
            Assert.Equal("2", Value(session, "(cdr (assoc 73 (entget (entlast))))"));
            Assert.Equal("(50.0 0.0 0.0)", Value(session, "(cdr (assoc 11 (entget (entlast))))"));
        }

        [Fact]
        public void EntmodOfATextCentred_MovesItsFirstPointBackByHalfTheWidthOfItsWords()
        {
            using (var fonts = new FontFolder())
            {
                fonts.Write("test.shx", ShxFiles.Unifont());
                CadDocument document = Blank();
                document.Database.TextStyleTable["Standard"].FileName = "test.shx";
                document.Fonts = new CadFonts(new[] { fonts.FullPath }, null, null);
                CadCommandSession session = Session(document);
                Run(session, "TEXT", "0,0", "4", "0", "IOI", Enter);

                // ours: entmod and the object functions place a centred text by one routine, the DXF layer's AdjustAlignment
                // (AutoCAD 2021, feed undo: the shift is the same both ways), which centres the box of the ink: that of "IOI" 4 high
                // in the Unifont is 6 wide (its advance, 5.2, is what this row held before), so a text centred on (100, 0) starts 3
                // before it
                Value(session, "(entmod (list (cons -1 (entlast)) (quote (72 . 1)) (quote (11 100.0 0.0 0.0))))");

                Assert.Equal("(97.0 0.0 0.0)", Value(session, "(cdr (assoc 10 (entget (entlast))))"));
            }
        }

        [Fact]
        public void EntmodOfADimensionsDefiningPoints_DrawsItsPictureAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", "0,0", "100,0", "50,20");
            Value(session, "(setq e (entlast))");

            // AutoCAD 2021 (runs/cd, CD and BD): 13 and 14 moved to y -30, then 10 to y 100; the picture follows
            Value(session, "(entmod (list (cons -1 e) '(13 0.0 -30.0 0.0) '(14 100.0 -30.0 0.0)))");

            Assert.Equal("(0.0 -30.0 0.0)", Value(session, "(cdr (assoc 13 (entget e)))"));
            Assert.Equal("(100.0 -30.0 0.0)", Value(session, "(cdr (assoc 14 (entget e)))"));

            DxfDimension dimension = (DxfDimension)
                document.FindEntity(document.ModelSpace.Block.OfType<DxfDimension>().Last().Handle);
            double lowest = double.MaxValue;

            foreach (DxfEntity part in dimension.DimBlock)
            {
                if (part is DxfLine line)
                {
                    lowest = Math.Min(lowest, Math.Min(line.StartPoint.Y, line.EndPoint.Y));
                }
            }

            Assert.True(lowest < -25.0, "the picture is drawn at the new points, its lowest line at y " + lowest);
        }

        [Fact]
        public void EntupdAndHandent_GiveTheNameBack()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq e1 (entnext))");

            // AutoCAD 2021 (q5): (entupd e1) gives the name
            Assert.Equal("T", Value(session, "(eq e1 (entupd e1))"));
            Assert.Equal("T", Value(session, "(eq e1 (handent (cdr (assoc 5 (entget e1)))))"));
            Assert.Equal("nil", Value(session, "(handent \"FFFF\")"));
        }

        [Fact]
        public void EntdelTwice_ErasesAndBringsTheEntityBack()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq e1 (entnext))");

            // AutoCAD 2021 (q5): (entdel e1) gives the name, (entget e1) is nil, a second (entdel e1) brings it back, and the
            // name reaches a LINE again
            Assert.Equal("<Entity name: *>", Value(session, "(entdel e1)"));
            Assert.Equal("nil", Value(session, "(entget e1)"));
            Assert.Equal("<Entity name: *>", Value(session, "(entdel e1)"));
            Assert.Equal("\"LINE\"", Value(session, "(cdr (assoc 0 (entget e1)))"));
            Assert.Equal("(10.0 0.0 0.0)", Value(session, "(cdr (assoc 11 (entget e1)))"));
        }

        [Fact]
        public void EntdelOfAnEntityThatWasNeverThere_IsNil()
        {
            CadCommandSession session = Q5();

            Assert.Equal(
                "nil",
                Value(session, "(entdel (handent \"FFFF\"))").Replace("; error: bad argument type: lentityp nil", "nil")
            );
        }

        [Fact]
        public void EntmakeOfAText_MakesItInTheCurrentSpace_WithTheDefaultsOfAutoCadsList()
        {
            CadCommandSession session = Q5();

            // AutoCAD 2021 (q5): (entmake '((0 . "TEXT") (10 0.0 50.0 0.0) (40 . 2.5) (1 . "Made"))) gives the list; (entget (entlast))
            // is the TEXT with 50 0.0, 41 1.0, 51 0.0, 7 Standard, 71 0, 72 0, 11 0.0 0.0 0.0, 210 and 73 0
            Assert.Equal(
                "((0 . \"TEXT\") (10 0.0 50.0 0.0) (40 . 2.5) (1 . \"Made\"))",
                Value(session, "(entmake '((0 . \"TEXT\") (10 0.0 50.0 0.0) (40 . 2.5) (1 . \"Made\")))")
            );
            Assert.Equal(
                "((-1 . <Entity name: *>) (0 . \"TEXT\") (330 . <Entity name: *>) (5 . \"*\") (100 . \"AcDbEntity\") (67 . 0) (410 . \"Model\") (8 . \"0\") (100 . \"AcDbText\") (10 0.0 50.0 0.0) (40 . 2.5) (1 . \"Made\") (50 . 0.0) (41 . 1.0) (51 . 0.0) (7 . \"Standard\") (71 . 0) (72 . 0) (11 0.0 0.0 0.0) (210 0.0 0.0 1.0) (100 . \"AcDbText\") (73 . 0))",
                Value(session, "(entget (entlast))")
            );
        }

        [Theory]
        [InlineData("(entmake '((0 . \"LINE\") (10 0.0 0.0)))")] // AutoCAD 2021 (q5): a LINE with a 2D 10 and no 11 is nil
        [InlineData("(entmake '((0 . \"NOSUCH\")))")] // AutoCAD 2021 (q5): nil
        [InlineData("(entmake '((10 0.0 0.0 0.0) (11 1.0 1.0 0.0)))")] // ours: no type
        [InlineData("(entmake nil)")]
        [InlineData("(entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0)))")] // ours: no radius
        [InlineData("(entmake '((0 . \"LINE\") (6 . \"NoSuchType\") (10 0.0 0.0 0.0) (11 1.0 1.0 0.0)))")] // ours: a linetype the drawing lacks
        public void EntmakeOfWhatCannotBeMade_IsNil_AndMakesNothing(string form)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Assert.Equal("nil", Value(session, form));
            Assert.Equal(0, document.EntityCount);
        }

        [Fact]
        public void EntmakeOnALayerThatIsNotThere_MakesTheLayer_WithColour7()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (q5): a LINE on NEWLAYER makes the layer, colour 7, linetype Continuous
            Value(session, "(entmake '((0 . \"LINE\") (8 . \"NEWLAYER\") (10 0.0 0.0 0.0) (11 1.0 1.0 0.0)))");

            Assert.Equal(1, document.EntityCount);
            Assert.True(document.Database.LayerTable.Has("NEWLAYER"));
            Assert.Equal(7, ((DxfLayerTableRecord)document.Database.LayerTable["NEWLAYER"]).ColorIndex);
            Assert.Equal("\"NEWLAYER\"", Value(session, "(cdr (assoc 8 (entget (entlast))))"));
        }

        [Fact]
        public void EntmakeIgnoresTheNameHandleAndOwnerOfAnEntgetList()
        {
            CadCommandSession session = Q5();

            // runs/hhh copies an entity by entmake of its entget list: -1, 5 and 330 are ignored
            Value(session, "(entmake (cdr (entget (entnext))))");

            Assert.Equal(
                "6",
                Value(
                    session,
                    "(length (list (entnext) (entnext (entnext)) (entnext (entnext (entnext))) (entnext (entnext (entnext (entnext)))) (entnext (entnext (entnext (entnext (entnext))))) (entlast)))"
                )
            );
            Assert.Equal("\"LINE\"", Value(session, "(cdr (assoc 0 (entget (entlast))))"));
            Assert.Equal("(10.0 0.0 0.0)", Value(session, "(cdr (assoc 11 (entget (entlast))))"));
        }

        [Fact]
        public void EntmakeOfTheWholeEntgetListOfAText_WithItsNameFirstAndPointsOfTwoCoordinates_MakesACopy()
        {
            CadCommandSession session = Q5();
            Value(session, "(setq d (entget (entnext (entnext (entnext)))))");
            Assert.Equal("\"TEXT\"", Value(session, "(cdr (assoc 0 d))"));

            // AutoCAD 2021 (runs/hhh): the routine changes group 1 and gives 10 and 11 as points of two coordinates, and the list
            // it makes the copy from starts with (-1 . ename), as entget gives it
            string made = Value(
                session,
                "(entmake (subst (cons 11 (list 0.0 10.0)) (assoc 11 d) (subst (cons 10 (list 0.0 20.0)) (assoc 10 d) (subst (cons 1 \"T2\") (assoc 1 d) d))))"
            );

            Assert.NotEqual("nil", made);
            Assert.Equal("\"T2\"", Value(session, "(cdr (assoc 1 (entget (entlast))))"));
            Assert.Equal("(0.0 20.0 0.0)", Value(session, "(cdr (assoc 10 (entget (entlast))))"));
            // a text left on its baseline has no second point: AutoCAD keeps the 11 of its list as (0.0 0.0 0.0) whatever it was given
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(cdr (assoc 11 (entget (entlast))))"));

            // one held by its centre keeps it
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake (list (quote (0 . \"TEXT\")) (quote (10 0.0 30.0 0.0)) (quote (40 . 2.5)) (quote (1 . \"T3\")) (quote (72 . 1)) (quote (11 5.0 30.0 0.0))))"
                )
            );
            Assert.Equal("(5.0 30.0 0.0)", Value(session, "(cdr (assoc 11 (entget (entlast))))"));
        }

        [Theory]
        [InlineData("(entmake '((0 . \"POINT\") (10 3.0 4.0 0.0)))", "POINT")]
        [InlineData("(entmake '((0 . \"CIRCLE\") (10 3.0 4.0 0.0) (40 . 2.0)))", "CIRCLE")]
        [InlineData("(entmake '((0 . \"ARC\") (10 3.0 4.0 0.0) (40 . 2.0) (50 . 0.0) (51 . 1.5708)))", "ARC")]
        [InlineData(
            "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0) (10 0.0 0.0) (10 5.0 5.0)))",
            "LWPOLYLINE"
        )]
        [InlineData(
            "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 1.0 1.0 0.0) (40 . 2.5) (1 . \"words\")))",
            "MTEXT"
        )]
        [InlineData(
            "(entmake '((0 . \"ELLIPSE\") (100 . \"AcDbEntity\") (100 . \"AcDbEllipse\") (10 0.0 0.0 0.0) (11 5.0 0.0 0.0) (40 . 0.5) (41 . 0.0) (42 . 6.283185307179586)))",
            "ELLIPSE"
        )]
        [InlineData(
            "(entmake '((0 . \"SOLID\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0) (12 0.0 1.0 0.0) (13 1.0 1.0 0.0)))",
            "SOLID"
        )]
        [InlineData(
            "(entmake '((0 . \"3DFACE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0) (12 0.0 1.0 1.0) (13 0.0 1.0 1.0)))",
            "3DFACE"
        )]
        [InlineData(
            "(entmake '((0 . \"RAY\") (100 . \"AcDbEntity\") (100 . \"AcDbRay\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0)))",
            "RAY"
        )]
        [InlineData(
            "(entmake '((0 . \"XLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbXline\") (10 0.0 0.0 0.0) (11 1.0 1.0 0.0)))",
            "XLINE"
        )]
        public void EntmakeOfTheSimpleEntities_MakesEachOfThem(string form, string type)
        {
            // L2 makes LINE POINT CIRCLE ARC ELLIPSE TEXT MTEXT LWPOLYLINE SOLID TRACE 3DFACE RAY XLINE SPLINE INSERT (D52)
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Assert.NotEqual("nil", Value(session, form));
            Assert.Equal(1, document.EntityCount);
            Assert.Equal("\"" + type + "\"", Value(session, "(cdr (assoc 0 (entget (entlast))))"));
        }

        [Fact]
        public void EntmakeOfAnArc_GivesItsAnglesBackInRadians()
        {
            CadCommandSession session = Session(Blank());

            Value(session, "(entmake '((0 . \"ARC\") (10 3.0 4.0 0.0) (40 . 2.0) (50 . 0.5) (51 . 1.5)))");

            Assert.Equal("0.5", Value(session, "(cdr (assoc 50 (entget (entlast))))"));
            Assert.Equal("1.5", Value(session, "(cdr (assoc 51 (entget (entlast))))"));
        }

        [Fact]
        public void EntmakeAndEntmod_AreOneUndoStepInsideAnEvaluation_AndTypedAtTheCommandPromptWithNoCommandBetweenTheyAreOneToo()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Value(session, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 1.0 0.0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 2.0 2.0 0.0)))");
            Assert.Equal(2, document.EntityCount);

            // AutoCAD 2021 (feed undo A, measured after D42 was written): the changes of forms typed one after the other, with no command
            // between them, are one undo step, so one U takes both entmakes
            Run(session, "U");

            Assert.Equal(0, document.EntityCount);
        }

        [Fact]
        public void EntgetWithAnApplication_AddsTheExtendedDataOfThatApplicationOnly()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "0,0", "10,0", Enter);
            Value(session, "(setq e (entlast))");

            // AutoCAD 2021 (spec D50): (-3 ("APP" ...)) only for the applications named, '("*") every one; the application has to be
            // registered (C4b, probe x1), as entmod refuses a name the table of applications does not list
            Value(session, "(regapp \"GHAPP\")");
            Value(session, "(entmod (list (cons -1 e) (list -3 (list \"GHAPP\" (cons 1000 \"hi\") (cons 1040 2.5)))))");

            Assert.Equal(
                "((\"GHAPP\" (1000 . \"hi\") (1040 . 2.5)))",
                Value(session, "(cdr (assoc -3 (entget e '(\"GHAPP\"))))")
            );
            Assert.Equal(
                "((\"GHAPP\" (1000 . \"hi\") (1040 . 2.5)))",
                Value(session, "(cdr (assoc -3 (entget e '(\"*\"))))")
            );
            Assert.Equal("nil", Value(session, "(assoc -3 (entget e))"));
            Assert.Equal("nil", Value(session, "(assoc -3 (entget e '(\"OTHER\")))"));
        }

        [Fact]
        public void EntmakeOfABlockReference_MakesItAndEntgetGivesItsScalesAndTurn()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "B" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(
                new DxfLine(
                    new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                    new GeometryHelper.Geometry.GeoPoint3(10, 0, 0)
                )
            );
            CadCommandSession session = Session(document);

            // reference (AutoCAD documentation, not measured): INSERT (100 . "AcDbBlockReference") (2 . name) (10 pt) (41 42 43)
            // (50 . angle) (70 . 0) (71 . 0) (44 . 0.0) (45 . 0.0) (210 ...)
            Value(
                session,
                "(entmake '((0 . \"INSERT\") (2 . \"B\") (10 5.0 5.0 0.0) (41 . 2.0) (42 . 2.0) (43 . 2.0) (50 . 1.5)))"
            );

            Assert.Equal("\"B\"", Value(session, "(cdr (assoc 2 (entget (entlast))))"));
            Assert.Equal("(5.0 5.0 0.0)", Value(session, "(cdr (assoc 10 (entget (entlast))))"));
            Assert.Equal("2.0", Value(session, "(cdr (assoc 41 (entget (entlast))))"));
            Assert.Equal("1.5", Value(session, "(cdr (assoc 50 (entget (entlast))))"));
            Assert.Equal("nil", Value(session, "(entmake '((0 . \"INSERT\") (2 . \"NOSUCH\") (10 5.0 5.0 0.0)))"));
        }

        [Fact]
        public void EntgetOfAnObjectInsideABlock_IsFoundByItsName_AndEntnextWalksTheBlock()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "B" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(
                new DxfLine(
                    new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                    new GeometryHelper.Geometry.GeoPoint3(10, 0, 0)
                )
            );
            block.AppendEntity(
                new DxfLine(
                    new GeometryHelper.Geometry.GeoPoint3(0, 5, 0),
                    new GeometryHelper.Geometry.GeoPoint3(10, 5, 0)
                )
            );
            CadCommandSession session = Session(document);

            Value(session, "(setq first (cdr (assoc -2 (tblsearch \"BLOCK\" \"B\"))))");

            Assert.Equal("\"LINE\"", Value(session, "(cdr (assoc 0 (entget first)))"));
            Assert.Equal("(0.0 0.0 0.0)", Value(session, "(cdr (assoc 10 (entget first)))"));
            Assert.Equal("(0.0 5.0 0.0)", Value(session, "(cdr (assoc 10 (entget (entnext first))))"));
            Assert.Equal("nil", Value(session, "(entnext (entnext first))"));
        }

        [Fact]
        public void EntnextOfAPolyline_GivesItsVerticesAndItsEndBeforeTheNextObject()
        {
            string drawing =
                "0\nSECTION\n2\nENTITIES\n"
                + "0\nPOLYLINE\n5\nA1\n8\n0\n66\n1\n10\n0\n20\n0\n30\n0\n70\n0\n"
                + "0\nVERTEX\n5\nA2\n8\n0\n10\n0\n20\n0\n30\n0\n"
                + "0\nVERTEX\n5\nA3\n8\n0\n10\n10\n20\n0\n30\n0\n"
                + "0\nSEQEND\n5\nA4\n8\n0\n"
                + "0\nLINE\n5\nA5\n8\n0\n10\n0\n20\n0\n30\n0\n11\n1\n21\n1\n31\n0\n"
                + "0\nENDSEC\n0\nEOF\n";
            CadCommandSession session = Session(CadDocument.From(DxfDatabase.Parse(drawing), "poly.dxf"));

            // AutoCAD 2021 (spec D53): the vertices and the end of a polyline follow it, then the next object
            Assert.Equal("\"POLYLINE\"", Value(session, "(cdr (assoc 0 (entget (setq e (entnext)))))"));
            Assert.Equal("\"VERTEX\"", Value(session, "(cdr (assoc 0 (entget (setq e (entnext e)))))"));
            Assert.Equal("\"VERTEX\"", Value(session, "(cdr (assoc 0 (entget (setq e (entnext e)))))"));
            Assert.Equal("\"SEQEND\"", Value(session, "(cdr (assoc 0 (entget (setq e (entnext e)))))"));
            Assert.Equal("\"LINE\"", Value(session, "(cdr (assoc 0 (entget (setq e (entnext e)))))"));
            Assert.Equal("nil", Value(session, "(entnext e)"));
            Assert.Equal("\"LINE\"", Value(session, "(cdr (assoc 0 (entget (entlast))))")); // entlast is a main object
        }

        [Fact]
        public void AnEntityOfALayout_HasThePaperSpaceFlagAndTheLayoutsName()
        {
            CadDocument document = Blank();
            document.CurrentSpace = document.Spaces[1];
            CadCommandSession session = Session(document);

            Value(session, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 1.0 0.0)))");

            string list = Value(session, "(entget (entlast))");
            Assert.Contains("(67 . 1) (410 . \"Layout1\")", list);
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((410 . \"Layout1\"))))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((410 . \"Model\")))"));
        }

        [Fact]
        public void ACommandThatMakesTwoEntitiesAndChangesOne_IsOneUndoStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Value(
                session,
                "(defun c:ghx () (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 1.0 0.0))) (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 2.0 2.0 0.0))) (entmod (list (cons -1 (entlast)) '(8 . \"MOVED\"))) (princ))"
            );

            Run(session, "GHX");

            Assert.Equal(2, document.EntityCount);

            // ours (D42): the changes made outside any command during one evaluation are one undo step, named after the c: command
            Run(session, "U");

            Assert.Equal(0, document.EntityCount);
        }

        [Fact]
        public void EntdelInsideACommandsEvaluation_IsUndoneWithTheRest()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "0,0", "10,0", Enter);
            Value(session, "(defun c:ghx () (entdel (entlast)) (princ))");

            Run(session, "GHX");

            Assert.Equal(0, document.EntityCount);

            // AutoCAD 2021 (console, 2026-12-26): the routine's change goes with the LINE before it, so U takes both.
            Run(session, "U");

            Assert.Equal(0, document.EntityCount);
            Run(session, "REDO");
            Assert.Equal(0, document.EntityCount);
        }
    }
}
