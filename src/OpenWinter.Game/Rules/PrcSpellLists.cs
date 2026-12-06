using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// One row of a PRC class spell table: the spell and the feat that unlocks it. PRC stores a class's
/// spell list in <c>cls_spell_&lt;class&gt;.2da</c>, whose name follows the class's SpellGainTable
/// (<c>CLS_SPGN_XXX</c> → <c>CLS_SPELL_XXX</c>); every one of the 33 tables in PRC 8 shares the same
/// columns (Label, Level, FeatID, IPFeatID, SpellID, RealSpellID, ReqFeat[, AL]).
///
/// <para><b>AL is not decoration.</b> <c>prc_classes.2da</c> says a class uses Advanced Learning
/// when its own <c>AL</c> is 1; the per-spell <c>AL</c> in a cls_spell table then marks the spell as
/// part of the Advanced Learning pool rather than the class's normal list.  PRC's level-up UI reads
/// it with <c>Get2DACache(sFile, "AL", spellbookId)</c> (<c>prc_nui_lv_inc.nss</c>) and excludes
/// AL=1 for the Archivist.  A port that ignores this column treats the pool as normal spells.</para>
/// </summary>
public readonly record struct PrcClassSpell(
    int Row, int Level, int Spell, int Feat, int ImprovedFeat, int RequiredFeat, bool AdvancedLearning);

/// <summary>
/// Reads PRC's per-class spell tables without knowing any class by name: the table is derived from
/// <c>classes.2da</c>'s SpellGainTable, so a new PRC class is picked up without code changes, and a
/// module without PRC simply gets an empty list (the native spells.2da path is used instead).
///
/// What a character has actually learnt lives in PRC's persistent arrays on the player:
/// <c>Spellbook_Known_&lt;class&gt;_&lt;level&gt;</c> holds the count and
/// <c>Spellbook_Known_&lt;class&gt;_&lt;level&gt;_&lt;i&gt;</c> the table row of each learnt spell.
/// </summary>
public static class PrcSpellLists
{
    // Weak keys: a world replaced by loading a save must stay collectable.
    static readonly ConditionalWeakTable<World, Dictionary<int, Dictionary<int, PrcClassSpell>>> Rows = [];
    static readonly ConditionalWeakTable<World, Dictionary<int, Dictionary<int, int>>> BaseLevels = [];

    /// <summary>
    /// The class's PRC spell table name (lower case), or "" when the class has none.
    /// Prepared classes use <c>SpellGainTable</c> (<c>CLS_SPGN_XXX</c>) and spontaneous ones
    /// <c>SpellKnownTable</c> (<c>CLS_KNOW_XXX</c>); both map onto <c>CLS_SPELL_XXX</c>.
    /// </summary>
    public static string TableName(World w, int cls)
    {
        var t = w.Resources.TwoDA("classes");
        foreach (var column in new[] { "SpellGainTable", "SpellKnownTable" })
        {
            var value = t.Get(cls, column).ToUpperInvariant();
            if (value.Length == 0) continue;
            var name = value.Replace("SPGN", "SPELL").Replace("KNOWN", "SPELL").Replace("KNOW", "SPELL");
            if (name.Contains("SPELL")) return name.ToLowerInvariant();
        }
        return "";
    }

    /// <summary>The class's spell table by 2DA row (what PRC stores in its known arrays).</summary>
    public static Dictionary<int, PrcClassSpell> TableRows(World w, int cls)
    {
        var perWorld = Rows.GetValue(w, _ => []);
        if (perWorld.TryGetValue(cls, out var cached)) return cached;
        var name = TableName(w, cls);
        var map = name.Length > 0 ? ReadTable(w.Resources.TwoDA(name)) : [];
        perWorld[cls] = map;
        return map;
    }

