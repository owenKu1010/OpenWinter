using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A plane's magic traits on the spells cast there (DMG 3.5 p.149–150, "Magic Traits"; tabletop rule PlaneTraits).
/// <list type="bullet">
/// <item>Enhanced: the spells the plane's Enhanced column names get the metamagic in EnhancedAs for free (no higher
/// slot, no longer casting time). Quicken still only once a round.</item>
/// <item>Impeded: the spells the Impeded column names need a Spellcraft check, DC 20 + spell level, or they fail and
/// are used up.</item>
/// <item>Dead magic: no spell, spell-like ability or item's spell works; each is used up.</item>
/// <item>Limited: only the spells the Allowed column names work; the rest fail and are used up. "Limited" without an
/// Allowed list limits nothing.</item>
/// <item>Wild magic: a caster level check, d20 + caster level against 15 + spell level; failing, d% on the wild magic
/// table (<see cref="Surge"/>).</item>
/// </list>
/// A list is words with ";" between: "all"; a descriptor (acid, air, chaotic, cold, darkness, death, earth,
/// electricity, evil, fear, fire, force, good, lawful, light, mind, sonic, water: PRC8's prc_spells.2da Descriptor); a
/// subschool (calling … teleportation; "shadow" is the Shadow subschool); a school (abjuration … transmutation);
/// "positive" (healing spells) or "negative" (necromancy that isn't fear or mind-affecting); "level-N" (spells of level
/// N or lower). Scripts reach each plane's columns through the area's OW_PLANE_ENHANCED, OW_PLANE_ENHANCEDAS,
/// OW_PLANE_IMPEDED, OW_PLANE_MAGIC and OW_PLANE_ALLOWED locals.
/// </summary>
public sealed class ForkPlaneMagic(World world)
{
    public const int Normal = 0, Wild = 1, Dead = 2, Limited = 3;

    /// <summary>What happens to the spell being cast.</summary>
    public enum Outcome { Go, Lost, Kept, Free }

    /// <summary>A die (1..sides). Tests set it.</summary>
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    const float FiveFeet = 1.524f, ThirtyFeet = 9.144f, TenFeet = 3.048f, RoundSeconds = 6f;

