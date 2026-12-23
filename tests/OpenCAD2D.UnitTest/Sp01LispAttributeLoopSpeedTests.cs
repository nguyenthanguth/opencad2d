using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A loop of <c>entmod</c> over the attributes of a block reference or the vertices of a polyline, on a drawing of 2 000
    /// block definitions of 100 lines each: an attribute or a vertex is found by its handle in an index of what no space lists
    /// directly, which every write to the drawing used to make again whole (each of the 200 000 items of the block
    /// definitions), so that 50 edits walked 200 000 items fifty times. The index is kept across edits now and made again only
    /// for a handle it does not know: 50 edits of attributes took 1.7 s and take 0.08 s, 1 000 edits of the vertices of a heavy
    /// polyline 38 s and 2.0 s (2 ms an edit, the cost of the edit itself). The first edit, which
    /// makes the index once, and the drawing are made before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Sp01LispAttributeLoopSpeedTests : IDisposable
    {
        private const int Blocks = 2000;
        private const int LinesPerBlock = 100;
        private const int Attributes = 50;
        private const int Vertices = 1000;

        public void Dispose() => WaitingRoutines.EndAll();

        /// <summary>
        /// 2 000 blocks of 100 lines each; the first holds 50 attribute definitions and is placed once in model space, with its 50
        /// attributes reading OLD.
        /// </summary>
        private static DxfDatabase Heavy(int blocks, int attributes)
        {
            var db = new DxfDatabase("AC1027");
            DxfBlockTableRecord title = null;
            var definitions = new DxfAttributeDefinition[attributes];

            for (int b = 0; b < blocks; b++)
            {
                var block = new DxfBlockTableRecord { Name = "B" + b, Origin = new GeoPoint3(0, 0, 0) };
                db.BlockTable.Add(block);

                for (int i = 0; i < LinesPerBlock; i++)
                {
                    block.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 5, 0)));
                }

                if (b == 0)
                {
                    title = block;

                    for (int a = 0; a < attributes; a++)
                    {
                        definitions[a] = new DxfAttributeDefinition(
                            new GeoPoint3(0, -10 * a, 0),
                            "V",
                            "T" + a,
                            "Tag " + a,
                            null
                        );
                        block.AppendEntity(definitions[a]);
                    }
                }
            }

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), title);
            db.ModelSpace.AppendEntity(insert);

            for (int a = 0; a < attributes; a++)
            {
                var attribute = new DxfAttributeReference();
                attribute.SetAttributeFromBlock(definitions[a], insert.BlockTransform);
                attribute.TextString = "OLD";
                insert.AttributeCollection.AppendAttribute(attribute);
            }

            return db;
        }

        internal static CadCommandSession WithAttributes(int blocks, int attributes) =>
            Session(CadDocument.From(Heavy(blocks, attributes), "sp01.dxf"));

        /// <summary>The attributes of the only INSERT, each given the text X, as a title block is filled in; the count of them.</summary>
        private const string FillAttributes =
            "(progn (setq e (entnext (entlast)) n 0)"
            + " (while (and e (= \"ATTRIB\" (cdr (assoc 0 (setq d (entget e))))))"
            + "   (entmod (subst (cons 1 \"X\") (assoc 1 d) d)) (setq n (1+ n) e (entnext e)))"
            + " n)";

        /// <summary>A heavy polyline of 1 000 vertices made by entmake, its entity name kept in <c>p</c>.</summary>
        private static void MakeHeavyPolyline(CadCommandSession session)
        {
            Value(
                session,
                "(progn (entmake '((0 . \"POLYLINE\") (66 . 1) (70 . 0))) (setq i 0)"
                    + " (while (< i "
                    + Vertices
                    + ") (entmake (list '(0 . \"VERTEX\") (list 10 (float i) 0.0 0.0))) (setq i (1+ i)))"
                    + " (entmake (quote ((0 . \"SEQEND\")))) (setq p (entlast)) t)"
            );
        }

        /// <summary>Raises the 1 000 vertices of the polyline <c>p</c> by 5; the count of them.</summary>
        private const string RaiseVertices =
            "(progn (setq e (entnext p) n 0)"
            + " (while (and e (= \"VERTEX\" (cdr (assoc 0 (setq d (entget e))))))"
            + "   (entmod (subst (list 10 (cadr (assoc 10 d)) 5.0 0.0) (assoc 10 d) d)) (setq n (1+ n) e (entnext e)))"
            + " n)";

        /// <summary>The drawing of the attribute loop, with the index of the definitions made by a first edit, which the clock does not count.</summary>
        internal static CadCommandSession AttributesDrawn()
        {
            CadCommandSession session = WithAttributes(Blocks, Attributes);
            Value(
                session,
                "(progn (setq e (entnext (entlast)) d (entget e)) (entmod (subst (cons 1 \"FIRST\") (assoc 1 d) d)))"
            );
            return session;
        }

        internal static void FillTheAttributes(CadCommandSession session) =>
            Assert.Equal(Attributes.ToString(), Value(session, FillAttributes));

        /// <summary>The drawing of the vertex loop, with the index of the definitions made by a first edit, which the clock does not count.</summary>
        internal static CadCommandSession VerticesDrawn()
        {
            CadCommandSession session = WithAttributes(Blocks, 0);
            MakeHeavyPolyline(session);
            Value(
                session,
                "(progn (setq d (entget (entnext p))) (entmod (subst (list 10 0.0 1.0 0.0) (assoc 10 d) d)))"
            );
            return session;
        }

        internal static void RaiseTheVertices(CadCommandSession session) =>
            Assert.Equal(Vertices.ToString(), Value(session, RaiseVertices));

        [Fact]
        public void FiftyEntmodsOfTheAttributesOfABlockReference_DoNotWalkTheBlockDefinitionsEachTime() =>
            SpeedGuard.AssertWithin(0.25, AttributesDrawn, FillTheAttributes);

        [Fact]
        public void ThousandEntmodsOfTheVerticesOfAHeavyPolyline_DoNotWalkTheBlockDefinitionsEachTime() =>
            SpeedGuard.AssertWithin(6.0, VerticesDrawn, RaiseTheVertices);

        [Fact]
        public void EntgetAfterEntmodOfAnAttribute_GivesTheNewTextAndKeepsTheOthers()
        {
            CadCommandSession session = WithAttributes(20, 5);
            Assert.Equal("5", Value(session, FillAttributes));

            Assert.Equal(
                "(\"X\" \"X\" \"X\" \"X\" \"X\")",
                Value(
                    session,
                    "(progn (setq e (entnext (entlast)) l nil)"
                        + " (while (and e (= \"ATTRIB\" (cdr (assoc 0 (entget e)))))"
                        + "   (setq l (cons (cdr (assoc 1 (entget e))) l) e (entnext e)))"
                        + " (reverse l))"
                )
            );

            // The text of one attribute is changed again, and only that one.
            Value(session, "(setq e (entnext (entlast)) d (entget e))");
            Value(session, "(entmod (subst (cons 1 \"Y\") (assoc 1 d) d))");
            Assert.Equal("\"Y\"", Value(session, "(cdr (assoc 1 (entget e)))"));
            Assert.Equal("\"X\"", Value(session, "(cdr (assoc 1 (entget (entnext e))))"));
        }

        /// <summary>The drawing of the vertex loop with every vertex changed once already, as a second run of the same routine finds it.</summary>
        private static CadCommandSession VerticesRaised()
        {
            CadCommandSession session = VerticesDrawn();
            RaiseTheVertices(session);
            return session;
        }

        /// <summary>
        /// A vertex entmod has changed lists no group 70 of its own, so entget reads the POLYLINE's: read whole, with all its
        /// vertices, for each one, 1 000 vertices took 5 s and 4 000 took 78 s.
        /// </summary>
        [Fact]
        public void ASecondPassOfEntmodsOfTheVerticesOfAHeavyPolyline_TakesAsLongAsTheFirst() =>
            SpeedGuard.AssertWithin(2.0, VerticesRaised, RaiseTheVertices);

        [Fact]
        public void TheVerticesOfAHeavyPolyline_TakeTheirNewPointsAndStayInOrder()
        {
            CadCommandSession session = WithAttributes(20, 0);
            MakeHeavyPolyline(session);
            Assert.Equal(Vertices.ToString(), Value(session, RaiseVertices));

            Assert.Equal(
                "((0.0 5.0 0.0) (499.0 5.0 0.0) (999.0 5.0 0.0))",
                Value(
                    session,
                    "(progn (setq e (entnext p) k 0 l nil)"
                        + " (while (and e (= \"VERTEX\" (cdr (assoc 0 (entget e)))))"
                        + "   (if (member k '(0 499 999)) (setq l (cons (cdr (assoc 10 (entget e))) l)))"
                        + "   (setq k (1+ k) e (entnext e)))"
                        + " (reverse l))"
                )
            );
        }

        [Fact]
        public void TheEntitiesOfABlockMadeByEntmakeAfterTheIndexWasMade_AreFoundAndChanged()
        {
            CadCommandSession session = WithAttributes(20, 5);

            // The index of the records of the definitions is made by the first look at an attribute, and kept after the writes.
            Assert.Equal("5", Value(session, FillAttributes));

            Value(
                session,
                "(progn (entmake '((0 . \"BLOCK\") (2 . \"NEWB\") (70 . 0) (10 0.0 0.0 0.0)))"
                    + " (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 5.0 0.0 0.0)))"
                    + " (entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 2.0)))"
                    + " (entmake '((0 . \"ENDBLK\"))) t)"
            );
            Value(session, "(setq b (tblobjname \"BLOCK\" \"NEWB\") l (entnext b) c (entnext l))");

            // The two entities of a block defined after the index was made are found and changed.
            Assert.Equal("\"LINE\"", Value(session, "(cdr (assoc 0 (entget l)))"));
            Assert.Equal("\"CIRCLE\"", Value(session, "(cdr (assoc 0 (entget c)))"));
            Value(session, "(entmod (list (cons -1 l) '(62 . 1)))");
            Value(session, "(entmod (list (cons -1 c) '(40 . 3.5)))");
            Assert.Equal("1", Value(session, "(cdr (assoc 62 (entget l)))"));
            Assert.Equal("3.5", Value(session, "(cdr (assoc 40 (entget c)))"));

            // The attributes found before are still found, and changed again.
            Assert.Equal("5", Value(session, FillAttributes));
        }
    }
}
