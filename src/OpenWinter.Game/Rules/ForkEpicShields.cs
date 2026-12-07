using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Epic spells that wait on a blow or a spell: Safe Time, Peripety, Kinetic Control, the reflect and ward seeds and the
/// readied epic counterspell. Each is an effect on the creature, so it ends with its duration or a dispelling; what it
/// has left is a local or a number on the effect.
/// </summary>
public static class ForkEpicShields
{
    public const string SafeTime = "OW_EPIC_SAFETIME", Safe = "OW_EPIC_SAFE", Peripety = "OW_EPIC_PERIPETY", Kinetic = "OW_EPIC_KINETIC";
    public const string ReflectMelee = "OW_EPIC_REFLECT_MELEE", ReflectRanged = "OW_EPIC_REFLECT_RANGED", ReflectSpell = "OW_EPIC_REFLECT_SPELL",
        ReflectAlways = "OW_EPIC_REFLECT_ALWAYS", Ward = "OW_EPIC_WARD", Hedge = "OW_EPIC_HEDGE", Counter = "OW_EPIC_COUNTER";
    /// <summary>Where an effect of these keeps its count (attacks or spell level; damage a ward soaked this round, and the round).</summary>
    const int Count = 4, Round = 5, DismissMark = 6;
    public const int SafeTrigger = 50, Reflections = 5, PerBlow = 20, Most = 150;

