using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 718: the SCRIPT abilities of fork_legacy_ability.2da the engine carries out itself, by their code (Param1; Param2 the number).
///
/// Kept up while the item is worn and the ability open (a creature local each, <see cref="Lasting"/>): never_flatfooted, darkvision,
/// concealment, regeneration_ring, feather_fall, nondetection.
///
/// Activated (<see cref="LegacyAbilities.Use"/>): shock_charge, moment_prescience, the metamagic and metapsionic ones, and without a
/// number of uses (at will, <see cref="Commanded"/>): gust, spell_storing, creature_insight, become_mount, and xray and companion
/// (LegacyAbilities.Sight.cs).
/// </summary>
public static partial class LegacyAbilities
{
    public const string NeverFlatLocal = "OW_LEG_FLAT", DarkvisionLocal = "OW_LEG_DARK", ConcealLocal = "OW_LEG_CONCEAL",
        RegenLocal = "OW_LEG_REGEN", FeatherLocal = "OW_LEG_FEATHER", NondetectLocal = "OW_LEG_NONDET", InsightLocal = "OW_LEG_INSIGHT";
    /// <summary>Regeneration: the game time of the next hour's healing, and the damage there already was (which it doesn't heal).</summary>
    public const string RegenAtLocal = "OW_LEG_REGEN_AT", RegenOldLocal = "OW_LEG_REGEN_OLD";
    /// <summary>A charged blow: dice, die size and percent.</summary>
    public const string ShockLocal = "OW_LEG_SHOCK", ShockDieLocal = "OW_LEG_SHOCK_DIE", ShockPercentLocal = "OW_LEG_SHOCK_PCT";
    /// <summary>A metapsionic feat waiting for the next power: the option, the highest level and until when.</summary>
    public const string PsiMetaLocal = "OW_LEG_PSIMETA", PsiMaxLocal = "OW_LEG_PSIMETA_MAX", PsiUntilLocal = "OW_LEG_PSIMETA_UNTIL";
    /// <summary>On the creature: the spell levels its legacy item can still take, while it waits for a spell to store.</summary>
    public const string StoringLocal = "OW_LEG_STORING";
    /// <summary>On the item: how many spells it holds, then per spell (from 1) the spell plus 1, its level, caster level, DC and metamagic.</summary>
    public const string StoredCount = "OW_LEG_STORE_N", StoredSpell = "OW_LEG_STORE_S", StoredLevel = "OW_LEG_STORE_L", StoredCl = "OW_LEG_STORE_CL",
        StoredDc = "OW_LEG_STORE_DC", StoredMeta = "OW_LEG_STORE_M";
    const int StoredMost = 8;
    const float InsightRange = 18.3f;   // 60 feet

    static readonly string[] AtWill = ["gust", "spell_storing", "creature_insight", "become_mount", "xray", "companion"];
    static readonly string[] Activations =
    [
        "gust", "spell_storing", "creature_insight", "shock_charge", "moment_prescience", "become_mount", "xray", "companion",
        "metamagic", "metamagic_empower", "metamagic_maximize", "metamagic_quicken",
        "metapsionic", "metapsionic_empower", "metapsionic_maximize", "metapsionic_quicken",
    ];
    static readonly string[] Constants = ["never_flatfooted", "darkvision", "concealment", "regeneration_ring", "feather_fall", "nondetection", "sentient"];

    /// <summary>Whether the engine carries this SCRIPT code out.</summary>
    public static bool Handles(string code) => Activations.Contains(code) || Constants.Contains(code);

    /// <summary>A code the table gives no uses a day because it is used on command, as often as wanted.</summary>
    static bool Commanded(Ability a) => a.Kind == "SCRIPT" && AtWill.Contains(a.Param1);

    // ------------------------------------------------------------------ what is kept up

    static int Flag(Creature c, string local) => c.Locals.Ints.Count == 0 ? 0 : c.Locals.Ints.GetValueOrDefault(local);

    public static bool NeverFlatFooted(Creature c) => Flag(c, NeverFlatLocal) > 0;
    public static int Darkvision(Creature c) => Flag(c, DarkvisionLocal);
    public static int Concealment(Creature c) => Flag(c, ConcealLocal);
    public static int NondetectionLevel(Creature c) => Flag(c, NondetectLocal);
    public static bool FeatherFalls(Creature c) => Flag(c, FeatherLocal) > 0;

