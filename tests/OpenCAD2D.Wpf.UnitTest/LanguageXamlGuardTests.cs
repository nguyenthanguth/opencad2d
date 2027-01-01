using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.TextGuard;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// No new text is written straight into XAML (app-languages.md): the files that still have some are listed in
    /// <c>tests/Shared/LanguageToDoXaml.txt</c> with how many, a number that only goes down.
    /// </summary>
    public sealed class LanguageXamlGuardTests
    {
        [Fact]
        public void NoNewTextIsWrittenStraightIntoXaml() =>
            Assert.Empty(
                CadTextRules.AgainstList(Guarded(CadSource.Files(".xaml")), CadSource.Shared("LanguageToDoXaml.txt"))
            );

        [Fact]
        public void ATextWrittenStraightIntoXamlIsFound()
        {
            const string path = "src/OpenCAD2D.Wpf/Controls/WrongWindow.xaml";
            const string xaml =
                @"<Window xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
        xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml""
        xmlns:local=""clr-namespace:OpenCAD2D.Wpf""
        x:Name=""Root"" Title=""Layer Properties"">
    <StackPanel>
        <Button Content=""OK"" ToolTip=""{local:T wrong.tip}"" />
        <TextBlock>Nothing is chosen</TextBlock>
        <TextBlock Text=""{Binding Count, StringFormat={}{0} objects}"" />
        <MenuItem Header=""LINE"" InputGestureText=""Ctrl+L"" />
        <!-- not translated: a name in the drawing -->
        <TextBlock Text=""Defpoints layer"" />
    </StackPanel>
</Window>";
            Dictionary<string, List<string>> found = Guarded(new[] { new KeyValuePair<string, string>(path, xaml) });

            Assert.Equal(
                new[]
                {
                    "line 4 [Window.Title] \"Layer Properties\"",
                    "line 6 [Button.Content] \"OK\"",
                    "line 7 [TextBlock.Text] \"Nothing is chosen\"",
                    "line 8 [TextBlock.Text] \"{}{0} objects\"",
                },
                found[path]
            );
            Assert.Single(CadTextRules.AgainstList(found, ""));
            Assert.Empty(CadTextRules.AgainstList(found, path + " 4\n"));
        }

        [Fact]
        public void AMarkerAtTheEndOfALineSaysNothingOfTheNextOne()
        {
            const string xaml =
                @"<Grid xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"">
    <TextBlock Text=""Defpoints layer"" /> <!-- not translated: a name -->
    <TextBlock Text=""A new label here"" />
    <Button Content=""PDF Underlay"" />
    <TextBlock>
        <TextBlock.ToolTip>Draws a circle</TextBlock.ToolTip>
    </TextBlock>
</Grid>";
            Dictionary<string, List<string>> found = Guarded(
                new[] { new KeyValuePair<string, string>("A.xaml", xaml) }
            );

            Assert.Equal(
                new[]
                {
                    "line 3 [TextBlock.Text] \"A new label here\"",
                    "line 4 [Button.Content] \"PDF Underlay\"",
                    "line 6 [TextBlock.ToolTip.content] \"Draws a circle\"",
                },
                found["A.xaml"]
            );
        }

        private static Dictionary<string, List<string>> Guarded(IEnumerable<KeyValuePair<string, string>> files) =>
            files
                .SelectMany(f => CadXamlScan.Scan(f.Key, f.Value))
                .Where(t => t.Guarded)
                .GroupBy(t => t.Path)
                .ToDictionary(g => g.Key, g => g.Select(t => t.ToString()).ToList(), StringComparer.Ordinal);
    }
}
