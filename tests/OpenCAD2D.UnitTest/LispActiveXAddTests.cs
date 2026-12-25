using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The <c>Add</c> methods of a block that make the rest of the drawing's objects, and the <c>Documents</c>,
    /// <c>Preferences</c> and <c>Dictionaries</c> of the object model. accoreconsole has no object model: the parameters are
    /// those of AutoCAD 2021's type library, and what is made is compared by <c>entget</c> with what the command makes.
    /// </summary>
    public sealed class LispActiveXAddTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Loaded()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)) ms (vla-get-ModelSpace doc))");
            Value(session, "(defun p (x y) (vlax-3d-point x y 0.0))");
            Value(
                session,
                "(defun pts (l) (vlax-safearray-fill (vlax-make-safearray vlax-vbdouble (cons 0 (1- (length l)))) l))"
            );
            Value(
                session,
                "(defun objs (l) (vlax-safearray-fill (vlax-make-safearray vlax-vbobject (cons 0 (1- (length l)))) l))"
            );
            // The data of the last object, without what differs from one object to the next.
            Value(
                session,
                "(defun data () (vl-remove-if '(lambda (x) (member (car x) '(-1 2 5 330 360 102))) (entget (entlast))))"
            );
            return session;
        }

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form.Length > 0 && form[0] != '(' && form[0] != '!' ? "!" + form : form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static void SameAsTheCommand(CadCommandSession session, string command, string method)
        {
            Value(session, command);
            string expected = Value(session, "(data)");
            Value(session, "(command \"_.ERASE\" (entlast) \"\")");
            string made = Value(session, method);
            Assert.DoesNotContain("error", made);
            string actual = Value(session, "(data)");
            Assert.True(expected == actual, expected + "\n" + actual);
        }

        [Fact]
        public void AddSpline_MakesTheSplineOfTheSPLINECommandThroughTheSamePoints()
        {
            SameAsTheCommand(
                Loaded(),
                "(command \"_.SPLINE\" \"0,0\" \"10,10\" \"20,0\" \"\" \"\" \"\")",
                "(vla-AddSpline ms (pts '(0 0 0 10 10 0 20 0 0)) (p 0 0) (p 0 0))"
            );
        }

        [Fact]
        public void AddMInsertBlock_MakesTheObjectOfMINSERT()
        {
            CadCommandSession session = Loaded();
            Value(session, "(command \"_.LINE\" \"0,0\" \"1,1\" \"\")");
            Value(session, "(command \"_.-BLOCK\" \"B1\" \"0,0\" (entlast) \"\")");

            SameAsTheCommand(
                session,
                "(command \"_.MINSERT\" \"B1\" \"5,5\" 1 1 0 2 3 10 20)",
                "(vla-AddMInsertBlock ms (p 5 5) \"B1\" 1.0 1.0 1.0 0.0 2 3 10 20)"
            );
        }

        [Fact]
        public void AddMInsertBlock_RefusesANameThatIsNoBlockAndACountOfNone()
        {
            CadCommandSession session = Loaded();

            Assert.Contains(
                "Key not found",
                Value(session, "(vla-AddMInsertBlock ms (p 0 0) \"NOSUCH\" 1.0 1.0 1.0 0.0 2 3 10 20)")
            );
            Assert.Contains(
                "error",
                Value(session, "(vla-AddMInsertBlock ms (p 0 0) \"NOSUCH\" 1.0 1.0 1.0 0.0 0 3 10 20)")
            );
        }

        [Fact]
        public void AddMLine_MakesTheMultilineOfMLINE()
        {
            SameAsTheCommand(
                Loaded(),
                "(command \"_.MLINE\" \"0,0\" \"10,0\" \"10,10\" \"\")",
                "(vla-AddMLine ms (pts '(0 0 0 10 0 0 10 10 0)))"
            );
        }

        [Fact]
        public void Add3DFaceAndAdd3DPoly_HoldThePointsGiven()
        {
            CadCommandSession session = Loaded();

            Value(session, "(vla-Add3DFace ms (p 0 0) (p 10 0) (p 10 10) (p 0 10))");
            Assert.Equal("\"3DFACE\"", Value(session, "(cdr (assoc 0 (entget (entlast))))"));
            Assert.Equal("(10.0 10.0 0.0)", Value(session, "(cdr (assoc 12 (entget (entlast))))"));
            Assert.Equal("(0.0 10.0 0.0)", Value(session, "(cdr (assoc 13 (entget (entlast))))"));

            Value(session, "(setq poly (vla-Add3DPoly ms (pts '(0 0 0 10 0 5 10 10 0))))");
            Assert.Equal("\"AcDb3dPolyline\"", Value(session, "(vla-get-ObjectName poly)"));
            Assert.Equal("8", Value(session, "(cdr (assoc 70 (entget (vlax-vla-object->ename poly))))"));
            Value(session, "(setq v (entnext (entnext (vlax-vla-object->ename poly))))");
            Assert.Equal("(10.0 0.0 5.0)", Value(session, "(cdr (assoc 10 (entget v)))"));
        }

        [Fact]
        public void AddTable_MakesATableOfTheRowsAndColumnsGivenWithItsPicture()
        {
            CadCommandSession session = Loaded();

            Value(session, "(vla-AddTable ms (p 0 0) 4 3 9.0 30.0)");
            Assert.Equal("\"ACAD_TABLE\"", Value(session, "(cdr (assoc 0 (entget (entlast))))"));
            Assert.Equal("4", Value(session, "(cdr (assoc 91 (entget (entlast))))"));
            Assert.Equal("3", Value(session, "(cdr (assoc 92 (entget (entlast))))"));
            Assert.Equal("T", Value(session, "(wcmatch (cdr (assoc 2 (entget (entlast)))) \"`*T*\")"));
        }

        [Theory]
        [InlineData(0, 0, 0)]
        [InlineData(2, 1, 0)]
        [InlineData(3, 1, 1)]
        public void AddLeader_HasTheArrowAndTheSplineOfItsType(int type, int arrow, int spline)
        {
            CadCommandSession session = Loaded();
            Value(session, "(setq note (vla-AddMText ms (p 20 20) 10.0 \"N\"))");

            Value(session, "(vla-AddLeader ms (pts '(0 0 0 10 10 0 20 20 0)) note " + type + ")");
            Assert.Equal("\"LEADER\"", Value(session, "(cdr (assoc 0 (entget (entlast))))"));
            Assert.Equal(arrow.ToString(), Value(session, "(cdr (assoc 71 (entget (entlast))))"));
            Assert.Equal(spline.ToString(), Value(session, "(cdr (assoc 72 (entget (entlast))))"));
            Assert.Equal(
                "T",
                Value(session, "(eq (cdr (assoc 340 (entget (entlast)))) (vlax-vla-object->ename note))")
            );
        }

        [Fact]
        public void TheDimensions_MeasureWhatTheirPointsGive()
        {
            CadCommandSession session = Loaded();

            Value(session, "(setq a (vla-AddDimAngular ms (p 0 0) (p 10 0) (p 0 10) (p 5 5)))");
            Assert.Equal("\"AcDb2LineAngularDimension\"", Value(session, "(vla-get-ObjectName a)"));
            Assert.Equal(
                "\"1.5708\"",
                Value(session, "(rtos (cdr (assoc 42 (entget (vlax-vla-object->ename a)))) 2 4)")
            );

            Value(session, "(setq b (vla-AddDim3PointAngular ms (p 0 0) (p 10 0) (p 0 10) (p 5 5)))");
            Assert.Equal("\"AcDb3PointAngularDimension\"", Value(session, "(vla-get-ObjectName b)"));
            Assert.Equal(
                "\"1.5708\"",
                Value(session, "(rtos (cdr (assoc 42 (entget (vlax-vla-object->ename b)))) 2 4)")
            );

            Value(session, "(setq c (vla-AddDimOrdinate ms (p 10 20) (p 10 30) :vlax-true))");
            Assert.Equal("\"AcDbOrdinateDimension\"", Value(session, "(vla-get-ObjectName c)"));
            Assert.Equal("10.0", Value(session, "(cdr (assoc 42 (entget (vlax-vla-object->ename c))))"));

            Value(session, "(setq d (vla-AddDimArc ms (p 0 0) (p 10 0) (p 0 10) (p 9 9)))");
            Assert.Equal("\"AcDbArcDimension\"", Value(session, "(vla-get-ObjectName d)"));
            Assert.Equal(
                "\"15.708\"",
                Value(session, "(rtos (cdr (assoc 42 (entget (vlax-vla-object->ename d)))) 2 3)")
            );
        }

        [Fact]
        public void AddDimOrdinate_MakesTheDimensionOfDIMORDINATE()
        {
            CadCommandSession session = Loaded();
            Value(
                session,
                "(defun data () (vl-remove-if '(lambda (x) (member (car x) '(-1 2 5 11 330 360 102))) (entget (entlast))))"
            );
            SameAsTheCommand(
                session,
                "(command \"_.DIMORDINATE\" \"10,20\" \"_X\" \"10,30\")",
                "(vla-AddDimOrdinate ms (p 10 20) (p 10 30) :vlax-true)"
            );
        }

        [Fact]
        public void AHatch_TakesItsLoopsAndFollowsThem()
        {
            CadCommandSession session = Loaded();
            Value(session, "(setq outer (vla-AddCircle ms (p 0 0) 10.0) inner (vla-AddCircle ms (p 0 0) 5.0))");
            Value(session, "(setq h (vla-AddHatch ms 1 \"ANSI31\" :vlax-true))");

            Assert.DoesNotContain("error", Value(session, "(vla-AppendOuterLoop h (objs (list outer)))"));
            Assert.DoesNotContain("error", Value(session, "(vla-AppendInnerLoop h (objs (list inner)))"));
            Assert.DoesNotContain("error", Value(session, "(vla-Evaluate h)"));
            Value(session, "(setq e (entget (vlax-vla-object->ename h)))");
            Assert.Equal("2", Value(session, "(cdr (assoc 91 e))"));
            Assert.Equal("1", Value(session, "(cdr (assoc 71 e))"));
            Assert.Equal("\"ANSI31\"", Value(session, "(cdr (assoc 2 e))"));
            // The hatch follows the circle it was made of.
            Value(session, "(vla-put-Radius outer 20.0)");
            Assert.Equal("20.0", Value(session, "(cdr (assoc 40 (entget (vlax-vla-object->ename h))))"));
        }

        [Fact]
        public void Documents_HoldsTheDrawingTheRoutineRunsIn()
        {
            CadCommandSession session = Loaded();
            Value(session, "(setq docs (vla-get-Documents (vlax-get-acad-object)))");

            Assert.Equal("1", Value(session, "(vla-get-Count docs)"));
            Assert.Equal(Value(session, "(vla-get-Name doc)"), Value(session, "(vla-get-Name (vla-Item docs 0))"));
            Assert.Equal("1", Value(session, "(progn (setq n 0) (vlax-for d docs (setq n (1+ n))) n)"));
        }

        [Fact]
        public void Preferences_ReadTheSettingsAndChangeTheVariables()
        {
            CadCommandSession session = Loaded();
            Value(session, "(setq prefs (vla-get-Preferences (vlax-get-acad-object)))");
            Value(session, "(setq sel (vla-get-Selection prefs) files (vla-get-Files prefs))");

            Value(session, "(vla-put-GripSize sel 7)");
            Assert.Equal("7", Value(session, "(getvar \"GRIPSIZE\")"));
            Assert.Equal("7", Value(session, "(vla-get-GripSize sel)"));
            Value(session, "(vla-put-PickFirst sel :vlax-false)");
            Assert.Equal("0", Value(session, "(getvar \"PICKFIRST\")"));
            Assert.Equal(":vlax-false", Value(session, "(vla-get-PickFirst sel)"));
            Assert.Equal("#<VLA-OBJECT", Value(session, "(vla-get-Display prefs)").Substring(0, 12));
            Assert.Equal("STR", Value(session, "(type (vla-get-SupportPath files))"));
            Assert.Equal("STR", Value(session, "(type (vla-get-PrinterStyleSheetPath files))"));
            Assert.Equal("STR", Value(session, "(type (vla-get-TempFilePath files))"));
            Assert.Equal("STR", Value(session, "(type (vla-get-TemplateDwgPath files))"));
        }

        [Fact]
        public void Dictionaries_AreThoseOfTheNamedObjectDictionary()
        {
            CadCommandSession session = Loaded();
            Value(session, "(setq dicts (vla-get-Dictionaries doc))");

            Value(session, "(setq mine (vla-Add dicts \"MYDICT\"))");
            Assert.Equal("\"MYDICT\"", Value(session, "(vla-get-Name mine)"));
            Assert.Equal("0", Value(session, "(vla-get-Count mine)"));
            Assert.Equal("T", Value(session, "(if (dictsearch (namedobjdict) \"MYDICT\") T)"));
            Assert.Equal("\"MYDICT\"", Value(session, "(vla-get-Name (vla-Item dicts \"mydict\"))"));
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(progn (setq n nil) (vlax-for d dicts (if (= (type d) 'VLA-OBJECT) (setq n (1+ (if n n 0))))) (= n (vla-get-Count dicts)))"
                )
            );
            Assert.Contains("Key not found", Value(session, "(vla-Item dicts \"NOSUCH\")"));
        }

        [Fact]
        public void AnAttributeDefinition_HasItsAlignment()
        {
            CadCommandSession session = Loaded();
            Value(session, "(setq a (vla-AddAttribute ms 2.5 0 \"Name\" (p 0 0) \"TAG\" \"V\"))");

            Assert.Equal("0", Value(session, "(vla-get-Alignment a)"));
            Value(session, "(vla-put-Alignment a 10)");
            Assert.Equal("10", Value(session, "(vla-get-Alignment a)"));
            Value(session, "(vla-put-TextAlignmentPoint a (p 5 5))");
            Assert.Equal(
                "(5.0 5.0 0.0)",
                Value(session, "(vlax-safearray->list (vlax-variant-value (vla-get-TextAlignmentPoint a)))")
            );
        }
    }
}
