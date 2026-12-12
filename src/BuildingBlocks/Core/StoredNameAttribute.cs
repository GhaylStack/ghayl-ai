namespace GhaylAI.Framework.Core;

/// <summary>Persistent identifiers used by audit history and existing upload paths.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class StoredNameAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    public static string For(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return (GetCustomAttribute(type, typeof(StoredNameAttribute), false) as StoredNameAttribute)?.Name ?? type.Name;
    }
}
