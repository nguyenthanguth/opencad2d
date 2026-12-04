using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D
{
    /// <summary>
    /// Stops WPF tests from registering their STA threads with the Windows Text Services Framework (TSF). Without this, every
    /// test that pumps a WPF dispatcher or creates an offscreen <see cref="System.Windows.Interop.HwndSource"/> or
    /// <see cref="System.Windows.Window"/> registers a TSF client through two independent paths—WPF's internal
    /// <c>MS.Internal.TextServicesLoader</c> and Win32 <c>Imm32</c>/<c>CtfImm</c> on <c>CreateWindowEx</c>—which loads
    /// <c>msctfmonitor.dll</c> and leaks private memory into the <c>taskhostw.exe</c> process hosting
    /// <c>\Microsoft\Windows\TextServicesFramework\MsCtfMonitor</c> across thousands of tests. Linked into each WPF test
    /// assembly so its module initializer disables both paths once per test process before any window or dispatcher is created.
    /// </summary>
    internal static class WpfTestTsf
    {
        private const uint AllThreads = uint.MaxValue;

        [DllImport("imm32.dll")]
        private static extern bool ImmDisableIME(uint idThread);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("msctf.dll")]
        private static extern int TF_GetThreadMgr(out IntPtr pptim);

        /// <summary>Gets whether WPF's <c>MS.Internal.TextServicesLoader.ServicesInstalled</c> reports TSF as installed.</summary>
        internal static bool ServicesInstalled
        {
            get
            {
                Type loader = typeof(Dispatcher).Assembly.GetType("MS.Internal.TextServicesLoader", throwOnError: true);
                PropertyInfo property = loader.GetProperty(
                    "ServicesInstalled",
                    BindingFlags.Static | BindingFlags.NonPublic
                );
                return (bool)property.GetValue(null);
            }
        }

        /// <summary>
        /// Disables Win32 IMM/TSF for every thread in this test process and marks WPF's <c>TextServicesLoader</c> as
        /// <c>NotInstalled</c> before any test runs. Safe to call more than once.
        /// </summary>
        [ModuleInitializer]
        internal static void Disable()
        {
            // Stops Win32 CreateWindowEx -> Imm32/CtfImm from creating a per-thread ITfThreadMgr and loading msctfmonitor.dll.
            // Must run before the process creates its first window.
            ImmDisableIME(AllThreads);

            // Stops WPF's Dispatcher, TextServicesContext, InputMethod and TextServicesHost from calling TF_CreateThreadMgr.
            Type loader = typeof(Dispatcher).Assembly.GetType("MS.Internal.TextServicesLoader");

            if (loader == null)
            {
                return;
            }

            FieldInfo stateField = loader.GetField("s_servicesInstalled", BindingFlags.Static | BindingFlags.NonPublic);
            Type stateEnum = loader.GetNestedType("InstallState", BindingFlags.NonPublic);

            if (stateField == null || stateEnum == null)
            {
                return;
            }

            object notInstalled = Enum.Parse(stateEnum, "NotInstalled");
            FieldInfo lockField = loader.GetField(
                "s_servicesInstalledLock",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            object gate = lockField?.GetValue(null);

            if (gate != null)
            {
                lock (gate)
                {
                    stateField.SetValue(null, notInstalled);
                }
            }
            else
            {
                stateField.SetValue(null, notInstalled);
            }
        }

        /// <summary>Whether the current thread has a native TSF <c>ITfThreadMgr</c>, without creating one or loading <c>msctf.dll</c>.</summary>
        internal static bool CurrentThreadHasThreadManager()
        {
            if (GetModuleHandle("msctf.dll") == IntPtr.Zero)
            {
                return false;
            }

            if (TF_GetThreadMgr(out IntPtr manager) == 0 && manager != IntPtr.Zero)
            {
                Marshal.Release(manager);
                return true;
            }

            return false;
        }

        /// <summary>Whether WPF's <c>TextServicesContext</c> on the current dispatcher has activated an <c>ITfThreadMgr</c>.</summary>
        internal static bool CurrentThreadActivatedWpfTextServices()
        {
            Type contextType = typeof(InputMethod).Assembly.GetType("System.Windows.Input.TextServicesContext");
            PropertyInfo current = contextType?.GetProperty(
                "DispatcherCurrent",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            object context = current?.GetValue(null);

            if (context == null)
            {
                return false;
            }

            FieldInfo activated = contextType.GetField(
                "_istimactivated",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            return activated != null && (bool)activated.GetValue(context);
        }

        /// <summary>The TSF monitor/UI DLLs (<c>msctfmonitor.dll</c>, <c>msctfui.dll</c>) currently loaded in this process.</summary>
        internal static string[] LoadedMonitorModules() =>
            Process
                .GetCurrentProcess()
                .Modules.Cast<ProcessModule>()
                .Select(m => m.ModuleName)
                .Where(n =>
                    string.Equals(n, "msctfmonitor.dll", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(n, "msctfui.dll", StringComparison.OrdinalIgnoreCase)
                )
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToArray();
    }
}
