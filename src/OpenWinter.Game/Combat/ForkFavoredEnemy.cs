using System.Text.Json.Nodes;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>What narrows a favoured enemy inside a game race: the subtypes of the book's table that the game has no race for.</summary>
[Flags]
public enum FoeKind { None = 0, Air = 1, Earth = 2, Fire = 4, Water = 8, Good = 16, Evil = 32, Lawful = 64, Chaotic = 128, Native = 256, Aquatic = 512, Gnoll = 1024 }

/// <summary>
/// The ranger's favoured enemies by the book (Player's Handbook 3.5 p.46, epic levels Dungeon Master's Guide p.208): each one
/// has its own bonus, on Bluff, Listen, Sense Motive, Spot and Survival checks and on weapon damage. It starts at +2; every
/// fifth ranger level raises one of the ranger's choice by 2. Bonuses of several that fit don't add up. OW_RULES_CLASSIC
/// keeps the original game's own rule (1 + ranger level / 5 damage against them all).
/// </summary>
public static class ForkFavoredEnemy
{
    /// <summary>On a creature: the feat chosen at each fifth ranger level (and each rise of fork_favored_rise), in order; the subtype of the feat for all outsiders.</summary>
    public const string StepsLocal = "OW_FAVORED", KindLocal = "OW_FAVORED_KIND";
    public const string WindowId = "ow_favored";
    const string Table = "fork_favored_enemy";
    public const int FeatOutsider = 281, Step = 2, LevelsPerStep = 5;
    const int RaceElf = 1, RaceHalfElf = 4, RaceHalfOrc = 5, RaceBeast = 9, RaceMonstrous = 13, RaceOrc = 14, RaceMagicalBeast = 19,
        RaceOutsider = 20, RaceOoze = 29;
    static readonly string[] SkillLabels = ["Bluff", "Listen", "Sense_Motive", "SenseMotive", "Spot", "Survival"];
    static readonly int[] Humanoids = [0, 1, 2, 3, 4, 5, 6, 12, RaceOrc, 15];

    /// <summary>A favoured enemy feat: the race it is for (-1 any) and the subtype (None any).</summary>
    readonly record struct Foe(int Feat, int Race, FoeKind Kind);

    // ------------------------------------------------------------------ what a creature counts as

    public static FoeKind KindsOf(World w, Creature c)
    {
        var k = FoeKind.None;
        if (c.IsRace(RaceOutsider))
        {
            foreach (var e in (ReadOnlySpan<FoeKind>)[FoeKind.Air, FoeKind.Earth, FoeKind.Fire, FoeKind.Water])
                if (ForkRaceGaps.HasSubtype(w, c, e.ToString())) k |= e;
            // Planetouched and the like have races of their own; the game's outsiders proper are what their alignment says.
            if (c.Race != RaceOutsider) return k | FoeKind.Native;
            if (c.GoodEvil >= 70) k |= FoeKind.Good;
            if (c.GoodEvil <= 30) k |= FoeKind.Evil;
            if (c.LawfulChaotic >= 70) k |= FoeKind.Lawful;
            if (c.LawfulChaotic <= 30) k |= FoeKind.Chaotic;
            return k;
        }
        bool humanoid = Humanoids.Any(c.IsRace);
        if (!humanoid && !c.IsRace(RaceMonstrous)) return k;
        bool Looks(string label) => w.Resources.TwoDA("racialtypes").Get(c.Race, "Label").Contains(label, StringComparison.OrdinalIgnoreCase)
            || w.Resources.TwoDA("appearance").Get(c.AppearanceType, "LABEL").Contains(label, StringComparison.OrdinalIgnoreCase);
        if (humanoid && (Looks("Aquatic") || ForkRaceGaps.HasSubtype(w, c, "Aquatic"))) k |= FoeKind.Aquatic;
        if (Looks("Gnoll")) k |= FoeKind.Gnoll;
        return k;
    }

