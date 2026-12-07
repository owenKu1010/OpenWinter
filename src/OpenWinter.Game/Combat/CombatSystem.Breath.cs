using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Breath weapons that grow with Hit Dice (request 426; Draconomicon, the dragonborn's Dragon Aspect "heart"; tabletop rules
/// only). fork_breath.2da, one row for each breath of each feat or race:
/// Label (what scripts call it), Feat (feat the user must have) and Race (racialtypes row; **** any), at least one of the two,
/// Sub (the sub-feat number whose use fires this row; **** or 0 for the feat itself), MinHD (Hit Dice at least), Shape (Line,
/// the default, or Cone), LenPerHD (feet of length for each Hit Die), LenMin (default 5), LenMax (default no limit), Width (feet,
/// a line only, default 5), Arc (degrees, a cone only, default 90), Dice (the base dice, 1d8), DicePer (the dice added for each
/// PerHD Hit Dice, 1d8; PerHD 3 = one more die for every three Hit Dice), DamageTypes (the kinds the user may pick,
/// separated by ;: Acid Cold Electrical Fire Sonic ...; the creature int OW_BREATH_TYPE or the call's argument says which,
/// the first by default), Save (Reflex, the default, Fort, Will), DC (Breath: 10 + half the Hit Dice + Constitution modifier,
/// or the creature's OW_BREATH_DC; Local:NAME; or a number), Cooldown (dice of rounds before it may be used again, 1d4),
/// Action (TurnEconomy number, default standard), Foes (1 = leave the user's friends out; default everyone in the area is
/// hit, as a breath is). A successful save halves the damage (Evasion takes none, Improved Evasion halves a failed save).
/// A creature in a grapple needs its Concentration check (<see cref="GrappleBreath"/>).
/// </summary>
public sealed partial class CombatSystem
{
    public const string BreathTable = "fork_breath", BreathTypeLocal = "OW_BREATH_TYPE", BreathNextLocal = "OW_BREATH_NEXT_";
    /// <summary>Breath's answers: the number it hit (0 or more), or a refusal.</summary>
    public const int BreathNoRow = -1, BreathNotAllowed = -2, BreathClassic = -3, BreathCannot = -4, BreathCooling = -5, BreathGrappled = -6, BreathBadType = -7, BreathTooFewHd = -8, BreathNoAmmo = -9;
    public const string AmmoLocal = "OW_AMMO_";

    static readonly (string Name, int Type, int Save)[] BreathKinds =
    [
        ("Acid", CombatK.DamageAcid, NwRules.SaveTypeAcid), ("Cold", CombatK.DamageCold, NwRules.SaveTypeCold),
        ("Electrical", CombatK.DamageElectrical, NwRules.SaveTypeElectricity), ("Electricity", CombatK.DamageElectrical, NwRules.SaveTypeElectricity),
        ("Fire", CombatK.DamageFire, NwRules.SaveTypeFire), ("Sonic", CombatK.DamageSonic, NwRules.SaveTypeSonic),
        ("Negative", CombatK.DamageNegative, NwRules.SaveTypeNegative), ("Positive", CombatK.DamagePositive, NwRules.SaveTypePositive),
        ("Divine", CombatK.DamageDivine, NwRules.SaveTypeDivine), ("Magical", CombatK.DamageMagical, NwRules.SaveTypeAll),
    ];

    /// <summary>The Hit Dice a breath counts: the creature's levels, or a monster's Hit Dice when they are more.</summary>
    int BreathHitDice(Creature c) => Math.Max(c.TotalLevel, ForkMonsterClass.HitDice(_world, c));

    /// <summary>The damage types a row lists, in order (DAMAGE_TYPE bits). A bare number is a bit.</summary>
    static List<int> BreathTypes(string cell)
    {
        var list = new List<int>();
        foreach (var part in cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int at = Array.FindIndex(BreathKinds, k => string.Equals(k.Name, part, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) list.Add(BreathKinds[at].Type);
            else if (int.TryParse(part, out int bit) && bit > 0) list.Add(bit);
        }
        return list;
    }

    static int BreathSaveType(int damageType)
    {
        foreach (var k in BreathKinds) if (k.Type == damageType) return k.Save;
        return NwRules.SaveTypeAll;
    }

    /// <summary>"1d8" as (1, 8), or null.</summary>
    static (int Count, int Die)? BreathDice(string spec)
    {
        var parts = spec.Trim().ToLowerInvariant().Split('d');
        return parts.Length == 2 && int.TryParse(parts[0], out int n) && int.TryParse(parts[1], out int die) && n >= 0 && die > 0 ? (n, die) : null;
    }

    bool BreathMay(OpenWinter.Aurora.Formats.TwoDA t, int row, Creature c)
    {
        if (t.Get(row, "Local") is { Length: > 0 } own && own != "****") return c.Locals.Ints.GetValueOrDefault(own) != 0;   // request 440: a creature the content marked
        int race = t.GetInt(row, "Race", -1), feat = t.GetInt(row, "Feat", -1);
        if (race < 0 && feat < 0) return false;
        if (feat >= 0 && !CreatureRules.HasFeat(_world, c, feat, ignoreUses: true)) return false;
        return race < 0 || c.Race == race || ForkRaceOverlay.TraitRace(c) == race || c.Locals.Ints.GetValueOrDefault(ForkDragons.KinLocal, -2) == race;
    }

    /// <summary>The fork_breath.2da row of this feat (and sub-feat) that the creature may use, or -1.</summary>
    public int BreathRowOfFeat(Creature c, int feat, int sub = 0)
    {
        var t = _world.Resources.TwoDA(BreathTable);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Feat", -1) == feat && Math.Max(0, t.GetInt(i, "Sub", 0)) == Math.Max(0, sub) && BreathMay(t, i, c)) return i;
        return -1;
    }

    /// <summary>The length in feet the row's breath has for this creature now (0: no such row).</summary>
    public int BreathFeet(Creature c, string label)
    {
        var t = _world.Resources.TwoDA(BreathTable);
        for (int i = 0; i < t.RowCount; i++)
            if (string.Equals(t.Get(i, "Label"), label, StringComparison.OrdinalIgnoreCase)) return BreathLength(t, i, BreathHitDice(c));
        return 0;
    }

    static int BreathLength(OpenWinter.Aurora.Formats.TwoDA t, int row, int hd)
    {
        int len = t.GetInt(row, "LenPerHD", 0) * hd;
        int max = t.GetInt(row, "LenMax", 0);
        if (max > 0) len = Math.Min(len, max);
        return Math.Max(t.GetInt(row, "LenMin", 5), len);
    }

    /// <summary>A feat was used: if it is the feat of a fork_breath.2da row the breath is made towards <paramref name="target"/> and true is returned.</summary>
    public bool BreathByFeat(Creature c, int feat, int sub, uint target)
    {
        if (!ForkClassRules.Pnp(_world) || BreathRowOfFeat(c, feat, sub) is not (>= 0 and var row)) return false;
        string label = _world.Resources.TwoDA(BreathTable).Get(row, "Label");
        string text = Breath(c, label, _world.Get(target)) switch
        {
            BreathCooling => "You can't breathe again yet.",
            BreathCannot => "You can't do that now.",
            BreathGrappled => "You can't breathe while grappled.",
            BreathTooFewHd => "You don't have enough Hit Dice for that.",
            _ => "",
        };
        if (text.Length > 0) ForkManeuvers.Tell(_world, c, text);
        return true;
    }

    /// <summary>
    /// <paramref name="c"/> breathes the fork_breath.2da row <paramref name="label"/> towards <paramref name="toward"/> (default: the way it
    /// faces). <paramref name="damageType"/> is a DAMAGE_TYPE bit from the row's DamageTypes (0: the creature's OW_BREATH_TYPE, else the first).
    /// Returns how many creatures were in the breath, or a negative refusal: -1 no such row, -2 the creature may not use it, -3 classic
    /// rules, -4 dead or can't act, -5 still cooling down, -6 in a grapple and failed the Concentration check, -7 that type isn't listed,
    /// -8 too few Hit Dice.
    /// </summary>
    public int Breath(Creature c, string label, GameObject? toward = null, int damageType = 0, bool free = false)
    {
        if (!ForkClassRules.Pnp(_world)) return BreathClassic;
        if (c.Locals.Ints.GetValueOrDefault(ForkForms.NoBreathLocal) != 0) return BreathCannot;   // request 446: a form without its breath
        var t = _world.Resources.TwoDA(BreathTable);
        int row = -1;
        bool listed = false;
        for (int i = 0; i < t.RowCount && row < 0; i++)
            if (string.Equals(t.Get(i, "Label"), label, StringComparison.OrdinalIgnoreCase)) { listed = true; if (BreathMay(t, i, c)) row = i; }
        if (row < 0) return listed ? BreathNotAllowed : BreathNoRow;
        if (c.Area == null || !free && (HitPoints.IsDead(c) || !CanAttack(c))) return BreathCannot;
        int hd = BreathHitDice(c);
        if (hd < t.GetInt(row, "MinHD", 0)) return BreathTooFewHd;
        bool hurl = string.Equals(t.Get(row, "Shape"), "Hurl", StringComparison.OrdinalIgnoreCase);   // request 469: a rock thrown at a square (the siege golem)
        var types = BreathTypes(t.Get(row, "DamageTypes"));
        if (types.Count == 0) types.Add(t.GetInt(row, "DamageType", hurl ? CombatK.DamageBludgeoning : CombatK.DamageFire));
        if (damageType != 0 && !types.Contains(damageType)) return BreathBadType;
        int type = damageType != 0 ? damageType : c.Locals.Ints.GetValueOrDefault(BreathTypeLocal);
        if (!types.Contains(type)) type = types[0];
        string cool = BreathNextLocal + t.Get(row, "Label").ToLowerInvariant();
        if (!free && (c.Locals.Floats.GetValueOrDefault(cool) > _world.Time || ForkBreathSteal.Blocked(_world, c))) return BreathCooling;
        if (!free && GrappleBreath(c) == 0) return BreathGrappled;

        if (hurl && toward == null) return BreathCannot;
        string ammoKey = AmmoLocal + t.Get(row, "Label").ToLowerInvariant();
        if (hurl && BreathDice(t.Get(row, "Ammo")) is var (an, ad))
        {
            if (!c.Locals.Ints.ContainsKey(ammoKey)) { c.Locals.Ints[ammoKey] = Dice.Roll(an, ad); c.Locals.Touch(ammoKey); }   // as many as it was made with, rolled when it first throws
            if (c.Locals.Ints[ammoKey] <= 0) return BreathNoAmmo;
        }
        float len = BreathLength(t, row, hd) * FeetToMeters;
        bool burst = string.Equals(t.Get(row, "Shape"), "Burst", StringComparison.OrdinalIgnoreCase);   // request 440: all round the user, LenMin feet
        bool cone = burst || string.Equals(t.Get(row, "Shape"), "Cone", StringComparison.OrdinalIgnoreCase);
        float half = Math.Max(1, t.GetInt(row, "Width", 5)) * FeetToMeters / 2;
        double arc = Math.Clamp(burst ? 360 : t.GetInt(row, "Arc", 90), 1, 360) * Math.PI / 180 / 2;
        var spot = new Vector2(c.Position.X, c.Position.Y);
        Vector2? impact = null;
        if (hurl) impact = HurlImpact(c, toward!, t, row, len, hd);
        if (hurl && c.Locals.Ints.ContainsKey(ammoKey)) { c.Locals.Ints[ammoKey]--; c.Locals.Touch(ammoKey); }
        double angle = c.Facing * Math.PI / 180;
        var way = toward != null && toward != c ? new Vector2(toward.Position.X, toward.Position.Y) - spot : Vector2.Zero;
        var dir = way.LengthSquared() > 0.01f ? Vector2.Normalize(way) : new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));

        // the same dice for everyone in it
        int dice = 0, die = 8;
        if (BreathDice(t.Get(row, "Dice")) is var (n0, d0)) (dice, die) = (n0, d0);
        if (BreathDice(t.Get(row, "BigDice")) is var (nb, db) && hd >= t.GetInt(row, "BigHD", int.MaxValue)) (dice, die) = (nb, db);   // 469: the siege golem of 31 Hit Dice or more throws 6d8
        if (BreathDice(t.Get(row, "DicePer")) is var (n1, d1) && t.GetInt(row, "PerHD", 0) is > 0 and var per)
        {
            if (t.Get(row, "Dice").Length == 0 || BreathDice(t.Get(row, "Dice")) == null) die = d1;
            dice += n1 * (hd / per);
        }
        int damage = dice > 0 ? Dice.Roll(dice, die) : 0;
        damage = OpenWinter.Game.Rules.ForkEnergyDice.Breath(_world, c, type, damage, dice, die);   // request 762
        if (hurl && t.GetInt(row, "StrMod", 0) != 0) damage += CreatureRules.AbilityModifier(_world, c, NwRules.AbilityStr);   // "6d6 + the Strength modifier"
        int dc = SpecialDc(c, t.Get(row, "DC"));
        int save = t.Get(row, "Save").ToLowerInvariant() switch { "fort" or "fortitude" => NwRules.SaveFort, "will" => NwRules.SaveWill, _ => NwRules.SaveReflex };
        int saveType = BreathSaveType(type);
        bool foesOnly = t.GetInt(row, "Foes", 0) != 0;
        if (!free) TurnEconomy.Note(_world, c, t.GetInt(row, "Action", TurnEconomy.Standard));
        if (!free && (BreathDice(t.Get(row, "Cooldown")) is var (cn, cd) && cn > 0 || int.TryParse(t.Get(row, "Cooldown"), out cn) && cn > 0 && (cd = 1) > 0))   // "1d4", or a plain number of rounds (request 468 area)
        {
            c.Locals.Floats[cool] = (float)(_world.Time + (Dice.Roll(cn, cd) + t.GetInt(row, "CooldownPlus", 0)) * RoundSeconds);
            c.Locals.Touch(cool);
        }
        if (hurl && !free && t.GetInt(row, "Reload", 0) is > 0 and var moves)   // 469: loading takes this many move actions (3 seconds each): the golem does nothing else meanwhile, and what it does after slows its next throw
        {
            float secs = moves * RoundSeconds / 2;
            c.Locals.Floats[cool] = (float)(_world.Time + secs); c.Locals.Touch(cool);
            c.Actions.Insert(Math.Min(1, c.Actions.Count), new WaitAction { Remaining = secs });
        }
        int hit = 0;
        foreach (var o in c.Area.Objects.ToArray())
        {
            if (o is not Creature foe || foe == c || HitPoints.IsDead(foe) || foe.Area != c.Area) continue;
            bool friend = _world.Factions.IsFriendOf(c, foe);
            if (foesOnly && friend) continue;
            if (impact is { } hit2)
            {
                if (Vector2.Distance(new Vector2(foe.Position.X, foe.Position.Y), hit2) > half + 0.3f) continue;   // only the square it lands on
            }
            var rel = new Vector2(foe.Position.X, foe.Position.Y) - spot;
            float along = Vector2.Dot(rel, dir);
            if (impact == null && !burst && (along < -0.3f || along > len + 0.3f)) continue;
            if (impact == null && (cone ? rel.Length() > len + 0.3f || rel.LengthSquared() > 0.01f && Math.Acos(Math.Clamp(along / rel.Length(), -1f, 1f)) > arc
                     : Math.Abs(dir.X * rel.Y - dir.Y * rel.X) > half + 0.3f)) continue;
            if (!friend) BeginHostility(c, foe);
            int result = SavingThrow(foe, save, dc, saveType, c);
            int dealt = result == 2 ? 0 : BreathAdjusted(foe, damage, result != 0);
            if (dealt > 0) HitPoints.Damage(_world, foe, c.Id, new Dictionary<int, int> { [type] = dealt }, 0, combat: true);
            TellBoth(c, foe, $"Breath: {dealt} damage{(result == 1 ? " (saved)" : "")}.");
            BreathThen(c, foe, t, row, dc, result);
            hit++;
        }
        if (impact is { } square)
            foreach (var o in c.Area.Objects.ToArray())   // 469: "all creatures and objects in the target square": the objects take it all, there is no saving throw for them
                if ((o is Placeable { Static: false } || o is Door) && !o.Plot && !o.IsDestroyed && Vector2.Distance(new Vector2(o.Position.X, o.Position.Y), square) <= half + 0.3f && damage > 0)
                    HitPoints.Damage(_world, o, c.Id, damage, type);
        BreathGround(c, t, row, spot, dir, len, burst, dc);
        return hit;
    }

    public const string HurlTarget = "OW_HURL_TARGET_", HurlMisses = "OW_HURL_MISSES_", HurlHit = "OW_HURL_HIT_";

    /// <summary>
    /// A Hurl row (request 469: the siege golem's rock; tabletop rules, DMG "Catapult, Heavy" and table 3-26): where the rock lands. The operator's check is d20 + base attack bonus +
    /// Intelligence modifier (none for a mindless creature) + the table's modifiers (the target square out of sight −6; after a miss +2 for each earlier miss up to +10 when it can see where the
    /// nearest one fell, +1 for each up to +5 when only a spotter can) and the range penalty (−2 for each increment past the first, "as usual") against AimDC (15). Once on the square it
    /// lands there every time until the creature aims at another target. A miss falls 3 squares (15 feet) for each range increment the target is away, in a direction rolled on d8 (1 back
    /// towards the thrower, then clockwise). LenMin is the range increment in feet; farther than ten of them is out of reach.
    /// </summary>
    Vector2 HurlImpact(Creature c, GameObject target, OpenWinter.Aurora.Formats.TwoDA t, int row, float incrementMeters, int hd)
    {
        var from = new Vector2(c.Position.X, c.Position.Y);
        var to = new Vector2(target.Position.X, target.Position.Y);
        string label = t.Get(row, "Label").ToLowerInvariant();
        var ints = c.Locals.Ints;
        if (ints.GetValueOrDefault(HurlTarget + label) != (int)target.Id)
        {
            ints[HurlTarget + label] = (int)target.Id; ints[HurlMisses + label] = 0; ints[HurlHit + label] = 0;   // aiming at another: it starts over
            c.Locals.Touch(HurlTarget + label); c.Locals.Touch(HurlMisses + label); c.Locals.Touch(HurlHit + label);
        }
        if (ints[HurlHit + label] != 0) return to;
        float away = Vector2.Distance(from, to);
        int increments = incrementMeters > 0 ? Math.Max(0, (int)Math.Ceiling(away / incrementMeters) - 1) : 0;
        int dc = t.GetInt(row, "AimDC", 15);
        int misses = ints[HurlMisses + label];
        int mod = CreatureRules.BaseAttackBonus(_world, c) - 2 * increments;
        if (CreatureRules.AbilityScore(_world, c, NwRules.AbilityInt) > 0) mod += CreatureRules.AbilityModifier(_world, c, NwRules.AbilityInt);
        bool sees = CombatVision.CanSee(_world, c, target);
        if (!sees) mod -= 6;
        if (misses > 0)
        {
            if (sees) mod += Math.Min(10, 2 * misses);
            else if (c.Area!.Objects.OfType<Creature>().Any(s => s != c && !HitPoints.IsDead(s) && _world.Factions.IsFriendOf(c, s) && CombatVision.CanSee(_world, s, target))) mod += Math.Min(5, misses);   // a spotter points
        }
        if (Dice.Roll(20) + mod >= dc) { ints[HurlHit + label] = 1; ints[HurlMisses + label] = 0; c.Locals.Touch(HurlHit + label); c.Locals.Touch(HurlMisses + label); return to; }
        ints[HurlMisses + label] = misses + 1; c.Locals.Touch(HurlMisses + label);
        int way = Dice.Roll(8);
        double back = Math.Atan2(from.Y - to.Y, from.X - to.X) - (way - 1) * Math.PI / 4;   // clockwise from "back"
        float off = 15 * FeetToMeters * (increments + 1);
        return to + new Vector2((float)Math.Cos(back), (float)Math.Sin(back)) * off;
    }

    /// <summary>
    /// Request 440, optional columns Ground (a vfx_persistent.2da row or its LABEL), GroundSpell (the spell whose scripts and save the area borrows) and GroundMinutes: the
    /// breath leaves an area of effect on the ground in the middle of where it went (the mud golem's grease: the Grease spell's own area, an hour).
    /// </summary>
    void BreathGround(Creature c, OpenWinter.Aurora.Formats.TwoDA t, int row, Vector2 spot, Vector2 dir, float len, bool burst, int dc)
    {
        string ground = t.Get(row, "Ground");
        if (ground.Length == 0 || ground == "****" || c.Area == null) return;
        var table = _world.Resources.TwoDA("vfx_persistent");
        int aoeRow = int.TryParse(ground, out int n) ? n : -1;
        for (int r = 0; aoeRow < 0 && r < table.RowCount; r++) if (table.Get(r, "LABEL").Equals(ground, StringComparison.OrdinalIgnoreCase)) aoeRow = r;
        if (aoeRow < 0) return;
        var k = EffectConstants.Of(_world);
        var e = new Effect { Type = k["EFFECT_TYPE_AREA_OF_EFFECT"], SubType = k.Supernatural, Creator = c.Id, SpellId = t.GetInt(row, "GroundSpell", -1), CasterLevel = Math.Max(1, c.TotalLevel) };
        e.Ints[0] = aoeRow;
        var middle = burst ? spot : spot + dir * (len / 2);
        float minutes = t.GetInt(row, "GroundMinutes", 60);
        _world.System<EffectSystem>().CreateAreaOfEffect(e, c.Area, new Vector3(middle.X, middle.Y, c.Position.Z), c.Facing, null, _world.Time + minutes * 60);
    }

    /// <summary>
    /// Request 440, optional columns of a row: ThenSave (Fort, Will, Reflex), ThenDC (a number, or "Con" and the like: the target's own score in that
    /// ability; empty: the breath's DC), ThenAbility (Str ... Cha) and ThenDamage (a number or dice): a creature in the breath that fails that save
    /// takes that ability damage (the alchemical golem's fumes).
    /// </summary>
    void BreathThen(Creature c, Creature foe, OpenWinter.Aurora.Formats.TwoDA t, int row, int breathDc, int result)
    {
        if (string.Equals(t.Get(row, "ThenEffect"), "Petrify", StringComparison.OrdinalIgnoreCase))   // the breath's own save (result 0: failed) turns the body to stone
        {
            if (result != 0 || HitPoints.IsDead(foe)) return;
            var pk = EffectConstants.Of(_world);
            _world.System<EffectSystem>().Apply(new Effect { Type = pk["EFFECT_TYPE_PETRIFY"], SubType = pk.Supernatural, Creator = c.Id, SpellId = -1 }, pk.Permanent, foe, 0);
            TellBoth(c, foe, "Breath: turned to stone.");
            return;
        }
        string save = t.Get(row, "ThenSave"), ability = t.Get(row, "ThenAbility"), effect = t.Get(row, "ThenEffect");
        bool blind = string.Equals(effect, "Blind", StringComparison.OrdinalIgnoreCase);
        if (save.Length == 0 || save == "****" || !blind && (ability.Length == 0 || ability == "****") || HitPoints.IsDead(foe)) return;
        int which = Array.FindIndex(["Str", "Dex", "Con", "Int", "Wis", "Cha"], a => a.Equals(ability, StringComparison.OrdinalIgnoreCase));
        if (which < 0 && !blind) return;
        string dcText = t.Get(row, "ThenDC");
        int dc = int.TryParse(dcText, out int fixedDc) ? fixedDc
            : Array.FindIndex(["Str", "Dex", "Con", "Int", "Wis", "Cha"], a => a.Equals(dcText, StringComparison.OrdinalIgnoreCase)) is >= 0 and var own ? foe.Abilities[own] : breathDc;
        int kind = save.ToLowerInvariant() switch { "fort" or "fortitude" => NwRules.SaveFort, "will" => NwRules.SaveWill, _ => NwRules.SaveReflex };
        if (SavingThrow(foe, kind, dc, NwRules.SaveTypePoison, c) != 0) return;
        string amountText = t.Get(row, "ThenDamage");
        int amount = BreathDice(amountText) is var (n, die) ? Dice.Roll(n, die) : int.TryParse(amountText, out int flat) ? flat : 0;
        if (amount <= 0) return;
        var k = EffectConstants.Of(_world);
        if (blind)
        {
            _world.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_BLINDNESS"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1 }, k.Temporary, foe, amount * RoundSeconds);
            TellBoth(c, foe, $"Breath: blind for {amount} rounds.");
            return;
        }
        var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1 };
        e.Ints[0] = which; e.Ints[1] = amount; e.Ints[2] = 1;
        _world.System<EffectSystem>().Apply(e, k.Permanent, foe, 0);
        TellBoth(c, foe, $"Breath: {amount} {ability} damage.");
    }

    /// <summary>What a creature takes of a breath: half on a save, none with Evasion, half with Improved Evasion on a failed save.</summary>
    int BreathAdjusted(Creature foe, int damage, bool saved)
    {
        const int FeatEvasion = 206, FeatImprovedEvasion = 212;
        if (CreatureRules.HasFeat(_world, foe, FeatImprovedEvasion, ignoreUses: true)) return saved ? 0 : damage / 2;
        if (CreatureRules.HasFeat(_world, foe, FeatEvasion, ignoreUses: true)) return saved ? 0 : damage;
        return saved ? damage / 2 : damage;
    }
}
