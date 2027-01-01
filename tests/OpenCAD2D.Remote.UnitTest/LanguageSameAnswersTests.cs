using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// The same commands and AutoLISP, sent by another program with the app in each of its languages and Windows in the country
    /// of that language: the answers and the drawing are those of English, character for character.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class LanguageSameAnswersTests
    {
        private static readonly string[] Lines =
        {
            "LINE 0,0 100,0 100,80.5\n\n",
            "CIRCLE 50,40 20.25\n",
            "PLINE 10,10 60,10 60,60 C\n",
            "-LAYER M Walls C Red Walls\n\n",
            "-LAYER C 300 Walls\n\n",
            "RECTANG 120,0 180,40\n",
            "-TEXT 20,20 5 0 hello\n",
            "-HATCH P SOLID S 150,0 \n\n\n",
            "DIMLINEAR 0,0 100,0 50,-10\n",
            "OFFSET 2.5 50,0 50,10\n\n",
            "MOVE 50,0\n\n0,0 1.5,2.5\n",
            "TRIM 50,20\n\n",
            "-BLOCK Door 0,0 120,20\n\n",
            "-INSERT Door 30.5,30 1 1 0\n",
            "-INSERT NoSuchBlock\n",
            "LIST ALL\n\n",
            "AREA O 50,60.25\n",
            "DIST 0,0 30,40\n",
            "ID 1.5,2.5\n",
            "-UNITS\n\n\n\n\n\n\n",
            "NOSUCHCOMMAND\n",
            "CIRCLE 0,0 abc 5\n",
            "ERASE L\n\n",
            "U\n",
            "(strcat (getvar \"DWGNAME\") \" \" (rtos (getvar \"AREA\") 2 4) \" \" (getvar \"CLAYER\"))\n",
            "(progn (command \"_.LINE\" \"0,0\" \"7.5,7.5\" \"\") (cdr (assoc 11 (entget (entlast)))))\n",
            "(vl-catch-all-error-message (vl-catch-all-apply '/ (list 1 0)))\n",
            "(vl-catch-all-error-message (vl-catch-all-apply 'car (list 5)))\n",
            "(mapcar '(lambda (e) (cdr (assoc 0 (entget e)))) (list (entlast) (entnext)))\n",
            "(car 5)\n",
            "(list 1\n",
            "2.5)\n",
        };

        [Fact]
        public void TheAnswersAndTheDrawingAreTheSameInEveryLanguage()
        {
            CadLanguage before = CadTexts.Screen;
            CultureInfo culture = CultureInfo.DefaultThreadCurrentCulture;
            CultureInfo here = Thread.CurrentThread.CurrentCulture;

            try
            {
                string[] english = Answers(CadLanguage.English);
                Assert.Contains(english, line => line.Contains("Unknown command"));
                Assert.Contains(english, line => line.Contains("divide by zero"));
                Assert.Equal(10, CadLanguage.All.Count);

                foreach (CadLanguage language in CadLanguage.All)
                {
                    string[] said = Answers(language);

                    for (int i = 0; i < Math.Min(english.Length, said.Length); i++)
                    {
                        Assert.True(
                            english[i] == said[i],
                            language.Tag + ", line " + i + ": " + english[i] + " | " + said[i]
                        );
                    }

                    Assert.Equal(english.Length, said.Length);
                }
            }
            finally
            {
                CadTexts.Screen = before;
                CultureInfo.DefaultThreadCurrentCulture = culture;
                Thread.CurrentThread.CurrentCulture = here;
            }
        }

        // What the program gets back, line by line, the prompt left standing, and then the lines of the drawing written.
        private static string[] Answers(CadLanguage language)
        {
            CadTexts.Screen = language;
            CultureInfo country = CultureInfo.CreateSpecificCulture(language.Tag);
            CultureInfo.DefaultThreadCurrentCulture = country;
            Thread.CurrentThread.CurrentCulture = country;
            var all = new List<string>();

            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(CadDocument.From(new DxfDatabase("AC1027"), "A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();

                CadCommandSession session = host.SessionOf(document);

                foreach (string line in Lines)
                {
                    CadRemoteCommandResult result = drawing.SendCommand(line, TimeSpan.FromMilliseconds(400));
                    all.Add("> " + line.Replace("\n", "|") + " " + result.Completed + " " + session.PromptText);
                    all.AddRange(result.Output);

                    if (!result.Completed)
                    {
                        host.OnAppThread(() => session.Escape());
                    }
                }

                // The screen says it in its own language: the same answers are not those of a language that was never set.
                string shown = CadTexts.In(
                    host.SessionOf(document)
                        .History.First(l => l.StartsWith("Unknown command", StringComparison.Ordinal)),
                    language
                );
                Assert.Equal(language.Tag == "en", shown.StartsWith("Unknown command", StringComparison.Ordinal));

                string path = Path.Combine(harness.Folder, "out.dxf");
                document.SaveAs(path, "AC1027", null);
                string written = Regex.Replace(
                    File.ReadAllText(path),
                    @"(\$TD\w+|\$\w*GUID)\r?\n[^\n]*\n[^\n]*\n",
                    "$1\n"
                );
                all.AddRange(written.Replace("\r", "").Split('\n'));
            }

            return all.ToArray();
        }
    }
}
