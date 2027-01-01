using System;
using System.Reflection;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A setting that refused the value Plugin Settings gave it when it was written to the plugin (a property whose setter
    /// throws), which <see cref="CadPluginSetting.Convert"/> could not tell beforehand: the settings are then left as they were,
    /// and this says which one it was, in its own words, <c>The setting Text height refused its value: The value is not a size.</c>
    /// </summary>
    internal sealed class PluginSettingRefusedException : ArgumentException
    {
        internal PluginSettingRefusedException(CadPluginSetting setting, Exception refusal)
            : base(
                CadTexts.Format(
                    "ui.plugin-setting-refused-exception.the-setting-refused-its-value",
                    setting.Label,
                    WordsOf(refusal)
                ),
                refusal
            )
        {
            Setting = setting;
        }

        /// <summary>Gets the setting that refused its value.</summary>
        internal CadPluginSetting Setting { get; }

        /// <summary>The words of a refusal: those of the exception the plugin's setter threw, not of the reflection call round it.</summary>
        private static string WordsOf(Exception refusal)
        {
            if (refusal is TargetInvocationException invocation && invocation.InnerException != null)
            {
                refusal = invocation.InnerException;
            }

            if (refusal is ArgumentException argument)
            {
                return CadPluginSetting.WordsOf(argument);
            }

            string words = refusal.Message;
            int end = words.IndexOfAny(new[] { '\r', '\n' });
            return end >= 0 ? words.Substring(0, end) : words;
        }
    }
}
