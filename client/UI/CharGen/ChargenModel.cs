using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.Views;
using Godot;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>One named row of the server's chargen data (race, class, skill, feat, spell, ...).</summary>
public sealed record ChargenEntry(int Id, string Name, string Icon, string Description, JsonElement Raw)
{
    public int Int(string name, int fallback = 0) => Raw.TryGetProperty(name, out var v) && v.TryGetInt32(out int i) ? i : fallback;
    public bool Bool(string name) => Raw.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    public string Str(string name) => Raw.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    public int[] Ints(string name) => Raw.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.TryGetInt32(out int i) ? i : 0).ToArray() : Array.Empty<int>();
    public bool[] Bools(string name) => Raw.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.True).ToArray() : Array.Empty<bool>();
}

/// <summary>The server's "chargen-data": everything the creation wizard and level-up window list, resolved through the module's haks.</summary>
public sealed class ChargenModel
{
    public static readonly string[] AbilityNames = { "Strength", "Dexterity", "Constitution", "Intelligence", "Wisdom", "Charisma" };
    public static readonly string[] AbilityShort = { "STR", "DEX", "CON", "INT", "WIS", "CHA" };

    public readonly Dictionary<int, ChargenEntry> Races = new(), Classes = new(), Skills = new(), Feats = new(), Spells = new(),
        Packages = new(), Domains = new(), Schools = new(), Familiars = new(), PnpFamiliars = new(), Companions = new(), Phenotypes = new(), SoundSets = new(), MasterFeats = new();
    public readonly List<(int LawChaos, int GoodEvil, string Name)> Alignments = new();
    public int AbilityMin = 8, AbilityMax = 18, PrimaryMin = 8;
    public int[] Cost = Array.Empty<int>();
    public bool CustomPortraits, Recommended, PnpFamiliarsDefault;
    /// <summary>The 2da the companions come from (fork_companion under the PnP rules when the module has it).</summary>
    public string CompanionTable = "hen_companion";
    public int Wings, Tails;
    /// <summary>
    /// Templates a character may be created with (request 332 point 1): the inherited ones (Kind 1) of fork_template.2da,
    /// with what each gives, its level adjustment and the races that may take it. Empty unless the tabletop template
    /// rules are played — under the classic rules the list is PRC8's own templates.2da (label is the row number, PrcLabel its name there).
    /// </summary>
    public sealed record TemplateEntry(string Label, string Name, string Description, int LA, string[] Races, string[] Excludes, string[] Align, string ForceAlign, string PrcLabel = "", string Category = "", bool Partial = false);
    public readonly List<TemplateEntry> Templates = new();
    readonly JsonDocument _doc;

    ChargenModel(JsonDocument doc) { _doc = doc; }

    /// <summary>
    /// 自发施法职业的介绍后面补一段：怎么学法术，再加「规则开关」（PnP / 经典的差别）。
    /// 写的是程式真的做的（SpontaneousLearning / SpontaneousPlanner），不靠 TLK，所以两套界面都一样。
    /// </summary>
    static string SpellRulesNote(JsonElement e)
    {
        int kind = e.TryGetProperty("spontaneous", out var k) && k.ValueKind == JsonValueKind.Number ? k.GetInt32() : 0;
        if (kind == 0) return "";
        var lines = new List<string>();
        if (kind == 2)
        {
            lines.Add(UiLanguage.T("Spells known: every spell on the class list is learnt as soon as its spell level opens. Advanced Learning: at the class levels in the class table, pick one extra spell from the wider list in the level-up screen, no higher than the highest spell level you know."));
            lines.Add(UiLanguage.T("Rules switch"));
            lines.Add(UiLanguage.T("PnP (default): prestige classes that raise this class's caster level open new spell levels too."));
            lines.Add(UiLanguage.T("Classic: spell levels open by class level only; prestige classes add spell slots, not spells known."));
            return string.Join("\n", lines);
        }
        lines.Add(UiLanguage.T("Spells known: choose every new spell known yourself in the level-up screen; no PRC window opens."));
        lines.Add(UiLanguage.T("Rules switch"));
        if (e.TryGetProperty("swap", out var sw) && sw.ValueKind == JsonValueKind.Array && sw.GetArrayLength() == 3)
        {
            int start = sw[0].GetInt32(), step = sw[1].GetInt32(), last = sw[2].GetInt32();
            lines.Add(last > 0
                ? UiLanguage.F("PnP (default): at class level {0} and every {1} levels after, up to level {2}, you may exchange one known spell for another of the same level, at least two levels below the highest you can cast. Prestige classes that raise this class's caster level also add spells known.", start, step, last)
                : UiLanguage.F("PnP (default): at class level {0} and every {1} levels after, you may exchange one known spell for another of the same level, at least two levels below the highest you can cast. Prestige classes that raise this class's caster level also add spells known.", start, step));
        }
        else lines.Add(UiLanguage.T("PnP (default): no spell exchange. Prestige classes that raise this class's caster level also add spells known."));
        if (e.TryGetProperty("swapBoth", out var both) && both.ValueKind == JsonValueKind.True)
            lines.Add(UiLanguage.T("Classic: spells are exchanged at the same levels as PnP. Under classic rules prestige classes add spell slots, not spells known."));
        else lines.Add(UiLanguage.T("Classic (or the PnP option \"Spell exchange\" off): exchange one known spell for another of the same level at any level that brings new spells. Under classic rules prestige classes add spell slots, not spells known."));
        return string.Join("\n", lines);
    }

