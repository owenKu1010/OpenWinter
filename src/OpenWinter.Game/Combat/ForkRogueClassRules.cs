using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Streetfighter, the Thief-Acrobat and the Dungeon Delver (Complete Adventurer; a fork addition): what their class
/// features do in the rules. Their active abilities' scripts come with the modules.
/// </summary>
public static class ForkRogueClassRules
{
    public const int FeatAgile = 27310, FeatSlowFall = 27311, FeatRoll = 27312, FeatAcrobatics = 27313,
        FeatReady = 27314, FeatStreetwise = 27315, FeatTough = 27316,
        FeatDelving = 27317, FeatStone = 27318, FeatMastery = 27319, FeatEvasionUp = 27321;
    /// <summary>The effect a delver's Blindsense puts on for its minutes.</summary>
    public const string BlindsenseTag = "ZH_DelverBlindsense";
    /// <summary>Stand Tough: 0 the blows that would fell or take a quarter of all hit points, 1 every blow, 2 none.</summary>
    public const string ToughLocal = "OW_STAND_TOUGH";
    /// <summary>OW_MASTER_SKILL_&lt;skill&gt; = 1: a skill the delver chose for Skill Mastery (on the creature and its skin item).</summary>
    public const string MasterLocal = "OW_MASTER_SKILL_";
    const int BlindsenseFeet = 30, WallFeet = 5, FeatEvasion = 206, FeatImprovedEvasion = 212;

