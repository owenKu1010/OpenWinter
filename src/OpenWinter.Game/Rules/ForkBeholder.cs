using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The eye tyrant's eyes (a fork addition; MM 3.5 p.26 beholder, Lords of Madness p.42 beholder mage). Both rule sets.
/// <para>
/// <b>Eye rays</b>: fork_eyeray.2da lists a race's rays (Race, Ray 0-9, Spell, Save, DCAbility, CL, Name, and optionally
/// Feet (150), Touch (1 = a ranged touch attack first; the default) and DC (a fixed difficulty)). Each small eye fires
/// once a round as a free action (<see cref="Fire"/>), at most three eyes into one quarter (front, left, back, right, above and below
/// where the creature faced when the round's first eye was used). The ray runs the spell's impact script at the row's
/// caster level (the creature's hit dice when blank) and a save difficulty of 10 + half its hit dice + the ability's
/// modifier (Charisma when blank). A ray is a supernatural ability: it fails where magic does (<see cref="NullField"/>),
/// the creature's own antimagic cone included.
/// </para>
/// <para>
/// <b>Spell stalks</b>: an eye given up for spellcasting is marked on the creature (OW_STALK_&lt;ray&gt;, saved with it) and
/// its ray is gone. A class with classes.2da ForkStalkCast 1 casts its spells through the stalks: a free action that
/// still draws attacks of opportunity, one spell of each spell level a round (one stalk casts one level's spells), and
/// the three-to-a-quarter limit shared with the rays. A spell with a verbal part is sung: OW_STALK_SANG is set for the
/// round and the creature neither bites nor speaks in it.
/// </para>
/// <para>
/// <b>The central eye</b>: racialtypes.2da ForkNullCone (1 magic, 2 psionics, 3 both) and ForkNullConeFeet (150): the
/// eye's antimagic cone (<see cref="NullField.SetCone"/>), opened or shut once a round as a free action
/// (<see cref="CentralEye"/>). A class with classes.2da ForkNoCentralEye 1 (or the local OW_NO_CENTRAL_EYE) has given
/// the eye up for good.
/// </para>
/// <para>
/// <b>Arcane hands</b>: a class with classes.2da ForkArcaneHands 1 handles wands, staffs, rods and what else
/// fork_handitem.2da (BaseItem) lists without hands, with a Strength equal to its levels in such classes
/// (<see cref="HandsMayUse"/>, <see cref="HandStrength"/>); unarmed blows use that Strength.
/// </para>
/// </summary>
public static class ForkBeholder
{
    public const string RayTable = "fork_eyeray", HandTable = "fork_handitem";
    public const string StalkLocal = "OW_STALK_", NoEyeLocal = "OW_NO_CENTRAL_EYE";
    public const string RoundAt = "OW_EYE_ROUND", RoundFacing = "OW_EYE_FACING", UsedLocal = "OW_EYE_USED", ArcsLocal = "OW_EYE_ARCS",
        CastLocal = "OW_STALK_CAST", SangLocal = "OW_STALK_SANG", ToggledLocal = "OW_EYE_TOGGLED";
    public const string RayEvent = "OW_ON_EYE_RAY";
    public const int MaxRays = 10, PerArc = 3;
    const float MetresPerFoot = 0.3048f;

    // Results of Fire and CentralEye.
    public const int Done = 1, Missed = 2, NoSuch = 0, IsStalkNow = -1, UsedThisRound = -2, ArcFull = -3, Suppressed = -4,
        OutOfRange = -5, CannotAct = -6, StalksOwedFirst = -7, Skipped = -8;

    static OpenWinter.Aurora.Formats.TwoDA Classes(World w) => w.Resources.TwoDA("classes");

    // ---- the round ----

    static readonly string[] RoundLocals = [UsedLocal, ArcsLocal, CastLocal, SangLocal, ToggledLocal];