    /// <summary>fork_favored_enemy.2da (Feat, Race, Kind) adds feats to the game's own and PRC8's oozes and plants.</summary>
    static IEnumerable<Foe> Foes(World w)
    {
        foreach (var (feat, race) in CombatK.FavoredEnemies) yield return new(feat, race, FoeKind.None);
        var feats = w.Resources.TwoDA("feat");
        if (feats.Get(2354, "LABEL") == "FE_Oozes") yield return new(2354, RaceOoze, FoeKind.None);
        if (feats.Get(2355, "LABEL") == "FE_Plants" && w.Resources.TwoDA("racialtypes").Find("Label", "Plant") is >= 0 and var plant)
            yield return new(2355, plant, FoeKind.None);
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Feat", -1) is >= 0 and var feat)
                yield return new(feat, t.GetInt(i, "Race", -1), Enum.TryParse<FoeKind>(t.Get(i, "Kind"), true, out var kind) ? kind : FoeKind.None);
    }

    /// <summary>The game's favoured enemies the book has no row for (PH p.46 table 3-14).</summary>
    static readonly string[] NotInBook = ["FE_HalfElf", "FE_HalfOrc", "FE_Beast", "FE_Shapechanger"];

    /// <summary>
    /// Under the tabletop rules a ranger can't pick a favoured enemy the book doesn't have: half-elves, half-orcs, beasts and
    /// shapechangers (those already taken still count, half-elves as elves and so on); and once fork_favored_enemy.2da has outsider
    /// subtypes, not the plain outsider either. Classic rules keep the game's list, without the feats only fork_favored_enemy.2da
    /// gives (they only work under the tabletop rules).
    /// </summary>
    public static bool Hidden(World w, int feat)
    {
        if (feat < 0) return false;
        if (!ForkClassRules.Pnp(w)) return w.Resources.TwoDA(Table).Find("Feat", feat.ToString()) >= 0;
        var label = w.Resources.TwoDA("feat").Get(feat, "LABEL");
        if (!label.StartsWith("FE_", StringComparison.OrdinalIgnoreCase)) return false;
        if (NotInBook.Contains(label, StringComparer.OrdinalIgnoreCase)) return true;
        return feat == FeatOutsider && Foes(w).Any(f => f.Race == RaceOutsider && f.Kind != FoeKind.None);
    }

    /// <summary>A race, or the book's type for it: half-elves are elves, half-orcs orcs, and the old beasts magical beasts.</summary>
    static bool OfRace(int wanted, int race, int parent) => wanted == race || wanted == parent || wanted switch
    {
        RaceElf => race == RaceHalfElf || parent == RaceHalfElf,
        RaceOrc => race == RaceHalfOrc || parent == RaceHalfOrc,
        RaceMagicalBeast => race == RaceBeast || parent == RaceBeast,
        _ => false,
    };

    static bool Fits(World w, Creature c, Foe f, int race, int parent, FoeKind kinds)
    {
        if (f.Race >= 0 && !OfRace(f.Race, race, parent)) return false;
        if (f.Kind != FoeKind.None) return (kinds & f.Kind) != 0;
        // Gnolls are humanoids by the book: apart, where they can be chosen.
        if (f.Race == RaceMonstrous && (kinds & FoeKind.Gnoll) != 0 && w.Resources.TwoDA(Table).Find("Kind", "Gnoll") >= 0) return false;
        // Outsiders are chosen by subtype; nobody asks an NPC.
        if (f.Feat != FeatOutsider || !Chooses(c)) return true;
        return (kinds & (FoeKind)c.Locals.Ints.GetValueOrDefault(KindLocal)) != 0;
    }

    // ------------------------------------------------------------------ the bonus

    /// <summary>The favoured enemy bonus against a creature of that race and those subtypes; 0 without one or under classic rules.</summary>
    public static int Bonus(World w, Creature c, int race, FoeKind kinds) => Bonus(w, c, race, () => kinds);

    static int Bonus(World w, Creature c, int race, Func<FoeKind> kinds)
    {
        if (!ForkClassRules.Pnp(w)) return 0;
        int parent = Nwnx.Plugins.RulesModifiers.ParentRace(w, race), best = 0;
        FoeKind? known = null;
        foreach (var f in Foes(w))
            if ((f.Race < 0 || OfRace(f.Race, race, parent)) && CreatureRules.HasFeat(w, c, f.Feat, ignoreUses: true)
                && Fits(w, c, f, race, parent, known ??= kinds()))
                best = Math.Max(best, Amount(w, c, f.Feat));
        foreach (int r in (ReadOnlySpan<int>)[race, parent])
            if (Nwnx.Plugins.RulesModifiers.FavoredEnemyFeat(w, r) is >= 0 and var own && CreatureRules.HasFeat(w, c, own, ignoreUses: true))
                best = Math.Max(best, Amount(w, c, own));
        return best;
    }

