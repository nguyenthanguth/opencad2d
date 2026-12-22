using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// VPLAYER's PStyle option as AutoCAD 2021's console asked it (2026-12-22): offered in a drawing of named plot styles only,
    /// "Enter Plot Style Name or [?] &lt;Normal&gt;:", the names those of the layout's table; the override is the layer's XRECORD
    /// ADSK_XREC_LAYER_PLOTSTYLE_OVR, and the viewport plots the layer in it.
    /// </summary>
    // Its CadRender test sets the process-wide letter measure for a moment, as Audit46LayerFixesTests does.
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Me1ViewportPlotStyleTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "me1-" + Guid.NewGuid().ToString("N"));

        public Me1ViewportPlotStyleTests()
        {
            Directory.CreateDirectory(_folder);
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewNamed();
            sheet.AddStyle("Red Screen");
            sheet.StyleNamed("Red Screen").Rgb = 0xFF0000;
            sheet.AddStyle("Own");
            sheet.Save(Path.Combine(_folder, "me1.stb"));
        }

        public void Dispose() => Directory.Delete(_folder, true);

        // A layout with a viewport on a line of the layer DIM in model space, and MSPACE in the viewport.
        private CadCommandSession InAViewport(bool named, out DxfViewport viewport)
        {
            var db = new DxfDatabase("AC1027");

            if (named)
            {
                db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            }

            CadDocument document = CadDocument.From(db, "me1.dxf");
            document.PlotStyleFolder = _folder;
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            Assert.True(CadLayerEditor.SetCurrent(document, "DIM").Succeeded);
            Run(session, "LINE", P(0, 0), P(2000, 1000), Enter);
            Assert.True(CadLayerEditor.SetCurrent(document, "0").Succeeded);
            document.CurrentSpace = document.Spaces[1];
            CadPlotSettings.LayoutOf(document, document.CurrentSpace).CurrentStyleSheet = "me1.stb";
            Run(session, "MV", P(10, 10), P(210, 110));
            viewport = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1);
            Assert.True(document.EnterViewport(viewport.Handle));
            return session;
        }

        private static DxfLayerViewportProperties Look(CadCommandSession session, DxfViewport viewport) =>
            session
                .Document.Database.LayerTable["DIM"]
                .GetViewportOverrides((DxfViewport)session.Document.FindEntity(viewport.Handle));

        [Fact]
        public void VpLayerPStyleAsksTheNameOfTheLayoutsTableAndKeepsItAsTheViewportsOverride()
        {
            CadCommandSession session = InAViewport(true, out DxfViewport viewport);
            Run(session, "VPLAYER");
            Assert.Equal(
                "Enter an option [?/Color/Ltype/LWeight/PStyle/TRansparency/Freeze/Thaw/Reset/reMoveoverrides/Newfrz/Vpvisdflt]:",
                session.PromptText
            );

            Run(session, "P");
            Assert.Equal("Enter Plot Style Name or [?] <Normal>:", session.PromptText);
            Run(session, "?");
            Assert.Contains("Plot Style Names:", session.History);
            Assert.Contains("=================", session.History);
            Assert.Contains("Red Screen", session.History);
            Run(session, "Bogus");
            Assert.Contains("Unknown plot style.", session.History);
            Assert.Equal("Enter Plot Style Name or [?] <Normal>:", session.PromptText);

            // Enter goes back to the options, as AutoCAD does.
            Run(session, Enter);
            Assert.StartsWith("Enter an option [?/", session.PromptText);

            Run(session, "PStyle", "red screen");
            Assert.StartsWith("Enter layer name(s) to receive VP property override", session.PromptText);
            Run(session, "DIM", "Current", Enter);

            Assert.True(Look(session, viewport).IsPlotStyleOverridden);
            Assert.Equal("Red Screen", Look(session, viewport).PlotStyleName);
            Assert.NotEqual("Red Screen", session.Document.Database.LayerTable["DIM"].PlotStyleName);

            session.Document.Undo();
            Assert.False(Look(session, viewport).IsPlotStyleOverridden);
        }

        [Fact]
        public void VpLayerPStyleInAColourDependentDrawingAsksTheOptionsAgainAndSaysNothing()
        {
            CadCommandSession session = InAViewport(false, out _);
            Run(session, "VPLAYER");
            string options = session.PromptText;
            Assert.DoesNotContain("PStyle", options);
            int said = session.History.Count;

            foreach (string typed in new[] { "PStyle", "P", "PS" })
            {
                Run(session, typed);
                Assert.Equal(options, session.PromptText);
            }

            Assert.DoesNotContain(session.History.Skip(said), l => l.Contains("Invalid"));
        }

        [Fact]
        public void TheViewportPlotsTheLayerInThePlotStyleItOverridesItWith()
        {
            CadCommandSession session = InAViewport(true, out DxfViewport viewport);
            CadDocument document = session.Document;
            Assert.Equal(0, RedPixels(document));

            Run(session, "VPLAYER", "PStyle", "Red Screen", "DIM", "Current", Enter);
            Assert.True(RedPixels(document) > 50);

            // The layer itself keeps its own style, and so does model space.
            CadPlotStyleResolver styles = CadPlotStyleResolver.Create(document, "me1.stb");
            Assert.Equal("Normal", styles.StyleNameOf("DIM", null));
        }

        [Fact]
        public void AnOverrideWhosePlotStyleEntryIsGoneLeavesTheLayerItsOwnStyle()
        {
            CadCommandSession session = InAViewport(true, out DxfViewport viewport);
            CadDocument document = session.Document;
            Run(session, "VPLAYER", "PStyle", "Own", "DIM", "Current", Enter);
            Assert.True(CadLayerEditor.SetPlotStyle(document, "DIM", "Own").Succeeded);
            Run(session, "VPLAYER", "PStyle", "Red Screen", "DIM", "Current", Enter);
            CadPlotStyleResolver styles = CadPlotStyleResolver.Create(document, "me1.stb");
            styles.Viewport = viewport.Handle;
            Assert.Equal("Red Screen", styles.StyleNameOf("DIM", null));

            Assert.True(
                document
                    .ApplyEdit(
                        "PURGE",
                        new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Purge", null, "Red Screen") },
                        s => s.Database.PlotStyleNameDictionary.Remove("Red Screen")
                    )
                    .Succeeded
            );

            styles = CadPlotStyleResolver.Create(document, "me1.stb");
            styles.Viewport = viewport.Handle;
            Assert.Equal("Own", styles.StyleNameOf("DIM", null));
        }

        private static int RedPixels(CadDocument document)
        {
            // CadRender sets the process-wide letter measure to Skia's; the other UnitTest classes expect it unset.
            Func<string, bool, bool, string, double> measure = CadTrueTypeFonts.MeasureWidth;

            try
            {
                CadRenderImage image = CadRender.Draw(
                    document,
                    new CadRenderOptions
                    {
                        Layout = document.Spaces[1].Name,
                        Width = 600,
                        Height = 420,
                        PlotPreview = true,
                        PlotStyle = "me1.stb",
                    }
                );
                int red = 0;

                for (int i = 0; i < image.Rgb.Length; i += 3)
                {
                    if (image.Rgb[i] > 180 && image.Rgb[i + 1] < 90 && image.Rgb[i + 2] < 90)
                    {
                        red++;
                    }
                }

                return red;
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = measure;
            }
        }
    }
}
