using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Fatigue and exhaustion (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it off). Fatigued: -2
/// Strength and Dexterity, and no running or charging (<see cref="BlocksCharge"/>). Whatever would fatigue a fatigued
/// creature exhausts it: -6 and half speed. A rest takes exhaustion down to fatigue and fatigue away.
///
/// Fatigue from heat or cold, thirst and thin air (<see cref="ForkWeatherSystem"/>) is kept apart: it lasts as long as its
/// cause, not until a rest, and each of them counts as one step on top of the other kind.
///
/// PRC8's own fatigue effects (tagged PRCFatigue and PRCExhausted; PRC8's fatigue also slows by a quarter) count: they are left
/// as they are, and only what they lack is added to them.
/// </summary>
public static class ForkFatigue
{
    public const string Tag = "OW_FATIGUE", PrcFatigue = "PRCFatigue", PrcExhausted = "PRCExhausted";
    /// <summary>Tag of the effect (Str/Dex -2) a rage leaves behind (fork_rage Fatigue column, J3): counts as fatigue like PRC8's, with no slowing of its own.</summary>
    public const string RageFatigue = "OW_RAGE_FATIGUE";
    /// <summary>Creature locals: the steps a rest takes off (0-2), which of the surroundings' causes fatigue it (bits), what is applied now.</summary>
    internal const string CauseLocal = "OW_FATIGUE_WEATHER";
    const string LevelLocal = "OW_FATIGUE", WeatherLocal = CauseLocal, AppliedLocal = "OW_FATIGUE_APPLIED";
    /// <summary>A local of this kind goes away when the creature rests (<see cref="CreatureRules.Rest"/>).</summary>
    const string RestLocal = "OW_UNTIL_REST_FATIGUE";
    /// <summary>Request 633: creature floats, the game time each of the two steps that go by themselves ends at.</summary>
    public const string TimedLocal = "OW_FATIGUE_TIMED", TimedLocal2 = "OW_FATIGUE_TIMED2";
    static readonly string[] Timed = { TimedLocal, TimedLocal2 };
    /// <summary>Hours of the last rest, written by the engine's rest (J, interface 177).</summary>
    public const string RestLengthLocal = "OW_REST_LENGTH";
    public const int FatigueRestHours = 8;
    public const int Fatigued = 1, Exhausted = 2;
    internal const int Weather = 1, Thirst = 2, Altitude = 4, Hypothermia = 8, Craving = 16, Craving2 = 32;   // Craving: a template need (request 707), no rest takes it off   // moderate hypothermia and worse exhaust on its own
    const int IconFatigue = 8;      // EFFECT_ICON_FATIGUE

    /// <summary>0, <see cref="Fatigued"/> or <see cref="Exhausted"/>, whatever it is from; 0 under classic rules.</summary>
    public static int Level(World w, Creature c)
    {
        if (!w.Pnp(PnpRule.Fatigue)) return 0;
        int causes = c.Locals.Ints.GetValueOrDefault(WeatherLocal);
        int prc = Prc(c), weather = System.Numerics.BitOperations.PopCount((uint)causes) + ((causes & Hypothermia) != 0 ? 1 : 0);
        int level = Math.Min(Exhausted, Math.Max(prc, c.Locals.Ints.GetValueOrDefault(LevelLocal)) + Timed.Count(c.Locals.Floats.ContainsKey) + weather);
        return level == Exhausted && ForkBonuses.NoExhaustion(w, c) ? Fatigued : level;
    }

    /// <summary>Request 421 (Serenity aura): the creature is fatigued or exhausted as before, but suffers none of it (OW_Grant FatigueIgnore).</summary>
    public static bool Ignoring(World w, Creature c) => ForkBonuses.IgnoresFatigue(w, c);

    /// <summary>The level whose harm the creature suffers: <see cref="Level"/>, but 0 while it <see cref="Ignoring"/> fatigue.</summary>
    public static int Felt(World w, Creature c) => Ignoring(w, c) ? 0 : Level(w, c);

    /// <summary>Whether this ability decrease is a fatigue effect (PRC8's, the engine's, a rage's) a creature that ignores fatigue doesn't feel.</summary>
    public static bool IsFatigueEffect(Effect e) => e.Tag is Tag or PrcFatigue or PrcExhausted or RageFatigue;

    /// <summary>The creature is too tired to run or charge.</summary>
    public static bool BlocksCharge(World w, Creature c) => Felt(w, c) > 0;

    /// <summary>The undead and constructs don't tire (nor feel the surroundings).</summary>
    public static bool Immune(Creature c) => c.Race is Combat.CombatK.RaceUndead or Combat.CombatK.RaceConstruct
        || ForkUndeadTraits.Has(c, ForkUndeadTraits.Fatigue);   // 接口 222

