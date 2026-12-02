using System.Text;

namespace OpenWinter.Aurora.Resources;

/// <summary>
/// A pack whose part-based models are served under another race letter (request 275): with the rule "y:q" its
/// p&lt;m|f&gt;y&lt;digit&gt;… resources (skeletons, parts, textures) answer only as p&lt;m|f&gt;q&lt;digit&gt;…, so two packs
/// that picked the same letter can both be used. Part numbers can be moved too (request 284), so a pack that only
/// covers a few parts of a stock body neither loses to the stock names nor clashes with another pack: "e:+200" adds 200
/// to every part number of its p?e&lt;digit&gt;_… resources, "footl016&gt;footl216" moves one part. The same names inside
/// its models, materials and texture settings are rewritten with them (the lengths never change, so binary models keep
/// their layout). Everything else passes through.
/// </summary>
public sealed class RenamedParts : IResourceSource
{
    readonly IResourceSource _inner;
    readonly Dictionary<char, char> _letters = new();
    readonly Dictionary<char, int> _offsets = new();
    readonly Dictionary<string, string> _parts = new(); // "footl016" -> "footl216"
    readonly Dictionary<string, string> _numbers = new(StringComparer.OrdinalIgnoreCase); // a renumbered resource -> its new digits
    readonly Dictionary<ResKey, ResKey> _keys = new(); // served name -> the pack's own

    /// <param name="rules">Several separated by semicolons: "from:to" letters, "letter:+N" (or "letter:?+N", also -N)
    /// part number offsets, "part016&gt;part216" single parts. Numbers are matched against the pack's own names; a rule
    /// that would leave 000-999 or isn't understood does nothing.</param>
    public RenamedParts(IResourceSource inner, string rules)
    {
        _inner = inner;
        foreach (var rule in rules.ToLowerInvariant().Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int arrow = rule.IndexOf('>');
            if (arrow > 0)
            {
                string from = rule[..arrow].Trim(), to = rule[(arrow + 1)..].Trim();
                if (from.Length == to.Length && SplitNumber(from) is var (a, _) && SplitNumber(to) is var (b, _) && a == b)
                    _parts[from] = to;
            }
            else if (rule.Length >= 3 && rule[1] == ':' && char.IsAsciiLetterOrDigit(rule[0]))
            {
                var rest = rule[2..].TrimStart('?');
                if (rest.Length == 1 && char.IsAsciiLetterOrDigit(rest[0])) _letters[rule[0]] = rest[0];
                else if (rest.Length > 1 && rest[0] is '+' or '-' && int.TryParse(rest, out int n)) _offsets[rule[0]] = n;
            }
        }
        var renamed = new List<(ResKey, ResKey)>();
        foreach (var key in inner.Keys)
        {
            var name = key.ResRef.ToLowerInvariant();
            if (!(name.Length >= 4 && name[0] == 'p' && name[1] is 'm' or 'f' && char.IsAsciiDigit(name[3])))
            {
                _keys[key] = key;
                continue;
            }
            var served = name;
            if (Renumbered(name) is { } digits)
            {
                _numbers[name] = digits;
                served = name[..^3] + digits;
            }
            if (_letters.TryGetValue(name[2], out char to)) served = $"{served[..2]}{to}{served[3..]}";
            if (served != name) renamed.Add((ResKey.Of(served, key.Type), key));
            else _keys[key] = key;
        }
        foreach (var (served, own) in renamed) _keys[served] = own; // the renamed ones win over a name the pack already had
    }

    /// <summary>"footl016" as ("footl", 16): a part name ending in three digits.</summary>
    static (string Part, int Number)? SplitNumber(string s) =>
        s.Length > 3 && s[^3..].All(char.IsAsciiDigit) && !char.IsAsciiDigit(s[^4]) ? (s[..^3], int.Parse(s[^3..])) : null;

    /// <summary>The new digits for a part resource (p??&lt;digits&gt;_&lt;part&gt;NNN); null when its number stays.</summary>
    string? Renumbered(string name)
    {
        int us = name.IndexOf('_');
        if (us < 0 || SplitNumber(name[(us + 1)..]) is not var (_, number)) return null;
        if (_parts.TryGetValue(name[(us + 1)..], out var moved)) return moved[^3..];
        return _offsets.TryGetValue(name[2], out int by) && number + by is >= 0 and <= 999 ? (number + by).ToString("000") : null;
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
            if (_numbers.Count > 0)
            {
                int end = i;
                while (end < copy.Length && (char.IsAsciiLetterOrDigit((char)copy[end]) || copy[end] == '_')) end++;
                if (_numbers.TryGetValue(Encoding.ASCII.GetString(copy, i, end - i), out var digits))
                    for (int k = 0; k < 3; k++) copy[end - 3 + k] = (byte)digits[k];
            }
            char letter = (char)copy[i + 2];
            if (!_letters.TryGetValue(char.ToLowerInvariant(letter), out char to)) continue;
            copy[i + 2] = (byte)(char.IsUpper(letter) ? char.ToUpperInvariant(to) : to);
        }
        return copy;
    }
}
