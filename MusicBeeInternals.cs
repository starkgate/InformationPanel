using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Windows.Forms;
using static MusicBeePlugin.ReflectionHelper;

namespace MusicBeePlugin
{
    // Locates the MusicBee internals this plugin drives. MusicBee.exe is
    // obfuscated and its member names change with every build, so nothing here is
    // looked up by name. Members are recognised by shape instead: signatures,
    // field types, framework types, the unobfuscated TagCode enum, and which
    // members a known method's IL uses. Every lookup must match exactly one
    // member; otherwise the reason is logged and the feature falls back.
    //
    // To check a new MusicBee build, click a value in the panel: if a lookup no
    // longer matches, error.log says which one.
    internal static class MusicBeeInternals
    {
        internal sealed class LookupException : Exception
        {
            public LookupException(string message) : base(message) { }
        }

        internal sealed class ThumbnailBrowser
        {
            public Type TagCode;
            public FieldInfo CurrentTab;     // main form, static: current tab state
            public FieldInfo TabBrowser;     // tab: its Thumbnail Browser control (null if not in the layout)
            public FieldInfo Settings;       // browser: struct with the tab's browse settings
            public FieldInfo Category;       // settings: TagCode being browsed
            public FieldInfo List;           // browser: inner thumbnail list control

            // browser: (value, notify). Normalises the value like MusicBee's own sort
            // keys; notify=true raises the same event as a user click (filters the
            // main panel); notify=false selects only an exact match, silently.
            public MethodInfo Select;
            public MethodInfo SelectedValue; // browser: selected entry key, null for none/"All"

            public FieldInfo ListItems;      // list: entries (array of structs)
            public FieldInfo ItemKey;        // entry: string key
            public MethodInfo SelectedIndex; // list: () -> int
            public MethodInfo SelectIndex;   // list: (index, userInitiated, notify)

            // Optional: null if not found.
            public FieldInfo AlbumTracks;    // list: album id -> track dictionary
            public MethodInfo TrackGetTag;   // track: (TagCode) -> string
            public MethodInfo EnsureRowVisible; // list: (row)
            public FieldInfo ItemsPerRow;    // list: int
        }

        internal sealed class SidebarFlyout
        {
            public FieldInfo Current;        // main form, static: open flyout, or null
            public MethodInfo Close;         // flyout: () - what MusicBee's Escape handler calls
        }

        internal sealed class ScrollHost
        {
            public PropertyInfo Position;    // vertical scroll position, in units
            public FieldInfo UnitPixels;     // optional: pixels per unit (default 1)
        }

        public static ThumbnailBrowser FindThumbnailBrowser(Type mainFormType)
        {
            var assembly = mainFormType.Assembly;
            var r = new ThumbnailBrowser();

            r.TagCode = assembly.GetType("MusicBee.Media.TagCode", false);
            if (r.TagCode == null) throw new LookupException("MusicBee.Media.TagCode type not found");

            // The browser: a control with a ToolStripItem[] (its category menu) and
            // select(string, bool) / selected-value() methods.
            Type browserType = Single("browser type", GetTypes(assembly).Where(t =>
                typeof(Control).IsAssignableFrom(t)
                && t.GetFields(AnyInstance | BindingFlags.DeclaredOnly).Any(f => f.FieldType == typeof(ToolStripItem[]))
                && DeclaredMethods(t).Any(m => HasSignature(m, typeof(void), typeof(string), typeof(bool)))
                && DeclaredMethods(t).Any(m => HasSignature(m, typeof(string)))));

            // Both methods just forward to the same method on the inner list.
            r.Select = Single("browser select method",
                DeclaredMethods(browserType).Where(m => HasSignature(m, typeof(void), typeof(string), typeof(bool))));
            r.List = Single("browser list field",
                FieldsRead(r.Select).Where(f => typeof(Control).IsAssignableFrom(f.FieldType)));
            Type listType = r.List.FieldType;
            var listSelect = Single("list select method",
                Calls(r.Select).Where(m => IsOn(m, listType) && HasSignature(m, typeof(void), typeof(string), typeof(bool))));

            r.SelectedValue = Single("browser selected-value method", DeclaredMethods(browserType).Where(m =>
                HasSignature(m, typeof(string)) && FieldsRead(m).Contains(r.List)));
            var listSelectedValue = Single("list selected-value method",
                Calls(r.SelectedValue).Where(m => IsOn(m, listType) && HasSignature(m, typeof(string))));

            r.Settings = Single("browser settings field", browserType.GetFields(AnyInstance | BindingFlags.DeclaredOnly)
                .Where(f => IsStruct(f.FieldType) && f.FieldType.GetFields(AnyInstance).Any(x => x.FieldType == r.TagCode)));

            // The list's select normalises the value for the category being browsed,
            // searches the entries' keys, then selects the entry it found by index.
            var read = FieldsRead(listSelect).ToList();
            var called = Calls(listSelect).ToList();
            r.Category = Single("category field",
                read.Where(f => f.DeclaringType == r.Settings.FieldType && f.FieldType == r.TagCode));
            r.ListItems = Single("list items field",
                read.Where(f => IsOn(f, listType) && f.FieldType.IsArray && IsStruct(f.FieldType.GetElementType())));
            r.ItemKey = Single("list item key field",
                read.Where(f => f.DeclaringType == r.ListItems.FieldType.GetElementType() && f.FieldType == typeof(string)));
            r.SelectedIndex = Single("list selected-index method",
                called.Where(m => IsOn(m, listType) && HasSignature(m, typeof(int))));
            r.SelectIndex = Single("list select-by-index method", called.Where(m => IsOn(m, listType)
                && m.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(int), typeof(bool), typeof(bool) })));

