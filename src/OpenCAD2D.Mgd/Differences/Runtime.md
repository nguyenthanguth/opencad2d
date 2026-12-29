# OpenCAD2D.Runtime

## To come

| Name | What is not there | Bundle |
|---|---|---|
| `Runtime.Variable` | not made, every member of it; only its nested enums are: a tool makes no system variables of its own | none |
| `Runtime.CommandMethodAttribute` | `LocalizedNameId`, the shortcut menu and the help are kept and not used: not made, as no resources of a tool's words are read and a tool has no shortcut menu or help here | none |
| `Runtime.Dictionary.AtKeyAndIdPut`, `Runtime.Dictionary.AtPut`, `Runtime.Dictionary.Remove`, `Runtime.Dictionary.ResetKey` | not made: a tool's own classes and services are not registered, so the class dictionary is read only | none |
| `Runtime.DynamicLinker.ModuleLoadAborted`, `Runtime.DynamicLinker.ModuleLoaded`, `Runtime.DynamicLinker.ModuleLoading`, `Runtime.DynamicLinker.ModuleUnloadAborted`, `Runtime.DynamicLinker.ModuleUnloaded`, `Runtime.DynamicLinker.ModuleUnloading`, `Runtime.DynamicLinkerEventArgs`, `Runtime.ModuleLoadAbortedEventHandler`, `Runtime.ModuleLoadedEventHandler`, `Runtime.ModuleLoadingEventHandler`, `Runtime.ModuleUnloadAbortedEventHandler`, `Runtime.ModuleUnloadedEventHandler`, `Runtime.ModuleUnloadingEventHandler` | not made: AutoCAD raises them for its native modules and for no .NET tool (measured with NETLOAD), and OpenCAD2D loads none | none |
| `Runtime.SystemObjects.ServiceDictionary`, `Runtime.Factory`, `Runtime.ICondition`, `Runtime.EnvVarExistsConditionAttribute`, `Runtime.FileExistsConditionAttribute`, `Runtime.PerDocumentClassAttribute`, `Runtime.LenientResourceManager`, `Runtime.SynchronizationContext` | not made: none of the converted tools uses them; they are a tool's own services, the conditions of a demand-loaded ARX and helpers of resources and threads | none |
| `Runtime.SystemObjects.Variables`, `Runtime.Variables`, `Runtime.Variable.RangeInfo`, `Runtime.SystemVariableEnumerator`, `Runtime.VariableChangedEventArgs`, `Runtime.VariableChangedEventHandler`, `Runtime.VariableChangingEventArgs`, `Runtime.VariableChangingEventHandler`, `Runtime.ExceptionFilter`, `Runtime.UnhandledExceptionFilter`, `Runtime.ShowExceptionDialogHandler`, `Runtime.ProgressMeter.DeleteUnmanagedObject` | not made: none of the converted tools makes variables of its own (those AutoLISP's `vlax-ldata` and the drawing's dictionaries keep are read as they are), and an unhandled exception of a command is written on the command line, with no dialog | none |
| `Runtime.Dictionary` | the protected members of `IDictionary` are not made (they are explicit ones here): no code of a tool can reach them in a sealed class | none |
| `Runtime.Overrule` | not made | M23, M24 |

## Differs