    static void Set(World w, Creature c, string local, int value)
    {
        if (c.Locals.Ints.GetValueOrDefault(local) == value) return;
        if (value == 0) c.Locals.Ints.Remove(local); else c.Locals.Ints[local] = value;
        c.Locals.Touch(local);
        w.MarkChanged(c);
    }

    /// <summary>The constant SCRIPT abilities of the item worn (none when it isn't).</summary>
    static void Lasting(World w, Creature c, List<Entry> worn)
    {
        int Best(string code, Func<Entry, int> value) =>
            worn.Where(e => e.Ability.Kind == "SCRIPT" && e.Ability.Param1 == code).Select(value).DefaultIfEmpty(0).Max();
        Set(w, c, NeverFlatLocal, Best("never_flatfooted", _ => 1));
        Set(w, c, DarkvisionLocal, Best("darkvision", e => Number(e.Ability.Param2, 60)));
        Set(w, c, ConcealLocal, Best("concealment", e => Number(e.Ability.Param2, 20)));
        Set(w, c, FeatherLocal, Best("feather_fall", _ => 1));
        Set(w, c, NondetectLocal, Best("nondetection", e => e.Ability.CasterLevel > 0 ? e.Ability.CasterLevel : c.TotalLevel));
        int regen = Best("regeneration_ring", _ => 1);
        if (regen > 0 && Flag(c, RegenLocal) == 0)
        {
            // DMG ring of regeneration: only damage taken while it is worn comes back
            c.Locals.Ints[RegenOldLocal] = Math.Max(0, CreatureRules.MaxHitPoints(w, c) - c.CurrentHitPoints);
            c.Locals.Floats[RegenAtLocal] = Now(w) + Hours(w, 1);
            c.Locals.Touch(RegenOldLocal);
            c.Locals.Touch(RegenAtLocal);
        }
        Set(w, c, RegenLocal, regen);
        if (Best("xray", _ => 1) == 0) Set(w, c, XrayLocal, 0);
    }

    /// <summary>Once a round: a wearer of a regeneration ability regains a hit point a level each hour.</summary>
    public static void Regenerate(World w, Creature c)
    {
        if (Flag(c, RegenLocal) == 0 || c.Locals.Floats.GetValueOrDefault(RegenAtLocal) > Now(w)) return;
        c.Locals.Floats[RegenAtLocal] = Now(w) + Hours(w, 1);
        c.Locals.Touch(RegenAtLocal);
        int missing = Math.Max(0, CreatureRules.MaxHitPoints(w, c) - c.CurrentHitPoints);
        int old = Math.Min(missing, c.Locals.Ints.GetValueOrDefault(RegenOldLocal));
        c.Locals.Ints[RegenOldLocal] = old;
        c.Locals.Touch(RegenOldLocal);
        int heal = Math.Min(c.TotalLevel, missing - old);
        if (heal > 0) HitPoints.Heal(w, c, heal);
    }

    /// <summary>Creature insight: attacks on the chosen kind of creature pass its damage reduction.</summary>
    public static bool Insight(GameObject? source, GameObject target)
    {
        if (source is not Creature c || target is not Creature t || Flag(c, InsightLocal) - 1 is not (>= 0 and var race)) return false;
        return t.Race == race || ForkRaceOverlay.Of(t) == race;
    }

    // ------------------------------------------------------------------ activating

