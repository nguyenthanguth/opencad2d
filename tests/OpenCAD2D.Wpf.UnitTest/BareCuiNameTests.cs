using System;
using System.IO;
using System.Threading;
using OpenCAD2D.Tests;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// CUILOAD with a name that has no folder, as AutoCAD 2021 looks for a file of code at LEGACYCODESEARCH 0: on the support
    /// path, not in the current folder; at 1 there too.
    /// </summary>
    public sealed class BareCuiNameTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c80cui-" + Guid.NewGuid().ToString("N"));
        private readonly string _name = "c80" + Guid.NewGuid().ToString("N") + ".cuix";
        private readonly string _current;

        public BareCuiNameTests()
        {
            Directory.CreateDirectory(_folder);
            _current = CuixFiles.Steelwork().Write(Path.Combine(Directory.GetCurrentDirectory(), _name));
        }

        public void Dispose()
        {
            File.Delete(_current);
            Directory.Delete(_folder, true);
        }

        private static void OnWindowThread(Action body)
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    body();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheFileOfTheCurrentFolder_IsLoadedOnlyAtLegacyCodeSearch1(bool legacy) =>
            OnWindowThread(() =>
            {
                var model = new MainViewModel
                {
                    SettingsPath = Path.Combine(_folder, "settings.json"),
                    ShowMissingShx = null,
                };
                GlobalSettings settings = model.Settings.Clone();
                settings.SecureLoad = 0;
                settings.LegacyCodeSearch = legacy;
                model.ApplySettings(settings);
                string room = Path.Combine(_folder, "room.dxf");
                TestFiles.Room(out _, out _).Save(room);
                Assert.True(model.Open(room));

                model.Session.Feed("CUILOAD");
                model.Session.Feed(_name);

                string said = string.Join("\n", model.Session.History);

                if (legacy)
                {
                    Assert.Contains("Customization group STEELWORK loaded", said);
                }
                else
                {
                    Assert.Contains("Customization file " + _name + " was not found.", said);
                }
            });
    }
}
