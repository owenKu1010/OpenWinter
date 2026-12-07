using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Craft Aboleth Glyph (制造底栖魔鱼符印; Lords of Madness): an aboleth of caster level 5 draws a glyph where it stands. A plain glyph stores one of its spells of
/// up to 6th level (as a glyph of warding does), price caster level x spell level x 1,000 gp (<see cref="ForkAboleth.GlyphPrice"/>); a master glyph is a row of
/// fork_abolethglyph.2da with its own price, caster level and spells (MakeSpells). Half the price in gold and 1/25 in XP, both times the maker's glyph cost
/// percent (Glyph Mastery), a day for each 1,000 gp. The glyph itself is <see cref="ForkAbolethGlyph"/> (request 653; tabletop rules only). Not done: the deep
/// glyph's control water (the game has no such spell, so it isn't asked), taking a glyph back.
/// </summary>
public static class AbolethGlyphMaking
{
    public const string FeatLabel = "ZH_CraftAbolethGlyph";
    public const int MinCasterLevel = 5, MaxSpellLevel = 6;

    public sealed record Choice(string Key, string Name, int Price);

    public sealed record Plan(decimal Market, int Gold, int Xp, int Days, int CasterLevel, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    static string Cell(OpenWinter.Aurora.Formats.TwoDA t, int row, string column) =>
        Array.IndexOf(t.Columns, column) >= 0 && t.Get(row, column) is { } s && s != "****" ? s.Trim() : "";

    static int MasterRow(World w, string label, out OpenWinter.Aurora.Formats.TwoDA? table)
    {
        table = null;
        try
        {
            var t = w.Resources.TwoDA(ForkAbolethGlyph.Table);
            table = t;
            for (int r = 0; r < t.RowCount; r++) if (Cell(t, r, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) return r;
        }
        catch (Exception) { }
        return -1;
    }

    /// <summary>Listed for everyone; what is missing shows when one is chosen. The spells the maker could store ("spell:N", priced at its caster level) and the master glyphs of the table ("master:LABEL").</summary>
    public static List<Choice> Choices(World w, Creature maker, Func<int, string> spellName)
    {
        var list = new List<Choice>();
        int cl = ItemEnchanting.MakerCasterLevel(w, maker);
        foreach (var c in StaffMaking.Candidates(w, maker))
            if (c.Level <= MaxSpellLevel) list.Add(new Choice($"spell:{c.Spell}", spellName(c.Spell), ForkAboleth.GlyphPrice(cl, c.Level)));
        MasterRow(w, "", out var t);
        for (int r = 0; t != null && r < t.RowCount; r++)
            if (Cell(t, r, "Label") is { Length: > 0 } label && t.GetInt(r, "Price", 0) > 0)
                list.Add(new Choice($"master:{label}", Cell(t, r, "Name") is { Length: > 0 } n ? n : label, t.GetInt(r, "Price", 0)));
        return list;
    }

    public static Plan Evaluate(World w, Creature maker, string key)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var groups = new List<int[]>();
        int price = 0, itemLevel = ItemEnchanting.MakerCasterLevel(w, maker), need = MinCasterLevel;
        if (key.StartsWith("spell:") && int.TryParse(key[6..], out int spell) && StaffMaking.Candidates(w, maker).FirstOrDefault(c => c.Spell == spell) is { } known && known.Level <= MaxSpellLevel)
        {
            price = ForkAboleth.GlyphPrice(itemLevel, known.Level);
            groups.Add([spell]);
        }
        else if (key.StartsWith("master:") && MasterRow(w, key[7..], out var t) is >= 0 and var row)
        {
            price = t!.GetInt(row, "Price", 0);
            itemLevel = t.GetInt(row, "CL", MinCasterLevel);
            need = Math.Max(need, itemLevel);
            foreach (var part in Cell(t, row, "MakeSpells").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int sp = int.TryParse(part, out var n) ? n : w.Resources.TwoDA("spells").Find("Label", part);
                if (sp >= 0) groups.Add([sp]); else why.Add("Something it needs isn't in the game yet.");
            }
        }
        if (price <= 0) { why.Add("Choose the glyph to draw."); return new Plan(0, 0, 0, 0, 0, [], [], why); }
        var q = ItemCrafting.ForMaker(w, maker, ItemCrafting.Cost(price, s));
        int percent = ForkAboleth.CostPercent(w, maker, ForkAboleth.GlyphKind);
        int gold = (int)Math.Ceiling(q.Gold * percent / 100.0), xp = (int)Math.Ceiling(q.Xp * percent / 100.0);
        if (w.ClassicRules || !ForkAbolethGlyph.IsAboleth(maker)) why.Add("Only an aboleth can draw these glyphs.");
        if (s.NeedFeat && (w.Resources.TwoDA("feat").Find("LABEL", FeatLabel) is not (>= 0 and var feat) || !CreatureRules.HasFeat(w, maker, feat)))
            why.Add("You need the Craft Aboleth Glyph feat.");
        if (s.NeedCasterLevel && ItemEnchanting.MakerCasterLevel(w, maker) < need) why.Add($"This needs caster level {need}.");
        if (maker.Area == null) why.Add("You have to be somewhere to cut a circle.");
        if (maker.Gold < gold) why.Add($"You need {gold} gold.");
        if (xp > 0 && maker.Experience - xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {xp} XP.");
        var missing = groups.Where(g => !w.System<ItemCreationJobs>().CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell it needs isn't at hand.");
        return new Plan(price, gold, xp, q.Days, itemLevel, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, string key)
    {
        var plan = Evaluate(w, maker, key);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (plan.Groups.Count > 0 && !jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell it needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var p = maker.Position;
        var inv = CultureInfo.InvariantCulture;
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.AbolethGlyph, CasterLevel = plan.CasterLevel, Days = plan.Days, Done = 1, StartMs = w.Clock.TotalMs, Groups = groups,
            Props = string.Join('|', key, maker.Area!.Id, p.X.ToString(inv), p.Y.ToString(inv), p.Z.ToString(inv), maker.FacingDegrees.ToString(inv)),
        };
        if (plan.Days > 0)
        {
            jobs.Add(job);
            w.Output?.SendMessage(maker, $"Item work begun: {plan.Gold} gold, {plan.Xp} experience; it takes {plan.Days} days.");
        }
        else
        {
            Finish(w, maker, job);
            w.Output?.SendMessage(maker, $"Item created: {plan.Gold} gold, {plan.Xp} experience.");
        }
        return true;
    }

    /// <summary>The glyph is drawn where the maker stood when it began.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        var f = j.Props.Split('|');
        var inv = CultureInfo.InvariantCulture;
        Placeable? made = null;
        if (f.Length >= 6 && uint.TryParse(f[1], out var area) && float.TryParse(f[2], NumberStyles.Float, inv, out var x) && float.TryParse(f[3], NumberStyles.Float, inv, out var y)
            && float.TryParse(f[4], NumberStyles.Float, inv, out var z) && float.TryParse(f[5], NumberStyles.Float, inv, out var face))
        {
            var at = new Location(area, new Vector3(x, y, z), face);
            if (f[0].StartsWith("spell:") && int.TryParse(f[0][6..], out int spell)) made = ForkAbolethGlyph.Create(w, at, maker, spell, j.CasterLevel);
            else if (f[0].StartsWith("master:")) made = ForkAbolethGlyph.CreateMaster(w, at, maker, f[0][7..]);
        }
        if (made == null) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