    public static ChargenModel Parse(string json)
    {
        var doc = JsonDocument.Parse(json);
        var m = new ChargenModel(doc);
        var root = doc.RootElement;
        void Fill(string name, Dictionary<int, ChargenEntry> into)
        {
            if (!root.TryGetProperty(name, out var arr)) return;
            foreach (var e in arr.EnumerateArray())
            {
                int id = e.GetProperty("id").GetInt32();
                into[id] = new ChargenEntry(id, S(e, "name"), S(e, "icon"), S(e, "description"), e);
            }
        }
        Fill("races", m.Races); Fill("classes", m.Classes); Fill("skills", m.Skills); Fill("feats", m.Feats); Fill("spells", m.Spells);
        foreach (var (id, cls) in m.Classes.ToList())
            if (SpellRulesNote(cls.Raw) is { Length: > 0 } note) m.Classes[id] = cls with { Description = cls.Description + "\n\n" + note };
        Fill("packages", m.Packages); Fill("domains", m.Domains); Fill("schools", m.Schools); Fill("familiars", m.Familiars);
        Fill("pnpFamiliars", m.PnpFamiliars);
        Fill("companions", m.Companions); Fill("phenotypes", m.Phenotypes); Fill("soundsets", m.SoundSets); Fill("masterfeats", m.MasterFeats);
        if (S(root, "companionTable") is { Length: > 0 } companionTable) m.CompanionTable = companionTable;
        m.PnpFamiliarsDefault = root.TryGetProperty("pnpFamiliarsDefault", out var pfd) && pfd.ValueKind == JsonValueKind.True;
        foreach (var a in root.GetProperty("alignments").EnumerateArray())
            m.Alignments.Add((a.GetProperty("lawChaos").GetInt32(), a.GetProperty("goodEvil").GetInt32(), S(a, "name")));
        var pb = root.GetProperty("pointBuy");
        m.AbilityMin = pb.GetProperty("min").GetInt32();
        m.AbilityMax = pb.GetProperty("max").GetInt32();
        m.PrimaryMin = pb.GetProperty("primaryMin").GetInt32();
        m.Cost = pb.GetProperty("cost").EnumerateArray().Select(x => x.GetInt32()).ToArray();
        m.CustomPortraits = root.TryGetProperty("customPortraits", out var cp) && cp.ValueKind == JsonValueKind.True;
        m.Recommended = !root.TryGetProperty("recommended", out var rec) || rec.ValueKind == JsonValueKind.True;
        m.Wings = root.TryGetProperty("wings", out var wv) ? wv.GetInt32() : 0;
        m.Tails = root.TryGetProperty("tails", out var tv) ? tv.GetInt32() : 0;
        if (root.TryGetProperty("templates", out var tpl) && tpl.ValueKind == JsonValueKind.Array)
            foreach (var t in tpl.EnumerateArray())
                m.Templates.Add(new TemplateEntry(
                    S(t, "label"), S(t, "name"), S(t, "description"),
                    t.TryGetProperty("la", out var la) && la.ValueKind == JsonValueKind.Number ? la.GetInt32() : 0,
                    Strs(t, "races"), Strs(t, "excludes"), Strs(t, "align"), S(t, "forceAlign"), S(t, "prcLabel"),
                    S(t, "category"), t.TryGetProperty("partial", out var part) && part.ValueKind == JsonValueKind.True));   // request 782
        return m;
    }

    /// <summary>A top-level field of the chargen data, as sent.</summary>
    public JsonElement? Raw(string name) => _doc.RootElement.TryGetProperty(name, out var v) ? v : null;

    /// <summary>A string field with NWN colour tokens removed.</summary>
    static string S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? Kit.NwnText.Strip(v.GetString() ?? "") : "";

