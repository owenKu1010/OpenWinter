using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>
/// Questions answered by name. Any number may be the answer, 0 too, so two values come back: first the status (1 answered,
/// 2 no such name or not a creature, 0 an engine without the function), then the answer (0 unless the status is 1).
/// New names need no new function: a script that gets 2 falls back as it does for 0.
/// </summary>
public static partial class OpenWinterPlugin
{
    /// <summary>What CreatureInfo answers; names are matched without case. -1 feet = any distance (classic rules).</summary>
    static readonly Dictionary<string, Func<World, Creature, int>> CreatureAnswers = new(StringComparer.OrdinalIgnoreCase)
    {
        // class levels only: no ability, feats or effects
        ["BaseFortitude"] = (w, c) => CreatureRules.BaseSave(w, c, NwRules.SaveFort),
        ["BaseReflex"] = (w, c) => CreatureRules.BaseSave(w, c, NwRules.SaveReflex),
        ["BaseWill"] = (w, c) => CreatureRules.BaseSave(w, c, NwRules.SaveWill),
        ["LandSpeed"] = (w, c) => w.System<SkillSystem>().PnpRules ? CreatureRules.LandSpeedFeet(w, c) : (int)CreatureRules.HumanSpeedFeet,
        ["SwimSpeed"] = CreatureRules.SwimSpeed,
        ["BurrowSpeed"] = (_, c) => Math.Max(0, c.Locals.Ints.GetValueOrDefault(CreatureRules.BurrowSpeedLocal)),
        ["Darkvision"] = (w, c) => Feet(CreatureRules.DarkvisionFeetOf(w, c)),
        ["Blindsight"] = (w, c) => Feet(CreatureRules.BlindsightFeet(w, c)),
        ["FlySpeed"] = (w, c) => ForkFlight.HasWings(w, c) ? ForkFlight.SpeedFeet(w, c) : 0,
        ["FlyManeuver"] = (w, c) => ForkFlight.HasWings(w, c) ? ForkFlight.Maneuver(w, c) : 0,
        ["FlyHover"] = (w, c) => ForkFlight.HasWings(w, c) && ForkFlight.CanHover(w, c) ? 1 : 0,
        ["LightFeet"] = (_, c) => ForkLight.Feet(c),
        ["NoHands"] = (w, c) => ForkNoHands.Has(w, c) ? 1 : 0,
        ["FlyHeight"] = (_, c) => (int)MathF.Round(CreatureRules.FlyHeight(c) * 10),
        ["Swimming"] = (w, c) => CreatureRules.IsSwimming(w, c) ? 1 : 0,
        ["Burrowing"] = (_, c) => CreatureRules.IsBurrowing(c) ? 1 : 0,
        ["SpiderClimb"] = (_, c) => CreatureRules.IsClimber(c) ? 1 : 0,
        ["ClimbSpeed"] = CreatureRules.ClimbSpeed,
        ["Climbing"] = (w, c) => CreatureRules.IsClimbing(w, c) ? 1 : 0,
        ["Reach"] = CreatureRules.ReachFeet,
        ["LowLight"] = CreatureRules.LowLightScale,
        ["ColdProtection"] = (w, c) => CreatureRules.NaturalProtection(w, c, cold: true),
        ["HeatProtection"] = (w, c) => CreatureRules.NaturalProtection(w, c, cold: false),
        ["NeedsBreath"] = (w, c) => CreatureRules.NeedsBreath(w, c) ? 1 : 0,
        ["SeesEthereal"] = (w, c) => CreatureRules.SeesEthereal(w, c) ? 1 : 0,
        ["CreatureType"] = (w, c) => Array.IndexOf(CreatureRules.TypeNames, CreatureRules.CreatureType(w, c)),
        ["Humanoid"] = (w, c) => CreatureRules.IsHumanoid(w, c) ? 1 : 0,
        ["TypeRace"] = (w, c) => ForkCreatureType.Of(w, c),
        ["SizeChange"] = (_, c) => c.SizeShift,
        ["OwnSize"] = (_, c) => c.Size - c.SizeShift,
        ["RaceOverlay"] = (_, c) => ForkRaceOverlay.Of(c),
        ["HitDice"] = ForkMonsterClass.HitDice,
        ["CharacterLevel"] = (_, c) => c.TotalLevel,
        ["MonsterClass"] = (w, c) => ForkMonsterClass.Of(w, c).Class,
        ["MonsterClassLevel"] = (w, c) => ForkMonsterClass.Of(w, c).Level,
        ["Nondetection"] = ForkNondetection.Difficulty,
        ["Endurance"] = CreatureRules.EnduranceBonus,
        ["LanguageClassSkill"] = (w, c) => Progression.ForkLanguages.ClassSkill(w, c) ? 1 : 0,
        ["LanguagesKnown"] = (w, c) => Progression.ForkLanguages.Known(w, c),
        ["LanguageSpeaking"] = (w, c) => Progression.ForkLanguages.Speaking(w, c),
        ["Literate"] = (w, c) => Progression.ForkLanguages.Literate(w, c) ? 1 : 0,
        ["LiedThisRound"] = (w, c) => Rules.ForkLies.Lied(w, c) ? 1 : 0,
        ["Desiccation"] = (w, c) => Rules.ForkDesiccation.Of(w, c),
        ["LanguageCount"] = (w, _) => Math.Min(w.Resources.TwoDA("fork_language").RowCount, Progression.ForkLanguages.MaxLanguages),
        ["BreathesWater"] = (w, c) => CreatureRules.BreathesWater(w, c) ? 1 : 0,
        ["Nonlethal"] = (_, c) => Nonlethal.Of(c),
    };

