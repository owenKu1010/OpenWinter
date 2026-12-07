using System.Globalization;
using System.Numerics;
using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Legendary locations (request 439 A; Dungeon Master's Guide II style "legendary locations"; tabletop rules only,
/// <see cref="PnpRule.LegendLocations"/>, on unless left out). A module marks an area, a trigger or an area of effect with the string
/// local OW_LEGEND_LOC = a row Id of fork_legendloc.2da. A player who stands in it and meets the conditions earns the location's
/// reward for good: feats, a skill bonus, a skill trained for free. Rows: Id, Label, Name (strref, optional), MinLevel, Prereq (terms
/// split by ';': Level:n, Skill:id:ranks, Race:id, or the conditions of fork_feat_grant's Cond: Feat:row, Class:row:levels...),
/// Method, Hours, Minutes, Check, NoTake10, Charge, Grant.
/// <para>Method: imprison (stay in the place Hours game hours; begins by itself), meditate (a request begins it; stay Minutes game minutes,
/// then the Check is rolled), perform (a request: one Check at once), script (the module's script says it is done:
/// <see cref="Complete"/>). Check: "skill:id:dc" or "ability:id:dc" (0 Strength ... 5 Charisma); NoTake10 1 = the die is rolled.
/// Fighting, or leaving the place, cancels a run. Charge: none; one_per_week or one_per_night (the module remembers the game time of
/// the last who earned it: a new one is refused for 7 days, or for the same game day); retry_after_raise (one who failed
/// the Check may try again only when the Check's ability has gone up). The module int OW_LEGEND_LOC_SPENT_ + Id not 0: the place's
/// virtue is gone (a script sets it; the engine only reads it). A creature earns each location once (OW_LEGEND_LOC_ + Id, creature int).</para>
/// <para>Grant: items split by '|': feat:id; feat_choice:id,id,... (the player picks one whose prerequisites hold); skill_focus:skill (the
/// Skill Focus feat of that skill); focus_or_choice:skill:id,id,... (that feat, or a choice from the list when it has it already);
/// skill_bonus:skill:value[:cond]; train_free:skill (the skill can be used untrained and is trained);
/// focus_choice_train:skill,skill,... (request 725: the player picks the Skill Focus of one, and that skill becomes usable untrained);
/// no_luck (request 730: no luck rerolls for the Duration); shop_discount:percent:most (a store's price to the holder, for the Duration);
/// leadership_cha2[:itemtag] (Leadership counts the Charisma modifier twice for rogue and bard followers, while it carries the item).
/// Prereq also: anyfeat:row,row (any one of them), canspeak (not silenced or stunned).</para>
/// The client's page works from the notify "legend-loc" and the requests "legend-loc" {action: state | begin | perform | choose | abandon, feat}.
/// </summary>
public sealed partial class ForkLegendLoc : IWorldSystem
{
    public const string NotifyKind = "legend-loc", Table = "fork_legendloc";
    public const string PlaceLocal = "OW_LEGEND_LOC", EarnedPrefix = "OW_LEGEND_LOC_", SpentPrefix = "OW_LEGEND_LOC_SPENT_";
    public const string RunLocal = "OW_LEGEND_LOC_RUN", MinutesLocal = "OW_LEGEND_LOC_MINUTES", PickLocal = "OW_LEGEND_LOC_PICK", RetryPrefix = "OW_LEGEND_LOC_RETRY_";
    /// <summary>Creature ints of request 730; the _UNTIL ones are the game hour the thing ends (int.MaxValue for good).</summary>
    public const string NoLuckLocal = "OW_NO_LUCK_UNTIL", DiscountLocal = "OW_SHOP_DISCOUNT", DiscountMostLocal = "OW_SHOP_DISCOUNT_MOST",
        DiscountUntilLocal = "OW_SHOP_DISCOUNT_UNTIL", LeaderUntilLocal = "OW_LEAD_CHA2_UNTIL", LeaderTokenLocal = "OW_LEAD_CHA2_ITEM";

    /// <summary>Whether luck rerolls are closed to the creature now.</summary>
    public static bool NoLuck(World w, Creature c) => c.Locals.Ints.TryGetValue(NoLuckLocal, out int until) && HourOf(w) < until;

    /// <summary>What a store takes off this price for the creature.</summary>
    public static long Discount(World w, Creature? c, long price)
    {
        if (c == null || !c.Locals.Ints.TryGetValue(DiscountUntilLocal, out int until) || HourOf(w) >= until) return 0;
        long off = price * Math.Clamp(c.Locals.Ints.GetValueOrDefault(DiscountLocal), 0, 100) / 100;
        return c.Locals.Ints.GetValueOrDefault(DiscountMostLocal) is > 0 and var most ? Math.Min(off, most) : off;
    }

    /// <summary>Whether the creature's Leadership counts Charisma twice for rogues and bards now.</summary>
    public static bool LeadsRogues(World w, Creature c) =>
        c.Locals.Ints.TryGetValue(LeaderUntilLocal, out int until) && HourOf(w) < until
        && (c.Locals.Strings.GetValueOrDefault(LeaderTokenLocal) is not { Length: > 0 } tag
            || c.Equipment.Values.Concat(c.Inventory).Any(i => i.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)));

    static void Put(Creature c, string name, int value)
    {
        c.Locals.Ints[name] = value;
        c.Locals.Touch(name);
    }

    public const int Done = 1, NotApplicable = 0, Refused = -1, Classic = -5;

    sealed class Watch { public long Ms; public string Place = ""; public string Json = ""; }

    sealed record Row(int Index, string Id, string Label, string Name, int MinLevel, string Prereq, string Method, int Hours, int Minutes,
        string Check, bool NoTake10, string Charge, string Grant, string Duration, int Cap);

    readonly World _world;
    readonly Dictionary<uint, Watch> _watch = new();
    float _timer;

    public ForkLegendLoc(World world) { _world = world; }

    public int Order => 105;

    // ---------------------------------------------------------------------------------------------------- data

    public static bool Classic_(World w) => !w.Pnp(PnpRule.LegendLocations);

    static IEnumerable<Row> Rows(World w)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            string id = t.Get(r, "Id").Trim();
            if (id.Length == 0 || id == "****") continue;
            yield return new Row(r, id, t.Get(r, "Label"), t.Get(r, "Name"), t.GetInt(r, "MinLevel", 0), Clean(t.Get(r, "Prereq")),
                t.Get(r, "Method").Trim().ToLowerInvariant(), t.GetInt(r, "Hours", 0), t.GetInt(r, "Minutes", 0), Clean(t.Get(r, "Check")),
                t.GetInt(r, "NoTake10", 0) != 0, t.Get(r, "Charge").Trim().ToLowerInvariant(), Clean(t.Get(r, "Grant")), Clean(t.Get(r, "Duration")), t.GetInt(r, "Cap", 0));
        }
    }

    static string Clean(string s) => s.Trim() is var t && t == "****" ? "" : t;

    static Row? Find(World w, string id) => Rows(w).FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    string NameOf(Row row) => uint.TryParse(row.Name, out uint s) && _world.Resources.TlkString(s) is { Length: > 0 } n ? n : row.Label.Length > 0 ? row.Label : row.Id;

    /// <summary>The location (a row Id) the creature stands in: its area's, a trigger's or an area of effect's OW_LEGEND_LOC that is in the table. Null: none.</summary>
    public static string? Here(World w, Creature c)
    {
        if (c.Area is not { } area || w.Resources.TwoDA(Table).RowCount == 0) return null;
        foreach (var o in area.Objects)
        {
            if (o.IsDestroyed || o.Locals.Strings.Count == 0 || !o.Locals.Strings.TryGetValue(PlaceLocal, out string? id) || id.Length == 0) continue;
            bool inside = o switch { Trigger t => t.Contains(c.Position), AreaOfEffect a => a.Contains(c.Position), _ => false };
            if (inside && Find(w, id) != null) return Find(w, id)!.Id;
        }
        return area.Locals.Strings.TryGetValue(PlaceLocal, out string? whole) && Find(w, whole) is { } row ? row.Id : null;
    }

    /// <summary>The creature holds the location's reward now: earned for good (OW_LEGEND_LOC_id = 1), or earned for a time that has not run out.</summary>
    public static bool Earned(World w, Creature c, string id)
    {
        int v = c.Locals.Ints.GetValueOrDefault(EarnedPrefix + id);
        return v == 1 || v >= 2 && HourOf(w) < v - 2;
    }

    public static int HourOf(World w) => (int)(w.Clock.TotalMs / Math.Max(1, w.Clock.HourMs));

    public const string SeenPrefix = "OW_LEGEND_LOC_SEEN_";

    static string Running(Creature c) => c.Locals.Strings.GetValueOrDefault(RunLocal) ?? "";

    int Hour => HourOf(_world);

    // ---------------------------------------------------------------------------------------------------- conditions

    static int AbilityOf(string check) => check.StartsWith("ability:", StringComparison.OrdinalIgnoreCase) && check.Split(':') is { Length: 3 } p
        && int.TryParse(p[1], out int a) ? a : -1;

    bool Prereq(Creature c, Row row)
    {
        var rest = new List<string>();
        foreach (string term in row.Prereq.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] p = term.Split(':');
            switch (p[0].ToLowerInvariant())
            {
                case "level" when p.Length > 1 && int.TryParse(p[1], out int n): if (c.TotalLevel < n) return false; break;
                case "skill" when p.Length > 2 && int.TryParse(p[1], out int s) && int.TryParse(p[2], out int ranks):
                    if (CreatureRules.SkillRankBase(c, s) < ranks) return false; break;
                case "cursed": if (!Cursed(c)) return false; break;
                case "anyfeat" when p.Length > 1:
                    if (!Ints(p[1]).Any(f => CreatureRules.HasFeat(_world, c, f, ignoreUses: true))) return false; break;
                case "canspeak":
                    {
                        var k = EffectConstants.Of(_world);
                        if (c.Effects.Any(e => e.Type == k["EFFECT_TYPE_SILENCE"] || e.Type == k["EFFECT_TYPE_STUNNED"])) return false;
                        break;
                    }
                case "race" when p.Length > 1 && int.TryParse(p[1], out int race): if (c.Race != race) return false; break;
                default: rest.Add(term); break;
            }
        }
        return rest.Count == 0 || ForkBonuses.Holds(_world, c, string.Join(';', rest));
    }

    static readonly string[] HarmEffects = { "CURSE", "ABILITY_DECREASE", "ATTACK_DECREASE", "SAVING_THROW_DECREASE", "SKILL_DECREASE", "AC_DECREASE", "DAMAGE_DECREASE" };

    bool IsHarm(Effect e)
    {
        var k = EffectConstants.Of(_world);
        return e.SubType != k.Extraordinary && HarmEffects.Any(n => k["EFFECT_TYPE_" + n] is var t && t > 0 && e.Type == t);
    }

    bool Cursed(Creature c) => c.Effects.Any(IsHarm);

    /// <summary>The conditions to earn a location now, each with whether it holds and what is lacking.</summary>
    List<(string Code, bool Ok, string Need)> Checks(Creature c, Row row)
    {
        var list = new List<(string, bool, string)>
        {
            ("pnp", !Classic_(_world), "Legendary locations are for the tabletop rules"),
            ("once", !Earned(_world, c, row.Id), "You have earned this already"),
            ("level", c.TotalLevel >= row.MinLevel, $"Character level {row.MinLevel}"),
            ("prereq", Prereq(c, row), "You do not meet its requirements"),
            ("spent", _world.Module.Locals.Ints.GetValueOrDefault(SpentPrefix + row.Id) == 0, "Its virtue is gone"),
            ("cap", Holders(row) < row.Cap || row.Cap <= 0, "Too many hold its virtue already"),
            ("charge", ChargeOpen(c, row), row.Charge == "one_per_night" ? "Someone has earned it tonight" : row.Charge == "one_per_year" ? "Someone has earned it this year" : row.Charge == "one_per_week" ? "Someone has earned it this week" : "You may try again only when you have grown"),
        };
        if (row.Grant.Split('|', StringSplitOptions.RemoveEmptyEntries).Any(Chooses))
            list.Add(("choice", Choices(c, row).Count > 0, "No feat you qualify for"));
        return list;
    }

    bool ChargeOpen(Creature c, Row row)
    {
        int last = _world.Module.Locals.Ints.GetValueOrDefault(EarnedPrefix + row.Id + "_AT") - 1;
        bool open = row.Charge switch
        {
            "one_per_week" => last < 0 || Hour - last >= 7 * 24,
            "one_per_year" => last < 0 || Hour - last >= 365 * 24,
            "one_per_night" => last < 0 || Hour / 24 != last / 24,
            _ => true,
        };
        if (!open) return false;
        if (row.Charge != "retry_after_raise") return true;
        int ability = AbilityOf(row.Check);
        int failed = c.Locals.Ints.GetValueOrDefault(RetryPrefix + row.Id);
        return failed == 0 || ability < 0 || CreatureRules.AbilityScore(_world, c, ability, baseOnly: true) >= failed;
    }

    // ---------------------------------------------------------------------------------------------------- holders and time

    const string HoldSuffix = "_HOLD";

    /// <summary>The names that hold the location now (module string OW_LEGEND_LOC_id_HOLD: "name@endHour;..." , endHour 0 for good).</summary>
    List<(string Name, int End)> HolderList(Row row)
    {
        var list = new List<(string, int)>();
        foreach (string e in (_world.Module.Locals.Strings.GetValueOrDefault(EarnedPrefix + row.Id + HoldSuffix) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int at = e.LastIndexOf('@');
            if (at > 0 && int.TryParse(e.AsSpan(at + 1), out int end) && (end == 0 || end > Hour)) list.Add((e[..at], end));
        }
        return list;
    }

    static string Who(Creature c) => c.Tag.Length > 0 ? c.Tag : c.Id.ToString();

    int Holders(Row row) => HolderList(row).Count;

    void AddHolder(Creature c, Row row, int end)
    {
        if (row.Cap <= 0) return;
        var list = HolderList(row).Where(h => h.Name != Who(c)).ToList();
        list.Add((Who(c), end));
        string key = EarnedPrefix + row.Id + HoldSuffix;
        _world.Module.Locals.Strings[key] = string.Join(';', list.Select(h => h.Name.Replace(';', ',').Replace('@', ' ') + "@" + h.End));
        _world.Module.Locals.Touch(key);
    }

    /// <summary>How many hours a reward lasts: 0 for good. Duration is hours (a number), "days:NdM*NdM" (dice multiplied, in days) or "years:n".</summary>
    int Hours(Row row)
    {
        string d = row.Duration.Trim().ToLowerInvariant();
        if (d.Length == 0) return 0;
        if (d.StartsWith("years:") && int.TryParse(d[6..], out int y)) return Math.Max(0, y) * 365 * 24;
        if (d.StartsWith("days:"))
        {
            int days = 1;
            foreach (string term in d[5..].Split('*', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var q = term.Split('d');
                int n = q[0].Length == 0 ? 1 : int.TryParse(q[0], out int a) ? a : 1;
                if (q.Length == 1) days *= n;
                else if (int.TryParse(q[1], out int sides)) { int sum = 0; for (int i = 0; i < n; i++) sum += _world.System<SkillSystem>().Dice(Math.Max(1, sides)); days *= sum; }
            }
            return Math.Max(1, days) * 24;
        }
        return int.TryParse(d, out int h) ? Math.Max(0, h) : 0;
    }

    string TimedSource(Row row, string what) => $"legend/{row.Id}/t/{what}";

    /// <summary>The rewards of a time that has run out are taken back (bonuses, penalties); the creature may earn the place anew.</summary>
    void Expire(Creature c)
    {
        foreach (var row in Rows(_world))
        {
            if (row.Duration.Length == 0) continue;
            int v = c.Locals.Ints.GetValueOrDefault(EarnedPrefix + row.Id);
            if (v < 2 || Hour < v - 2) continue;
            c.Locals.Ints.Remove(EarnedPrefix + row.Id);
            c.Locals.Touch(EarnedPrefix + row.Id);
            ForkBonuses.Revoke(_world, c, $"legend/{row.Id}/t/");
            _world.MarkChanged(c);
        }
    }

    // ---------------------------------------------------------------------------------------------------- the reward

    /// <summary>The feat of feat.2da that is Skill Focus in this skill, or -1.</summary>
    public static int FocusFeat(World w, int skill)
    {
        var feats = w.Resources.TwoDA("feat");
        int master = w.Resources.TwoDA("masterfeats").Find("LABEL", "SkillFocus");
        for (int f = 0; f < feats.RowCount; f++)
            if (int.TryParse(feats.Get(f, "MASTERFEAT"), out int m) && m == master && master >= 0 && feats.GetInt(f, "REQSKILL", -1) == skill) return f;
        return -1;
    }

    static IEnumerable<int> Ints(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => int.TryParse(s, out int n) ? n : -1).Where(n => n >= 0);

    static bool Chooses(string grant) => grant.Trim() is var g && (g.StartsWith("feat_choice:", StringComparison.OrdinalIgnoreCase)
        || g.StartsWith("focus_choice_train:", StringComparison.OrdinalIgnoreCase));

    bool CanTake(Creature c, int feat) => !c.Feats.Contains(feat) && ProgressionRules.FeatPrerequisiteErrors(_world, c, feat, c.Feats).Count == 0;

    List<int> Choices(Creature c, Row row)
    {
        var list = new List<int>();
        foreach (string g in row.Grant.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] p = g.Split(':');
            if (p[0].Equals("feat_choice", StringComparison.OrdinalIgnoreCase) && p.Length > 1) list.AddRange(Ints(p[1]));
            else if (p[0].Equals("focus_choice_train", StringComparison.OrdinalIgnoreCase) && p.Length > 1)
                list.AddRange(Ints(p[1]).Select(s => FocusFeat(_world, s)).Where(x => x >= 0));
            else if (p[0].Equals("focus_or_choice", StringComparison.OrdinalIgnoreCase) && p.Length > 2 && int.TryParse(p[1], out int skill)
                && FocusFeat(_world, skill) is var focus and >= 0 && c.Feats.Contains(focus)) list.AddRange(Ints(p[2]));
        }
        return list.Distinct().Where(f => CanTake(c, f)).ToList();
    }

    /// <summary>Gives what a location gives, except the feat to be chosen. True when a choice is still to be made.</summary>
    bool Reward(Creature c, Row row)
    {
        bool choose = false;
        foreach (string g in row.Grant.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] p = g.Split(':');
            bool seen = c.Locals.Ints.GetValueOrDefault(SeenPrefix + row.Id) != 0;
            switch (p[0].ToLowerInvariant())
            {
                case "feat" when p.Length > 1 && int.TryParse(p[1], out int feat): if (!c.Feats.Contains(feat)) c.Feats.Add(feat); break;
                case "skill_focus" when p.Length > 1 && int.TryParse(p[1], out int skill) && FocusFeat(_world, skill) is var f and >= 0:
                    if (!c.Feats.Contains(f)) c.Feats.Add(f); break;
                case "feat_choice" or "focus_choice_train": if (!seen) choose = true; break;
                case "no_luck": Put(c, NoLuckLocal, Until(row)); break;
                case "shop_discount" when p.Length > 1 && int.TryParse(p[1], out int percent):
                    Put(c, DiscountLocal, percent);
                    Put(c, DiscountMostLocal, p.Length > 2 && int.TryParse(p[2], out int most) ? most : 0);
                    Put(c, DiscountUntilLocal, Until(row));
                    break;
                case "leadership_cha2":
                    Put(c, LeaderUntilLocal, Until(row));
                    c.Locals.Strings[LeaderTokenLocal] = p.Length > 1 ? p[1] : "";
                    c.Locals.Touch(LeaderTokenLocal);
                    break;
                case "focus_or_choice" when p.Length > 2 && int.TryParse(p[1], out int sk) && FocusFeat(_world, sk) is var ff and >= 0:
                    if (!c.Feats.Contains(ff)) c.Feats.Add(ff); else if (!seen) choose = true; break;
                case "skill_bonus" when p.Length > 2 && int.TryParse(p[1], out int s) && int.TryParse(p[2], out int value):
                    ForkBonuses.Grant(_world, c, row.Duration.Length > 0 ? TimedSource(row, "skill" + s) : $"legend/{row.Id}/skill{s}", $"Skill:{s}", "untyped", value, p.Length > 3 && p[3].Length > 0 ? "Keep;" + string.Join(':', p.Skip(3)) : "Keep"); break;
                case "bonus" when p.Length > 2 && int.TryParse(p[2], out int amount):
                    // bonus:item:value[:type], an item written with '.' for ':' (Skill.8, Check.All), a penalty with a negative value; lasts as long as the Duration
                    ForkBonuses.Grant(_world, c, row.Duration.Length > 0 ? TimedSource(row, p[1]) : $"legend/{row.Id}/{p[1]}", p[1].Replace('.', ':'), p.Length > 3 ? p[3] : "untyped", amount, "Keep"); break;
                case "reroll" when p.Length > 1 && int.TryParse(p[1], out int times):
                    {
                        int hours = Hours(row);
                        for (int i = 0; i < Math.Min(times, 20); i++)
                            _world.System<EffectSystem>().Apply(ForkOnceEffect.RerollOnce(_world, p.Length > 2 && int.TryParse(p[2], out int kinds) ? kinds : ForkOnceEffect.AllKinds),
                                hours > 0 ? EffectConstants.Of(_world).Temporary : EffectConstants.Of(_world).Permanent, c, hours * 3600f);
                        break;
                    }
                case "break_curse": _world.System<EffectSystem>().RemoveWhere(c, IsHarm); break;
                case "train_free" when p.Length > 1 && int.TryParse(p[1], out int t):
                    ForkBonuses.Grant(_world, c, $"legend/{row.Id}/trained{t}", $"Trained:{t}", "untyped", 1, "Keep"); break;
            }
        }
        return choose;
    }

    int Until(Row row) => Hours(row) is > 0 and var hours ? Hour + hours : int.MaxValue;

    void Finish(Creature c, Row row)
    {
        int hours = Hours(row);
        c.Locals.Ints[EarnedPrefix + row.Id] = hours > 0 ? Hour + hours + 2 : 1;
        c.Locals.Ints[SeenPrefix + row.Id] = 1;
        c.Locals.Touch(EarnedPrefix + row.Id); c.Locals.Touch(SeenPrefix + row.Id);
        AddHolder(c, row, hours > 0 ? Hour + hours : 0);
        c.Locals.Ints.Remove(RetryPrefix + row.Id);
        if (row.Charge is "one_per_week" or "one_per_night" or "one_per_year")
        {
            _world.Module.Locals.Ints[EarnedPrefix + row.Id + "_AT"] = Hour + 1;
            _world.Module.Locals.Touch(EarnedPrefix + row.Id + "_AT");
        }
        Clear(c);
        _world.MarkChanged(c);
        CreatureRules.SyncHitPoints(_world, c);
        _world.Output?.SendMessage(c, $"{NameOf(row)}: the legend is yours.");
    }

    static void Clear(Creature c)
    {
        foreach (var name in new[] { RunLocal, PickLocal }) c.Locals.Strings.Remove(name);
        c.Locals.Ints.Remove(PickLocal);
        c.Locals.Floats.Remove(MinutesLocal);
        c.Locals.Touch(RunLocal); c.Locals.Touch(MinutesLocal);
    }

    /// <summary>The conditions are met and the check (if any) passed: gives the reward, or asks for the choice.</summary>
    void Succeed(Creature c, Row row)
    {
        if (Reward(c, row))
        {
            c.Locals.Strings[RunLocal] = row.Id;
            c.Locals.Ints[PickLocal] = 1;
            c.Locals.Touch(RunLocal); c.Locals.Touch(PickLocal);
            Send(_world, c);
            return;
        }
        Finish(c, row);
        Send(_world, c);
    }

    bool Roll(Creature c, Row row)
    {
        string[] p = row.Check.Split(':');
        if (p.Length == 3 && p[0].Equals("chance", StringComparison.OrdinalIgnoreCase) && int.TryParse(p[1], out int sides) && int.TryParse(p[2], out int bad))
        {
            int die = _world.System<SkillSystem>().Dice(Math.Max(1, sides));
            _world.Output?.SendMessage(c, $"Roll: {die}");
            return die != bad;
        }
        if (p.Length != 3 || !int.TryParse(p[1], out int id) || !int.TryParse(p[2], out int dc)) return true;
        bool skill = p[0].Equals("skill", StringComparison.OrdinalIgnoreCase);
        if (skill && !row.NoTake10) return _world.System<SkillSystem>().Check(c, id, dc).Success;
        if (skill)
        {
            var r = _world.System<SkillSystem>().Roll(c, id);
            _world.System<SkillSystem>().Report(c, r with { Dc = dc, Success = r.Roll + r.Bonus >= dc });
            return r.Roll + r.Bonus >= dc;
        }
        int roll = _world.System<SkillSystem>().Dice(20) + CreatureRules.AbilityModifier(_world, c, id);
        _world.Output?.SendMessage(c, $"Check: {roll} vs DC {dc}");
        return roll >= dc;
    }

    /// <summary>The check of a run (or of a perform request) is made: success rewards, failure may bar a retry.</summary>
    void Attempt(Creature c, Row row)
    {
        if (Roll(c, row)) { Succeed(c, row); return; }
        if (row.Charge == "retry_after_raise" && AbilityOf(row.Check) is >= 0 and var a)
        {
            c.Locals.Ints[RetryPrefix + row.Id] = CreatureRules.AbilityScore(_world, c, a, baseOnly: true) + 1;
            c.Locals.Touch(RetryPrefix + row.Id);
        }
        Clear(c);
        _world.Output?.SendMessage(c, $"{NameOf(row)}: you fail, and the place gives you nothing.");
        Send(_world, c);
    }

    // ---------------------------------------------------------------------------------------------------- actions

    /// <summary>A script says the creature has done what the location asks (its Method must be script); conditions are checked as always.</summary>
    public int Complete(Creature c, string id)
    {
        if (Classic_(_world)) return Classic;
        if (Find(_world, id) is not { } row || row.Method != "script" || c.IsDead || c.IsDestroyed) return NotApplicable;
        if (Checks(c, row).Any(k => !k.Ok && k.Code != "choice") || Choices(c, row).Count == 0 && row.Grant.Split('|').Any(Chooses)) return Refused;
        Succeed(c, row);
        return Done;
    }

    /// <summary>Begins a run (meditate), or does the one check at once (perform). Null when it goes on; else the reason it is refused.</summary>
    public string? Begin(Creature c, bool perform)
    {
        if (Classic_(_world)) return "classic";
        if (Here(_world, c) is not { } id || Find(_world, id) is not { } row) return "nowhere";
        if (Running(c).Length > 0) return "busy";
        if (Checks(c, row).Any(k => !k.Ok)) return "conditions";
        if (perform)
        {
            if (row.Method != "perform") return "method";
            Attempt(c, row);
            return null;
        }
        if (row.Method is not ("meditate" or "imprison")) return "method";
        c.Locals.Strings[RunLocal] = row.Id;
        c.Locals.Floats[MinutesLocal] = 0;
        c.Locals.Touch(RunLocal); c.Locals.Touch(MinutesLocal);
        if (_watch.TryGetValue(c.Id, out var seen)) seen.Ms = _world.Clock.TotalMs;      // time counts from now
        return null;
    }

    /// <summary>Whether the creature holds the location's reward now (for scripts and the effects the engine does not apply by itself: attitudes, leadership and the like).</summary>
    public static bool Has(World w, Creature c, string id) => Earned(w, c, id);

    public bool Pick(Creature c, int feat)
    {
        if (c.Locals.Ints.GetValueOrDefault(PickLocal) == 0 || Find(_world, Running(c)) is not { } row || !Choices(c, row).Contains(feat)) return false;
        c.Feats.Add(feat);
        // request 725: the skill whose focus was picked can be used untrained
        foreach (var p in row.Grant.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(g => g.Split(':')))
            if (p.Length > 1 && p[0].Equals("focus_choice_train", StringComparison.OrdinalIgnoreCase))
                foreach (int skill in Ints(p[1]).Where(s => FocusFeat(_world, s) == feat))
                    ForkBonuses.Grant(_world, c, $"legend/{row.Id}/trained{skill}", $"Trained:{skill}", "untyped", 1, "Keep");
        Finish(c, row);
        return true;
    }

    public bool Abandon(Creature c)
    {
        if (Running(c).Length == 0) return false;
        Clear(c);
        _watch.Remove(c.Id);
        return true;
    }

    // ---------------------------------------------------------------------------------------------------- state

    public static Dictionary<string, object?> Describe(World w, Creature c)
    {
        var d = new Dictionary<string, object?>();
        var self = w.System<ForkLegendLoc>();
        if (Classic_(w)) { d["stage"] = "classic"; return d; }
        string run = Running(c);
        string? here = Here(w, c);
        if (Find(w, run.Length > 0 ? run : here ?? "") is not { } row) { d["stage"] = "none"; return d; }
        d["id"] = row.Id;
        // request 763: what only the engine's own scene offers
        if (self.TrialOpen(c)) d["trial"] = true;
        if (Inside(c).Length > 0 && run.Length > 0 && row.Method == "imprison") d["endure"] = true;
        d["name"] = self.NameOf(row);
        d["method"] = row.Method;
        d["hours"] = row.Hours;
        d["minutes"] = row.Minutes;
        d["check"] = row.Check;
        d["noTake10"] = row.NoTake10;
        d["charge"] = row.Charge;
        d["earned"] = Earned(w, c, row.Id);
        d["cap"] = row.Cap;
        d["holders"] = self.Holders(row);
        d["duration"] = row.Duration;
        if (c.Locals.Ints.GetValueOrDefault(PickLocal) != 0)
        {
            d["stage"] = "choose";
            d["choices"] = self.Choices(c, row).Select(f => new { feat = f, name = ForkDragonRite.FeatName(w, f) }).ToList();
        }
        else if (run.Length > 0)
        {
            d["stage"] = "running";
            d["done"] = c.Locals.Floats.GetValueOrDefault(MinutesLocal);
            d["need"] = row.Method == "imprison" ? row.Hours * 60 : row.Minutes;
        }
        else
        {
            d["stage"] = "check";
            d["checks"] = self.Checks(c, row).Select(k => new { code = k.Code, ok = k.Ok, need = k.Ok ? "" : k.Need }).ToList();
        }
        return d;
    }

    public static void Send(World w, Creature c)
    {
        if (!c.HasPlayer) return;
        var data = Describe(w, c);
        if (w.System<ForkLegendLoc>()._watch.TryGetValue(c.Id, out var seen)) seen.Json = JsonSerializer.Serialize(data);
        w.Output?.Notify(NotifyKind, c, data, c);
    }

    // ---------------------------------------------------------------------------------------------------- time

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0 || _world.Output == null) return;
        _timer = 1f;
        if (_world.Resources.TwoDA(Table).RowCount == 0) return;
        var live = new HashSet<uint>();
        foreach (var pc in _world.ConnectedPCs.ToList())
        {
            if (pc.IsDestroyed || pc.IsDMAvatar || !pc.HasPlayer) continue;
            live.Add(pc.Id);
            Duel(pc);
            Tick(pc);
        }
        foreach (var id in _watch.Keys.ToList()) if (!live.Contains(id)) _watch.Remove(id);
    }

    /// <summary>One look at a player: a run goes on while it stands in the place and does not fight; a place newly entered or left is announced.</summary>
    public void Tick(Creature c)
    {
        if (Classic_(_world)) return;
        long now = _world.Clock.TotalMs;
        bool fresh = !_watch.TryGetValue(c.Id, out var s);
        s ??= _watch[c.Id] = new Watch { Ms = now };
        long passed = Math.Max(0, now - s.Ms);
        s.Ms = now;
        if (c.IsDead || c.Area == null) return;
        Expire(c);
        string here = Here(_world, c) ?? "", run = Running(c);
        if (run.Length > 0 && c.Locals.Ints.GetValueOrDefault(PickLocal) == 0)
        {
            if (!run.Equals(here, StringComparison.OrdinalIgnoreCase) || _world.System<SkillSystem>().InCombat(c))
            {
                Clear(c);
                _world.Output?.SendMessage(c, "You are interrupted: the rite is lost.");
                s.Place = here;
                Send(_world, c);
                return;
            }
            if (Find(_world, run) is not { } row) { Clear(c); return; }
            double minutes = c.Locals.Floats.GetValueOrDefault(MinutesLocal) + passed * 60.0 / Math.Max(1, _world.Clock.HourMs);
            c.Locals.Floats[MinutesLocal] = (float)minutes;
            c.Locals.Touch(MinutesLocal);
            if (minutes >= (row.Method == "imprison" ? row.Hours * 60 : row.Minutes))
            {
                if (row.Method == "imprison" && row.Check.Length == 0) Succeed(c, row); else Attempt(c, row);
                return;
            }
            if (JsonSerializer.Serialize(Describe(_world, c)) != s.Json) Send(_world, c);
            return;
        }
        if (here != s.Place || fresh && here.Length > 0)
        {
            s.Place = here;
            if (here.Length > 0 && Find(_world, here) is { Method: "imprison" } cell && Checks(c, cell).All(k => k.Ok)) Begin(c, false);
            Send(_world, c);
        }
        // the engine's scene offers its trial again after a day: the page follows
        else if (here.Length > 0 && Inside(c).Length > 0 && JsonSerializer.Serialize(Describe(_world, c)) != s.Json) Send(_world, c);
    }

    // ---------------------------------------------------------------------------------------------------- requests

    [ClientRequest(NotifyKind)]
    static void Ask(Request r)
    {
        var sys = r.World.System<ForkLegendLoc>();
        string? refused = r.Str("action").ToLowerInvariant() switch
        {
            "begin" => sys.Begin(r.Player, false),
            "perform" => sys.Begin(r.Player, true),
            "choose" => sys.Pick(r.Player, r.Int("feat", -1)) ? null : "choice",
            "abandon" => sys.Abandon(r.Player) ? null : "nothing",
            "trial" => sys.Trial(r.Player) ? null : "trial",
            "endure" => sys.Endure(r.Player) ? null : "nothing",
            _ => null,
        };
        if (refused != null) r.World.Output?.SendMessage(r.Player, "You can't do that here.");
        Send(r.World, r.Player);
    }
}