    /// <summary>A string array field of a chargen entry (the server's ";" lists arrive split).</summary>
    static string[] Strs(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").ToArray()
            : Array.Empty<string>();

    /// <summary>Point-buy cost of a score (the server's table).</summary>
    public int CostOf(int score) => score <= AbilityMin ? 0 : Cost[Math.Min(score - AbilityMin, Cost.Length - 1)];

    /// <summary>The feat step tab a feat is listed on (<see cref="OpenWinter.Client.Gameplay.FeatPicking.Tabs"/>).</summary>
    public string FeatTab(int id) => OpenWinter.Client.Gameplay.FeatPicking.TabOf(FeatName(id), Feats.GetValueOrDefault(id)?.Str("category") ?? "", Feats.GetValueOrDefault(id)?.Str("kind") ?? "");

    /// <summary>The folding group a feat is listed under: its tab, or "class:N" for a feat of class N's table.</summary>
    public string FeatGroup(int id) => Feats.GetValueOrDefault(id)?.Str("kind") is { } k && k.StartsWith("class:", StringComparison.Ordinal) ? k : FeatTab(id);

    public string FeatName(int id) => Feats.TryGetValue(id, out var f) ? f.Name : $"Feat {id}";
    public string SpellName(int id) => Spells.TryGetValue(id, out var s) ? s.Name : $"Spell {id}";
    public string SkillName(int id) => Skills.TryGetValue(id, out var s) ? s.Name : $"Skill {id}";
    public string ClassName(int id) => Classes.TryGetValue(id, out var c) ? c.Name : $"Class {id}";

    public static string Signed(int v) => v >= 0 ? $"+{v}" : v.ToString();
    public static int Modifier(int score) => (int)Math.Floor((score - 10) / 2.0);

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ClientContent, Dictionary<string, Texture2D?>> Cache = new();

    static Dictionary<string, Texture2D?> CacheFor(ClientContent content) => Cache.GetValue(content, _ => new Dictionary<string, Texture2D?>());

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ClientContent, IReadOnlyList<string>> CustomCache = new();

    /// <summary>
    /// Portraits from the user's portraits folder and the subscribed Workshop items' portraits folders (not
    /// portraits.2da rows), as resrefs; read once per content.
    /// </summary>
    public static IReadOnlyList<string> CustomPortraitFiles(ClientContent? content) =>
        content == null ? [] : CustomCache.GetValue(content, c => OpenWinter.Aurora.Resources.CustomPortraits.List(c.Resources.Paths));

    /// <summary>
    /// A portrait texture (size letter h/l/m/s/t) cropped to the picture (portraits fill the top 100 of
    /// 128 rows) and turned upright when stored bottom-up. Cached per resref and size.
    /// </summary>
    public static Texture2D? Portrait(ClientContent? content, string resref, string size = "m")
    {
        if (content == null || resref.Length == 0) return null;
        var cache = CacheFor(content);
        string key = "portrait:" + resref + ":" + size;
        if (cache.TryGetValue(key, out var hit)) return hit;
        var tex = content.Textures.Get(resref + size) ?? content.Textures.Get(resref + "m") ?? content.Textures.Get(resref + "l");
        Texture2D? result = null;
        if (tex != null)
        {
            var s = tex.Texture.GetSize();
            float h = s.Y * 100f / 128f;
            if (!tex.FlipV) result = new AtlasTexture { Atlas = tex.Texture, Region = new Rect2(0, 0, s.X, h) };
            else if (tex.Texture.GetImage() is { } img)
            {
                if (img.IsCompressed()) img.Decompress();
                img.FlipY();
                result = ImageTexture.CreateFromImage(img.GetRegion(new Rect2I(0, 0, img.GetWidth(), (int)(img.GetHeight() * 100f / 128f))));
            }
        }
        return cache[key] = result;
    }

    /// <summary>An icon texture, flipped upright when stored bottom-up. Cached per resref.</summary>
    public static Texture2D? Icon(ClientContent? content, string resref)
    {
        if (content == null || resref.Length == 0) return null;
        var cache = CacheFor(content);
        if (cache.TryGetValue("icon:" + resref, out var hit)) return hit;
        Texture2D? result = null;
        if (content.Textures.Get(resref) is { } tex)
        {
            result = tex.Texture;
            if (tex.FlipV && tex.Texture.GetImage() is { } img)
            {
                if (img.IsCompressed()) img.Decompress();
                img.FlipY();
                result = ImageTexture.CreateFromImage(img);
            }
        }
        return cache["icon:" + resref] = result;
    }

    /// <summary>
    /// How a familiar or companion looks (chargen-data "appearance": its level-1 blueprint), for the
    /// 3D preview; null when the module has no blueprint for it.
    /// </summary>
    public static OpenWinter.Net.Appearance? AssociateLook(ChargenEntry? e)
    {
        if (e == null || !e.Raw.TryGetProperty("appearance", out var a) || a.ValueKind != JsonValueKind.Object) return null;
        int I(string n) => a.TryGetProperty(n, out var v) && v.TryGetInt32(out int i) ? i : 0;
        int[] Arr(string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.TryGetInt32(out int i) ? i : 0).ToArray() : Array.Empty<int>();
        return new OpenWinter.Net.Appearance
        {
            Type = I("type"), Gender = (byte)I("gender"), Phenotype = (byte)I("phenotype"),
            BodyParts = Arr("bodyParts").Select(x => (ushort)Math.Max(0, x)).ToArray(),
            Colors = Arr("colors").Select(x => (byte)Math.Clamp(x, 0, 255)).ToArray(),
            Tail = I("tail"), Wings = I("wings"),
        };
    }

    /// <summary>
    /// The ages a new character of that race and class may have under the aging rules (Player's Handbook p.109), and
    /// where middle, old and venerable age begin; null when they aren't played or the race doesn't age.
    /// </summary>
    public (int Min, int Max, int[] Stages)? AgeRange(int race, int cls, IEnumerable<int>? feats = null)
    {
        if (Races.GetValueOrDefault(race)?.Raw is not { } r || !r.TryGetProperty("aging", out var a) || a.ValueKind != JsonValueKind.Object) return null;
        int[] Arr(string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.TryGetInt32(out int i) ? i : 0).ToArray() : Array.Empty<int>();
        var min = Arr("min");
        int group = Math.Clamp(Classes.GetValueOrDefault(cls)?.Int("ageGroup", 2) ?? 2, 1, 3);
        int max = 0;
        if (a.TryGetProperty("max", out var m) && m.TryGetInt32(out int mx)) max = mx;
        if (min.Length < 3) return null;
        // Request 476: the feats picked so far may stretch the years (fork_age_scale); a server without "scales" sends none.
        var rows = a.TryGetProperty("scales", out var sc) && sc.ValueKind == JsonValueKind.Array
            ? sc.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object && x.TryGetProperty("feats", out _) && x.TryGetProperty("mult", out _))
                .Select(x => new AgeScale.Row(x.GetProperty("feats").EnumerateArray().Select(v => v.TryGetInt32(out int i) ? i : -1).ToArray(),
                    x.GetProperty("mult").TryGetInt32(out int mu) ? mu : 1)).ToList() : null;
        return AgeScale.Apply((min[group - 1], Math.Max(min[group - 1], max), Arr("stages")), AgeScale.Mult(rows, feats));
    }