    /// <summary>What Rule answers: the module's rules, and the options RulesToggles holds.</summary>
    static readonly Dictionary<string, Func<World, bool>> RuleAnswers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Classic"] = w => !w.System<SkillSystem>().PnpRules,
        ["Rules30"] = ForkEdition.Is30,
        ["TurnActions"] = _ => RulesToggles.PnpTurnRules,
        ["ArmorBonus"] = _ => RulesToggles.PnpArmorBonus,
        ["PowerAttack"] = _ => RulesToggles.PnpPowerAttack,
        ["Expertise"] = _ => RulesToggles.PnpExpertise,
        ["CritNoStack"] = _ => RulesToggles.PnpCritNoStack,
        ["Familiars"] = w => FamiliarTables.ForNew(w),
        ["LooseManeuverRecovery"] = _ => RulesToggles.LooseManeuverRecovery,
    };

    /// <summary>What CastInfo answers about a spell that took effect.</summary>
    static readonly Dictionary<string, Func<ForkCasts.Cast, int>> CastAnswers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Spell"] = c => c.Spell,
        ["CasterLevel"] = c => c.CasterLevel,
        ["SpellLevel"] = c => c.SpellLevel,
        ["Class"] = c => c.Class,
        ["MetaMagic"] = c => c.MetaMagic,
        ["BaseDC"] = c => c.BaseDC,
        ["FromItem"] = c => c.FromItem ? 1 : 0,
        ["Feat"] = c => c.Feat,
        ["Spontaneous"] = c => c.Spontaneous ? 1 : 0,
        ["DomainLevel"] = c => c.DomainLevel,
        ["PowerPoints"] = c => c.PowerPoints,
    };

    /// <summary>The names the functions answer (for the register's test).</summary>
    public static IEnumerable<string> CastInfoNames => CastAnswers.Keys;
    public static IEnumerable<string> CreatureInfoNames => CreatureAnswers.Keys;
    public static IEnumerable<string> RuleNames => RuleAnswers.Keys;

    static int Feet(int feet) => feet == int.MaxValue ? -1 : feet;

    static void Answer(NwnxCall n, int? value)
    {
        n.Push(value ?? 0);
        n.Push(value != null ? 1 : 2);
    }

    /// <summary>CreatureInfo (push the creature, then the name; pops the status, then the number).</summary>
    [NwnxFunc("OpenWinter", "CreatureInfo")]
    static void CreatureInfo(NwnxCall n)
    {
        string name = n.PopString();
        var c = n.PopObject<Creature>();
        Answer(n, c != null && CreatureAnswers.TryGetValue(name, out var ask) ? ask(n.World, c) : null);
    }

    /// <summary>Rule (push the name; pops the status, then 1 on or 0 off).</summary>
    [NwnxFunc("OpenWinter", "Rule")]
    static void Rule(NwnxCall n) =>
        Answer(n, RuleAnswers.TryGetValue(n.PopString(), out var ask) ? ask(n.World) ? 1 : 0 : null);

    /// <summary>CurrentCast (pops the number of the spell whose impact script or area of effect is running, -1 none).</summary>
    [NwnxFunc("OpenWinter", "CurrentCast")]
    static void CurrentCast(NwnxCall n) =>
        n.Push(n.World.System<ForkCasts>().Current(n.World.Get(n.Thread.Self), n.Host.CurrentEvent) is > 0 and var id ? id : -1);

    /// <summary>CastInfo (push the cast's number, then the name; pops the status, then the number asked for).</summary>
    [NwnxFunc("OpenWinter", "CastInfo")]
    static void CastInfo(NwnxCall n)
    {
        string name = n.PopString();
        var cast = n.World.System<ForkCasts>().Find(n.PopInt());
        Answer(n, cast != null && CastAnswers.TryGetValue(name, out var ask) ? ask(cast) : null);
    }

    /// <summary>
    /// CastDC (push the cast's number, then the target; pops the status, then the save DC for that target). The engine has
    /// no target's own part in a DC yet, so it is the BaseDC; it is asked by target so that scripts needn't change.
    /// </summary>
    [NwnxFunc("OpenWinter", "CastDC")]
    static void CastDC(NwnxCall n)
    {
        n.PopObject<GameObject>();
        Answer(n, n.World.System<ForkCasts>().Find(n.PopInt())?.BaseDC);
    }

    /// <summary>
    /// Grant (push the creature, the source, what it is to, the bonus type, the value, how long; pops a
    /// <see cref="ForkBonuses.Result"/>): 1 done, 2 not a creature or classic rules, negative a bad argument.
    /// </summary>
    [NwnxFunc("OpenWinter", "Grant")]
    static void Grant(NwnxCall n)
    {
        string lasts = n.PopString();
        int value = n.PopInt();
        string type = n.PopString(), item = n.PopString(), source = n.PopString();
        n.Push((int)(n.PopObject<Creature>() is { } c
            ? ForkBonuses.Grant(n.World, c, source, item, type, value, lasts) : ForkBonuses.Result.NotApplicable));
    }

    /// <summary>Revoke (push the creature, then the source, or "name/" for all that begin so; pops 1 taken back, 2 there was none).</summary>
    [NwnxFunc("OpenWinter", "Revoke")]
    static void Revoke(NwnxCall n)
    {
        string source = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && ForkBonuses.Revoke(n.World, c, source) ? 1 : 2);
    }

    /// <summary>Granted (push the creature, then what to; pops the status, then what the bonuses come to).</summary>
    [NwnxFunc("OpenWinter", "Granted")]
    static void Granted(NwnxCall n)
    {
        string item = n.PopString();
        Answer(n, n.PopObject<Creature>() is { } c ? ForkBonuses.Total(n.World, c, item) : null);
    }
}
