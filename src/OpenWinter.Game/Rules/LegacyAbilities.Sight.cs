using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 718, the last two this line does.
/// xray (WoL; DMG ring of x-ray vision): on command, off on the next. Each round, within 20 feet and where a detection spell would reach
/// (<see cref="ForkDetection"/>: 1 foot of stone stops it), traps are found, secret doors and objects are found, creatures hiding are seen
/// through their stealth, and the client marks every creature there on the maps (notify "map-sense"), walls or not. The first ten minutes
/// a day are free; each minute begun after them costs 1 point of Constitution damage.
/// companion (WoL, lesser/-/greater enduring companion): one creature from the Summon Nature's Ally I, III or V list (PHB), chosen the
/// first time for good (kept on the item). On command it comes, and follows until dismissed by the command again or killed; killed, it can
/// come back, whole, after a day. A summoning spell doesn't send it away.
/// </summary>
public static partial class LegacyAbilities
{
    public const string XrayLocal = "OW_LEG_XRAY", XrayRoundsLocal = "OW_LEG_XRAY_ROUNDS";
    /// <summary>On the companion: its grade. On the holder (plus the grade): the game time a fallen one may come back.</summary>
    public const string CompanionLocal = "OW_LEG_COMPANION", CompanionBackLocal = "OW_LEG_COMPANION_BACK";
    /// <summary>On the item (plus the ability's index): the creature chosen.</summary>
    public const string CompanionKindLocal = "OW_LEG_COMPANION_KIND";
    /// <summary>An optional table (Tier, ResRef) of the creatures offered at a grade, instead of the engine's.</summary>
    public const string CompanionTable = "fork_legacy_companion";
    const float XrayRange = 6.1f;               // 20 feet
    const int XrayFreeRounds = 100, XrayMinuteRounds = 10;

    // ------------------------------------------------------------------ x-ray sight

    static string ToggleXray(World w, Creature c, Action spend)
    {
        bool on = Flag(c, XrayLocal) == 0;
        Set(w, c, XrayLocal, on ? 1 : 0);
        Tell(w, c, on ? "Your eyes see through things." : "You stop seeing through things.");
        if (on) Look(w, c);
        spend();
        return "";
    }