    /// <summary>A new round: every eye and stalk is free again (<see cref="TurnEconomy.NewRound"/>).</summary>
    public static void NewRound(Creature c)
    {
        if (!c.Locals.Floats.Remove(RoundAt)) return;
        c.Locals.Floats.Remove(RoundFacing);
        foreach (string l in RoundLocals) c.Locals.Ints.Remove(l);
    }

    /// <summary>Outside a fight there are no rounds: six seconds after the first eye was used the round is over.</summary>
    static void Expire(World w, Creature c)
    {
        if (!c.Locals.Floats.TryGetValue(RoundAt, out float at)) return;
        double since = w.Time - at;
        if (since < 0 || !c.InCombat && since >= CombatSystem.RoundSeconds) NewRound(c);
    }

    static void Begin(World w, Creature c)
    {
        Expire(w, c);
        if (c.Locals.Floats.ContainsKey(RoundAt)) return;
        c.Locals.Floats[RoundAt] = (float)w.Time;
        c.Locals.Floats[RoundFacing] = c.Facing;
    }

    /// <summary>
    /// The arc a point lies in, by where the creature faced as the round's first eye was used: 0 front, 1 left, 2 back, 3 right, and 4 above and 5 below it when the point is
    /// more than 45 degrees up or down (the eyes look in every direction, not only round it; MM 3.5); -1 for itself.
    /// </summary>
    public static int ArcOf(Creature c, Vector3 point)
    {
        float dx = point.X - c.Position.X, dy = point.Y - c.Position.Y, dz = point.Z - c.Position.Z;
        float flat = MathF.Sqrt(dx * dx + dy * dy);
        if (MathF.Abs(dz) > flat && MathF.Abs(dz) > 0.1f) return dz > 0 ? 4 : 5;
        if (dx * dx + dy * dy < 0.01f) return -1;
        float facing = c.Locals.Floats.TryGetValue(RoundFacing, out float f) ? f : c.Facing;
        float a = MathF.Atan2(dy, dx) - facing;
        a = MathF.IEEERemainder(a, MathF.Tau);
        float quarter = MathF.PI / 4;
        return MathF.Abs(a) <= quarter ? 0 : MathF.Abs(a) >= 3 * quarter ? 2 : a > 0 ? 1 : 3;
    }

    static int ArcCount(Creature c, int arc) => arc < 0 ? 0 : (c.Locals.Ints.GetValueOrDefault(ArcsLocal) >> (arc * 4)) & 15;

    static void ArcAdd(Creature c, int arc)
    {
        if (arc >= 0) c.Locals.Ints[ArcsLocal] = c.Locals.Ints.GetValueOrDefault(ArcsLocal) + (1 << (arc * 4));
    }

    /// <summary>How many eyes (rays and spell stalks together) have borne on an arc (0–5, see ArcOf) this round.</summary>
    public static int ArcUsed(World w, Creature c, int arc) { Expire(w, c); return ArcCount(c, arc); }

    // ---- stalks ----

    public static bool IsStalk(Creature c, int ray) => ray is >= 0 and < MaxRays && c.Locals.Ints.GetValueOrDefault(StalkLocal + ray) != 0;

    /// <summary>Marks an eye as a spell stalk (its ray is lost) or gives it back.</summary>
    public static bool SetStalk(Creature c, int ray, bool on)
    {
        if (ray is < 0 or >= MaxRays) return false;
        if (on) c.Locals.Ints[StalkLocal + ray] = 1; else c.Locals.Ints.Remove(StalkLocal + ray);
        c.Locals.Touch(StalkLocal + ray);
        return true;
    }

    public static int StalkCount(Creature c) => Enumerable.Range(0, MaxRays).Count(r => IsStalk(c, r));

    /// <summary>classes.2da ForkStalkCast 1: the class casts through spell stalks.</summary>
    public static bool StalkClass(World w, int cls) => cls >= 0 && Classes(w).GetInt(cls, "ForkStalkCast") == 1;

