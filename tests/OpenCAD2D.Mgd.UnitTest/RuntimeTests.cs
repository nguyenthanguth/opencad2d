using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The namespace Runtime, each answer as AutoCAD 2021 gave it for the same call.</summary>
    public sealed class RuntimeTests
    {
        [Theory]
        [InlineData(ErrorStatus.InvalidInput, "eInvalidInput")]
        [InlineData(ErrorStatus.OK, "eOk")]
        [InlineData(ErrorStatus.NotOpenForWrite, "eNotOpenForWrite")]
        [InlineData(ErrorStatus.AlreadyInDB, "eAlreadyInDb")]
        [InlineData(ErrorStatus.FileLockedByAutoCAD, "eFileLockedByACAD")]
        [InlineData(ErrorStatus.InternetInCache, "eInetInCache")]
        [InlineData((ErrorStatus)123456, "Unknown error 123456")]
        public void AnExceptionsMessageIsTheNameAsAutoCadWritesIt(ErrorStatus status, string words)
        {
            Assert.Equal(words, new Exception(status).Message);
            Assert.Equal(words, Utilities.GetErrorStatus(status));
        }

        [Fact]
        public void AnExceptionsStatusCanBeSetAndItsMessageStays()
        {
            var exception = new Exception(ErrorStatus.InvalidInput) { ErrorStatus = ErrorStatus.WasErased };
            var cause = new InvalidOperationException("in");

            Assert.Equal((ErrorStatus.WasErased, "eInvalidInput"), (exception.ErrorStatus, exception.Message));
            Assert.Equal(ErrorStatus.InvalidInput, new Exception().ErrorStatus);
            Assert.Same(cause, new Exception(ErrorStatus.WasErased, "out", cause).InnerException);
        }

        [Fact]
        public void TheClassesAreAutoCads()
        {
            RXClass line = RXObject.GetClass(typeof(Line));
            RXClass curve = RXObject.GetClass(typeof(Curve));

            Assert.Equal(("AcDbLine", "LINE", "ObjectDBX Classes"), (line.Name, line.DxfName, line.AppName));
            Assert.Equal(new Version(19, 0, 0, 0), line.ClassVersion);
            Assert.Same(curve, line.MyParent);
            Assert.True(line.IsDerivedFrom(RXObject.GetClass(typeof(Entity))) && line.IsDerivedFrom(line));
            Assert.False(curve.IsDerivedFrom(line));
            Assert.True(line == RXObject.GetClass(typeof(Line)));
            Assert.Throws<NullReferenceException>(() => line.IsDerivedFrom(null));
            Assert.Equal("AcDbLine>AcDbCurve>AcDbEntity>AcDbObject>AcGiDrawable>AcRxObject>", Chain(line));
            Assert.Equal(("TABLE", "AcDbSymbolTable"), (Of<BlockTable>().DxfName, Of<BlockTable>().MyParent.Name));
            Assert.Equal("", curve.DxfName);
            Assert.Equal("AcRxClass", line.GetRXClass().Name);
            Assert.Null(RXObject.GetClass(typeof(OpenCAD2D.Colors.Color)));
            Assert.Throws<NullReferenceException>(() => RXObject.GetClass(null));
            Assert.Equal(typeof(Line), line.GetRuntimeType());
            Assert.Null(line.Clone());
            Assert.Equal(0, line.CompareTo(curve));
            Assert.False(line.AutoDelete || line.IsDisposed);
            Assert.True(((Line)line.Create()).ObjectId.IsNull);
            Assert.Throws<NullReferenceException>(() => curve.Create());
        }

        // AcDbEntity with the DXF name of the file for what has no class of AutoCAD's here, the same one each time.
        [Fact]
        public void AnObjectsClassIsFoundFromTheDrawing()
        {
            var line = new GeometryHelper.Dxf.DxfLine();
            var ellipse = new GeometryHelper.Dxf.DxfEllipse();
            GeometryHelper.Dxf.DxfEntity other = GeometryHelper
                .Dxf.DxfDatabase.Parse("0\nSECTION\n2\nENTITIES\n0\nLIGHT\n5\n100\n8\n0\n0\nENDSEC\n0\nEOF\n")
                .ModelSpace.Single();

            Assert.Same(Of<Line>(), RXClasses.Of(line));
            Assert.Equal(("AcDbEllipse", "ELLIPSE"), (RXClasses.Of(ellipse).Name, RXClasses.Of(ellipse).DxfName));
            RXClass unnamed = RXClasses.Of(other);
            Assert.Equal(("AcDbEntity", "LIGHT"), (unnamed.Name, unnamed.DxfName));
            Assert.Same(unnamed, RXClasses.Of(other));
            Assert.True(unnamed.IsDerivedFrom(Of<Entity>()));
        }

        // A wrapper made by a later bundle has to be given its class.
        [Fact]
        public void EveryWrapperOfADrawingsObjectHasAClassOfItsOwn()
        {
            string[] without = typeof(DBObject)
                .Assembly.GetExportedTypes()
                .Where(t => typeof(DBObject).IsAssignableFrom(t) && RXObject.GetClass(t).GetRuntimeType() != t)
                .Select(t => t.Name)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();
            Assert.Empty(without);
        }

        [Fact]
        public void TheClassDictionaryFindsANameWhateverItsCase()
        {
            Runtime.Dictionary classes = SystemObjects.ClassDictionary;

            Assert.Same(Of<Line>(), classes.At("acdbline"));
            Assert.Same(Of<Line>(), classes["AcDbLine"]);
            Assert.Equal("AcDbLine", classes.KeyAt(classes.IdAt("ACDBLINE")));
            Assert.Same(Of<Line>(), classes.At(classes.IdAt("AcDbLine")));
            Assert.Null(classes.At("nothing"));
            Assert.Null(classes.At(10000000));
            Assert.Equal((0, ""), (classes.IdAt("nothing"), classes.KeyAt(-1)));
            Assert.False(classes.Contains("LINE"));
            Assert.True(classes.IsCaseSensitive && classes.IsSorted && classes.DeletesObjects);
            var entries = ((IDictionary)classes).Cast<DictionaryEntry>().ToList();
            Assert.Equal(classes.Count, entries.Count);
            Assert.Equal(
                entries.Select(e => (string)e.Key).OrderBy(k => k, StringComparer.OrdinalIgnoreCase),
                entries.Select(e => (string)e.Key)
            );
            Assert.Throws<NotSupportedException>(() => ((IDictionary)classes).Add("x", Of<Line>()));
        }

        [Fact]
        public void NoNativeModuleIsLoaded()
        {
            DynamicLinker linker = SystemObjects.DynamicLinker;

            Assert.False(linker.IsModuleLoaded("acdbmgd.dll"));
            Assert.Empty(linker.GetLoadedModules().Cast<string>());
            Assert.Equal(1033, linker.ProductLcid);
            Assert.Throws<InvalidOperationException>(() => linker.LoadModule("nothing.arx", false, false));
            Assert.Throws<InvalidOperationException>(() => linker.LoadApp(null, false, false));
            Assert.Throws<InvalidOperationException>(() => linker.UnloadModule("nothing.arx", false));
            Assert.Throws<InvalidOperationException>(() => linker.UnloadApp("nothing", false));
        }

        [Fact]
        public void ATypedValueIsACodeAndAValue()
        {
            CultureInfo german = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("(70,5)", new TypedValue(70, 5).ToString(CultureInfo.InvariantCulture));
            Assert.Equal("(5005,)", new TypedValue(5005).ToString(german));
            Assert.Equal("(5005,0,333333333333333)", new TypedValue(5005, 1.0 / 3).ToString(german));
            Assert.Equal("(5005,(1,2,3))", new TypedValue(5005, new Point3d(1, 2, 3)).ToString(german));
            Assert.Equal((-32768, 1, -31072, 0), (Code(32768), Code(65537), Code(100000), Code(int.MinValue)));
            Assert.True(new TypedValue(1, "a") == new TypedValue(1, "a"));
            Assert.True(new TypedValue(1, 5) != new TypedValue(1, 5.0));
            Assert.True(new TypedValue(1, 5) != new TypedValue(2, 5));
            Assert.Equal(new TypedValue(1, "a").GetHashCode(), new TypedValue(1, "a").GetHashCode());
        }

        [Fact]
        public void ReservedNamesAreWrittenAsAutoCadWritesThem()
        {
            Assert.Equal("ByLayer", Utilities.TranslateReservedString("bylayer"));
            Assert.Equal("2D Wireframe", Utilities.TranslateReservedString("2dwireframe"));
            Assert.Equal("Title", Utilities.TranslateReservedString("_title"));
            Assert.Equal("x", Utilities.TranslateReservedString("x"));
            Assert.Null(Utilities.TranslateReservedString(null));
            Assert.Equal("Defpoints", Utilities.GetReservedString(ReservedStringEnumType.DefPoints, false));
            Assert.Equal("_HEADER", Utilities.GetReservedString(ReservedStringEnumType.Header, false));
            Assert.Equal("Header", Utilities.GetReservedString(ReservedStringEnumType.Header, true));
            var names = Enum.GetValues<ReservedStringEnumType>().Select(r => Utilities.GetReservedString(r, true));
            Assert.Equal(25, names.Count());
        }

        [Fact]
        public void InteropTurnsANumberIntoAnException()
        {
            Interop.Check(0);
            Interop.CheckAds(5100);
            Assert.True(Interop.CheckAdsForCancel(5100));
            Assert.False(Interop.CheckAdsForCancel(-5002));
            Assert.Equal(ErrorStatus.InvalidInput, Refused(() => Interop.CheckAds(0)));
            Assert.Equal(ErrorStatus.InvalidInput, Refused(() => Interop.CheckAdsForCancel(5101)));
            Assert.Equal(ErrorStatus.WasNotOpenForWrite, Refused(() => Interop.Check(100)));
            Assert.Equal(ErrorStatus.OK, Refused(() => Interop.ThrowExceptionForErrorStatus(0)));
            Assert.Throws<InvalidOperationException>(() => Interop.CheckBool(false));
            Assert.Throws<InvalidOperationException>(() => Interop.CheckBoolean(0));
            Assert.Throws<NullReferenceException>(() => Interop.CheckNull(IntPtr.Zero));
        }

        [Fact]
        public void ALispFunctionHasItsNamesAndNothingElse()
        {
            var one = new LispFunctionAttribute("f");
            var full = new LispFunctionAttribute("f", "l", "file", "topic");
            var topic = new LispFunctionAttribute("f", "l", "topic");
            ICommandLineCallable callable = one;

            Assert.Null(one.LocalizedNameId ?? one.HelpFileName ?? one.HelpTopic);
            Assert.Equal(("file", "topic"), (full.HelpFileName, full.HelpTopic));
            Assert.Equal((null, "topic"), (topic.HelpFileName, topic.HelpTopic));
            Assert.Equal((CommandFlags.Defun, null), (callable.Flags, callable.GroupName));
            Assert.Equal(AttributeTargets.Assembly, Usage<CommandClassAttribute>().ValidOn);
            Assert.True(Usage<CommandClassAttribute>().AllowMultiple);
            Assert.Equal(AttributeTargets.Assembly, Usage<ExtensionApplicationAttribute>().ValidOn);
            Assert.IsAssignableFrom<ICommandLineCallable>(new CommandMethodAttribute("g"));
        }

        [Fact]
        public void TheKeysOfTheRegistryAreRead()
        {
            using RegistryKey environment = Registry.CurrentUser.OpenSubKey("Environment");

            Assert.NotNull(environment.GetValue("TEMP"));
            Assert.Contains("TEMP", environment.GetValueNames());
            Assert.Null(Registry.CurrentUser.OpenSubKey("Software\\OpenCAD2D.Tests.NoSuchKey"));
        }

        [Theory]
        // With no attribute AutoCAD 2021 initializes the first application declared alone (measured with NETLOAD).
        [InlineData(false, "A B", "E1")]
        [InlineData(true, "A", "E2")]
        public void AToolThatNamesItsClassesHasThoseAlone(bool named, string commands, string applications)
        {
            Assembly tool = Emit(named);
            // The runtime looks the types an attribute of the assembly names up by the assembly's name.
            Assembly Find(object sender, ResolveEventArgs args) => args.Name == tool.FullName ? tool : null;
            AppDomain.CurrentDomain.AssemblyResolve += Find;
            var reader = new MgdCommandReader();
            var read = new List<CadReadCommand>();
            var problems = new List<string>();

            string made = string.Join(
                ' ',
                tool.GetTypes()
                    .OrderBy(t => t.Name, StringComparer.Ordinal)
                    .Where(t => reader.Read(t, read, problems) != null)
                    .Select(t => t.Name)
            );

            AppDomain.CurrentDomain.AssemblyResolve -= Find;
            Assert.Empty(problems);
            Assert.Equal(commands, string.Join(' ', read.Select(c => c.Name).OrderBy(n => n, StringComparer.Ordinal)));
            Assert.Equal(applications, made);
        }

        // A tool of two classes with a command each and two applications; named, it names A and E2.
        private static Assembly Emit(bool named)
        {
            var assembly = AssemblyBuilder.DefineDynamicAssembly(
                new AssemblyName("Named" + named),
                AssemblyBuilderAccess.Run
            );
            ModuleBuilder module = assembly.DefineDynamicModule("Named");

            foreach (string name in new[] { "A", "B" })
            {
                TypeBuilder type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Class);
                MethodBuilder run = type.DefineMethod("Run", MethodAttributes.Public | MethodAttributes.Static);
                run.GetILGenerator().Emit(OpCodes.Ret);
                run.SetCustomAttribute(
                    new CustomAttributeBuilder(
                        typeof(CommandMethodAttribute).GetConstructor(new[] { typeof(string) }),
                        new object[] { name }
                    )
                );
                type.CreateType();
            }

            foreach (string name in new[] { "E1", "E2" })
            {
                TypeBuilder type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Class);
                type.AddInterfaceImplementation(typeof(IExtensionApplication));

                foreach (MethodInfo method in typeof(IExtensionApplication).GetMethods())
                {
                    MethodBuilder body = type.DefineMethod(
                        method.Name,
                        MethodAttributes.Public | MethodAttributes.Virtual
                    );
                    body.GetILGenerator().Emit(OpCodes.Ret);
                }

                type.CreateType();
            }

            if (named)
            {
                assembly.SetCustomAttribute(Naming(typeof(CommandClassAttribute), module.GetType("A")));
                assembly.SetCustomAttribute(Naming(typeof(ExtensionApplicationAttribute), module.GetType("E2")));
            }

            return assembly;
        }

        private static CustomAttributeBuilder Naming(Type attribute, Type named) =>
            new CustomAttributeBuilder(attribute.GetConstructor(new[] { typeof(Type) }), new object[] { named });

        private static RXClass Of<T>() => RXObject.GetClass(typeof(T));

        private static string Chain(RXClass from) =>
            from == null ? string.Empty : from.Name + ">" + Chain(from.MyParent);

        private static int Code(int code) => new TypedValue(code).TypeCode;

        private static ErrorStatus Refused(Action call) => Assert.Throws<Exception>(call).ErrorStatus;

        private static AttributeUsageAttribute Usage<T>() => typeof(T).GetCustomAttribute<AttributeUsageAttribute>();
    }
}