    public static int Bonus(World w, Creature c, GameObject? target) =>
        target is Creature t && t != c ? Bonus(w, c, t.Race, () => KindsOf(w, t)) : 0;

    /// <summary>The skills it helps, by skills.2da label.</summary>
    public static bool Helps(World w, int skill) =>
        skill >= 0 && SkillLabels.Contains(w.Resources.TwoDA("skills").Get(skill, "Label"), StringComparer.OrdinalIgnoreCase);

    /// <summary>The skills it helps this creature: the book's, or the ones its variants name instead (request 379, fork_variant FoeSkills).</summary>
    public static bool Helps(World w, Creature c, int skill) =>
        skill >= 0 && (ForkClassRules.Pnp(w) && ForkVariantEffects.FoeSkills(w, c) is { } own ? own.Contains(skill) : Helps(w, skill));

    public static int SkillBonus(World w, Creature c, GameObject? target, int skill) =>
        target is Creature && ForkClassRules.Pnp(w) && Helps(w, c, skill) ? Bonus(w, c, target) : 0;

    /// <summary>What one favoured enemy feat gives: 2, and 2 more for each time it was chosen to rise.</summary>
    public static int Amount(World w, Creature c, int feat) => StepOf(w, c, feat) * (1 + Chosen(w, c).Count(f => f == feat));

    /// <summary>
    /// What this enemy starts at and each rise adds: 2, or a variant's FoeStep for the races it lists in FoeBoost (request 379, the
    /// kobold ranger's +3 against elves, dwarves and gnomes).
    /// </summary>
    public static int StepOf(World w, Creature c, int feat)
    {
        if (!ForkClassRules.Pnp(w)) return Step;
        int step = ForkVariantEffects.FoeStep(w, c);
        if (step <= 0) return Step;
        var boosted = ForkVariantEffects.FoeBoost(w, c);
        return boosted.Count > 0 && Foes(w).Any(f => f.Feat == feat && f.Race >= 0 && boosted.Contains(f.Race)) ? step : Step;
    }

    /// <summary>How many rises the ranger levels and those of other classes (<see cref="RiseTable"/>) give.</summary>
    public static int Steps(World w, Creature c) => CreatureRules.ClassLevel(c, NwRules.ClassRanger) / Every(w, c) + OtherRises(w, c);

    /// <summary>
    /// fork_favored_rise.2da (request 723; Class, Level, Rises (1 when empty), NeedPrior (1: only for one who has a favoured enemy
    /// besides the one this class gives, so two or more in all: Swanmay, Book of Exalted Deeds); tabletop rules): a class that gives favoured
    /// enemies of its own gives, from that level of it, so many more rises (PH p.46: with each further enemy one gets 2 more).
    /// </summary>
    public const string RiseTable = "fork_favored_rise";

    static int OtherRises(World w, Creature c, int cls = -1, int exactly = -1)
    {
        if (!ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA(RiseTable);
        int sum = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            int of = t.GetInt(i, "Class", -1), level = t.GetInt(i, "Level", -1);
            if (of < 0 || level < 0 || cls >= 0 && (of != cls || level != exactly) || CreatureRules.ClassLevel(c, of) < level) continue;
            if (t.ColumnIndex("NeedPrior") >= 0 && t.GetInt(i, "NeedPrior", 0) == 1 && Owned(w, c).Count() < 2) continue;
            sum += t.ColumnIndex("Rises") >= 0 ? Math.Max(0, t.GetInt(i, "Rises", 1)) : 1;
        }
        return sum;
    }

    /// <summary>Ranger levels between rises: 5, or the smallest FoeEvery of the creature's variants (request 393).</summary>
    public static int Every(World w, Creature c) => ForkClassRules.Pnp(w) && ForkVariantEffects.FoeEvery(w, c) is > 0 and var n ? n : LevelsPerStep;

    static bool Chooses(Creature c) => c.IsPC || HenchmanChoice.IsManual(c);

