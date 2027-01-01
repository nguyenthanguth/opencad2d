using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Xml.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Window-free regression tests for review-ui finding UI-14: the icon-only Quick Access Toolbar buttons in
    /// <c>CadWorkspace.xaml</c> carry AutoCAD 2021's standard UI Automation names (<c>New</c>, <c>Open</c>, <c>Save</c>,
    /// <c>Save As</c>, <c>Undo</c>, <c>Redo</c>) via <c>AutomationProperties.Name</c>, and every button in
    /// <c>AppMenuView.xaml</c> carries either visible text <c>Content</c> or an <c>AutomationProperties.Name</c>.
    /// </summary>
    public sealed class QuickAccessToolbarAutomationTests
    {
        private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static readonly (string CommandBinding, string ExpectedName)[] ExpectedQatButtons =
        {
            ("{Binding NewCommand}", "New"),
            ("{Binding OpenCommand}", "Open"),
            ("{Binding SaveCommand}", "Save"),
            ("{Binding SaveAsCommand}", "Save As"),
            ("{Binding UndoCommand}", "Undo"),
            ("{Binding RedoCommand}", "Redo"),
        };

        [Fact]
        public void QuickAccessToolbarButtonsInXaml_ExposeAutoCadAutomationNames()
        {
            string xamlPath = Path.Combine(DialogXaml.SourceFolder(), "Controls", "CadWorkspace.xaml");
            XElement root = XDocument.Load(xamlPath).Root;
            XElement titleBar = root.Descendants().Single(e => (string)e.Attribute(Xaml + "Name") == "TitleBar");

            // The title bar's left horizontal StackPanel holds AppMenuButton, AppMenuPopup, and the QAT StackPanel.
            XElement leftStrip = titleBar.Elements().First(e => e.Name.LocalName == "StackPanel");
            XElement qatStrip = leftStrip.Elements().Single(e => e.Name.LocalName == "StackPanel");
            List<XElement> buttons = qatStrip.Elements().Where(e => e.Name.LocalName == "Button").ToList();

            Assert.Equal(ExpectedQatButtons.Length, buttons.Count);

            for (int i = 0; i < ExpectedQatButtons.Length; i++)
            {
                string command = (string)buttons[i].Attribute("Command");
                string automationName = DialogXaml.English((string)buttons[i].Attribute("AutomationProperties.Name"));

                Assert.Equal(ExpectedQatButtons[i].CommandBinding, command);
                Assert.Equal(ExpectedQatButtons[i].ExpectedName, automationName);
            }
        }

        [Fact]
        public void AppMenuViewButtonsInXaml_AllCarryVisibleContentOrAutomationName()
        {
            string xamlPath = Path.Combine(DialogXaml.SourceFolder(), "Controls", "AppMenuView.xaml");
            XElement root = XDocument.Load(xamlPath).Root;
            List<XElement> buttons = root.Descendants().Where(e => e.Name.LocalName == "Button").ToList();

            Assert.NotEmpty(buttons);

            foreach (XElement button in buttons)
            {
                string content = (string)button.Attribute("Content");
                string automationName = (string)button.Attribute("AutomationProperties.Name");

                Assert.True(
                    !string.IsNullOrWhiteSpace(content) || !string.IsNullOrWhiteSpace(automationName),
                    "Unnamed button in AppMenuView.xaml: " + button
                );
            }
        }

        [Fact]
        public void QuickAccessToolbarButtonsAtRuntime_ReturnAutoCadAutomationNamesWithoutShowingAWindow()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var workspace = new CadWorkspace { DataContext = new MainViewModel() };
                workspace.Measure(new Size(1600, 960));
                workspace.Arrange(new Rect(0, 0, 1600, 960));
                workspace.UpdateLayout();

                var titleBar = (Grid)workspace.FindName("TitleBar");
                Assert.NotNull(titleBar);

                StackPanel leftStrip = titleBar.Children.OfType<StackPanel>().First();
                StackPanel qatStrip = leftStrip.Children.OfType<StackPanel>().Single();
                List<Button> buttons = qatStrip.Children.OfType<Button>().ToList();

                Assert.Equal(ExpectedQatButtons.Length, buttons.Count);

                for (int i = 0; i < ExpectedQatButtons.Length; i++)
                {
                    Assert.Equal(ExpectedQatButtons[i].ExpectedName, AutomationProperties.GetName(buttons[i]));
                }
            });
        }
    }
}