    /// <summary>
    /// Parses one cls_spell table.  This is the only reader for these files: the Archivist catalog,
    /// known-spell migration and the generic PRC list all go through it, so "what a row means" is
    /// defined once (and a newly noticed column is added once).
    /// </summary>
    public static Dictionary<int, PrcClassSpell> ReadTable(TwoDA t)
    {
        var map = new Dictionary<int, PrcClassSpell>();
        if (t.RowCount == 0) return map;
        bool hasImproved = t.ColumnIndex("IPFeatID") >= 0;
        bool hasRequired = t.ColumnIndex("ReqFeat") >= 0;
        bool hasAdvanced = t.ColumnIndex("AL") >= 0;
        for (int row = 0; row < t.RowCount; row++)
        {
            int level = t.GetInt(row, "Level", -1);
            int spell = t.GetInt(row, "RealSpellID", -1);
            if (spell < 0) spell = t.GetInt(row, "SpellID", -1);
            if (level < 0 || level > 9 || spell < 0) continue;
            map[row] = new PrcClassSpell(
                row, level, spell, t.GetInt(row, "FeatID", -1),
                hasImproved ? t.GetInt(row, "IPFeatID", -1) : -1,
                hasRequired ? t.GetInt(row, "ReqFeat", -1) : -1,
                hasAdvanced && t.GetInt(row, "AL") != 0);
        }
        return map;
    }

    /// <summary>Every row of the class's PRC list, including metamagic variants.</summary>
    public static List<PrcClassSpell> For(World w, int cls) => TableRows(w, cls).Values.ToList();

    /// <summary>Whether the class has a PRC spell table at all (i.e. the class comes from PRC).</summary>
    public static bool Exists(World w, int cls) => TableRows(w, cls).Count > 0;

    /// <summary>
    /// PRC's <c>GetIsDivineSpell()</c> (<c>prc_inc_spells.nss</c>): a level on one of the four divine
    /// base-class columns of <c>spells.2da</c>.  A class's own cls_spell table is <b>not</b> proof of
    /// divinity — PRC's Archivist table also carries its Advanced Learning pool, which contains arcane
    /// spells (Color Spray, Acid Storm, ...).
    /// </summary>
    public static bool IsDivineSpell(TwoDA spells, int spell) =>
        HasSpellLevel(spells, spell, "Cleric") || HasSpellLevel(spells, spell, "Druid")
        || HasSpellLevel(spells, spell, "Ranger") || HasSpellLevel(spells, spell, "Paladin");

    /// <summary>PRC's <c>GetIsArcaneSpell()</c>: a level on Bard or Wiz_Sorc.</summary>
    public static bool IsArcaneSpell(TwoDA spells, int spell) =>
        HasSpellLevel(spells, spell, "Bard") || HasSpellLevel(spells, spell, "Wiz_Sorc");

    public static bool IsDivineSpell(World w, int spell) => IsDivineSpell(w.Resources.TwoDA("spells"), spell);

    public static bool IsArcaneSpell(World w, int spell) => IsArcaneSpell(w.Resources.TwoDA("spells"), spell);

    static bool HasSpellLevel(TwoDA spells, int spell, string column)
    {
        var value = spells.Get(spell, column);
        return value.Length > 0 && int.TryParse(value, out _);
    }

    /// <summary>
    /// Each spell at its <b>base</b> level: PRC's table also lists metamagic variants ("Extended Bless")
    /// at the level the metamagic pushes them to, which must not inflate the spell's own level — the cost
    /// belongs to preparing, not to the spell.
    /// </summary>
    static Dictionary<int, int> BaseLevelMap(World w, int cls)
    {
        var perWorld = BaseLevels.GetValue(w, _ => []);
        if (perWorld.TryGetValue(cls, out var cached)) return cached;
        var map = new Dictionary<int, int>();
        foreach (var row in For(w, cls))
            map[row.Spell] = map.TryGetValue(row.Spell, out int known) ? Math.Min(known, row.Level) : row.Level;
        perWorld[cls] = map;
        return map;
    }

    /// <summary>The spell's base level in this class's PRC list, or -1 when it isn't on it.</summary>
    public static int BaseLevel(World w, int cls, int spell) =>
        BaseLevelMap(w, cls).TryGetValue(spell, out int level) ? level : -1;

    /// <summary>
    /// Spells of one level, each spell at its base level. Spells that are only in the Advanced Learning pool (AL=1 rows,
    /// e.g. the warmage's wizard evocations) are not on the class's normal list.
    /// </summary>
    public static IEnumerable<int> SpellsOfLevel(World w, int cls, int level)
    {
        var normal = NormalSpells(w, cls);
        return BaseLevelMap(w, cls).Where(kv => kv.Value == level && normal.Contains(kv.Key)).Select(kv => kv.Key);
    }

