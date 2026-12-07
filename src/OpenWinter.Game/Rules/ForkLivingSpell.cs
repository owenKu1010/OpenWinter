using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 719 item 6 (FoW mist creature; ECS living spells): a creature made ready (<see cref="Ready"/>) turns the next area or effect spell
/// it casts into a living spell instead: an ooze with the caster level as its Hit Dice that obeys it for an hour a Hit Die, whose blows
/// carry the spell. The ECS numbers: Medium to caster level 6, Large to 12, Huge from 13; speed by the spell's range; a deflection bonus to
/// armor and a resistance bonus to saves of the spell level; damage reduction 10/magic; spell resistance 10 + caster level; Strength,
/// Constitution and Charisma 10 + spell level, Dexterity and Wisdom 7 + spell level. Engulfing (request 731): a standard action
/// on those within reach no bigger than it, Reflex DC 10 + spell level + Charisma or the spell takes them.
/// </summary>
public static class ForkLivingSpell
{
    public const string ReadyLocal = "OW_LIVING_SPELL_READY";
    /// <summary>On the living spell: the spell plus 1, its caster level, save DC, metamagic and the game time it ends.</summary>
    public const string SpellLocal = "OW_LIVING_SPELL", ClLocal = "OW_LIVING_SPELL_CL", DcLocal = "OW_LIVING_SPELL_DC",
        MetaLocal = "OW_LIVING_SPELL_META", UntilLocal = "OW_LIVING_SPELL_UNTIL";
    /// <summary>The blueprints: medium, large, huge.</summary>
    public static readonly string[] Bodies = ["nw_ochrejellymed", "nw_ochrejellylrg", "nw_ochrejellylrg"];
    const int OozeClass = 29;

    /// <summary>The next area or effect spell the creature casts comes alive. "" or why not.</summary>
    public static string Ready(World w, Creature c)
    {
        if (ForkMetaMagic.Classic(w)) return "That ability needs the tabletop rules.";
        c.Locals.Ints[ReadyLocal] = 1;
        c.Locals.Touch(ReadyLocal);
        if (c.IsPC) w.Output?.SendMessage(c, "The next area spell you cast will come alive.");
        return "";
    }

    /// <summary>LivingSpellReady (push the creature; pops 1, or 2 when it can't be).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "LivingSpellReady")]
    static void ReadyCall(Nwnx.NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && Ready(n.World, c).Length == 0 ? 1 : 2);

    /// <summary>An area or effect spell: one with a shape, or one aimed at the ground; no summoning.</summary>
    public static bool CanLive(World w, int spell)
    {
        var t = w.Resources.TwoDA("spells");
        string label = t.Get(spell, "Label") ?? "";
        if (label.Contains("summon", StringComparison.OrdinalIgnoreCase)) return false;
        bool shaped = Array.IndexOf(t.Columns, "TargetShape") >= 0 && t.Get(spell, "TargetShape") is { Length: > 0 } s && s != "****";
        string type = t.Get(spell, "TargetType") ?? "";
        bool ground = type.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(type.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out int bits) && (bits & 4) != 0;
        return shaped || ground;
    }

    /// <summary>The spell a readied caster casts becomes a creature and does nothing else. True when it was taken.</summary>
    public static bool Takes(World w, GameObject caster, SpellCastInfo info, Item? from)
    {
        if (caster is not Creature c || c.Locals.Ints.Count == 0 || c.Locals.Ints.GetValueOrDefault(ReadyLocal) == 0 || from != null || c.Area == null) return false;
        if (!CanLive(w, info.SpellId))
        {
            if (c.IsPC) w.Output?.SendMessage(c, "Only an area or effect spell can come alive.");
            return false;
        }
        int level = info.SpellLevel >= 0 ? info.SpellLevel : w.Resources.TwoDA("spells").GetInt(info.SpellId, "Innate", 0);
        if (Spawn(w, c, info.SpellId, Math.Max(1, info.CasterLevel), level, CreatureRules.SpellSaveDC(w, caster), info.MetaMagicCast) == null) return false;
        c.Locals.Ints.Remove(ReadyLocal);
        c.Locals.Touch(ReadyLocal);
        return true;
    }

