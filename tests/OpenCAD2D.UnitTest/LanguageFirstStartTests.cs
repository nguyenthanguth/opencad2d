using System;
using System.Linq;
using OpenCAD2D.TextGuard;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The app asks for the language Windows speaks at its first start and nowhere else (app-languages.md). The start itself
    /// opens a window, which no test does, so the source is read.
    /// </summary>
    [Collection(LanguageGuardCollection.Name)]
    public sealed class LanguageFirstStartTests
    {
        [Fact]
        public void TheAppAsksForTheLanguageOfWindowsAtItsStartAndNowhereElse()
        {
            string[] asked = CadSource
                .Files(".cs")
                .SelectMany(file =>
                    file.Value.Split('\n')
                        .Where(line => line.Contains("ChooseFirstLanguage(") && !line.Contains("internal void"))
                        .Select(line => file.Key + ": " + line.Trim())
                )
                .ToArray();

            Assert.Equal(
                new[]
                {
                    "src/OpenCAD2D.Wpf/Controls/CadAppHost.cs: settings.ChooseFirstLanguage(CultureInfo.CurrentUICulture);",
                },
                asked
            );
        }
    }
}