    static readonly ConditionalWeakTable<World, Dictionary<int, HashSet<int>>> NormalSets = [];

    /// <summary>Spells with at least one row outside the Advanced Learning pool.</summary>
    static HashSet<int> NormalSpells(World w, int cls)
    {
        var perWorld = NormalSets.GetValue(w, _ => []);
        if (perWorld.TryGetValue(cls, out var cached)) return cached;
        var set = For(w, cls).Where(r => !r.AdvancedLearning).Select(r => r.Spell).ToHashSet();
        perWorld[cls] = set;
        return set;
    }

    /// <summary>The Advanced Learning pool (AL=1 rows that aren't also on the normal list), each spell at its lowest level there.</summary>
    public static IEnumerable<(int Level, int Spell)> AdvancedLearningSpells(World w, int cls)
    {
        var normal = NormalSpells(w, cls);
        return For(w, cls).Where(r => r.AdvancedLearning && !normal.Contains(r.Spell))
            .GroupBy(r => r.Spell).Select(g => (g.Min(r => r.Level), g.Key));
    }

    /// <summary>
    /// Spells the character has learnt, from PRC's persistent arrays (<c>Spellbook_Known_*</c>) on the
    /// player, or — for classes that learn through feats instead — from the feats it holds. Each entry is
    /// reported at the spell's base level.
    /// </summary>
    public static IEnumerable<(int Level, int Spell)> Known(World w, Creature c, int cls)
    {
        var rows = TableRows(w, cls);
        var levels = BaseLevelMap(w, cls);
        var seen = new HashSet<int>();
        string prefix = $"Spellbook_Known_{cls}_";
        // PRC 的数组里存的直接就是「法术 id」（不是 2DA 行号）：键的第三段是环，值是 spells.2da 行。
        // 同一法术可能有多个变体条目（不同环），取最小的环作为它的基础环。
        var byLevel = new Dictionary<int, HashSet<int>>();
        // 自发施法的新法术书（战法师、天佑者、魅惑师……）另有一个持久数组：
        // Spellbook<职业> = 个数，Spellbook<职业>_<i> = cls_spell 行号（inc_sp_gain_mem.nss GetSpellsKnown_Array）。
        string spont = $"Spellbook{cls}";
        bool readSpont = SpontaneousLearning.Handles(w, cls);
        var spontVars = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        void Take(string name, int value)
        {
            if (readSpont && name.StartsWith(spont, StringComparison.OrdinalIgnoreCase)
                && (name.Length == spont.Length || name[spont.Length] == '_'))
                spontVars.TryAdd(name, value);
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return;
            var parts = name[prefix.Length..].Split('_');
            if (parts.Length != 2) return;
            if (!int.TryParse(parts[0], out int level) || level < 0 || level > 9) return;
            if (value <= 0) return;
            if (!byLevel.TryGetValue(level, out var set)) byLevel[level] = set = [];
            set.Add(value);
        }
        foreach (var (name, value) in c.Locals.Ints) Take(name, value);
        foreach (var (name, value) in c.Locals.Strings)
            if (int.TryParse(value, out int v)) Take(name, v);
        // PRC 的 token 是物品（装备里的隐藏物品 / 再套一层的子物品），持久数组挂在它的 VarTable 上。
        // 这里把装备、背包、以及它们容器的内容全部递归走一遍。
        foreach (var item in AllItemsDeep(w, c))
        {
            if (item.IsDestroyed) continue;
            foreach (var (name, value) in item.Locals.Ints) Take(name, value);
            foreach (var (name, value) in item.Locals.Strings)
                if (int.TryParse(value, out int iv)) Take(name, iv);
        }
        foreach (var (name, value) in Template(c)) Take(name, value);
        // 运行时对象上还没有（首次打开、且导入没生效）才读存档，避免每次刷新都扫盘
        if (byLevel.Count == 0 && spontVars.Count == 0)
            foreach (var (name, value) in SaveVars(w, c)) Take(name, value);
        if (spontVars.TryGetValue(spont, out int spontSize))
            for (int i = 0; i < spontSize && i < 1000; i++)
            {
                if (!spontVars.TryGetValue($"{spont}_{i}", out int row) || !rows.TryGetValue(row, out var r) || r.Spell < 0) continue;
                int level = levels.TryGetValue(r.Spell, out int b) ? b : r.Level;
                if (level < 0 || level > 9) continue;
                if (!byLevel.TryGetValue(level, out var set)) byLevel[level] = set = [];
                set.Add(r.Spell);
            }

        var lowest = new Dictionary<int, int>();
        foreach (var (level, spells) in byLevel)
            foreach (int spell in spells)
                lowest[spell] = lowest.TryGetValue(spell, out int known) ? Math.Min(known, level) : level;

        foreach (var (spell, level) in lowest)
        {
            if (!seen.Add(spell)) continue;
            yield return (level, spell);
        }

        // Feat-driven tables (classes whose learnt set really is feats) as a fallback.
        foreach (var row in rows.Values)
        {
            if (row.Feat < 0) continue;
            if (!CreatureRules.HasFeat(w, c, row.Feat, ignoreUses: true)
                && !(row.ImprovedFeat >= 0 && CreatureRules.HasFeat(w, c, row.ImprovedFeat, ignoreUses: true))) continue;
            if (!levels.TryGetValue(row.Spell, out int baseLevel) || !seen.Add(row.Spell)) continue;
            yield return (baseLevel, row.Spell);
        }
    }

