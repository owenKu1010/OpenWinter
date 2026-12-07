using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 598: programmed powers of relics (design 設計-聖物系統.md §12). A relic's tier carries effect codes, "code:param;code:param":
/// the item's local string OW_RELIC_EFFECT1/2/3 (one per tier; a free-design relic), else the column <c>Effect</c> of its fork_relicpower.2da
/// row (Relic, Tier). A code works while the creature wears the relic and the tier is open (<see cref="ForkRelic.OpenTier"/>; a higher
/// tier opens every lower one). Tabletop rules only.
/// <list type="bullet">
/// <item><c>ClassLevel:class:n</c> (or <c>ClassLevel:class:n:any</c>): <see cref="AbilityLevel"/> of the class (a classes.2da row, or its Label) is n more: the monk's armour class,
/// unarmed damage, ki strike, Quivering Palm DC and speed, the Stunning Fist uses read it instead of the plain class level. Without "any" it needs a level of the class (a bonus to a
/// class ability, not a class); with "any" a creature with no level counts as a character of n levels of it.</item>
/// <item><c>Fear:feet:dc:rounds</c> (all optional; 30 feet, 10 + half the levels + Charisma, 4d6 rounds): while worn, the wearer attacking or charging makes the enemies of fewer
/// Hit Dice within the reach test a Will save against fear, like Frightful Presence (<see cref="OpenWinter.Game.Combat.ForkOnAttackSystem"/>); once a round, and a creature tested is safe for a day.</item>
/// </list>
/// Request 651: the codes of fork_relic.2da's <c>BaseEffect</c> work while the relic's base effect does (or a tier is open), with no divine connection.
/// <list type="bullet">
/// <item><c>Claws_Two_1d6</c>: the natural weapons of the fork_natural.2da rows whose <c>Relic</c> column names the code; they count as magic.
/// <c>Claws_GhostTouch</c> makes those claws ghost touch.</item>
/// <item><c>Coup_Standard</c>: the engine's coup de grace is already a single attack, so there is nothing to add.</item>
/// <item><c>Coup_Stack5</c>: each coup de grace that kills gives, for 5 minutes, +1 morale on attack and damage and 1 temporary hit point per level, up to +5.</item>
/// <item><c>Fear_Heroism10</c>: a save against fear made (or immunity to it) gives heroism (+2 morale on attacks, saves and skills) for 10 rounds.</item>
/// <item><c>Blindsense30</c>: blindsense 30 feet.</item>
/// <item><c>Belt_FearOff1h</c>: a failed save against fear shuts the relic's connection for an hour.</item>
/// </list>
/// A tier's fork_relicpower.2da <c>Props</c> (";" between) also count while it is open: <c>SaveVs &lt;kind&gt; +N type</c>, <c>Grapple +N type</c>,
/// <c>&lt;ability&gt; check +N type</c>; of one type the best counts among relics.
/// </summary>
public static partial class ForkRelicEffects
{
    public const string EffectLocal = "OW_RELIC_EFFECT";
    public const string ShutLocal = "OW_RELIC_SHUT", ClawLocal = "OW_RELIC_CLAW", HeroismTag = "OW_RELIC_HEROISM", CoupTag = "OW_RELIC_COUP";
    const int CoupMost = 5, CoupSeconds = 300, HeroismSeconds = 60;

