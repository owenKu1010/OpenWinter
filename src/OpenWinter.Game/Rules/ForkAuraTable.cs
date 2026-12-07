using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 588 (auras that go with a feat or a template; tabletop rules only): fork_auraeffect.2da. A creature that has the feat Feat and/or the template Template and/or has taken the class variant Variant (request 610; any class), all that are given,
/// Template (both given: both) carries the aura; every creature near it (Radius feet) that Target lets in tests it, a Save (Fort, Ref or Will,
/// of SaveType, against DC) first and the Effect on a failure. Columns:
/// <list type="bullet">
/// <item>Label (the name; the tag of the bonuses it gives), Feat (feat.2da row), Template (fork_template Label), Radius (feet; default 30).</item>
/// <item>Target, with ";" between and every word to be true: enemy (hostile to it), ally (not hostile), living (not undead, not a construct), undead,
/// self (counts the carrier too), notkind (not one that carries this aura itself), notimmune (not one its energy cannot touch: request 780); nothing is every creature but the carrier.</item>
/// <item>SaveImmune (request 780): game hours a creature that made its save is left alone (a failed save is tried again as Period says).</item>
/// <item>Suppress (request 780) 1: the carrier may hold the aura back (a standard action; letting it go is free) with the integer OW_AURA_OFF_ plus the Label
/// in capitals, which a player sets by the request aura-suppress {label, off} (told by the notify aura-state); unconscious, it works all the same.
/// SuppressCost "Str:1": that much ability damage for each whole minute held back. Name: a strref for the player's button.</item>
/// <item>Save (Fort, Ref, Will or nothing: no save), SaveType (fear, mind, poison, disease, sonic, acid, fire, electricity, positive, negative, death,
/// cold, divine, paralysis, evil, good, law, chaos, spell; default all), DC (a sum: numbers, HD, HD/2, HD/3, Str Dex Con Int Wis Cha for the carrier's modifier: "10+HD/2+Cha"; default 10).</item>
/// <item>Effect: fear (frightened for a creature of up to 4 Hit Dice, else shaken), panic, shaken, paralysis, confusion, daze, stun, sleep, blind, deaf, slow, calm (calm emotions while it stays);
/// positive and negative energy (positive heals the living and hurts the undead, negative the other way; "heal:positive" and "damage:negative" are the same words);
/// damage:TYPE (energy or physical damage to all; TYPE as in DAMAGE_TYPE_); heal; the bonuses ac, save, attack and dr (a bonus the target has while it is
/// in the aura, as a tagged effect that is put back each round: given to those who pass the Target test and need no save; a negative ac, save, attack or skill amount is a penalty, request 675); script:NAME (a script run with the carrier
/// as OBJECT_SELF, the creature it is tested on in its local object OW_AURAEFF_TARGET and itself in OW_AURAEFF_OWNER).</item>
/// <item>Param: for a condition or an energy, the rounds or the dice ("4d6", "2d6+3", "3"; a condition's default is 1d4 rounds); for a bonus, its amount.</item>
/// <item>Period: round (every 6 seconds while it is near), enter (when it comes into the radius), once (the carrier tests a creature once), day (once a game day).
/// Cooldown (game hours) adds a wait between two tests of the same creature by the same carrier. MinHD and MaxHD: only creatures with at least / at most
/// that many Hit Dice. What a carrier has tried is not saved: loading a game lets it try everyone again.</item>
/// </list>
/// Local (request 626): the name of a creature integer; while it is above 0 the creature carries the aura (a system sets and clears it: a soulmeld shaped and bound gives its allies a bonus). Alone or with the others, all given must hold.
/// Song (request 610): a <see cref="ForkSong"/> label; the carrier has the aura only while it performs that song. Effect feat:N (N a feat.2da row) gives the creatures near it that feat while they are in the aura (shared evasion, shared grace: Radius 5, Target ally).
/// The aura ends with the carrier (death) or with the feat, the template or the integer.
/// </summary>
public sealed class ForkAuraTable(World world) : IWorldSystem
{
    public const string Table = "fork_auraeffect";
    /// <summary>Carrier locals a script effect finds the carrier (OW_AURAEFF_OWNER) and the creature (OW_AURAEFF_TARGET) in.</summary>
    public const string OwnerLocal = "OW_AURAEFF_OWNER", TargetLocal = "OW_AURAEFF_TARGET";
    public const string TagPrefix = "OW_AURAEFF_";
    const float Scan = 1f, RoundSeconds = 6f, FeetToMetres = 0.3048f;
    /// <summary>Request 780: carrier int, this plus the aura's Label in capitals: above 0 holds the aura back.</summary>
    public const string OffPrefix = "OW_AURA_OFF_";
    const double MinuteSeconds = 60;
    // Cooldowns are told in game hours; a game hour is this many seconds of the rules' clock.
    double HourSeconds => world.Clock.HourMs / 1000.0;
    double Day => 24 * HourSeconds;
    readonly Dictionary<(int Row, uint Carrier), double> _held = new();
    readonly Dictionary<uint, string> _told = new();