    static readonly ConditionalWeakTable<Creature, Dictionary<string, int>> TemplateVars = [];

    /// <summary>
    /// A variable as an integer. PRC's arrays usually sit in the creature's live locals, but a character
    /// loaded from a save may have them only in the template it was built from, so both are consulted.
    /// </summary>
    static int Local(World w, Creature c, string name, int fallback)
    {
        if (c.Locals.Ints.TryGetValue(name, out int i)) return i;
        if (c.Locals.Strings.TryGetValue(name, out var s) && int.TryParse(s, out int fromString)) return fromString;
        if (c.Locals.Floats.TryGetValue(name, out float f)) return (int)f;
        if (Template(c).TryGetValue(name, out int t)) return t;
        if (SaveVars(w, c).TryGetValue(name, out int v)) return v;
        return fallback;
    }

    /// <summary>The template's vars as ints: 递归走完整个模板 GFF（PRC 的 token 可能嵌在更深一层）。</summary>
    static Dictionary<string, int> Template(Creature c)
    {
        if (TemplateVars.TryGetValue(c, out var cached)) return cached;
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        CollectVars(c.Template, map);
        TemplateVars.AddOrUpdate(c, map);
        return map;
    }

    static readonly Dictionary<uint, (DateTime At, Dictionary<string, int> Vars)> SaveCache = [];

    /// <summary>Last save scan result, for the spellbook diagnostic.</summary>
    public static string SaveDebug = "(not scanned)";

    /// <summary>
    /// PRC 把「已学法术」写进角色的持久数组，而 OW 读档时不会把这些原版变量带进运行时对象：
    /// 最近一次存档的 player.bic 里仍保留着它们，这里直接读那份文件（按修改时间缓存）。
    /// </summary>
    static Dictionary<string, int> _merged = new(StringComparer.OrdinalIgnoreCase);
    static DateTime _mergedAt;
    static double _nextScan;

