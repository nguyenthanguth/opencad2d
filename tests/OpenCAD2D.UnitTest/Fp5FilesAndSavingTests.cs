using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Files and saving, fix package fp5: SAVE to another name writes a copy, QSAVE and SAVEAS of a named drawing take Options'
    /// "Save as", a big font not among the known ones is read in the drawing's code page, a typed external reference name
    /// defaults to .dwg and a template keeps its description when it is opened. SAVE and QSAVE were measured in AutoCAD 2021
    /// (accoreconsole, FILEDIA 0).
    /// </summary>
    public class Fp5FilesAndSavingTests : IDisposable
    {
        private const string Dwg2010 = "AutoCAD 2010/LT2010 Drawing (*.dwg)";

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gk", "fp5-" + Guid.NewGuid().ToString("N"));

        public Fp5FilesAndSavingTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private string InFolder(string name) => Path.Combine(_folder, name);

        /// <summary>A metric drawing with one line, saved as <paramref name="name"/> (a DWG of AutoCAD 2018 for .dwg) and opened.</summary>
        private CadDocument Named(string name)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            string source = InFolder("source-" + Guid.NewGuid().ToString("N") + ".dxf");
            database.Save(source);
            CadDocument document = CadDocument.Open(source);
            document.SaveAs(InFolder(name));
            return CadDocument.Open(InFolder(name));
        }

        private static string Version(string path) => Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 6);

        private static int Lines(string path) =>
            CadDocument.Open(path).Database.ModelSpace.Cast<DxfEntity>().OfType<DxfLine>().Count();

        private static void AddLine(CadDocument document, double y) =>
            document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)));

        #region SAVE writes a copy (D3-05)

        [Fact]
        public void Save_ToAnotherNameOfANamedDrawing_WritesACopy_AndTheNextQsaveWritesTheDrawingsOwnFile()
        {
            CadDocument document = Named("master.dwg");
            string master = document.FileName;
            AddLine(document, 5);
            CadCommandSession session = Session(document);

            Run(session, "SAVE", InFolder("issue1.dwg"));

            // AutoCAD 2021 (accoreconsole, FILEDIA 0): the copy is written, DWGNAME stays and master.dwg is not touched.
            Assert.True(File.Exists(InFolder("issue1.dwg")));
            Assert.Equal(master, document.FileName);
            Assert.Equal(1, Lines(master));
            Assert.Equal(2, Lines(InFolder("issue1.dwg")));

            // The drawing goes on: the next QSAVE writes master.dwg and leaves the frozen issue alone.
            AddLine(document, 10);
            Run(session, "QSAVE");
            Assert.Equal(3, Lines(master));
            Assert.Equal(2, Lines(InFolder("issue1.dwg")));
        }

        [Fact]
        public void Save_ToAnotherNameOfANamedDrawing_AsADxf_WritesACopyWithTheDrawingsObjects()
        {
            CadDocument document = Named("master.dwg");
            string master = document.FileName;
            AddLine(document, 5);
            CadCommandSession session = Session(document);

            Run(session, "SAVE", InFolder("issue1.dxf"), Enter);

            Assert.Equal(master, document.FileName);
            Assert.Contains("\nSECTION", File.ReadAllText(InFolder("issue1.dxf")), StringComparison.Ordinal);
            Assert.Equal(2, Lines(InFolder("issue1.dxf")));
            Assert.Equal(1, Lines(master));
        }

        [Fact]
        public void Save_ToAnotherNameWhereAFileIsThere_AsksAndNLeavesItWhileYWritesOverIt()
        {
            CadDocument document = Named("master.dwg");
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 5), P(10, 5), Enter);
            File.WriteAllText(InFolder("issue1.dwg"), "kept");

            Run(session, "SAVE", InFolder("issue1.dwg"));
            Assert.Contains("A drawing with this name already exists.", session.History);
            Assert.Equal("Do you want to replace it? <N>", session.PromptText);
            Run(session, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal("kept", File.ReadAllText(InFolder("issue1.dwg")));
            Assert.True(document.IsModified);

            Run(session, "SAVE", InFolder("issue1.dwg"), "Y");

            Assert.Equal(2, Lines(InFolder("issue1.dwg")));
            Assert.True(document.IsModified);
        }

        [Fact]
        public void Save_ToAnotherName_IsASaveForItsEvents_ItsFieldsAndItsBak_AndLeavesTheDrawingAsItWas()
        {
            CadDocument document = Named("master.dwg");
            string master = document.FileName;
            var events = new System.Collections.Generic.List<string>();
            document.BeginSave += (s, e) => events.Add("begin " + e.FileName);
            document.SaveComplete += (s, e) => events.Add("complete " + e.FileName);
            document.Changed += (s, e) =>
            {
                if (e.Kind == CadChangeKind.Saved)
                {
                    events.Add("saved");
                }
            };
            CadCommandSession session = Session(document);
            bool keep = true;
            session.Registry.AddVariable(
                CadSystemVariable.Integer("ISAVEBAK", 0, 1, () => keep ? 1 : 0, v => keep = v != 0)
            );
            string issue = InFolder("issue1.dwg");
            Run(session, "LINE", P(0, 5), P(10, 5), Enter);

            Run(session, "SAVE", issue);

            // The handlers of the drawing are told, and no change of kind Saved: the drawing's own file was not written.
            Assert.Equal(new[] { "begin " + issue, "complete " + issue }, events);
            Assert.True(document.IsModified);
            Assert.Equal(master, document.FileName);
            Assert.Null(document.SaveVersion);

            // A second copy over the first keeps the first as the .bak, as a save does with ISAVEBAK 1.
            Assert.False(File.Exists(InFolder("issue1.bak")));
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            Run(session, "SAVE", issue, "Y");

            Assert.True(File.Exists(InFolder("issue1.bak")));
            Assert.Equal(2, Lines(InFolder("issue1.bak")));
            Assert.Equal(3, Lines(issue));
        }

        [Fact]
        public void Save_ToAnotherName_LeavesTheFieldsOfTheCopyInTheDrawingToo_AsAutoCad()
        {
            CadDocument document = Named("master.dwg");
            var mtext = new DxfMText
            {
                Contents = "x",
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 5.0,
            };
            document.Database.ModelSpace.AppendEntity(mtext);
            var context = new CadFieldContext(document, CadFieldContexts.Demand);
            Assert.True(CadFields.Set(mtext, "%<\\AcVar Author>%", context));
            Assert.True(CadFields.Set(mtext, "%<\\AcVar Author>% %<\\AcVar Filename \\f \"%fn2\">%", context));
            document.Database.SummaryInfo = new DxfDatabaseSummaryInfoBuilder
            {
                Author = "New Author",
            }.ToDatabaseSummaryInfo();

            CadCommandSession session = Session(document);
            bool modified = document.IsModified;
            Run(session, "SAVE", InFolder("issue1.dwg"));

            DxfMText copy = CadDocument
                .Open(InFolder("issue1.dwg"))
                .Database.ModelSpace.Cast<DxfEntity>()
                .OfType<DxfMText>()
                .Single();
            // AutoCAD 2021: the drawing's fields show the copy's name after SAVE, DBMOD stays, and they stay through REGEN.
            Assert.Equal("New Author issue1", copy.Contents);
            Assert.Equal(copy.Contents, mtext.Contents);
            Assert.Equal(modified, document.IsModified);
            Run(session, "REGEN");
            Assert.Equal(copy.Contents, mtext.Contents);
        }

        [Fact]
        public void Save_ToAnotherName_StampsTheCopyWithTheSaveTime_AndKeepsTheDrawingsOwn()
        {
            CadDocument document = Named("master.dwg");
            // A header that has the stamp (a drawing of AutoCAD's own has it), saved long ago: 1 January 2000.
            document.Database.SetHeader("$TDUPDATE", new DxfTypedValue(40, "2451544.5"));
            DateTime was = document.Database.Tdupdate;

            Run(Session(document), "SAVE", InFolder("issue1.dxf"), Enter);

            DateTime stamped = CadDocument.Open(InFolder("issue1.dxf")).Database.Tdupdate;
            Assert.True(
                stamped > DateTime.Now.AddMinutes(-5) && stamped < DateTime.Now.AddMinutes(5),
                stamped.ToString("o")
            );
            Assert.Equal(was, document.Database.Tdupdate);
        }

        [Fact]
        public void Save_OfADrawingWithNoFile_StillNamesTheDrawing()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            CadDocument document = CadDocument.From(database, "Drawing1.dwg");
            CadCommandSession session = Session(document);

            Run(session, "SAVE", InFolder("first.dwg"));

            Assert.True(File.Exists(InFolder("first.dwg")));
            Assert.Equal(InFolder("first.dwg"), document.FileName);
        }

        #endregion

        #region Options > Save as (D3-02)

        [Fact]
        public void Qsave_OfANamedDwg_WritesTheDwgTypeOfOptionsSaveAs()
        {
            CadDocument document = Named("master.dwg");
            Assert.Equal("AC1032", Version(document.FileName));
            document.DefaultSaveType = () => Dwg2010;
            AddLine(document, 5);

            Run(Session(document), "QSAVE");

            // AutoCAD 2021 (Save as at AutoCAD 2010): QSAVE of a drawing of 2018 writes AC1024.
            Assert.Equal("AC1024", Version(document.FileName));
        }

        [Fact]
        public void Save_OfANamedDwgByThePublicSave_WritesTheDwgTypeOfOptionsSaveAs()
        {
            CadDocument document = Named("master.dwg");
            document.DefaultSaveType = () => Dwg2010;

            document.SaveAs(document.FileName, null, false);

            Assert.Equal("AC1024", Version(document.FileName));
        }

        [Fact]
        public void Qsave_WithNoSaveAsOption_WritesAutoCad2018AsBefore()
        {
            CadDocument document = Named("master.dwg");
            AddLine(document, 5);

            Run(Session(document), "QSAVE");

            Assert.Equal("AC1032", Version(document.FileName));
        }

        [Fact]
        public void Qsave_AfterASaveAsOfAnotherVersion_KeepsThatVersion_OverOptionsSaveAs()
        {
            CadDocument document = Named("master.dwg");
            document.DefaultSaveType = () => Dwg2010;
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (accoreconsole): SAVEAS 2000 and then QSAVE writes AC1015, whatever "Save as" holds.
            Run(session, "SAVEAS", "2000", InFolder("r1.dwg"));
            Assert.Equal("AC1015", Version(InFolder("r1.dwg")));
            AddLine(document, 5);
            Run(session, "QSAVE");

            Assert.Equal("AC1015", Version(InFolder("r1.dwg")));
        }

        [Fact]
        public void Qsave_UnderOptionsSaveAs_DoesNotPinTheVersion_ALaterChangeOfOptionsIsFollowed()
        {
            CadDocument document = Named("master.dwg");
            string saveAs = Dwg2010;
            document.DefaultSaveType = () => saveAs;
            CadCommandSession session = Session(document);

            AddLine(document, 5);
            Run(session, "QSAVE");
            Assert.Equal("AC1024", Version(document.FileName));
            Assert.Null(document.SaveVersion);

            saveAs = "AutoCAD 2013/LT2013 Drawing (*.dwg)";
            AddLine(document, 10);
            Run(session, "QSAVE");
            Assert.Equal("AC1027", Version(document.FileName));

            saveAs = "AutoCAD 2018 Drawing (*.dwg)";
            AddLine(document, 15);
            Run(session, "QSAVE");
            Assert.Equal("AC1032", Version(document.FileName));
            Assert.Null(document.SaveVersion);
        }

        [Fact]
        public void TheSavesOfTheApi_FollowOptionsSaveAsToo_AndOnlyAnExplicitVersionIsKept()
        {
            CadDocument document = Named("master.dwg");
            document.DefaultSaveType = () => Dwg2010;

            document.SaveAs(document.FileName);
            Assert.Equal("AC1024", Version(document.FileName));
            Assert.Null(document.SaveVersion);

            document.SaveAs(document.FileName, "AC1015", null);
            Assert.Equal("AC1015", Version(document.FileName));
            Assert.Equal("AC1015", document.SaveVersion);

            document.Save();
            Assert.Equal("AC1015", Version(document.FileName));
        }

        [Fact]
        public void SaveAs_OfANamedDwg_OffersTheDwgTypeOfOptionsSaveAs()
        {
            CadDocument document = Named("master.dwg");
            document.DefaultSaveType = () => Dwg2010;
            CadCommandSession session = Session(document);

            Run(session, "SAVEAS");

            Assert.Contains("Current file format: AutoCAD 2010(LT2010) Drawing", session.History);
        }

        [Fact]
        public void ADxfTypeOfOptionsSaveAs_LeavesAQsaveOfADwgAutoCad2018()
        {
            CadDocument document = Named("master.dwg");
            document.DefaultSaveType = () => "AutoCAD 2000/LT2000 DXF (*.dxf)";

            Run(Session(document), "QSAVE");

            Assert.Equal("AC1032", Version(document.FileName));
        }

        #endregion

        #region -XREF and XATTACH default to .dwg (D3-08)

        [Fact]
        public void MinusXref_AttachOfATypedNameWithNoExtension_TakesTheDwg()
        {
            DxfDatabase grid = CadTemplate.CreateMetric();
            grid.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)));
            string gridDxf = InFolder("grid-source.dxf");
            grid.Save(gridDxf);
            CadDocument.Open(gridDxf).SaveAs(InFolder("grid.dwg"));
            CadDocument host = Named("host.dwg");
            CadCommandSession session = Session(host);

            Run(session, "-XREF", "A", "grid", P(0, 0), Enter, Enter, Enter);

            // AutoCAD 2021 takes grid.dwg for a name typed with no extension.
            Assert.True(host.Database.BlockTable.Has("grid"));
            Assert.EndsWith("grid.dwg", host.Database.BlockTable["grid"].PathName, StringComparison.OrdinalIgnoreCase);
        }

        #endregion

        #region A big font not among the known ones (D3-03)

        private static CadFontFace Face(FontFolder fonts, string bigFont, string codePage)
        {
            fonts.Write("test.shx", ShxFiles.Unifont());
            fonts.Write("hztxt.shx", ShxFiles.Big());
            fonts.Write("gbcbig.shx", ShxFiles.Big());
            var set = new CadFonts(new[] { fonts.FullPath }, null, null, f => false);
            return set.Resolve("test.shx", bigFont, null, null, out _, false, false, codePage);
        }

        [Fact]
        public void ABigFontNotAmongTheKnownOnes_IsReadInTheCodePageOfTheDrawing()
        {
            using (var fonts = new FontFolder())
            {
                // hztxt.shx is a Chinese big font AutoCAD has no name for here: a GBK drawing reads it as 936, a Korean one as 949.
                Assert.Equal(936, Face(fonts, "hztxt.shx", "ANSI_936").Page.CodePage);
                Assert.Equal(949, Face(fonts, "hztxt.shx", "ANSI_949").Page.CodePage);

                // A Western drawing has no double-byte page to read it in, and a drawing that says none has none.
                Assert.Null(Face(fonts, "hztxt.shx", "ANSI_1252").Page);
                Assert.Null(Face(fonts, "hztxt.shx", null).Page);
            }
        }

        [Fact]
        public void ABigFontKnownByItsNameWithAFolder_IsReadInItsOwnCodePage()
        {
            using (var fonts = new FontFolder())
            {
                // gbcbig is GBK whatever the drawing says, and a folder before its name does not hide it.
                Assert.Equal(936, Face(fonts, Path.Combine(fonts.FullPath, "gbcbig.shx"), "ANSI_949").Page.CodePage);
                Assert.Equal(936, Face(fonts, "gbcbig.shx", "ANSI_949").Page.CodePage);
            }
        }

        [Fact]
        public void ATextInABigFontNotAmongTheKnownOnes_IsDrawnFromItWhereTheDrawingsCodePageIsDoubleByte()
        {
            using (var fonts = new FontFolder())
            {
                fonts.Write("test.shx", ShxFiles.Unifont());
                fonts.Write("hztxt.shx", ShxFiles.Big());

                // 中 is D6D0 in GBK: a drawing of $DWGCODEPAGE ANSI_936 draws its line from hztxt.shx, one of ANSI_1252 draws nothing for it.
                Assert.Equal(2, StrokesOfText(fonts, "ANSI_936"));
                Assert.Equal(1, StrokesOfText(fonts, "ANSI_1252"));
            }
        }

        [Fact]
        public void TheMeasuringOfDimensionText_ReadsABigFontOfNoKnownNameInTheDrawingsCodePageToo()
        {
            using (var fonts = new FontFolder())
            {
                // A letter Korean 949 writes as the bytes D6 D0, the shape the test font has; 936 writes another.
                string letter = System.Text.Encoding.GetEncoding(949).GetString(new byte[] { 0xD6, 0xD0 });
                double korean = MeasuredWidth(fonts, "ANSI_949", "I" + letter);
                double western = MeasuredWidth(fonts, "ANSI_1252", "I" + letter);

                // The ink runs from the I (x 0.4) to the big font's line (x 2.6), which a drawing of ANSI_1252 has no page to find.
                Assert.Equal(2.2, korean, 6);
                Assert.NotEqual(korean, western);
                Assert.Equal(949, Face(fonts, "hztxt.shx", "ANSI_949").Page.CodePage);
            }
        }

        private static double MeasuredWidth(FontFolder fonts, string codePage, string words)
        {
            fonts.Write("test.shx", ShxFiles.Unifont());
            fonts.Write("hztxt.shx", ShxFiles.Big());
            var database = new DxfDatabase("AC1018");
            database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "OC_SHX",
                    FileName = "test.shx",
                    BigFontFileName = "hztxt.shx",
                }
            );
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(database.ToText().Replace("ANSI_1252", codePage))
            );
            document.Fonts = new CadFonts(new[] { fonts.FullPath }, null, null, f => false);
            Assert.True(
                CadDimensionWords.TryMeasure(
                    document.Database.TextStyleTable["OC_SHX"],
                    words,
                    4.0,
                    out double width,
                    out _
                )
            );
            return width;
        }

        private static int StrokesOfText(FontFolder fonts, string codePage)
        {
            var database = new DxfDatabase("AC1018");
            database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "OC_SHX",
                    FileName = "test.shx",
                    BigFontFileName = "hztxt.shx",
                }
            );
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "I中",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 4.0,
                    TextStyleName = "OC_SHX",
                }
            );

            // The header's code page is the file's to set: read the drawing again from its text with the page named.
            CadDocument document = CadDocument.From(
                DxfDatabase.Parse(database.ToText().Replace("ANSI_1252", codePage))
            );
            document.Fonts = new CadFonts(new[] { fonts.FullPath }, null, null, f => false);
            return document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single().Strokes.Count;
        }
        #endregion


        #region The reactors of a save (vlr-beginSave, vlr-saveComplete)

        private static CadCommandSession WithSaveReactors(CadDocument document)
        {
            CadCommandSession session = Session(document);
            Run(
                session,
                "(setq log nil)",
                "(defun cb (r a) (setq log (cons (cons (vlr-current-reaction-name) a) log)))",
                "(vlr-dwg-reactor nil '((:vlr-beginSave . cb) (:vlr-saveComplete . cb)))"
            );
            return session;
        }

        private static string Reactions(CadCommandSession session)
        {
            LispResult result = session.Lisp.Run("(reverse log)");
            Assert.False(result.Failed, result.Output);
            return LispInterpreter.Print(result.Value, true);
        }

        private static string Called(string path) =>
            "((:VLR-beginSave \""
            + path.Replace("\\", "\\\\")
            + "\") (:VLR-saveComplete \""
            + path.Replace("\\", "\\\\")
            + "\"))";

        [Fact]
        public void Save_ToAnotherName_RaisesBeginSaveAndSaveCompleteOnceEachWithThePathOfTheCopy()
        {
            CadDocument document = Named("master.dwg");
            CadCommandSession session = WithSaveReactors(document);
            string issue = InFolder("issue1.dwg");

            Run(session, "SAVE", issue);

            Assert.Equal(Called(issue), Reactions(session));
        }

        [Fact]
        public void QsaveAndSaveAs_RaiseTheSaveReactorsOnceEachWithTheWrittenPath()
        {
            CadDocument document = Named("master.dwg");
            CadCommandSession session = WithSaveReactors(document);

            Run(session, "QSAVE");
            Assert.Equal(Called(document.FileName), Reactions(session));

            Run(session, "(setq log nil)", "SAVEAS", "2018", InFolder("other.dwg"));
            Assert.Equal(Called(InFolder("other.dwg")), Reactions(session));
        }

        #endregion

        #region A template keeps its description (D3-11)

        [Fact]
        public void ATemplateOpenedAndSaved_KeepsItsDescription_AndSaveAsShowsIt()
        {
            string path = InFolder("office.dwt");
            CadDocument.From(CadTemplate.CreateMetric(), "x.dxf").SaveAsTemplate(path, "ISO A3 Company", true, null);
            Assert.Equal("ISO A3 Company", CadTemplate.DescriptionOf(path));

            CadDocument document = CadDocument.Open(path);
            Assert.Equal("ISO A3 Company", document.TemplateDescription);
            AddLine(document, 5);
            Run(Session(document), "QSAVE");

            Assert.Equal("ISO A3 Company", CadTemplate.DescriptionOf(path));
        }

        #endregion
    }
}