    static bool Owns(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    // ------------------------------------------------------------------ passive bonuses

    /// <summary>Always Ready: +1 at 1st level, +2 at 3rd, +3 at 5th.</summary>
    public static int InitiativeBonus(World w, Creature c) => DervishRules.Level(w, c, FeatReady) is > 0 and var n ? (n + 1) / 2 : 0;

    /// <summary>Agile Fighting's dodge bonus: +1 at 2nd level, +2 at 4th, one more while fighting defensively.</summary>
    public static int DodgeBonus(World w, Creature c)
    {
        int level = DervishRules.Level(w, c, FeatAgile);
        if (level <= 0 || !DervishRules.Unburdened(w, c, shieldToo: false)) return 0;
        return (level >= 4 ? 2 : 1) + (DervishRules.Defensive(w, c) ? 1 : 0);
    }

    /// <summary>Trap Sense: +1 on Reflex saves against traps, +1 more every three levels. (No trap here makes an attack roll.)</summary>
    public static int TrapSave(World w, Creature c) => DervishRules.Level(w, c, FeatDelving) is > 0 and var n ? (n + 2) / 3 : 0;

    public static int SkillBonus(World w, Creature c, int skill)
    {
        string label = w.Resources.TwoDA("skills").Get(skill, "Label");
        switch (label)
        {
            case "GatherInformation" or "KnowLocal":
                return Owns(w, c, FeatStreetwise) ? 2 : 0;
            case "Search":
                return c.Area?.IsUnderground == true && Owns(w, c, FeatStone) ? 2 : 0;
            case "Survival":
                return c.Area?.IsUnderground == true ? DervishRules.Level(w, c, FeatDelving) : 0;
            default:
                return 0;
        }
    }

    /// <summary>Skill Mastery: the acrobat's four skills, and the ones the delver chose.</summary>
    public static bool TakesTen(World w, Creature c, int skill)
    {
        if (Owns(w, c, FeatAcrobatics) && w.Resources.TwoDA("skills").Get(skill, "Label") is "Balance" or "Climb" or "Jump" or "Tumble") return true;
        string chosen = MasterLocal + skill;
        return Owns(w, c, FeatMastery)
            && (c.Locals.Ints.GetValueOrDefault(chosen) == 1 || HunterOfTheDeadRules.Skin(c)?.Locals.Ints.GetValueOrDefault(chosen) == 1);
    }

    /// <summary>The delver's Evasion turns into Improved Evasion for one who already has Evasion from another class.</summary>
    public static bool EvasionTwice(World w, Creature c)
    {
        if (!c.Feats.Contains(FeatEvasionUp)) return false;
        var sources = w.Resources.TwoDA("fork_classfeat");
        int own = -1;
        for (int i = 0; i < sources.RowCount; i++)
            if (sources.GetInt(i, "Feat", -1) == FeatEvasionUp) own = sources.GetInt(i, "Class", -1);
        foreach (var cls in c.Classes.Select(x => x.Class).Distinct())
        {
            if (cls == own) continue;
            int level = CreatureRules.ClassLevel(c, cls);
            var t = CreatureRules.ClassTable(w, cls, "FeatsTable");
            for (int i = 0; i < t.RowCount; i++)
                if (ProgressionRules.RowApplies(w, t, i) && t.GetInt(i, "FeatIndex", -1) == FeatEvasion && t.GetInt(i, "GrantedOnLevel", -1) is >= 1 and var at && at <= level) return true;
        }
        return false;
    }

    public static IEnumerable<int> BonusFeats(World w, Creature c)
    {
        if (EvasionTwice(w, c)) yield return FeatImprovedEvasion;
    }

    /// <summary>How far a creature's blindsense reaches, in feet (the creature local OW_BLINDSENSE, or the delver's own).</summary>
    public static int Blindsense(World w, Creature c)
    {
        int feet = c.Locals.Ints.GetValueOrDefault(Society.PerceptionSystem.BlindsenseLocal);
        if (feet < BlindsenseFeet && Rules.ForkRelicEffects.Has(w, c, "Blindsense30")) feet = BlindsenseFeet;   // request 651
        foreach (var e in c.Effects)
            if (e.Tag == BlindsenseTag) return Math.Max(feet, BlindsenseFeet + Rules.ForkClassCounts.Blindsense(w, c));   // BLINDSENSE rows reach further (request 251)
        return feet;
    }

    /// <summary>Slow Fall: the feet a fall counts shorter, with a wall within reach.</summary>
    public static int SlowFallFeet(World w, Creature c)
    {
        int level = DervishRules.Level(w, c, FeatSlowFall);
        return (level <= 0 || !NextToWall(w, c) ? 0 : level >= 4 ? 30 : 20) + ForkBonuses.FallReduce(w, c);   // request 451: and what OW_Grant gave
    }

    static bool NextToWall(World w, Creature c)
    {
        if (c.Area is not { } area) return false;
        var from = c.Position + new Vector3(0, 0, 1);
        float reach = WallFeet * CreatureRules.FeetToMeters + 0.5f;
        for (int i = 0; i < 16; i++)
        {
            float angle = i * MathF.PI / 8;
            var to = from + new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0) * reach;
            if (!Society.LineOfSight.Clear(w, area, from, to, 0, 0)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ a blow landing

    /// <summary>
    /// Stand Tough: a Fortitude save against the damage of a blow (not of a spell or a special ability); made, the blow
    /// deals half of it, as nonlethal damage under the tabletop rules. Used before the result is known, so a failed save
    /// spends it too.
    /// </summary>
    public static void StandTough(World w, AttackOutcome o, Creature c)
    {
        var d = o.Damage!;
        int mode = c.Locals.Ints.GetValueOrDefault(ToughLocal);
        if (mode == 2 || c.IsDead || !CreatureRules.HasFeat(w, c, FeatTough)) return;
        var met = d.Defended ? d.ByType
            : HitPoints.Defend(w, c, o.Context.Attacker.Id, d.ByType, d.Power, false, o.Context.Ranged, d.Unresisted, null, consume: false);
        int damage = met.Values.Where(v => v > 0).Sum();
        if (damage <= 0) return;
        if (mode == 0 && damage < HitPoints.Current(c) + CreatureRules.TemporaryHitPoints(c) && damage * 4 < CreatureRules.MaxHitPoints(w, c)) return;
        CreatureRules.AdjustFeatUses(w, c, FeatTough, -1);
        var combat = w.System<CombatSystem>();
        if (combat.SavingThrow(c, NwRules.SaveFort, damage, NwRules.SaveTypeAll, o.Context.Attacker) == 0) return;
        o.Feedback.Add("Stand Tough");
        if (ForkClassRules.Pnp(w))
        {
            foreach (var k in d.ByType.Keys.ToList()) d.ByType[k] = 0;
            foreach (var k in d.Unresisted.Keys.ToList()) d.Unresisted[k] = 0;
            Nonlethal.Add(w, c, damage / 2);
            return;
        }
        foreach (var k in d.ByType.Keys.ToList()) d.ByType[k] /= 2;
        foreach (var k in d.Unresisted.Keys.ToList()) d.Unresisted[k] /= 2;
    }
}