    float _wait;
    readonly Dictionary<(int Row, uint Carrier, uint Target), double> _next = new();
    readonly HashSet<(int Row, uint Carrier, uint Target)> _inside = new();
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    public static bool Has(World w, Creature c, int row)
    {
        var t = w.Resources.TwoDA(Table);
        bool feat = !t.IsEmpty(row, "Feat"), tmpl = !t.IsEmpty(row, "Template"), variant = Array.IndexOf(t.Columns, "Variant") >= 0 && !t.IsEmpty(row, "Variant");
        string local = Array.IndexOf(t.Columns, "Local") >= 0 ? t.Get(row, "Local").Trim() : "";
        if (local == "****") local = "";
        string song = Array.IndexOf(t.Columns, "Song") >= 0 ? t.Get(row, "Song").Trim() : "";
        if (song == "****") song = "";
        if (!feat && !tmpl && !variant && local.Length == 0 && song.Length == 0) return false;
        return (song.Length == 0 || ForkSong.Singing(c, song))   // request 610: while the creature performs that song
            && (local.Length == 0 || c.Locals.Ints.GetValueOrDefault(local) > 0)   // request 626: a creature integer above 0 (a system sets it: a meld shaped and bound)
            && (!feat || CreatureRules.HasFeat(w, c, t.GetInt(row, "Feat", -1), ignoreUses: true)) && (!tmpl || ForkTemplates.Has(c, t.Get(row, "Template").Trim()))
            && (!variant || Progression.ForkVariants.Has(w, c, t.Get(row, "Variant")));   // request 610: a class variant taken
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < Scan) return;
        _wait = 0;
        var t = world.Resources.TwoDA(Table);
        if (t.RowCount == 0 || !ForkClassRules.Pnp(world)) { if (_next.Count + _inside.Count > 0) { _next.Clear(); _inside.Clear(); } return; }
        var carriers = world.AllObjects.OfType<Creature>().Where(c => c.Area != null && !c.IsDead && !c.IsDestroyed).ToList();
        for (int row = 0; row < t.RowCount; row++)
            foreach (var carrier in carriers)
            {
                if (!Has(world, carrier, row)) { _held.Remove((row, carrier.Id)); continue; }
                if (Suppressed(t, row, carrier)) { Hold(t, row, carrier); continue; }
                _held.Remove((row, carrier.Id));
                Pulse(t, row, carrier);
            }
        foreach (var player in carriers.Where(c => c.HasPlayer)) Tell(t, player);
        // a carrier that is gone or no longer has the aura forgets who was inside
        foreach (var lost in _inside.Where(k => world.Get<Creature>(k.Carrier) is not { IsDead: false } c || !Has(world, c, k.Row)).ToList()) Left(t, lost);
    }

    static string Cell(TwoDA t, int row, string column)
    {
        string v = Array.IndexOf(t.Columns, column) >= 0 ? t.Get(row, column).Trim() : "";
        return v == "****" ? "" : v;
    }

    static string OffLocal(TwoDA t, int row) => OffPrefix + Cell(t, row, "Label").ToUpperInvariant();

    static bool Suppressible(TwoDA t, int row) => Cell(t, row, "Suppress") is not ("" or "0");

    /// <summary>The carrier holds the aura back: it asked to and is awake to do it.</summary>
    public bool Suppressed(TwoDA t, int row, Creature carrier) =>
        Suppressible(t, row) && carrier.Locals.Ints.GetValueOrDefault(OffLocal(t, row)) > 0 && carrier.CurrentHitPoints > 0 && !CombatVision.Has(carrier, CombatK.EffectSleep);

    // what holding it back costs: ability damage for each whole minute
    void Hold(TwoDA t, int row, Creature carrier)
    {
        _inside.RemoveWhere(k => k.Row == row && k.Carrier == carrier.Id);
        if (!_held.TryGetValue((row, carrier.Id), out double since)) { _held[(row, carrier.Id)] = world.GameTime; return; }
        if (world.GameTime - since < MinuteSeconds) return;
        _held[(row, carrier.Id)] = since + MinuteSeconds;
        var cost = Cell(t, row, "SuppressCost").Split(':', StringSplitOptions.TrimEntries);
        int ability = Array.FindIndex(AbilityShort, a => string.Equals(a, cost[0], StringComparison.OrdinalIgnoreCase));
        if (ability < 0) return;
        var k = EffectConstants.Of(world);
        var harm = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, SpellId = -1 };
        harm.Ints[0] = ability;
        harm.Ints[1] = Math.Max(1, cost.Length > 1 && int.TryParse(cost[1], out int n) ? n : 1);
        harm.Ints[2] = 1;   // damage: it comes back with rest
        world.System<EffectSystem>().Apply(harm, k.Permanent, carrier, 0);
    }

    /// <summary>The auras the creature may hold back, with whether it does.</summary>
    List<(string Label, string Name, bool Off)> Held(TwoDA t, Creature c)
    {
        var list = new List<(string, string, bool)>();
        for (int row = 0; row < t.RowCount; row++)
            if (Suppressible(t, row) && Has(world, c, row))
                list.Add((Cell(t, row, "Label"), int.TryParse(Cell(t, row, "Name"), out int strref) ? world.Resources.TlkString((uint)strref) : Cell(t, row, "Label"),
                    c.Locals.Ints.GetValueOrDefault(OffLocal(t, row)) > 0));
        return list;
    }

    void Tell(TwoDA t, Creature player)
    {
        var list = Held(t, player);
        string sign = string.Join(';', list.Select(a => a.Label + (a.Off ? "=1" : "=0")));
        if (sign == _told.GetValueOrDefault(player.Id, "")) return;
        _told[player.Id] = sign;
        world.Output?.Notify("aura-state", player, new { auras = list.Select(a => new { label = a.Label, name = a.Name, off = a.Off }).ToList() }, player);
    }

    /// <summary>Holds the aura of that Label back (a standard action) or lets it go (free); false when the creature has no such aura or no action left.</summary>
    public bool SetSuppressed(Creature c, string label, bool off)
    {
        var t = world.Resources.TwoDA(Table);
        for (int row = 0; row < t.RowCount; row++)
        {
            if (!Suppressible(t, row) || !Cell(t, row, "Label").Equals(label, StringComparison.OrdinalIgnoreCase) || !Has(world, c, row)) continue;
            string local = OffLocal(t, row);
            if (off == c.Locals.Ints.GetValueOrDefault(local) > 0) return true;
            if (off && !TurnEconomy.Spend(world, c, TurnEconomy.Standard)) return false;
            if (off) c.Locals.Ints[local] = 1; else c.Locals.Ints.Remove(local);
            c.Locals.Touch(local);
            if (c.HasPlayer) Tell(t, c);
            return true;
        }
        return false;
    }

    [ClientRequest("aura-suppress")]
    static void SuppressRequest(Request r)
    {
        if (ForkClassRules.Pnp(r.World)) r.World.System<ForkAuraTable>().SetSuppressed(r.Player, r.Str("label"), r.Bool("off"));
    }

    void Pulse(TwoDA t, int row, Creature carrier)
    {
        float reach = (t.GetInt(row, "Radius", 30) is > 0 and var feet ? feet : 30) * FeetToMetres;
        var near = new List<Creature>();
        carrier.Area!.CreatureGrid.Near(carrier.Position, reach, near);
        string period = t.Get(row, "Period").Trim().ToLowerInvariant();
        if (period.Length == 0) period = "round";
        string effect = t.Get(row, "Effect").Trim();
        string[] words = t.Get(row, "Target").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool includeSelf = words.Contains("self", StringComparer.OrdinalIgnoreCase);
        var here = new HashSet<uint>();
        foreach (var target in near)
        {
            if ((target == carrier && !includeSelf) || target.IsDead || target.IsDestroyed || Vector3.Distance(carrier.Position, target.Position) > reach) continue;
            if (!Qualifies(carrier, target, words, row, effect) || !HitDice(t, row, target)) continue;
            here.Add(target.Id);
            var key = (row, carrier.Id, target.Id);
            bool fresh = _inside.Add(key);
            if (period == "enter" && !fresh) continue;
            if (_next.TryGetValue(key, out double until) && world.GameTime < until) continue;
            double gap = period switch { "round" => RoundSeconds, "once" => double.MaxValue / 4, "day" => Day, _ => 0 };
            if (t.GetInt(row, "Cooldown", 0) is > 0 and var hours) gap = Math.Max(gap, hours * HourSeconds);
            if (gap > 0) _next[key] = world.GameTime + gap;
            // request 780: one that made its save may be left alone for hours (one that failed is not)
            if (!Test(t, row, carrier, target, effect) && SaveKind(Cell(t, row, "Save")) >= 0 && int.TryParse(Cell(t, row, "SaveImmune"), out int safe) && safe > 0)
                _next[key] = world.GameTime + safe * HourSeconds;
        }
        foreach (var gone in _inside.Where(k => k.Row == row && k.Carrier == carrier.Id && !here.Contains(k.Target)).ToList()) Left(t, gone);
    }

    /// <summary>The creature is out of the aura, or the aura is gone: a calm it laid ends with it.</summary>
    void Left(TwoDA t, (int Row, uint Carrier, uint Target) key)
    {
        _inside.Remove(key);
        if (world.Get<Creature>(key.Target) is not { } c) return;
        string tag = CalmTag(t.Get(key.Row, "Label"), key.Carrier);
        var effects = world.System<EffectSystem>();
        foreach (var e in c.Effects.Where(e => e.Tag == tag).ToList()) effects.RemoveOnly(c, e);
    }

    static string CalmTag(string label, uint carrier) => TagPrefix + "CALM_" + label.Trim().ToUpperInvariant() + "_" + carrier;

    bool HitDice(TwoDA t, int row, Creature target)
    {
        int min = t.GetInt(row, "MinHD", 0), max = t.GetInt(row, "MaxHD", 0);
        return target.TotalLevel >= min && (max <= 0 || target.TotalLevel <= max);
    }

    public bool Qualifies(Creature carrier, Creature target, string[] words, int row = -1, string effect = "")
    {
        foreach (var word in words)
            if (!(word.ToLowerInvariant() switch
            {
                "enemy" => world.Factions.IsEnemyOf(carrier, target),
                "ally" => !world.Factions.IsEnemyOf(carrier, target),
                "living" => !Undead(target) && target.Race != CombatK.RaceConstruct,
                "undead" => Undead(target),
                "notkind" => row < 0 || !Has(world, target, row),
                "notimmune" => !Immune(target, effect),
                _ => true,
            })) return false;
        return true;
    }

    // whether the aura's energy cannot touch it: negative energy does not hurt the undead, constructs or the death warded
    bool Immune(Creature c, string effect)
    {
        bool negative = effect.Contains("negative", StringComparison.OrdinalIgnoreCase), positive = effect.Contains("positive", StringComparison.OrdinalIgnoreCase);
        if (!negative && !positive) return false;
        var k = EffectConstants.Of(world);
        int type = negative ? CombatK.DamageNegative : CombatK.DamagePositive;
        if (c.Effects.Where(e => e.Type == k["EFFECT_TYPE_DAMAGE_IMMUNITY_INCREASE"] && e.Ints[0] == type).Sum(e => e.Ints[1]) >= 100) return true;
        return negative && (Undead(c) || c.Race == CombatK.RaceConstruct || CreatureRules.IsImmune(world, c, k["IMMUNITY_TYPE_NEGATIVE_LEVEL"]));
    }

    bool Undead(Creature c) => c.Race == NwRules.RacialTypeUndead || ForkCreatureType.Name(world, c).Equals("Undead", StringComparison.OrdinalIgnoreCase);

    /// <summary>The save DC: "10+HD/2+Cha" and the like.</summary>
    public int Dc(Creature carrier, string cell)
    {
        cell = cell.Replace(" ", "");
        if (cell.Length == 0) return 10;
        int total = 0, sign = 1;
        foreach (var piece in System.Text.RegularExpressions.Regex.Split(cell, "(?=[+-])"))
        {
            if (piece.Length == 0) continue;
            string p = piece;
            if (p[0] == '+') p = p[1..]; else if (p[0] == '-') { sign = -1; p = p[1..]; } else sign = 1;
            int value = 0;
            if (int.TryParse(p, out int n)) value = n;
            else if (p.StartsWith("HD", StringComparison.OrdinalIgnoreCase)) value = int.TryParse(p.Length > 3 && p[2] == '/' ? p[3..] : "1", out int div) && div > 0 ? carrier.TotalLevel / div : carrier.TotalLevel;
            else if (Array.FindIndex(AbilityShort, a => string.Equals(a, p, StringComparison.OrdinalIgnoreCase)) is >= 0 and var ab) value = CreatureRules.AbilityModifier(world, carrier, ab);
            total += sign * value;
            sign = 1;
        }
        return total;
    }
    static readonly string[] AbilityShort = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];

    /// <summary>The number of rounds, or the points, a Param says ("4d6", "2d6+3", "3"); <paramref name="otherwise"/> when it says nothing.</summary>
    public int Roll(string cell, int otherwise)
    {
        cell = cell.Replace(" ", "");
        if (cell.Length == 0 || cell == "****") return otherwise;
        var m = System.Text.RegularExpressions.Regex.Match(cell, @"^(\d+)d(\d+)(?:([+-])(\d+))?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!m.Success) return int.TryParse(cell, out int plain) ? plain : otherwise;
        int sum = 0;
        for (int i = 0; i < int.Parse(m.Groups[1].Value); i++) sum += Dice(int.Parse(m.Groups[2].Value));
        if (m.Groups[3].Success) sum += (m.Groups[3].Value == "-" ? -1 : 1) * int.Parse(m.Groups[4].Value);
        return sum;
    }

    static int SaveKind(string name) => name.Trim().ToLowerInvariant() switch { "fort" or "fortitude" => NwRules.SaveFort, "ref" or "reflex" => NwRules.SaveReflex, "will" => NwRules.SaveWill, _ => -1 };

    static int SaveType(string name) => name.Trim().ToLowerInvariant() switch
    {
        "mind" => NwRules.SaveTypeMind, "poison" => NwRules.SaveTypePoison, "disease" => NwRules.SaveTypeDisease, "fear" => NwRules.SaveTypeFear, "sonic" => NwRules.SaveTypeSonic,
        "acid" => NwRules.SaveTypeAcid, "fire" => NwRules.SaveTypeFire, "electricity" => NwRules.SaveTypeElectricity, "positive" => NwRules.SaveTypePositive,
        "negative" => NwRules.SaveTypeNegative, "death" => NwRules.SaveTypeDeath, "cold" => NwRules.SaveTypeCold, "divine" => NwRules.SaveTypeDivine,
        "paralysis" => NwRules.SaveTypeParalysis, "evil" => NwRules.SaveTypeEvil, "good" => NwRules.SaveTypeGood, "law" => NwRules.SaveTypeLaw, "chaos" => NwRules.SaveTypeChaos,
        "spell" => NwRules.SaveTypeSpell, _ => NwRules.SaveTypeAll,
    };

    static readonly string[] Bonuses = ["ac", "save", "attack", "dr", "skill", "feat"];

    /// <summary>One test of one creature by the aura of a row; false when the save held (or nothing was to be done).</summary>
    public bool Test(TwoDA t, int row, Creature carrier, Creature target, string effect)
    {
        string name = effect.Split(':')[0].Trim().ToLowerInvariant();
        string second = effect.Contains(':') ? effect[(effect.IndexOf(':') + 1)..].Trim() : "";
        string param = t.Get(row, "Param").Trim();
        if (name.StartsWith("script", StringComparison.Ordinal))
        {
            carrier.Locals.Objects[OwnerLocal] = carrier.Id; carrier.Locals.Objects[TargetLocal] = target.Id;
            world.Scripts?.Run(second, carrier.Id);
            return true;
        }
        int save = SaveKind(t.Get(row, "Save"));
        if (Array.IndexOf(Bonuses, name) < 0 && save >= 0)
        {
            int dc = Dc(carrier, t.Get(row, "DC"));
            if (world.System<CombatSystem>().SavingThrow(target, save, dc, SaveType(t.Get(row, "SaveType")), carrier) != 0) return false;
        }
        var k = EffectConstants.Of(world);
        switch (name)
        {
            case "fear": world.System<CombatSystem>().Frighten(carrier, target, Roll(param, Dice(4)), panic: target.TotalLevel <= 4); return true;
            case "panic": world.System<CombatSystem>().Frighten(carrier, target, Roll(param, Dice(4)), panic: true); return true;
            case "shaken": world.System<CombatSystem>().Frighten(carrier, target, Roll(param, Dice(4)), panic: false); return true;
            case "paralysis": Condition(k, carrier, target, "PARALYZE", param); return true;
            case "confusion": Condition(k, carrier, target, "CONFUSED", param); return true;
            case "daze": Condition(k, carrier, target, "DAZED", param); return true;
            case "stun": Condition(k, carrier, target, "STUNNED", param); return true;
            case "sleep": Condition(k, carrier, target, "SLEEP", param); return true;
            case "blind": Condition(k, carrier, target, "BLINDNESS", param); return true;
            case "deaf": Condition(k, carrier, target, "DEAF", param); return true;
            case "slow": Condition(k, carrier, target, "SLOW", param); return true;
            case "calm":   // request 777 item 8: calm emotions for as long as it stays in the aura (use Period "enter")
                var calm = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Supernatural, Creator = carrier.Id, SpellId = -1, Tag = CalmTag(t.Get(row, "Label"), carrier.Id) };
                calm.Ints[0] = k["VFX_DUR_MIND_AFFECTING_POSITIVE"];
                world.System<EffectSystem>().Apply(ForkConditions.MarkEffect(calm, ForkConditions.Calmed, 0, 0), k.Permanent, target, 0);
                return true;
            case "positive" or "negative": Energy(carrier, target, name == "positive", param); return true;
            case "heal" or "damage" when second is "positive" or "negative": Energy(carrier, target, second == "positive", param); return true;
            case "heal": HitPoints.Heal(world, target, Math.Max(1, Roll(param, 1))); return true;
            case "damage":
                if (ForkTemplates.Constant(k, "DAMAGE_TYPE_", second) is { } type) HitPoints.Damage(world, target, carrier.Id, Math.Max(1, Roll(param, 1)), type);
                return true;
            case "ac" or "save" or "attack" or "dr" or "skill" or "feat": Bonus(k, carrier, target, name, Roll(param, 1), t.Get(row, "Label").Trim(), second); return true;   // save:mind (request 610), skill:Perform
        }
        return false;
    }

    void Condition(EffectConstants k, Creature carrier, Creature target, string type, string param)
    {
        var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Extraordinary, Creator = carrier.Id, SpellId = -1 };
        world.System<EffectSystem>().Apply(e, k.Temporary, target, Math.Max(1, Roll(param, Dice(4))) * RoundSeconds);
    }

    /// <summary>Positive energy heals the living and hurts the undead; negative energy the other way. The points are Param (default 1d6).</summary>
    void Energy(Creature carrier, Creature target, bool positive, string param)
    {
        int points = Math.Max(1, Roll(param, Dice(6)));
        if (Undead(target) == positive) HitPoints.Damage(world, target, carrier.Id, points, positive ? CombatK.DamagePositive : CombatK.DamageNegative);
        else HitPoints.Heal(world, target, points);
    }

    /// <summary>A bonus the creature has while it is in the aura: a tagged effect of a little over a round, put back each round.</summary>
    void Bonus(EffectConstants k, Creature carrier, Creature target, string kind, int amount, string label, string second = "")
    {
        string tag = TagPrefix + label.ToUpperInvariant() + "_" + carrier.Id;
        var sys = world.System<EffectSystem>();
        foreach (var old in target.Effects.Where(e => e.Tag == tag).ToList()) sys.RemoveOnly(target, old);
        // request 675: a negative amount is a penalty (a sorrow or despair aura: Target enemy)
        bool penalty = amount < 0 && kind is "ac" or "save" or "attack" or "skill";
        if (penalty) amount = -amount;
        string way = penalty ? "_DECREASE" : "_INCREASE";
        var e = new Effect { Type = k["EFFECT_TYPE_" + (kind switch { "ac" => "AC" + way, "save" => "SAVING_THROW" + way, "attack" => "ATTACK" + way, "skill" => "SKILL" + way, "feat" => "BONUS_FEAT", _ => "DAMAGE_REDUCTION" })], SubType = k.Supernatural, Creator = carrier.Id, SpellId = -1, Tag = tag };
        switch (kind)
        {
            case "ac": e.Ints[0] = amount; e.Ints[1] = NwRules.AcDeflection; break;
            case "save": e.Ints[0] = NwRules.SaveAll; e.Ints[1] = amount; e.Ints[2] = second.Length > 0 ? SaveType(second) : NwRules.SaveTypeAll; break;
            case "skill": if (ForkTemplates.SkillRow(world, second) is not (>= 0 and var skill)) return; e.Ints[0] = skill; e.Ints[1] = amount; break;
            case "attack": e.Ints[0] = amount; e.Ints[1] = CombatK.AttackBonusMisc; break;
            case "feat": if (!int.TryParse(second, out int featRow) || featRow < 0) return; e.Ints[0] = featRow; break;   // request 610: shared evasion, shared grace: the feat itself, for the ones near
            default: e.Ints[0] = amount; e.Ints[1] = 1; break;
        }
        sys.Apply(e, k.Temporary, target, RoundSeconds + 1f);
    }
}