    /// <summary>Who doesn't tire: the <see cref="Immune"/>, and living constructs (warforged), which still feel heat and cold.</summary>
    public static bool Tireless(World w, Creature c) => Immune(c) || LivingConstruct(w, c);

    /// <summary>A warforged (Eberron living construct, by its racialtypes.2da label; Eberron Campaign Setting p. 20): immune to fatigue and exhaustion, needs neither food, sleep nor air.</summary>
    public static bool LivingConstruct(World w, Creature c) =>
        w.Resources.TwoDA("racialtypes").Get(ForkRaceOverlay.TraitRace(c), "Label").StartsWith("Warforged", StringComparison.OrdinalIgnoreCase);

    /// <summary>Something tiring: fatigues the creature, or exhausts it when it is fatigued already.</summary>
    public static void Tire(World w, Creature c)
    {
        if (!w.Pnp(PnpRule.Fatigue) || c.IsDead || Tireless(w, c)) return;
        int own = c.Locals.Ints.GetValueOrDefault(LevelLocal);
        int most = ForkBonuses.NoExhaustion(w, c) ? Fatigued : Exhausted;
        Set(w, c, Math.Max(own, Math.Min(most, Math.Max(Prc(c), own) + 1)));
    }

    /// <summary>
    /// Request 633: one step of fatigue that goes by itself after <paramref name="seconds"/> of game time, leaving what came from
    /// elsewhere. It is saved with the creature; a rest or a cure takes it too.
    /// </summary>
    public static void TireFor(World w, Creature c, double seconds)
    {
        if (!w.Pnp(PnpRule.Fatigue) || c.IsDead || Tireless(w, c) || seconds <= 0) return;
        int before = Level(w, c);
        if (before >= Fatigued && ForkBonuses.NoExhaustion(w, c)) return;
        // the free one, or the one that ends sooner
        string slot = Timed.OrderBy(n => c.Locals.Floats.GetValueOrDefault(n)).First();
        c.Locals.Floats[slot] = Math.Max(c.Locals.Floats.GetValueOrDefault(slot), (float)(w.GameTime + seconds));
        c.Locals.Touch(slot);
        c.Locals.Ints[RestLocal] = 1;
        c.Locals.Touch(RestLocal);
        Refresh(w, c, before);
    }

    static void DropTimed(Creature c, Func<float, bool>? which = null)
    {
        foreach (var name in Timed)
            if (c.Locals.Floats.TryGetValue(name, out var until) && (which?.Invoke(until) ?? true))
            {
                c.Locals.Floats.Remove(name);
                c.Locals.Touch(name);
            }
    }

    /// <summary>Exhausts the creature outright.</summary>
    public static void Exhaust(World w, Creature c)
    {
        if (w.Pnp(PnpRule.Fatigue) && !c.IsDead && !Tireless(w, c)) Set(w, c, ForkBonuses.NoExhaustion(w, c) ? Fatigued : Exhausted);
    }

    /// <summary>
    /// A rest taken in medium or heavy armour (PHB p.145; DMG p.304: sleeping in it leaves you fatigued): the rest cures what it
    /// would, then the creature wakes fatigued. Under the tabletop rules (fatigue rule on) only; the armour kind is the
    /// "Kind" column of the armour table (<see cref="ForkArmor.Kind"/>). A creature that is never tired (the undead, warforged) is not.
    /// </summary>
    public static void SleptInArmour(World w, Creature c)
    {
        if (!w.Pnp(PnpRule.Fatigue) || c.IsDead || Tireless(w, c)) return;
        if (!c.Equipment.TryGetValue(EquipSlot.Chest, out var armour) || ForkArmor.Kind(w, armour) is not ("medium" or "heavy")) return;
        Cure(w, c);
        Tire(w, c);
    }

    /// <summary>Takes away the fatigue a rest would (not that of the surroundings).</summary>
    public static void Cure(World w, Creature c)
    {
        DropTimed(c);
        Set(w, c, 0);
    }

    /// <summary>Fatigue from one of the surroundings' causes (<see cref="Weather"/>, <see cref="Thirst"/>, <see cref="Altitude"/>, <see cref="Hypothermia"/>), on or off.</summary>
    internal static void SetCause(World w, Creature c, int cause, bool on)
    {
        int now = c.Locals.Ints.GetValueOrDefault(WeatherLocal);
        if (on == ((now & cause) != 0) || on && Tireless(w, c)) return;
        int before = Level(w, c);
        Put(c, WeatherLocal, on ? now | cause : now & ~cause);
        Refresh(w, c, before);
    }

