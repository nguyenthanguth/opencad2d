using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf.Plugins
{
    // WPF keeps the name of every assembly loaded at the time it looks an address up (a theme, a picture, a window's XAML),
    // in static lists that hold a plugin's collectible assembly for good: one dropped menu after a plugin was loaded, and
    // unloading it never freed it. There is no way in but by name: where a later WPF has no such list, nothing is done.
    internal static class WpfAssemblyNames
    {
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;

        // PresentationCore and WindowsBase each keep one; a type of each names its assembly.
        private static readonly Type[] Keepers = { typeof(UIElement), typeof(Dispatcher) };

        internal static void Forget(Func<Assembly, bool> gone)
        {
            foreach (Type keeper in Keepers)
            {
                Type helper = keeper.Assembly.GetType(
                    "MS.Internal." + keeper.Assembly.GetName().Name + ".SafeSecurityHelper"
                );

                if (
                    helper?.GetField("_assemblies", Hidden)?.GetValue(null) is IDictionary names
                    && helper.GetField("syncObject", Hidden)?.GetValue(null) is object sync
                )
                {
                    lock (sync)
                    {
                        foreach (Assembly assembly in names.Keys.OfType<Assembly>().Where(gone).ToList())
                        {
                            names.Remove(assembly);
                        }
                    }
                }
            }
        }
    }
}
