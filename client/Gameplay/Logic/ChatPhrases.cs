using System.Text.RegularExpressions;

namespace OpenWinter.Client.Gameplay;

/// <summary>
/// The server's English chat lines in the interface language: whole lines from the translation table, and the lines
/// built around names (damage, kills, saved games) from their templates. Names are never rewritten.
/// </summary>
public static class ChatPhrases
{
    // 本地分支：偏好武器测试对话（PRC / 训练模块）：武器名保留，句子模板查表
    static readonly Regex DeityWeapon = new(@"^You have selected (.+?) as your deity's chosen weapon\.");

    // 训练模块/PRC 脚本的整句提示：即使翻译表因前缀、颜色标记或撇号差异没命中，也保证这几句中文。
    static readonly Dictionary<string, string> KnownZh = new(StringComparer.Ordinal)
    {
        ["Select your Deity's favoured weapon."] = "选择你的神祇偏好的武器。",
        ["This will grant you proficiency and weapon focus in that weapon."] = "这会让你在该武器上获得擅长与武器专攻。",
        ["This will grant you weapon proficiency at 1st level, weapon focus at 3rd level, and weapon specialization at 12th level in that weapon."] = "这会让你在该武器上获得 1 级武器擅长、3 级武器专攻、12 级武器专精。",
        ["You have selected {0} as your deity's chosen weapon."] = "你已选择 {0} 作为你神祇的偏好武器。",
        ["Is this correct?"] = "这样对吗？",
        ["Yes"] = "是",
        ["No"] = "否",
    };
    static readonly Regex Damage = new(@"^(.+?) damages (.+): (-?\d+) \(((?:-?\d+ [A-Za-z]+ ?)+)\)$");
    static readonly Regex Part = new(@"(-?\d+) ([A-Za-z]+)");
    static readonly Regex Kill = new(@"^(.+?) killed (.+)$");
    static readonly Regex Scribed = new(@"^(.+) has been scribed into the (.+) spellbook\.$");
    static readonly Regex LoreFailed = new(@"^Lore check failed \(DC (\d+)\); you cannot learn this spell yet\.$");
    static readonly Regex SavedGame = new(@"^(Loaded|Game saved|Saving failed|Loading failed): (.+)$");
    // 九剑（Tome of Battle）招式：PRC 脚本拼出来的句子，名字不能被改写
    static readonly Regex ManeuverSeconds = new(@"^You have (\d+) seconds? until maneuvers are recovered$");
    static readonly Regex ManeuverNotReadied = new(@"^(.+?) is not readied\.?$");
    static readonly Regex ManeuverExpendedAlready = new(@"^(.+?) is already expended\.?$");
    static readonly Regex ManeuverRecovering = new(@"^(.+?) is recovering Warblade maneuvers\.?$");
    static readonly Regex ManeuverGranted = new(@"^(.+?) is granted$");
    static readonly Regex ManeuverRecovered = new(@"^(.+?) (?:is )?recovered$");
    static readonly Regex ManeuverStarExpended = new(@"^\*(.+?)\s+(?:[Aa]lready\s+)?[Ee]xpended\s*(?:already)?\*$");
    // 豁免/技能检定播报：服务端拼的是 "名字 : 强韧豁免 : *成功* : (12 + 5 = 17 vs. DC: 15)"
    static readonly Regex CheckLine = new(@"^(.+?) : (.+?) : \*(immune|success|failure)\*( : \((.+?) \+ (.+?) = (.+?) vs\. DC: (\d+)\))?$");
    // 命中/未命中播报：服务端拼的是 "甲 attacks 乙 : *miss* : (7 + 14 = 21)"
    static readonly Regex AttackLine = new(@"^(.+?) attacks (.+?) : (\*[^*]+\*) : (\(.+\))$");
    // 夺命一击："Coup De Grace : 甲 attacks 乙 : *automatic hit* : (20 + 0 = 20)"
    static readonly Regex CoupLine = new(@"^(.+?) : (.+?) attacks (.+?) : (\*[^*]+\*) : (\(.+\))$");
    // 先攻："甲 : Initiative Roll : 13 : (3 + 10 = 13)"
    static readonly Regex Initiative = new(@"^(.+?) : Initiative Roll : (-?\d+) : \((.+)\)$");
    // 伤害减免/抗性/免疫："乙 : Damage Resistance absorbs 2 damage"
    static readonly Regex Absorb = new(@"^(.+?) : (Damage Reduction|Damage Resistance|Damage Immunity) absorbs (.+)$");
    // PRC 的整句星号提示："*Sneak Attack*"、"*Coup De Grace!*"
    static readonly Regex StarWord = new(@"^\*(.+?)\*$");
    // 模组脚本拼的「This <物件名> is locked and I cannot open it!」：物件名是中文（例如「门」），整句查表查不到，
    // 只能按模板翻。
    static readonly Regex LockedLine = new(@"^This (.+?) is locked(?: and I cannot open it)?[.!]?$", RegexOptions.IgnoreCase);
    /// <summary>检定标签里的词（"Fortitude Save vs. Death" 这种），逐词翻。</summary>
    static readonly string[] CheckLabelWords =
    {
        "Fortitude", "Reflex", "Will", "Save", "vs.", "Death", "Poison", "Spells", "Mind", "Traps",
        "Disease", "Fear", "Paralysis", "Sonic", "Acid", "Fire", "Cold", "Electrical", "Magic",
    };

