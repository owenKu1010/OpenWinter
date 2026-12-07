using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 589 (template effects that only hold in some place or time, and a need that has to be met now and then; tabletop rules only):
/// fork_template_cond.2da. A row belongs to the template Template, and while every word of Cond holds the creature has the effect of Kind and Param, an effect tagged
/// OW_TCOND_ plus the template's label; when one stops holding the effect goes (looked at about once a second). Columns:
/// <list type="bullet">
/// <item>Cond, words with ";" between that must all be true, "!" in front turning a word round: area:NAME (the area's integer NAME is not 0), terrain:NAME (<see cref="Terrain"/>: Forest, Desert...),
/// daylight (outdoors by day), dark (underground, or outdoors at night), water (swimming or standing in water), fog (inside a cloud, smoke or fog area of effect), indoors (an interior area), near:RACE[,FEET],
/// wet (request 731 item 9, the dry lich's fast healing, Sandstorm: in water or still soaked, in the rain, in damp country (marsh, water, or the area's integer OW_HUMID),
/// or under a water effect: a spell with the Water descriptor, or listed "Wet" in fork_spelldesc, for the round it lands and while its area covers the creature).</item>
/// <item>Kind and Param: skill ("Hide:8;Search:-2", a skills.2da row or Label), ability ("Str:2"), ac (natural armour, a number), attack, save (all saves), regen (fast healing, points a round), speed (percent of the movement speed, negative: slower),
/// vuln ("fire:50", damage taken more of in percent), check (a number added to ability checks; request 780), dmg (a number; added to damage), cureblock (no hit points come back from healing while it holds; Param empty).</item>
/// <item>Need: instead of Cond, "need:NAME" with Period (game hours) and Penalty ("Con:1d4"): every Period hours the creature has not been fed NAME it takes the Penalty,
/// an ability penalty that stays (cured by restoration, as ability damage is). A script feeds it with <see cref="Fed"/> (OW_TemplateFed); the clock starts when the template does.</item>
/// </list>
/// </summary>
public sealed class ForkTemplateCond(World world) : IWorldSystem
{
    public const string Table = "fork_template_cond";
    public const string TagPrefix = "OW_TCOND_", FedPrefix = "OW_TCOND_FED_", NoCureLocal = "OW_TCOND_NOCURE", CheckLocal = "OW_TCOND_CHECK";
    /// <summary>"wet": the area's integer for a damp climate; on the creature, that water spells are watched for, and until when one holds.</summary>
    public const string HumidLocal = "OW_HUMID", WetWatchLocal = "OW_WET_WATCH", WetUntilLocal = "OW_WET_SPELL";
    const string WetNames = "Water,Wet";
    const float Scan = 1f, SpellRound = 6f;
    const double HourSeconds = 3600;
    float _wait;
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    public static bool On(World w) => ForkTemplates.On(w) && w.Resources.TwoDA(Table).RowCount > 0;

    /// <summary>What the check rows that hold add to the creature's ability checks.</summary>
    public static int CheckBonus(Creature c) => c.Locals.Ints.Count > 0 ? c.Locals.Ints.GetValueOrDefault(CheckLocal) : 0;

    /// <summary>Whether healing is blocked on the creature (a cureblock row holds).</summary>
    public static bool CureBlocked(Creature c) => c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(NoCureLocal) != 0;

