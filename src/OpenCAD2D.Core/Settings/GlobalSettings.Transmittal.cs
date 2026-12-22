using System;
using System.Collections.Generic;
using GeometryHelper;
using OpenCAD2D.Remote;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D
{
    public sealed partial class GlobalSettings
    {
        /// <summary>Gets ETRANSMIT's transmittal setups, <c>Standard</c> always among them, and the current one.</summary>
        public CadTransmittalSetups TransmittalSetups { get; } = new CadTransmittalSetups();

        private void WriteTransmittal(JsonText w)
        {
            w.Open("transmittal");
            w.Value("current", TransmittalSetups.Current.Name);
            w.OpenList("setups");

            foreach (CadTransmittalSetup setup in TransmittalSetups.All)
            {
                w.Open(null);
                w.Value("name", setup.Name);
                w.Value("packageType", setup.PackageType.ToString());
                w.Value("fileVersion", setup.FileVersion);
                w.Value("folder", setup.Folder);
                w.Value("nameRule", setup.NameRule.ToString());
                w.Value("pathOption", setup.PathOption.ToString());
                w.Value("rootFolder", setup.RootFolder);
                w.Value("plotterNone", setup.PlotterNone);
                w.Value("bind", setup.BindExternalReferences);
                w.Value("bindAsInsert", setup.BindAsInsert);
                w.Value("purge", setup.Purge);
                w.Value("includeFonts", setup.IncludeFonts);
                w.Value("includeUnloaded", setup.IncludeUnloaded);
                w.Value("description", setup.Description);
                w.Close();
            }

            w.CloseList();
            w.Close();
        }

        private void ReadTransmittal(JsonObject root, string path)
        {
            if (!(root.Get("transmittal") is JsonObject group))
            {
                return;
            }

            if (group.Get("setups") is JsonArray setups)
            {
                foreach (object entry in setups)
                {
                    if (
                        !(entry is JsonObject item)
                        || !TryScalarText(item.Get("name"), out string name)
                        || string.IsNullOrWhiteSpace(name)
                    )
                    {
                        GeometryHelperLog.Warn(
                            "GlobalSettings: a transmittal setup in " + path + " has no name; it is left out."
                        );
                        continue;
                    }

                    var setup = new CadTransmittalSetup { Name = name };
                    string Text(string key, string standard) =>
                        TryScalarText(item.Get(key), out string value) ? value : standard;
                    bool Flag(string key, bool standard) => item.Get(key) is bool value ? value : standard;
                    T Choice<T>(string key, T standard)
                        where T : struct =>
                        Enum.TryParse(Text(key, string.Empty), true, out T value) && Enum.IsDefined(typeof(T), value)
                            ? value
                            : standard;

                    setup.PackageType = Choice("packageType", setup.PackageType);
                    setup.FileVersion = Text("fileVersion", setup.FileVersion);
                    setup.Folder = Text("folder", setup.Folder);
                    setup.NameRule = Choice("nameRule", setup.NameRule);
                    setup.PathOption = Choice("pathOption", setup.PathOption);
                    setup.RootFolder = Text("rootFolder", setup.RootFolder);
                    setup.PlotterNone = Flag("plotterNone", setup.PlotterNone);
                    setup.BindExternalReferences = Flag("bind", setup.BindExternalReferences);
                    setup.BindAsInsert = Flag("bindAsInsert", setup.BindAsInsert);
                    setup.Purge = Flag("purge", setup.Purge);
                    setup.IncludeFonts = Flag("includeFonts", setup.IncludeFonts);
                    setup.IncludeUnloaded = Flag("includeUnloaded", setup.IncludeUnloaded);
                    setup.Description = Text("description", setup.Description);
                    TransmittalSetups.Put(setup);
                }
            }

            if (TryScalarText(group.Get("current"), out string current))
            {
                TransmittalSetups.Current = TransmittalSetups.Find(current);
            }
        }
    }
}
