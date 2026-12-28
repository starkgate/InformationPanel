using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using static MusicBeePlugin.Plugin;

namespace MusicBeePlugin
{
    // Shared lookups for the services that reach into MusicBee's internals.
    internal static class ReflectionHelper
    {
        public const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        public const BindingFlags AnyStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        public static Control MainWindow => Control.FromHandle(mbApi.MB_GetWindowHandle());

        // MusicBee.exe: defines the main window as well as internal types like
        // MusicBee.Media.TagCode and ApplicationCommand.
        public static Assembly MusicBeeAssembly => MainWindow?.GetType().Assembly;

        // Fields declared by MusicBee's own classes, i.e. excluding those
        // inherited from WinForms' Control and its ancestors.
        public static IEnumerable<FieldInfo> GetAllFields(Type type, BindingFlags flags)
        {
            for (var t = type; t != null && t != typeof(Control); t = t.BaseType)
            {
                foreach (var field in t.GetFields(flags | BindingFlags.DeclaredOnly))
                    yield return field;
            }
        }
    }
}