    /// <summary>The stalks the creature's stalk-casting classes need: one for each spell level they cast (0 too).</summary>
    public static int StalksNeeded(World w, Creature c) => Math.Min(MaxRays, c.Classes.Where(k => k.Level > 0 && StalkClass(w, k.Class))
        .Sum(k => Progression.ProgressionRules.MaxSpellLevel(w, k.Class, CreatureRules.CasterLevel(w, c, k.Class)) + 1));

    /// <summary>Eyes still to be given up: a creature with rays that casts through stalks owes one for each spell level.</summary>
    public static int StalksOwed(World w, Creature c) =>
        Rays(w, c).Count == 0 ? 0 : Math.Max(0, StalksNeeded(w, c) - StalkCount(c));

    /// <summary>Why a stalk can't cast a spell of this level at this point now, or null.</summary>
    public static string? StalkRefusal(World w, Creature c, int spellLevel, Vector3 aim)
    {
        Expire(w, c);
        if (spellLevel is >= 0 and < 32 && (c.Locals.Ints.GetValueOrDefault(CastLocal) & (1 << spellLevel)) != 0)
            return "The spell stalk of that spell level has already cast a spell this round.";
        if (ArcCount(c, ArcOf(c, aim)) >= PerArc) return "Three eyestalks already bear in that direction this round.";
        return null;
    }

    /// <summary>A stalk cast a spell: its level and its quarter are used for the round; a sung spell stops the mouth.</summary>
    public static void NoteStalkCast(World w, Creature c, int spellLevel, Vector3 aim, bool sung)
    {
        Begin(w, c);
        if (spellLevel is >= 0 and < 32) c.Locals.Ints[CastLocal] = c.Locals.Ints.GetValueOrDefault(CastLocal) | (1 << spellLevel);
        ArcAdd(c, ArcOf(c, aim));
        if (sung) c.Locals.Ints[SangLocal] = 1;
    }

    /// <summary>Request 182: a creature that sang a spell this round can't speak aloud (talk, whisper, shout); tabletop rules only.</summary>
    public static bool Silenced(World w, GameObject speaker, int volume) =>
        volume is 0 or 1 or 2 && speaker is Creature c && Combat.ForkClassRules.Pnp(w) && Sang(w, c);

    /// <summary>The creature sang a spell this round: it can't bite or speak.</summary>
    public static bool Sang(World w, Creature c)
    {
        if (!c.Locals.Ints.ContainsKey(SangLocal)) return false;
        Expire(w, c);
        return c.Locals.Ints.GetValueOrDefault(SangLocal) != 0;
    }

    // ---- rays ----

    public sealed record Ray(int Index, int Row, int Spell, string Name);

    /// <summary>The rays of the creature's race (fork_eyeray.2da), the ones turned into stalks included.</summary>
    public static List<Ray> Rays(World w, Creature c)
    {
        var t = w.Resources.TwoDA(RayTable);
        var list = new List<Ray>();
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Race", -1) == c.Race && t.GetInt(i, "Ray", -1) is >= 0 and < MaxRays and var ray && list.All(r => r.Index != ray))
                list.Add(new Ray(ray, i, t.GetInt(i, "Spell", -1), t.Get(i, "Name")));
        return list;
    }

    static int AbilityNamed(string s) => s.Trim().ToUpperInvariant() switch
    {
        "STR" or "0" => NwRules.AbilityStr, "DEX" or "1" => NwRules.AbilityDex, "CON" or "2" => NwRules.AbilityCon,
        "INT" or "3" => NwRules.AbilityInt, "WIS" or "4" => NwRules.AbilityWis, _ => NwRules.AbilityCha,
    };

    /// <summary>A ray's save difficulty: the row's DC, or 10 + half the hit dice + the row's ability modifier (Charisma).</summary>
    public static int RayDC(World w, Creature c, Ray ray)
    {
        var t = w.Resources.TwoDA(RayTable);
        if (t.GetInt(ray.Row, "DC", 0) is int set and > 0) return set;
        return 10 + c.TotalLevel / 2 + CreatureRules.AbilityModifier(w, c, AbilityNamed(t.Get(ray.Row, "DCAbility")));
    }