    /// <summary>
    /// PRC 的已学法术存在隐藏 token 的持久数组里，OW 读档不会把它带进运行时对象。这里直接读当前存档的
    /// player.bic：只找「存档目录/player.bic」这一层（不递归扫盘），结果缓存 10 秒，避免卡顿。
    /// </summary>
    static string? _savePath;
    static DateTime _saveMtime;
    static Dictionary<string, int> _saveMap = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// PRC 的已学法术存在角色的持久变量 / 隐藏 token 里，OW 读档不会把它们带进运行时对象，所以从
    /// **这个角色自己的**存档文件里补读一次并缓存（文件 mtime 变了才重新解析）。
    ///
    /// 只认「文件名属于这个角色」的那一份：OW 把 PC 存成 `<角色名>.bic`。
    /// **绝不退而求其次去读别的存档 / 人物卡** —— 否则换一张卡游玩时会凭空多出别人学过的法术。
    /// 找不到就返回空，让内存里的 locals / 模板 / token 扫描去提供数据。
    /// </summary>
    static Dictionary<string, int> SaveVars(World w, Creature c)
    {
        try
        {
            // 快速路径：缓存的存档没变
            if (_savePath != null && File.Exists(_savePath) && File.GetLastWriteTimeUtc(_savePath) == _saveMtime)
                return _saveMap;

            var roots = new List<string>();
            string? exeDir = Path.GetDirectoryName(Environment.ProcessPath);
            if (exeDir != null)
            {
                roots.Add(Path.Combine(exeDir, "userdata", "saves"));
                roots.Add(Path.Combine(exeDir, "userdata", "localvault"));
            }
            roots.Add(w.Resources.Paths.UserFolder("saves"));
            roots.Add(w.Resources.Paths.UserFolder("localvault"));

            string want = c.Name?.ToString() ?? "";
            if (want.Length == 0) { SaveDebug = "the character has no name; the saves are not scanned"; return _saveMap; }

            // 收集候选 .bic，按修改时间从新到旧：第一个「属于这个角色」的就是要读的那份
            var candidates = new List<FileInfo>();
            foreach (var root in roots.Distinct())
            {
                if (!Directory.Exists(root)) continue;
                var files = new List<string>();
                try
                {
                    // saves 下面一个存档一个子目录；localvault 直接放 .bic
                    foreach (var dir in Directory.EnumerateDirectories(root)) files.AddRange(Directory.EnumerateFiles(dir, "*.bic"));
                }
                catch { }
                try { files.AddRange(Directory.EnumerateFiles(root, "*.bic")); } catch { }
                foreach (var file in files)
                {
                    try
                    {
                        var fi = new FileInfo(file);
                        if (fi.Exists && fi.Length >= 4096) candidates.Add(fi);
                    }
                    catch { }
                }
            }
            candidates.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));