    /// <summary>A script has fed the creature NAME: the clock of that need starts again.</summary>
    public static bool Fed(World w, Creature c, string name)
    {
        if (name.Trim().Length == 0) return false;
        string key = FedPrefix + name.Trim().ToUpperInvariant();
        c.Locals.Floats[key] = (float)w.GameTime + 0.001f; c.Locals.Touch(key);
        Sated(w, c, name.Trim());
        return true;
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < Scan) return;
        _wait = 0;
        if (!On(world)) return;
        foreach (var c in world.AllObjects.OfType<Creature>().ToList())
            if (!c.IsDead && !c.IsDestroyed && c.Area != null && c.Locals.Strings.ContainsKey(ForkTemplates.ListLocal)) Sync(c);
    }

    public void Sync(Creature c)
    {
        var t = world.Resources.TwoDA(Table);
        var k = EffectConstants.Of(world);
        var sys = world.System<EffectSystem>();
        var wanted = new Dictionary<string, List<Effect>>();
        bool noCure = false;
        int check = 0;
        var owned = ForkTemplates.Of(c);
        for (int r = 0; r < t.RowCount; r++)
        {
            string template = t.Get(r, "Template").Trim();
            if (!owned.Contains(template, StringComparer.OrdinalIgnoreCase)) continue;
            string cond = t.Get(r, "Cond").Trim();
            if (cond.StartsWith("need:", StringComparison.OrdinalIgnoreCase)) { Need(c, t, r, template, cond[5..].Trim()); continue; }
            if (!Holds(c, cond)) continue;
            string kind = t.Get(r, "Kind").Trim().ToLowerInvariant(), param = t.Get(r, "Param").Trim();
            string tag = TagPrefix + template.ToUpperInvariant();
            if (kind == "cureblock") { noCure = true; continue; }
            if (kind == "check") { check += int.TryParse(param, out int by) ? by : 0; continue; }
            foreach (var e in Make(k, c, kind, param, tag))
            {
                if (!wanted.TryGetValue(tag, out var list)) wanted[tag] = list = [];
                list.Add(e);
            }
        }
        if (noCure) { if (c.Locals.Ints.GetValueOrDefault(NoCureLocal) == 0) { c.Locals.Ints[NoCureLocal] = 1; c.Locals.Touch(NoCureLocal); } }
        else if (c.Locals.Ints.Remove(NoCureLocal)) c.Locals.Touch(NoCureLocal);
        if (check != c.Locals.Ints.GetValueOrDefault(CheckLocal))
        {
            if (check == 0) c.Locals.Ints.Remove(CheckLocal); else c.Locals.Ints[CheckLocal] = check;
            c.Locals.Touch(CheckLocal);
        }
        // Keep what is there and still wanted, add what is missing, take away what no longer holds: for every tag the creature has or is to have.
        var tags = c.Effects.Where(e => e.Tag is { } g && g.StartsWith(TagPrefix, StringComparison.Ordinal) && !g.StartsWith(DamagePrefix, StringComparison.Ordinal)).Select(e => e.Tag!).Concat(wanted.Keys).Distinct().ToList();
        foreach (var tag in tags)
        {
            var have = c.Effects.Where(e => e.Tag == tag).ToList();
            foreach (var e in wanted.GetValueOrDefault(tag) ?? [])
            {
                var same = have.FirstOrDefault(h => h.Type == e.Type && h.Ints.Take(3).SequenceEqual(e.Ints.Take(3)));
                if (same != null) { have.Remove(same); continue; }
                sys.Apply(e, k.Permanent, c, 0);
            }
            foreach (var stale in have) sys.RemoveOnly(c, stale);
        }
    }

    /// <summary>The effect tag of ability penalties a need has put on (it is not taken back by <see cref="Sync"/>).</summary>
    public const string DamagePrefix = "OW_TCOND_DMG_";

    bool Holds(Creature c, string cond)
    {
        foreach (var word in cond.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            bool not = word.StartsWith('!');
            string w = not ? word[1..].Trim() : word;
            if (Word(c, w) == not) return false;
        }
        return true;
    }

    bool Wet(Creature c)
    {
        var area = c.Area!;
        if (c.Locals.Ints.GetValueOrDefault(WetWatchLocal) == 0) { c.Locals.Ints[WetWatchLocal] = 1; c.Locals.Touch(WetWatchLocal); }
        if (SavantForm.InWater(world, c) || ForkWeatherSystem.Wet(c) || c.Locals.Ints.GetValueOrDefault(ForkWeatherSystem.WetLocal) != 0) return true;
        if (area.Locals.Ints.GetValueOrDefault(HumidLocal) != 0 || ForkTerrain.Of(world, c) is Terrain.Marsh or Terrain.Aquatic or Terrain.River or Terrain.Lake) return true;
        if (!area.IsInterior && !area.IsUnderground && WeatherSystem.Current(area, AreaSettings.Of(world, area)) == 1) return true;   // rain
        if (c.Locals.Floats.GetValueOrDefault(WetUntilLocal) > (float)world.RuleTime) return true;
        return area.Objects.OfType<AreaOfEffect>().Any(a => a.PlacedBy is { SpellId: >= 0 } by && a.EdgeDistance(c.Position) <= 0
            && ForkSpellDescriptors.Has(world, world.Get(a.Creator), by.SpellId, WetNames));
    }

    /// <summary>A spell's effect has reached a creature: a water one keeps it wet for the round (only those a "wet" row looks at).</summary>
    public static void SpellLanded(World w, Creature c, Effect e)
    {
        if (e.SpellId < 0 || c.Locals.Ints.GetValueOrDefault(WetWatchLocal) == 0 || !ForkSpellDescriptors.Has(w, w.Get(e.Creator), e.SpellId, WetNames)) return;
        c.Locals.Floats[WetUntilLocal] = (float)w.RuleTime + SpellRound;
        c.Locals.Touch(WetUntilLocal);
    }

    bool Word(Creature c, string word)
    {
        var area = c.Area!;
        int colon = word.IndexOf(':');
        string name = (colon >= 0 ? word[..colon] : word).Trim().ToLowerInvariant(), arg = colon >= 0 ? word[(colon + 1)..].Trim() : "";
        return name switch
        {
            "area" => area.Locals.Ints.GetValueOrDefault(arg) != 0,
            "terrain" => Enum.TryParse<Terrain>(arg, true, out var terrain) && ForkTerrain.Of(world, c) == terrain,
            "daylight" => !area.IsInterior && !area.IsUnderground && world.Clock.IsDay,
            "dark" => area.IsUnderground || !area.IsInterior && !world.Clock.IsDay,
            "water" => SavantForm.InWater(world, c),
            "fog" => area.Objects.OfType<AreaOfEffect>().Any(a => a.Contains(c.Position) && ForkCloudWalk.IsCloud(world, a)),   // request 780: in smoke or mist
            "indoors" => area.IsInterior,
            "wet" => Wet(c),
            "near" => Near(c, arg),
            _ => false,
        };
    }

    /// <summary>near:RACE or near:RACE,FEET (30; a racialtypes.2da row or Label; request 696): another living creature of that race or creature type that near.</summary>
    bool Near(Creature c, string arg)
    {
        var parts = arg.Split(',', StringSplitOptions.TrimEntries);
        var races = world.Resources.TwoDA("racialtypes");
        if (!int.TryParse(parts[0], out int race))
            race = Enumerable.Range(0, races.RowCount).FirstOrDefault(r => races.Get(r, "Label").Equals(parts[0], StringComparison.OrdinalIgnoreCase), -1);
        float reach = (parts.Length > 1 && int.TryParse(parts[1], out int feet) ? feet : 30) * 0.3048f;
        return race >= 0 && c.Area!.Objects.OfType<Creature>().Any(o => o != c && !o.IsDead && !o.IsDestroyed && o.IsRace(race) && System.Numerics.Vector3.Distance(o.Position, c.Position) <= reach);
    }

    IEnumerable<Effect> Make(EffectConstants k, Creature c, string kind, string param, string tag)
    {
        Effect New(string type, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = tag };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }
        string Sign(int v, string up, string down) => v >= 0 ? up : down;
        switch (kind)
        {
            case "skill":
                foreach (var pair in param.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var parts = pair.Split(':', StringSplitOptions.TrimEntries);
                    if (parts.Length == 2 && int.TryParse(parts[1], out int by) && by != 0 && ForkTemplates.SkillRow(world, parts[0]) is >= 0 and var skill)
                        yield return New(Sign(by, "SKILL_INCREASE", "SKILL_DECREASE"), skill, Math.Abs(by));
                }
                break;
            case "ability":
                foreach (var pair in param.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var parts = pair.Split(':', StringSplitOptions.TrimEntries);
                    int a = parts.Length == 2 ? Array.FindIndex(Abilities, n => string.Equals(n, parts[0], StringComparison.OrdinalIgnoreCase)) : -1;
                    if (a >= 0 && int.TryParse(parts[1], out int by) && by != 0) yield return New(Sign(by, "ABILITY_INCREASE", "ABILITY_DECREASE"), a, Math.Abs(by));
                }
                break;
            case "ac" when int.TryParse(param, out int ac) && ac != 0: yield return New(Sign(ac, "AC_INCREASE", "AC_DECREASE"), Math.Abs(ac), NwRules.AcNatural); break;
            case "attack" when int.TryParse(param, out int atk) && atk != 0: yield return New(Sign(atk, "ATTACK_INCREASE", "ATTACK_DECREASE"), Math.Abs(atk), CombatK.AttackBonusMisc); break;
            case "save" when int.TryParse(param, out int sv) && sv != 0: yield return New(Sign(sv, "SAVING_THROW_INCREASE", "SAVING_THROW_DECREASE"), NwRules.SaveAll, Math.Abs(sv), NwRules.SaveTypeAll); break;
            case "speed" when int.TryParse(param, out int sp) && sp != 0: yield return New(Sign(sp, "MOVEMENT_SPEED_INCREASE", "MOVEMENT_SPEED_DECREASE"), Math.Abs(sp)); break;
            case "dmg" when int.TryParse(param, out int dm) && dm != 0: yield return New(Sign(dm, "DAMAGE_INCREASE", "DAMAGE_DECREASE"), Math.Abs(dm), CombatK.DamageBludgeoning); break;
            case "regen" when int.TryParse(param, out int heal) && heal > 0:   // request 696: fast healing while it holds
                var fast = New("REGENERATE", heal);
                fast.Floats[0] = World.HeartbeatInterval;
                yield return fast;
                break;
            case "vuln":
                foreach (var pair in param.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var parts = pair.Split(':', StringSplitOptions.TrimEntries);
                    if (parts.Length == 2 && int.TryParse(parts[1], out int more) && more > 0 && ForkTemplates.Constant(k, "DAMAGE_TYPE_", parts[0]) is { } type)
                        yield return New("DAMAGE_IMMUNITY_DECREASE", type, more);
                }
                break;
        }
    }

    static readonly string[] Abilities = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];

    /// <summary>A need: each Period hours without being fed costs the penalty.</summary>
    void Need(Creature c, TwoDA t, int row, string template, string name)
    {
        double period = t.GetInt(row, "Period", 0) * HourSeconds;
        if (period <= 0 || name.Length == 0) return;
        string key = FedPrefix + name.ToUpperInvariant();
        if (!c.Locals.Floats.TryGetValue(key, out float fed) || fed == 0) { Fed(world, c, name); return; }
        string penalty = t.Get(row, "Penalty").Trim();
        if (penalty.StartsWith("SAVE:", StringComparison.OrdinalIgnoreCase)) { Craving(c, penalty, period, template, name, fed); return; }
        int missed = (int)((world.GameTime - fed) / period);
        if (missed <= 0) return;
        c.Locals.Floats[key] = (float)(fed + missed * period); c.Locals.Touch(key);          // the periods that passed are paid
        var parts = penalty.Split(':', StringSplitOptions.TrimEntries);
        int a = parts.Length == 2 ? Array.FindIndex(Abilities, n => string.Equals(n, parts[0], StringComparison.OrdinalIgnoreCase)) : -1;
        if (a < 0) return;
        var k = EffectConstants.Of(world);
        for (int i = 0; i < missed; i++)
        {
            int amount = Math.Max(1, Roll(parts[1]));
            var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = DamagePrefix + template.ToUpperInvariant() };
            e.Ints[0] = a; e.Ints[1] = amount;
            world.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
        }
    }

    const string StagePrefix = "OW_NEED_STAGE_", TriesPrefix = "OW_NEED_TRIES_";

    /// <summary>
    /// Request 707: Penalty "SAVE:fort:15:1:fatigue&gt;SAVE:fort:20:1:exhaust:168": each period without being fed a save (fort, ref or
    /// will) against the DC, raised by the step each time; a failure does the effect (fatigue, exhaust, or "Wis=1d6" ability damage)
    /// and goes on to the next stage, the last one repeating. A stage's own period in hours may follow its effect.
    /// </summary>
    void Craving(Creature c, string penalty, double period, string template, string name, float fed)
    {
        var stages = penalty.Split('>', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string stageKey = StagePrefix + name.ToUpperInvariant(), triesKey = TriesPrefix + name.ToUpperInvariant(), key = FedPrefix + name.ToUpperInvariant();
        for (int guard = 0; guard < 60; guard++)
        {
            int stage = Math.Min(c.Locals.Ints.GetValueOrDefault(stageKey), stages.Length - 1);
            var p = stages[stage].Split(':', StringSplitOptions.TrimEntries);
            if (p.Length < 5 || !int.TryParse(p[2], out int dc) || !int.TryParse(p[3], out int step)) return;
            double every = p.Length > 5 && int.TryParse(p[5], out int hours) && hours > 0 ? hours * HourSeconds : period;
            if (world.GameTime - fed < every) return;
            fed = (float)(fed + every);
            c.Locals.Floats[key] = fed; c.Locals.Touch(key);
            int save = p[1].ToLowerInvariant() switch { "ref" => NwRules.SaveReflex, "will" => NwRules.SaveWill, _ => NwRules.SaveFort };
            int tries = c.Locals.Ints.GetValueOrDefault(triesKey);
            c.Locals.Ints[triesKey] = tries + 1; c.Locals.Touch(triesKey);
            if (world.System<Combat.CombatSystem>().SavingThrow(c, save, dc + step * tries, NwRules.SaveTypeAll, null) != 0) continue;
            string effect = p[4];
            if (effect.Equals("fatigue", StringComparison.OrdinalIgnoreCase)) ForkFatigue.SetCause(world, c, ForkFatigue.Craving, true);
            else if (effect.Equals("exhaust", StringComparison.OrdinalIgnoreCase)) { ForkFatigue.SetCause(world, c, ForkFatigue.Craving, true); ForkFatigue.SetCause(world, c, ForkFatigue.Craving2, true); }
            else if (effect.Split('=') is [var ability, var dice] && Array.FindIndex(Abilities, n => n.Equals(ability, StringComparison.OrdinalIgnoreCase)) is >= 0 and var a)
            {
                var k = EffectConstants.Of(world);
                var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = CravingTag(template) };
                e.Ints[0] = a; e.Ints[1] = Math.Max(1, Roll(dice));
                world.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
            }
            if (stage < stages.Length - 1)
            {
                c.Locals.Ints[stageKey] = stage + 1; c.Locals.Touch(stageKey);
                c.Locals.Ints.Remove(triesKey); c.Locals.Touch(triesKey);
            }
        }
    }

    static string CravingTag(string template) => DamagePrefix + "SAVE_" + template.ToUpperInvariant();

    /// <summary>A need with saves is met: its ability damage goes, exhaustion falls to fatigue and fatigue goes (request 707).</summary>
    static void Sated(World w, Creature c, string name)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            string template = t.Get(r, "Template").Trim();
            if (!t.Get(r, "Cond").Trim().Equals("need:" + name, StringComparison.OrdinalIgnoreCase) || !ForkTemplates.Has(c, template)
                || !t.Get(r, "Penalty").Trim().StartsWith("SAVE:", StringComparison.OrdinalIgnoreCase)) continue;
            string stageKey = StagePrefix + name.ToUpperInvariant(), triesKey = TriesPrefix + name.ToUpperInvariant();
            foreach (var e in c.Effects.Where(e => e.Tag == CravingTag(template)).ToList()) w.System<EffectSystem>().RemoveOnly(c, e);
            bool exhausted = (c.Locals.Ints.GetValueOrDefault(ForkFatigue.CauseLocal) & ForkFatigue.Craving2) != 0;
            ForkFatigue.SetCause(w, c, exhausted ? ForkFatigue.Craving2 : ForkFatigue.Craving, false);
            if (exhausted) c.Locals.Ints[stageKey] = 1; else c.Locals.Ints.Remove(stageKey);
            c.Locals.Ints.Remove(triesKey);
            c.Locals.Touch(stageKey); c.Locals.Touch(triesKey);
        }
    }

    int Roll(string cell)
    {
        var m = System.Text.RegularExpressions.Regex.Match(cell.Replace(" ", ""), @"^(\d+)d(\d+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!m.Success) return int.TryParse(cell, out int n) ? n : 1;
        int sum = 0;
        for (int i = 0; i < int.Parse(m.Groups[1].Value); i++) sum += Dice(int.Parse(m.Groups[2].Value));
        return sum;
    }

    /// <summary>OW_TemplateFed (push the creature, then the need's name; pops the status, then 1 fed).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "TemplateFed")]
    static void FedCall(Nwnx.NwnxCall n)
    {
        string name = n.PopString();
        var c = n.PopObject<Creature>();
        bool ok = c != null && Fed(n.World, c, name);
        n.Push(ok ? 1 : 0);
        n.Push(c != null ? 1 : 2);
    }
}
