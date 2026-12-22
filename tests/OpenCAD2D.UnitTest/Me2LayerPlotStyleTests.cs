using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The plot style names -LAYER PStyle and VPLAYER PStyle take, as AutoCAD 2021's console did (2026-12-22): <c>?</c> lists
    /// those of the current layout's table (Normal alone where it names none), and a name of the drawing's own
    /// ACAD_PLOTSTYLENAME is taken too.
    /// </summary>
    public sealed class Me2LayerPlotStyleTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "me2-" + Guid.NewGuid().ToString("N"));

        public Me2LayerPlotStyleTests()
        {
            Directory.CreateDirectory(_folder);
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewNamed();
            sheet.AddStyle("Red Screen");
            sheet.Save(Path.Combine(_folder, "me2.stb"));
        }

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private CadCommandSession Named(string table)
        {
            var db = new DxfDatabase("AC1027");
            db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            CadDocument document = CadDocument.From(db, "me2.dxf");
            document.PlotStyleFolder = _folder;
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            CadPlotSettings.LayoutOf(document, document.CurrentSpace).CurrentStyleSheet = table;
            return session;
        }

        private static void Type(CadCommandSession session, params string[] lines)
        {
            foreach (string line in lines)
            {
                session.Feed(line);
            }
        }

        private static string[] Listed(CadCommandSession session)
        {
            int at = session.History.Select(l => l).ToList().LastIndexOf("=================");
            return session
                .History.Skip(at + 1)
                .TakeWhile(l => !l.StartsWith("Enter ", StringComparison.Ordinal))
                .ToArray();
        }

        private static string StyleOf(CadCommandSession session) =>
            session.Document.Database.LayerTable["DIM"].PlotStyleName;

        private static bool HasEntry(CadCommandSession session, string name) =>
            session.Document.Database.PlotStyleNameDictionary.Any(e => e.Key == name);

        [Fact]
        public void LayerPStyleListsAndTakesTheNamesOfTheLayoutsTableSpacesAndAll()
        {
            CadCommandSession session = Named("me2.stb");
            Type(session, "-LAYER", "PStyle", "?");
            Assert.Equal(new[] { "Normal", "Red Screen" }, Listed(session));
            Assert.False(HasEntry(session, "Red Screen"));

            Type(session, "red screen", "DIM", "");

            Assert.Equal("Red Screen", StyleOf(session));
            Assert.True(HasEntry(session, "Red Screen"));
            session.Document.Undo();
            Assert.Equal("Normal", StyleOf(session) ?? "Normal");
        }

        [Fact]
        public void WithNoTableLayerPStyleListsNormalAloneAndTakesANameOfTheDrawing()
        {
            CadCommandSession session = Named("me2.stb");
            Type(session, "-LAYER", "PStyle", "Red Screen", "DIM", "");
            CadPlotSettings.LayoutOf(session.Document, session.Document.CurrentSpace).CurrentStyleSheet = string.Empty;

            Type(session, "-LAYER", "PStyle", "?");
            Assert.Equal(new[] { "Normal" }, Listed(session));
            Type(session, "Bogus");
            Assert.Contains("Unknown plot style.", session.History);
            Type(session, "RED SCREEN", "DIM", "");

            Assert.Equal("Red Screen", StyleOf(session));
        }

        // AutoCAD 2021: Enter at the name, <Normal> offered, goes back to the options, of -LAYER and of VPLAYER alike.
        [Fact]
        public void EnterAtThePlotStyleNameGoesBackToTheOptions()
        {
            CadCommandSession session = Named("me2.stb");
            Type(session, "-LAYER", "PStyle", "Red Screen", "DIM", "PStyle", "");

            Assert.StartsWith("Enter an option [?/Make", session.PromptText);
            Type(session, "");
            Assert.False(session.IsRunning);

            session.Document.CurrentSpace = session.Document.Spaces[1];
            Type(session, "VPLAYER", "PStyle", "");
            Assert.StartsWith("Enter an option [?/Color", session.PromptText);
        }

        [Fact]
        public void VpLayerPStyleTakesANameOfTheDrawingThatTheTableHasNot()
        {
            CadCommandSession session = Named("me2.stb");
            CadDocument document = session.Document;
            Type(session, "-LAYER", "PStyle", "Red Screen", "DIM", "");
            document.CurrentSpace = document.Spaces[1];
            CadPlotSettings.LayoutOf(document, document.CurrentSpace).CurrentStyleSheet = string.Empty;
            Run(session, "MV", P(10, 10), P(210, 110));
            DxfViewport viewport = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1);
            Assert.True(document.EnterViewport(viewport.Handle));

            Type(session, "VPLAYER", "PStyle", "red screen", "DIM", "Current", "");

            Assert.DoesNotContain("Unknown plot style.", session.History);
            Assert.Equal(
                "Red Screen",
                document
                    .Database.LayerTable["DIM"]
                    .GetViewportOverrides((DxfViewport)document.FindEntity(viewport.Handle))
                    .PlotStyleName
            );
        }
    }
}