    static string Activate(World w, Creature c, Item item, Entry e, uint target, Location at, int meta, Action spend)
    {
        var a = e.Ability;
        int param = Number(a.Param2, 0);
        switch (a.Param1)
        {
            case "gust":
            {
                int spell = SpellOf(w, "GustOfWind");
                if (spell < 0) return "Something it needs isn't in the game yet.";
                var cast = Casting(w, c, a, spell, at.Area == GameObject.InvalidId && target == GameObject.InvalidId ? c.Id : target, at);
                cast.SlotlessMeta |= meta;
                if ((meta & NwRules.MetaQuicken) != 0) cast.Instant = true;
                c.Actions.Add(cast);
                spend();
                return "";
            }
            case "become_mount": return BecomeMount(w, c, item, spend);
            case "shock_charge":
            {
                var dice = a.Param2.Split('d');
                int n = dice.Length == 2 ? Number(dice[0], 5) : 5, die = dice.Length == 2 ? Number(dice[1], 6) : 6;
                Set(w, c, ShockLocal, n);
                Set(w, c, ShockDieLocal, die);
                Set(w, c, ShockPercentLocal, (meta & NwRules.MetaEmpower) != 0 ? 150 : 100);
                Tell(w, c, "Your next blow carries a charge of lightning.");
                spend();
                return "";
            }
            case "moment_prescience":
                if (ForkMetaMagic.Classic(w)) return "That ability needs the tabletop rules.";
                ForkOnceBonus.ArmAny(c, param > 0 ? param : 20);
                Tell(w, c, "You foresee a moment: your next roll gets the bonus.");
                spend();
                return "";
            case "metamagic":
            {
                int[] metas = [NwRules.MetaExtend, NwRules.MetaSilent, NwRules.MetaStill];
                return Offer(w, c, a.Name, ["Extend Spell", "Silent Spell", "Still Spell"], i => Arm(w, c, metas[i], param, spend));
            }
            case "metamagic_empower": return Arm(w, c, NwRules.MetaEmpower, param, spend);
            case "metamagic_maximize": return Arm(w, c, NwRules.MetaMaximize, param, spend);
            case "metamagic_quicken": return Arm(w, c, NwRules.MetaQuicken, param, spend);
            case "metapsionic":
            {
                ForkPsionics.Option[] options = [ForkPsionics.Option.Extend, ForkPsionics.Option.Enlarge];
                return Offer(w, c, a.Name, ["Extend Power", "Enlarge Power"], i => ArmPsi(w, c, options[i], param, spend));
            }
            case "metapsionic_empower": return ArmPsi(w, c, ForkPsionics.Option.Empower, param, spend);
            case "metapsionic_maximize": return ArmPsi(w, c, ForkPsionics.Option.Maximize, param, spend);
            case "metapsionic_quicken": return ArmPsi(w, c, ForkPsionics.Option.Quicken, param, spend);
            case "spell_storing": return Storing(w, c, item, a, param, target, at, spend);
            case "creature_insight": return Sense(w, c, item, e, spend);
            case "xray": return ToggleXray(w, c, spend);
            case "companion": return Companion(w, c, item, e, param > 0 ? param : 1, spend);
            default: return "That ability is not activated.";
        }
    }

    static void Tell(World w, Creature c, string line)
    {
        if (c.IsPC) w.Output?.SendMessage(c, line);
    }

    /// <summary>Asks the holder which; a creature with nobody to ask takes the first.</summary>
    static string Offer(World w, Creature c, string prompt, string[] options, Func<int, string> then)
    {
        if (c.IsPC && w.Output != null
            && ForkPrompt.Choose(w, c, prompt, options, i => { if (then(i) is { Length: > 0 } why) Tell(w, c, why); })) return "";
        return then(0);
    }

    static string Arm(World w, Creature c, int meta, int level, Action spend)
    {
        if (ForkRods.ArmMeta(w, c, meta, level) is { Length: > 0 } why) return why;
        Tell(w, c, "Your next spell takes its metamagic.");
        spend();
        return "";
    }

    static string ArmPsi(World w, Creature c, ForkPsionics.Option option, int level, Action spend)
    {
        if (ForkMetaMagic.Classic(w)) return "That ability needs the tabletop rules.";
        if (PsiWaiting(w, c) != ForkPsionics.Option.None) return "A metapsionic feat is waiting already.";
        Set(w, c, PsiMetaLocal, (int)option);
        Set(w, c, PsiMaxLocal, level);
        Set(w, c, PsiUntilLocal, (int)w.Time + ForkRods.Window);
        Tell(w, c, "Your next power takes its metapsionic feat.");
        spend();
        return "";
    }

    /// <summary>The metapsionic feat waiting (it lapses like a metamagic rod's).</summary>
    public static ForkPsionics.Option PsiWaiting(World w, Creature c) =>
        Flag(c, PsiMetaLocal) != 0 && Flag(c, PsiUntilLocal) >= (int)w.Time ? (ForkPsionics.Option)Flag(c, PsiMetaLocal) : ForkPsionics.Option.None;

