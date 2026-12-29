using System;
using System.Security.AccessControl;
using Microsoft.Win32;

namespace OpenCAD2D.Runtime
{
    /// <summary>The keys of the Windows registry, as AutoCAD's <c>Registry</c>.</summary>
    public sealed class Registry
    {
        private Registry() { }

        /// <summary>Gets HKEY_CLASSES_ROOT.</summary>
        public static RegistryKey ClassesRoot => new RegistryKey(Microsoft.Win32.Registry.ClassesRoot);

        /// <summary>Gets HKEY_CURRENT_CONFIG.</summary>
        public static RegistryKey CurrentConfig => new RegistryKey(Microsoft.Win32.Registry.CurrentConfig);

        /// <summary>Gets HKEY_CURRENT_USER.</summary>
        public static RegistryKey CurrentUser => new RegistryKey(Microsoft.Win32.Registry.CurrentUser);

        /// <summary>Gets HKEY_LOCAL_MACHINE.</summary>
        public static RegistryKey LocalMachine => new RegistryKey(Microsoft.Win32.Registry.LocalMachine);
    }

    /// <summary>A key of the Windows registry, as AutoCAD's <c>RegistryKey</c>: a key of .NET's inside.</summary>
    public sealed class RegistryKey : IDisposable
    {
        private readonly Microsoft.Win32.RegistryKey _key;

        /// <summary>Wraps a key of .NET's.</summary>
        /// <param name="hKey">The key.</param>
        public RegistryKey(Microsoft.Win32.RegistryKey hKey) =>
            _key = hKey ?? throw new ArgumentNullException(nameof(hKey));

        /// <summary>Gets how many keys are under this one.</summary>
        public int SubKeyCount => _key.SubKeyCount;

        /// <summary>Gets how many values the key has.</summary>
        public int ValueCount => _key.ValueCount;

        /// <summary>Gives the key of a hive.</summary>
        /// <param name="hKey">The hive.</param>
        /// <returns>The key.</returns>
        public static RegistryKey GetBaseKey(RegistryHive hKey) => OpenBaseKey(hKey, RegistryView.Default);

        /// <summary>Gives the key of a hive in a view.</summary>
        /// <param name="hKey">The hive.</param>
        /// <param name="view">The view.</param>
        /// <returns>The key.</returns>
        public static RegistryKey OpenBaseKey(RegistryHive hKey, RegistryView view) =>
            new RegistryKey(Microsoft.Win32.RegistryKey.OpenBaseKey(hKey, view));

        /// <summary>Closes the key.</summary>
        public void Close() => _key.Close();

        /// <summary>Closes the key.</summary>
        public void Dispose() => _key.Dispose();

        /// <summary>Makes a key under this one, or opens it.</summary>
        /// <param name="subkey">Its path.</param>
        /// <returns>The key.</returns>
        public RegistryKey CreateSubKey(string subkey) => Wrap(_key.CreateSubKey(subkey));

        /// <summary>Makes a key under this one, or opens it.</summary>
        /// <param name="subkey">Its path.</param>
        /// <param name="permissionCheck">How it is checked.</param>
        /// <returns>The key.</returns>
        public RegistryKey CreateSubKey(string subkey, RegistryKeyPermissionCheck permissionCheck) =>
            Wrap(_key.CreateSubKey(subkey, permissionCheck));

        /// <summary>Makes a key under this one, or opens it.</summary>
        /// <param name="subkey">Its path.</param>
        /// <param name="permissionCheck">How it is checked.</param>
        /// <param name="options">Whether it stays after a restart.</param>
        /// <returns>The key.</returns>
        public RegistryKey CreateSubKey(
            string subkey,
            RegistryKeyPermissionCheck permissionCheck,
            RegistryOptions options
        ) => Wrap(_key.CreateSubKey(subkey, permissionCheck, options));

        /// <summary>Makes a key under this one with its access rules, or opens it.</summary>
        /// <param name="subkey">Its path.</param>
        /// <param name="permissionCheck">How it is checked.</param>
        /// <param name="registrySecurity">The access rules.</param>
        /// <returns>The key.</returns>
        public RegistryKey CreateSubKey(
            string subkey,
            RegistryKeyPermissionCheck permissionCheck,
            RegistrySecurity registrySecurity
        ) => CreateSubKey(subkey, permissionCheck, RegistryOptions.None, registrySecurity);

