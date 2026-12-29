using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What the review of Runtime and Colors found, each answer as AutoCAD 2021 gave it for the same call.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class RuntimeReviewTests : Drawings
    {
        private const double Degree = Math.PI / 180.0;

        [Theory]
        [InlineData(AngularUnitFormat.Degrees, "<45", 45 * Degree)]
        [InlineData(AngularUnitFormat.Degrees, "<-45", -45 * Degree)]
        [InlineData(AngularUnitFormat.Degrees, "< 45", 45 * Degree)]
        [InlineData(AngularUnitFormat.Radians, "<45", 45.0)]
        [InlineData(AngularUnitFormat.Radians, "<<45", 45 * Degree)]
        [InlineData(AngularUnitFormat.Grads, "<45", 45 * Math.PI / 200.0)]
        [InlineData(AngularUnitFormat.Grads, "<<45", 45 * Degree)]
        [InlineData(AngularUnitFormat.Degrees, "<N", 90 * Degree)]
        [InlineData(AngularUnitFormat.Degrees, "<50g", 45 * Degree)]
        [InlineData(AngularUnitFormat.Degrees, "--1", Degree)]
        [InlineData(AngularUnitFormat.Degrees, "-+1", -Degree)]
        [InlineData(AngularUnitFormat.Degrees, "+-1", -Degree)]
        [InlineData(AngularUnitFormat.Degrees, "++1", Degree)]
        [InlineData(AngularUnitFormat.Degrees, "- 1", -Degree)]
        [InlineData(AngularUnitFormat.Degrees, "- -1", Degree)]
        [InlineData(AngularUnitFormat.DegreesMinutesSeconds, "--90d", 90 * Degree)]
        [InlineData(AngularUnitFormat.Surveyor, "-N45dE", -45 * Degree)]
        [InlineData(AngularUnitFormat.Radians, "--1.5", 1.5)]
        public void AnAngleWrittenWithAngleBracketsOrTwoSignsIsRead(AngularUnitFormat units, string words, double angle)
        {
            Assert.Equal(angle, Converter.StringToRawAngle(words, units), 14);
        }

        [Theory]
        [InlineData("---1")]
        [InlineData("-<45")]
        [InlineData("@<45")]
        [InlineData("<")]
        [InlineData("-")]
        public void AnAngleOfThreeSignsOrASignBeforeTheBracketIsNone(string words)
        {
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => Converter.StringToRawAngle(words, AngularUnitFormat.Degrees)).ErrorStatus
            );
        }

        [Theory]
        [InlineData(-2)]
        [InlineData(-5)]
        [InlineData(int.MinValue)]
        public void ANegativePrecisionButMinusOneIsNoPlaces(int precision)
        {
            Assert.Equal("0", Converter.DistanceToString(1.0 / 3, DistanceUnitFormat.Decimal, precision));
            Assert.Equal("29", Converter.AngleToString(0.5, AngularUnitFormat.Degrees, precision));
            Assert.Equal("29d", Converter.RawAngleToString(0.5, AngularUnitFormat.DegreesMinutesSeconds, precision));
            Assert.Equal("1'-4\"", Converter.DistanceToString(15.5, DistanceUnitFormat.Architectural, precision));
        }

        [Fact]
        public void TheUnitsAreThoseOfABackgroundDrawingSetToWork()
        {
            using var side = new Database(true, true);
            DxfDatabase units = side.Drawing;
            (units.Lunits, units.Luprec, units.Aunits, units.Auprec, units.Dimzin) = (4, 2, 3, 3, 0);
            (units.Angbase, units.Angdir) = (1.0, true);
            HostApplicationServices.WorkingDatabase = side;

            Assert.Equal("1'-3 1/2\"", Converter.DistanceToString(15.5));
            Assert.Equal("0.500r", Converter.AngleToString(0.5));
            Assert.Equal("-0.500r", Converter.RawAngleToString(-0.5));
            Assert.Equal(27.0, Converter.StringToDistance("2'-3\""));
            Assert.Equal(6.26548245743669, Converter.StringToAngle("45"), 14);
        }

        [Fact]
        public void TheInvariantCultureAloneWritesAnIndexByItsNumber()
        {
            var red = Color.FromColorIndex(ColorMethod.ByAci, 1);
            var converter = new ColorConverter();

            Assert.Equal("red", converter.ConvertTo(null, new CultureInfo(string.Empty), red, typeof(string)));
            Assert.Equal("1", converter.ConvertToInvariantString(red));
        }

        [Fact]
        public void WhatTheLibraryOwnsIsNotEndedByAToolsUsing()
        {
            using (RXClass line = RXObject.GetClass(typeof(Line))) { }

            using (Runtime.Dictionary classes = SystemObjects.ClassDictionary) { }

            using (DynamicLinker linker = SystemObjects.DynamicLinker) { }

            var owned = new DisposableWrapper[]
            {
                RXObject.GetClass(typeof(Line)),
                SystemObjects.ClassDictionary,
                SystemObjects.DynamicLinker,
            };
            Assert.All(owned, o => Assert.False(o.IsDisposed));
            Assert.All(owned, o => Assert.False(o.AutoDelete));
        }

        // Name, DXF name, application, version, flags and the parents, from the class dictionary of AutoCAD 2021.
        [Theory]
        [InlineData("AcDbRasterImage", "IMAGE", "ISM", "20.0", 2175, "AcDbImage AcDbEntity")]
        [InlineData("AcDbWipeout", "WIPEOUT", "WipeOut", "33.174", 2175, "AcDbRasterImage AcDbImage AcDbEntity")]
        [InlineData("AcDbMPolygon", "MPOLYGON", "AcMPolygonObj15", "23.12", 3071, "AcDbEntity")]
        [InlineData(
            "AcDbZombieEntity",
            "ACAD_PROXY_ENTITY",
            "ObjectDBX Classes",
            "19.0",
            0,
            "AcDbProxyEntity AcDbEntity"
        )]
        [InlineData("AcDbHelix", "HELIX", "ObjectDBX Classes", "26.0", 4095, "AcDbSpline AcDbCurve AcDbEntity")]
        [InlineData("AcDbMLeader", "MULTILEADER", "ACDB_MLEADER_CLASS", "33.174", 1025, "AcDbEntity")]
        [InlineData(
            "AcDbArcDimension",
            "ARC_DIMENSION",
            "ObjectDBX Classes",
            "25.20",
            1025,
            "AcDbDimension AcDbEntity"
        )]
        [InlineData("AcDbTable", "ACAD_TABLE", "ObjectDBX Classes", "25.20", 1025, "AcDbBlockReference AcDbEntity")]
        [InlineData(
            "AcDbPdfReference",
            "PDFUNDERLAY",
            "ObjectDBX Classes",
            "26.0",
            4095,
            "AcDbUnderlayReference AcDbEntity"
        )]
        [InlineData(
            "AcDbDwfReference",
            "DWFUNDERLAY",
            "ObjectDBX Classes",
            "26.0",
            1153,
            "AcDbUnderlayReference AcDbEntity"
        )]
        [InlineData(
            "AcDbViewportTableRecord",
            "VPORT",
            "ObjectDBX Classes",
            "19.0",
            0,
            "AcDbAbstractViewTableRecord AcDbSymbolTableRecord"
        )]
        [InlineData("AcDbLayout", "LAYOUT", "ObjectDBX Classes", "22.42", 0, "AcDbPlotSettings")]
        public void AClassHasAutoCadsVersionFlagsAndParents(
            string name,
            string dxfName,
            string app,
            string version,
            int flags,
            string parents
        )
        {
            var made = (RXClass)SystemObjects.ClassDictionary.At(name);
            Assert.NotNull(made);

            Assert.Equal(
                (dxfName, app, Version.Parse(version + ".0.0"), flags),
                (made.DxfName, made.AppName, made.ClassVersion, made.ProxyFlags)
            );
            var chain = new List<string>();

            for (RXClass at = made.MyParent; at != null && at.Name != "AcDbObject"; at = at.MyParent)
            {
                chain.Add(at.Name);
            }

            Assert.Equal(parents, string.Join(' ', chain));
        }

        [Fact]
        public void EveryKindADrawingHoldsHasItsClass()
        {
            DxfDatabase drawing = Db.Drawing;
            (DxfDBObject Object, string Name)[] held =
            {
                (drawing.TextStyleTable, "AcDbTextStyleTable"),
                (drawing.LinetypeTable, "AcDbLinetypeTable"),
                (drawing.DimStyleTable, "AcDbDimStyleTable"),
                (drawing.UcsTable, "AcDbUCSTable"),
                (drawing.ViewTable, "AcDbViewTable"),
                (drawing.ViewportTable, "AcDbViewportTable"),
                (new DxfTextStyleTableRecord(), "AcDbTextStyleTableRecord"),
                (new DxfLinetypeTableRecord(), "AcDbLinetypeTableRecord"),
                (new DxfDimStyleTableRecord(), "AcDbDimStyleTableRecord"),
                (new DxfUcsTableRecord(), "AcDbUCSTableRecord"),
                (new DxfViewTableRecord(), "AcDbViewTableRecord"),
                (drawing.ViewportTable.First(), "AcDbViewportTableRecord"),
                (new DxfDBDictionary(), "AcDbDictionary"),
                (new DxfXrecord(), "AcDbXrecord"),
                (new DxfLayout(), "AcDbLayout"),
                (new DxfPlotSettings(), "AcDbPlotSettings"),
                (new DxfGroup(), "AcDbGroup"),
                (new DxfMLeaderStyle(), "AcDbMLeaderStyle"),
                (new DxfTableStyle(), "AcDbTableStyle"),
                (new DxfGeoData(), "AcDbGeoData"),
                (new DxfRasterImageDef("a.png", new GeoVector2(1, 1)), "AcDbRasterImageDef"),
                (new DxfPdfDefinition("a.pdf", "1"), "AcDbPdfDefinition"),
                (new DxfWipeout(), "AcDbWipeout"),
            };

            Assert.All(held, h => Assert.Equal(h.Name, RXClasses.Of(h.Object).Name));
        }

        // As AutoCAD 2021: the classes named give the instance commands they inherit, run on an object of the class named,
        // and not the static ones.
        [Fact]
        public void AClassNamedByCommandClassHasTheCommandsItInherits()
        {
            Assembly tool = Emit();
            Assembly Find(object sender, ResolveEventArgs args) => args.Name == tool.FullName ? tool : null;
            AppDomain.CurrentDomain.AssemblyResolve += Find;

            try
            {
                MgdHost.Register();
                CadPlugin plugin = CadPlugin.FromAssemblies("Inherits", new[] { tool });
                CadCommandRegistry registry = CadCommandRegistry.CreateDefault();
                plugin.AddTo(registry);
                var session = new CadCommandSession(CadDocument.From(new DxfDatabase("AC1032")), registry);

                Assert.NotNull(registry.Find("RVBASE"));
                Assert.NotNull(registry.Find("RVOWN"));
                Assert.Null(registry.Find("RVSTATIC"));
                string said = Tool.Type(session, "RVBASE");
                Assert.DoesNotContain("abstract", said, StringComparison.OrdinalIgnoreCase);
                // Not Tool.AssertEnded: its count of threads is that of every test running beside this one.
                Assert.False(session.IsRunning);
            }
            finally
            {
                AppDomain.CurrentDomain.AssemblyResolve -= Find;
            }
        }

        // As AutoCAD 2021: with no ExtensionApplication attribute the first class declared that is one is initialized.
        [Fact]
        public void WithoutTheAttributeTheFirstApplicationDeclaredIsTheOne()
        {
            ModuleBuilder module = Module("Apps", out AssemblyBuilder assembly);
            var reader = new MgdCommandReader();
            var problems = new List<string>();

            foreach (string name in new[] { "Zed", "Abe" })
            {
                Application(module, name);
            }

            string made = string.Join(
                ' ',
                assembly
                    .GetTypes()
                    .OrderByDescending(t => t.Name, StringComparer.Ordinal)
                    .Reverse()
                    .Where(t => reader.Read(t, new List<CadReadCommand>(), problems) != null)
                    .Select(t => t.Name)
            );

            Assert.Equal("Zed", made);
            Assert.Empty(problems);
        }

        private static ModuleBuilder Module(string name, out AssemblyBuilder assembly)
        {
            assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run);
            return assembly.DefineDynamicModule(name);
        }

        private static void Application(ModuleBuilder module, string name)
        {
            TypeBuilder type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Class);
            type.AddInterfaceImplementation(typeof(IExtensionApplication));

            foreach (MethodInfo method in typeof(IExtensionApplication).GetMethods())
            {
                MethodBuilder body = type.DefineMethod(method.Name, MethodAttributes.Public | MethodAttributes.Virtual);
                body.GetILGenerator().Emit(OpCodes.Ret);
            }

            type.CreateType();
        }

        // abstract Base { RVBASE; static RVSTATIC } and [assembly: CommandClass(typeof(Derived))] Derived : Base { RVOWN }.
        private static Assembly Emit()
        {
            ModuleBuilder module = Module("Inherits", out AssemblyBuilder assembly);
            TypeBuilder common = module.DefineType(
                "Base",
                TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract
            );
            Command(common, "RVBASE", MethodAttributes.Public);
            Command(common, "RVSTATIC", MethodAttributes.Public | MethodAttributes.Static);
            Type made = common.CreateType();
            TypeBuilder derived = module.DefineType("Derived", TypeAttributes.Public | TypeAttributes.Class, made);
            Command(derived, "RVOWN", MethodAttributes.Public);
            assembly.SetCustomAttribute(
                new CustomAttributeBuilder(
                    typeof(CommandClassAttribute).GetConstructor(new[] { typeof(Type) }),
                    new object[] { derived.CreateType() }
                )
            );
            return assembly;
        }

        private static void Command(TypeBuilder type, string name, MethodAttributes attributes)
        {
            MethodBuilder run = type.DefineMethod(name, attributes);
            run.GetILGenerator().Emit(OpCodes.Ret);
            run.SetCustomAttribute(
                new CustomAttributeBuilder(
                    typeof(CommandMethodAttribute).GetConstructor(new[] { typeof(string) }),
                    new object[] { name }
                )
            );
        }
    }
}