    public static int RayCasterLevel(World w, Creature c, Ray ray) =>
        w.Resources.TwoDA(RayTable).GetInt(ray.Row, "CL", 0) is int cl and > 0 ? cl : Math.Max(1, c.TotalLevel);

    /// <summary>Whether the ray can be fired this round: <see cref="Done"/>, or the reason it can't (target aside).</summary>
    public static int RayState(World w, Creature c, int ray)
    {
        if (Rays(w, c).All(r => r.Index != ray)) return NoSuch;
        if (IsStalk(c, ray)) return IsStalkNow;
        if (StalksOwed(w, c) > 0) return StalksOwedFirst;
        Expire(w, c);
        return (c.Locals.Ints.GetValueOrDefault(UsedLocal) & (1 << ray)) != 0 ? UsedThisRound : Done;
    }

    /// <summary>
    /// Fires one eye's ray at a target: a free action. <see cref="Done"/> when its spell took effect, <see cref="Missed"/>
    /// when the touch attack missed (the eye is used all the same), else why nothing happened.
    /// </summary>
    public static int Fire(World w, Creature c, int rayIndex, GameObject? target)
    {
        var ray = Rays(w, c).FirstOrDefault(r => r.Index == rayIndex);
        if (ray == null || ray.Spell < 0 || target == null || target.Area != c.Area || c.Area == null) return NoSuch;
        if (RayState(w, c, rayIndex) is var state and not Done) return state;
        if (c.IsDead || !CastSpellAction.CanAct(w, c) || w.ActGates.Ask(c).HasFlag(ActHold.Hold)) return CannotAct;
        var t = w.Resources.TwoDA(RayTable);
        float feet = t.GetFloat(ray.Row, "Feet", 150f);
        if (Vector3.Distance(c.Position, target.Position) > feet * MetresPerFoot + 0.5f) return OutOfRange;
        int arc = ArcOf(c, target.Position);
        Expire(w, c);
        if (ArcCount(c, arc) >= PerArc) return ArcFull;
        // Supernatural: nothing where magic doesn't work, at either end (its own open central eye covers what is before it).
        if (NullField.NoSupernatural(c) || NullField.Magic(w, c) || NullField.Magic(w, new Location(c.Area.Id, target.Position, 0))) return Suppressed;
        var ev = NwnxEvent.Begin(w, RayEvent, c);
        if (ev != null && ev.Add("RAY", rayIndex).Add("SPELL_ID", ray.Spell).Add("TARGET", target.Id).Fire()) return Skipped;

        Begin(w, c);
        c.Locals.Ints[UsedLocal] = c.Locals.Ints.GetValueOrDefault(UsedLocal) | (1 << rayIndex);
        ArcAdd(c, arc);
        if (t.GetInt(ray.Row, "Touch", 1) != 0 && target is Creature && target != c
            && w.System<CombatSystem>().TouchAttack(c, target, ranged: true, feedback: true) == 0) return Missed;
        var info = new SpellCastInfo
        {
            SpellId = ray.Spell, CasterLevel = RayCasterLevel(w, c, ray), MetaMagic = NwRules.MetaNone, SaveDC = RayDC(w, c, ray),
            FeatId = -1, ClassType = NwRules.ClassInvalid, SpellLevel = SpellTable.Innate(w, ray.Spell), Instant = true,
            Target = target.Id, TargetLocation = target.Location,
        };
        w.System<SpellSystem>().RunImpact(c, info);
        return Done;
    }

    // ---- the central eye ----

    /// <summary>The kind of field the race's central eye throws (racialtypes.2da ForkNullCone), 0 for none.</summary>
    public static int EyeKind(World w, Creature c) => w.Resources.TwoDA("racialtypes").GetInt(c.Race, "ForkNullCone", 0) & 3;