    /// <summary>What the waiting feat gives a power of this level, free of points and focus.</summary>
    public static ForkPsionics.Option PsiFree(World w, Creature c, int level) =>
        level <= Flag(c, PsiMaxLocal) ? PsiWaiting(w, c) : ForkPsionics.Option.None;

    public static void PsiSpent(World w, Creature c)
    {
        if (ForkCheat.NoCost(c)) return;
        foreach (var name in new[] { PsiMetaLocal, PsiMaxLocal, PsiUntilLocal }) Set(w, c, name, 0);
    }

    /// <summary>A blow that did damage: a waiting charge goes off.</summary>
    public static void OnHit(World w, AttackOutcome o)
    {
        var c = o.Context.Attacker;
        if (Flag(c, ShockLocal) is not (> 0 and var n) || o.Context.Target is not { } t) return;
        int damage = o.Context.Dice.Roll(n, Math.Max(2, Flag(c, ShockDieLocal))) * Math.Max(100, Flag(c, ShockPercentLocal)) / 100;
        foreach (var name in new[] { ShockLocal, ShockDieLocal, ShockPercentLocal }) Set(w, c, name, 0);
        HitPoints.Damage(w, t, c.Id, damage, CombatK.DamageElectrical);
    }

    // ------------------------------------------------------------------ spell storing

    public static List<(int Spell, int Level)> Stored(Item item)
    {
        var list = new List<(int, int)>();
        for (int i = 1; i <= Math.Min(item.Locals.Ints.GetValueOrDefault(StoredCount), StoredMost); i++)
            list.Add((item.Locals.Ints.GetValueOrDefault(StoredSpell + i) - 1, item.Locals.Ints.GetValueOrDefault(StoredLevel + i)));
        return list;
    }

    static string SpellName(World w, int spell)
    {
        var t = w.Resources.TwoDA("spells");
        return t.GetInt(spell, "Name", -1) is >= 0 and var strref && w.Resources.TlkString((uint)strref) is { Length: > 0 } name ? Progression.ProgressionRules.StripColors(name) : t.Get(spell, "Label");
    }

    /// <summary>DMG ring of spell storing: spells of up to that many levels together, cast into it and cast from it later.</summary>
    static string Storing(World w, Creature c, Item item, Ability a, int capacity, uint target, Location at, Action spend)
    {
        var stored = Stored(item);
        int room = capacity - stored.Sum(s => s.Level);
        var options = stored.Select(s => "Cast: " + SpellName(w, s.Spell)).ToList();
        if (room > 0 && stored.Count < StoredMost) options.Add("Store the next spell you cast");
        if (stored.Count == 0) options = ["Store the next spell you cast"];
        string Pick(int i)
        {
            if (i >= Stored(item).Count)
            {
                Set(w, c, StoringLocal, capacity - Stored(item).Sum(s => s.Level));
                Tell(w, c, "The next spell you cast goes into your legacy item.");
                spend();
                return "";
            }
            Release(w, c, item, i + 1, target, at);
            spend();
            return "";
        }
        // with an empty item there is nothing to ask
        return stored.Count == 0 ? Pick(0) : Offer(w, c, a.Name, options.ToArray(), Pick);
    }

    static void Release(World w, Creature c, Item item, int i, uint target, Location at)
    {
        int Get(string name) => item.Locals.Ints.GetValueOrDefault(name + i);
        var cast = new CastSpellAction
        {
            Spell = Get(StoredSpell) - 1, Target = at.Area != GameObject.InvalidId ? GameObject.InvalidId : target == GameObject.InvalidId ? c.Id : target,
            TargetLocation = at, Cheat = true, CasterLevel = Get(StoredCl), SaveDc = Get(StoredDc), SlotlessMeta = Get(StoredMeta),
        };
        // the ones behind move up
        int count = item.Locals.Ints.GetValueOrDefault(StoredCount);
        foreach (var name in new[] { StoredSpell, StoredLevel, StoredCl, StoredDc, StoredMeta })
        {
            for (int j = i; j < count; j++) Keep(item, name + j, item.Locals.Ints.GetValueOrDefault(name + (j + 1)));
            Keep(item, name + count, 0);
        }
        Keep(item, StoredCount, count - 1);
        Set(w, c, StoringLocal, 0);
        c.Actions.Add(cast);
    }

