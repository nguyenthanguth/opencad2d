using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>M29's review: SystemVariableChanged of the window's toggles. No window is shown.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class WindowToggleReviewTests
    {
        private static void OnModel(Action<MainViewModel> test)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                string folder = Directory.CreateTempSubdirectory("m29w").FullName;

                try
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder, "settings.json") };
                    model.SetCanvasSize(1000, 600);
                    // Every hook and request of the window is let go, as the Wpf suite does, so that no dialog is shown.
                    foreach (
                        PropertyInfo hook in typeof(MainViewModel)
                            .GetProperties()
                            .Where(p => p.CanWrite && typeof(Delegate).IsAssignableFrom(p.PropertyType))
                    )
                    {
                        hook.SetValue(model, null);
                    }

                    foreach (
                        EventInfo request in typeof(MainViewModel).GetEvents().Where(e => e.Name.EndsWith("Requested"))
                    )
                    {
                        FieldInfo field = typeof(MainViewModel).GetField(
                            request.Name,
                            BindingFlags.Instance | BindingFlags.NonPublic
                        )
                            ?? typeof(MainViewModel).GetField(
                                "_" + request.Name,
                                BindingFlags.Instance | BindingFlags.NonPublic
                            );
                        field?.SetValue(model, null);
                    }

                    model.ShowMissingShx = dialog => false;
                    model.NewDrawing();
                    test(model);
                }
                catch (Exception e)
                {
                    failure = e;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.True(failure == null, failure?.ToString());
        }

        [Fact]
        public void A_toggle_of_the_status_bar_and_SETVAR_tell_the_variable_once()
        {
            OnModel(model =>
            {
                CadCommandSession session = model.Session;
                HostApplicationServices.ActiveDocument = () => session.Document;
                HostApplicationServices.SessionOf = d => d == session.Document ? session : null;

                try
                {
                    var told = new List<string>();
                    Database db = Database.Of(session.Document);
                    db.SystemVariableChanged += (s, e) => told.Add(e.Name);
                    var said = new List<string>();

                    foreach (string name in new[] { "ORTHO", "GRID", "SNAP", "OSNAP", "POLAR", "OTRACK", "DYN", "LWT" })
                    {
                        var toggle = model.Toggles.FirstOrDefault(t => t.Name == name);

                        if (toggle == null)
                        {
                            said.Add(name + " missing");
                            continue;
                        }

                        told.Clear();
                        toggle.IsOn = !toggle.IsOn;
                        said.Add(name + ":" + string.Join(",", told));
                    }

                    told.Clear();
                    model.Execute("ORTHOMODE");
                    model.Execute(model.Toggles.First(t => t.Name == "ORTHO").IsOn ? "0" : "1");
                    said.Add("SETVAR ORTHOMODE:" + string.Join(",", told));
                    Assert.Equal(
                        "ORTHO:ORTHOMODE,AUTOSNAP | GRID:GRIDMODE | SNAP:SNAPMODE | OSNAP:OSMODE | POLAR:AUTOSNAP,ORTHOMODE | OTRACK:AUTOSNAP | DYN:DYNMODE | LWT:LWDISPLAY | SETVAR ORTHOMODE:ORTHOMODE",
                        string.Join(" | ", said)
                    );
                }
                finally
                {
                    HostApplicationServices.ActiveDocument = null;
                    HostApplicationServices.SessionOf = null;
                }
            });
        }
    }
}
