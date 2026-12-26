using System.Reflection;
using System.Runtime.Loader;

namespace CatchLive.Lazer;

/// <summary>
/// Where lazer keeps things, by name. Lazer is a .NET program, so .NET itself knows the layout of its objects: this loads lazer's
/// own game files next to the app's copy of osu! (nothing in them is started) and asks for each field's place. That way an update
/// of lazer only breaks something here when a field used here is renamed or removed.
/// </summary>
internal sealed unsafe class LazerTypes
{
    private readonly Assembly[] assemblies;
    private readonly Dictionary<(Type, string), (int Offset, Type Type)> fields = [];
    private readonly Dictionary<(ulong, ulong), Type> byKey = [];

    public LazerTypes(string folder)
    {
        var context = new Files(folder);
        assemblies = [.. new[] { "osu!", "osu.Game", "osu.Framework", "osu.Game.Rulesets.Catch" }.Select(n => context.LoadFromAssemblyName(new AssemblyName(n)))];
        Type screen = Get("osu.Framework.Screens.Screen"), mod = Get("osu.Game.Rulesets.Mods.Mod");
        foreach (var type in assemblies.SelectMany(types).Where(t => !t.IsAbstract && !t.ContainsGenericParameters && (t.IsSubclassOf(screen) || t.IsSubclassOf(mod))))
            byKey.TryAdd(Key(type), type);
    }

    public Type Get(string name) => assemblies.Select(a => a.GetType(name)).FirstOrDefault(t => t != null) ?? throw new MissingMemberException($"osu!lazer has changed: {name} is gone");

    /// <summary>The start of .NET's own record of a type. It's the same in every process that runs the same files on the same .NET version.</summary>
    public static (ulong, ulong) Key(Type type)
    {
        var record = (ulong*)type.TypeHandle.Value;
        return (record[0], record[1]);
    }

    /// <summary>The screen or mod type with this record.</summary>
    public Type? Find((ulong, ulong) key) => byKey.GetValueOrDefault(key);

    /// <summary>How far into an object this field is, and what it holds. Properties go by their own name.</summary>
    public (int Offset, Type Type) Field(Type type, string name)
    {
        if (fields.TryGetValue((type, name), out var known)) return known;
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (var t = type; t != null; t = t.BaseType)
        {
            var field = t.GetField(name, any) ?? t.GetField($"<{name}>k__BackingField", any);
            // .NET's record of a field ends with 27 bits of offset, counted from after the object's type pointer.
            if (field != null) return fields[(type, name)] = ((int)(((uint*)field.FieldHandle.Value)[3] & 0x7FFFFFF) + 8, field.FieldType);
        }
        throw new MissingMemberException($"osu!lazer has changed: {type.Name}.{name} is gone");
    }

    private static IEnumerable<Type> types(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException e) { return e.Types.OfType<Type>(); }
    }

    private sealed class Files(string folder) : AssemblyLoadContext("osu!lazer")
    {
        // Read into memory instead of opened: open files would stop lazer from updating itself.
        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name!.StartsWith("System.", StringComparison.Ordinal)) return null;
            string path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path) ? LoadFromStream(new MemoryStream(File.ReadAllBytes(path))) : null;
        }
    }
}

/// <summary>An object in lazer's memory. Fields that don't exist (null along the way) read as empty.</summary>
internal readonly record struct LazerObject(LazerMemory Memory, LazerTypes Types, ulong Address, Type Type)
{
    public LazerObject this[string path]
    {
        get
        {
            var at = this;
            foreach (string name in path.Split('.'))
            {
                var (offset, type) = Types.Field(at.Type, name);
                at = at with { Address = at.Address == 0 ? 0 : Memory.Ptr(at.Address + (ulong)offset), Type = type };
            }
            return at;
        }
    }

    public bool Exists => Address != 0;
    public T Value<T>(string name) where T : unmanaged => Address == 0 ? default : Memory.Get<T>(Address + (ulong)Types.Field(Type, name).Offset);
    public string? String(string name) => this[name] is { Exists: true } s ? Memory.String(s.Address) : null;
    public LazerObject As(string type) => this with { Type = Types.Get(type) };
}