    /// <summary>A spell its caster's legacy item waits for goes into the item and does nothing now. True when it was taken.</summary>
    public static bool Stores(World w, GameObject caster, SpellCastInfo info, Item? from)
    {
        if (caster is not Creature c || Flag(c, StoringLocal) is not (> 0 and var room) || from != null || info.SpellLike || info.FeatId >= 0) return false;
        if (ItemOf(w, c) is not { } item || !c.Equipment.ContainsValue(item)) return false;
        int level = info.SpellLevel >= 0 ? info.SpellLevel : w.Resources.TwoDA("spells").GetInt(info.SpellId, "Innate", 0);
        int count = item.Locals.Ints.GetValueOrDefault(StoredCount);
        if (level > room || count >= StoredMost)
        {
            Tell(w, c, "That spell is too much for your legacy item.");
            return false;
        }
        count++;
        Keep(item, StoredSpell + count, info.SpellId + 1);
        Keep(item, StoredLevel + count, level);
        Keep(item, StoredCl + count, info.CasterLevel);
        Keep(item, StoredDc + count, CreatureRules.SpellSaveDC(w, caster));
        Keep(item, StoredMeta + count, info.MetaMagicCast);
        Keep(item, StoredCount, count);
        Set(w, c, StoringLocal, 0);
        Tell(w, c, "The spell is stored in your legacy item.");
        return true;
    }

    // ------------------------------------------------------------------ creature insight

    /// <summary>The kinds of creature one can be chosen among (racialtypes.2da rows).</summary>
    static readonly int[] Kinds = [24, 11, 20, 10, 7, 8, 19, 13, 18, 16, 17, 25, 29, 12, 14, 15, 23, 0, 1, 2, 3, 4, 5, 6];

    static string KindName(World w, int race)
    {
        var t = w.Resources.TwoDA("racialtypes");
        return t.GetInt(race, "Name", -1) is >= 0 and var strref && w.Resources.TlkString((uint)strref) is { Length: > 0 } name ? Progression.ProgressionRules.StripColors(name) : t.Get(race, "Label");
    }

    /// <summary>
    /// The first command chooses the kind for good (kept on the item, or what its maker chose); after that each one tells the creatures of
    /// that kind within 60 feet.
    /// </summary>
    static string Sense(World w, Creature c, Item item, Entry e, Action spend)
    {
        if (item.Locals.Ints.TryGetValue(ChoiceLocal + e.Index, out int race))
        {
            Set(w, c, InsightLocal, race + 1);
            int found = (c.Area?.Objects.OfType<Creature>() ?? []).Count(o => o != c && !o.IsDead && !o.IsDestroyed
                && (o.Race == race || ForkRaceOverlay.Of(o) == race) && System.Numerics.Vector3.Distance(o.Position, c.Position) <= InsightRange);
            Tell(w, c, found == 0 ? "You sense none of that kind nearby." : $"You sense creatures of that kind nearby: {found}.");
            spend();
            return "";
        }
        var kinds = Kinds.Where(k => k < w.Resources.TwoDA("racialtypes").RowCount).ToArray();
        return Offer(w, c, e.Ability.Name, kinds.Select(k => KindName(w, k)).ToArray(), i =>
        {
            Keep(item, ChoiceLocal + e.Index, kinds[i]);
            Set(w, c, InsightLocal, kinds[i] + 1);
            spend();
            return "";
        });
    }

    /// <summary>The insight is that of the item worn: its choice comes and goes with it.</summary>
    static void LastingInsight(World w, Creature c, Item? item, List<Entry> worn)
    {
        int race = 0;
        if (item != null && worn.FirstOrDefault(e => e.Ability.Kind == "SCRIPT" && e.Ability.Param1 == "creature_insight") is { } e
            && item.Locals.Ints.TryGetValue(ChoiceLocal + e.Index, out int chosen)) race = chosen + 1;
        Set(w, c, InsightLocal, race);
    }
}
