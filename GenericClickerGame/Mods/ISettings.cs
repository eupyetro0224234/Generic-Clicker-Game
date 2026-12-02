using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace GenericClickerGame.Mods;

public static class ISettings
{

    public static bool Attached { get; set; }
    public static Func<bool> GetModsEnabled { get; set; }
    public static Action<bool> SetModsEnabled { get; set; }


    internal const string KeyPrefix = "mod::";

    private const int MaxEntriesPerMod = 64;
    private const int MaxTextLength = 60;

    private sealed class Entry
    {
        public string Key;
        public string Owner;
        public string Label;
        public bool IsSlider;
        public int Min;
        public int Max;
        public string Suffix;
        public Action<bool> ToggleCallback;
        public Action<int> SliderCallback;
        public bool DefaultToggle;
        public int DefaultSlider;
    }

    internal sealed class Group
    {
        public string Title;
        public readonly List<string> ToggleKeys = new();
        public readonly List<string> SliderKeys = new();
    }

    private static readonly object Sync = new();
    private static readonly List<Entry> Entries = new();
    private static readonly Dictionary<string, Entry> ByKey = new();
    private static readonly Dictionary<string, string> ModNames = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, bool> ToggleValues = new();
    private static readonly Dictionary<string, int> SliderValues = new();
    private static bool _dirty;


    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool AddToggle(string id, string label, bool defaultValue = false, Action<bool> onChanged = null)
    {
        string owner = Assembly.GetCallingAssembly().GetName().Name;
        string key = MakeKey(owner, id);
        label = CleanText(label, id);

        lock (Sync)
        {
            if (ByKey.TryGetValue(key, out var existing))
            {
                if (existing.IsSlider)
                {
                    throw new InvalidOperationException($"O id '{id}' já está registrado como slider.");
                }

                existing.Label = label;
                existing.ToggleCallback = onChanged;
                existing.DefaultToggle = defaultValue;
                return ToggleValues[key];
            }

            EnsureCapacity(owner);

            var entry = new Entry { Key = key, Owner = owner, Label = label, ToggleCallback = onChanged, DefaultToggle = defaultValue };
            Entries.Add(entry);
            ByKey[key] = entry;

            if (!ToggleValues.ContainsKey(key))
            {
                ToggleValues[key] = defaultValue;
            }

            return ToggleValues[key];
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int AddSlider(string id, string label, int defaultValue = 100, int min = 0, int max = 100, string suffix = "%", Action<int> onChanged = null)
    {
        if (max <= min)
        {
            throw new ArgumentException("max precisa ser maior que min.", nameof(max));
        }

        string owner = Assembly.GetCallingAssembly().GetName().Name;
        string key = MakeKey(owner, id);
        label = CleanText(label, id);
        suffix = (suffix ?? string.Empty).Length > 8 ? suffix.Substring(0, 8) : (suffix ?? string.Empty);

        lock (Sync)
        {
            if (ByKey.TryGetValue(key, out var existing))
            {
                if (!existing.IsSlider)
                {
                    throw new InvalidOperationException($"O id '{id}' já está registrado como toggle.");
                }

                existing.Label = label;
                existing.Suffix = suffix;
                existing.SliderCallback = onChanged;
                existing.DefaultSlider = Math.Clamp(defaultValue, existing.Min, existing.Max);
                return SliderValues[key];
            }

            EnsureCapacity(owner);

            var entry = new Entry
            {
                Key = key,
                Owner = owner,
                Label = label,
                IsSlider = true,
                Min = min,
                Max = max,
                Suffix = suffix,
                SliderCallback = onChanged,
                DefaultSlider = Math.Clamp(defaultValue, min, max),
            };

            Entries.Add(entry);
            ByKey[key] = entry;

            int value = SliderValues.TryGetValue(key, out var saved) ? saved : defaultValue;
            SliderValues[key] = Math.Clamp(value, min, max);
            return SliderValues[key];
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool GetToggle(string id)
    {
        string key = MakeKey(Assembly.GetCallingAssembly().GetName().Name, id);

        lock (Sync)
        {
            return ByKey.ContainsKey(key) && ToggleValues.TryGetValue(key, out var value) && value;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int GetSlider(string id)
    {
        string key = MakeKey(Assembly.GetCallingAssembly().GetName().Name, id);

        lock (Sync)
        {
            return ByKey.ContainsKey(key) && SliderValues.TryGetValue(key, out var value) ? value : 0;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void SetToggle(string id, bool value)
    {
        string key = MakeKey(Assembly.GetCallingAssembly().GetName().Name, id);

        lock (Sync)
        {
            if (!ByKey.TryGetValue(key, out var entry) || entry.IsSlider)
            {
                throw new InvalidOperationException($"Toggle '{id}' não registrado. Chame AddToggle primeiro.");
            }

            ToggleValues[key] = value;
            _dirty = true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void SetSlider(string id, int value)
    {
        string key = MakeKey(Assembly.GetCallingAssembly().GetName().Name, id);

        lock (Sync)
        {
            if (!ByKey.TryGetValue(key, out var entry) || !entry.IsSlider)
            {
                throw new InvalidOperationException($"Slider '{id}' não registrado. Chame AddSlider primeiro.");
            }

            SliderValues[key] = Math.Clamp(value, entry.Min, entry.Max);
            _dirty = true;
        }
    }


    public static void RegisterModName(string assemblyName, string displayName)
    {
        if (string.IsNullOrWhiteSpace(assemblyName) || string.IsNullOrWhiteSpace(displayName))
        {
            return;
        }

        lock (Sync)
        {
            ModNames.TryAdd(assemblyName, CleanText(displayName, assemblyName));
        }
    }


    internal static bool IsModKey(string key) => key != null && key.StartsWith(KeyPrefix, StringComparison.Ordinal);

    internal static List<Group> GetGroups()
    {
        var groups = new List<Group>();

        lock (Sync)
        {
            var byOwner = new Dictionary<string, Group>(StringComparer.Ordinal);

            foreach (var entry in Entries)
            {
                if (!byOwner.TryGetValue(entry.Owner, out var group))
                {
                    group = new Group { Title = ModNames.TryGetValue(entry.Owner, out var name) ? name : entry.Owner };
                    byOwner[entry.Owner] = group;
                    groups.Add(group);
                }

                (entry.IsSlider ? group.SliderKeys : group.ToggleKeys).Add(entry.Key);
            }
        }

        return groups;
    }

    internal static string GetModDisplayName(string owner)
    {
        lock (Sync)
        {
            return owner != null && ModNames.TryGetValue(owner, out var name) ? name : owner;
        }
    }

    internal static string GetLabel(string key)
    {
        lock (Sync)
        {
            return ByKey.TryGetValue(key, out var entry) ? entry.Label : key;
        }
    }

    internal static bool ReadToggle(string key)
    {
        lock (Sync)
        {
            return ToggleValues.TryGetValue(key, out var value) && value;
        }
    }

    internal static int ReadSlider(string key)
    {
        lock (Sync)
        {
            return SliderValues.TryGetValue(key, out var value) ? value : 0;
        }
    }

    internal static bool TryGetSliderRange(string key, out int min, out int max, out string suffix)
    {
        lock (Sync)
        {
            if (ByKey.TryGetValue(key, out var entry) && entry.IsSlider)
            {
                min = entry.Min;
                max = entry.Max;
                suffix = entry.Suffix;
                return true;
            }
        }

        min = 0;
        max = 100;
        suffix = "%";
        return false;
    }

    internal static Action ResetToDefaults()
    {
        var notifications = new List<Action>();

        lock (Sync)
        {
            foreach (var entry in Entries)
            {
                if (entry.IsSlider)
                {
                    int value = entry.DefaultSlider;

                    if (SliderValues.TryGetValue(entry.Key, out var current) && current == value)
                    {
                        continue;
                    }

                    SliderValues[entry.Key] = value;
                    var callback = entry.SliderCallback;

                    if (callback != null)
                    {
                        var target = entry;
                        notifications.Add(() => SafeInvoke(() => callback(value), target));
                    }
                }
                else
                {
                    bool value = entry.DefaultToggle;

                    if (ToggleValues.TryGetValue(entry.Key, out var current) && current == value)
                    {
                        continue;
                    }

                    ToggleValues[entry.Key] = value;
                    var callback = entry.ToggleCallback;

                    if (callback != null)
                    {
                        var target = entry;
                        notifications.Add(() => SafeInvoke(() => callback(value), target));
                    }
                }
            }
        }

        return notifications.Count == 0 ? null : () => notifications.ForEach(n => n());
    }

    internal static bool SetToggleFromUi(string key, bool value, out Action notify)
    {
        notify = null;

        lock (Sync)
        {
            if (!ByKey.TryGetValue(key, out var entry) || entry.IsSlider)
            {
                return false;
            }

            if (ToggleValues.TryGetValue(key, out var current) && current == value)
            {
                return false;
            }

            ToggleValues[key] = value;

            var callback = entry.ToggleCallback;
            if (callback != null)
            {
                notify = () => SafeInvoke(() => callback(value), entry);
            }

            return true;
        }
    }

    internal static bool SetSliderFromUi(string key, int value, out Action notify)
    {
        notify = null;

        lock (Sync)
        {
            if (!ByKey.TryGetValue(key, out var entry) || !entry.IsSlider)
            {
                return false;
            }

            value = Math.Clamp(value, entry.Min, entry.Max);

            if (SliderValues.TryGetValue(key, out var current) && current == value)
            {
                return false;
            }

            SliderValues[key] = value;

            var callback = entry.SliderCallback;
            if (callback != null)
            {
                notify = () => SafeInvoke(() => callback(value), entry);
            }

            return true;
        }
    }

    internal static void LoadPersisted(Dictionary<string, bool> toggles, Dictionary<string, int> sliders)
    {
        lock (Sync)
        {
            if (toggles != null)
            {
                foreach (var kv in toggles)
                {
                    if (IsModKey(kv.Key))
                    {
                        ToggleValues[kv.Key] = kv.Value;
                    }
                }
            }

            if (sliders != null)
            {
                foreach (var kv in sliders)
                {
                    if (!IsModKey(kv.Key))
                    {
                        continue;
                    }

                    SliderValues[kv.Key] = ByKey.TryGetValue(kv.Key, out var entry) && entry.IsSlider
                        ? Math.Clamp(kv.Value, entry.Min, entry.Max)
                        : kv.Value;
                }
            }
        }
    }

    internal static Dictionary<string, bool> SnapshotToggles()
    {
        lock (Sync)
        {
            return new Dictionary<string, bool>(ToggleValues);
        }
    }

    internal static Dictionary<string, int> SnapshotSliders()
    {
        lock (Sync)
        {
            return new Dictionary<string, int>(SliderValues);
        }
    }

    internal static bool ConsumeDirty()
    {
        lock (Sync)
        {
            bool dirty = _dirty;
            _dirty = false;
            return dirty;
        }
    }


    private static string MakeKey(string owner, string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("O id da configuração não pode ser vazio.", nameof(id));
        }

        return KeyPrefix + owner + "::" + id.Trim();
    }

    internal static string CleanText(string text, string fallback)
    {
        text = string.IsNullOrWhiteSpace(text) ? fallback : text.Trim();
        text = text.Replace('\r', ' ').Replace('\n', ' ');
        return text.Length > MaxTextLength ? text.Substring(0, MaxTextLength) : text;
    }

    private static void EnsureCapacity(string owner)
    {
        int count = 0;

        foreach (var entry in Entries)
        {
            if (entry.Owner == owner)
            {
                count++;
            }
        }

        if (count >= MaxEntriesPerMod)
        {
            throw new InvalidOperationException($"Limite de {MaxEntriesPerMod} configurações por mod atingido.");
        }
    }

    private static void SafeInvoke(Action action, Entry entry)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Settings] Erro no callback de '{entry.Label}' ({entry.Owner}): {ex.GetBaseException().Message}");
        }
    }
}
