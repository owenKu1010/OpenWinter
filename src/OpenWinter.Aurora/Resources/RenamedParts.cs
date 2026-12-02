using System.Text;

namespace OpenWinter.Aurora.Resources;

/// <summary>
/// A pack whose part-based models are served under another race letter (request 275): with the rule "y:q" its
/// p&lt;m|f&gt;y&lt;digit&gt;… resources (skeletons, parts, textures) answer only as p&lt;m|f&gt;q&lt;digit&gt;…, so two packs
/// that picked the same letter can both be used. The same names inside its models, materials and texture settings are
/// rewritten with them (one letter for one letter, so binary models keep their layout). Everything else passes through.
/// </summary>
public sealed class RenamedParts : IResourceSource
{
    readonly IResourceSource _inner;
    readonly Dictionary<char, char> _letters = new();
    readonly Dictionary<ResKey, ResKey> _keys = new(); // served name -> the pack's own

    /// <param name="rules">"from:to" letters, several separated by semicolons.</param>
    public RenamedParts(IResourceSource inner, string rules)
    {
        _inner = inner;
        foreach (var rule in rules.ToLowerInvariant().Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (rule.Length == 3 && rule[1] == ':' && char.IsAsciiLetterOrDigit(rule[0]) && char.IsAsciiLetterOrDigit(rule[2]))
                _letters[rule[0]] = rule[2];
        var renamed = new List<(ResKey, ResKey)>();
        foreach (var key in inner.Keys)
        {
            var name = key.ResRef.ToLowerInvariant();
            if (name.Length >= 4 && name[0] == 'p' && name[1] is 'm' or 'f' && char.IsAsciiDigit(name[3]) && _letters.TryGetValue(name[2], out char to))
                renamed.Add((ResKey.Of($"{name[..2]}{to}{name[3..]}", key.Type), key));
            else _keys[key] = key;
        }
        foreach (var (served, own) in renamed) _keys[served] = own; // the renamed ones win over a name the pack already had
    }

    public string Description => _inner.Description;
    public bool Contains(ResKey key) => _keys.ContainsKey(key);
    public IEnumerable<ResKey> Keys => _keys.Keys;

    public byte[]? Read(ResKey key)
    {
        if (!_keys.TryGetValue(key, out var own) || _inner.Read(own) is not { } data) return null;
        return key.Type is ResType.Mdl or ResType.Mtr or ResType.Txi ? Rewrite(data) : data;
    }

    /// <summary>The names written inside a file: p&lt;m|f&gt;&lt;from&gt;&lt;digit&gt; at the start of a word.</summary>
    byte[] Rewrite(byte[] data)
    {
        var copy = (byte[])data.Clone();
        for (int i = 0; i + 3 < copy.Length; i++)
        {
            if ((copy[i] | 0x20) != 'p' || (copy[i + 1] | 0x20) is not ('m' or 'f') || !char.IsAsciiDigit((char)copy[i + 3])) continue;
            if (i > 0 && char.IsAsciiLetterOrDigit((char)copy[i - 1])) continue;
            char letter = (char)copy[i + 2];
            if (!_letters.TryGetValue(char.ToLowerInvariant(letter), out char to)) continue;
            copy[i + 2] = (byte)(char.IsUpper(letter) ? char.ToUpperInvariant(to) : to);
        }
        return copy;
    }
}
