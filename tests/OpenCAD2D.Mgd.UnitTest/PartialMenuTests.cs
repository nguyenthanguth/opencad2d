using System;
using System.Collections.Generic;
using OpenCAD2D.ApplicationServices;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Application.LoadPartialMenu and UnloadPartialMenu (M32), which the window of the app answers.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class PartialMenuTests
    {
        private sealed class Window : ICadPartialMenus
        {
            public List<string> Asked { get; } = new List<string>();

            public bool Load(string file)
            {
                Asked.Add("load " + file);
                return true;
            }

            public bool Unload(string nameOrFile)
            {
                Asked.Add("unload " + nameOrFile);
                return nameOrFile == "STEELWORK";
            }
        }

        [Fact]
        public void TheWindowAnswers_AndWithNoneTheAnswerIsFalse()
        {
            ICadPartialMenus before = CadCodeHost.PartialMenus;

            try
            {
                var window = new Window();
                CadCodeHost.PartialMenus = window;

                Assert.True(Application.LoadPartialMenu(@"D:\Tools\steelwork.cuix"));
                Assert.True(Application.UnloadPartialMenu("STEELWORK"));
                Assert.False(Application.UnloadPartialMenu("OTHER"));
                Assert.Equal(
                    new[] { @"load D:\Tools\steelwork.cuix", "unload STEELWORK", "unload OTHER" },
                    window.Asked
                );
                Assert.Throws<ArgumentNullException>(() => Application.LoadPartialMenu(null));

                CadCodeHost.PartialMenus = null;

                Assert.False(Application.LoadPartialMenu("x.cuix"));
                Assert.False(Application.UnloadPartialMenu("x.cuix"));
            }
            finally
            {
                CadCodeHost.PartialMenus = before;
            }
        }
    }
}