    /// <summary>The line under the age box: the ages allowed and what each stage does.</summary>
    public string AgeHint(int race, int cls, IEnumerable<int>? feats = null) => AgeRange(race, cls, feats) is var (min, max, st) && st.Length == 3
        ? UiLanguage.F("Age {0}–{1}. Middle age {2}, old {3}, venerable {4}: Str, Dex and Con −1/−3/−6, Int, Wis and Cha +1/+2/+3.", min, max, st[0], st[1], st[2])
        : "";

    /// <summary>A sensible starting age: the race's usual one, kept within what the aging rules allow.</summary>
    public int DefaultAge(int race, int cls, IEnumerable<int>? feats = null)
    {
        int age = Races.GetValueOrDefault(race)?.Int("age") ?? 20;
        return AgeRange(race, cls, feats) is var (min, max, _) ? Math.Clamp(age, min, max) : age;
    }
}

/// <summary>The server's level plan ("chargen-plan" / "levelup-plan"): options for each step and what's still wrong.</summary>
/// <summary>一个招式候选（全列；不可选的 enabled=false，界面置灰并在提示里显示 why）。</summary>
public sealed record ManeuverEntry(int Spell, int Level, bool Stance, bool Enabled, string Why);

public sealed class LevelPlanView
{
    public bool Ok;
    public List<(string Code, string Message)> Errors = new();
    public int Class = -1, NewLevel, NewClassLevel, HitDie;
    public bool AbilityIncrease, PickDomains, PickSchool, PickFamiliar, PickCompanion;
    public int CompanionLevel;
    /// <summary>
    /// Which companions the level may pick (fork_variant): the one a taken variant fixes (-1 none), else the few its list allows
    /// (empty: no limit), else all but those that come only with a variant.
    /// </summary>
    public int CompanionRow = -1;
    public List<int> CompanionList = new(), CompanionHidden = new();
    /// <summary>Whether this companion row may be picked at this level, by those limits.</summary>
    public bool CompanionOffered(int row) =>
        CompanionRow >= 0 ? row == CompanionRow : CompanionList.Count > 0 ? CompanionList.Contains(row) : !CompanionHidden.Contains(row);
    /// <summary>How many schools the chosen specialist must give up.</summary>
    public int BarredSchools;
    /// <summary>A new character's languages: how many to choose, its own ones, and the choice.</summary>
    public int LanguageSlots;
    public List<(int Id, string Name)> OwnLanguages = new(), LanguageChoices = new();
    /// <summary>The choices the screen folds away (rarer tongues).</summary>
    public HashSet<int> MinorLanguages = new();
    /// <summary>The choices shown outright and those under the fold; with no main one among them, all are shown.</summary>
    public (List<(int Id, string Name)> Main, List<(int Id, string Name)> Other) LanguageGroups()
    {
        var main = LanguageChoices.Where(l => !MinorLanguages.Contains(l.Id)).ToList();
        return main.Count == 0 ? (LanguageChoices, new()) : (main, LanguageChoices.Where(l => MinorLanguages.Contains(l.Id)).ToList());
    }
    public int SkillAvailable, SkillCarried, SkillGained, SkillSpent, SkillLeft;
    public List<(int Id, int Cost, int Max, int Current, bool ClassSkill)> Skills = new();