        /// <summary>Makes a key under this one with its access rules, or opens it.</summary>
        /// <param name="subkey">Its path.</param>
        /// <param name="permissionCheck">How it is checked.</param>
        /// <param name="registryOptions">Whether it stays after a restart.</param>
        /// <param name="registrySecurity">The access rules.</param>
        /// <returns>The key.</returns>
        public RegistryKey CreateSubKey(
            string subkey,
            RegistryKeyPermissionCheck permissionCheck,
            RegistryOptions registryOptions,
            RegistrySecurity registrySecurity
        )
        {
            RegistryKey made = Wrap(_key.CreateSubKey(subkey, permissionCheck, registryOptions));

            if (registrySecurity != null)
            {
                made._key.SetAccessControl(registrySecurity);
            }

            return made;
        }

        /// <summary>Opens a key under this one to be read; null for none.</summary>
        /// <param name="name">Its path.</param>
        /// <returns>The key.</returns>
        public RegistryKey OpenSubKey(string name) => Wrap(_key.OpenSubKey(name));

        /// <summary>Opens a key under this one; null for none.</summary>
        /// <param name="name">Its path.</param>
        /// <param name="writable">Whether it is written to.</param>
        /// <returns>The key.</returns>
        public RegistryKey OpenSubKey(string name, bool writable) => Wrap(_key.OpenSubKey(name, writable));

        /// <summary>Opens a key under this one; null for none.</summary>
        /// <param name="name">Its path.</param>
        /// <param name="permissionCheck">How it is checked.</param>
        /// <returns>The key.</returns>
        public RegistryKey OpenSubKey(string name, RegistryKeyPermissionCheck permissionCheck) =>
            Wrap(_key.OpenSubKey(name, permissionCheck));

        /// <summary>Opens a key under this one with the rights given; null for none.</summary>
        /// <param name="name">Its path.</param>
        /// <param name="permissionCheck">How it is checked.</param>
        /// <param name="rights">The rights asked.</param>
        /// <returns>The key.</returns>
        public RegistryKey OpenSubKey(string name, RegistryKeyPermissionCheck permissionCheck, RegistryRights rights) =>
            Wrap(_key.OpenSubKey(name, permissionCheck, rights));

        /// <summary>Deletes an empty key under this one.</summary>
        /// <param name="subkey">Its path.</param>
        public void DeleteSubKey(string subkey) => _key.DeleteSubKey(subkey);

        /// <summary>Deletes a key under this one with all under it.</summary>
        /// <param name="subkey">Its path.</param>
        public void DeleteSubKeyTree(string subkey) => _key.DeleteSubKeyTree(subkey);

        /// <summary>Deletes a value.</summary>
        /// <param name="name">Its name.</param>
        public void DeleteValue(string name) => _key.DeleteValue(name);

        /// <summary>Gives the names of the keys under this one.</summary>
        /// <returns>The names.</returns>
        public string[] GetSubKeyNames() => _key.GetSubKeyNames();

        /// <summary>Gives the names of the values.</summary>
        /// <returns>The names.</returns>
        public string[] GetValueNames() => _key.GetValueNames();

        /// <summary>Gives a value; null for none.</summary>
        /// <param name="name">Its name.</param>
        /// <returns>The value.</returns>
        public object GetValue(string name) => _key.GetValue(name);

        /// <summary>Gives a value.</summary>
        /// <param name="name">Its name.</param>
        /// <param name="defaultValue">What is given for none.</param>
        /// <returns>The value.</returns>
        public object GetValue(string name, object defaultValue) => _key.GetValue(name, defaultValue);

        /// <summary>Gives a value, its environment names as they are or filled in.</summary>
        /// <param name="name">Its name.</param>
        /// <param name="defaultValue">What is given for none.</param>
        /// <param name="options">Whether environment names are filled in.</param>
        /// <returns>The value.</returns>
        public object GetValue(string name, object defaultValue, RegistryValueOptions options) =>
            _key.GetValue(name, defaultValue, options);

        /// <summary>Gives the kind of a value.</summary>
        /// <param name="name">Its name.</param>
        /// <returns>The kind.</returns>
        public RegistryValueKind GetValueKind(string name) => _key.GetValueKind(name);

        /// <summary>Writes a value.</summary>
        /// <param name="name">Its name.</param>
        /// <param name="value">The value.</param>
        public void SetValue(string name, object value) => _key.SetValue(name, value);

        /// <summary>Writes a value of a kind.</summary>
        /// <param name="name">Its name.</param>
        /// <param name="value">The value.</param>
        /// <param name="kind">The kind.</param>
        public void SetValue(string name, object value, RegistryValueKind kind) => _key.SetValue(name, value, kind);

        private static RegistryKey Wrap(Microsoft.Win32.RegistryKey key) => key == null ? null : new RegistryKey(key);
    }
}