    static readonly Dictionary<string, int> Descriptors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["acid"] = 0x1, ["air"] = 0x2, ["chaotic"] = 0x4, ["chaos"] = 0x4, ["cold"] = 0x8, ["darkness"] = 0x10, ["death"] = 0x20,
        ["earth"] = 0x40, ["electricity"] = 0x80, ["evil"] = 0x100, ["fear"] = 0x200, ["fire"] = 0x400, ["force"] = 0x800,
        ["good"] = 0x1000, ["lawful"] = 0x4000, ["law"] = 0x4000, ["light"] = 0x8000, ["mind"] = 0x10000, ["sonic"] = 0x20000,
        ["water"] = 0x40000,
    };

    static readonly Dictionary<string, int> Subschools = new(StringComparer.OrdinalIgnoreCase)
    {
        ["calling"] = 0x1, ["charm"] = 0x2, ["compulsion"] = 0x4, ["creation"] = 0x8, ["figment"] = 0x10, ["glamer"] = 0x20,
        ["healing"] = 0x40, ["pattern"] = 0x80, ["phantasm"] = 0x100, ["polymorph"] = 0x200, ["scrying"] = 0x400,
        ["shadow"] = 0x800, ["summoning"] = 0x1000, ["teleportation"] = 0x2000,
    };

    static readonly Dictionary<string, string> Schools = new(StringComparer.OrdinalIgnoreCase)
    {
        ["abjuration"] = "A", ["conjuration"] = "C", ["divination"] = "D", ["enchantment"] = "E", ["evocation"] = "V",
        ["illusion"] = "I", ["necromancy"] = "N", ["transmutation"] = "T",
    };

    static readonly Dictionary<string, int> Metas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["empower"] = NwRules.MetaEmpower, ["extend"] = NwRules.MetaExtend, ["maximize"] = NwRules.MetaMaximize,
        ["quicken"] = NwRules.MetaQuicken, ["silent"] = NwRules.MetaSilent, ["still"] = NwRules.MetaStill,
        ["enlarge"] = ForkMetaMagic.Enlarge, ["widen"] = ForkMetaMagic.Widen,
    };

    /// <summary>
    /// Request 565 item 3 (CPsi Chaos Rift): an area of effect whose int local OW_WILD_ZONE is not 0 is a wild magic zone (DMG p.149): whoever stands in it
    /// casts under the wild magic trait wherever it is, unless the plane there already has a stronger trait (dead or limited magic).
    /// </summary>
    public const string WildZoneLocal = "OW_WILD_ZONE";

    /// <summary>Whether the creature stands in a wild magic zone.</summary>
    public static bool InWildZone(Creature c) =>
        c.Area is { } area && area.Objects.OfType<AreaOfEffect>().Any(a => !a.IsDestroyed && a.Locals.Ints.GetValueOrDefault(WildZoneLocal) != 0 && a.Contains(c.Position));

    /// <summary>The plane's magic trait where the creature is (0 under classic rules or with the rule off), wild in a wild magic zone.</summary>
    public int TraitHere(Creature c)
    {
        if (c.Area is not { } area || !world.Pnp(PnpRule.PlaneMagic)) return Normal;
        int trait = ForkPlaneSystem.TraitOf(world, area, ForkPlaneSystem.TraitMagic) ?? Normal;
        return trait == Normal && InWildZone(c) ? Wild : trait;
    }

    string Column(Creature c, string column) =>
        c.Area is { } area && world.Pnp(PnpRule.PlaneMagic) ? ForkPlanes.Trait(world, area, column) : "";

    /// <summary>Whether a list (see the class notes) names the spell.</summary>
    public bool Names(string list, int spell, int level, Creature? caster)
    {
        if (spell < 0) return false;
        var prc = world.Resources.TwoDA("prc_spells");
        int descriptors = caster?.Locals.Ints.GetValueOrDefault("PRC_Descriptor") ?? 0;
        if (descriptors == 0 && spell < prc.RowCount) descriptors = CreatureRules.Hex(prc.Get(spell, "Descriptor"));
        descriptors = ForkMetaMagic.WithExaltedDescriptor(world, ForkMetaMagic.SubstituteDescriptor(descriptors, world.System<Spells.SpellSystem>().EnergyOverride));
        int subschool = spell < prc.RowCount ? CreatureRules.Hex(prc.Get(spell, "Subschool")) : 0;
        string school = world.Resources.TwoDA("spells").Get(spell, "School");
        foreach (var raw in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string word = raw.ToLowerInvariant();
            if (word == "all") return true;
            if (Descriptors.TryGetValue(word, out int bit) && (descriptors & bit) != 0) return true;
            if (Subschools.TryGetValue(word, out int sub) && (subschool & sub) != 0) return true;
            if (Schools.TryGetValue(word, out var letter) && school.Equals(letter, StringComparison.OrdinalIgnoreCase)) return true;
            if (word == "positive" && (subschool & Subschools["healing"]) != 0) return true;
            if (word == "negative" && school.Equals("N", StringComparison.OrdinalIgnoreCase)
                && (descriptors & (Descriptors["fear"] | Descriptors["mind"])) == 0) return true;
            if (word.StartsWith("level-") && int.TryParse(word[6..], out int most) && level >= 0 && level <= most) return true;
        }
        return false;
    }

    /// <summary>The metamagic an enhanced plane gives this spell for free (0: none). Not for items' spells.</summary>
    public int Enhancement(Creature caster, int spell, int level)
    {
        string enhanced = Column(caster, "Enhanced");
        if (enhanced.Length == 0 || !Names(enhanced, spell, level, caster)) return 0;
        int meta = 0;
        foreach (var word in Column(caster, "EnhancedAs").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (Metas.TryGetValue(word, out int m)) meta |= m;
        return meta;
    }

    /// <summary>
    /// The magic traits on a spell as it goes off (before anything is spent). May change where the spell goes or add
    /// metamagic to it (wild magic), and does what a wild surge does itself.
    /// </summary>
    public Outcome Check(Creature caster, SpellCastInfo info, bool item)
    {
        ForkSigil.Cast(world, caster, info.SpellId);                                 // wish or miracle out of the Lady's maze
        ForkPlaneHazards.Cast(world, caster, info.SpellId, world.Get<GameObject>(info.Target));   // and from a plane's hold
        if (ForkPlaneTraits.Shielded(world, caster, world.Get<GameObject>(info.Target)))
        {
            Tell(caster, "This plane is static: your spell cannot touch those who belong here.");
            return Outcome.Lost;
        }
        int trait = TraitHere(caster);
        if (trait == Wild && caster.Area is { } spot && ForkPlaneHazards.Stable(spot, caster.Position)) trait = Normal;   // Limbo's stable places
        int miles = world.Pnp(PnpRule.PlaneHazards) && caster.Area is { } here ? ForkPlaneHazards.SpireMiles(here) : 0;
        if (trait == Normal && miles == 0 && Column(caster, "Impeded").Length == 0) return Outcome.Go;
        int spell = info.SpellId, level = Math.Max(0, info.SpellLevel);
        if (miles > 0 && level >= ForkPlaneHazards.Restricted(miles))
        {
            Tell(caster, "So near the Spire, magic of that power does not work.");
            return Outcome.Lost;
        }
        if (miles > 0 && !item && level >= ForkPlaneHazards.Hindered(miles)
            && !CreatureRules.SkillCheck(world, caster, Skills.SkillIds.Spellcraft, 35))
        {
            Tell(caster, "The Spire's pull hinders your spell, and it fails.");
            return Outcome.Lost;
        }
        switch (trait)
        {
            case Dead:
                Tell(caster, "The magic here is dead: your spell fails.");
                return Outcome.Lost;
            case Limited when Column(caster, "Allowed") is { Length: > 0 } allowed && !Names(allowed, spell, level, caster):
                Tell(caster, "The magic here does not allow that spell.");
                return Outcome.Lost;
        }
        if (!item && Column(caster, "Impeded") is { Length: > 0 } impeded && Names(impeded, spell, level, caster)
            && !CreatureRules.SkillCheck(world, caster, Skills.SkillIds.Spellcraft, 20 + level))
        {
            Tell(caster, "The plane impedes your spell, and it fails.");
            return Outcome.Lost;
        }
        if (trait != Wild || Dice(20) + info.CasterLevel >= ForkPlaneHazards.WildDc(world, caster) + level) return Outcome.Go;
        return Surge(caster, info, Dice(100));
    }

    /// <summary>The wild magic table (DMG 3.5 p.150), for a d% roll.</summary>
    public Outcome Surge(Creature caster, SpellCastInfo info, int roll)
    {
        var k = EffectConstants.Of(world);
        var effects = world.System<EffectSystem>();
        int level = Math.Max(0, info.SpellLevel);
        Effect Make(string type, int subtype) => new() { Type = k["EFFECT_TYPE_" + type], SubType = subtype, Creator = caster.Id };
        switch (roll)
        {
            case <= 19:   // rebounds on the caster
                Tell(caster, "Wild magic turns your spell back on you!");
                info.Target = caster.Id;
                info.TargetLocation = new Location(caster.Area!.Id, caster.Position, caster.FacingDegrees);
                return Outcome.Go;
            case <= 23:   // a pit 15 feet wide and 10 feet deep per caster level opens under the caster
            {
                Tell(caster, "Wild magic opens a pit beneath you!");
                int dice = Math.Min(20, Math.Max(1, info.CasterLevel));
                int damage = 0;
                for (int i = 0; i < dice; i++) damage += Dice(6);
                HitPoints.Damage(world, caster, GameObject.InvalidId, damage, Combat.CombatK.DamageBludgeoning);
                effects.Apply(Make("KNOCKDOWN", k.Extraordinary), k.Temporary, caster, RoundSeconds);
                return Outcome.Lost;
            }
            case <= 27:   // debris falls on the target: blinded a round
            {
                Tell(caster, "Wild magic: your spell fails and debris rains down.");
                if (world.Get<Creature>(info.Target) is { } hit) effects.Apply(Make("BLINDNESS", k.Extraordinary).With(16), k.Temporary, hit, RoundSeconds);
                return Outcome.Lost;
            }
            case <= 31:   // a random target or area: 1d8 for the direction, 3d6 x 5/20/80 feet by range
            {
                Tell(caster, "Wild magic sends your spell astray!");
                float step = Spells.SpellTable.Get(world, info.SpellId, "Range").ToUpperInvariant() switch { "L" => 80, "M" => 20, _ => 5 } * FiveFeet / 5;
                float distance = (Dice(6) + Dice(6) + Dice(6)) * 5 * step;
                float angle = (Dice(8) - 1) * MathF.PI / 4;
                var from = info.TargetLocation.Area != 0 ? info.TargetLocation.Position : caster.Position;
                var to = from + new Vector3(MathF.Sin(angle), -MathF.Cos(angle), 0) * distance;
                info.Target = Nearest(caster, to) ?? GameObject.InvalidId;
                info.TargetLocation = new Location(caster.Area!.Id, to, 0);
                return Outcome.Go;
            }
            case <= 35:
                Tell(caster, "Wild magic: your spell works and costs you nothing.");
                return Outcome.Free;
            case <= 39:   // heal on everyone within 30 feet
                Tell(caster, "Wild magic: your spell fails, and healing washes over everyone near.");
                foreach (var c in Near(caster, ThirtyFeet))
                    if (c.Race is not (Combat.CombatK.RaceUndead or Combat.CombatK.RaceConstruct)) HitPoints.Heal(world, c, Math.Min(150, 10 * Math.Max(1, info.CasterLevel)));
                return Outcome.Lost;
            case <= 43:   // deeper darkness and silence, 30-foot radius, 2d4 rounds
            {
                Tell(caster, "Wild magic: your spell fails, and darkness and silence fall.");
                float seconds = (Dice(4) + Dice(4)) * RoundSeconds;
                foreach (var c in Near(caster, ThirtyFeet))
                {
                    effects.Apply(Make("DARKNESS", k.Magical), k.Temporary, c, seconds);
                    effects.Apply(Make("SILENCE", k.Magical), k.Temporary, c, seconds);
                }
                return Outcome.Lost;
            }
            case <= 47:   // reverse gravity, 30 feet, a round
                Tell(caster, "Wild magic: your spell fails, and gravity turns over.");
                foreach (var c in Near(caster, ThirtyFeet))
                    if (!CreatureRules.IsFlying(c)) effects.Apply(Make("KNOCKDOWN", k.Extraordinary), k.Temporary, c, RoundSeconds);
                return Outcome.Lost;
            case <= 51:   // works, but glitterdust flashes round the caster for 1d4 rounds
            {
                Tell(caster, "Wild magic: your spell works, amid a burst of glittering dust.");
                float seconds = Dice(4) * RoundSeconds;
                foreach (var c in Near(caster, TenFeet))
                    if (CreatureRules.RollSave(world, c, NwRules.SaveWill, 10 + level, 0, caster, n => Dice(n) - 1) == CreatureRules.SaveFailed)
                        effects.Apply(Make("BLINDNESS", k.Magical).With(16), k.Temporary, c, seconds);
                return Outcome.Go;
            }
            case <= 59:
                Tell(caster, "Wild magic: nothing happens, and the spell is spent.");
                return Outcome.Lost;
            case <= 71:
                Tell(caster, "Wild magic: nothing happens, but the spell is not spent.");
                return Outcome.Kept;
            case <= 98:
                return Outcome.Go;
            default:      // empowered: maximized (the -2 on saves against it isn't done)
                Tell(caster, "Wild magic surges through your spell!");
                info.MetaMagic |= NwRules.MetaMaximize;
                info.MetaMagicCast |= NwRules.MetaMaximize;
                return Outcome.Go;
        }
    }

    IEnumerable<Creature> Near(Creature caster, float radius) =>
        caster.Area is { } area
            ? area.Objects.OfType<Creature>().Where(c => !c.IsDestroyed && !c.IsDead && Vector3.Distance(c.Position, caster.Position) <= radius).ToList()
            : [];

    uint? Nearest(Creature caster, Vector3 at) =>
        caster.Area?.Objects.OfType<Creature>().Where(c => !c.IsDestroyed && !c.IsDead && Vector3.Distance(c.Position, at) <= FiveFeet * 2)
            .OrderBy(c => Vector3.Distance(c.Position, at)).Select(c => (uint?)c.Id).FirstOrDefault();

    void Tell(Creature c, string text)
    {
        if (c.IsPC) world.Output?.SendMessage(c, text);
    }
}

static class ForkPlaneMagicEffects
{
    /// <summary>Sets the effect's first integer (the blindness code and the like).</summary>
    public static Effect With(this Effect e, int first)
    {
        e.Ints[0] = first;
        return e;
    }
}