    /// <summary>Skill points left with these picks, which the server may not have judged yet.</summary>
    public int SkillLeftWith(IReadOnlyDictionary<int, int> picks) =>
        SkillAvailable - picks.Sum(k => k.Value * (Skills.Any(s => s.Id == k.Key) ? Skills.First(s => s.Id == k.Key).Cost : 2));

    public int GeneralSlots, BonusSlots;
    /// <summary>Groups of picks of their own beside those (fork_pick): the name, the number and what can be taken.</summary>
    public List<(string Name, int Slots, IReadOnlyCollection<int> Choices)> PickGroups = new();
    /// <summary>Feats that may be picked again (fork_variant Repeat).</summary>
    public HashSet<int> Repeatable = new();
    /// <summary>Every feat pick of the level.</summary>
    public int FeatSlots => GeneralSlots + BonusSlots + PickGroups.Sum(g => g.Slots);
    /// <summary>The names of the groups that offer a feat ("" for none).</summary>
    public string GroupsOf(int feat) => string.Join(" / ", PickGroups.Where(g => g.Choices.Contains(feat)).Select(g => g.Name));
    public List<int> Granted = new(), GeneralChoices = new(), BonusChoices = new();
    /// <summary>名额和职业都允许、但前置条件没满足的专长（置灰显示），附原因。</summary>
    public List<(int Feat, bool Bonus, string Why)> LockedChoices = new();
    /// <summary>Whether a feat still fits the general and bonus slots left beside the chosen ones.</summary>
    public bool FeatFits(int feat, IReadOnlyCollection<int> chosen) =>
        OpenWinter.Client.Gameplay.FeatPicking.Fits(feat, chosen, GeneralChoices, BonusChoices, GeneralSlots, BonusSlots,
            PickGroups.Select(g => (g.Slots, g.Choices)).ToList(), Repeatable);

    /// <summary>The feats that can be taken now: offered at this level, not chosen yet, and with a slot of their kind left.</summary>
    public IEnumerable<int> FeatOptions(IReadOnlyCollection<int> chosen) => GeneralChoices.Union(BonusChoices).Union(PickGroups.SelectMany(g => g.Choices)).Where(f => FeatFits(f, chosen));

    public List<SpellPickView> Spells = new();
    /// <summary>武术（ToB）：这一级的招式/架势名额，0 表示不是招式职业。</summary>
    public int ManeuverSlots, StanceSlots;
    /// <summary>可选里哪些是架势（其余是普通招式），用来分别限制名额并置灰。</summary>
    public HashSet<int> StanceSpells = new();
    /// <summary>招式表全量条目（含不可选的），界面全列出来、不可选的置灰。</summary>
    public List<ManeuverEntry> ManeuverEntries = new();
    /// <summary>已学招式（换招式界面用）。</summary>
    public List<ManeuverEntry> KnownManeuvers = new();
    /// <summary>这一级能不能换一个已知招式。</summary>
    public bool CanSwapManeuvers;
    /// <summary>自发施法换法术（术士等）：能不能换、换哪个职业的、可被换掉的已知法术、每环换进来的候选。</summary>
    public bool CanSwapSpells;
    public int SpellSwapClass = -1;
    public List<(int Spell, int Level)> SwappableSpells = new();
    public Dictionary<int, List<int>> SwapChoices = new();
    /// <summary>Request 774: a primary and a secondary mantle may trade places at this level (the ardent's 8th and 15th); feat ids.</summary>
    public bool CanSwapMantles;
    public List<int> MantlePrimary = new(), MantleSecondary = new();
    public int[] Abilities = Array.Empty<int>();
    public int Bab, Fortitude, Reflex, Will;
    public JsonElement? Auto;
    /// <summary>
    /// A prestige level's "+1 level of an existing spellcasting class" (tabletop, classes.2da ForkCastAdvance): the classes it
    /// could raise (highest caster level first) and the one it raises now; for a class raising one of each kind
    /// (ForkCastAdvance "2") the arcane half here and the divine half in the Divine pair. Empty when the level raises none.
    /// </summary>
    public List<int> CastAdvanceChoices = new(), CastAdvanceDivineChoices = new();
    public int CastAdvanceChosen = -1, CastAdvanceDivineChosen = -1;
    /// <summary>Asked only when there is more than one class to raise; with one, the engine takes it.</summary>
    public bool PickCastAdvance => CastAdvanceChoices.Count > 1 || CastAdvanceDivineChoices.Count > 1;
    /// <summary>Request 693: the classes whose features this level could raise and the one it raises now.</summary>
    public List<int> ClassAdvanceChoices = new();
    public int ClassAdvanceChosen = -1;