    /// <summary>The effect codes of the item's open tiers, as (code, params after the code).</summary>
    public static IEnumerable<(string Code, string[] Args)> Of(World w, Creature c, Item item)
    {
        if (!ForkRelic.IsRelic(item) || !ForkRelic.Pnp(w)) yield break;
        int open = ForkRelic.OpenTier(w, c, item);
        string relic = item.Locals.Strings.GetValueOrDefault(ForkRelic.RelicLocal, "");
        if (open > 0 || ForkRelic.BaseWorks(w, c, item))
            foreach (var part in Split(BaseCell(w, relic)))
            {
                var bits = part.Split(':', StringSplitOptions.TrimEntries);
                yield return (bits[0], bits[1..]);
            }
        if (open <= 0) yield break;
        var table = w.Resources.TwoDA(ForkRelic.PowerTable);
        for (int tier = 1; tier <= open; tier++)
        {
            string cell = item.Locals.Strings.GetValueOrDefault(EffectLocal + tier, "");
            if (cell.Length == 0)
                for (int r = 0; r < table.RowCount && cell.Length == 0; r++)
                    if (string.Equals(table.Get(r, "Relic"), relic, StringComparison.OrdinalIgnoreCase) && table.GetInt(r, "Tier", 0) == tier
                        && Array.IndexOf(table.Columns, "Effect") >= 0 && table.Get(r, "Effect") is { } e && e != "****")
                        cell = e;
            foreach (var part in cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var bits = part.Split(':', StringSplitOptions.TrimEntries);
                yield return (bits[0], bits[1..]);
            }
        }
    }

    static string[] Split(string cell) => cell == "****" ? [] : cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static string BaseCell(World w, string relic)
    {
        var t = w.Resources.TwoDA(ForkRelic.RelicTable);
        if (Array.IndexOf(t.Columns, "BaseEffect") < 0) return "";
        for (int r = 0; r < t.RowCount; r++)
            if (string.Equals(t.Get(r, "Relic"), relic, StringComparison.OrdinalIgnoreCase)) return t.Get(r, "BaseEffect");
        return "";
    }

    public static bool Has(World w, Creature c, string code) =>
        c.Equipment.Count > 0 && Worn(w, c).Any(e => e.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    /// <summary>The Props of the open tiers of the relics worn.</summary>
    static IEnumerable<string> Props(World w, Creature c)
    {
        if (c.Equipment.Count == 0 || !ForkRelic.Pnp(w)) yield break;
        var table = w.Resources.TwoDA(ForkRelic.PowerTable);
        if (Array.IndexOf(table.Columns, "Props") < 0) yield break;
        foreach (var item in c.Equipment.Values.Distinct())
        {
            if (!ForkRelic.IsRelic(item)) continue;
            int open = ForkRelic.OpenTier(w, c, item);
            if (open <= 0) continue;
            string relic = item.Locals.Strings.GetValueOrDefault(ForkRelic.RelicLocal, "");
            for (int r = 0; r < table.RowCount; r++)
                if (string.Equals(table.Get(r, "Relic"), relic, StringComparison.OrdinalIgnoreCase) && table.GetInt(r, "Tier", 0) is var tier && tier >= 1 && tier <= open)
                    foreach (var part in Split(table.Get(r, "Props"))) yield return part;
        }
    }

    /// <summary>What the Props that read "<paramref name="what"/> +N type" add: the best of each type.</summary>
    static int Prop(World w, Creature c, string what)
    {
        Dictionary<string, int>? best = null;
        foreach (var prop in Props(w, c))
        {
            if (!prop.StartsWith(what + " ", StringComparison.OrdinalIgnoreCase)) continue;
            var rest = prop[what.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (rest.Length == 0 || !int.TryParse(rest[0], out int n)) continue;
            string type = rest.Length > 1 ? rest[1].ToLowerInvariant() : "";
            best ??= new();
            best[type] = Math.Max(best.GetValueOrDefault(type), n);
        }
        return best?.Values.Sum() ?? 0;
    }

    public static int SaveVs(World w, Creature c, int saveType) =>
        CreatureRules.SaveTypeLabel(saveType) is { Length: > 0 } label ? Prop(w, c, "SaveVs " + label) : 0;

    public static int Grapple(World w, Creature c) => Prop(w, c, "Grapple");

    public static int Check(World w, Creature c, int ability) =>
        ability is >= 0 and <= 5 ? Prop(w, c, new[] { "Str", "Dex", "Con", "Int", "Wis", "Cha" }[ability] + " check") : 0;

    /// <summary>A save against fear was made (or the creature is immune), or failed.</summary>
    public static void FearSave(World w, Creature c, bool made)
    {
        if (c.Equipment.Count == 0 || !ForkRelic.Pnp(w)) return;
        if (made)
        {
            if (!Has(w, c, "Fear_Heroism10")) return;
            var k = EffectConstants.Of(w);
            var fx = w.System<EffectSystem>();
            foreach (var old in c.Effects.Where(e => e.Tag == HeroismTag).ToList()) fx.Remove(c, old);
            void Give(string type, params int[] ints) => Lay(w, c, HeroismTag, HeroismSeconds, type, ints);
            Give("ATTACK_INCREASE", 2, 0);
            Give("SAVING_THROW_INCREASE", NwRules.SaveAll, 2, NwRules.SaveTypeAll);
            Give("SKILL_INCREASE", 255, 2);
            return;
        }
        foreach (var item in c.Equipment.Values.Distinct().ToList())
            if (Of(w, c, item).Any(e => e.Code.Equals("Belt_FearOff1h", StringComparison.OrdinalIgnoreCase)))
            {
                item.Locals.Ints[ShutLocal] = (int)w.GameTime + 3600;
                item.Locals.Touch(ShutLocal);
                ForkRelic.Refresh(w, item);
                w.Output?.SendMessage(c, "Your fear shuts the relic's connection for an hour.");
            }
    }

    static void Lay(World w, Creature c, string tag, int seconds, string type, params int[] ints)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = tag };
        for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
        e = ForkBonusTypes.MarkEffect(e, ForkBonusTypes.Morale) ?? e;
        w.System<EffectSystem>().Apply(e, k.Temporary, c, seconds);
    }

