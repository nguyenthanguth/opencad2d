using System;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The generated enums, at AutoCAD 2021's numbers.</summary>
    public sealed class EnumTests
    {
        [Fact]
        public void Numbers_AreThoseOfAutoCad()
        {
            Assert.Equal(0, (int)ErrorStatus.OK);
            Assert.Equal(1, (int)ErrorStatus.NotImplementedYet);
            Assert.Equal(-2, (int)LineWeight.ByBlock);
            Assert.Equal(211, (int)LineWeight.LineWeight211);
            Assert.Equal(1, (int)OpenMode.ForWrite);
            Assert.Equal(int.MinValue, (int)CommandFlags.TempShowDynDimension);
        }

        [Fact]
        public void Flags_AreOnTheEnumsAutoCadMarks()
        {
            Assert.NotEmpty(typeof(CommandFlags).GetCustomAttributes(typeof(FlagsAttribute), false));
            Assert.Empty(typeof(LineWeight).GetCustomAttributes(typeof(FlagsAttribute), false));
        }

        [Fact]
        public void EveryEnumOfTheInterface_IsThere()
        {
            Assert.Equal(336, typeof(ErrorStatus).Assembly.GetExportedTypes().Count(t => t.IsEnum));
        }
    }
}