            // Current tab: the main form's static field whose type holds a browser.
            var tabs = StaticFields(mainFormType)
                .Where(f => f.FieldType.IsClass && f.FieldType.Assembly == assembly)
                .Select(f => new
                {
                    Tab = f,
                    Browsers = f.FieldType.GetFields(AnyInstance).Where(b => browserType.IsAssignableFrom(b.FieldType)).ToList(),
                })
                .Where(x => x.Browsers.Count > 0);
            var tab = Single("current tab field", tabs);
            r.CurrentTab = tab.Tab;
            r.TabBrowser = Single("tab browser field", tab.Browsers);

            Optional(() =>
            {
                // the selected-value method reads playlist/podcast names off the track
                r.TrackGetTag = Single("track get-tag method",
                    Calls(listSelectedValue).Where(m => HasSignature(m, typeof(string), r.TagCode)));
                var mapType = typeof(Dictionary<,>).MakeGenericType(typeof(string), r.TrackGetTag.DeclaringType);
                r.AlbumTracks = Single("album id -> track map", GetAllFields(listType, AnyInstance)
                    // (a second, non-readonly map of this type is keyed by category value)
                    .Where(f => f.FieldType == mapType && f.IsInitOnly));
            });

            Optional(() =>
            {
                // the list itself scrolls with "ensureRowVisible(index / itemsPerRow)"
                var scroll = Single("list scroll members", Hierarchy(listType).SelectMany(DeclaredMethods)
                    .SelectMany(m => RowScrolls(m, listType)));
                r.ItemsPerRow = scroll.Item1;
                r.EnsureRowVisible = scroll.Item2;
            });