| Name | How it differs, and why | Bundle |
|---|---|---|
| `Runtime.IExtensionApplication` | `Terminate` runs when the tool is unloaded or reloaded as well as when the app closes: AutoCAD unloads no .NET tool | M01 |
| `Runtime.CommandMethodAttribute` | an `async void` command goes on after `await` on the window's thread, its command already ended; with no window the command waits for it. Another command started while a tool waits at a question hands the tool Cancel first and starts once the tool's code has returned. A tool that asks again each time it is told Cancel is stopped by `OperationCanceledException`; one that catches that and asks again is asked for real in the window, where it can keep the app from closing, and is left waiting for good on a thread of its own. AutoCAD 2021 refuses to load a tool (`eDuplicateKey`) where a public class and one that derives from it both give a command and no `CommandClass` names the classes; here it loads | M01 |
| `Runtime.CommandMethodAttribute.GlobalName`, `Runtime.CommandMethodAttribute.GroupName`, `Runtime.CommandMethodAttribute.LocalizedNameId`, `Runtime.CommandMethodAttribute.Flags`, `Runtime.CommandMethodAttribute.ContextMenuExtensionType`, `Runtime.CommandMethodAttribute.HelpFileName`, `Runtime.CommandMethodAttribute.HelpTopic` | not virtual, which no code of a tool can tell in a sealed class | M01 |
| `Runtime.DisposableWrapper.Create`, `Runtime.DisposableWrapper.UnmanagedObject`, `Runtime.DisposableWrapper.DeleteUnmanagedObject`, `Runtime.DisposableWrapper.DisposableWrapper`, `Runtime.RXObject.Create`, `Runtime.RXObject.DeleteUnmanagedObject`, `Runtime.RXObject.QueryX`, `Runtime.RXObject.X`, `Runtime.RXObject.RXObject`, `Runtime.Interop.AttachUnmanagedObject`, `Runtime.Interop.DetachUnmanagedObject`, `Runtime.Interop.SetAutoDelete`, `Runtime.Dictionary.Dictionary` | there is no native object behind a wrapper: a tool has no pointer to make one of, ask or delete | M04 |
| `Runtime.DisposableWrapper.Dispose` | on a class, the class dictionary and the dynamic linker it does nothing, as there is one of each for every tool: AutoCAD 2021 ends the wrapper it gave, which then says `IsDisposed`, and after the linker's the next one it gives throws `NullReferenceException` | M04 |
| `Runtime.DynamicLinker.IsAppBusy`, `Runtime.DynamicLinker.IsAppMdiAware`, `Runtime.DynamicLinker.IsApplicationLocked`, `Runtime.DynamicLinker.SetAppBusy` | these ask about a loaded ARX application, and OpenCAD2D loads none | M04 |
| `Runtime.DynamicLinker` | no native module is loaded: `IsModuleLoaded` is false, `GetLoadedModules` empty, and loading or unloading throws `InvalidOperationException`, as AutoCAD 2021 does for a module it does not find | M04 |
| `Runtime.Exception`, `Runtime.Exception.Exception`, `Runtime.Exception.GetObjectData` | no serialization: .NET 8 marks it obsolete | M04 |
| `Runtime.RegistryKey.GetBaseKey`, `Runtime.RegistryKey.Dispose` | without the protected `GetBaseKey(hive, view)` and `Dispose(bool)`, which no code of a tool can reach in a sealed class | M04 |
| `Runtime.Converter` | a unit that is none of the enum (0, 6) is eInvalidInput, where AutoCAD 2021 gives whatever is in memory; an angle that is not a number is written as 0; a raw angle of 1e300 or of infinity is written 6E+99 and 0, where AutoCAD 2021 writes a hundred and more digits of no meaning; at 20 places the last digit of a raw angle's seconds can differ | M04 |
| `Runtime.RXClass` | one object per class, so `ReferenceEquals` is true where AutoCAD gives two wrappers that are equal; no `AddX`, `DelX`, `GetX`, `QueryX` (protocol extensions) and no `EntityAlignment`; `GetRuntimeType` of an abstract class is that class, and of a class OpenCAD2D.Mgd has no type for yet the nearest above it; the application of an image's, a wipeout's and a polygon's classes is named by its first words (`WipeOut`, `AcDbDimAssoc`); an entity OpenCAD2D has no class of AutoCAD's for (a light, a surface) is `AcDbEntity` with its DXF name, another object `AcDbObject`; `AcDbSun`, `AcDbImage` and the enablers' classes are in the dictionary without their modules loaded | M04, M29 |
| `Runtime.RXClass.AddX`, `Runtime.RXClass.DelX`, `Runtime.RXClass.GetX`, `Runtime.RXClass.QueryX`, `Runtime.RXClass.EntityAlignment` | no protocol extensions: a tool that adds one has no native object to hang it on, and none of the converted tools does; no alignment event | none |
| `Runtime.ExtensionLoader.Load` | behind the trusted folders and SECURELOAD, as NETLOAD here; a .dll that is no tool (no command, function or entry point) is refused with `FileLoadException`, where AutoCAD 2021 loads any assembly ; `NETLOAD` itself, of a tool loaded already or of a copy of it, writes `The plugin Stairs is loaded already, from ...` on the command line, with no dialog, where AutoCAD 2021 is silent: the line says which file runs | M19 |
| `Runtime.ExtensionLoader.IsLoaded` | true of the .dll of a loaded plugin, not of the libraries it loaded | M19 |
| `Runtime.ExtensionLoader` | derives from `object`, not `MarshalByRefObject`: .NET 8 has no remoting | M19 |
| `Runtime.RXClass.Create` | answers `object`, as `DBObject` is not an `RXObject` here yet, and so has no `GetRXClass`: `ObjectId.ObjectClass` gives the class | M07 |
| `Runtime.Dictionary.Item` | read only | M19 |
| `Runtime.Dictionary` | the members of `IDictionary` are explicit ones; only the classes OpenCAD2D knows are in the class dictionary (AutoCAD 2021 has some 1,450) | M19 |
| `Runtime.LispFunctionAttribute`, `Runtime.LispFunctionAttribute.GlobalName`, `Runtime.LispFunctionAttribute.HelpFileName`, `Runtime.LispFunctionAttribute.HelpTopic`, `Runtime.LispFunctionAttribute.LocalizedNameId` | the properties are not virtual | none |
| `Runtime.Utilities.GetRedirectedRegistryValue`, `Runtime.Utilities.GetRedirectedRegistryValueMap` | there is no product key in the registry | M18 |
| `Runtime.CommandClassAttribute`, `Runtime.ExtensionApplicationAttribute` | without the COM interface `_Attribute` | M04 |

## Not made

Types of the two namespaces and of the root one that no bundle makes.

| Name | Why |
|---|---|
| `Autodesk.AutoCAD.UniqueString` | interns strings for native modules |
| `Autodesk.AutoCAD.Internal` | AutoCAD's own, undocumented namespace: `Utils.AddCommand` and `RemoveCommand` add commands outside a tool's attributes, which unloading the tool here would not take back; give the command a `[CommandMethod]` |
| `Runtime.ProfileCurve2d`, `Runtime.ExtractOption` | point clouds are left out of OpenCAD2D.Mgd |
| `Runtime.Marshaler`, `Runtime.ManagedHost`, `Runtime.RuntimeSystem`, `Runtime.WrapperAttribute`, `Runtime.SecuredApplicationAttribute` | native pointers, the host of .NET inside AutoCAD, custom ARX classes and RealDWG licences |
| `Runtime.IJavaScriptCallable`, `Runtime.JavaScriptCallbackAttribute`, `Runtime.JavaScriptClassAttribute` | web palettes |
