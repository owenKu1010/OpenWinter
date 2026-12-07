using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 734-4 (the wrath of Imix): while its caster has the OW_Grant item SpellDamageFire (Acid, Cold, Electrical, Sonic), a spell
/// that deals damage of that type deals that much more to each creature it hurts, once a cast on each.
/// </summary>
public static class ForkSpellEnergyBonus
{
    public const string Item = "SpellDamage";
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, Dictionary<(uint Creator, int Spell, uint Target, int Type), double>> Done = new();

    /// <summary>What to add to one piece of a spell's damage (0 none, or the target had it already).</summary>
    public static int Extra(World w, uint creator, int spell, uint target, int type, double window)
    {
        if (spell < 0 || w.Get(creator) is not Creature c) return 0;
        if (ForkBonuses.DamageTypes.FirstOrDefault(t => t.Type == type) is not { Name: { } name }) return 0;
        int amount = ForkBonuses.Extra(w, c, Item + name);
        if (amount <= 0) return 0;
        var done = Done.GetOrCreateValue(w);
        foreach (var old in done.Where(x => x.Value <= w.RuleTime).Select(x => x.Key).ToList()) done.Remove(old);
        return done.TryAdd((creator, spell, target, type), w.RuleTime + window) ? amount : 0;
    }
}
