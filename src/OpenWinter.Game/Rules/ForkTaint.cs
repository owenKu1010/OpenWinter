using System.Globalization;
using OpenWinter.Game.Capabilities;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 731 item 11: taint (Heroes of Horror chapter 4). Two tracks of points: corruption of the body (measured against
/// Constitution) and depravity of the mind (against Wisdom). The thresholds of table 4-1 give mild, moderate and severe taint;
/// a stage held for 24 hours brings its symptom (tables 4-2 and 4-3: one d10 row per track, each stage the next column) and can
/// then only be lowered by atonement, wish or miracle. Past severe the character is lost. The evil subtype and the undead take
/// no harm and count as having Charisma/2 (+1 undead, +2 outsider). Tabletop rules only.
/// Symptoms that are numbers are given as bonuses; the others only set the creature int OW_TAINT_C|D + stage + _ + row for
/// scripts. fork_taint.2da (Kind C|D, Row, Stage, Grants) replaces a symptom's numbers.
/// </summary>
public sealed class ForkTaint : IWorldSystem
{
    public const int Corruption = 0, Depravity = 1;
    public const int Clean = 0, Mild = 1, Moderate = 2, Severe = 3, Lost = 4;
    /// <summary>How points are taken away: an ordinary cure stops at the stage that has set in; atonement doesn't; wish and miracle take a whole stage.</summary>
    public const int Cure = 0, Atonement = 1, Wish = 2;
    public const string Table = "fork_taint";
    public const string SymptomEvent = "OW_ON_TAINT_SYMPTOM", LostEvent = "OW_ON_TAINT_LOST";
    public const string CorruptionLocal = "OW_CORRUPTION", DepravityLocal = "OW_DEPRAVITY", LostLocal = "OW_TAINT_LOST";
    /// <summary>Followed by C or D: the stage set in, the row of its table, (and the stage) the hour a stage was reached.</summary>
    public const string StagePrefix = "OW_TAINT_STAGE_", RowPrefix = "OW_TAINT_ROW_", SincePrefix = "OW_TAINT_SINCE_";
    const string SymptomPrefix = "OW_TAINT_", SpellPrefix = "OW_TAINT_SPELL_", Source = "taint/";
    const int SettleHours = 24;

    static readonly string[] Letter = ["C", "D"];
    static string PointsLocal(int kind) => kind == Corruption ? CorruptionLocal : DepravityLocal;

    readonly World _w;
    HashSet<uint>? _tainted;
    float _timer;

    public ForkTaint(World w) => _w = w;
    public int Order => 105;

    HashSet<uint> Tainted => _tainted ??= _w.AllObjects.OfType<Creature>()
        .Where(c => c.Locals.Ints.GetValueOrDefault(CorruptionLocal) > 0 || c.Locals.Ints.GetValueOrDefault(DepravityLocal) > 0).Select(c => c.Id).ToHashSet();

    // ------------------------------------------------------------------ the numbers

    static int Get(Creature c, string local) => c.Locals.Ints.GetValueOrDefault(local);

    static void Set(Creature c, string local, int value)
    {
        if (value == 0) c.Locals.Ints.Remove(local); else c.Locals.Ints[local] = value;
        c.Locals.Touch(local);
    }

    /// <summary>The evil subtype and the undead: no harm from taint.</summary>
    public static bool Immune(World w, Creature c) => CreatureRules.CreatureType(w, c) == "Undead" || ForkRaceGaps.HasSubtype(w, c, "Evil");

    public static int Points(World w, Creature c, int kind)
    {
        if (!Immune(w, c)) return Get(c, PointsLocal(kind));
        string type = CreatureRules.CreatureType(w, c);
        return CreatureRules.AbilityScore(w, c, NwRules.AbilityCha) / 2 + (type == "Undead" ? 1 : type == "Outsider" ? 2 : 0);
    }

    /// <summary>The most points still in the stage (table 4-1; the row is the score in steps of four).</summary>
    public static int Top(int score, int stage)
    {
        int r = Math.Max(0, (score - 1) / 4);
        return stage switch { Clean => 0, Mild => 2 * r + 1, Moderate => 6 * r + 5, Severe => 14 * r + 13, _ => int.MaxValue };
    }

    // the unmodified score: a symptom that lowers it would otherwise push the character further on by itself
    static int Score(World w, Creature c, int kind) => CreatureRules.AbilityScore(w, c, kind == Corruption ? NwRules.AbilityCon : NwRules.AbilityWis, baseOnly: true);

    public static int StageFor(int score, int points)
    {
        for (int s = Clean; s < Lost; s++)
            if (points <= Top(score, s)) return s;
        return Lost;
    }

    public static int Stage(World w, Creature c, int kind) => StageFor(Score(w, c, kind), Points(w, c, kind));

    // ------------------------------------------------------------------ getting and losing it

    /// <summary>
    /// Gains points (a save against <paramref name="saveDc"/>, Fortitude or Will, avoids them; 0: none). Returns what was gained.
    /// Gaining past the ability's modifier brings a save: sickened or nauseated, dazed or stunned, for 1d4 rounds.
    /// </summary>
    public int Gain(Creature c, int kind, int points, int saveDc = 0, GameObject? from = null)
    {
        if (kind is not (Corruption or Depravity) || points <= 0 || c.IsDead || !ForkRaceGaps.Tabletop(_w) || Immune(_w, c)) return 0;
        int save = kind == Corruption ? NwRules.SaveFort : NwRules.SaveWill;
        if (saveDc > 0 && CreatureRules.RollSave(_w, c, save, saveDc, NwRules.SaveTypeAll, from) != CreatureRules.SaveFailed) return 0;
        int total = Get(c, PointsLocal(kind)) + points;
        Set(c, PointsLocal(kind), total);
        Tainted.Add(c.Id);
        Tell(c, kind == Corruption ? $"肉体腐败 +{points}（共 {total}）。" : $"精神堕落 +{points}（共 {total}）。");
        if (Stage(_w, c, kind) == Lost) { Fall(c, kind, from); return points; }
        Settle(c, kind);
        int modifier = (CreatureRules.AbilityScore(_w, c, kind == Corruption ? NwRules.AbilityCon : NwRules.AbilityWis) - 10) >> 1;
        if (total > modifier)
        {
            bool saved = CreatureRules.RollSave(_w, c, save, 15 + total, NwRules.SaveTypeAll, from) != CreatureRules.SaveFailed;
            Shock(c, kind, saved);
        }
        return points;
    }

    void Shock(Creature c, int kind, bool saved)
    {
        var k = EffectConstants.Of(_w);
        var effects = _w.System<EffectSystem>();
        float seconds = 6f * _w.System<Combat.CombatSystem>().Dice.Roll(4);
        Effect Make(string type, params int[] ints)
        {
            var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Extraordinary, Creator = c.Id };
            for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }
        void Apply(Effect e) => effects.Apply(e, k.Temporary, c, seconds);
        if (kind == Depravity) { Apply(Make(saved ? "DAZED" : "STUNNED")); return; }
        if (!saved)
        {
            var nauseated = Make("DAZED");
            nauseated.Tag = Combat.CombatSystem.NauseatedTag;
            Apply(nauseated);
            return;
        }
        Apply(ForkConditions.MarkEffect(Make("ATTACK_DECREASE", 2, Combat.CombatK.AttackBonusMisc), ForkConditions.Sickened, 0, 0));
        Apply(ForkConditions.MarkEffect(Make("SAVING_THROW_DECREASE", NwRules.SaveAll, 2, NwRules.SaveTypeAll), ForkConditions.Sickened, 0, 0));
        Apply(ForkConditions.MarkEffect(Make("SKILL_DECREASE", NwRules.SkillAll, 2), ForkConditions.Sickened, 0, 0));
    }

    // past severe: the body dies (to rise a tainted minion), the mind is gone for good (a tainted raver); the module does the rest
    void Fall(Creature c, int kind, GameObject? from)
    {
        Set(c, LostLocal, kind + 1);
        Tell(c, kind == Corruption ? "肉体彻底腐败了。" : "你彻底疯狂了。");
        NwnxEvent.Begin(_w, LostEvent, c)?.Add("KIND", kind).Fire();
        if (kind == Corruption && !c.IsDead) HitPoints.Kill(_w, c, from?.Id ?? GameObject.InvalidId, false, -1);
    }

    /// <summary>Takes points away. Returns how many went.</summary>
    public int Reduce(Creature c, int kind, int points, int how = Cure)
    {
        if (kind is not (Corruption or Depravity) || !ForkRaceGaps.Tabletop(_w)) return 0;
        int have = Get(c, PointsLocal(kind));
        if (have <= 0) return 0;
        int score = Score(_w, c, kind), set = Get(c, StagePrefix + Letter[kind]);
        int left;
        if (how == Wish) left = Math.Min(have, Top(score, Math.Max(Clean, StageFor(score, have) - 1)));
        else
        {
            if (points <= 0) return 0;
            left = Math.Max(0, have - points);
            if (how == Cure && set > Clean) left = Math.Max(left, Math.Min(have, Top(score, set - 1) + 1));
        }
        Set(c, PointsLocal(kind), left);
        Settle(c, kind);
        if (left < have) Tell(c, kind == Corruption ? $"肉体腐败减少到 {left}。" : $"精神堕落减少到 {left}。");
        return have - left;
    }

    // notes when each stage was reached, takes back what is no longer there
    void Settle(Creature c, int kind)
    {
        string letter = Letter[kind];
        int stage = StageFor(Score(_w, c, kind), Get(c, PointsLocal(kind)));
        long now = _w.Clock.TotalHours;
        for (int s = Mild; s <= Severe; s++)
        {
            string since = SincePrefix + letter + s;
            if (stage >= s) { if (Get(c, since) == 0) Set(c, since, (int)now + 1); }
            else Set(c, since, 0);
        }
        if (Get(c, StagePrefix + letter) > stage) { Set(c, StagePrefix + letter, Math.Min(stage, Severe)); if (stage == Clean) Set(c, RowPrefix + letter, 0); Show(c); }
    }

    /// <summary>The stages held for 24 hours bring their symptoms.</summary>
    public void Check(Creature c)
    {
        if (!ForkRaceGaps.Tabletop(_w) || Immune(_w, c)) return;
        for (int kind = Corruption; kind <= Depravity; kind++)
        {
            string letter = Letter[kind];
            int set = Get(c, StagePrefix + letter);
            for (int s = set + 1; s <= Severe; s++)
            {
                int since = Get(c, SincePrefix + letter + s);
                if (since == 0 || _w.Clock.TotalHours - (since - 1) < SettleHours) break;
                if (Get(c, RowPrefix + letter) == 0) Set(c, RowPrefix + letter, _w.System<Combat.CombatSystem>().Dice.Roll(10));
                Set(c, StagePrefix + letter, s);
                int row = Get(c, RowPrefix + letter);
                Show(c);
                Tell(c, $"污化症状显现：{Names[kind][row - 1][s - 1]}。");
                NwnxEvent.Begin(_w, SymptomEvent, c)?.Add("KIND", kind).Add("STAGE", s).Add("ROW", row).Fire();
            }
        }
    }

    void Tell(Creature c, string text)
    {
        if (c.HasPlayer) _w.Output?.SendMessage(c, text);
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = 6f;
        foreach (uint id in Tainted.ToArray())
        {
            if (_w.Get(id) is not Creature { IsDestroyed: false } c) { _tainted!.Remove(id); continue; }
            if (!c.IsDead) Check(c);
        }
    }

    // ------------------------------------------------------------------ the symptoms

    static readonly string[][][] Names =
    [
        [
            ["白内障", "嘴唇萎缩", "巫妖之眼"], ["耳鸣", "指间融合", "血肉纠结"], ["牙龈肿胀", "骨骼硬化", "巨大肿胀"], ["膝外翻", "关节痛", "佝偻"], ["富态", "伤痕累累", "蠕虫巢"],
            ["腐败体味", "面瘫", "烂鼻症"], ["中风", "痉挛", "重铸头颅"], ["皮肤化脓", "血喷", "内部腐败"], ["皮肤褶皱", "厚皮症", "皮藓"], ["呼吸急促", "慢性病", "肺穿孔"],
        ],
        [
            ["侵略性", "背叛者", "杀人狂"], ["兽性", "发狂", "反复无常"], ["强迫症", "歇斯底里", "麻木不仁"], ["精神过敏", "胆小如鼠", "懦夫"], ["无所适从", "幻视", "偏执狂"],
            ["轻度恐惧症", "中度恐惧症", "重度恐惧症"], ["不拘小节", "心不在焉", "鬼迷心窍"], ["固执己见", "唯我论者", "唯我独尊"], ["预知梦", "妄想心音", "自闭症"], ["阿谀奉承", "意志薄弱", "宿命论者"],
        ],
    ];

    // item=value pairs: OW_Grant's items, and XxxSkills for every skill of that ability, HPPerHD for hit points by Hit Dice
    static readonly string[][][] Grants =
    [
        [
            ["", "ChaSkills=-2;Check:Cha=-2", ""],
            ["Skill:Listen=-2", "Attack=-2", "HPPerHD=-1"],
            ["", "Str=2;Dex=-4", "AC=-2"],
            ["Speed=-10", "Reflex=-3", "Dex=-2"],
            ["", "StrSkills=-1;ChaSkills=-1;Check:Str=-1;Check:Cha=-1", "Str=-2;ChaSkills=-2;Check:Cha=-2;Skill:Intimidate=4"],
            ["Skill:AnimalEmpathy=-2;Skill:Ride=-2", "ChaSkills=-1;Check:Cha=-1;Skill:Bluff=2", "Cha=-2"],
            ["Attack|Ranged=-2", "Initiative=-4", "Wis=-2;Int=-2;Will=-3"],
            ["Skill:SleightOfHand=-2;Skill:Climb=-2;Skill:EscapeArtist=2", "", "Con=-2"],
            ["Skill:Persuade=-2;Skill:Perform=-2", "AC=1;DexSkills=-2;Check:Dex=-2", "StrSkills=-2;DexSkills=-2;ConSkills=-2;Check:Str=-2;Check:Dex=-2;Check:Con=-2"],
            ["", "Fortitude=-3", "Str=-1;Dex=-1;Con=-1"],
        ],
        [
            ["AC=-1", "", ""],
            ["Skill:AnimalEmpathy=3;Skill:Ride=2;ChaSkills=-1;Check:Cha=-1", "IntSkills=-2;Check:Int=-2", ""],
            ["", "", "Wis=-2"],
            ["", "", ""],
            ["", "Initiative=-6", ""],
            ["", "", ""],
            ["ChaSkills=-2;Check:Cha=-2", "AllSkills=-2", "Attack|Align:Evil=-4"],
            ["", "", ""],
            ["", "WisSkills=-2;Check:Wis=-2", "Cha=-2;Wis=-2"],
            ["Skill:Listen=-2;Skill:Spot=-2", "Will=-3", "AllSaves=-3"],
        ],
    ];

    string GrantsOf(int kind, int row, int stage)
    {
        var t = _w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Kind").Equals(Letter[kind], StringComparison.OrdinalIgnoreCase) && t.GetInt(r, "Row", 0) == row && t.GetInt(r, "Stage", 0) == stage)
                return t.Get(r, "Grants");
        return Grants[kind][row - 1][stage - 1];
    }

    // the bonuses and the marks of every symptom the creature now has
    void Show(Creature c)
    {
        foreach (var name in c.Locals.Ints.Keys.Where(n => n.Length > 10 && n.StartsWith(SymptomPrefix, StringComparison.Ordinal) && n[SymptomPrefix.Length] is 'C' or 'D' && char.IsDigit(n[SymptomPrefix.Length + 1])).ToList())
            Set(c, name, 0);
        var want = new List<(string Source, string Item, string Type, int Value)>();
        var skills = _w.Resources.TwoDA("skills");
        for (int kind = Corruption; kind <= Depravity; kind++)
        {
            int row = Get(c, RowPrefix + Letter[kind]), set = Get(c, StagePrefix + Letter[kind]);
            if (row is < 1 or > 10) continue;
            for (int stage = Mild; stage <= Math.Min(set, Severe); stage++)
            {
                Set(c, SymptomPrefix + Letter[kind] + stage + "_" + row, 1);
                string source = Source + Letter[kind] + stage + "/";
                foreach (string one in GrantsOf(kind, row, stage).Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    int at = one.IndexOf('=');
                    if (at < 0 || !int.TryParse(one[(at + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) continue;
                    string item = one[..at];
                    if (item == "HPPerHD") want.Add((source + item, "HP", "untyped", value * c.TotalLevel));
                    else if (item.Length == "StrSkills".Length && item.EndsWith("Skills", StringComparison.Ordinal) && item != "AllSkills")
                    {
                        for (int s = 0; s < skills.RowCount; s++)
                            if (skills.Get(s, "KeyAbility").Equals(item[..3], StringComparison.OrdinalIgnoreCase))
                                want.Add((source + item + s, "Skill:" + s, "untyped", value));
                    }
                    else want.Add((source + item, item, "untyped", value));
                }
            }
        }
        ForkBonuses.Replace(_w, c, Source, want);
    }

    // ------------------------------------------------------------------ the spells that cleanse

    /// <summary>
    /// A cleansing spell landed (HoH p.66): remove curse 1 depravity, remove disease 1 corruption, heal both by caster level/3,
    /// restoration by caster level/4, greater restoration by caster level; each spell once a day for a character.
    /// Atonement, wish and miracle are for scripts (they need a quest, XP or a choice).
    /// </summary>
    internal static void SpellLanded(World w, SpellCastInfo info)
    {
        if (w.Get<Creature>(info.Target) is not { } c || Get(c, CorruptionLocal) <= 0 && Get(c, DepravityLocal) <= 0) return;
        string label = new((w.Resources.TwoDA("spells").Get(info.SpellId, "Label") ?? "").Where(char.IsLetter).Select(char.ToLowerInvariant).ToArray());
        int level = Math.Max(1, info.CasterLevel);
        var (corruption, depravity) = label switch
        {
            "removecurse" => (0, 1), "removedisease" => (1, 0), "heal" => (level / 3, level / 3),
            "restoration" => (level / 4, level / 4), "greaterrestoration" => (level, level), _ => (0, 0),
        };
        if (corruption <= 0 && depravity <= 0) return;
        string day = SpellPrefix + label.ToUpperInvariant();
        int today = (int)(w.Clock.TotalHours / 24) + 1;
        if (Get(c, day) == today) return;
        var taint = w.System<ForkTaint>();
        if (taint.Reduce(c, Corruption, corruption) + taint.Reduce(c, Depravity, depravity) > 0) Set(c, day, today);
    }

    /// <summary>
    /// Taint (push the creature, the track, what to do: 0 ask, 1 gain, 2 take away, the points, the save DC or the way of taking
    /// away; pops the points, the stage, then what changed).
    /// </summary>
    [NwnxFunc("OpenWinter", "Taint")]
    static void Call(NwnxCall n)
    {
        int extra = n.PopInt(), value = n.PopInt(), act = n.PopInt(), kind = n.PopInt();
        var c = n.PopObject<Creature>();
        if (c == null || kind is not (Corruption or Depravity)) { n.Push(0); n.Push(0); n.Push(0); return; }
        var taint = n.World.System<ForkTaint>();
        int changed = act == 1 ? taint.Gain(c, kind, value, extra) : act == 2 ? taint.Reduce(c, kind, value, extra) : 0;
        n.Push(changed);
        n.Push(Stage(n.World, c, kind));
        n.Push(Points(n.World, c, kind));
    }

    /// <summary>The AI DM's card (493 §14).</summary>
    public sealed class Card : IAiDmCapability
    {
        public string Name => "taint";
        public string Summary => "Taint of evil (Heroes of Horror): look at a character's corruption and depravity, or give or take points.";
        public IReadOnlyList<Type> Covers => [typeof(ForkTaint)];
        public IReadOnlyList<AiDmToolSpec> Tools =>
        [
            new("taint_change", 2, "Give (positive) or take away (negative) taint points; 0 only reports.",
                [
                    new AiDmParam("who", AiDmType.ObjectId, "The character."),
                    new AiDmParam("track", AiDmType.String, "corruption (body) or depravity (mind)") { Choices = ["corruption", "depravity"] },
                    new AiDmParam("points", AiDmType.Integer, "How many; 0 to only look.") { Required = false },
                    new AiDmParam("dc", AiDmType.Integer, "A save DC that avoids gaining; 0 or absent: no save.") { Required = false },
                ],
                Check: (_, a) => a.Object("who") is Creature ? null : "no such character",
                Execute: (ctx, a) =>
                {
                    var c = (Creature)a.Object("who")!;
                    int kind = a.Str("track") == "depravity" ? Depravity : Corruption, points = a.Has("points") ? a.Int("points") : 0;
                    var taint = ctx.World.System<ForkTaint>();
                    if (points > 0) taint.Gain(c, kind, points, a.Has("dc") ? a.Int("dc") : 0);
                    else if (points < 0) taint.Reduce(c, kind, -points);
                    return AiDmDone.Ok($"{Points(ctx.World, c, kind)} points, stage {Stage(ctx.World, c, kind)} (0 clean .. 3 severe, 4 lost)");
                }),
        ];
    }
}