    public static Creature? Spawn(World w, Creature owner, int spell, int casterLevel, int level, int dc, int meta)
    {
        int size = casterLevel <= 6 ? 0 : casterLevel <= 12 ? 1 : 2;
        if (owner.Area is not { } area || w.Creatures.FromBlueprint(Bodies[size]) is not { } ooze) return null;
        ooze.Classes.Clear();
        ooze.Classes.Add(new CreatureClass { Class = OozeClass, Level = casterLevel });
        int[] scores = [10 + level, 7 + level, 10 + level, ooze.Abilities[NwRules.AbilityInt], 7 + level, 10 + level];
        for (int i = 0; i < 6; i++) ooze.Abilities[i] = scores[i];
        ooze.MaxHitPoints = ooze.CurrentHitPoints = Math.Max(1, casterLevel * 11 / 2);
        string range = (w.Resources.TwoDA("spells").Get(spell, "Range") ?? "").ToUpperInvariant();
        ooze.MovementRateIndex = range switch { "L" => 5, "M" => 4, _ => 3 };       // creaturespeed: fast, normal, slow
        ooze.Master = owner.Id;
        ooze.AssociateType = Society.AssociateService.Summoned;
        ooze.Faction = w.Factions.FactionOf(owner) ?? owner.Faction;
        var pos = owner.Position;
        w.Inventory.FireSpawnAcquires(ooze);
        w.AddToArea(ooze, area, pos, owner.Facing);
        w.RunEvent(ooze, "ScriptSpawn", new EventContext());
        var k = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        void Give(string type, params int[] ints)
        {
            var e = new Effect { Type = k[type], SubType = k.Supernatural, Creator = ooze.Id, SpellId = -1 };
            for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
            effects.Apply(e, k.Permanent, ooze, 0);
        }
        if (level > 0)
        {
            Give("EFFECT_TYPE_AC_INCREASE", level, NwRules.AcDeflection);
            Give("EFFECT_TYPE_SAVING_THROW_INCREASE", NwRules.SaveAll, level, NwRules.SaveTypeAll);
        }
        Give("EFFECT_TYPE_DAMAGE_REDUCTION", 10, k["DAMAGE_POWER_PLUS_ONE"]);
        Give("EFFECT_TYPE_SPELL_RESISTANCE_INCREASE", 10 + casterLevel);
        void Keep(string name, int value) { ooze.Locals.Ints[name] = value; ooze.Locals.Touch(name); }
        Keep(SpellLocal, spell + 1);
        Keep(ClLocal, casterLevel);
        Keep(DcLocal, dc);
        Keep(MetaLocal, meta);
        ooze.Locals.Floats[UntilLocal] = (float)w.GameTime + casterLevel * w.Clock.MinutesPerHour * 60f;
        ooze.Locals.Touch(UntilLocal);
        return ooze;
    }

    /// <summary>A living spell's blow that did damage carries its spell to the one struck.</summary>
    public static void OnHit(World w, AttackOutcome o)
    {
        var a = o.Context.Attacker;
        if (a.Locals.Ints.Count == 0 || a.Locals.Ints.GetValueOrDefault(SpellLocal) - 1 is not (>= 0 and var spell) || o.Context.Target is not Creature t || t.IsDead) return;
        Carry(a, t, spell);
    }

    static void Carry(Creature a, Creature t, int spell) =>
        a.Actions.Add(new CastSpellAction
        {
            Spell = spell, Target = t.Id, TargetLocation = Location.Invalid, Cheat = true, Instant = true,
            CasterLevel = a.Locals.Ints.GetValueOrDefault(ClLocal), SaveDc = a.Locals.Ints.GetValueOrDefault(DcLocal),
            SlotlessMeta = a.Locals.Ints.GetValueOrDefault(MetaLocal),
        });

    /// <summary>The ones an engulfing living spell would take now: living enemies within its reach no bigger than it.</summary>
    public static List<Creature> Within(World w, Creature ooze) =>
        ooze.Area == null ? [] : ooze.Area.Objects.OfType<Creature>().Where(o => o != ooze && !o.IsDead && !o.IsDestroyed
            && o.Size <= ooze.Size && w.Factions.IsEnemy(ooze, o)
            && System.Numerics.Vector3.Distance(o.Position, ooze.Position) <= w.System<CombatSystem>().MeleeReach(ooze, o)).ToList();

    /// <summary>
    /// Engulf (ECS): the living spell's standard action on <paramref name="target"/>, or on all it can take (null). Those who
    /// fail the Reflex save get its spell. How many failed, or -1 when it can't (not a living spell, no standard action, none near).
    /// </summary>
    public static int Engulf(World w, Creature ooze, Creature? target = null)
    {
        if (ForkMetaMagic.Classic(w) || ooze.Locals.Ints.GetValueOrDefault(SpellLocal) - 1 is not (>= 0 and var spell)) return -1;
        var near = Within(w, ooze);
        if (target != null) near = near.Contains(target) ? [target] : [];
        if (near.Count == 0 || TurnEconomy.Used(ooze, TurnEconomy.Standard)) return -1;
        TurnEconomy.Note(w, ooze, TurnEconomy.Standard);
        int level = Math.Max(0, ooze.Abilities[NwRules.AbilityCha] - 10);
        int dc = 10 + level + CreatureRules.AbilityModifier(w, ooze, NwRules.AbilityCha), taken = 0;
        foreach (var t in near)
        {
            if (CreatureRules.RollSave(w, t, 2, dc, versus: ooze) != CreatureRules.SaveFailed) continue;
            Carry(ooze, t, spell);
            taken++;
        }
        return taken;
    }

    /// <summary>Engulf (push the living spell, then the target or invalid for all it can; pops how many failed, or -1).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "Engulf")]
    static void EngulfCall(Nwnx.NwnxCall n)
    {
        var target = n.PopObject<Creature>();
        var ooze = n.PopObject<Creature>();
        n.Push(ooze == null ? -1 : Engulf(n.World, ooze, target));
    }

    /// <summary>Once a round: a living spell whose time is up is gone; one with two or more it can take engulfs them.</summary>
    public static void Round(World w, Creature c)
    {
        if (c.Locals.Ints.Count != 0 && c.Locals.Ints.ContainsKey(SpellLocal) && Within(w, c).Count >= 2) Engulf(w, c);   // request 731
        if (c.Locals.Floats.Count == 0 || !c.Locals.Floats.TryGetValue(UntilLocal, out float until) || until > (float)w.GameTime) return;
        w.Destroy(c);
    }
}
