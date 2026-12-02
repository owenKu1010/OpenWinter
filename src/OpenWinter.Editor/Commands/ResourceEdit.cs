using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// Puts a new resource into the module file. Undo takes it out again and keeps what it then
/// held, edits and all, so that redo brings back the same content. The resource is found by
/// name each time: a save reopens the file, and the entries of before are then other objects.
/// </summary>
public sealed class AddResourceCommand(ModuleFile module, string name, ushort type, byte[] data, string label) : IEditCommand
{
    byte[] _data = data;
    GffDocument? _doc;

    public string Label => label;

    public void Do() => module.AddResource(name, type, _data, _doc);

    public void Undo()
    {
        if (module.RemoveResource(name, type) is not var (held, doc)) return;
        _data = held;
        _doc = doc;
    }
}

/// <summary>
/// Takes a resource out of the module. Undo puts it back with the bytes, and the tree it was
/// being edited as, that it had. Found by name each time, as a save reopens the file.
/// </summary>
public sealed class RemoveResourceCommand(ModuleFile module, string name, ushort type, string label) : IEditCommand
{
    byte[]? _data;
    GffDocument? _doc;

    public string Label => label;

    public void Do()
    {
        _data = null;
        if (module.RemoveResource(name, type) is not var (held, doc)) return;
        _data = held;
        _doc = doc;
    }

    public void Undo()
    {
        if (_data != null) module.AddResource(name, type, _data, _doc);
    }
}

/// <summary>Adding resources to a module, as commands for the edit history.</summary>
public static class ResourceEdit
{
    /// <summary>Resource names hold this many characters at most.</summary>
    public const int NameSize = 16;

    /// <summary>
    /// A name no resource of this type in the module has yet: the given one with the first
    /// free three-digit number after it, shortened where the two would not fit.
    /// </summary>
    public static string FreeName(ErfArchive archive, string from, ushort type)
    {
        string stem = new(from.ToLowerInvariant().Where(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_').ToArray());
        if (stem.Length == 0) stem = "copy";
        if (stem.Length > NameSize - 3) stem = stem[..(NameSize - 3)];
        for (int n = 1; ; n++)
        {
            string name = $"{stem}{n:000}";
            if (name.Length > NameSize) name = stem[..(NameSize - n.ToString().Length)] + n;
            if (archive.Find(name, type) == null) return name;
        }
    }

    /// <summary>
    /// A blueprint's file as a new blueprint of the module, under a free name made from its
    /// own. The copy says of itself that it is the new blueprint (<c>TemplateResRef</c>);
    /// everything else is as it was. Throws <see cref="GffFormatException"/> when the bytes are no blueprint.
    /// </summary>
    public static (IEditCommand Command, string Name) CopyBlueprint(ModuleFile module, string resRef, ushort type, byte[] blueprint, string label = "Copy blueprint to module")
    {
        string name = FreeName(module.Archive, resRef, type);
        var doc = GffDocument.Load(blueprint);
        doc.Root.Set("TemplateResRef", GffType.ResRef, Encoding.ASCII.GetBytes(name));
        return (new AddResourceCommand(module, name, type, doc.Serialize(), label), name);
    }
}