    /// <param name="t">The table's translation of a text, or the text itself.</param>
    /// <summary>本地分支兜底：少数整句提示（偏好武器选单等）即使翻译表没命中也要翻出来。</summary>
    static string? KnownOne(string line, Func<string, string> t)
    {
        if (KnownZh.TryGetValue(line, out var zh)) return zh;
        if (DeityWeapon.Match(line) is { Success: true } dw)
            return string.Format(KnownZh["You have selected {0} as your deity's chosen weapon."], dw.Groups[1].Value);
        return null;
    }

    /// <summary>同上，并支持「说话人: 句子」前缀（前缀原样保留）。</summary>
    static string? Known(string line, Func<string, string> t)
    {
        if (KnownOne(line, t) is { } direct) return direct;
        int cut = line.IndexOf(": ", StringComparison.Ordinal);
        if (cut > 0 && KnownOne(line[(cut + 2)..], t) is { } tail) return line[..(cut + 2)] + tail;
        return null;
    }

    public static string Line(string text, Func<string, string> t)
    {
        var line = text.Trim();
        if (line.Length == 0) return text;
        if (t(line) is var whole && whole != line) return whole;
        // 本地分支的兜底：整句提示（含「说话人: 」前缀）走本地表
        if (Known(line, t) is { } known) return known;
        if (Damage.Match(line) is { Success: true } d)
        {
            var parts = Part.Replace(d.Groups[4].Value.Trim(), p => p.Groups[1].Value + " " + t(p.Groups[2].Value));
            return string.Format(t("{0} damages {1}: {2} ({3})"), d.Groups[1].Value, d.Groups[2].Value, d.Groups[3].Value, parts);
        }
        if (Scribed.Match(line) is { Success: true } sc)
            return string.Format(t("{0} has been scribed into the {1} spellbook."), sc.Groups[1].Value, sc.Groups[2].Value);
        if (LoreFailed.Match(line) is { Success: true } lf)
            return string.Format(t("Lore check failed (DC {0}); you cannot learn this spell yet."), lf.Groups[1].Value);
        if (SavedGame.Match(line) is { Success: true } s)
            return string.Format(t(s.Groups[1].Value + ": {0}"), t(s.Groups[2].Value));
        // "X killed Y" only where the table has it: an unchanged template gives the line back as it was.
        if (Kill.Match(line) is { Success: true } k && t("{0} killed {1}") is var template && template != "{0} killed {1}")
            return string.Format(template, k.Groups[1].Value, k.Groups[2].Value);
        // 九剑招式：倒计时和「X 没准备/已消耗/已恢复/被授予」这类，模板在翻译表里
        if (ManeuverSeconds.Match(line) is { Success: true } ms)
            return string.Format(t("You have {0} seconds until maneuvers are recovered"), ms.Groups[1].Value);
        if (ManeuverNotReadied.Match(line) is { Success: true } nr)
            return string.Format(t("{0} is not readied."), nr.Groups[1].Value);
        if (ManeuverExpendedAlready.Match(line) is { Success: true } me)
            return string.Format(t("{0} is already expended."), me.Groups[1].Value);
        if (ManeuverRecovering.Match(line) is { Success: true } mr)
            return string.Format(t("{0} is recovering Warblade maneuvers."), mr.Groups[1].Value);
        if (ManeuverGranted.Match(line) is { Success: true } mg)
            return string.Format(t("{0} is granted"), mg.Groups[1].Value);
        if (ManeuverStarExpended.Match(line) is { Success: true } se)
            return string.Format(t("*{0} Already Expended*"), se.Groups[1].Value.Trim());
        if (ManeuverRecovered.Match(line) is { Success: true } mrec)
            return string.Format(t("{0} recovered"), mrec.Groups[1].Value);
        // 「This 门 is locked and I cannot open it!」：物件名原样保留，只翻模板
        if (LockedLine.Match(line) is { Success: true } lk)
            return string.Format(t("This {0} is locked and I cannot open it!"), lk.Groups[1].Value);
        // 命中/未命中
        if (AttackLine.Match(line) is { Success: true } atk)
        {
            string who = atk.Groups[1].Value;
            // 服务端可能带前缀（"Sneak Attack : 甲"），前缀逐段翻
            int sep = who.LastIndexOf(" : ", StringComparison.Ordinal);
            if (sep > 0)
                return string.Format(t("{0} : {1} attacks {2} : {3} : {4}"),
                    Prefixes(t, who[..sep]), who[(sep + 3)..], atk.Groups[2].Value, Stars(t, atk.Groups[3].Value), atk.Groups[4].Value);
            return string.Format(t("{0} attacks {1} : {2} : {3}"), who, atk.Groups[2].Value, Stars(t, atk.Groups[3].Value), atk.Groups[4].Value);
        }
        if (CoupLine.Match(line) is { Success: true } coup)
            return string.Format(t("{0} : {1} attacks {2} : {3} : {4}"), coup.Groups[1].Value, coup.Groups[2].Value, coup.Groups[3].Value, Stars(t, coup.Groups[4].Value), coup.Groups[5].Value);
        // 先攻
        if (Initiative.Match(line) is { Success: true } ini)
            return string.Format(t("{0} : Initiative Roll : {1} : ({2})"), ini.Groups[1].Value, ini.Groups[2].Value, ini.Groups[3].Value);
        // 伤害减免 / 抗性 / 免疫
        if (Absorb.Match(line) is { Success: true } ab)
        {
            // "2 damage" → "2 点伤害"；"5 point(s) of Fire" → "5 点火"
            string amount = ab.Groups[3].Value.Trim()
                .Replace(" point(s) of ", " 点")
                .Replace(" damage", " 点伤害");
            return string.Format(t("{0} : {1} absorbs {2}"), ab.Groups[1].Value, t(ab.Groups[2].Value), amount);
        }
        // PRC 的整句星号提示（*Sneak Attack*）：把星号里的句子翻掉，星号保留
        if (StarWord.Match(line) is { Success: true } sw)
        {
            string inner = sw.Groups[1].Value.Trim();
            string translated = t(inner);
            if (translated != inner) return "*" + translated + "*";
        }
        // 豁免 / 技能检定
        if (CheckLine.Match(line) is { Success: true } chk)
        {
            string who = chk.Groups[1].Value;
            string label = CheckLabel(t, chk.Groups[2].Value.Trim());
            if (chk.Groups[4].Length == 0)
                return string.Format(t("{0} : {1} : *immune*"), who, label);
            string ok = chk.Groups[3].Value == "success" ? "success" : "failure";
            return string.Format(
                t("{0} : {1} : *" + ok + "* : ({2} + {3} = {4} vs. DC: {5})"),
                who, label, chk.Groups[5].Value, chk.Groups[6].Value, chk.Groups[7].Value, chk.Groups[8].Value);
        }
        // A server line built from a template of the table ("Preparation cooldown: {0} min {1} s left."): the table keys with
        // placeholders are tried as patterns, so a message with numbers or names in it needs no rule of its own.
        foreach (var key in Templates)
            if (TemplateRegex(key).Match(line) is { Success: true } hit)
            {
                var args = new object[PlaceholderCount(key)];
                for (int i = 0; i < args.Length; i++) args[i] = hit.Groups["g" + i].Value;
                return string.Format(t(key), args);
            }
        return text;
    }

