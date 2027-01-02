using System.IO;
using System.Linq;
using System.Windows.Input;
using System.Xml.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The launcher of Layout Viewports, in the Layout tab, opens the Viewports dialog, as AutoCAD 2021's.</summary>
    public sealed class LayoutViewportsLauncherTests
    {
        [Fact]
        public void TheLauncherOfLayoutViewports_OpensTheViewportsDialog()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var model = new MainViewModel { ShowMissingShx = null };
                model.NewDrawing();
                model.Execute("TILEMODE");
                model.Execute("0");
                int shown = 0;
                model.ShowViewports = dialog =>
                {
                    shown++;
                    return false;
                };

                object tab = model.LayoutTab.TabContent;
                var launcher = (ICommand)tab.GetType().GetProperty("ViewportsLauncherCommand")?.GetValue(tab);

                Assert.NotNull(launcher);
                Assert.True(launcher.CanExecute(null));
                launcher.Execute(null);
                Assert.Equal(1, shown);
            });
        }

        [Fact]
        public void ThePanelOfLayoutViewports_CarriesTheLauncher()
        {
            DirectoryInfo folder = new DirectoryInfo(System.AppDomain.CurrentDomain.BaseDirectory);

            while (folder != null && !File.Exists(Path.Combine(folder.FullName, "OpenCAD2D.slnx")))
            {
                folder = folder.Parent;
            }

            XElement panel = XDocument
                .Load(Path.Combine(folder.FullName, "src", "OpenCAD2D.Wpf", "Controls", "CadWorkspace.xaml"))
                .Descendants()
                .Single(e =>
                    e.Name.LocalName == "RibbonPanel"
                    && DialogXaml.English((string)e.Attribute("Title")) == "Layout Viewports"
                );

            Assert.Equal("{Binding ViewportsLauncherCommand}", (string)panel.Attribute("Launcher"));
        }
    }
}