    /// <summary>Once a round, for whoever is looking through things.</summary>
    public static void XrayRound(World w, Creature c)
    {
        if (Flag(c, XrayLocal) == 0) return;
        if (!ForkCheat.NoCost(c))
        {
            int rounds = Flag(c, XrayRoundsLocal) + 1;
            Set(w, c, XrayRoundsLocal, rounds);
            if (rounds > XrayFreeRounds && (rounds - XrayFreeRounds) % XrayMinuteRounds == 1)
            {
                var k = EffectConstants.Of(w);
                var hurt = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1 };
                hurt.Ints[0] = NwRules.AbilityCon;
                hurt.Ints[1] = 1;
                hurt.Ints[2] = 1;
                w.System<EffectSystem>().Apply(hurt, k.Permanent, c, 0);
                Tell(w, c, "Seeing through things wears you down.");
            }
        }
        Look(w, c);
    }

    static bool Unseeable(Creature t) => t.IsDMUndetectable || t.SentAway || Society.PerceptionSystem.Effects(t).Any(e =>
        e.Type is CombatK.EffectInvisibility or CombatK.EffectImprovedInvisibility or CombatK.EffectEthereal);

    static void Look(World w, Creature c)
    {
        if (c.Area is not { } area || c.IsDead) return;
        var marks = new List<object>();
        foreach (var o in area.Objects.ToList())
        {
            if (o == c || o.IsDestroyed || Vector3.Distance(o.Position, c.Position) > XrayRange || ForkDetection.Blocked(w, c, o)) continue;
            if (o is ITrappable { IsTrapped: true, Trap.Detectable: true }) TrapSystem.SetDetected(w, o, c, true);
            if (ForkHiddenThings.IsHidden(o)) w.System<ForkHiddenThings>().Found(o, c);
            if (o is not Creature { IsDead: false } t || Unseeable(t)) continue;
            if (t.StealthMode) w.System<Skills.SkillSystem>().RevealTo(t, c, Skills.SkillSystem.RevealSeen);
            var d = t.Position - c.Position;
            marks.Add(new { id = t.Id, bearing = (int)Math.Round((Math.Atan2(d.X, d.Y) * 180 / Math.PI + 360) % 360), distance = Math.Round(d.Length(), 1) });
        }
        if (c.IsPC) w.Output?.Notify("map-sense", c, new { list = marks }, c);
    }

    // ------------------------------------------------------------------ the enduring companion

    static readonly Dictionary<int, string[]> CompanionDefaults = new()
    {
        [1] = ["nw_ratdire001", "nw_raptor001", "nw_wolf"],                       // dire rat, eagle, wolf
        [3] = ["nw_direwolf", "nw_lion", "x3_satyr001"],                         // dire wolf, lion, satyr
        [5] = ["nw_bearpolar", "nw_air", "nw_earth", "nw_fire", "nw_water"],      // polar bear, Large elementals
    };

    public static List<(string ResRef, string Name)> CompanionKinds(World w, int tier)
    {
        var refs = new List<string>();
        var t = w.Resources.TwoDA(CompanionTable);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Tier", 0) == tier && t.Get(r, "ResRef") is { Length: > 0 } s && s != "****") refs.Add(s.ToLowerInvariant());
        if (refs.Count == 0) refs.AddRange(CompanionDefaults.GetValueOrDefault(tier) ?? []);
        var found = new List<(string, string)>();
        foreach (var resref in refs)
            if (w.Creatures.FromBlueprint(resref) is { } body) found.Add((resref, body.DisplayName(w.Resources.Talk)));
        return found;
    }

    public static Creature? CompanionOf(World w, Creature c, int tier) => w.AllObjects.OfType<Creature>()
        .FirstOrDefault(x => x.Master == c.Id && !x.IsDestroyed && !x.IsDead && x.Locals.Ints.GetValueOrDefault(CompanionLocal) == tier);

    static string Companion(World w, Creature c, Item item, Entry e, int tier, Action spend)
    {
        if (CompanionOf(w, c, tier) is { } out_)
        {
            w.Destroy(out_);
            Tell(w, c, "Your companion leaves.");
            return "";
        }
        if (c.Locals.Floats.GetValueOrDefault(CompanionBackLocal + tier) > Now(w) && !ForkCheat.NoCost(c))
            return "Your companion fell: a day must pass before it can come back.";
        string key = CompanionKindLocal + e.Index;
        if (item.Locals.Strings.TryGetValue(key, out var chosen) && chosen.Length > 0)
        {
            if (!CallCompanion(w, c, tier, chosen)) return "Something it needs isn't in the game yet.";
            spend();
            return "";
        }
        var kinds = CompanionKinds(w, tier);
        if (kinds.Count == 0) return "Something it needs isn't in the game yet.";
        return Offer(w, c, e.Ability.Name, kinds.Select(k => k.Name).ToArray(), i =>
        {
            if (!CallCompanion(w, c, tier, kinds[i].ResRef)) return "Something it needs isn't in the game yet.";
            item.Locals.Strings[key] = kinds[i].ResRef;
            item.Locals.Touch(key);
            spend();
            return "";
        });
    }

    static bool CallCompanion(World w, Creature c, int tier, string resref)
    {
        if (c.Area is not { } area || CompanionOf(w, c, tier) != null || w.Creatures.FromBlueprint(resref) is not { } body) return false;
        body.Locals.Ints[CompanionLocal] = tier;
        body.Locals.Touch(CompanionLocal);
        foreach (var (name, script) in ForkOwnedMounts.AssociateScripts) body.Scripts[name] = script;
        body.Master = c.Id;
        body.AssociateType = Society.AssociateService.Summoned;
        body.Faction = w.Factions.FactionOf(c) ?? c.Faction;
        w.Inventory.FireSpawnAcquires(body);
        w.AddToArea(body, area, c.Position, c.Facing);
        w.RunEvent(body, "ScriptSpawn", new EventContext());
        return true;
    }

    /// <summary>A companion that was killed: it can come back after a day.</summary>
    public static void CompanionDied(World w, Creature dead)
    {
        if (Flag(dead, CompanionLocal) is not (> 0 and var tier) || w.Get(dead.Master) is not Creature master) return;
        master.Locals.Floats[CompanionBackLocal + tier] = Now(w) + Hours(w, 24);
        master.Locals.Touch(CompanionBackLocal + tier);
        dead.Locals.Ints.Remove(CompanionLocal);
        dead.Locals.Touch(CompanionLocal);
    }
}