    public sealed class SpellPickView
    {
        public int Class, AnyLevel, MaxLevel;
        /// <summary>任选的是「高阶学习」（战法师、魅惑师、恐惧死灵师），不是法术书。</summary>
        public bool AdvancedLearning;
        /// <summary>PRC8 的祈唤（invocation，按等阶分）、真名（utterance，键是词典 1–3）、暗影奥秘（mystery）；法术与异能为空。</summary>
        public string Kind = "";
        public Dictionary<int, int> PerLevel = new();
        public Dictionary<int, List<int>> Choices = new(), Granted = new();
        public bool Needed => AnyLevel > 0 || PerLevel.Values.Any(v => v > 0) || Granted.Count > 0;
    }

    /// <summary>Drops the chosen languages a changed race, class or Intelligence no longer allows; true when any went.</summary>
    public bool TrimLanguages(OpenWinter.Game.Progression.LevelChoice choice)
    {
        int had = choice.Languages.Count;
        choice.Languages.RemoveAll(l => LanguageChoices.All(c => c.Id != l));
        if (choice.Languages.Count > LanguageSlots) choice.Languages.RemoveRange(LanguageSlots, choice.Languages.Count - LanguageSlots);
        return choice.Languages.Count != had;
    }

    public bool HasLanguages => LanguageSlots > 0;
    public bool HasSpells => Spells.Any(s => s.Needed) || CanSwapSpells || CanSwapMantles;
    /// <summary>One class variant, alternate class feature or substitution level the level can take (the server's fork_variant offer).</summary>
    public sealed record VariantView(string Label, string Name, string Desc, string Kind, int Level, int Result,
        List<(string Slot, string Name)> Replaces, List<string> Excludes, string Restore = "", string Source = "")
    {
        public bool SubLevel => Kind == "SUBLEVEL";
        /// <summary>How much of the book is played (request 417): 0 all of it, 1 part, 2 only the marker feat, 3 not said.</summary>
        public int RestoreRank => Restore switch { "FULL" => 0, "PART" => 1, "NONE" => 2, _ => 3 };
        /// <summary>The server held it back because of something taken earlier (ForkVariants.Conflict).</summary>
        public bool Blocked => Result != 1;
        /// <summary>The feature both want (or the variant that names the other), null when the two stack.</summary>
        public string? ClashWith(VariantView b) =>
            Replaces.FirstOrDefault(x => b.Replaces.Any(y => y.Slot.Equals(x.Slot, StringComparison.OrdinalIgnoreCase))) is { Slot: not null } shared && shared.Slot.Length > 0 ? shared.Name
            : Excludes.Contains(b.Label, StringComparer.OrdinalIgnoreCase) || b.Excludes.Contains(Label, StringComparer.OrdinalIgnoreCase) ? b.Name
            : SubLevel && b.SubLevel ? b.Name : null;
    }
    public List<VariantView> Variants = new();
    public bool HasOptions => PickDomains || PickSchool || PickFamiliar || PickCompanion || PickCastAdvance || ClassAdvanceChoices.Count > 1 || Variants.Count > 0;
    public IEnumerable<string> ErrorsFor(params string[] codes) => Errors.Where(e => codes.Contains(e.Code)).Select(e => e.Message);