            return r;
        }

        public static SidebarFlyout FindSidebarFlyout(Type mainFormType)
        {
            // The method MusicBee's Escape handler calls: if (flyout != null) flyout.Close();
            var match = Single("sidebar flyout close method", mainFormType.GetMethods(AnyStatic | BindingFlags.DeclaredOnly)
                .Where(m => HasSignature(m, typeof(void)))
                .Select(m =>
                {
                    var il = ILReader.Read(m);
                    var members = il.Where(i => i.Member != null).Select(i => i.Member).ToList();
                    var fields = members.OfType<FieldInfo>().Distinct().ToList();
                    var calls = members.OfType<MethodBase>().ToList();
                    if (fields.Count != 1 || calls.Count != 1 || il.Any(i => i.Op == OpCodes.Stsfld)) return null;

                    var field = fields[0];
                    var close = calls[0] as MethodInfo;
                    return field.IsStatic && close != null && !close.IsStatic
                        && field.FieldType.Assembly == mainFormType.Assembly
                        && typeof(Form).IsAssignableFrom(field.FieldType)
                        && close.DeclaringType == field.FieldType
                        && HasSignature(close, typeof(void))
                        ? Tuple.Create(field, close)
                        : null;
                })
                .Where(x => x != null));

            return new SidebarFlyout { Current = match.Item1, Close = match.Item2 };
        }

        public static ScrollHost FindScrollHost(Type hostType)
        {
            var r = new ScrollHost();

            // Scroll offsets are an int[2] (x, y); the vertical position property
            // returns element 1 as is (the content height one also reads an element
            // 1, but adds to it).
            r.Position = Single("scroll position property", Hierarchy(hostType)
                .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .Where(p => p.PropertyType == typeof(int) && p.CanWrite && p.CanRead && p.GetIndexParameters().Length == 0
                    && ReturnsArrayElement1(p.GetGetMethod(true))));

            Optional(() =>
            {
                // set by a method that writes its argument to this control's field
                // and to the same field of its nested scroll control
                r.UnitPixels = Single("scroll unit field", DeclaredMethods(r.Position.DeclaringType)
                    .Where(m => HasSignature(m, typeof(void), typeof(int)))
                    .SelectMany(m =>
                    {
                        var il = ILReader.Read(m);
                        var stores = il.Where(i => i.Op == OpCodes.Stfld).Select(i => i.Field).ToList();
                        return stores.Count == 2 && stores[0] != null && Equals(stores[0], stores[1])
                            && stores[0].FieldType == typeof(int) && !il.Any(i => i.IsCall)
                            ? stores.Take(1)
                            : Enumerable.Empty<FieldInfo>();
                    }));
            });

            return r;
        }

        // Runs a lookup, logging (rather than throwing) when it doesn't match.
        public static T TryFind<T>(string feature, Func<T> find) where T : class
        {
            try
            {
                return find();
            }
            catch (LookupException ex)
            {
                Logger.Info($"[{feature}] Unsupported MusicBee build ({MusicBeeAssembly?.GetName().Version}): {ex.Message}.");
            }
            catch (Exception ex)
            {
                Logger.Error($"[{feature}] Error locating MusicBee internals", ex);
            }
            return null;
        }

        private static void Optional(Action find)
        {
            try
            {
                find();
            }
            catch (LookupException ex)
            {
                Logger.Info($"[Internals] Optional lookup failed: {ex.Message}.");
            }
        }

        private static T Single<T>(string what, IEnumerable<T> matches)
        {
            var list = matches.Distinct().ToList();
            if (list.Count != 1)
                throw new LookupException($"expected exactly one {what}, found {list.Count}");
            return list[0];
        }

        // "call(<expr> / this.field)" with a void(int) method and an int field of 'type'.
        private static IEnumerable<Tuple<FieldInfo, MethodInfo>> RowScrolls(MethodInfo method, Type type)
        {
            var il = ILReader.Read(method);
            for (int i = 0; i + 2 < il.Count; i++)
            {
                if (il[i].Op == OpCodes.Ldfld && il[i].Field?.FieldType == typeof(int) && IsOn(il[i].Field, type)
                    && il[i + 1].Op == OpCodes.Div
                    && il[i + 2].IsCall && il[i + 2].Method != null && IsOn(il[i + 2].Method, type)
                    && HasSignature(il[i + 2].Method, typeof(void), typeof(int)))
                {
                    yield return Tuple.Create(il[i].Field, il[i + 2].Method);
                }
            }
        }

        private static bool ReturnsArrayElement1(MethodInfo getter)
        {
            var il = ILReader.Read(getter);
            for (int i = 0; i + 3 < il.Count; i++)
            {
                if (il[i].Op == OpCodes.Ldfld && il[i].Field?.FieldType == typeof(int[])
                    && il[i + 1].Op == OpCodes.Ldc_I4_1
                    && il[i + 2].Op == OpCodes.Ldelem_I4
                    && (il[i + 3].Op == OpCodes.Ret || il[i + 3].Op.Name.StartsWith("stloc", StringComparison.Ordinal)))
                {
                    return true;
                }
            }
            return false;
        }

        private static IEnumerable<FieldInfo> FieldsRead(MethodInfo method) =>
            ILReader.Read(method).Where(i => i.Op == OpCodes.Ldfld || i.Op == OpCodes.Ldflda).Select(i => i.Field).Where(f => f != null);

        private static IEnumerable<MethodInfo> Calls(MethodInfo method) =>
            ILReader.Read(method).Where(i => i.IsCall).Select(i => i.Method).Where(m => m != null);

        private static bool IsOn(MemberInfo member, Type type) => member.DeclaringType.IsAssignableFrom(type);

        private static bool IsStruct(Type type) => type.IsValueType && !type.IsEnum && !type.IsPrimitive;

        private static bool HasSignature(MethodInfo method, Type returnType, params Type[] parameterTypes) =>
            method.ReturnType == returnType && method.GetParameters().Select(p => p.ParameterType).SequenceEqual(parameterTypes);

        private static MethodInfo[] DeclaredMethods(Type type) => type.GetMethods(AnyInstance | BindingFlags.DeclaredOnly);

        private static IEnumerable<FieldInfo> StaticFields(Type type) =>
            Hierarchy(type).SelectMany(t => t.GetFields(AnyStatic | BindingFlags.DeclaredOnly));

        // The type and its MusicBee base types, i.e. excluding WinForms' own.
        private static IEnumerable<Type> Hierarchy(Type type)
        {
            for (var t = type; t != null && t.Assembly == type.Assembly; t = t.BaseType)
                yield return t;
        }

        private static IEnumerable<Type> GetTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                return ex.Types.Where(t => t != null);
            }
        }
    }
}
