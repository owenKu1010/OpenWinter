using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Magic Fang and Greater Magic Fang by the PHB (tabletop rules; the classic rules keep PRC8's script): any living creature
/// touched, one natural weapon or its unarmed strike, an enhancement bonus on attack and damage rolls with that weapon only,
/// whatever it holds. Magic Fang is +1, 1 minute a level; Greater is +1 for four caster levels (at most +5) on one, or +1 on all
/// of them, 1 hour a level. PRC8's script asked for monk levels or a creature weapon and empty hands.
/// </summary>
public static class ForkMagicFang
{
    public const int MagicFang = 452, GreaterMagicFang = 453;
    /// <summary>The effect's tag: "OW_FANG:&lt;bonus&gt;:&lt;weapon&gt;", the weapon a key of <see cref="Weapons"/> or <see cref="All"/>.</summary>
    public const string Mark = "OW_FANG:";
    public const string Fists = "fists", All = "all";
    const string Slot = "slot-", Natural = "nat-";
    const int SecondsPerMinute = 60, SecondsPerHour = 3600;

    public static bool Handle(World w, GameObject caster, SpellCastInfo info, int meta, EventContext? ctx = null)
    {
        if (info.SpellId is not (MagicFang or GreaterMagicFang) || !ForkClassRules.Pnp(w)) return false;
        if (!ForkNativeSpells.PreCast(w, caster, info, ctx)) return true;
        if (w.Get(info.Target) is not Creature target) return true;
        if (CreatureRules.CreatureType(w, target) is "Undead" or "Construct")
        {
            if (caster is Creature told) w.Output?.SendMessage(told, "Magic Fang only works on a living creature.");
            return true;
        }
        bool greater = info.SpellId == GreaterMagicFang;
        int bonus = greater ? Math.Clamp(info.CasterLevel / 4, 1, 5) : 1;
        float seconds = Math.Max(1, info.CasterLevel) * (greater ? SecondsPerHour : SecondsPerMinute)
            * ((meta & NwRules.MetaExtend) != 0 && !ForkMetaMagic.EngineExtends(meta) ? 2 : 1);

        var choices = Weapons(w, target).Select(x => (x.Key, x.Name, Bonus: bonus)).ToList();
        if (greater && choices.Count > 1) choices.Add((All, "All natural weapons (+1)", 1));
        void Give(int pick) => Apply(w, caster, target, info, choices[pick].Key, choices[pick].Bonus, seconds);
        if (choices.Count > 1 && caster is Creature chooser
            && ForkPrompt.Choose(w, chooser, "Which natural weapon does the fang spell take?", choices.Select(c => c.Name).ToList(), i =>
            {
                if (i >= 0 && i < choices.Count && !target.IsDestroyed) Give(i);
            }))
            return true;
        // No one to ask: the first natural weapon; all of them when that is no worse.
        Give(greater && choices.Count > 1 && bonus == 1 ? choices.Count - 1 : 0);
        return true;
    }

    /// <summary>The creature's natural weapons (creature weapon slots, then those no slot holds), and its unarmed strike last.</summary>
    public static List<(string Key, string Name)> Weapons(World w, Creature c)
    {
        var list = new List<(string Key, string Name)>();
        foreach (int slot in new[] { EquipSlot.CreatureBite, EquipSlot.CreatureRight, EquipSlot.CreatureLeft })
            if (c.Equipment.GetValueOrDefault(slot) is { } held && !KensaiRules.PrcUnarmed(held))
                list.Add((Slot + slot, held.DisplayName(w.Resources.Talk)));
        foreach (var (item, _, _) in NaturalWeapons.Items(w, c))
            if (list.All(x => x.Key != Natural + item.BaseItem))
                list.Add((Natural + item.BaseItem, item.DisplayName(w.Resources.Talk)));
        list.Add((Fists, "Unarmed strike"));
        return list;
    }

    static void Apply(World w, GameObject caster, Creature target, SpellCastInfo info, string weapon, int bonus, float seconds)
    {
        var k = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        effects.RemoveWhere(target, e => e.Tag.StartsWith(Mark, StringComparison.Ordinal) && e.Tag.EndsWith(":" + weapon, StringComparison.Ordinal));
        var arrival = new Effect { Type = k.VisualEffect, Creator = caster.Id, SpellId = info.SpellId };
        arrival.Ints[0] = k["VFX_IMP_HOLY_AID"];
        effects.Apply(arrival, k.Instant, target, 0);
        var fang = new Effect
        {
            Type = k.VisualEffect, SubType = k.Magical, Creator = caster.Id, SpellId = info.SpellId, CasterLevel = info.CasterLevel,
            Tag = $"{Mark}{bonus}:{weapon}",
        };
        fang.Ints[0] = k["VFX_DUR_CESSATE_POSITIVE"];
        effects.Apply(fang, k.Temporary, target, seconds);
    }

    /// <summary>The weapon of <see cref="Weapons"/> this attack strikes with; null for a manufactured or thrown one.</summary>
    static string? Struck(AttackContext a)
    {
        if (a.Ranged) return null;
        if (a.Weapon == null) return Fists;
        if (!a.CreatureWeapon) return null;
        if (KensaiRules.PrcUnarmed(a.Weapon)) return Fists;
        foreach (int slot in new[] { EquipSlot.CreatureBite, EquipSlot.CreatureRight, EquipSlot.CreatureLeft })
            if (ReferenceEquals(a.Attacker.Equipment.GetValueOrDefault(slot), a.Weapon)) return Slot + slot;
        return Natural + a.Weapon.BaseItem;
    }

    /// <summary>The enhancement bonus the spells add to this blow, as a property of what it strikes with (the best one counts).</summary>
    public static IEnumerable<ItemProperty> Properties(AttackContext a)
    {
        if (Struck(a) is not { } weapon) return [];
        int best = 0;
        foreach (var e in a.Attacker.Effects)
        {
            if (!e.Tag.StartsWith(Mark, StringComparison.Ordinal)) continue;
            var parts = e.Tag[Mark.Length..].Split(':');
            if (parts.Length == 2 && (parts[1] == All || parts[1] == weapon) && int.TryParse(parts[0], out int bonus)) best = Math.Max(best, bonus);
        }
        return best > 0 ? [new ItemProperty { Type = CombatK.IpEnhancement, CostTableValue = best }] : [];
    }
}