    static List<int> Stored(Creature c) => c.Locals.Strings.GetValueOrDefault(StepsLocal, "").Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(x => int.TryParse(x, out int f) ? f : -1).ToList();

    /// <summary>The rises in effect. An NPC that was never asked puts them all on its first favoured enemy.</summary>
    static List<int> Chosen(World w, Creature c)
    {
        int steps = Steps(w, c);
        var list = Stored(c);
        if (list.Count > steps) list.RemoveRange(steps, list.Count - steps);
        if (steps > list.Count && !Chooses(c) && Owned(w, c).FirstOrDefault(-1) is >= 0 and var first)
            while (list.Count < steps) list.Add(first);
        return list;
    }

    /// <summary>The favoured enemy feats a creature has of its own, in the order it took them.</summary>
    public static List<int> Owned(World w, Creature c)
    {
        var all = Foes(w).Select(f => f.Feat).ToHashSet();
        return c.Feats.Where(all.Contains).Distinct().ToList();
    }

    // ------------------------------------------------------------------ choosing

    /// <summary>The favoured enemies a rise may go to: all of them, or only the feats a variant's FoeTypes lists (request 393).</summary>
    public static List<int> Raisable(World w, Creature c) =>
        ForkClassRules.Pnp(w) && ForkVariantEffects.FoeTypes(w, c) is { } only ? Owned(w, c).Where(only.Contains).ToList() : Owned(w, c);

    /// <summary>Rises the creature's player has still to place.</summary>
    public static int Open(World w, Creature c) =>
        ForkClassRules.Pnp(w) && Chooses(c) && Raisable(w, c).Count > 0 ? Math.Max(0, Steps(w, c) - Stored(c).Count) : 0;

    /// <summary>Whether the feat for all outsiders still needs its subtype.</summary>
    public static bool OpenKind(World w, Creature c) =>
        ForkClassRules.Pnp(w) && Chooses(c) && c.Feats.Contains(FeatOutsider) && c.Locals.Ints.GetValueOrDefault(KindLocal) == 0;

    /// <summary>A level was taken: a level lost and taken again is chosen again, and the player is asked.</summary>
    public static void LevelTaken(World w, Creature c, int cls)
    {
        int gained = (cls == NwRules.ClassRanger && CreatureRules.ClassLevel(c, cls) % Every(w, c) == 0 ? 1 : 0)
            + OtherRises(w, c, cls, CreatureRules.ClassLevel(c, cls));
        if (gained > 0 && Stored(c) is var list && list.Count >= Steps(w, c))
            Store(c, list.Take(Math.Max(0, Steps(w, c) - gained)));
        Offer(w, c);
    }

    static void Store(Creature c, IEnumerable<int> list)
    {
        c.Locals.Strings[StepsLocal] = string.Join(",", list);
        c.Locals.Touch(StepsLocal);
    }

