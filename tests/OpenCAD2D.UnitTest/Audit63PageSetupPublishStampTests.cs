using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests with AutoCAD 2021 for audit63 rows 1 (PSETUPIN / -PSETUPIN), 8 (-PUBLISH .dsd prompt),
    /// 13 (-PLOTSTAMP defaults, prompts and error handling), and 16 (CadPublishList.Load PlotStampOn).
    /// </summary>
    public class Audit63PageSetupPublishStampTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "audit63-pl63b-" + Guid.NewGuid().ToString("N")
        );

        public Audit63PageSetupPublishStampTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // Leave locked temp files for OS cleanup.
            }
        }

        private string SaveSourceWithPageSetups(string subFolder = null, string fileName = "source.dxf")
        {
            CadDocument source = PlotTests.Plan();
            var a2 = new CadPlotSettings
            {
                Paper = CadPaper.Standard[2],
                FitToPaper = false,
                PaperUnits = 1.0,
                DrawingUnits = 20.0,
                StyleTable = CadPlotStyleTable.Grayscale,
            };
            Assert.True(a2.SaveAsPageSetup(source, "ISO A2 - Plan", true).Succeeded);

            var a4 = new CadPlotSettings
            {
                Paper = CadPaper.Standard[4],
                FitToPaper = true,
                Landscape = false,
            };
            Assert.True(a4.SaveAsPageSetup(source, "ISO A4 - Fit", false).Succeeded);

            string dir = subFolder == null ? _folder : Path.Combine(_folder, subFolder);
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fileName);
            source.SaveAs(path);
            return path;
        }

        private CadDocument SavedPlan(string name = "target.dxf")
        {
            CadDocument doc = PlotTests.Plan();
            string path = Path.Combine(_folder, name);
            doc.SaveAs(path);
            return doc;
        }

        [Fact]
        public void Row1_DashPsetupin_ListsWildcardsAndAsksRedefineOnDuplicates_MatchingAutoCad2021()
        {
            string sourcePath = SaveSourceWithPageSetups("dir with spaces", "my template.dxf");
            CadDocument target = SavedPlan();
            CadCommandSession session = Session(target);

            // Missing file appends .dwg when no extension is given and exits.
            Run(session, "-PSETUPIN", "nosuch");
            Assert.False(session.IsRunning);
            Assert.Equal("\"nosuch.dwg\": Can't find file.", session.History.Last());

            // Missing file with extension keeps that extension in the leaf message and exits.
            Run(session, "-PSETUPIN", Path.Combine(_folder, "nosuch.dxf"));
            Assert.False(session.IsRunning);
            Assert.Equal("\"nosuch.dxf\": Can't find file.", session.History.Last());

            // Blank filename prints "Filename cannot be blank" and re-prompts.
            Run(session, "-PSETUPIN", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Filename cannot be blank", session.History.Last());
            Assert.Equal("Enter file name:", session.PromptText);
            Run(session, Esc);

            // Drawing with no page setups still opens, lists nothing on ? and exits on Enter.
            string emptySrc = SavedPlan("empty-src.dxf").FileName;
            Run(session, "-PSETUPIN", emptySrc, "?");
            Assert.Equal("User defined page setup(s) in drawing:", session.History.Last());
            Assert.Equal("Enter user defined page setup(s) to import or [?]:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // Spaced path, ?, nonexistent name re-prompt, wildcard import.
            Run(session, "-PSETUPIN", sourcePath, "?");
            Assert.Contains("User defined page setup(s) in drawing:", session.History);
            Assert.Contains("ISO A2 - Plan", session.History);
            Assert.Contains("ISO A4 - Fit", session.History);
            Assert.Equal("Enter user defined page setup(s) to import or [?]:", session.PromptText);

            Run(session, "MissingSetup");
            Assert.Equal("The specified page setup(s) were not found in " + sourcePath + ".", session.History.Last());
            Assert.Equal("Enter user defined page setup(s) to import or [?]:", session.PromptText);

            Run(session, "iso a4*");
            Assert.False(session.IsRunning);
            Assert.Equal(new[] { "ISO A4 - Fit" }, CadPlotSettings.PageSetupNames(target));
            Assert.False(CadPlotSettings.PageSetupIsModel(target.Database, "ISO A4 - Fit"));

            // Modify existing "ISO A4 - Fit" so we can distinguish Keep (N) vs Redefine (Y).
            var modified = new CadPlotSettings { Paper = CadPaper.Standard[1], Landscape = true };
            Assert.True(modified.SaveAsPageSetup(target, "ISO A4 - Fit", false).Succeeded);

            // Importing "*" asks Redefine for the existing one; invalid keyword says "Yes or No, please."; N keeps it.
            Run(session, "-PSETUPIN", sourcePath, "*");
            Assert.True(session.IsRunning);
            Assert.Equal("Page setup \"ISO A4 - Fit\" already exists. Redefine it? [Yes/No] <N>:", session.PromptText);
            Run(session, "maybe");
            Assert.Equal("Yes or No, please.", session.History.Last());
            Run(session, "N");
            Assert.False(session.IsRunning);
            Assert.Equal(new[] { "ISO A2 - Plan", "ISO A4 - Fit" }, CadPlotSettings.PageSetupNames(target));
            Assert.True(CadPlotSettings.PageSetupIsModel(target.Database, "ISO A2 - Plan"));
            Assert.True(
                CadPlotSettings
                    .ReadPageSetup(target, target.ModelSpace, "ISO A4 - Fit")
                    .Paper.IsSameAs(CadPaper.Standard[1])
            );

            // Redefining with Y overwrites the existing setup in place (no " (2)" copy created) as one undo step.
            Run(session, "-PSETUPIN", sourcePath, "ISO A4 - Fit", "Y");
            Assert.False(session.IsRunning);
            Assert.Equal(new[] { "ISO A2 - Plan", "ISO A4 - Fit" }, CadPlotSettings.PageSetupNames(target));
            CadPlotSettings redefined = CadPlotSettings.ReadPageSetup(target, target.ModelSpace, "ISO A4 - Fit");
            Assert.True(redefined.Paper.IsSameAs(CadPaper.Standard[4]));
            Assert.False(redefined.Landscape);
            Assert.True(target.Undo());
            Assert.True(
                CadPlotSettings
                    .ReadPageSetup(target, target.ModelSpace, "ISO A4 - Fit")
                    .Paper.IsSameAs(CadPaper.Standard[1])
            );

            // Non-dash PSETUPIN with no window falls back to command-line prompts; with a handler and FILEDIA=1 it requests UI.
            Run(session, "PSETUPIN");
            Assert.True(session.IsRunning);
            Assert.Equal("Enter file name:", session.PromptText);
            Run(session, Esc);

            int uiRequests = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PSETUPIN")
                {
                    uiRequests++;
                    e.Handled = true;
                }
            };
            Run(session, "PSETUPIN");
            Assert.False(session.IsRunning);
            Assert.Equal(1, uiRequests);

            Run(session, "FILEDIA", "0");
            Run(session, "PSETUPIN");
            Assert.True(session.IsRunning);
            Assert.Equal("Enter file name:", session.PromptText);
            Assert.Equal(1, uiRequests);
            Run(session, Esc);
        }

        [Fact]
        public void Row8_DashPublish_ShowsEmptyDefault_RepeatsOnMissingFile_AndAcceptsSpacedPaths()
        {
            CadDocument doc = SavedPlan("site.dxf");
            string spacedDir = Path.Combine(_folder, "dir with spaces");
            Directory.CreateDirectory(spacedDir);
            string dsdPath = Path.Combine(spacedDir, "my list.dsd");
            var sourceList = new CadPublishList(doc);
            sourceList.AddCurrentDrawing();
            sourceList.Save(dsdPath);

            CadCommandSession session = Session(doc);
            CadPublishList received = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PUBLISH")
                {
                    received = (CadPublishList)e.Payload;
                    e.Handled = true;
                }
            };

            Run(session, "-PUBLISH");
            Assert.Equal("Enter name of sheet list <>:", session.PromptText);

            // Empty Enter on <> prints "Could not locate sheet list file." and repeats the prompt.
            Run(session, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Could not locate sheet list file.", session.History.Last());
            Assert.Equal("Enter name of sheet list <>:", session.PromptText);

            // Missing file prints "Could not locate sheet list file." (without echoing the path separately) and repeats.
            int beforeCount = session.History.Count;
            Run(session, Path.Combine(_folder, "missing.dsd"));
            Assert.True(session.IsRunning);
            Assert.Equal("Could not locate sheet list file.", session.History.Last());
            Assert.DoesNotContain(session.History.Skip(beforeCount), line =>
                line == Path.Combine(_folder, "missing.dsd")
            );
            Assert.Equal("Enter name of sheet list <>:", session.PromptText);

            // A script line with a spaced path is accepted whole (AllowingSpaces) and publishes.
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, Esc);
            string scr = Path.Combine(_folder, "pub.scr");
            File.WriteAllText(scr, "-PUBLISH\n" + dsdPath + "\n");
            Run(session, "SCRIPT", scr);
            Assert.False(session.IsRunning);
            Assert.NotNull(received);
            Assert.Equal(sourceList.Sheets.Count, received.Sheets.Count);

            // Next -PUBLISH remembers the last located .dsd as default and accepts a path without .dsd extension.
            received = null;
            Run(session, "-PUBLISH");
            Assert.Equal("Enter name of sheet list <" + dsdPath + ">:", session.PromptText);
            Run(session, Path.Combine(spacedDir, "my list"));
            Assert.False(session.IsRunning);
            Assert.NotNull(received);
            Assert.Equal(sourceList.Sheets.Count, received.Sheets.Count);
        }

        [Fact]
        public void Row13_DashPlotstamp_MatchesAutoCad2021DefaultsPromptsAndInvalidExit()
        {
            CadDocument doc = SavedPlan();
            CadCommandSession session = Session(doc);

            // (c) Startup defaults match AutoCAD 2021: "Times New Roman" and "my plot log.log".
            Assert.Equal("Times New Roman", CadPlotStamp.StartFont);
            Assert.Equal("my plot log.log", CadPlotStamp.StartLogFile);
            Assert.Equal("Times New Roman", session.PlotStamp.FontName);
            Assert.Equal("my plot log.log", session.PlotStamp.LogFile);

            // (d) Main prompt has space before colon, and invalid keyword exits immediately without "Invalid option keyword."
            Run(session, "-PLOTSTAMP");
            Assert.Equal(
                "Enter an option [On/OFF/Fields/User Fields/Log file/LOCation/Text Properties/UNits] :",
                session.PromptText
            );
            Run(session, "abc");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Invalid option keyword.", session.History);

            // (b) Empty user fields show <>:
            Run(session, "-PLOTSTAMP", "U");
            Assert.Equal("Enter user field 1 <>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter user field 2 <>:", session.PromptText);
            Run(session, Enter);

            // (a) Text height 0 and -1 say "Value must be positive and nonzero." and re-prompt.
            Run(session, "T", Enter, "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.StartsWith("Enter text height <", session.PromptText, StringComparison.Ordinal);
            Run(session, "-1");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Run(session, "0.25", Enter, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(0.25, session.PlotStamp.TextHeight);

            // (d) Invalid offset (non-pair or single number) in LOCation exits immediately without "Requires an offset as x,y."
            Run(session, "-PLOTSTAMP", "LOC", Enter, Enter, Enter, "abc");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Requires an offset as x,y.", session.History);

            Run(session, "-PLOTSTAMP", "LOC", Enter, Enter, Enter, "0.5");
            Assert.False(session.IsRunning);

            // Negative offset pairs are accepted as in AutoCAD 2021.
            Run(session, "-PLOTSTAMP", "LOC", Enter, Enter, Enter, "-0.1,-0.2", Enter, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(-0.1, session.PlotStamp.OffsetX, 9);
            Assert.Equal(-0.2, session.PlotStamp.OffsetY, 9);

            // (d) Invalid keywords in sub-prompts (Fields, Log file, LOCation, Text Properties, UNits) exit immediately.
            Run(session, "-PLOTSTAMP", "Fields", "abc");
            Assert.False(session.IsRunning);
            Run(session, "-PLOTSTAMP", "L", "abc");
            Assert.False(session.IsRunning);
            Run(session, "-PLOTSTAMP", "LOC", "abc");
            Assert.False(session.IsRunning);
            Run(session, "-PLOTSTAMP", "LOC", "BL", "abc");
            Assert.False(session.IsRunning);
            Run(session, "-PLOTSTAMP", "LOC", "BL", "H", "abc");
            Assert.False(session.IsRunning);
            Run(session, "-PLOTSTAMP", "LOC", "BL", "H", "N", "0.1,0.1", "abc");
            Assert.False(session.IsRunning);
            Run(session, "-PLOTSTAMP", "T", Enter, "0.2", "abc");
            Assert.False(session.IsRunning);
            Run(session, "-PLOTSTAMP", "UN", "abc");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Invalid option keyword.", session.History);
        }

        [Fact]
        public void Row13_DashPlotstamp_UserFieldsAlwaysPromptEmptyDefault_EnterClearsAndLiteralDotOrBracketsStored()
        {
            // AutoCAD 2021 (accoreconsole, pa.utf8.txt, pd2.utf8.txt, ps_direct/enter/angle/dot.log):
            // User Fields always prompts "Enter user field 1 <>:" / "Enter user field 2 <>:" even when set,
            // pressing Enter takes the empty default and clears the field, and "." or "<>" is stored literally.
            CadDocument doc = SavedPlan();
            CadCommandSession session = Session(doc);

            Run(session, "-PLOTSTAMP", "U");
            Assert.Equal("Enter user field 1 <>:", session.PromptText);
            Run(session, "FieldA");
            Assert.Equal("Enter user field 2 <>:", session.PromptText);
            Run(session, "FieldB");
            Assert.Equal("FieldA", session.PlotStamp.UserField1);
            Assert.Equal("FieldB", session.PlotStamp.UserField2);

            Run(session, "U");
            Assert.Equal("Enter user field 1 <>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter user field 2 <>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal(string.Empty, session.PlotStamp.UserField1);
            Assert.Equal(string.Empty, session.PlotStamp.UserField2);

            Run(session, "U", "<>", ".");
            Assert.Equal("<>", session.PlotStamp.UserField1);
            Assert.Equal(".", session.PlotStamp.UserField2);
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row16_CadPublishListLoad_ReadsPlotStampOnFromSheetSetProperties()
        {
            CadDocument doc = SavedPlan("stamp-pub.dxf");
            string dsdOff = Path.Combine(_folder, "stamp-off.dsd");
            string dsdOn = Path.Combine(_folder, "stamp-on.dsd");

            var savedOff = new CadPublishList(doc) { PlotStamp = null };
            savedOff.AddCurrentDrawing();
            savedOff.Save(dsdOff);

            var savedOn = new CadPublishList(doc) { PlotStamp = new CadPlotStamp { On = true } };
            savedOn.AddCurrentDrawing();
            savedOn.Save(dsdOn);

            // Session has PlotStamp ON, but .dsd has PlotStampOn=FALSE -> list.PlotStamp must be cleared to null.
            CadCommandSession sessionOn = Session(doc);
            sessionOn.PlotStamp.On = true;
            sessionOn.PlotStamp.UserField1 = "CustomField";
            CadPublishList publishedOff = null;
            sessionOn.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PUBLISH")
                {
                    publishedOff = (CadPublishList)e.Payload;
                    e.Handled = true;
                }
            };
            Run(sessionOn, "-PUBLISH", dsdOff);
            Assert.NotNull(publishedOff);
            Assert.Null(publishedOff.PlotStamp);

            // Session has PlotStamp OFF (with configured UserField1), but .dsd has PlotStampOn=TRUE -> list.PlotStamp is enabled with session settings.
            CadCommandSession sessionOff = Session(doc);
            sessionOff.PlotStamp.On = false;
            sessionOff.PlotStamp.UserField1 = "CustomField";
            CadPublishList publishedOn = null;
            sessionOff.UiRequested += (sender, e) =>
            {
                if (e.Name == "-PUBLISH")
                {
                    publishedOn = (CadPublishList)e.Payload;
                    e.Handled = true;
                }
            };
            Run(sessionOff, "-PUBLISH", dsdOn);
            Assert.NotNull(publishedOn);
            Assert.NotNull(publishedOn.PlotStamp);
            Assert.True(publishedOn.PlotStamp.On);
            Assert.Equal("CustomField", publishedOn.PlotStamp.UserField1);

            // Direct CadPublishList.Load without session also respects PlotStampOn=TRUE and PlotStampOn=FALSE.
            var direct = new CadPublishList(doc);
            direct.Load(dsdOn, false);
            Assert.NotNull(direct.PlotStamp);
            Assert.True(direct.PlotStamp.On);

            direct.Load(dsdOff, false);
            Assert.Null(direct.PlotStamp);
        }
    }
}
