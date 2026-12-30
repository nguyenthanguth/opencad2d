using System;
using System.IO;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a pick takes of groups after each way they change: the groups an object is in are kept from one pick to the next,
    /// and are read anew after any change of the drawing. Lines a (0, 0), b (0, 20), c (0, 40) and d (0, 60), a and b in G.
    /// </summary>
    public class GroupTakingAfterEditsTests
    {
        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed("(progn (princ \"\\n#V \") (prin1 " + form + ") (princ))");
            return session.History.Skip(before).Last(l => l.StartsWith("#V ", StringComparison.Ordinal)).Substring(3);
        }

        // The lines taken with each, by the pick a click makes and by ssget at its middle.
        private static string Taken(CadCommandSession session, int y)
        {
            string[] names = Value(session, "(w (ssget (list 5.0 " + y + ".0)))").Trim('"').Split(',');
            return string.Concat(names.OrderBy(n => n, StringComparer.Ordinal));
        }

        private static string Clicked(CadCommandSession session, string name)
        {
            string handle = Value(session, "(cdr (assoc 5 (entget " + name + ")))").Trim('"');
            return string.Concat(
                session
                    .Document.WithGroups(new[] { handle })
                    .Select(h =>
                        session.Document.FindEntity(h) is DxfLine line ? "abcd"[(int)line.StartPoint.Y / 20] : '?'
                    )
                    .OrderBy(c => c)
            );
        }

        private static CadCommandSession Grouped()
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1032"), "groups.dxf"));
            session.Feed("(setvar \"OSMODE\" 0)");
            session.Feed(
                "(defun ln (y) (entmakex (list '(0 . \"LINE\") (list 10 0.0 (float y) 0.0) (list 11 10.0 (float y) 0.0))))"
            );
            session.Feed("(progn (setq a (ln 0) b (ln 20) c (ln 40) d (ln 60)) (princ))");
            session.Feed("(command \"_.-GROUP\" \"_C\" \"G\" \"\" a b \"\")");
            session.Feed("(command \"_.ZOOM\" \"_C\" \"5,30\" 120)");
            session.Feed(
                "(defun w (s / i r e) (if s (progn (setq i 0 r \"\") (repeat (sslength s) (setq e (ssname s i) r (strcat r (cond ((eq e a) \"a,\") ((eq e b) \"b,\") ((eq e c) \"c,\") ((eq e d) \"d,\") (T \"?,\"))) i (1+ i))) r)))"
            );
            return session;
        }

        private static void Both(CadCommandSession session, string expected)
        {
            Assert.Equal(expected, Taken(session, 0));
            Assert.Equal(expected, Clicked(session, "a"));
        }

        [Fact]
        public void TheGroupsAfterAU_AreReadWithoutTheLibraryIndexingEveryEntityOfTheDrawing()
        {
            CadCommandSession session = Grouped();
            string a = Value(session, "(cdr (assoc 5 (entget a)))").Trim('"');
            session.Feed("(command \"_.ERASE\" d \"\")");
            session.Feed("U");
            DxfDatabase database = session.Document.Database;
            FieldInfo index = typeof(DxfDatabase).GetField("_entities", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(index);
            index.SetValue(database, null);

            // The first look-up of a handle in the library walks every block of the drawing, 450 ms for 38 000 entities,
            // which the first selection after a U paid.
            Assert.Equal(2, session.Document.WithGroups(new[] { a }).Count);
            Assert.Null(index.GetValue(database));
        }

        [Fact]
        public void APick_GoesByTheGroupAsItStands_AfterGroupEditsUndoAndRedo()
        {
            CadCommandSession session = Grouped();
            Both(session, "ab");

            session.Feed("(command \"_.-GROUP\" \"_A\" \"G\" c \"\")");
            Both(session, "abc");
            session.Feed("U");
            Both(session, "ab");
            session.Feed("REDO");
            Both(session, "abc");
            session.Feed("(command \"_.-GROUP\" \"_R\" \"G\" b \"\")");
            Both(session, "ac");
            session.Feed("(command \"_.-GROUP\" \"_S\" \"G\" \"_Y\")");
            Both(session, "a");
            session.Feed("(command \"_.-GROUP\" \"_S\" \"G\" \"_Y\")");
            Both(session, "ac");
            session.Feed("(command \"_.-GROUP\" \"_E\" \"G\")");
            Both(session, "a");
            session.Feed("U");
            Both(session, "ac");
        }

        [Fact]
        public void APick_GoesByTheGroupsAsTheyStand_AfterAGroupIsMadeErasedOrPurged()
        {
            CadCommandSession session = Grouped();
            Both(session, "ab");

            session.Feed("(command \"_.-GROUP\" \"_C\" \"H\" \"\" a c \"\")");
            Both(session, "abc");
            // PICKSTYLE 0, so that the line alone is erased and not its group H with it.
            session.Feed("(command \"_.SETVAR\" \"PICKSTYLE\" 0 \"_.ERASE\" c \"\" \"_.SETVAR\" \"PICKSTYLE\" 1)");
            Both(session, "ab");
            session.Feed("OOPS");
            Both(session, "abc");
            session.Feed("(command \"_.UNDO\" \"_M\")");
            session.Feed("(command \"_.PURGE\" \"_G\" \"*\" \"_N\")");
            Both(session, "abc");
            session.Feed("(command \"_.-GROUP\" \"_E\" \"H\")");
            session.Feed("(command \"_.-GROUP\" \"_E\" \"G\")");
            Both(session, "a");
            session.Feed("(command \"_.UNDO\" \"_B\")");
            Both(session, "abc");
        }

        [Fact]
        public void APick_GoesByTheDrawingItIsMadeIn_AfterChangesThroughTheLibrary()
        {
            CadCommandSession session = Grouped();
            Both(session, "ab");
            var group = (DxfGroup)session.Document.Database.GroupDictionary.GetAt("G");

            group.Append(session.Document.Database.ModelSpace.OfType<DxfLine>().Last());
            Both(session, "abd");
            group.RemoveAt(1);
            Both(session, "ad");
            group.Selectable = false;
            Both(session, "a");
            group.Selectable = true;
            group.Erase();
            Both(session, "a");
        }
    }
}
