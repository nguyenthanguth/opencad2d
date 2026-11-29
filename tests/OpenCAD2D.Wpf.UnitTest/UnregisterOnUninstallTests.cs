using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// <c>--unregister</c> as the setup's uninstaller runs it, with no check of its own: the exe decides, so that an
    /// association written by another OpenCAD2D folder is left. Written to a fake of the user's classes, never to the
    /// registry.
    /// </summary>
    public sealed class UnregisterOnUninstallTests
    {
        private const string Installed = @"C:\Users\Me\AppData\Local\Programs\OpenCAD2D\OpenCAD2D.exe";
        private const string Copy = @"D:\Tools\OpenCAD2D\OpenCAD2D.exe";

        [Fact]
        public void Unregister_FromTheInstallThatRegistered_RemovesTheAssociation()
        {
            var classes = new Classes();
            var host = new CadAppHost("OpenCAD2D", Path.GetTempPath());
            host.Associate("--register", classes, Installed, new StringWriter());

            var output = new StringWriter();
            Assert.Equal(0, host.Associate("--unregister", classes, Installed.ToUpperInvariant(), output));

            Assert.False(classes.Keys.ContainsKey("OpenCAD2D.Drawing"));
            Assert.Contains("no longer open with OpenCAD2D", output.ToString());
        }

        [Fact]
        public void Unregister_FromAnotherFolder_LeavesTheAssociationOfTheInstall()
        {
            var classes = new Classes();
            var host = new CadAppHost("OpenCAD2D", Path.GetTempPath());
            host.Associate("--register", classes, Installed, new StringWriter());

            var output = new StringWriter();
            Assert.Equal(0, host.Associate("--unregister", classes, Copy, output));

            Assert.Equal("\"" + Installed + "\" \"%1\"", classes.GetValue(@"OpenCAD2D.Drawing\shell\open\command", ""));
            Assert.Equal("OpenCAD2D.Drawing", classes.GetValue(".dxf", ""));
            Assert.Contains("left as it is", output.ToString());
        }

        [Fact]
        public void Unregister_WhereNothingIsRegistered_IsNothingToDo()
        {
            var classes = new Classes();
            var host = new CadAppHost("OpenCAD2D", Path.GetTempPath());

            Assert.Equal(0, host.Associate("--unregister", classes, Installed, new StringWriter()));
            Assert.Empty(classes.Keys);
        }

        [Fact]
        public void Unregister_OfAnExeWhoseNameOnlyStartsLikeTheInstalledOne_LeavesTheAssociation()
        {
            var classes = new Classes();
            var host = new CadAppHost("OpenCAD2D", Path.GetTempPath());
            host.Associate("--register", classes, Installed + ".old", new StringWriter());

            host.Associate("--unregister", classes, Installed, new StringWriter());

            Assert.True(classes.Keys.ContainsKey("OpenCAD2D.Drawing"));
        }

        /// <summary>The user's classes in memory: keys by their path, case not minded, each with its values.</summary>
        private sealed class Classes : ICadUserClasses
        {
            public Dictionary<string, Dictionary<string, string>> Keys { get; } =
                new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

            public string GetValue(string key, string name) =>
                Keys.TryGetValue(key, out var values) && values.TryGetValue(name, out string value) ? value : null;

            public void SetValue(string key, string name, string value)
            {
                if (!Keys.TryGetValue(key, out var values))
                {
                    values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    Keys[key] = values;
                }

                values[name] = value;
            }

            public void DeleteValue(string key, string name)
            {
                if (Keys.TryGetValue(key, out var values))
                {
                    values.Remove(name);
                }
            }

            public void DeleteKey(string key)
            {
                foreach (string path in new List<string>(Keys.Keys))
                {
                    if (
                        string.Equals(path, key, StringComparison.OrdinalIgnoreCase)
                        || path.StartsWith(key + @"\", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        Keys.Remove(path);
                    }
                }
            }

            public void NotifyShell() { }
        }
    }
}