            FileInfo? best = null;
            string bestWhy = "";
            foreach (var fi in candidates)
            {
                // ① 文件名就是角色名（OW 的 <角色名>.bic）
                if (NameMatches(Path.GetFileNameWithoutExtension(fi.Name), want)) { best = fi; bestWhy = "file name"; break; }
                // ② 文件名不是（例如老存档的 player.bic），就打开文件核对里面的角色名；
                //    对不上的一律跳过 —— 绝不读别人的卡
                if (NameMatches(CharacterNameOf(fi.FullName, fi), want)) { best = fi; bestWhy = "name inside the save"; break; }
            }
            if (best == null) { SaveDebug = $"no save belongs to \"{want}\"; only memory and tokens are used"; return _saveMap; }

            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            CollectVars(Gff.Read(File.ReadAllBytes(best.FullName)), map);
            _savePath = best.FullName;
            _saveMtime = best.LastWriteTimeUtc;
            SaveDebug = $"{best.FullName.Replace('\\', '/')} (matched by {bestWhy}, {map.Count} variables)";
            return _saveMap = map;
        }
        catch (Exception e)
        {
            SaveDebug = "loading the save failed: " + e.Message;
            return _saveMap;
        }
    }

    static string Normalize(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char ch in s) if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    static readonly Dictionary<string, (DateTime Mtime, string Name)> IdentityCache = [];

    /// <summary>
    /// 存档 .bic 里的角色名（FirstName + LastName）。OW 的存档文件名可能是 <c>player.bic</c>，
    /// 也可能是 <c>&lt;角色名&gt;.bic</c>，所以文件名对不上时打开文件本身核对。
    /// 只读前 8KB 就够判断（GFF 头 + 结构表在文件开头）——不行就整个读。
    /// </summary>
    static string CharacterNameOf(string path, FileInfo fi)
    {
        if (IdentityCache.TryGetValue(path, out var cached) && cached.Mtime == fi.LastWriteTimeUtc && cached.Name.Length > 0)
            return cached.Name;
        string name = "";
        try
        {
            name = (ReadName(File.ReadAllBytes(path)) ?? "");
        }
        catch { }
        IdentityCache[path] = (fi.LastWriteTimeUtc, name);
        return name;

        static string? ReadName(byte[] bytes)
        {
            var g = Gff.Read(bytes);
            string first = g.GetLocString("FirstName").FirstString;
            string last = g.GetLocString("LastName").FirstString;
            return (first + " " + last).Trim();
        }
    }

    /// <summary>存档文件名是否属于这个角色：OW 用角色名当文件名，可能是全名也可能是名。</summary>
    static bool NameMatches(string stem, string name)
    {
        if (name.Length == 0) return false;
        var a = Normalize(stem);
        var b = Normalize(name);
        if (a.Length < 3 || b.Length < 3) return false;
        return a == b || b.StartsWith(a, StringComparison.Ordinal) || a.StartsWith(b, StringComparison.Ordinal);
    }

    /// <summary>
    /// Collects every VarTable entry anywhere in a GFF tree. PRC keeps its persistent arrays on the
    /// player's hidden token, which sits nested inside the character file, not on its root VarTable.
    /// </summary>
    public static void CollectVars(GffStruct s, Dictionary<string, int> map, int depth = 0)
    {
        if (depth > 8) return;
        if (s.Has("VarTable"))
            foreach (var v in s.GetList("VarTable"))
            {
                string name = v.GetString("Name");
                if (name.Length == 0) continue;
                if (map.ContainsKey(name)) continue;
                switch (v.GetInt("Type"))
                {
                    case 1: map[name] = (int)v.GetInt("Value"); break;
                    case 2: map[name] = (int)v.GetFloat("Value"); break;
                    case 3: if (int.TryParse(v.GetString("Value"), out int n)) map[name] = n; break;
                }
            }
        foreach (var f in s.Fields)
        {
            if (f.Value is GffStruct inner) CollectVars(inner, map, depth + 1);
            else if (f.Value is List<GffStruct> list)
                foreach (var e in list) CollectVars(e, map, depth + 1);
        }
    }

    /// <summary>
    /// 角色身上所有物品，**递归进容器**：装备、背包、装备里套的子物品（PRC 的 token 常常是
    /// 「装备的物品里的第一个子物品」，只扫一层会漏掉）。
    /// </summary>
    static IEnumerable<Item> AllItemsDeep(World w, Creature c)
    {
        var seen = new HashSet<uint>();
        var stack = new Stack<Item>();
        List<Item> top;
        try { top = w.Inventory.AllItems(c).ToList(); }
        catch { yield break; }
        for (int i = top.Count - 1; i >= 0; i--) stack.Push(top[i]);
        while (stack.Count > 0)
        {
            var item = stack.Pop();
            if (item == null || item.IsDestroyed || !seen.Add(item.Id)) continue;
            yield return item;
            List<Item> children;
            try { children = item.Inventory.ToList(); } catch { continue; }
            for (int i = children.Count - 1; i >= 0; i--) stack.Push(children[i]);
        }
    }

    /// <summary>How many of the class's learned-spell variables exist, for diagnostics.</summary>
    public static int LocalCount(World w, Creature c, int cls)
    {
        string prefix = $"Spellbook_Known_{cls}_";
        var t = Template(c);
        return c.Locals.Ints.Count(kv => kv.Key.StartsWith(prefix))
            + c.Locals.Strings.Count(kv => kv.Key.StartsWith(prefix))
            + t.Count(kv => kv.Key.StartsWith(prefix))
            + SaveVars(w, c).Count(kv => kv.Key.StartsWith(prefix));
    }

    /// <summary>
    /// Merges what the character has learnt into the class's known spells. PRC keeps the learnt set in the
    /// player's persistent arrays (see <see cref="Known"/>), so this is where the native book learns about it.
    /// </summary>
    static readonly HashSet<uint> Imported = [];

    /// <summary>
    /// OW 读档时会把原版 VarTable 丢掉一部分（PRC 的已学法术数组就在其中）。这里把最近存档里
    /// 仍然存在的 PRC 变量补回运行时对象，之后正常存盘就会一直保留。
    /// </summary>
    public static void ImportFromSave(World w, Creature c)
    {
        if (!Imported.Add(c.Id)) return;
        var saved = SaveVars(w, c);
        if (saved.Count == 0) return;
        int added = 0;
        foreach (var (name, value) in saved)
        {
            if (!name.StartsWith("Spellbook", StringComparison.OrdinalIgnoreCase)
                && !name.StartsWith("PRC", StringComparison.OrdinalIgnoreCase)) continue;
            if (c.Locals.Ints.ContainsKey(name)) continue;
            c.Locals.Ints[name] = value;
            added++;
        }
        if (added > 0) Console.WriteLine($"[prc] restored {added} variables from the save for player {c.Name}");
    }

    public static void RefreshKnown(World w, Creature c)
    {
        ImportFromSave(w, c);
        // 旧存档里的卷宗法术专长（PRC 实现方式）：迁移完的那些可以丢了
        ArchvFeatCleanup.Run(w, c);
        ManeuverFeats.Migrate(w, c);
        // 邪术／言灵／秘术：OW 升级时写进 cc.KnownSpells（原生），旧存档只有 PRC 专长：合并进来，不走下面的整表替换。
        PrcKnownLearning.MergeKnown(w, c);
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cc = c.Classes[ci];
            if (PrcKnownLearning.SystemOf(cc.Class) != null || !Exists(w, cc.Class)) continue;
            if (cc.Class == ArchvSpellbook.ClassArchivist)
            {
                // 卷宗学者的法术书已经搬到引擎自己的模型里（等级/抄录直接写 cc.KnownSpells），
                // PRC 那张数组只用来补历史存档：**合并**，不能整体替换，否则刚学会的会被清掉。
                foreach (var (level, spell) in Known(w, c, cc.Class))
                    if (level >= 0 && level <= 9 && !cc.KnownSpells[level].Contains(spell))
                        cc.KnownSpells[level].Add(spell);
                // 顺手把放错环位、或已不在（筛过纯奥术的）目录里的条目清掉：
                // 旧版本把 cls_spell_archv 的 AL=1 池当普通表，彩喷、酸雨暴等纯奥术因此进过书。
                // 目录为空（没有卷宗表）时不做清理，避免把整本书误删。
                if (ArchvSpellbook.Exists(w))
                    for (int lvl = 0; lvl < 10; lvl++)
                        cc.KnownSpells[lvl].RemoveAll(sp =>
                            (w.ArchvAllSpells ? ArchvSpellbook.LevelUpFind(w, sp) : ArchvSpellbook.Find(w, sp))
                                is not { } entry || entry.Level != lvl);
                continue;
            }
            if (SpontaneousLearning.Handles(w, cc.Class))
            {
                // 自发施法职业已经由 OW 自己的界面学法术（直接写 cc.KnownSpells）：PRC 的数组/专长只用来补旧存档，
                // **合并**而不是替换；换掉的（OW_SPK_F_*）不合并回来。会全表的顺手补齐已开放的环。
                foreach (var (level, spell) in Known(w, c, cc.Class))
                    if (level >= 0 && level <= 9 && !cc.KnownSpells[level].Contains(spell) && !SpontaneousLearning.IsForgotten(c, cc.Class, spell))
                        cc.KnownSpells[level].Add(spell);
                SpontaneousLearning.FillKnowsAll(w, c, cc);
                continue;
            }
            var now = Known(w, c, cc.Class).ToList();
            // 其它 PRC 职业的已知法术完全由 PRC 的数组决定：整体替换，避免历史残留堆在书里。
            // 有 SpellKnownTable 的职业（诗人、术士等）是在升级界面里学的，学到的只在 cc.KnownSpells，
            // PRC 的数组里没有：只能合并，整体替换会把整本书清空。
            if (!Progression.ProgressionRules.HasKnownTable(w, cc.Class))
                for (int lvl = 0; lvl < 10; lvl++) cc.KnownSpells[lvl].Clear();
            foreach (var (level, spell) in now)
                if (level >= 0 && level <= 9 && !cc.KnownSpells[level].Contains(spell)) cc.KnownSpells[level].Add(spell);
        }
    }
}
