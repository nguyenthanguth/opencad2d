using System;
using System.IO;
using GeometryHelper;
using GeometryHelper.Enums;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>What the app does with the errors the engine met and went on without (a field that could not be worked out).</summary>
    public class ReviewR3WpfTests
    {
        [Fact]
        public void AnErrorWithAnException_IsWrittenToTheCrashLogAsNotFatal_AndAWarningIsNot()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-r3w-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "crash.log");

            try
            {
                Action<GeometryHelperLogLevel, string, Exception> writer = CadCrashLog.LogWriter(path, () => "REGEN");

                writer(GeometryHelperLogLevel.Warn, "a warning", new InvalidOperationException("warned"));
                Assert.False(File.Exists(path));

                writer(
                    GeometryHelperLogLevel.Err,
                    "CadFields: the fields of 2F were not updated.",
                    new IndexOutOfRangeException("bad field")
                );

                string log = File.ReadAllText(path);
                Assert.Contains("Caught by: GeometryHelperLog.Err: CadFields: the fields of 2F were not updated.", log);
                Assert.Contains("Last command: REGEN", log);
                Assert.Contains("Fatal: no", log);
                Assert.Contains("bad field", log);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }
    }
}
