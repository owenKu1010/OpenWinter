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
        ["LevelAdjustment"] = ForkLevelAdjustment.Of,
        ["TemplateLA"] = ForkTemplates.TemplateLA,
        ["TotalLA"] = ForkTemplates.TotalLA,
        ["FlyMode"] = (w, c) => ForkFlight.HasMode(w, c) ? ForkFlight.ModeOn(c) ? 2 : 1 : 0,
        ["TempSpellLikeUses"] = (w, c) => ForkTempSpellLike.Count(w, c),
        ["TempSpellLikeSeconds"] = (w, c) => (int)MathF.Ceiling(ForkTempSpellLike.Remaining(w, c)),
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
        ["SizeChange"] = (_, c) => c.SizeShift - c.Locals.Ints.GetValueOrDefault(Rules.ForkSizeChange.OwnShiftLocal),
        ["OwnSize"] = (_, c) => c.Size - c.SizeShift + c.Locals.Ints.GetValueOrDefault(Rules.ForkSizeChange.OwnShiftLocal),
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
        ["CannotLie"] = (w, c) => Rules.ForkTruthZones.CannotLie(w, c) ? 1 : 0,   // 接口 260
        ["LightPercent"] = (w, c) => Rules.ForkAreaLight.At(w, c),                // 接口 262
        ["LightLevel"] = (w, c) => Rules.ForkLightLevel.Of(w, c),                 // 需求 508: 0 dark, 1 dim, 2 bright
        ["LifeHidden"] = (_, c) => Rules.ForkLifeSigns.Hidden(c) ? 1 : 0,         // 接口 264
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
        ["HasteNoDoubleCast"] = _ => RulesToggles.HasteNoDoubleCast,
        ["Familiars"] = w => FamiliarTables.ForNew(w),
        ["Aging"] = w => w.Pnp(PnpRule.Aging),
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
    /// <summary>The names Rule answers: those above, and every <see cref="PnpRule"/> by its name (whether that part of the tabletop rules is played).</summary>
    public static IEnumerable<string> RuleNames => RuleAnswers.Keys.Concat(Enum.GetNames<PnpRule>()).Distinct(StringComparer.OrdinalIgnoreCase);

    static bool? RuleAnswer(World w, string name)
    {
        if (RuleAnswers.TryGetValue(name, out var ask)) return ask(w);
        // A part of the tabletop rules by its name (request 173): one added to PnpRule later answers with no line here.
        if (name.Length > 0 && !char.IsDigit(name[0]) && name[0] != '-' && Enum.TryParse<PnpRule>(name, true, out var rule) && Enum.IsDefined(rule)) return w.Pnp(rule);
        return null;
    }

    static int Feet(int feet) => feet == int.MaxValue ? -1 : feet;

    static void Answer(NwnxCall n, int? value)
    {
        n.Push(value ?? 0);
        n.Push(value != null ? 1 : 2);
    }

    /// <summary>
    /// CombatManeuver (push the action, the attacker, the target, the bonus, the options; pops what
    /// <see cref="CombatSystem.Maneuver"/> answers): 0 the old engine's ways are in use, 1 done, 2 failed, negative not tried.
    /// </summary>
    [NwnxFunc("OpenWinter", "CombatManeuver")]
    static void CombatManeuver(NwnxCall n)
    {
        string options = n.PopString();
        int bonus = n.PopInt();
        var target = n.PopObject<Creature>();
        var attacker = n.PopObject<Creature>();
        n.Push(n.World.System<CombatSystem>().Maneuver(n.PopString(), attacker, target, bonus, options));
    }

    /// <summary>ProvokeAoO (push the creature; pops how many take an attack of opportunity at it, -1 classic rules).</summary>
    [NwnxFunc("OpenWinter", "ProvokeAoO")]
    static void ProvokeAoO(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<CombatSystem>().ProvokeByScript(c) : -2);

    /// <summary>SkillRankFor (push the creature, the skill, then the purpose; pops the rank for a check made for that purpose, -1 can't use it).</summary>
    [NwnxFunc("OpenWinter", "SkillRankFor")]
    static void SkillRankFor(NwnxCall n)
    {
        string purpose = n.PopString();
        int skill = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? Rules.CreatureRules.SkillRank(n.World, c, skill, purpose) : -1);
    }

    /// <summary>FeatLevel (push the creature, then the feat; pops the levels fork_featlevel.2da counts for it).</summary>
    [NwnxFunc("OpenWinter", "FeatLevel")]
    static void FeatLevel(NwnxCall n)
    {
        int feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkFeatLevels.Level(n.World, c, feat) : 0);
    }

    /// <summary>PanelNotify (push the player's creature, the panel name, then the JSON text): a "panel-reply" to that player (Players.ForkPanelBridge).</summary>
    [NwnxFunc("OpenWinter", "PanelNotify")]
    static void PanelNotify(NwnxCall n)
    {
        string json = n.PopString(), panel = n.PopString();
        if (n.PopObject<Creature>() is { HasPlayer: true } pc) Players.ForkPanelBridge.Reply(n.World, pc, panel, "", json);
    }

    /// <summary>MoonPhase (pops the moon's phase 0 to 7, 0 new, 4 full; see Rules.ForkMoon).</summary>
    [NwnxFunc("OpenWinter", "MoonPhase")]
    static void MoonPhase(NwnxCall n) => n.Push(Rules.ForkMoon.Phase(n.World));

    /// <summary>FullMoon (pops 1 on a full-moon day, else 0).</summary>
    [NwnxFunc("OpenWinter", "FullMoon")]
    static void FullMoon(NwnxCall n) => n.Push(Rules.ForkMoon.IsFull(n.World) ? 1 : 0);

    /// <summary>FullMoonNight (pops 1 during a full-moon night: after dusk until dawn of a full-moon day).</summary>
    [NwnxFunc("OpenWinter", "FullMoonNight")]
    static void FullMoonNight(NwnxCall n) => n.Push(Rules.ForkMoon.IsFullNight(n.World) ? 1 : 0);

    /// <summary>GrappleState (push the creature; pops 0 the old engine's grapple, 1 in none, 2 grappling, 3 pinning someone, 4 pinned).</summary>
    [NwnxFunc("OpenWinter", "GrappleState")]
    static void GrappleState(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<CombatSystem>().GrappleStateOf(c) : 1);

    /// <summary>
    /// GrapplePartner (push the creature, then which, from 0; pops the object): those it grapples with, the one that
    /// pins it or that it pins first; OBJECT_INVALID past the last.
    /// </summary>
    [NwnxFunc("OpenWinter", "GrapplePartner")]
    static void GrapplePartner(NwnxCall n)
    {
        int index = n.PopInt();
        var combat = n.World.System<CombatSystem>();
        Creature? found = null;
        if (n.PopObject<Creature>() is { } c && index >= 0)
        {
            var first = combat.PinnedBy(c) ?? combat.Pinning(c);
            found = combat.GrapplePartners(c).OrderBy(p => p == first ? 0 : 1).Skip(index).FirstOrDefault();
        }
        n.PushObject(found?.Id ?? GameObject.InvalidId);
    }

    /// <summary>
    /// ForceGrapple (push the holder, the target, the grapple modifier, then the options; pops
    /// <see cref="CombatSystem.ForceGrapple"/>'s answer).
    /// </summary>
    [NwnxFunc("OpenWinter", "ForceGrapple")]
    static void ForceGrapple(NwnxCall n)
    {
        string options = n.PopString();
        int bonus = n.PopInt();
        var target = n.PopObject<Creature>();
        var holder = n.PopObject<Creature>();
        n.Push(n.World.System<CombatSystem>().ForceGrapple(holder, target, bonus, options));
    }

    /// <summary>ForceRelease (push the holder or OBJECT_INVALID for anyone, then the one held; pops 1 released, 0 not held).</summary>
    [NwnxFunc("OpenWinter", "ForceRelease")]
    static void ForceRelease(NwnxCall n)
    {
        var held = n.PopObject<Creature>();
        var holder = n.PopObject<Creature>();
        n.Push(held != null && n.World.System<CombatSystem>().ForceRelease(held, holder) ? 1 : 0);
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
        Answer(n, RuleAnswer(n.World, n.PopString()) is { } on ? on ? 1 : 0 : null);

    /// <summary>SystemOn (push a replaced system's code; pops 1 when its new version is played, else 0).</summary>
    [NwnxFunc("OpenWinter", "SystemOn")]
    static void SystemOn(NwnxCall n) => n.Push(Rules.ForkSystems.On(n.World, n.PopString().Trim().ToUpperInvariant()) ? 1 : 0);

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
