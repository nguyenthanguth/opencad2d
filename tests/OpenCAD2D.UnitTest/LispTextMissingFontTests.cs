using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A justified TEXT whose font is not found has its first point (group 10) in one way, whoever writes it: where the TEXT
    /// command puts it, by the words as they are drawn. AutoCAD 2021 measures such a text by the font it draws it in (FONTALT)
    /// in TEXT, <c>entmake</c>, <c>entmod</c> and <c>setpropertyvalue</c> alike: HELLO 10 high held at (0, 0) by its centre has
    /// its first point at -21.6667, and HELLOWORLD at -46.4286.
    /// </summary>
    public class LispTextMissingFontTests
    {
        private static readonly Tolerance Near = new Tolerance(1E-6, 1E-6);

        // TEXT justification keyword, entity groups 72 and 73.
        public static IEnumerable<object[]> Justifications() =>
            new[]
            {
                new object[] { "C", 1, 0 },
                new object[] { "R", 2, 0 },
                new object[] { "M", 4, 0 },
                new object[] { "TL", 0, 3 },
                new object[] { "TC", 1, 3 },
                new object[] { "TR", 2, 3 },
                new object[] { "ML", 0, 2 },
                new object[] { "MC", 1, 2 },
                new object[] { "MR", 2, 2 },
                new object[] { "BL", 0, 1 },
                new object[] { "BC", 1, 1 },
                new object[] { "BR", 2, 1 },
            };

        private static (CadCommandSession, CadDocument) Drawing()
        {
            CadDocument document = Blank();
            NoFont(document);
            return (Session(document), document);
        }

        private static DxfDBText Typed(
            CadCommandSession session,
            CadDocument document,
            string justify,
            string words,
            double height
        )
        {
            Run(session, "TEXT", "J", justify, "0,0", height.ToString(CultureInfo.InvariantCulture), "0", words, Enter);
            return document.Database.ModelSpace.OfType<DxfDBText>().Last();
        }

        private static void Matches(DxfDBText expected, DxfDBText actual)
        {
            Assert.True(
                expected.Position.DistanceTo(actual.Position) <= Near.EqualPoint,
                "first point " + actual.Position + ", the TEXT command's " + expected.Position
            );
        }

        private static string Lisp(CadCommandSession session, string form) => LispEntityTests.Value(session, form);

        [Theory]
        [MemberData(nameof(Justifications))]
        public void EntmodOfTheWords_PutsTheFirstPoint_WhereTextWould(string justify, int across, int up)
        {
            _ = across;
            _ = up;
            (CadCommandSession session, CadDocument document) = Drawing();
            DxfDBText first = Typed(session, document, justify, "HELLO", 10);
            string handle = first.Handle;

            Lisp(session, "(setq e (entlast))");
            Lisp(session, "(setq l (entget e))");
            Lisp(session, "(entmod (subst (cons 1 \"HELLOWORLD\") (assoc 1 l) l))");
            var changed = (DxfDBText)document.FindEntity(handle);
            DxfDBText wanted = Typed(session, document, justify, "HELLOWORLD", 10);

            Matches(wanted, changed);
        }

        [Theory]
        [MemberData(nameof(Justifications))]
        public void EntmakeAndTheHeight_PutTheFirstPoint_WhereTextWould(string justify, int across, int up)
        {
            (CadCommandSession session, CadDocument document) = Drawing();
            Lisp(
                session,
                "(entmake '((0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . 10.0) (1 . \"HELLOWORLD\") (11 0.0 0.0 0.0) (72 . "
                    + across
                    + ") (73 . "
                    + up
                    + ")))"
            );
            DxfDBText made = document.Database.ModelSpace.OfType<DxfDBText>().Last();
            DxfDBText wanted = Typed(session, document, justify, "HELLOWORLD", 10);
            Matches(wanted, made);

            Lisp(session, "(setq e (entlast))");
            Lisp(session, "(setq l (entget e))");
            Lisp(session, "(entmod (subst (cons 40 20.0) (assoc 40 l) l))");
            var taller = (DxfDBText)document.FindEntity(wanted.Handle);
            DxfDBText wantedTaller = Typed(session, document, justify, "HELLOWORLD", 20);
            Matches(wantedTaller, taller);
        }

        [Theory]
        [MemberData(nameof(Justifications))]
        public void TheProperty_AndTheObjectModel_PutTheFirstPoint_WhereTextWould(string justify, int across, int up)
        {
            _ = across;
            _ = up;
            (CadCommandSession session, CadDocument document) = Drawing();
            string byProperty = Typed(session, document, justify, "HELLO", 10).Handle;
            Lisp(session, "(setpropertyvalue (entlast) \"TextString\" \"HELLOWORLD\")");
            string byObject = Typed(session, document, justify, "HELLO", 10).Handle;
            Lisp(session, "(vl-load-com)");
            Lisp(session, "(vla-put-TextString (vlax-ename->vla-object (entlast)) \"HELLOWORLD\")");
            string byPalette = Typed(session, document, justify, "HELLO", 10).Handle;
            CadPropertyEditor.Set(document, new[] { byPalette }, "Contents", "HELLOWORLD");
            DxfDBText wanted = Typed(session, document, justify, "HELLOWORLD", 10);

            Matches(wanted, (DxfDBText)document.FindEntity(byProperty));
            Matches(wanted, (DxfDBText)document.FindEntity(byObject));
            Matches(wanted, (DxfDBText)document.FindEntity(byPalette));
        }

        // An annotative text at 1:1 and 1:10 has a place of its words at each scale, and its record's is that of 1:1. By
        // entmod each is placed anew; setpropertyvalue left the record's, the object model and the palette that of 1:10.
        [Theory]
        [InlineData("property", "TextString", "1:1")]
        [InlineData("property", "TextString", "X10")]
        [InlineData("property", "Height", "1:1")]
        [InlineData("object", "TextString", "1:1")]
        [InlineData("object", "TextString", "X10")]
        [InlineData("object", "Height", "1:1")]
        [InlineData("palette", "TextString", "1:1")]
        [InlineData("palette", "TextString", "X10")]
        public void AnAnnotativeText_IsPlacedAtEveryScale_AsEntmodPlacesIt(string way, string what, string current)
        {
            string wanted = Placed("entmod", what, current);

            Assert.Equal(wanted, Placed(way, what, current));
        }

        // The first point listed at 1:1 and at 1:10 after a change of a text's words or height.
        private static string Placed(string way, string what, string current)
        {
            (CadCommandSession session, CadDocument document) = Drawing();
            Lisp(session, "(progn (command \"-SCALELISTEDIT\" \"A\" \"X10\" \"1:10\" \"E\") (vl-load-com))");
            Lisp(
                session,
                "(entmake '((0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"HELLO\") (11 100.0 50.0 0.0) (72 . 1) (73 . 2)))"
            );
            string handle = document.Database.ModelSpace.OfType<DxfDBText>().Last().Handle;
            CadPropertyEditor.Set(document, new[] { handle }, "Annotative", "Yes");
            Lisp(session, "(progn (setq e (entlast)) (command \"-OBJECTSCALE\" e \"\" \"A\" \"X10\" \"\"))");
            Lisp(session, "(setvar \"CANNOSCALE\" \"" + current + "\")");

            bool words = what == "TextString";
            string value =
                words ? "\"HELLOWORLD\""
                : current == "1:1" ? "5.0"
                : "50.0";

            switch (way)
            {
                case "entmod":
                    int code = words ? 1 : 40;
                    Lisp(
                        session,
                        "(progn (setq d (entget e)) (entmod (subst (cons "
                            + code
                            + " "
                            + value
                            + ") (assoc "
                            + code
                            + " d) d)))"
                    );
                    break;
                case "property":
                    Lisp(session, "(setpropertyvalue e \"" + what + "\" " + value + ")");
                    break;
                case "object":
                    Lisp(session, "(vla-put-" + what + " (vlax-ename->vla-object e) " + value + ")");
                    break;
                default:
                    CadPropertyEditor.Set(document, new[] { handle }, "Contents", "HELLOWORLD");
                    break;
            }

            var listed = new List<string>();

            foreach (string scale in new[] { "1:1", "X10" })
            {
                Lisp(session, "(setvar \"CANNOSCALE\" \"" + scale + "\")");
                listed.Add(
                    Lisp(
                        session,
                        "(list (cdr (assoc 10 (entget e))) (cdr (assoc 1 (entget e))) (cdr (assoc 40 (entget e))))"
                    )
                );
            }

            return string.Join(" | ", listed);
        }
    }
}