    /// <summary>A plan's castAdvance / castAdvanceDivine ({choices, chosen}, absent when the level raises none): fills the choices, returns the chosen.</summary>
    static int CastAdvance(JsonElement p, string name, List<int> choices)
    {
        if (!p.TryGetProperty(name, out var a) || a.ValueKind != JsonValueKind.Object) return -1;
        if (a.TryGetProperty("choices", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var c in list.EnumerateArray()) if (c.TryGetInt32(out int k)) choices.Add(k);
        return a.TryGetProperty("chosen", out var chosen) && chosen.TryGetInt32(out int n) ? n : -1;
    }

    public static LevelPlanView Parse(JsonElement p)
    {
        var v = new LevelPlanView
        {
            Ok = p.GetProperty("ok").GetBoolean(),
            Class = p.GetProperty("class").GetInt32(),
            NewLevel = p.GetProperty("newLevel").GetInt32(),
            NewClassLevel = p.GetProperty("newClassLevel").GetInt32(),
            HitDie = p.GetProperty("hitDie").GetInt32(),
            AbilityIncrease = p.GetProperty("abilityIncrease").GetBoolean(),
            PickDomains = p.GetProperty("pickDomains").GetBoolean(),
            PickSchool = p.GetProperty("pickSchool").GetBoolean(),
            BarredSchools = p.TryGetProperty("barredSchools", out var barred) ? barred.GetInt32() : 0,
            PickFamiliar = p.GetProperty("pickFamiliar").GetBoolean(),
            PickCompanion = p.GetProperty("pickCompanion").GetBoolean(),
        };
        if (p.TryGetProperty("companionLevel", out var companionLevel)) v.CompanionLevel = companionLevel.GetInt32();
        if (p.TryGetProperty("companionRow", out var companionRow) && companionRow.TryGetInt32(out int fixedRow)) v.CompanionRow = fixedRow;
        foreach (var (list, name) in new[] { (v.CompanionList, "companionList"), (v.CompanionHidden, "companionHidden") })
            if (p.TryGetProperty(name, out var rows) && rows.ValueKind == JsonValueKind.Array)
                foreach (var r in rows.EnumerateArray()) if (r.TryGetInt32(out int k)) list.Add(k);
        if (p.TryGetProperty("languages", out var tongues) && tongues.ValueKind == JsonValueKind.Object)
        {
            v.LanguageSlots = tongues.GetProperty("slots").GetInt32();
            foreach (var (list, name) in new[] { (v.OwnLanguages, "own"), (v.LanguageChoices, "choices") })
                foreach (var l in tongues.GetProperty(name).EnumerateArray())
                {
                    string text = l.GetProperty("name").GetString() ?? "";
                    if (l.TryGetProperty("common", out var common) && common.ValueKind == JsonValueKind.True) text = UiLanguage.F("{0} (everyone uses it)", text);
                    if (l.TryGetProperty("minor", out var minor) && minor.ValueKind == JsonValueKind.True) v.MinorLanguages.Add(l.GetProperty("id").GetInt32());
                    list.Add((l.GetProperty("id").GetInt32(), text));
                }
        }
        if (p.TryGetProperty("variants", out var vars) && vars.ValueKind == JsonValueKind.Array)
            foreach (var x in vars.EnumerateArray())
            {
                string S(string n) => x.TryGetProperty(n, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : "";
                var reps = new List<(string, string)>();
                if (x.TryGetProperty("replaces", out var rl) && rl.ValueKind == JsonValueKind.Array)
                    foreach (var r in rl.EnumerateArray()) reps.Add((r.GetProperty("slot").GetString() ?? "", r.GetProperty("name").GetString() ?? ""));
                var exc = new List<string>();
                if (x.TryGetProperty("excludes", out var xl) && xl.ValueKind == JsonValueKind.Array)
                    foreach (var r in xl.EnumerateArray()) exc.Add(r.GetString() ?? "");
                v.Variants.Add(new VariantView(S("label"), S("name"), S("desc"), S("kind"), x.TryGetProperty("level", out var lv) ? lv.GetInt32() : 0,
                    x.TryGetProperty("result", out var rs) ? rs.GetInt32() : 1, reps, exc, S("restore").ToUpperInvariant(), S("source")));
            }
        v.CastAdvanceChosen = CastAdvance(p, "castAdvance", v.CastAdvanceChoices);
        v.CastAdvanceDivineChosen = CastAdvance(p, "castAdvanceDivine", v.CastAdvanceDivineChoices);
        v.ClassAdvanceChosen = CastAdvance(p, "classAdvance", v.ClassAdvanceChoices);
        foreach (var e in p.GetProperty("errors").EnumerateArray()) v.Errors.Add((e.GetProperty("code").GetString() ?? "", e.GetProperty("message").GetString() ?? ""));
        var sp = p.GetProperty("skillPoints");
        v.SkillAvailable = sp.GetProperty("available").GetInt32();
        v.SkillCarried = sp.GetProperty("carried").GetInt32();
        v.SkillGained = sp.GetProperty("gained").GetInt32();
        v.SkillSpent = sp.GetProperty("spent").GetInt32();
        v.SkillLeft = sp.GetProperty("left").GetInt32();
        foreach (var s in p.GetProperty("skills").EnumerateArray())
            v.Skills.Add((s.GetProperty("id").GetInt32(), s.GetProperty("cost").GetInt32(), s.GetProperty("max").GetInt32(), s.GetProperty("current").GetInt32(), s.GetProperty("classSkill").GetBoolean()));
        var f = p.GetProperty("feats");
        v.GeneralSlots = f.GetProperty("general").GetInt32();
        v.BonusSlots = f.GetProperty("bonus").GetInt32();
        v.Granted = Ints(f.GetProperty("granted"));
        v.GeneralChoices = Ints(f.GetProperty("generalChoices"));
        v.BonusChoices = Ints(f.GetProperty("bonusChoices"));
        if (f.TryGetProperty("groups", out var gr) && gr.ValueKind == JsonValueKind.Array)
            foreach (var g in gr.EnumerateArray())
            {
                v.PickGroups.Add((g.GetProperty("name").GetString() ?? "", g.GetProperty("slots").GetInt32(), Ints(g.GetProperty("choices"))));
                if (g.TryGetProperty("repeat", out var again) && again.GetInt32() > 0) v.Repeatable.UnionWith(Ints(g.GetProperty("choices")));
            }
        if (f.TryGetProperty("lockedChoices", out var lk) && lk.ValueKind == JsonValueKind.Array)
            foreach (var l in lk.EnumerateArray())
                v.LockedChoices.Add((l.GetProperty("feat").GetInt32(), l.GetProperty("bonus").GetBoolean(), l.GetProperty("why").GetString() ?? ""));
        if (p.TryGetProperty("maneuvers", out var man))
        {
            v.ManeuverSlots = man.TryGetProperty("slots", out var mSlots) ? mSlots.GetInt32() : 0;
            v.StanceSlots = man.TryGetProperty("stances", out var stn) ? stn.GetInt32() : 0;
            if (man.TryGetProperty("stanceSpells", out var ssp) && ssp.ValueKind == JsonValueKind.Array)
                foreach (var v2 in ssp.EnumerateArray()) if (v2.TryGetInt32(out int s2)) v.StanceSpells.Add(s2);
            v.CanSwapManeuvers = man.TryGetProperty("canSwap", out var cs2) && cs2.ValueKind == JsonValueKind.True;
            if (man.TryGetProperty("known", out var kn) && kn.ValueKind == JsonValueKind.Array)
                foreach (var k2 in kn.EnumerateArray())
                    v.KnownManeuvers.Add(new ManeuverEntry(
                        k2.TryGetProperty("spell", out var ksp) ? ksp.GetInt32() : -1,
                        k2.TryGetProperty("level", out var klv) ? klv.GetInt32() : 1,
                        k2.TryGetProperty("stance", out var kst) && kst.ValueKind == JsonValueKind.True,
                        true, ""));
            if (man.TryGetProperty("entries", out var ens) && ens.ValueKind == JsonValueKind.Array)
                foreach (var e3 in ens.EnumerateArray())
                    v.ManeuverEntries.Add(new ManeuverEntry(
                        e3.TryGetProperty("spell", out var sp3) ? sp3.GetInt32() : -1,
                        e3.TryGetProperty("level", out var lv3) ? lv3.GetInt32() : 1,
                        e3.TryGetProperty("stance", out var st3) && st3.ValueKind == JsonValueKind.True,
                        e3.TryGetProperty("enabled", out var en3) && en3.ValueKind == JsonValueKind.True,
                        e3.TryGetProperty("why", out var wh3) ? wh3.GetString() ?? "" : ""));
        }
        if (p.TryGetProperty("spellSwap", out var swap) && swap.ValueKind == JsonValueKind.Object)
        {
            v.CanSwapSpells = true;
            v.SpellSwapClass = swap.GetProperty("class").GetInt32();
            foreach (var k in swap.GetProperty("known").EnumerateArray()) v.SwappableSpells.Add((k.GetProperty("spell").GetInt32(), k.GetProperty("level").GetInt32()));
            foreach (var kv in swap.GetProperty("choices").EnumerateObject()) v.SwapChoices[int.Parse(kv.Name)] = Ints(kv.Value);
        }
        if (p.TryGetProperty("mantleSwap", out var mantles) && mantles.ValueKind == JsonValueKind.Object)
        {
            v.CanSwapMantles = true;
            v.MantlePrimary = Ints(mantles.GetProperty("primary"));
            v.MantleSecondary = Ints(mantles.GetProperty("secondary"));
        }
        foreach (var s in p.GetProperty("spells").EnumerateArray())
        {
            var pick = new SpellPickView { Class = s.GetProperty("class").GetInt32(), AnyLevel = s.GetProperty("anyLevel").GetInt32(), MaxLevel = s.GetProperty("maxLevel").GetInt32() };
            pick.AdvancedLearning = s.TryGetProperty("advanced", out var adv) && adv.ValueKind == JsonValueKind.True;
            pick.Kind = s.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String ? kind.GetString() ?? "" : "";
            foreach (var kv in s.GetProperty("perLevel").EnumerateObject()) pick.PerLevel[int.Parse(kv.Name)] = kv.Value.GetInt32();
            foreach (var kv in s.GetProperty("choices").EnumerateObject()) pick.Choices[int.Parse(kv.Name)] = Ints(kv.Value);
            foreach (var kv in s.GetProperty("granted").EnumerateObject()) pick.Granted[int.Parse(kv.Name)] = Ints(kv.Value);
            v.Spells.Add(pick);
        }
        if (p.TryGetProperty("stats", out var st) && st.ValueKind == JsonValueKind.Object)
        {
            v.Abilities = Ints(st.GetProperty("abilities")).ToArray();
            v.Bab = st.GetProperty("bab").GetInt32();
            v.Fortitude = st.GetProperty("fortitude").GetInt32();
            v.Reflex = st.GetProperty("reflex").GetInt32();
            v.Will = st.GetProperty("will").GetInt32();
        }
        if (p.TryGetProperty("auto", out var auto) && auto.ValueKind == JsonValueKind.Object) v.Auto = auto.Clone();
        return v;
    }

    static List<int> Ints(JsonElement a) => a.EnumerateArray().Select(x => x.GetInt32()).ToList();
}
