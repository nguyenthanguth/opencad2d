using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Verifies that AutoLISP <c>initget</c> localized/global keyword prompts show clean local keywords (never
    /// <c>_Yes</c>/<c>_No</c>) in both the dynamic-input option menu and the canvas right-click menu.
    /// </summary>
    public sealed class LispOptionMenuTests
    {
        private static MainViewModel BlankModel(TestFolder folder)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        [Fact]
        public void InitgetLocalizedAndGlobalKeywords_OptionMenusShowLocalKeywordsOnly_NeverUnderscoreGlobals()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = BlankModel(folder);

                try
                {
                    // (initget "Oui Non _ Yes No"): menus show Oui/Non, never _Yes/_No; picking Oui returns "Yes".
                    model.Execute("(progn (initget \"Oui Non _ Yes No\") (getkword \"Choice: \"))");
                    Assert.True(model.OpenDynamicInputMenu());
                    Assert.Equal(new[] { "Oui", "Non" }, model.DynamicInputOptions.Select(o => o.Keyword));

                    IReadOnlyList<CadMenuItemViewModel> canvasItems = model.CanvasMenu();
                    Assert.Contains(canvasItems, i => i.Header == "Oui");
                    Assert.Contains(canvasItems, i => i.Header == "Non");
                    Assert.DoesNotContain(canvasItems, i => i.Header == "_Yes" || i.Header == "_No");

                    Assert.True(model.PickDynamicInputOption());
                    Assert.Equal("\"Yes\"", model.History.Last().Trim());

                    // (initget "No Yes _ Yes No"): menus show No/Yes, never _Yes/_No.
                    model.Execute("(progn (initget \"No Yes _ Yes No\") (getkword \"Choice: \"))");
                    Assert.True(model.OpenDynamicInputMenu());
                    Assert.Equal(new[] { "No", "Yes" }, model.DynamicInputOptions.Select(o => o.Keyword));

                    IReadOnlyList<CadMenuItemViewModel> swappedItems = model.CanvasMenu();
                    Assert.Contains(swappedItems, i => i.Header == "No");
                    Assert.Contains(swappedItems, i => i.Header == "Yes");
                    Assert.DoesNotContain(swappedItems, i => i.Header == "_Yes" || i.Header == "_No");

                    model.CloseDynamicInputMenu();
                    model.Escape();

                    // (initget "Yes No"): menus show Yes/No.
                    model.Execute("(progn (initget \"Yes No\") (getkword \"Choice: \"))");
                    Assert.True(model.OpenDynamicInputMenu());
                    Assert.Equal(new[] { "Yes", "No" }, model.DynamicInputOptions.Select(o => o.Keyword));

                    IReadOnlyList<CadMenuItemViewModel> plainItems = model.CanvasMenu();
                    Assert.Contains(plainItems, i => i.Header == "Yes");
                    Assert.Contains(plainItems, i => i.Header == "No");
                }
                finally
                {
                    model.CloseDynamicInputMenu();
                    model.Escape();
                }
            }
        }
    }
}
