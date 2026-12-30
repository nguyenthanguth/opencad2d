using System;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What the app does otherwise since the library of G57 to G59 (M34).</summary>
    public sealed class LibraryOfG57ToG59Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static DxfTextStyleTableRecord Arial(CadDocument document)
        {
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTE", FileName = "arial.ttf" });
            DxfTextStyleTableRecord style = document.Database.TextStyleTable["NOTE"];
            style.Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
            return style;
        }

        // AutoCAD 2021 (M34, G59's acad/r4): entmod of a style's group 3 keeps the typeface.
        [Fact]
        public void AnEntmodOfAStylesFontFile_KeepsItsTypeface()
        {
            CadDocument document = Blank();
            Arial(document);
            CadCommandSession session = Session(document);
            Run(session, "REGEN");
            LispEntityTests.Value(session, "(setq e (tblobjname \"STYLE\" \"NOTE\"))");

            string answer = LispEntityTests.Value(
                session,
                "(entmod (append (entget e) (list (cons 3 \"romans.shx\"))))"
            );

            Assert.NotEqual("nil", answer);
            DxfTextStyleTableRecord style = document.Database.TextStyleTable["NOTE"];
            Assert.Equal("romans.shx", style.FileName);
            Assert.Equal("Arial", style.Font.TypeFace);

            Run(session, "U");
            Assert.Equal("arial.ttf", document.Database.TextStyleTable["NOTE"].FileName);
            Assert.Equal("Arial", document.Database.TextStyleTable["NOTE"].Font.TypeFace);
            Run(session, "REDO");
            Assert.Equal("romans.shx", document.Database.TextStyleTable["NOTE"].FileName);
            Assert.Equal("Arial", document.Database.TextStyleTable["NOTE"].Font.TypeFace);
        }

        // -STYLE and the STYLE dialog choose a font, so that the style shows it: an SHX file takes the typeface away.
        [Fact]
        public void TheStyleEditorGivenAnShxFont_TakesTheTypefaceAway()
        {
            CadDocument document = Blank();
            Arial(document);
            CadCommandSession session = Session(document);

            Run(session, "-STYLE", "NOTE", "romans.shx", "0", "1", "0", "No", "No", "No");

            DxfTextStyleTableRecord style = document.Database.TextStyleTable["NOTE"];
            Assert.Equal("romans.shx", style.FileName, ignoreCase: true);
            Assert.Equal(string.Empty, style.Font.TypeFace);
        }

        [Fact]
        public void Mline_OfAStyleOfNoElement_IsRefusedInWords()
        {
            CadDocument document = Blank();
            document.Database.AddMlineStyle("EMPTY", Empty());
            CadCommandSession session = Session(document);
            Run(session, "CMLSTYLE", "EMPTY");

            Run(session, "MLINE", P(0, 0));

            Assert.Contains("The multiline style EMPTY has no element.", session.History);
            Assert.Empty(document.Database.ModelSpace);
        }

        private static DxfMlineStyleSettings Empty()
        {
            var settings = new DxfMlineStyleSettings();
            settings.Elements.Clear();
            return settings;
        }
    }
}
