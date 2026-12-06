using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Progression;

/// <summary>
/// A choice a class variant leaves to the player (requests 463 and 453; tabletop rules, Variants on). fork_variant column Pick:
/// DOMAIN: the variant's DomainGive "*" is a cleric domain the player picks (the sorcerer's Domain Access: any domain of the
/// game); SPELL:uses: one spell the class knows, below the highest level it casts, becomes a spell-like ability that many times a
/// day (the dragonblood sorcerer's 4th level): the class knows one spell fewer of its level and has one slot fewer of that level
/// and of the next one up, and the pick may be made again each time a new spell level opens. The pick is kept on the creature as
/// the string OW_VPICK_&lt;class&gt;_&lt;label&gt; = "value" or "value@highest spell level then".
/// </summary>
public static class ForkVariantPick
{
    public const string Local = "OW_VPICK_";
    /// <summary>The marker (a spell-like ability's TableRow, below zero) of the abilities a picked spell gives: this less the class.</summary>
    public const int Marker = -100;
    public const int Done = 0, NotTaken = 1, NotPicked = 2, NotYet = 3, BadValue = 4;

    static string Key(int cls, string label) => Local + cls + "_" + label.ToLowerInvariant();

    /// <summary>The variants the creature took of the class that leave a pick: (variant, kind "DOMAIN" or "SPELL", uses).</summary>
    public static List<(ClassVariant Variant, string Kind, int Uses)> Picks(World w, Creature c, int cls)
    {
        var list = new List<(ClassVariant, string, int)>();
        if (!ForkVariants.Active(w, c) || !c.Locals.Strings.ContainsKey(ForkVariants.Local + cls)) return list;
        foreach (var label in ForkVariants.Taken(c, cls))
            if (ForkVariants.Find(w, label) is { Pick.Length: > 0 } v)
            {
                var p = v.Pick.Trim().ToUpperInvariant().Split(':');
                if (p[0] is "DOMAIN" or "SPELL") list.Add((v, p[0], p.Length > 1 && int.TryParse(p[1], out int n) ? Math.Max(1, n) : 1));
            }
        return list;
    }

    static (int Value, int Highest) Read(Creature c, int cls, string label)
    {
        if (!c.Locals.Strings.TryGetValue(Key(cls, label), out var s)) return (-1, 0);
        var p = s.Split('@');
        return (int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : -1, p.Length > 1 && int.TryParse(p[1], out int h) ? h : 0);
    }

    /// <summary>What the player picked for the variant (a domains.2da row or a spell), -1 for none.</summary>
    public static int Chosen(Creature c, int cls, string label) => Read(c, cls, label).Value;

    /// <summary>The highest spell level the class has spells of (those it knows, or for a book, the ones it may prepare).</summary>
    public static int HighestLevel(World w, Creature c, int cls)
    {
        int best = 0;
        foreach (var cc in c.Classes.Where(x => x.Class == cls))
            for (int l = 1; l <= 9; l++) if (cc.KnownSpells[l].Count > 0) best = Math.Max(best, l);
        return best;
    }

    /// <summary>What may be picked: all the domains of domains.2da that have spells, or the spells the class knows below its highest level.</summary>
    public static List<int> Options(World w, Creature c, int cls, string kind)
    {
        var list = new List<int>();
        if (kind == "DOMAIN")
        {
            var t = w.Resources.TwoDA("domains");
            for (int d = 0; d < t.RowCount; d++)
                if (Spells.ForkDomainSpells.Spell(w, d, 1) >= 0 && Rules.ForkBooks.DomainOpen(w, d)) list.Add(d);
            return list;
        }
        int highest = HighestLevel(w, c, cls);
        foreach (var cc in c.Classes.Where(x => x.Class == cls))
            for (int l = 1; l < highest; l++)
                foreach (int sp in cc.KnownSpells[l]) if (SpellTable.Exists(w, sp) && !list.Contains(sp)) list.Add(sp);
        return list;
    }

    /// <summary>Whether the variant's pick may be made (or made again) now: none yet, or a spell level has opened since a spell was picked.</summary>
    public static bool CanPick(World w, Creature c, int cls, string label, string kind)
    {
        var (value, highest) = Read(c, cls, label);
        return value < 0 || kind == "SPELL" && HighestLevel(w, c, cls) > highest;
    }

    /// <summary>Makes the pick. <see cref="Done"/>, <see cref="NotTaken"/> (no such variant taken, or it leaves no pick), <see cref="NotYet"/> (made already, and no new level has opened), <see cref="BadValue"/>.</summary>
    public static int Choose(World w, Creature c, int cls, string label, int value)
    {
        var pick = Picks(w, c, cls).FirstOrDefault(p => p.Variant.Label.Equals(label, StringComparison.OrdinalIgnoreCase));
        if (pick.Variant == null) return NotTaken;
        if (!CanPick(w, c, cls, pick.Variant.Label, pick.Kind)) return NotYet;
        if (!Options(w, c, cls, pick.Kind).Contains(value)) return BadValue;
        string key = Key(cls, pick.Variant.Label);
        c.Locals.Strings[key] = pick.Kind == "SPELL" ? $"{value}@{HighestLevel(w, c, cls)}" : value.ToString(CultureInfo.InvariantCulture);
        c.Locals.Touch(key);
        Sync(w, c);
        w.MarkChanged(c);
        return Done;
    }

    /// <summary>Request 453: what the spells the creature picked take off a class's known spells or slots of a spell level: the level of each, and the next one up for slots.</summary>
    public static int Loss(World w, Creature c, int cls, int spellLevel, bool known)
    {
        int sum = 0;
        foreach (var (v, kind, _) in Picks(w, c, cls))
        {
            int spell = kind == "SPELL" ? Chosen(c, cls, v.Label) : -1;
            if (spell < 0) continue;
            int level = CreatureRules.SpellLevelForClass(w, cls, spell);
            if (level < 1) continue;
            if (level == spellLevel || !known && level + 1 == spellLevel && spellLevel <= 9) sum++;
        }
        return sum;
    }

    /// <summary>Gives (and takes back) the spell-like abilities the picked spells make, a fixed number of uses a day.</summary>
    public static void Sync(World w, Creature c)
    {
        foreach (var cc in c.Classes)
        {
            int marker = Marker - cc.Class;
            var want = new List<(int Spell, int Uses)>();
            foreach (var (v, kind, uses) in Picks(w, c, cc.Class))
                if (kind == "SPELL" && Chosen(c, cc.Class, v.Label) is >= 0 and var spell) want.Add((spell, uses));
            var have = c.SpellAbilities.Where(a => a.TableRow == marker).ToList();
            bool same = have.Count == want.Sum(x => x.Uses) && have.All(a => want.Any(x => x.Spell == a.Spell));
            if (same) continue;
            foreach (var a in have) c.SpellAbilities.Remove(a);
            foreach (var (spell, uses) in want)
                for (int i = 0; i < uses; i++)
                    c.SpellAbilities.Add(new SpellAbility { Spell = spell, CasterLevel = CreatureRules.CasterLevel(w, c, cc.Class), TableRow = marker, Ready = true });
            w.MarkChanged(c);
        }
    }
}
