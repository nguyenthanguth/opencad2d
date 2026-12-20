using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 behaviour measured in accoreconsole for the misc33 leftovers: TEXTJUSTIFY drawing variable stored in
    /// AcDbVariableDictionary (read-only in SETVAR, writable via AutoLISP setvar, surviving save/reopen and undone by U),
    /// -TEXT height refusal wording, and DIMREASSOCIATE Select object refusing TEXT.
    /// </summary>
    public sealed class TextJustifyAndMisc33Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "opencad2d-misc33-" + Guid.NewGuid().ToString("N")
        );

        public TextJustifyAndMisc33Tests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                try
                {
                    Directory.Delete(_folder, true);
                }
                catch (IOException)
                {
                    // Best-effort cleanup of temp scratch folder.
                }
            }
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void TextJustifyVariable_StartsAtDot_IsReadOnlyInSetvar_UpdatesFromTextAndMinusText_SurvivesSaveReopen_AndUndoes()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            CadSystemVariable variable = session.Registry.FindVariable("TEXTJUSTIFY");
            Assert.NotNull(variable);
            Assert.Equal(CadVariableKind.Text, variable.Kind);
            Assert.True(variable.IsReadOnly);
            Assert.Equal(CadVariableStorage.Drawing, variable.Storage);
            Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of("TEXTJUSTIFY")));

            // Initial value is "." and SETVAR / direct typing report read-only, matching AutoCAD 2021.
            Assert.Equal("\".\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));

            int beforeSetvar = session.History.Count;
            Run(session, "SETVAR", "TEXTJUSTIFY");
            Assert.False(session.IsRunning);
            Assert.Contains("TEXTJUSTIFY = \".\" (read only)", session.History.Skip(beforeSetvar));

            int beforeDirect = session.History.Count;
            Run(session, "TEXTJUSTIFY");
            Assert.False(session.IsRunning);
            Assert.Contains("TEXTJUSTIFY = \".\" (read only)", session.History.Skip(beforeDirect));

            int beforeList = session.History.Count;
            Run(session, "SETVAR", "?", "*JUST*");
            Assert.Contains(session.History.Skip(beforeList), line =>
                line.Contains("TEXTJUSTIFY") && line.Contains("\".\"") && line.Contains("(read only)")
            );

            // Running TEXT without changing Justify leaves TEXTJUSTIFY at ".".
            Run(session, "TEXT", P(0, 0), "5", "0", "PLAIN", Enter);
            Assert.Equal("\".\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));

            // Choosing Justify MC updates TEXTJUSTIFY in AcDbVariableDictionary; next TEXT starts at MC.
            Run(session, "TEXT", "J", "MC", P(10, 10), "5", "0", "FIRST", Enter);
            Assert.Equal("\"MC\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));
            Assert.Contains("TEXTJUSTIFY", document.Database.ToText());

            int beforeSecond = session.History.Count;
            Run(session, "TEXT");
            Assert.Contains(
                "Current text style:  \"Standard\"  Text height:  5.0000  Annotative:  No  Justify:  MC",
                session.History.Skip(beforeSecond)
            );
            Assert.Equal("Specify middle point of text or [Justify/Style]:", session.PromptText);
            Run(session, P(20, 20), "5", "0", "SECOND", Enter);
            DxfDBText second = All<DxfDBText>(document.ModelSpace).Single(t => t.TextString == "SECOND");
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, second.Justify);
            Near(new GeoPoint3(20, 20, 0), second.AlignmentPoint, 1E-6);

            // Save and reopen in both DXF and DWG: TEXTJUSTIFY survives in AcDbVariableDictionary.
            string dxfPath = Path.Combine(_folder, "textjustify.dxf");
            string dwgPath = Path.Combine(_folder, "textjustify.dwg");
            document.SaveAs(dxfPath);
            document.SaveAs(dwgPath);
            string savedDxf = File.ReadAllText(dxfPath);
            Assert.Contains("AcDbVariableDictionary", savedDxf);
            Assert.Contains("TEXTJUSTIFY", savedDxf);

            foreach (string savedPath in new[] { dxfPath, dwgPath })
            {
                CadDocument reopened = CadDocument.Open(savedPath);
                CadCommandSession reopenedSession = Start(reopened);
                Assert.Equal("\"MC\"", LispEntityTests.Value(reopenedSession, "(getvar \"TEXTJUSTIFY\")"));

                int beforeReopenedText = reopenedSession.History.Count;
                Run(reopenedSession, "TEXT");
                Assert.Contains(
                    "Current text style:  \"Standard\"  Text height:  5.0000  Annotative:  No  Justify:  MC",
                    reopenedSession.History.Skip(beforeReopenedText)
                );
                Assert.Equal("Specify middle point of text or [Justify/Style]:", reopenedSession.PromptText);
                reopenedSession.Escape();
            }

            // -TEXT J BL then Esc keeps BL in TEXTJUSTIFY and marks drawing modified; U reverts it back to MC.
            Run(session, "-TEXT", "J", "BL", Esc);
            Assert.Equal("\"BL\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));
            Assert.True(document.IsModified);
            Assert.True(document.Undo());
            Assert.Equal("\"MC\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));

            // Completing TEXT J TR puts text creation and TEXTJUSTIFY update in one undo step.
            Run(session, "TEXT", "J", "TR", P(30, 30), "5", "0", "THIRD", Enter);
            Assert.Equal("\"TR\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));
            Assert.Contains(All<DxfDBText>(document.ModelSpace), t => t.TextString == "THIRD");
            Assert.True(document.Undo());
            Assert.Equal("\"MC\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));
            Assert.DoesNotContain(All<DxfDBText>(document.ModelSpace), t => t.TextString == "THIRD");

            // AutoLISP (command ...) starts Left and does not overwrite TEXTJUSTIFY.
            Run(session, "(command \"_.-TEXT\" \"_J\" \"_BR\" '(40 40) 5 0 \"LSP\")");
            Assert.Equal("\"MC\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));

            // Explicitly choosing Left writes "Left" (not ".").
            Run(session, "-TEXT", "J", "Left", Esc);
            Assert.Equal("\"Left\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));
        }

        [Fact]
        public void TextJustifyVariable_LispSetvar_AcceptsStringAndUndoes_AndRejectsNonString()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            // AutoCAD 2021: (setvar "TEXTJUSTIFY" "MC") succeeds, updates TEXT's starting justification, and undoes via U.
            Assert.Equal("\"MC\"", LispEntityTests.Value(session, "(setvar \"TEXTJUSTIFY\" \"MC\")"));
            Assert.Equal("\"MC\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));
            Assert.True(document.IsModified);

            int beforeMc = session.History.Count;
            Run(session, "-TEXT");
            Assert.Contains(
                "Current text style:  \"Standard\"  Text height:  2.5000  Annotative:  No  Justify:  MC",
                session.History.Skip(beforeMc)
            );
            Assert.Equal("Specify middle point of text or [Justify/Style]:", session.PromptText);
            session.Escape();

            // The -TEXT that Esc ended is a step of no edits (AutoCAD 2021 makes one of every command): the first U takes it back.
            Assert.True(document.Undo());
            Assert.Equal("\"MC\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));
            Assert.True(document.Undo());
            Assert.Equal("\".\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));

            // AutoCAD 2021: lowercase or unknown strings are stored as-is, and TEXT falls back to Left.
            Assert.Equal("\"mc\"", LispEntityTests.Value(session, "(setvar \"TEXTJUSTIFY\" \"mc\")"));
            Assert.Equal("\"mc\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));
            int beforeLower = session.History.Count;
            Run(session, "-TEXT");
            Assert.Contains(
                "Current text style:  \"Standard\"  Text height:  2.5000  Annotative:  No  Justify:  Left",
                session.History.Skip(beforeLower)
            );
            session.Escape();

            Assert.Equal("\"BAD\"", LispEntityTests.Value(session, "(setvar \"TEXTJUSTIFY\" \"BAD\")"));
            Assert.Equal("\"BAD\"", LispEntityTests.Value(session, "(getvar \"TEXTJUSTIFY\")"));

            // Non-string values are rejected.
            int beforeBad = session.History.Count;
            Run(session, "(setvar \"TEXTJUSTIFY\" 123)");
            Assert.Contains(session.History.Skip(beforeBad), line =>
                line.Contains("AutoCAD variable setting rejected")
            );
        }

        [Fact]
        public void MinusTextHeightPrompt_RefusesNonNumericTextWithAutoCadMessage()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Run(session, "-TEXT", P(0, 20), "abc");

            Assert.Contains("Requires numeric distance or second point.", session.History);
            Assert.DoesNotContain("Requires numeric distance, second point, or option keyword.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Specify height <2.5000>:", session.PromptText);

            Run(session, "5", "0", "WORLD");
            Assert.False(session.IsRunning);
            DxfDBText text = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.Equal(5.0, text.Height, 6);
            Assert.Equal("WORLD", text.TextString);
        }

        [Fact]
        public void DimReassociateSelectObject_RefusesTextEntityWithAutoCadMessageAndReprompts()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "-TEXT",
                P(150, 0),
                "5",
                "0",
                "HELLO",
                "DIMLINEAR",
                P(0, -20),
                P(10, -20),
                P(5, -30)
            );

            string dimHandle = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;
            string textHandle = Assert.Single(All<DxfDBText>(document.ModelSpace)).Handle;

            Run(session, "DIMREASSOCIATE", new[] { dimHandle }, Enter, "S", new[] { textHandle });
            Assert.Contains("Object selected is not a line, arc or circle", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Select object:", session.PromptText);
            session.Escape();
        }
    }
}