    /// <summary>The creature gave its central eye up: a class with classes.2da ForkNoCentralEye 1, or the local.</summary>
    public static bool NoCentralEye(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(NoEyeLocal) != 0 || c.Classes.Any(k => k.Level > 0 && Classes(w).GetInt(k.Class, "ForkNoCentralEye") == 1);

    public static bool EyeOpen(Creature c) => c.Locals.Ints.GetValueOrDefault(NullField.ConeLocal) > 0;

    /// <summary>
    /// Opens or shuts the central eye (open: 1, 0, or -1 to change it), once a round as a free action. <see cref="Done"/>,
    /// <see cref="NoSuch"/> (the race has none), <see cref="IsStalkNow"/> (given up), <see cref="UsedThisRound"/> or
    /// <see cref="CannotAct"/>.
    /// </summary>
    public static int CentralEye(World w, Creature c, int open)
    {
        int kind = EyeKind(w, c);
        if (kind == 0) return NoSuch;
        if (NoCentralEye(w, c)) { if (EyeOpen(c)) NullField.SetCone(w, c, 0, 0); return IsStalkNow; }
        bool want = open < 0 ? !EyeOpen(c) : open != 0;
        if (want == EyeOpen(c)) return Done;
        if (c.IsDead || w.ActGates.Ask(c).HasFlag(ActHold.Hold)) return CannotAct;
        Expire(w, c);
        if (c.Locals.Ints.GetValueOrDefault(ToggledLocal) != 0) return UsedThisRound;
        Begin(w, c);
        c.Locals.Ints[ToggledLocal] = 1;
        NullField.SetCone(w, c, want ? kind : 0, w.Resources.TwoDA("racialtypes").GetFloat(c.Race, "ForkNullConeFeet", 150f));
        // The cone holds still what is already in it, as an antimagic field does (MM 3.5: spells and magic items there, summoned creatures too; 接口 298).
        if (want) { c.Locals.Ints[NullField.SuppressLocal] = 1; c.Locals.Touch(NullField.SuppressLocal); }
        else { c.Locals.Ints.Remove(NullField.SuppressLocal); c.Locals.Touch(NullField.SuppressLocal); }
        return Done;
    }

    // ---- arcane hands ----

    /// <summary>Levels in classes with classes.2da ForkArcaneHands 1: the Strength of the arcane hands, 0 without them.</summary>
    public static int HandStrength(World w, Creature c) =>
        c.Classes.Where(k => k.Level > 0 && Classes(w).GetInt(k.Class, "ForkArcaneHands") == 1).Sum(k => k.Level);

    public static bool HasHands(World w, Creature c) => HandStrength(w, c) > 0;

    // baseitems.2da: magic rod, magic staff, magic wand; what the hands handle when the module has no fork_handitem.2da.
    static readonly int[] DefaultHandItems = [44, 45, 46];

    /// <summary>
    /// Whether the creature's arcane hands can hold and use the item: a base item fork_handitem.2da lists (wands, staffs,
    /// rods and such use-activated things; never something that works by being worn). The hook for
    /// <c>ForkNoHands.HandItem</c>.
    /// </summary>
    public static bool HandsMayUse(World w, Creature c, Item item)
    {
        if (!HasHands(w, c)) return false;
        var t = w.Resources.TwoDA(HandTable);
        if (t.RowCount == 0) return DefaultHandItems.Contains(item.BaseItem);
        for (int i = 0; i < t.RowCount; i++) if (t.GetInt(i, "BaseItem", -1) == item.BaseItem) return true;
        return false;
    }

    /// <summary>The Strength modifier of an unarmed blow: the arcane hands' own Strength for a creature that has them.</summary>
    public static int? HandStrengthModifier(World w, Creature c) =>
        HandStrength(w, c) is int s and > 0 ? CreatureRules.Modifier(s) : null;
}
