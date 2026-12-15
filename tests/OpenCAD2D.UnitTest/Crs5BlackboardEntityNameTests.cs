using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An entity name is valid in its own drawing only. AutoCAD 2021 (accoreconsole, stdin) refuses it on the blackboard and in
    /// <c>vl-propagate</c>, alone or inside a list, with <c>Visual LISP: Illegal inter-doc import/export object &lt;Entity name:
    /// ...&gt;</c>, and leaves the old value of the name as it was. A name that crossed would be read in the other drawing as the
    /// object with the same handle there, and <c>entdel</c> would erase that one.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class Crs5BlackboardEntityNameTests : System.IDisposable
    {
        private const string Refused = "; error: Visual LISP: Illegal inter-doc import/export object <Entity name: ";

        public Crs5BlackboardEntityNameTests()
        {
            LispApplication.Reset();
        }

        public void Dispose() => LispApplication.Reset();

        private static string Out(LispInterpreter lisp, string expression) => lisp.Run(expression).Output;

        private static LispInterpreter DrawingWithALine()
        {
            LispInterpreter lisp = Session(Blank()).Lisp;
            Assert.StartsWith(
                "<Entity name: ",
                Out(lisp, "(setq e (entmakex '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 5.0 5.0 0.0))))")
            );
            return lisp;
        }

        [Fact]
        public void AnEntityNameOnTheBlackboard_IsRefused_AloneOrInAList_AndTheOldValueStays()
        {
            LispInterpreter lisp = DrawingWithALine();

            Assert.Equal("5", Out(lisp, "(vl-bb-set 'crs5keep 5)"));
            Assert.StartsWith(Refused, Out(lisp, "(vl-bb-set 'crs5keep e)"));
            Assert.Equal("5", Out(lisp, "(vl-bb-ref 'crs5keep)"));
            Assert.StartsWith(Refused, Out(lisp, "(vl-bb-set 'crs5list (list 1 (list e)))"));
            Assert.Equal("nil", Out(lisp, "(vl-bb-ref 'crs5list)"));
        }

        [Fact]
        public void AnEntityNameInPropagate_IsRefused_AndTheOtherDrawingDoesNotGetIt()
        {
            LispInterpreter drawingA = DrawingWithALine();
            LispInterpreter drawingB = DrawingWithALine();

            Out(drawingA, "(setq crs5ename e)");
            Assert.StartsWith(Refused, Out(drawingA, "(vl-propagate 'crs5ename)"));

            // The drawing B has an entity of its own with the same handle: it is still there, and B has no name from A.
            Assert.Equal("nil", Out(drawingB, "(boundp 'crs5ename)"));
            Assert.Equal("T", Out(drawingB, "(if (entget e) T nil)"));
        }

        [Fact]
        public void ValuesThatAreNotEntityNames_StillCross()
        {
            LispInterpreter lisp = DrawingWithALine();

            Assert.Equal("(1 \"a\" B)", Out(lisp, "(vl-bb-set 'crs5ok '(1 \"a\" b))"));
            Assert.Equal("(1 \"a\" B)", Out(lisp, "(vl-bb-ref 'crs5ok)"));
        }
    }
}