    /// <summary>The table keys that carry {0}-style placeholders (set when the table is loaded); Line falls back to them.</summary>
    public static IReadOnlyList<string> Templates { get; set; } = Array.Empty<string>();

    static readonly Dictionary<string, Regex> TemplatePatterns = new();

    static int PlaceholderCount(string key) => Regex.Matches(key, @"\{(\d+)\}").Select(m => int.Parse(m.Groups[1].Value) + 1).DefaultIfEmpty(0).Max();

    /// <summary>The pattern of a template: its text exact, each placeholder any text (a repeated one must repeat the same text).</summary>
    static Regex TemplateRegex(string key)
    {
        lock (TemplatePatterns)
        {
            if (TemplatePatterns.TryGetValue(key, out var cached)) return cached;
            var seen = new HashSet<string>();
            string pattern = Regex.Replace(Regex.Escape(key), @"\\{(\d+)\}", m =>
                seen.Add(m.Groups[1].Value) ? "(?<g" + m.Groups[1].Value + ">.+?)" : @"\k<g" + m.Groups[1].Value + ">");
            return TemplatePatterns[key] = new Regex("^" + pattern + "$", RegexOptions.CultureInvariant | RegexOptions.Singleline);
        }
    }

    /// <summary>检定标签逐词翻译（"Fortitude Save vs. Death" → "强韧 豁免 vs 死亡"）。</summary>
    static string CheckLabel(Func<string, string> t, string label)
    {
        if (t(label) is var whole && whole != label) return whole;
        var words = label.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            if (Array.IndexOf(CheckLabelWords, words[i]) < 0) continue;
            words[i] = t(words[i]);
        }
        return string.Join(' ', words).Replace(" ", "");   // 中文之间不用空格
    }

    /// <summary>攻击行的前缀（"Sneak Attack : Critical Hit"）逐段翻。</summary>
    static string Prefixes(Func<string, string> t, string prefix)
    {
        var parts = prefix.Split(" : ");
        for (int i = 0; i < parts.Length; i++) parts[i] = t(parts[i].Trim());
        return string.Join("：", parts);
    }

    /// <summary>把 *miss* / *critical hit* / *target concealed: 20%* 这种星号词翻掉，星号保留。</summary>
    static string Stars(Func<string, string> t, string star)
    {
        if (star.Length < 3 || !star.StartsWith('*') || !star.EndsWith('*')) return star;
        string inner = star[1..^1].Trim();
        // "target concealed: 20%" 这类带冒号的，词表里翻前半段
        int colon = inner.IndexOf(':');
        if (colon > 0)
        {
            string head = t(inner[..colon].Trim()), tail2 = inner[colon..];
            return "*" + head + tail2 + "*";
        }
        return "*" + t(inner) + "*";
    }
}