    static void Set(World w, Creature c, int level)
    {
        int before = Level(w, c);
        Put(c, LevelLocal, level);
        Put(c, RestLocal, level > 0 || Timed.Any(c.Locals.Floats.ContainsKey) ? 1 : 0);
        Refresh(w, c, before);
    }

    /// <summary>Follows what happened to the creature since: a rest, an effect cured or added by a script, a rules change, death.</summary>
    public static void Step(World w, Creature c)
    {
        var ints = c.Locals.Ints;
        int own = ints.GetValueOrDefault(LevelLocal);
        bool timed = Timed.Any(c.Locals.Floats.ContainsKey);
        if (own == 0 && !timed && !ints.ContainsKey(WeatherLocal) && !ints.ContainsKey(AppliedLocal)) return;
        if (c.IsDead || !w.Pnp(PnpRule.Fatigue))
        {
            DropTimed(c);
            foreach (var name in new[] { LevelLocal, WeatherLocal, RestLocal }) Put(c, name, 0);
            Refresh(w, c, 0);
            return;
        }
        int before = Level(w, c);
        if ((own > 0 || timed) && !ints.ContainsKey(RestLocal))                             // rested
        {
            DropTimed(c);
            int after = Rested(own, ints.TryGetValue(RestLengthLocal, out int hours) ? hours : null);
            Put(c, LevelLocal, after);
            Put(c, RestLocal, after > 0 ? 1 : 0);
        }
        else if (ints.ContainsKey(AppliedLocal) && !c.Effects.Any(e => e.Tag == Tag))       // something removed it
        {
            Put(c, LevelLocal, 0);
            Put(c, RestLocal, 0);
            ints.Remove(AppliedLocal);
            DropTimed(c);
        }
        DropTimed(c, until => until <= w.GameTime);
        Refresh(w, c, before);
    }

    /// <summary>
    /// The level after a rest of so many hours (the engine's OW_REST_LENGTH): exhausted becomes fatigued after an hour, fatigued
    /// goes after eight (an exhausted creature needs nine). Without a length, a rest takes one step off.
    /// </summary>
    public static int Rested(int level, int? hours) => hours switch
    {
        null => Math.Max(0, level - 1),
        < 1 => level,
        var h when level >= Exhausted => h >= 1 + FatigueRestHours ? 0 : Fatigued,
        var h => h >= FatigueRestHours ? 0 : level,
    };

    static int Prc(Creature c)
    {
        int level = 0;
        foreach (var e in c.Effects)
            if (e.Tag == PrcExhausted) return Exhausted;
            else if (e.Tag is PrcFatigue or RageFatigue) level = Fatigued;
        return level;
    }

    /// <summary>Puts on the creature what its level asks for beyond what PRC8's effects already do.</summary>
    static void Refresh(World w, Creature c, int before)
    {
        int shown = Level(w, c), ignoring = Ignoring(w, c) ? 1 : 0;
        int level = ignoring == 1 ? 0 : shown, prc = ignoring == 1 ? 0 : Prc(c);
        int penalty = Math.Max(0, Penalty(level) - Penalty(prc));
        int slow = level < Exhausted || prc == Exhausted ? 0 : prc == Fatigued && c.Effects.Any(e => e.Tag == PrcFatigue) ? 33 : 50;   // three quarters by a third less is half
        int want = penalty * 100 + slow;
        if (want != c.Locals.Ints.GetValueOrDefault(AppliedLocal))
        {
            var fx = w.System<EffectSystem>();
            fx.RemoveWhere(c, e => e.Tag == Tag);
            Put(c, AppliedLocal, want);
            if (want > 0)
            {
                var k = EffectConstants.Of(w);
                void Add(string type, params int[] ints)
                {
                    var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = c.Id, Tag = Tag, IgnoreImmunity = true };
                    for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
                    fx.Apply(e, k.Permanent, c, 0);
                }
                Add("ICON", IconFatigue);
                Add("ABILITY_DECREASE", NwRules.AbilityStr, penalty);
                Add("ABILITY_DECREASE", NwRules.AbilityDex, penalty);
                if (slow > 0) Add("MOVEMENT_SPEED_DECREASE", slow);
            }
        }
        if (shown != before && c.IsPC && !c.IsDead)
            w.Output?.SendMessage(c, shown switch { Exhausted => "You are exhausted.", Fatigued => "You are fatigued.", _ => "You are no longer fatigued." });
    }

    static int Penalty(int level) => level switch { 0 => 0, Fatigued => 2, _ => 6 };

    static void Put(Creature c, string name, int value)
    {
        if (value != 0) c.Locals.Ints[name] = value;
        else c.Locals.Ints.Remove(name);
        c.Locals.Touch(name);
    }
}
