using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 687 K and L: the systems beside spells, as the cheat console shows and fills them. <see cref="Of"/> answers every system with
/// its classes, its counted resources and the lists that go with it; <see cref="Set"/> gives or takes one thing of a list
/// (<see cref="Lists"/>) with no regard to prerequisites or to how many may be known (the choices a level-up still owes are not used up).
/// What a class keeps on itself (invocations, utterances, mysteries, maneuvers) needs the creature to have such a class.
/// </summary>
public static class ForkCheatSystems
{
    public static readonly string[] Lists = ["power", "invocation", "maneuver", "vestige", "utterance", "mystery", "runescar", "epic", "language"];

    /// <summary>One thing a list can give: the id cheat-know takes, the class whose list names it (-1: no class), its level (-1: none).</summary>
    public readonly record struct Choice(int Id, int Class, int Level);

    const int Binder = 43, MostRunescarLevel = 10, AssociateDominated = 5;
    const string EpicKnown = "EpicSpellKnown_", EpicTable = "epicspells", VestigeTable = "vestiges", LanguageTable = "fork_language";

    // ------------------------------------------------------------------ catalogues

    static IEnumerable<int> ClassRows(World w) => Enumerable.Range(0, w.Resources.TwoDA("classes").RowCount);

    static string PowerTable(World w, int cls)
    {
        var feats = w.Resources.TwoDA("classes").Get(cls, "FeatsTable").ToLowerInvariant();
        return feats.Length > 8 ? "cls_psipw" + feats[8..] : "";
    }

    static bool Psionic(World w, int cls) => ForkPsionics.BookOf(w, cls) != null || PrcPsionics.Active(w, cls);

    static PrcKnownSystem? KnownSystem(string system) => system switch
    {
        "invocation" => PrcKnownSystem.Invocation, "utterance" => PrcKnownSystem.Utterance, "mystery" => PrcKnownSystem.Mystery, _ => null,
    };

    static IEnumerable<int> KnownClasses(World w, PrcKnownSystem system) => ClassRows(w).Where(c => PrcKnownLearning.SystemOf(c) == system && PrcKnownLearning.Handles(w, c));

    public static List<Choice> Catalog(World w, string system) => Gather(w, system).Distinct().ToList();

    static IEnumerable<Choice> Gather(World w, string system)
    {
        switch (system)
        {
            case "power":
                foreach (int cls in ClassRows(w))
                {
                    if (ForkPsionics.BookOf(w, cls) is { } book)
                    {
                        var t = w.Resources.TwoDA(book.Powers);
                        for (int r = 0; r < t.RowCount; r++)
                            if (t.GetInt(r, "FeatID", -1) >= 0 && t.GetInt(r, "RealSpellID", -1) is >= 0 and var spell) yield return new(spell, cls, t.GetInt(r, "Level"));
                    }
                    else if (PrcPsionics.Active(w, cls))
                    {
                        var t = w.Resources.TwoDA(PowerTable(w, cls));
                        for (int r = 0; r < t.RowCount; r++)
                            if (t.GetInt(r, "SpellID", -1) is > 0 and var spell && t.GetInt(r, "Level", -1) is >= 1 and var level && t.GetInt(r, "IPFeatID", -1) > 0)
                                yield return new(spell, cls, level);
                    }
                }
                break;
            case "invocation" or "utterance" or "mystery":
                foreach (int cls in KnownClasses(w, KnownSystem(system)!.Value))
                {
                    var t = w.Resources.TwoDA(PrcKnownLearning.ChoiceFile(w, cls));
                    for (int r = 0; r < t.RowCount; r++)
                        if (t.GetInt(r, "SpellID", -1) is > 0 and var spell && t.GetInt(r, "Level", -1) is >= 1 and var level) yield return new(spell, cls, level);
                }
                break;
            case "maneuver":
                foreach (int cls in PrcManeuvers.Classes)
                    foreach (var m in PrcManeuvers.Catalog(w, cls))
                        if (m.Spell >= 0) yield return new(m.Spell, cls, m.Level);
                break;
            case "vestige":
            {
                var t = w.Resources.TwoDA(VestigeTable);
                for (int r = 0; r < t.RowCount; r++)
                    if (t.GetInt(r, "SpellID", -1) is > 0 and var spell) yield return new(spell, Binder, t.GetInt(r, "Level", -1));
                break;
            }
            case "runescar":
                for (int tier = 0; tier < ForkRunescars.SpellList.Count; tier++)
                    foreach (int spell in ForkRunescars.SpellList[tier]) yield return new(spell, ForkRunescars.Class, tier + 1);
                break;
            case "epic":
            {
                var t = w.Resources.TwoDA(EpicTable);
                for (int r = 0; r < t.RowCount; r++)
                    if (t.GetInt(r, "SpellFeatIPID", -1) > 0) yield return new(r, -1, -1);
                break;
            }
            case "language":
            {
                var t = w.Resources.TwoDA(LanguageTable);
                for (int r = 0; r < Math.Min(t.RowCount, ForkLanguages.MaxLanguages); r++)
                    if (t.GetInt(r, "Name", -1) >= 0) yield return new(r, -1, -1);
                break;
            }
        }
    }