    /// <summary>A coup de grace of the creature killed (<c>Coup_Stack5</c>).</summary>
    public static void CoupDone(World w, Creature c)
    {
        if (c.Equipment.Count == 0 || !Has(w, c, "Coup_Stack5")) return;
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        var had = c.Effects.Where(e => e.Tag == CoupTag).ToList();
        int stacks = Math.Min(CoupMost, had.Where(e => e.Type == k["EFFECT_TYPE_ATTACK_INCREASE"]).Select(e => e.Ints[0]).DefaultIfEmpty(0).Max() + 1);
        foreach (var old in had) fx.Remove(c, old);
        Lay(w, c, CoupTag, CoupSeconds, "ATTACK_INCREASE", stacks, 0);
        Lay(w, c, CoupTag, CoupSeconds, "DAMAGE_INCREASE", stacks, Combat.CombatK.DamageSlashing);
        Lay(w, c, CoupTag, CoupSeconds, "TEMPORARY_HITPOINTS", stacks * Math.Max(1, c.TotalLevel));
    }

    /// <summary>Every effect of the relics a creature wears.</summary>
    public static IEnumerable<(string Code, string[] Args)> Worn(World w, Creature c)
    {
        if (!ForkRelic.Pnp(w)) yield break;
        foreach (var item in c.Equipment.Values.Distinct())
            foreach (var e in Of(w, c, item)) yield return e;
    }

    /// <summary>The class's level for its abilities: the plain level plus what relics add (<c>ClassLevel</c>).</summary>
    public static int AbilityLevel(World w, Creature c, int cls)
    {
        int level = CreatureRules.ClassLevel(c, cls);
        if (c.Equipment.Count == 0) return level;
        int add = 0;
        bool any = false;
        foreach (var (code, args) in Worn(w, c))
        {
            if (code != "ClassLevel" || args.Length < 2 || !int.TryParse(args[1], out int n) || ClassOf(w, args[0]) != cls) continue;
            add += n;
            any |= args.Length > 2 && args[2].Equals("any", StringComparison.OrdinalIgnoreCase);
        }
        return level > 0 || any ? level + add : 0;
    }

    static int ClassOf(World w, string name)
    {
        if (int.TryParse(name, out int row)) return row;
        var classes = w.Resources.TwoDA("classes");
        for (int r = 0; r < classes.RowCount; r++)
            if (string.Equals(classes.Get(r, "Label"), name, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }
}