    /// <summary>Shows the player of the creature what is left to choose; nothing if there is nothing.</summary>
    public static void Offer(World w, Creature c, int pick = -1)
    {
        if ((c.IsPC ? c : HenchmanChoice.IsManual(c) ? w.Get<Creature>(c.Master) : null) is not { IsPC: true } player) return;
        var nui = w.System<NuiService>();
        bool kind = OpenKind(w, c);
        int open = Open(w, c);
        if (!kind && open == 0)
        {
            if (nui.Find(player, WindowId) is { } done) nui.Destroy(player, done.Token);
            return;
        }
        var rows = new JsonArray();
        void Line(string text) => rows.Add((JsonNode)new JsonObject
        {
            ["type"] = "label", ["value"] = text, ["text_halign"] = 1, ["text_valign"] = 0, ["height"] = 26f,
        });
        void Button(string id, string text) => rows.Add((JsonNode)new JsonObject { ["type"] = "button", ["id"] = $"{id}_{c.Id}", ["label"] = text, ["width"] = 340f, ["height"] = 30f });
        if (c != player) Line(c.Name.Resolve(w.Resources.Talk));
        if (kind && pick < 0)
        {
            Line("你的宿敌是外界异类，是哪一种？");
            foreach (var (k, name) in KindNames) Button($"kind{(int)k}", name);
        }
        else if (kind)
        {
            Line($"宿敌：外界异类（{KindName((FoeKind)pick)}），确定吗？");
            Button($"setkind{pick}", "确定");
            Button("back", "返回");
        }
        else if (pick < 0)
        {
            Line($"选一种宿敌，加值 +{Step}（还有 {open} 次）");   // the rise each shows is its own (StepOf)
            foreach (int f in Raisable(w, c)) Button($"feat{f}", $"{FeatName(w, c, f)}  +{Amount(w, c, f)} → +{Amount(w, c, f) + StepOf(w, c, f)}");
        }
        else
        {
            Line($"{FeatName(w, c, pick)} 提高到 +{Amount(w, c, pick) + StepOf(w, c, pick)}，确定吗？");
            Button($"setfeat{pick}", "确定");
            Button("back", "返回");
        }
        var window = new JsonObject
        {
            ["version"] = 1, ["title"] = "宿敌", ["geometry"] = new JsonObject { ["x"] = -1f, ["y"] = -1f, ["w"] = 400f, ["h"] = 420f },
            ["resizable"] = true, ["collapsed"] = false, ["closable"] = true, ["transparent"] = false, ["border"] = true,
            ["root"] = new JsonObject
            {
                ["type"] = "col",
                ["children"] = new JsonArray
                {
                    (JsonNode)new JsonObject
                    {
                        ["type"] = "group", ["border"] = false, ["scrollbars"] = 2,
                        ["children"] = new JsonArray { (JsonNode)new JsonObject { ["type"] = "col", ["children"] = rows } },
                    },
                },
            },
        };
        nui.Create(player, window, "", WindowId, "");
    }

    /// <summary>A click in the window (element: what it does, its number, then the creature it is about).</summary>
    public static void Clicked(World w, Creature player, string type, string element)
    {
        if (type != "click") return;
        int at = element.LastIndexOf('_');
        if (at < 0 || !uint.TryParse(element[(at + 1)..], out uint id) || w.Get<Creature>(id) is not { } c
            || c != player && (c.Master != player.Id || !HenchmanChoice.IsManual(c))) return;
        string what = element[..at].TrimEnd("0123456789".ToCharArray());
        int n = int.TryParse(element[what.Length..at], out int parsed) ? parsed : -1;
        bool kind = OpenKind(w, c);
        bool valid = kind ? KindNames.Any(k => (int)k.Kind == n) : Open(w, c) > 0 && Raisable(w, c).Contains(n);
        if (what == "back") n = -1;
        else if (!valid || what is not ("kind" or "feat" or "setkind" or "setfeat") || what.EndsWith("kind") != kind) n = -1;
        else if (what == "setkind")
        {
            c.Locals.Ints[KindLocal] = n;
            c.Locals.Touch(KindLocal);
            n = -1;
        }
        else if (what == "setfeat")
        {
            Store(c, Stored(c).Append(n));
            n = -1;
        }
        bool set = what.StartsWith("set") && valid;
        if (set) w.Output?.SendMessage(player, "宿敌加值：" + string.Join("、", Owned(w, c).Select(f => $"{FeatName(w, c, f)} +{Amount(w, c, f)}")));
        Offer(w, c, n);
    }

    public static readonly (FoeKind Kind, string Name)[] KindNames =
    [
        (FoeKind.Air, "气"), (FoeKind.Chaotic, "混乱"), (FoeKind.Earth, "土"), (FoeKind.Evil, "邪恶"), (FoeKind.Fire, "火"),
        (FoeKind.Good, "善良"), (FoeKind.Lawful, "守序"), (FoeKind.Native, "本土"), (FoeKind.Water, "水"),
    ];

    static string KindName(FoeKind k) => KindNames.FirstOrDefault(x => x.Kind == k).Name ?? "";

    static string FeatName(World w, Creature c, int feat)
    {
        string name = w.Resources.TwoDA("feat").GetInt(feat, "FEAT", -1) is >= 0 and var strref ? w.Resources.TlkString((uint)strref) : $"#{feat}";
        return feat == FeatOutsider && KindName((FoeKind)c.Locals.Ints.GetValueOrDefault(KindLocal)) is { Length: > 0 } kind ? $"{name}（{kind}）" : name;
    }
}