    public static string Name(World w, string system, int id)
    {
        switch (system)
        {
            case "language": return ForkLanguages.Name(w, id);
            case "epic": return ProgressionRules.FeatName(w, w.Resources.TwoDA(EpicTable).GetInt(id, "SpellFeatID", -1));
            case "vestige":
            {
                var t = w.Resources.TwoDA(VestigeTable);
                for (int r = 0; r < t.RowCount; r++)
                    if (t.GetInt(r, "SpellID", -1) == id && t.GetInt(r, "Name", -1) is >= 0 and var named) return w.Resources.TlkString((uint)named);
                break;
            }
        }
        return PrcKnownLearning.NameRef(w, id) is >= 0 and var strref ? w.Resources.TlkString((uint)strref) : ProgressionRules.Tlk(w, "spells", id, "Name");
    }

    // ------------------------------------------------------------------ the skin's feats

    static bool SkinHas(Creature c, int ip) => ip > 0 && c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour) is { } skin
        && skin.Properties.Any(p => p.Type == NwRules.IpBonusFeat && p.SubType == ip);

    static void SkinGive(World w, Creature c, int ip)
    {
        if (ip > 0 && PrcPsionicLearning.Skin(w, c) is { } skin) PrcPsionicLearning.Grant(w, skin, ip);
    }

    static void SkinTake(World w, Creature c, int ip)
    {
        if (ip <= 0 || c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour) is not { } skin) return;
        foreach (var p in skin.Properties.Where(p => p.Type == NwRules.IpBonusFeat && p.SubType == ip).ToList()) w.System<EffectSystem>().RemoveItemProperty(skin, p);
    }

    /// <summary>The PRC8 feats (by item property) a class's file gives with a choice.</summary>
    static IEnumerable<int> SkinFeats(World w, string table, int spell, params string[] columns)
    {
        var t = w.Resources.TwoDA(table);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "SpellID", -1) != spell) continue;
            foreach (var column in columns)
                if (t.GetInt(r, column, -1) is > 0 and var ip) yield return ip;
        }
    }

    // ------------------------------------------------------------------ knowing

    static bool InBook(CreatureClass k, int spell) => k.KnownSpells.Any(l => l.Contains(spell));

    static void Write(CreatureClass k, int spell, int level)
    {
        if (!InBook(k, spell)) k.KnownSpells[Math.Clamp(level, 0, 9)].Add(spell);
    }

    static void Erase(CreatureClass k, int spell)
    {
        foreach (var level in k.KnownSpells) level.Remove(spell);
    }

    static bool Talent(Creature c, int spell) => c.Locals.Strings.GetValueOrDefault(ForkPsionics.LocalTalent, "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(p => p.Split(':')[0] == spell.ToString());

    public static bool Has(World w, Creature c, string system, int id) => system switch
    {
        "power" => Talent(c, id) || c.Classes.Any(k => Psionic(w, k.Class) && InBook(k, id))
            || c.Classes.Any(k => PrcPsionics.Active(w, k.Class) && SkinFeats(w, PowerTable(w, k.Class), id, "IPFeatID").Any(ip => SkinHas(c, ip))),
        "invocation" or "utterance" or "mystery" => c.Classes.Any(k => PrcKnownLearning.SystemOf(k.Class) == KnownSystem(system) && PrcKnownLearning.Known(w, c, k.Class).Any(x => x.Spell == id)),
        "maneuver" => c.Classes.Any(k => PrcManeuvers.Classes.Contains(k.Class) && InBook(k, id)),
        "vestige" => c.Effects.Any(e => e.SpellId == id),
        "runescar" => Enumerable.Range(1, ForkRunescars.Places).Any(p => ForkRunescars.Scar(c, p)?.Spell == id),
        "epic" => PrcPsionics.Read(w, c, EpicKnown + id) > 0,
        "language" => ForkLanguages.HasLearnt(c, id),
        _ => false,
    };

    /// <summary>The creature's class (the named one, or any) whose list names the choice; null when it has none.</summary>
    static (CreatureClass Class, int Level)? Holder(Creature c, IEnumerable<Choice> choices, int cls)
    {
        foreach (var choice in choices)
            if ((cls < 0 || choice.Class == cls) && c.Classes.FirstOrDefault(k => k.Class == choice.Class) is { } own) return (own, choice.Level);
        return null;
    }

    /// <summary>"" when <see cref="Set"/> can do it; else bad-value, no-class, off (the new runescars aren't played) or full (no place left).</summary>
    public static string Why(World w, Creature c, string system, int id, int cls, bool on)
    {
        var choices = Catalog(w, system).Where(x => x.Id == id).ToList();
        if (choices.Count == 0) return "bad-value";
        if (!on) return "";
        switch (system)
        {
            case "invocation" or "utterance" or "mystery" or "maneuver":
                return Holder(c, choices, cls) == null ? "no-class" : "";
            case "power":
                return Holder(c, choices, cls) != null || choices.Any(x => ForkPsionics.BookOf(w, x.Class) != null) ? "" : "no-class";
            case "runescar":
                if (!ForkRunescars.Enabled(w)) return "off";
                return Has(w, c, system, id) || Enumerable.Range(1, ForkRunescars.Places).Any(p => ForkRunescars.Scar(c, p) == null) ? "" : "full";
            default:
                return "";
        }
    }

    /// <summary>Gives (or takes away) one thing of a list; false when <see cref="Why"/> says it can't. <paramref name="cls"/>: whose, or -1.</summary>
    public static bool Set(World w, Creature c, string system, int id, int cls, bool on)
    {
        if (Why(w, c, system, id, cls, on).Length > 0) return false;
        var choices = Catalog(w, system).Where(x => x.Id == id).ToList();
        var holder = Holder(c, choices, cls);
        switch (system)
        {
            case "power":
                if (!on)
                {
                    ForkPsionics.RemoveTalent(c, id);
                    foreach (var k in c.Classes.Where(k => Psionic(w, k.Class)))
                    {
                        Erase(k, id);
                        if (PrcPsionics.Active(w, k.Class))
                            foreach (int ip in SkinFeats(w, PowerTable(w, k.Class), id, "IPFeatID", "IPFeatID2").ToList()) SkinTake(w, c, ip);
                    }
                }
                else if (holder is not var (own, level)) ForkPsionics.AddTalent(c, id, choices[0].Level);
                else if (ForkPsionics.BookOf(w, own.Class) != null) Write(own, id, level);
                else foreach (int ip in SkinFeats(w, PowerTable(w, own.Class), id, "IPFeatID", "IPFeatID2").ToList()) SkinGive(w, c, ip);
                break;
            case "invocation" or "utterance" or "mystery":
            {
                string[] columns = system == "mystery" ? ["IPFeatID"] : ["IPFeatID", "IPFeatID2"];
                if (on)
                {
                    var (own, level) = holder!.Value;
                    Write(own, id, level);
                    if (!PrcKnownLearning.AtWill(w, own.Class))
                        foreach (int ip in SkinFeats(w, PrcKnownLearning.ChoiceFile(w, own.Class), id, columns).ToList()) SkinGive(w, c, ip);
                }
                else
                    foreach (var k in c.Classes.Where(k => PrcKnownLearning.SystemOf(k.Class) == KnownSystem(system)))
                    {
                        Erase(k, id);
                        foreach (int ip in SkinFeats(w, PrcKnownLearning.ChoiceFile(w, k.Class), id, columns).ToList()) SkinTake(w, c, ip);
                    }
                break;
            }
            case "maneuver":
                if (on)
                {
                    var (own, level) = holder!.Value;
                    Write(own, id, level);
                    // known, readied and unspent; a stance is never readied
                    if (PrcManeuvers.Catalog(w, own.Class).Any(m => m.Spell == id && m.Type != PrcManeuvers.TypeStance))
                    {
                        PrcManeuvers.AddReadied(c, own.Class, id);
                        PrcManeuvers.UnExpend(c, own.Class, id);
                    }
                }
                else
                    foreach (var k in c.Classes.Where(k => PrcManeuvers.Classes.Contains(k.Class)))
                    {
                        Erase(k, id);
                        PrcManeuvers.RemoveReadied(c, k.Class, id);
                    }
                break;
            case "vestige":
                // the vestige's own spell, cast on oneself, is the pact: no binding check
                if (on) c.Actions.Add(new Spells.CastSpellAction { Spell = id, Target = c.Id, Cheat = true, Free = true, Instant = true, CasterLevel = Math.Max(1, c.TotalLevel) });
                else w.System<EffectSystem>().RemoveWhere(c, e => e.SpellId == id);
                break;
            case "runescar":
                if (on)
                {
                    if (Has(w, c, system, id)) break;
                    int place = Enumerable.Range(1, ForkRunescars.Places).First(p => ForkRunescars.Scar(c, p) == null);
                    int casterLevel = Math.Max(ForkRunescars.MinCasterLevel(ForkRunescars.TierOf(w, id)), Math.Min(c.TotalLevel, MostRunescarLevel));
                    Keep(c, ForkRunescars.ScarLocal + place, id + 1);
                    Keep(c, ForkRunescars.ScarLevelLocal + place, casterLevel);
                }
                else
                    foreach (int place in Enumerable.Range(1, ForkRunescars.Places).Where(p => ForkRunescars.Scar(c, p)?.Spell == id).ToList())
                    {
                        Keep(c, ForkRunescars.ScarLocal + place, 0);
                        Keep(c, ForkRunescars.ScarLevelLocal + place, 0);
                    }
                break;
            case "epic":
            {
                var t = w.Resources.TwoDA(EpicTable);
                PrcPsionics.Write(w, c, EpicKnown + id, on ? 1 : 0);
                if (on) SkinGive(w, c, t.GetInt(id, "SpellFeatIPID", -1));
                else { SkinTake(w, c, t.GetInt(id, "SpellFeatIPID", -1)); SkinTake(w, c, t.GetInt(id, "ResFeatIPID", -1)); }
                break;
            }
            case "language":
                if (on) ForkLanguages.Teach(c, id);
                else if (ForkLanguages.HasLearnt(c, id))
                {
                    string name = ForkLanguages.LocalName(id / ForkLanguages.PerLocal);
                    Keep(c, name, c.Locals.Ints.GetValueOrDefault(name) & ~(1 << (id % ForkLanguages.PerLocal)));
                }
                break;
        }
        w.MarkChanged(c);
        return true;

        static void Keep(Creature c, string name, int value)
        {
            if (value == 0) c.Locals.Ints.Remove(name); else c.Locals.Ints[name] = value;
            c.Locals.Touch(name);
        }
    }

    // ------------------------------------------------------------------ the systems

    sealed record Counted(string key, string name, int now, int max);

    static IEnumerable<Creature> Pets(World w, Creature c) =>
        w.AllObjects.OfType<Creature>().Where(a => a.Master == c.Id && !a.IsDestroyed && a.AssociateType != AssociateDominated);

    /// <summary>The creature's feats with uses a day, once per name.</summary>
    static IEnumerable<(int Feat, string Name, int Max)> Limited(World w, Creature c)
    {
        var seen = new HashSet<string>();
        foreach (int feat in CreatureRules.AllFeats(w, c).Distinct().ToList())
        {
            int max = CreatureRules.MaxFeatUses(w, c, feat);
            if (max <= 0) continue;
            string name = ProgressionRules.FeatName(w, feat);
            if (name.Length > 0 && seen.Add(name)) yield return (feat, name, max);
        }
    }

    static bool HasPsionics(World w, Creature c) => c.Classes.Any(k => Psionic(w, k.Class));

    /// <summary>
    /// cheat-systems: [{code, name, on, toggle, classes:[{id,name,level}], resources:[{key,name,now,max}], pickLists:[list]}]. toggle is the
    /// system option that has a new version ("" where there is none) and on whether the new version is played; classes are all of the
    /// system's, with the creature's level in each (0: none).
    /// </summary>
    public static object[] Of(World w, Creature c)
    {
        var list = new List<object>();
        void Add(string code, string name, string toggle, IEnumerable<int> classes, IEnumerable<Counted> resources, params string[] pickLists) => list.Add(new
        {
            code, name, on = toggle.Length > 0 && ForkSystems.On(w, toggle), toggle,
            classes = classes.Distinct().Select(id => new { id, name = ProgressionRules.ClassName(w, id), level = CreatureRules.ClassLevel(c, id) }).ToArray(),
            resources = resources.ToArray(), pickLists,
        });
        IEnumerable<int> ClassesOf(string system) => Catalog(w, system).Select(x => x.Class).Where(x => x >= 0);

        var psionic = new List<Counted>();
        if (HasPsionics(w, c))
        {
            if (c.Classes.Any(k => ForkPsionics.BookOf(w, k.Class) != null)) psionic.Add(new("points", "灵能点", ForkPsionics.PointsLeft(w, c), ForkPsionics.MaxPoints(w, c)));
            else psionic.Add(new("points", "灵能点", PrcPsionics.Points(c), PrcPsionics.MaxPoints(w, c)));
            psionic.Add(new("focus", "灵能专注", PsionicFocus.Has(c) ? 1 : 0, 1));
        }
        if (ForkPsicrystal.Of(w, c) is { } crystal) psionic.Add(new("psicrystal", "灵能水晶生命", crystal.CurrentHitPoints, crystal.MaxHitPoints));
        Add("psionics", "灵能", ForkSystems.Psionics, ClassRows(w).Where(x => Psionic(w, x)), psionic, "power");

        Add("invocation", "祈唤", ForkInvocations.System, ClassesOf("invocation"), [], "invocation");

        var martial = c.Classes.Where(k => PrcManeuvers.Classes.Contains(k.Class)).Select(k =>
        {
            int readied = PrcManeuvers.Readied(w, c, k.Class).Count;
            return new Counted("maneuvers:" + k.Class, ProgressionRules.ClassName(w, k.Class) + "备妥招式", readied - PrcManeuvers.Expended(w, c, k.Class).Count, readied);
        });
        Add("maneuver", "招式", ForkMartial.System, ClassesOf("maneuver"), martial, "maneuver");

        var incarnum = new List<Counted>();
        if (ForkIncarnum.Enabled(w) && ForkIncarnum.ClassesOf(w, c).Any())
        {
            int pool = ForkIncarnum.Pool(w, c);
            incarnum.Add(new("essentia", "未投入的精华", pool - ForkIncarnum.Invested(c), pool));
            incarnum.Add(new("soulmelds", "已塑造的魂器", ForkIncarnum.ShapedMelds(c).Count, -1));
        }
        var meldTable = w.Resources.TwoDA(ForkIncarnum.Table);
        Add("incarnum", "魂能", ForkSystems.Incarnum, Enumerable.Range(0, meldTable.RowCount)
            .Select(r => meldTable.GetInt(r, "Class", -1) is >= 0 and var cls ? cls : w.Resources.TwoDA("classes").Find("Label", meldTable.Get(r, "Label"))).Where(x => x >= 0), incarnum);

        Add("vestige", "契灵", "", ClassesOf("vestige"), [new("bound", "已缔约的契灵", Catalog(w, "vestige").Count(x => Has(w, c, "vestige", x.Id)), -1)], "vestige");
        Add("utterance", "言灵", "", ClassesOf("utterance"), [], "utterance");
        Add("mystery", "秘术", "", ClassesOf("mystery"), [], "mystery");

        var scars = new List<Counted>();
        if (ForkRunescars.Level(c) > 0)
        {
            scars.Add(new("scars", "身上的符文疤", Enumerable.Range(1, ForkRunescars.Places).Count(p => ForkRunescars.Scar(c, p) != null), ForkRunescars.Places));
            for (int tier = 1; tier <= ForkRunescars.Tiers; tier++)
                if (ForkRunescars.UsesPerDay(ForkRunescars.Level(c), tier) is > 0 and var most)
                    scars.Add(new("scribe:" + tier, tier + " 环可刻", ForkRunescars.UsesLeft(c, tier), most));
        }
        Add("runescar", "符文疤", ForkSystems.Runescars, [ForkRunescars.Class], scars, "runescar");

        Add("epic", "传奇法术", "", [], CreatureRules.HasFeat(w, c, ClassResources.FeatEpicSpellcasting, ignoreUses: true)
            ? [new("slots", "传奇法术位", c.Locals.Ints.GetValueOrDefault(ClassResources.EpicSlotsLocal), ClassResources.EpicSlotLimit(w, c))] : [], "epic");

        var meta = FeatKinds.MetaFeats(w);
        var limited = Limited(w, c).Select(f => (f.Feat, Row: new Counted("feat:" + f.Feat, f.Name, CreatureRules.RemainingFeatUses(w, c, f.Feat), f.Max))).ToList();
        Add("metamagic", "超魔每日次数", "", [], limited.Where(f => meta.Contains(f.Feat)).Select(f => f.Row));
        Add("turning", "驱散次数", "", [], limited.Where(f => f.Feat == NwRules.FeatTurnUndead).Select(f => f.Row));
        Add("daily", "每日能力（含变身、吐息）", "", [], limited.Where(f => f.Feat != NwRules.FeatTurnUndead && !meta.Contains(f.Feat)).Select(f => f.Row));

        Add("pets", "伙伴与从属", "", [], Pets(w, c).Select(a => new Counted("pet:" + a.Id, a.Name.Resolve(w.Resources.Talk), a.CurrentHitPoints, a.MaxHitPoints)));
        Add("grafts", "移植体", "", [], [new("grafts", "已移植", ForkGraft.List(c).Count, -1)]);
        Add("language", "语言", "", [], [new("languages", "已学语言", ForkLanguages.Learnt(c).Count, -1)], "language");
        return [.. list];
    }

    /// <summary>What a rest alone doesn't fill: weekly uses, PRC8's power points and epic slots without its rest script, the psionic focus, the companions.</summary>
    public static void Restore(World w, Creature c)
    {
        foreach (var (feat, _, max) in Limited(w, c).ToList()) CreatureRules.AdjustFeatUses(w, c, feat, max);
        if (c.Classes.Any(k => PrcPsionics.Active(w, k.Class))) Fill(PrcPsionics.PointsLocal, PrcPsionics.MaxPoints(w, c));
        if (HasPsionics(w, c)) PsionicFocus.Gain(w, c);
        if (CreatureRules.HasFeat(w, c, ClassResources.FeatEpicSpellcasting, ignoreUses: true) && ClassResources.EpicSlotLimit(w, c) is > 0 and var slots)
            Fill(ClassResources.EpicSlotsLocal, slots);
        foreach (var pet in Pets(w, c).Where(a => !a.IsDead && !a.HasPlayer).ToList()) CreatureRules.Rest(w, pet);

        void Fill(string local, int value)
        {
            c.Locals.Ints[local] = value;
            c.Locals.Touch(local);
        }
    }
}