    /// <summary>Puts one of them on the creature. Permanent when <paramref name="seconds"/> is 0.</summary>
    public static void Raise(World w, Creature on, string tag, float seconds, uint creator)
    {
        var k = EffectConstants.Of(w);
        Drop(w, on, tag);
        var e = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, Creator = creator, SpellId = -1, Tag = tag };
        w.System<EffectSystem>().Apply(e, seconds > 0 ? k.Temporary : k.Permanent, on, seconds);
        if (tag == SafeTime && w.Get(creator) is Creature caster) caster.Locals.Objects[SafeTime] = on.Id;
        if (tag == Peripety) on.Locals.Ints[Peripety] = Reflections;
        if (tag == Kinetic) on.Locals.Ints.Remove(Kinetic);
    }

    public const string Figment = "OW_EPIC_FIGMENT";

    /// <summary>Makes a copied creature an image only: nothing to take, nothing it does, gone at the first blow.</summary>
    public static void Unreal(World w, Creature image)
    {
        Strip(image);
        image.Plot = false;
        image.Scripts.Clear();
        var k = EffectConstants.Of(w);
        var still = new Effect { Type = k["EFFECT_TYPE_CUTSCENE_PARALYZE"], SubType = k.Supernatural, SpellId = -1, Tag = Figment };
        still.Ints[0] = 20;
        w.System<EffectSystem>().Apply(still, k.Permanent, image, 0);
    }

    /// <summary>A copy's things and gold are not to be had from it.</summary>
    public static void Strip(Creature copy)
    {
        copy.Gold = 0;
        foreach (var item in copy.Equipment.Values.Concat(copy.Inventory)) item.Droppable = false;
    }

    /// <summary>As <see cref="Raise"/>, with a number and a text kept on the effect. Returns nothing: one of each tag and text.</summary>
    public static void Hold(World w, Creature on, string tag, float seconds, uint creator, int count, string text = "", bool dismissible = false)
    {
        var k = EffectConstants.Of(w);
        foreach (var old in on.Effects.Where(e => e.Tag == tag && (e.Strings[0] ?? "") == text).ToList()) w.System<EffectSystem>().Remove(on, old);
        var e = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, Creator = creator, SpellId = -1, Tag = tag };
        e.Ints[Count] = count;
        if (dismissible) e.Ints[DismissMark] = 1;
        e.Strings[0] = text;
        w.System<EffectSystem>().Apply(e, seconds > 0 ? k.Temporary : k.Permanent, on, seconds);
    }

    /// <summary>A ward soaking the first <paramref name="amount"/> damage of those types each round.</summary>
    public static void RaiseWard(World w, Creature on, float seconds, uint creator, int amount, bool dismissible, params int[] types) =>
        Hold(w, on, Ward, seconds, creator, 0, amount + "|" + string.Join(",", types), dismissible);

    /// <summary>Whether a held shield belongs to a spell its caster may dismiss.</summary>
    public static bool Dismissible(Effect e) => e.Tag.StartsWith("OW_EPIC_", StringComparison.Ordinal) && e.Ints[DismissMark] == 1;

    /// <summary>Whether the reflect seed sends back a spell of that level aimed at the creature. A seed's protection is spent
    /// by one spell; the permanent Epic Spell Reflection is not.</summary>
    public static bool TurnsSpell(World w, Creature target, int level)
    {
        if (target.Effects.Any(e => e.Tag == ReflectAlways && level <= e.Ints[Count])) return true;
        if (target.Effects.FirstOrDefault(e => e.Tag == ReflectSpell && level <= e.Ints[Count]) is not { } held) return false;
        w.System<EffectSystem>().Remove(target, held);
        return true;
    }

    /// <summary>The readied Epic Counterspell meets the next spell its target casts: d20+40 against 11 + the caster level.</summary>
    public static bool Countered(World w, GameObject caster, int casterLevel)
    {
        if (caster is not Creature foe || foe.Effects.Count == 0 || foe.Effects.FirstOrDefault(e => e.Tag == Counter) is not { } readied) return false;
        w.System<EffectSystem>().Remove(foe, readied);
        int roll = w.System<Combat.CombatSystem>().Dice.Roll(20) + readied.Ints[Count];
        bool stopped = roll >= 11 + casterLevel;
        if (w.Get(readied.Creator) is Creature mine)
            w.Output?.SendMessage(mine, stopped ? $"Your counterspell holds: {roll} against {11 + casterLevel}." : $"Your counterspell fails: {roll} against {11 + casterLevel}.");
        return stopped;
    }

    public const string Contingent = "OW_EPIC_CONTINGENT";

    /// <summary>Holds a contingent spell of the caster's own until a blow takes it under half its hit points.</summary>
    public static void Await(World w, Creature c, ForkEpicDesign.Design d) =>
        Hold(w, c, Contingent, 0, c.Id, 0, System.Text.Json.JsonSerializer.Serialize(d, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }));

    static void Trigger(World w, Creature target, uint damager, int total)
    {
        if (total <= 0 || target.Effects.All(e => e.Tag != Contingent)) return;
        int most = EffectSystem.OwnHitPoints(w, target).Item2;
        if (HitPoints.Current(target) - total >= most / 2) return;
        foreach (var held in target.Effects.Where(e => e.Tag == Contingent).ToList())
        {
            var d = ForkEpicDesign.Parse(held.Strings[0]);
            w.System<EffectSystem>().Remove(target, held);
            if (d != null) w.After(0.1f, () => { if (!target.IsDestroyed) ForkEpicCasting.Loose(w, target, d, w.Get(damager) ?? target); });
        }
    }

    /// <summary>Spell resistance lets a creature through a hedge when the ward's caster fails to beat it.</summary>
    static bool Overcomes(World w, Creature striker, int casterLevel)
    {
        int resistance = CreatureRules.SpellResistance(w, striker);
        return resistance > 0 && w.System<Combat.CombatSystem>().Dice.Roll(20) + casterLevel < resistance;
    }

    /// <summary>Kinetic Control's stored force, let out at will on a creature within reach. Returns the damage dealt.</summary>
    public static int Release(World w, Creature c, Creature target)
    {
        if (target == c || target.IsDead || target.Area != c.Area || System.Numerics.Vector3.Distance(c.Position, target.Position) > 3f
            || !Has(c, Kinetic) || c.Locals.Ints.GetValueOrDefault(Kinetic) is not (> 0 and var held)) return 0;
        c.Locals.Ints.Remove(Kinetic);
        HitPoints.Damage(w, target, c.Id, held, 8);
        return held;
    }

    /// <summary>Whether a Safe Time the creature cast still waits: it holds one of the caster's epic slots until it goes off.</summary>
    public static bool HoldsSlot(World w, Creature c) =>
        c.Locals.Objects.TryGetValue(SafeTime, out uint on) && w.Get(on) is Creature held && held.Effects.Any(e => e.Tag == SafeTime && e.Creator == c.Id);

    /// <summary>Rebounds a melee or ranged blow on its striker while the reflect seed has attacks left.</summary>
    static bool Rebound(World w, Creature target, Creature striker, int total, bool ranged)
    {
        if (target.Effects.FirstOrDefault(e => e.Tag == (ranged ? ReflectRanged : ReflectMelee)) is not { } held) return false;
        if (--held.Ints[Count] <= 0) w.System<EffectSystem>().Remove(target, held);
        HitPoints.Damage(w, striker, target.Id, total, 2);
        return true;
    }

    static Dictionary<int, int> Soak(World w, Creature target, Dictionary<int, int> dealt)
    {
        var wards = target.Effects.Where(e => e.Tag == Ward).ToList();
        if (wards.Count == 0) return dealt;
        var rest = new Dictionary<int, int>(dealt);
        int round = (int)(w.GameTime / 6);
        foreach (var ward in wards)
        {
            var text = (ward.Strings[0] ?? "").Split('|');
            if (text.Length != 2 || !int.TryParse(text[0], out int amount)) continue;
            var types = text[1].Split(',').Select(int.Parse).ToHashSet();
            if (ward.Ints[Round] != round) { ward.Ints[Round] = round; ward.Ints[Count] = 0; }
            foreach (var (type, value) in rest.ToList())
            {
                int soak = types.Contains(type) ? Math.Clamp(amount - ward.Ints[Count], 0, Math.Max(0, value)) : 0;
                rest[type] = value - soak;
                ward.Ints[Count] += soak;
            }
        }
        return rest;
    }

    static bool Has(Creature c, string tag) => c.Effects.Any(e => e.Tag == tag);

    static void Drop(World w, Creature c, string tag)
    {
        foreach (var e in c.Effects.Where(e => e.Tag == tag).ToList()) w.System<EffectSystem>().Remove(c, e);
    }

    static bool Physical(int type) => type is 1 or 2 or 4 or 4096;   // 4096: a weapon's base damage

    /// <summary>What of the damage (after defences) still reaches the target.</summary>
    public static Dictionary<int, int> Filter(World w, Creature target, uint damager, Dictionary<int, int> dealt, bool ranged, bool combat)
    {
        // A held stroke of Kinetic Control goes out with its caster's next blow in melee.
        if (combat && !ranged && damager != target.Id && w.Get(damager) is Creature striker && Has(striker, Kinetic)
            && striker.Locals.Ints.GetValueOrDefault(Kinetic) is > 0 and var held)
        {
            striker.Locals.Ints.Remove(Kinetic);
            dealt = new Dictionary<int, int>(dealt);
            dealt[8] = dealt.GetValueOrDefault(8) + held;
        }
        if (target.Tag == Figment) { w.After(0.1f, () => { if (!target.IsDestroyed) w.Destroy(target); }); return []; }
        Trigger(w, target, damager, dealt.Values.Where(v => v > 0).Sum());
        var other = damager != target.Id ? w.Get(damager) as Creature : null;
        // Striking at the kind of creature one is hedged against ends the hedge.
        if (combat && other != null && other.Effects.Count > 0)
            foreach (var hedge in other.Effects.Where(e => e.Tag == Hedge && e.Strings[0] == CreatureRules.CreatureType(w, target)).ToList())
                w.System<EffectSystem>().Remove(other, hedge);
        if (target.Effects.Count == 0) return dealt;
        if (Has(target, Safe)) return [];
        if (combat && !ranged && other != null && target.Effects.FirstOrDefault(e => e.Tag == Hedge && e.Strings[0] == CreatureRules.CreatureType(w, other)) is { } fence
            && !Overcomes(w, other, fence.Ints[Count])) return [];
        int total = dealt.Values.Where(v => v > 0).Sum();
        if (total >= SafeTrigger && Has(target, SafeTime))
        {
            // Into the still time stream for a round: this blow and all others miss, and so does the round.
            Drop(w, target, SafeTime);
            Raise(w, target, Safe, 6f, damager);
            var k = EffectConstants.Of(w);
            var still = new Effect { Type = k["EFFECT_TYPE_CUTSCENE_PARALYZE"], SubType = k.Magical, Creator = target.Id, SpellId = -1, Tag = Safe };
            still.Ints[0] = 20;
            w.System<EffectSystem>().Apply(still, k.Temporary, target, 6f);
            return [];
        }
        if (ranged && total > 0 && damager != target.Id && w.Get(damager) is Creature archer && Has(target, Peripety)
            && target.Locals.Ints.GetValueOrDefault(Peripety) is > 0 and var left)
        {
            if (left == 1) { target.Locals.Ints.Remove(Peripety); Drop(w, target, Peripety); }
            else target.Locals.Ints[Peripety] = left - 1;
            HitPoints.Damage(w, archer, target.Id, total, 2);
            return [];
        }
        if (combat && total > 0 && other != null && Rebound(w, target, other, total, ranged)) return [];
        dealt = Soak(w, target, dealt);
        if (combat && Has(target, Kinetic))
        {
            var rest = new Dictionary<int, int>(dealt);
            int taken = 0;
            foreach (var (type, amount) in dealt)
                if (Physical(type) && amount > 0)
                {
                    int soak = Math.Min(PerBlow, amount);
                    rest[type] = amount - soak;
                    taken += soak;
                }
            int stored = target.Locals.Ints.GetValueOrDefault(Kinetic) + taken;
            if (stored >= Most)
            {
                // Not let out in time: all of it goes into the caster.
                target.Locals.Ints.Remove(Kinetic);
                Drop(w, target, Kinetic);
                rest[8] = rest.GetValueOrDefault(8) + Most;
            }
            else if (taken > 0) target.Locals.Ints[Kinetic] = stored;
            return rest;
        }
        return dealt;
    }
}
