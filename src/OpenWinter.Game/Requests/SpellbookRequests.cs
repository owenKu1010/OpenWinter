using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Requests;

/// <summary>
/// The spellbook window and quickbar: what the player can cast, per class and spell level, with
/// uses left, plus each spell's name, icon, school, range, components and targeting so the client
/// can show and aim it. Classes that prepare spells also get their memorisation slots and the
/// spells they could prepare at each level ("spell-memorize" fills or clears a slot).
/// </summary>
public static partial class SpellbookRequests
{
    /// <summary>Feats that let a caster prepare a spell with a metamagic (METAMAGIC_* bit → FEAT_*).</summary>
    public static readonly (int Meta, int Feat, string Name)[] MetaFeats =
    {
        (NwRules.MetaEmpower, 11, "Empower"), (NwRules.MetaExtend, 12, "Extend"), (NwRules.MetaMaximize, 25, "Maximize"),
        (NwRules.MetaQuicken, 29, "Quicken"), (NwRules.MetaSilent, 33, "Silent"), (NwRules.MetaStill, 37, "Still"),
    };

    /// <summary><see cref="MetaFeats"/> plus the metamagic the module adds (fork_metamagic.2da).</summary>
    public static IEnumerable<(int Meta, int Feat, string Name)> MetaFeatsOf(World w) =>
        MetaFeats.Concat(ForkMetaMagic.Listed(w).Select(m => (m.Meta, m.Feat, FeatName(w, m.Feat) + m.Name)));

    /// <summary>The choices that exclude each other (Heighten +1…+9, Delay 1…5 rounds, the five energies) share a group; the rest are each their own, so they can be ticked together.</summary>
    static string MetaGroup(int meta) => ForkMetaMagic.Base(meta) switch
    {
        ForkMetaMagic.Heighten => "heighten",
        ForkMetaMagic.Delay => "delay",
        ForkMetaMagic.EnergySub => "energy",
        var b => "m" + b,
    };

    /// <summary>The names of all the metamagic on a spell, joined (the six original ones are named as the client always did).</summary>
    public static string MetaName(World w, int meta)
    {
        var names = new List<string>();
        foreach (int comp in ForkMetaMagic.Components(meta))
        {
            var listed = MetaFeatsOf(w).FirstOrDefault(m => m.Meta == comp);
            names.Add(listed.Name ?? comp.ToString());
        }
        return string.Join("、", names);
    }

    static string FeatName(World w, int feat) =>
        uint.TryParse(w.Resources.TwoDA("feat").Get(feat, "FEAT"), out uint strref) ? w.Resources.TlkString(strref) : w.Resources.TwoDA("feat").Get(feat, "LABEL");

    [ClientRequest("spellbook")]
    static void Spellbook(Request r) => SendBook(r);

    /// <summary>
    /// PRC8's augmentation settings, from the book instead of PRC8's window: {action} "use" {selection: 0 off, 1..49,
    /// -1..-7 quick}, "option" {quick, index, option, value}, "clear" {quick, index}, "values" {on: PP budgets},
    /// "learn" {class, spell: a power still owed to the character},
    /// "autometa" {on}, "max" {on}, "surge" {level}, "overchannel" {level}, "defaults", "legacy". Answers with the book.
    /// </summary>
    [ClientRequest("prc-psi")]
    static void PrcPsi(Request r)
    {
        var w = r.World;
        var pc = r.Player;
        if (pc.IsDead) return;
        switch (r.Str("action"))
        {
            case "use": PrcPsionics.Use(w, pc, r.Int("selection")); break;
            case "option": PrcPsionics.SetOption(w, pc, r.Bool("quick"), r.Int("index"), r.Int("option"), r.Int("value")); break;
            case "clear": PrcPsionics.Clear(w, pc, r.Bool("quick"), r.Int("index")); break;
            case "values": PrcPsionics.SetValueIsPp(w, pc, r.Bool("on")); break;
            case "autometa": PrcPsionics.SetAutometa(w, pc, r.Bool("on")); break;
            case "max": PrcPsionics.SetMaxAugment(w, pc, r.Bool("on")); break;
            case "surge": PrcPsionics.SetWildSurge(w, pc, r.Int("level")); break;
            case "overchannel": PrcPsionics.SetOverchannel(w, pc, r.Int("level")); break;
            case "defaults": PrcPsionics.SimpleDefaults(w, pc); break;
            case "learn":
                if (!pc.IsPC || !PrcPsionicLearning.Learn(w, pc, r.Int("class"), [r.Int("spell")]))
                    w.Output?.SendMessage(pc, "现在不能学习这个异能。");
                break;
            case "legacy": w.Scripts?.Run("psi_aug_strtconv", pc.Id); break;
            default: return;
        }
        SendBook(r);
    }

    /// <summary>
    /// Invocations, utterances and mysteries still owed (a new character's first level, or missed before), learnt from the book in
    /// place of PRC8's level-up window: {action} "learn" {class, spell or real: its real spell}; "path" opens the rite of a completed path's bonus feat.
    /// Answers with the book.
    /// </summary>
    /// <summary>A16: takes one owed shadowcaster bonus feat {feat} (native shadow magic), then sends the spellbook again.</summary>
    [ClientRequest("shadow-path-feat")]
    static void ShadowPathFeat(Request r)
    {
        if (ForkShadowPaths.Take(r.World, r.Player, r.Int("feat", -1))) SendBook(r);
    }

    /// <summary>A16: calls a 20th-level truenamer of the party by its truename {target} (Say My Name and I Am There).</summary>
    [ClientRequest("truename-call")]
    static void TruenameCall(Request r)
    {
        if (r.World.Get<Creature>((uint)r.Int("target")) is { } t) ForkTruenameCall.Call(r.World, r.Player, t);
    }

    [ClientRequest("prc-known")]
    static void PrcKnown(Request r)
    {
        var w = r.World; var pc = r.Player;
        switch (r.Str("action"))
        {
            case "learn":
                int cls = r.Int("class"), spell = r.Int("spell");
                // {real}: the one whose script is that spell (tools and checks name an invocation by its real spell)
                if (r.Element("real") != null && PrcKnownLearning.Offer(w, pc, pc, cls) is { } offer)
                    spell = offer.Choices.FirstOrDefault(p => PrcKnownLearning.RealSpell(w, cls, p.Spell) == r.Int("real")).Spell;
                if (!pc.IsPC || spell <= 0 || !PrcKnownLearning.Learn(w, pc, cls, [spell]))
                    w.Output?.SendMessage(pc, "现在不能学习这一项。");
                else PrcKnownLearning.OfferPathBonus(w, pc);
                break;
            case "path": PrcKnownLearning.OfferPathBonus(w, pc); break;
            case "slameta": SlaMetaBlast(r); break;
            default: return;
        }
        SendBook(r);
    }

    /// <summary>
    /// Request 628 from the blast card: {feat, spell (the blast or a shape, its real spell), target or pos} throws it with the spell-like
    /// ability metamagic feat (ForkSlaMeta). A feat not chosen yet is chosen for the eldritch blast; one chosen for the blast throws any
    /// of its shapes too (CAr: a shaped blast is still the eldritch blast). Invoker level as the caster level, the blast's equivalent
    /// spell level with the essence set on it.
    /// </summary>
    static void SlaMetaBlast(Request r)
    {
        var w = r.World; var pc = r.Player;
        int feat = r.Int("feat", -1), spell = r.Int("spell", PrcKnownControls.BlastSpell);
        if (!ForkInvocations.On(w) || !ForkRaceGaps.Tabletop(w) || !PrcKnownControls.IsNativeBlast(spell)) return;
        int slot = ForkSlaMeta.SlotOf(w, pc, feat, PrcKnownControls.IsNativeBlast);
        if (slot == 0 && ForkSlaMeta.EmptySlot(w, pc, feat) is > 0 and var empty && ForkSlaMeta.Choose(w, pc, feat, PrcKnownControls.BlastSpell, empty)) slot = empty;
        if (slot == 0) { w.Output?.SendMessage(pc, "This feat is chosen for another ability, not the eldritch blast."); return; }
        var target = w.Get(r.Id("target"));
        var at = r.Element("pos") != null ? new Location(pc.Area.Id, r.Vec("pos"), 0) : target?.Location ?? pc.Location;
        int essence = pc.Locals.Ints.GetValueOrDefault(PrcKnownControls.Essence1);
        int level = PrcKnownLearning.Level(w, pc, ForkInvocationsClass.Warlock);
        int spellLevel = ForkInvocationsCast.PlanFor(w, pc, essence, spell)?.SpellLevel ?? 1;
        bool cast = ForkSlaMeta.Cast(w, pc, feat, target, at, level, spellLevel, slot, spell);   // the slot keeps the blast; this throw is the shape
        if (!cast) w.Output?.SendMessage(pc, "The metamagic throw failed: no uses left today, the blast too high a level (the essence or shape at most half your invoker level less 2, less 4 to quicken), or already quickened this round.");
    }

    /// <summary>Sets how many extra power points go into each power manifested ({points}). Answers with the spellbook.</summary>
    [ClientRequest("psi-augment")]
    static void Augment(Request r)
    {
        if (r.Element("points") != null) ForkPsionics.SetAugment(r.Player, Math.Clamp(r.Int("points", 0), 0, 99));
        if (r.Element("second") != null) ForkPsionics.SetAugment2(r.Player, Math.Clamp(r.Int("second", 0), 0, 99));
        SendBook(r);
    }

    /// <summary>
    /// The places the player knows ({pick}: choose that one; {forget}: drop that one; {rename, name}: rename that one;
    /// {cancel}: answer a script's question with nothing, request 655). Answers "places": each with its index, name, area
    /// resref and name, familiarity and whether the area is in this module, and the one chosen.
    /// </summary>
    [ClientRequest("place-pick")]
    static void PlacePick(Request r)
    {
        if (r.Element("forget") != null) ForkPlaces.Remove(r.Player, r.Int("forget", -1));
        if (r.Element("rename") != null) ForkPlaces.Rename(r.Player, r.Int("rename", -1), r.Str("name"));
        bool picked = r.Element("pick") != null && ForkPlaces.Pick(r.Player, r.Int("pick", -1));
        SendPicks(r.World, r.Player, r.Player, ForkPickAsk.Places, false);
        // request 692: a vehicle waiting for its destination takes the answer
        if ((picked || r.Element("cancel") != null) && ForkVehicles.Answered(r.World, r.Player, picked ? ForkPlaces.Picked(r.Player) : -1)) return;
        if (picked || r.Element("cancel") != null) ForkPickAsk.Answered(r.World, r.Player, ForkPickAsk.Places);
    }

    /// <summary>接口 196: the creatures the character knows of (Rules.ForkKnownCreatures): {pick} chooses one, {forget} drops one, {cancel} as for places; answers known-creatures.</summary>
    [ClientRequest("creature-pick")]
    static void CreaturePick(Request r)
    {
        var c = Rules.ForkRemoteView.BodyOf(r.Player) ?? r.Player;
        if (r.Element("forget") != null) ForkKnownCreatures.Remove(c, r.Int("forget", -1));
        bool picked = r.Element("pick") != null && ForkKnownCreatures.Pick(c, r.Int("pick", -1));
        SendPicks(r.World, c, r.Player, ForkPickAsk.Creatures, false);
        if (picked || r.Element("cancel") != null) ForkPickAsk.Answered(r.World, c, ForkPickAsk.Creatures);
    }

    /// <summary>Sends the character's list of places or known creatures to its player; ask: a script waits for the choice (request 655).</summary>
    internal static void SendPicks(World w, Creature c, Creature player, int kind, bool ask)
    {
        if (kind == ForkPickAsk.Places)
        {
            w.Output?.Notify("places", player, new
            {
                ask,
                picked = ForkPlaces.Picked(c),
                places = ForkPlaces.List(c).Select((p, i) =>
                {
                    var at = ForkPlaces.Where(w, p);
                    return new
                    {
                        index = i, name = p.Name, area = p.Area, areaName = (w.Get(at.Area) as Areas.Area)?.DisplayName(w.Resources.Talk) ?? "",
                        familiarity = p.Familiarity, here = at.Area != GameObject.InvalidId,
                    };
                }).ToArray(),
            }, player);
            return;
        }
        ForkKnownCreatures.NoteParty(w, c);
        var party = Society.PartyService.Of(w).PartyOf(c).Select(m => m.Id).ToHashSet();
        w.Output?.Notify("known-creatures", player, new
        {
            ask,
            picked = ForkKnownCreatures.Picked(c),
            creatures = ForkKnownCreatures.List(c).Select((k, i) =>
            {
                var found = ForkKnownCreatures.Find(w, k);
                return new { index = i, name = k.Name, area = found?.Area?.DisplayName(w.Resources.Talk) ?? "", here = found != null, party = found != null && party.Contains(found.Id) };
            }).ToArray(),
        }, player);
    }

    /// <summary>Picks what a power is manifested with ({spell, value}: a Value of the power's choices). Answers with the spellbook.</summary>
    /// <summary>接口 197: the amount a power is manifested with ({spell, value}; kept within fork_powers AmountMin..AmountMax as it is manifested).</summary>
    [ClientRequest("psi-amount")]
    static void PowerAmount(Request r)
    {
        int spell = r.Int("spell", -1);
        if (spell >= 0 && ForkPsionics.AmountRange(r.World, spell, 99) != null) ForkPsionics.SetAmount(r.Player, spell, r.Int("value", 0));
        SendBook(r);
    }

    /// <summary>接口 197: how the amount is burned across the abilities ({spell, burn:[Str,Dex,Con,Int,Wis,Cha]}; empty or no burn clears it). Checked when the power is manifested.</summary>
    [ClientRequest("psi-split")]
    static void PowerSplit(Request r)
    {
        int spell = r.Int("spell", -1);
        if (spell >= 0 && ForkPsionics.AmountRange(r.World, spell, 99) != null)
        {
            string text = "";
            if (r.Element("burn") is { ValueKind: System.Text.Json.JsonValueKind.Array } a && a.GetArrayLength() == 6
                && a.EnumerateArray().All(x => x.ValueKind == System.Text.Json.JsonValueKind.Number && x.TryGetInt32(out int n) && n is >= 0 and <= 100))
                text = string.Join(',', a.EnumerateArray().Select(x => x.GetInt32()));
            ForkPsionics.SetSplit(r.Player, spell, text);
        }
        SendBook(r);
    }

    [ClientRequest("psi-choice")]
    static void PowerChoice(Request r)
    {
        ForkPsionics.Choose(r.World, r.Player, r.Int("spell", -1), r.Int("value", 0));
        SendBook(r);
    }

    /// <summary>A power's amount for the spellbook: {min, max, value} at the class's manifester level, or null when it asks for none.</summary>
    static object? AmountEntry(World w, Creature c, int classIndex, int cls, int spell)
    {
        int ml = ForkPsionics.ManifesterLevel(w, c, cls);
        return ForkPsionics.AmountRange(w, spell, ml) is { } r ? new { min = r.Min, max = r.Max, value = ForkPsionics.AmountOf(w, c, spell, ml) } : null;
    }

    static void SendBook(Request r)
    {
        if (r.World.Output is not { } output) return;
        var book = Describe(r.World, r.Player);
        output.Notify("spellbook", r.Player, book, r.Player);
        r.World.System<AbilitiesFeed>().SpellbookSent(r.Player, book);
    }

    /// <summary>
    /// Prepares a spell in a memorisation slot ({class, level, slot, spell, meta}; spell -1 empties it).
    /// Like the original, a newly prepared spell is ready after the next rest. Answers with the spellbook.
    /// </summary>
    [ClientRequest("spell-memorize")]
    static void Memorize(Request r)
    {
        int cls = r.Int("class", -1), level = r.Int("level", -1), slot = r.Int("slot", -1), spell = r.Int("spell", -1), meta = r.Int("meta", 0);
        int index = CreatureRules.ClassIndex(r.Player, cls);
        // The player's spellbook: NWNX_SET_MEMORIZED_SPELL_SLOT, or NWNX_CLEAR_MEMORIZED_SPELL_SLOT for an emptied slot;
        // a skip leaves the slot as it is.
        var ev = spell < 0
            ? Nwnx.NwnxEvent.Begin(r.World, "NWNX_CLEAR_MEMORIZED_SPELL_SLOT", r.Player)?.Add("SPELL_MULTICLASS", index).Add("SPELL_LEVEL", level).Add("SPELL_SLOT", slot)
            : Nwnx.NwnxEvent.Begin(r.World, "NWNX_SET_MEMORIZED_SPELL_SLOT", r.Player)?.Add("SPELL_MULTICLASS", index).Add("SPELL_SLOT", slot)
                .Add("SPELL_ID", spell).Add("SPELL_DOMAIN", index >= 0 && r.Player.DomainSlots.Contains((index, level, slot)) ? level : 0)
                .Add("SPELL_METAMAGIC", meta).Add("SPELL_FROMCLIENT", true);
        if (ev?.Before() == true) { ev.Add("ACTION_RESULT", false).After(); SendBook(r); return; }
        var error = Memorize(r.World, r.Player, cls, level, slot, spell, meta);
        if (spell >= 0) ev?.Add("ACTION_RESULT", error == null);
        ev?.After();
        if (error != null) r.World.Output?.Notify("spellbook-error", r.Player, new { message = error }, r.Player);
        SendBook(r);
    }

    /// <summary>Fills (or with spell -1 clears) a memorisation slot; returns why it can't, or null.</summary>
    public static string? Memorize(World w, Creature c, int cls, int level, int slot, int spell, int meta)
    {
        CreatureRules.EnsureInit(w, c);
        int ci = CreatureRules.ClassIndex(c, cls);
        if (ci < 0 || !CreatureRules.MemorizesSpells(w, cls)) return "That class doesn't prepare spells.";
        if (level < 0 || level > 9 || !CreatureRules.EnsureSlot(w, c, cls, level, slot)) return "There is no such spell slot.";
        var list = c.Classes[ci].Memorized[level];
        if (spell < 0)
        {
            list[slot] = (-1, 0, false);
            c.DomainSlots.Remove((ci, level, slot));
            return null;
        }
        if (!SpellTable.Exists(w, spell)) return "Unknown spell.";
        if (meta != 0 && !ForkMetaMagic.HasFeats(w, c, meta)) return "You don't have that metamagic feat.";
        if (!SpellSlots.AllowsMeta(w, spell, meta)) return "That metamagic can't be applied to this spell.";
        // 5 版风格准备：准备的是法术种类，同一种法术只占一条，不按次数重复准备。
        if (w.FiveESpellPrep)
            for (int lvl = 0; lvl < 10; lvl++)
            {
                var prepared = c.Classes[ci].Memorized[lvl];
                for (int i = 0; i < prepared.Count; i++)
                    if (prepared[i].Spell == spell && !c.DomainSlots.Contains((ci, lvl, i)))
                        return "5th edition preparation: the same spell can only be prepared once (kinds are prepared, not copies).";
            }
        // 便利性调整：戏法位只限制「能准备几种」，所以 0 环栏位不允许放两个相同的戏法（去重）。
        if (w.UnlimitedCantrips && level == 0 && meta == 0)
            for (int i = 0; i < list.Count; i++)
                if (i != slot && list[i].Spell == spell) return "A level 0 row cannot hold the same cantrip twice.";
        int baseLevel = level - CreatureRules.MetaMagicCost(w, c, meta);
        if (baseLevel < 0) return "You can't prepare that spell in this slot.";
        // A slot is a domain slot while it holds a domain spell. One that is on the class's own list too (a Healing
        // cleric's Cure Light Wounds) goes in as a domain spell while the level's domain slot is free.
        bool own = Preparable(w, c, ci, baseLevel).Contains(spell);
        bool domain = Preparable(w, c, ci, baseLevel, domainSlot: true).Contains(spell);
        if (!own && !domain) return "You can't prepare that spell in this slot.";
        // The domain slots of a level are its last slots, fixed: a spell kept for them goes into a free one (whichever slot
        // was asked for), and any other spell is refused there.
        var reserved = ReservedSlots(w, c, ci, level);
        bool forDomainSlot = domain || ForkSpellLists.FeatSlotFeats(c, cls, level).Any(f => ForkSpellLists.IsFeatSpell(w, f, spell));
        if (reserved.Count > 0)
        {
            if (forDomainSlot && !reserved.Contains(slot) && reserved.FirstOrDefault(i => i >= list.Count || list[i].Spell < 0, -1) is >= 0 and var free && CreatureRules.EnsureSlot(w, c, cls, level, free)) slot = free;
            else if (!forDomainSlot && reserved.Contains(slot)) return "That slot is kept for a domain spell.";
        }
        if (own && domain) domain = reserved.Contains(slot) && DomainSlots.Reserves(w, c, ci, level) && !DomainSlots.Marked(c, ci, level, slot);
        if (DomainSlots.Refuses(w, c, ci, level, slot, domain) is { } kept) return kept;
        if (!domain && !ForkSchools.FitsSpecialistSlots(w, c, ci, level, slot, spell)) return "That slot is kept for your specialty school.";
        if (!domain && !ForkSpellLists.FitsFeatSlots(w, c, ci, level, slot, spell)) return "That slot is kept for your domain's spells.";
        list[slot] = (spell, meta, false);
        if (domain) c.DomainSlots.Add((ci, level, slot)); else c.DomainSlots.Remove((ci, level, slot));
        return null;
    }

    /// <summary>
    /// The slots of a spell level that are kept for domain spells: the last ones, one for a cleric's domains (when the domain
    /// slot rule is on) and one for each feat-only slot a variant gave (the Domain Wizard's). None under 5th edition preparation.
    /// </summary>
    public static IReadOnlyList<int> ReservedSlots(World w, Creature c, int classIndex, int level)
    {
        if (w.FiveESpellPrep) return [];
        var cc = c.Classes[classIndex];
        int n = (DomainSlots.Reserves(w, c, classIndex, level) ? 1 : 0) + ForkSpellLists.FeatSlotFeats(c, cc.Class, level).Count;
        int max = CreatureRules.SpellSlots(w, c, cc.Class, level);
        if (n == 0 || max == 0) return [];
        n = Math.Min(n, max);
        return Enumerable.Range(max - n, n).ToList();
    }

    /// <summary>Spells of a level that go in its domain slots: the cleric's domain spells and the feats' own.</summary>
    static List<int> KeptSpells(World w, Creature c, int classIndex, int level, IEnumerable<int> available)
    {
        var domain = DomainSpells(w, c, c.Classes[classIndex], level).ToHashSet();
        var feats = ForkSpellLists.FeatSlotFeats(c, c.Classes[classIndex].Class, level);
        return available.Where(s => domain.Contains(s) || feats.Any(f => ForkSpellLists.IsFeatSpell(w, f, s))).ToList();
    }

    /// <summary>Spells a class could prepare at a spell level: its spellbook (wizards), its class list, or a domain slot's domain spells.</summary>
    public static IReadOnlyList<int> Preparable(World w, Creature c, int classIndex, int level, bool domainSlot = false)
    {
        var cc = c.Classes[classIndex];
        if (domainSlot) return DomainSpells(w, c, cc, level).Concat(HealingForDomainSlot(w, c, cc, level)).Distinct().ToList();
        IEnumerable<int> spells = ProgressionRules.HasSpellbook(w, cc.Class) ? cc.KnownSpells[level] : CreatureRules.ClassSpellsFor(w, c, cc.Class, level, cc.School);
        return spells.Where(s => SpellTable.Exists(w, s)).Distinct().ToList();
    }

    /// <summary>The spells the class's domains give at that level.</summary>
    public static IEnumerable<int> DomainSpellsOf(World w, Creature c, CreatureClass cc, int level) => DomainSpells(w, c, cc, level);

    /// <summary>Request 768 (5): who casts domain spells spontaneously may prepare a cure (or inflict) spell in the domain slot.</summary>
    static IEnumerable<int> HealingForDomainSlot(World w, Creature c, CreatureClass cc, int level) =>
        level >= 1 && ForkSpont.SwapsDomain(w, c, cc)
            ? CreatureRules.ClassSpellsFor(w, c, cc.Class, level, cc.School).Where(s => SpellTable.Exists(w, s) && SpellSlots.IsHealingConversion(w, c, s))
            : [];

    static IEnumerable<int> DomainSpells(World w, Creature c, CreatureClass cc, int level)
    {
        if (level < 1) yield break;
        foreach (var d in new[] { cc.Domain1, cc.Domain2 }.Concat(Progression.ForkVariantEffects.ExtraDomains(w, c, cc.Class)))   // 416 (9) / 393: a variant's domain
            if (ForkDomainSpells.Spell(w, d, level) is int spell and >= 0 && SpellTable.Exists(w, spell))
                yield return spell;
    }

    /// <summary>
    /// 九剑招式的书页数据，**结构照抄施法职业**：
    /// - <c>levels</c>：按招式等级（1–9 环）分组，每级带 <c>spells</c>（已学，用于「施放」页）、
    ///   <c>available</c>（同级的已学，用于「准备」页的候选）、<c>max</c>/<c>left</c>（准备名额）；
    /// - <c>slots</c>：全局的准备槽位（准备名单是按职业一个池子，不分环），放在 level 0 里；
    /// - <c>maneuvers</c>：总览用的统计（武术家等级 / 已知 / 准备 / 架势 / 准备与恢复专长）。
    /// 学习不在这里：PRC 升级 NUI 学到的结果是皮肤（token）上的 BONUS_FEAT，这里只是读出来。
    /// </summary>
    static (object? Summary, List<object>? Levels, List<int>? Spells) Maneuvers(World w, Creature c, int cls)
    {
        if (!PrcManeuvers.Exists(w, cls)) return (null, null, null);
        var catalog = PrcManeuvers.Catalog(w, cls);
        var known = PrcManeuvers.Known(w, c, cls);
        int classLevel = CreatureRules.ClassLevel(c, cls);
        // 老存档/旧版本学会的招式可能只有法术没有专长：打开招式书时补齐（幂等）
        ManeuverFeats.Migrate(w, c);
        var (knownMax, _, stanceMax) = PrcManeuvers.Budget(w, cls, classLevel);
        var prestige = Progression.MartialPrestige.Bonus(c, cls);
        knownMax += prestige.Maneuvers;
        stanceMax += prestige.Stances;
        var (readyFeat, recoverFeat) = PrcManeuvers.Controls(w, cls);
        int readiedMax = PrcManeuvers.ReadiedMax(w, c, cls);
        var readied = PrcManeuvers.Readied(w, c, cls);
        var expended = PrcManeuvers.Expended(w, c, cls);
        // Crusader 靠「本回合授予」出手，其它职业靠「准备名单」
        bool crusader = cls == 234;
        var granted = crusader ? PrcManeuvers.Granted(w, c, cls) : [];
        var (stanceOne, stanceTwo) = PrcManeuvers.ActiveStances(c);
        int knownNow = catalog.Count(x => known.Contains(x.Feat) && x.Type != PrcManeuvers.TypeStance);
        int stanceNow = catalog.Count(x => known.Contains(x.Feat) && x.Type == PrcManeuvers.TypeStance);

        // 每个招式一条，客户端按 level 分组（和法术的 info 同一个结构，名字/图标复用现成的显示逻辑）
        var levels = new List<object>();
        int readiedLeft = Math.Max(0, readiedMax - readied.Count);
        for (int level = 1; level <= 9; level++)
        {
            var rows = catalog.Where(m => m.Level == level && known.Contains(m.Feat))
                .OrderBy(m => m.Type).ThenBy(m => m.Feat).ToList();
            if (rows.Count == 0) continue;
            var spells = rows.Select(m => new
            {
                spell = m.Spell,
                meta = 0,
                // 架势天然可用（不消耗、无需准备）；Crusader 看「本回合授予且未消耗」；其它职业看「已准备且未消耗」
                ready = m.Type == PrcManeuvers.TypeStance
                        || ((crusader ? granted.Contains(m.Spell) : readied.Contains(m.Spell))
                            && !expended.Contains(m.Spell)) ? 1 : 0,
                total = m.Type == PrcManeuvers.TypeStance || (crusader ? granted.Contains(m.Spell) : readied.Contains(m.Spell)) ? 1 : 0,
                stance = m.Type == PrcManeuvers.TypeStance,
                activeStance = m.Spell == stanceOne || m.Spell == stanceTwo,
                granted = crusader && granted.Contains(m.Spell),
                // 是否在「准备名单」里（十字军的授予从池子里抽；快捷栏用它保持稳定）
                pool = readied.Contains(m.Spell),
                turnCost = PrcManeuvers.TurnCost(m),
                feat = m.Feat,
                level = m.Level,
                discipline = m.Discipline,
                type = m.Type,
                name = PrcManeuvers.Name(w, m),
                icon = PrcManeuvers.Icon(w, m),
            }).ToList();
            levels.Add(new
            {
                level,
                spells,
                slots = new List<object>(),          // 准备槽位是全局池，放在 level 0
                available = rows.Select(m => m.Spell).ToList(),
                max = readiedMax,
                left = readiedLeft,
            });
        }

        // 准备槽位（全局）：按准备顺序排列，长度 = 可准备数
        var slots = new List<object>();
        for (int i = 0; i < Math.Max(readiedMax, readied.Count); i++)
        {
            int spell = i < readied.Count ? readied[i] : -1;
            var m = spell >= 0 ? catalog.FirstOrDefault(x => x.Spell == spell) : default;
            slots.Add(new
            {
                index = i,
                spell,
                meta = 0,
                ready = spell >= 0 && !expended.Contains(spell),
                expended = spell >= 0 && expended.Contains(spell),
                name = spell >= 0 ? PrcManeuvers.Name(w, m) : "",
                icon = spell >= 0 ? PrcManeuvers.Icon(w, m) : "",
            });
        }
        levels.Insert(0, new { level = 0, spells = new List<object>(), slots, available = new List<int>(), max = readiedMax, left = readiedLeft });

        return (Summary: new
        {
            initiatorLevel = PrcManeuvers.InitiatorLevel(w, c, cls),
            knownMax,
            knownCount = knownNow,
            readiedMax,
            readiedCount = readied.Count,
            stanceMax,
            stanceCount = stanceNow,
            readyFeat,
            recoverFeat,
            readied,
            expended = expended.ToList(),
            // Crusader：可用性来自「本回合授予」；其它职业这个列表是空的
            crusader,
            grantedMax = PrcManeuvers.GrantedMax(w, c, cls, classLevel),
            granted,
            stanceOne,
            stanceTwo,
            readyCooldown = PrcManeuvers.CooldownLeft(w, c, cls),
            // 适应风格：战斗中、冷却中也能以全回合动作换招，客户端据此不把「确定」灰掉
            adaptiveStyle = PrcManeuvers.HasAdaptiveStyle(w, c),
            // 战刃「整轮恢复」期间不能出招，客户端据此把「恢复招式」按钮变成恢复中
            recovering = PrcManeuvers.Recovering(c),
        }, Levels: levels, Spells: catalog.Where(m => known.Contains(m.Feat)).Select(m => m.Spell).ToList());
    }

    /// <summary>提交准备名单：{class, spells:[真实效果 spell id...]}。等价于 PRC 的 Clear+Ready+Recover。</summary>
    [ClientRequest("ready-maneuvers")]
    static void ReadyManeuvers(Request r)
    {
        var w = r.World;
        var c = r.Player;
        int cls = r.Int("class", -1);
        if (c.IsDead || !PrcManeuvers.Exists(w, cls) || CreatureRules.ClassLevel(c, cls) <= 0) return;
        var spells = new List<int>();
        if (r.Element("spells") is { } spellsJson && spellsJson.ValueKind == System.Text.Json.JsonValueKind.Array)
            foreach (var e in spellsJson.EnumerateArray())
                if (e.TryGetInt32(out int v)) spells.Add(v);
        // PRC 的准备只能在脱战状态做（它的 NUI 也是这么拦的）；
        // 适应风格（ToB p28）：随时可以花一个全回合动作更换已准备的招式（PRC tob_*_ready 里同样放行）。
        int left = PrcManeuvers.CooldownLeft(w, c, cls);
        bool adaptive = c.InCombat || left > 0;
        if (adaptive && !PrcManeuvers.HasAdaptiveStyle(w, c))
        {
            string message = c.InCombat ? "Maneuvers cannot be prepared in combat." : $"Preparation cooldown: {left / 60} min {left % 60} s left.";
            w.Output?.Notify("spellbook-error", c, new { message }, c);
            return;
        }
        if (adaptive && c.InCombat && Combat.TurnEconomy.PnpMode)
        {
            if (Combat.TurnEconomy.Check(w, c, Combat.TurnEconomy.FullRound, true) is { } why)
            {
                w.Output?.Notify("spellbook-error", c, new { message = why }, c);
                return;
            }
            Combat.TurnEconomy.Note(w, c, Combat.TurnEconomy.FullRound);
        }
        PrcManeuvers.ChangeReadied(w, c, cls, spells, adaptive);
        w.System<AbilitiesFeed>().Soon(c);
    }

    /// <summary>
    /// 恢复招式：{class, spell}。<c>spell &gt; 0</c> = 恢复指定的这一招（贤者之剑）；
    /// <c>spell &lt;= 0</c> = 等同「恢复招式」按钮（贤者之剑弹选择对话 / 战刃整轮恢复全部）。
    ///
    /// 贤者之剑（Swordsage）：PRC 的 <c>tob_swd_recover.nss</c> 读角色局部变量
    /// <c>PRC_ManeuverRecover_Pending</c>（值 = 真实效果 spell），校验「已准备且已消耗」后 <c>RecoverManeuver</c>。
    /// 我们把待恢复的招式写进去，再用恢复专长（feat 3110，SPELLID 跑上面那个脚本）触发。
    ///
    /// 脱战时的恢复走 PRC 的 <c>tob_gen_recover</c>：它每被调用一次就开一条 **60 秒倒计时链**
    /// （每 6 秒飘一句「还有 N 秒」），连点两次会出现两条倒数。所以脱战路径用本地时间戳去重，
    /// 一条链没走完之前不再触发第二次。
    /// </summary>
    [ClientRequest("recover-maneuver")]
    static void RecoverManeuverOne(Request r)
    {
        var w = r.World;
        var c = r.Player;
        int cls = r.Int("class", -1);
        int spell = r.Int("spell", -1);
        if (c.IsDead || !c.Commandable || c.Area == null) return;
        if (!PrcManeuvers.Exists(w, cls) || CreatureRules.ClassLevel(c, cls) <= 0) return;
        var (_, recoverFeat) = PrcManeuvers.Controls(w, cls);
        if (recoverFeat <= 0)
        {
            w.Output?.Notify("spellbook-error", c, new { message = "This class cannot recover maneuvers." }, c);
            return;
        }
        if (PrcManeuvers.Recovering(c))
        {
            w.Output?.Notify("spellbook-error", c, new { message = "Recovering maneuvers; wait for this round to end." }, c);
            return;
        }
        if (PrcManeuvers.IsMeditating(c))
        {
            w.Output?.Notify("spellbook-error", c, new { message = "Meditating to recover: you can do nothing else until this full-round action is done." }, c);
            return;
        }
        // 脱战的 60 秒倒计时只允许存在一条（PRC 的 tob_gen_recover 没有自己的去重）
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        int until = c.Locals.Ints.GetValueOrDefault("PRC_ManeuverRecover_Until");
        if (!c.InCombat && until > now)
        {
            w.Output?.Notify("spellbook-error", c, new { message = $"Already counting down to recovery: {until - now} s left." }, c);
            return;
        }
        if (cls == 234)
        {
            w.Output?.Notify("spellbook-error", c, new { message = "A crusader has no recovery: it is granted maneuvers at the start of every turn." }, c);
            return;
        }
        // 贤者之剑的快速冥想是 PnP 的全回合动作：标准 + 移动都要空着。经典规则下仍只当 6 秒等待。
        bool swordsageFullRound = cls == 235 && c.InCombat && Combat.TurnEconomy.PnpMode;
        if (swordsageFullRound && Combat.TurnEconomy.Check(w, c, Combat.TurnEconomy.FullRound, true) is { } recoveryWhy)
        {
            w.Output?.Notify("spellbook-error", c, new { message = recoveryWhy }, c);
            return;
        }
        // 军道：PnP 回合规则下走「本轮招式全灰、轮末恢复」（有迅捷就能继续打，没迅捷就这轮停下）；
        // 无冬经典规则下就是 6 秒恢复，可以继续攻击、不干扰。
        if (cls == 236 && Combat.TurnEconomy.PnpMode)
        {
            ManeuverRecovery.BeginWarblade(w, c);
            w.System<AbilitiesFeed>().Soon(c);
            return;
        }
        if (spell > 0)
        {
            // 只有「已准备且已消耗」的招式才需要恢复（PRC 的脚本自己也会再校验一遍）
            bool readied = PrcManeuvers.Readied(w, c, cls).Contains(spell);
            bool expended = PrcManeuvers.Expended(w, c, cls).Contains(spell);
            if (!readied || !expended)
            {
                w.Output?.Notify("spellbook-error", c, new { message = readied ? "This maneuver has not been expended, so there is nothing to recover." : "This maneuver is not on the prepared list." }, c);
                return;
            }
            // 贤者之剑：告诉脚本要恢复哪一招；其它职业（战刃）走同一个专长，恢复全部
            if (cls == 235) c.Locals.Ints["PRC_ManeuverRecover_Pending"] = spell;
        }
        else
        {
            // 没指定招式：清掉可能残留的 pending，让脚本走「选择/全体恢复」分支
            c.Locals.Ints.Remove("PRC_ManeuverRecover_Pending");
        }
        // 脱战会开启 60 秒倒计时链，记下到期时间（+2 秒余量，链里最后一次是 6→0）
        if (!c.InCombat) c.Locals.Ints["PRC_ManeuverRecover_Until"] = (int)(now + 62);
        if (c.InCombat && spell > 0 && cls == 235)
        {
            // 贤者之剑：规则是「一个全回合动作（6 秒）的快速冥想，恢复一个已消耗的招式」。
            // PRC 的脚本不计时，所以先跑 6 秒的冥想动作，结束后再走 PRC 的恢复流程。
            ActionQueues.EnqueuePlayerTask(w, c, new ManeuverMeditationAction { Class = cls, Spell = spell, FullRound = swordsageFullRound });
        }
        else
        {
            // 没有指定招式：走冥想动作（战斗中 6 秒整轮；脱战 1 分钟静养），结束后由
            // ManeuverRecovery 原生结算，不再调 PRC 的 tob_*_recover 脚本。
            ActionQueues.EnqueuePlayerTask(w, c, new ManeuverMeditationAction
            {
                Class = cls,
                Spell = 0,
                FullRound = swordsageFullRound,
                // PnP：军道是一个整轮动作（6 秒，战内战外一样）；剑圣是冥想 1 分钟；十字军不恢复。
                Duration = ManeuverRecovery.RoundSeconds,   // 军道 = 一整轮；贤者 = 全回合快速冥想（PnP）
            });
        }
        w.System<AbilitiesFeed>().Soon(c);
    }

    /// <summary>
    /// 轻量签名：法术书内容变了才重建。整本书序列化要 80~120 ms（PRC 几百条），
    /// 而这个签名只读几个计数/列表，几十微秒。
    /// </summary>
    public static string Signature(World w, Creature c)
    {
        var sb = new System.Text.StringBuilder(96);
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            var cc = c.Classes[ci];
            sb.Append(cc.Class).Append(':').Append(cc.Level).Append(';');
            for (int l = 0; l < 10; l++)
            {
                sb.Append(c.SpellSlotsLeft.TryGetValue((ci, l), out int left) ? left : 0).Append(',');
                // 准备型职业的「已用/已换法术」只改 Memorized 的内容，不改变 Count，
                // 也不写 SpellSlotsLeft；必须把每个格的 spell/meta/ready 编进签名，
                // 否则法师放完法术后书和快捷施法栏不会收到刷新。
                sb.Append(cc.Memorized[l].Count).Append(':');
                foreach (var m in cc.Memorized[l])
                    sb.Append(m.Spell).Append('/').Append(m.Meta).Append('/').Append(m.Ready ? '1' : '0').Append(',');
                sb.Append(cc.KnownSpells[l].Count).Append(',');
            }
        }
        foreach (int mc in new[] { 234, 235, 236 })
        {
            if (!PrcManeuvers.Exists(w, mc)) continue;
            foreach (var sp in PrcManeuvers.Readied(w, c, mc)) sb.Append(sp).Append('.');
            foreach (var sp in PrcManeuvers.Expended(w, c, mc)) sb.Append(sp).Append('*');
            var (one, two) = PrcManeuvers.ActiveStances(c);
            sb.Append(one).Append('/').Append(two).Append(';');
        }
        PrcPsionics.Sign(w, c, sb);
        if (c.Classes.Any(k => PrcKnownLearning.SystemOf(k.Class) != null)) PrcKnownControls.Sign(c, sb);
        // The form's abilities are in the payload: a new form is a new book.
        sb.Append("poly:").Append(c.PolymorphForm?.Row ?? -1).Append(';');
        // Spell-like abilities come and go (a timed grant, ForkTempSpellLike) and get spent: the special abilities tab follows.
        sb.Append("abil:");
        foreach (var a in c.SpellAbilities) sb.Append(a.Spell).Append(a.Ready ? '+' : '-');
        sb.Append(';');
        // What a cleric converts into follows alignment and the host's setting; the domain marks follow preparing.
        sb.Append("conv:").Append(c.GoodEvil <= 30 ? 'e' : c.GoodEvil < 70 ? 'n' : 'g').Append(w.NeutralClericsInflict ? 1 : 0).Append(w.ClassicRules ? 1 : 0).Append(w.PnpOff).Append(',').Append(w.PnpOff2).Append('/').Append(c.DomainSlots.Count).Append(';');
        // The stolen spells held (a new one, or one cast or lost, changes the book's stolen page).
        foreach (var h in ClassPanels.HeldStolen(w, c)) sb.Append("sth:").Append(h.Id).Append(';');
        // Sudden and Instant metamagic armed for the next spell, and their uses (the book's switches show them).
        sb.Append(ClassPanels.ArmSignature(w, c));
        return sb.ToString();
    }

    /// <summary>等级来源的一行：<c>Kind</c> 说明这行是哪一类（class 行直接用职业名，其余由客户端翻译）。</summary>
    readonly record struct LevelSource(string Kind, string Name, int Amount);

    /// <summary>
    /// 施法者等级的来源明细，口径与 <see cref="SpellSlots.ClassCasterLevel"/> 一致：
    /// 本职等级 + 各进阶职业按 Arc/DivCastProg 表加进来的等级，再算 classes.2da 的 CLMultiplier、
    /// 以及 NWNX 的 CasterLevelModifier / CasterLevelOverride（覆盖时只留一行）。
    /// 逐行显示在「施法者等级」的悬浮提示里；求和应当等于传进来那个 <paramref name="total"/>。
    /// </summary>
    static List<LevelSource> CasterLevelSources(World w, Creature c, int cls, int total)
    {
        var classes = w.Resources.TwoDA("classes");
        float mult = classes.GetFloat(cls, "CLMultiplier", 1f);
        // A class multiplier isn't any one class's share: the whole level is shown as the class's own.
        bool scaled = mult > 0 && Math.Abs(mult - 1f) > 1e-4f;
        int mod = c.Overrides?.CasterLevelModifier.GetValueOrDefault(cls) ?? 0;
        if (c.Overrides?.CasterLevelOverride.ContainsKey(cls) == true)
            return new List<LevelSource> { new("override", "", total) };
        if (scaled)
        {
            var flat = new List<LevelSource> { new("class", ProgressionRules.ClassName(w, cls), total - mod) };
            if (mod != 0) flat.Add(new LevelSource("mod", "", mod));
            return flat;
        }
        var list = CreatureRules.CasterLevelSources(w, c, cls).Select(x => new LevelSource("class", x.Source, x.Levels)).ToList();
        // Practiced Spellcaster the engine already counted (SpellSlots.ClassCasterLevel): listed here, so PrcCasterLevel.Always doesn't add it again.
        if (CreatureRules.PracticedSpellcaster(w, c, cls, CreatureRules.CasterLevel(w, c, cls), out _) is > 0 and var practiced)
            list.Add(new LevelSource("practiced", "", practiced));
        if (mod != 0) list.Add(new LevelSource("mod", "", mod));
        return list;
    }

    /// <summary>The ability a class casts with (its bonus slots' for an archivist is Wisdom); PRC's classes leave the 2da column empty.</summary>
    internal static int CastingAbility(World w, Creature c, int cls, ForkPsionics.Book? manifest, bool bonusSlots = false)
    {
        if (manifest is { } book) return book.Ability;
        if (PrcPsionics.Active(w, cls)) return PrcPsionics.Ability(cls);
        return bonusSlots ? PrcCastingAbility.Slots(w, c, cls) : PrcCastingAbility.DC(w, c, cls);
    }

    /// <summary>
    /// 法术豁免 DC 的公式组成（不针对某一个法术）：10 + 法术环数 + 施法属性调整值 + 学派专攻 + 其它专长修正。
    /// 口径照 <see cref="CreatureRules.SpellSaveDC"/>；界面把它显示在「施法属性」标签的悬浮提示里。
    /// 学派专攻逐学派列（专攻只影响对应学派），其它修正只取「对所有法术生效」的那部分。
    /// </summary>
    static object SpellDc(World w, Creature c, int cls, ForkPsionics.Book? manifest)
    {
        var res = w.Resources;
        int ability = CastingAbility(w, c, cls, manifest);
        int mod = ability >= 0 ? CreatureRules.AbilityModifier(w, c, ability) : 0;
        var schools = res.TwoDA("spellschools");
        var focus = CreatureRules.SpellFocusBySchool(w, c).Select(f => new
        {
            school = schools.GetInt(f.School, "StringRef", -1) is var s && s >= 0 ? res.TlkString(unchecked((uint)s)) : "",
            amount = f.Bonus,
        }).ToArray();
        return new
        {
            ability = ability >= 0 ? new[] { "STR", "DEX", "CON", "INT", "WIS", "CHA" }[ability] : "",
            abilityMod = mod,
            baseDc = 10,
            focus,
            // RulesModifiers 里「对所有法术 +N」的那种（type 21）；按学派/按单个法术的要等具体法术才知道
            other = Nwnx.Plugins.RulesModifiers.SpellSaveDCBonus(w, c, -1),
        };
    }

    /// <summary>
    /// 每个环位的法术位从哪儿来（<see cref="CreatureRules.SpellSlotBreakdown"/>）：表值 / 施法属性给的高属性额外位 /
    /// 专精学派 / 物品 / 脚本。界面把它挂在「准备施法 · 自发施法」标签上，回答「多出来的位是哪个属性给的」。
    /// </summary>
    static object SlotBonuses(World w, Creature c, int cls, ForkPsionics.Book? manifest)
    {
        int ability = CastingAbility(w, c, cls, manifest, bonusSlots: true);
        var levels = new List<object>();
        for (int level = 1; level <= 9; level++)
        {
            var b = CreatureRules.SpellSlotBreakdown(w, c, cls, level);
            if (b.Total <= 0) continue;
            levels.Add(new { level, table = b.Table, ability = b.Ability, specialist = b.Specialist, items = b.Items, script = b.Script, chosen = b.Chosen, feats = b.Feats });
        }
        return new
        {
            ability = ability >= 0 ? new[] { "STR", "DEX", "CON", "INT", "WIS", "CHA" }[ability] : "",
            score = ability >= 0 ? CreatureRules.AbilityScore(w, c, ability) : 0,
            mod = ability >= 0 ? CreatureRules.Modifier(CreatureRules.AbilityScore(w, c, ability)) : 0,
            levels,
        };
    }

    public static object Describe(World w, Creature c)
    {
        CreatureRules.EnsureInit(w, c);
        PrcSpellLists.RefreshKnown(w, c);
        var res = w.Resources;
        var spells = SpellTable.Table(w);
        var classTable = res.TwoDA("classes");
        string Name(int spell) => PrcKnownLearning.NameRef(w, spell) is var own and >= 0 ? res.TlkString(unchecked((uint)own))
            : spells.GetInt(spell, "Name", -1) is var s and >= 0 ? res.TlkString(unchecked((uint)s)) : spells.Get(spell, "Label");
        var used = new HashSet<int>();
        // 招式（真实效果 spell）→ 招式等级 / 流派，给 info 里的「N 环 · XX流」用
        var maneuverLevels = new Dictionary<int, (int Level, string Discipline)>();
        var classes = new List<object>();
        // request 667: a talent's powers show under the class they are manifested with, which the creature has no level in
        var listed = c.Classes.ToList();
        if (ForkPsionics.TalentOnly(w, c) is var talent && talent != NwRules.ClassInvalid && listed.All(k => k.Class != talent)) listed.Add(new CreatureClass { Class = talent });
        for (int ci = 0; ci < listed.Count; ci++)
        {
            var cl = listed[ci];
            // 武术职业没有法术，但九剑招式要显示在书里，所以也列进来
            var manifest = ForkPsionics.BookOf(w, cl.Class);   // the fork's psionics: powers and points, no slots
            bool prcPsi = manifest == null && PrcPsionics.Active(w, cl.Class); // PRC8's psionics: powers cast by their feats
            // PRC8's invocations, utterances and mysteries: the class's own known spells, used at will (PRC8's scripts count the uses)
            bool prcKnown = manifest == null && !prcPsi && PrcKnownLearning.Handles(w, cl.Class);
            if (manifest == null && !prcPsi && !prcKnown && !CreatureRules.IsSpellCaster(w, cl.Class) && !PrcManeuvers.Exists(w, cl.Class)) continue;
            bool memorizes = !prcPsi && !prcKnown && CreatureRules.MemorizesSpells(w, cl.Class);
            var knownPrc = prcKnown ? PrcKnownLearning.Known(w, c, cl.Class) : [];
            bool atWill = prcKnown && PrcKnownLearning.AtWill(w, cl.Class);   // the engine casts them itself (ForkAtWill)
            var powers = prcPsi ? PrcPsionics.Known(w, c, cl.Class) : [];
            var (manSummary, manLevels, manSpells) = Maneuvers(w, c, cl.Class);
            // 招式的真实效果 spell 也要进 info，否则客户端只显示「法术 17360」且没有图标
            if (manSpells != null)
                foreach (int s in manSpells)
                {
                    used.Add(s);
                    var mm = PrcManeuvers.Catalog(w, cl.Class).FirstOrDefault(x => x.Spell == s);
                    if (mm.Spell == s) maneuverLevels[s] = (mm.Level, PrcManeuvers.DisciplineName(mm.Discipline));
                }
            var levels = new List<object>();
            for (int level = 0; level < 10; level++)
            {
                var entries = new List<object>();
                var slots = new List<object>();
                var available = new List<int>();
                int max, left;
                // 便利性调整：0 环无限次 —— 客户端把这一环的计数显示成 ∞、格子始终可点
                bool unlimited = level == 0 && w.UnlimitedCantrips;
                bool fiveE = w.FiveESpellPrep && memorizes;
                if (manifest != null)
                {
                    max = ForkPsionics.MaxPoints(w, c);
                    left = ForkPsionics.PointsLeft(w, c);
                    foreach (var spell in cl.KnownSpells[level].SelectMany(s => ForkPsionics.Forms(w, s).Prepend(s)).Concat(ForkPsionics.ExtraPowers(w, c, cl.Class).Where(p => p.Level == level).Select(p => p.Spell)).Where(s => SpellTable.Exists(w, s)).ToList())
                    {
                        used.Add(spell);
                        // how many more times at this level's plain cost; 0 for a power that can't be manifested
                        bool can = ForkPsionics.FindPowerOf(w, c, cl.Class, spell) != null;
                        // choices: what the power is manifested with (label strref, value) and the one picked; augment2: points per step of the second augmentation; action: 3 swift, 4 immediate; amount: {min, max, value} of the number entered (psi-amount), null for none
                        entries.Add(new
                        {
                            spell, meta = 0, ready = can ? Math.Max(1, left / Math.Max(1, ForkPsionics.BaseCost(w, spell, level))) : 0, total = max,
                            choices = ForkPsionics.ChoicesOf(w, spell).Select(x => new { label = x.Label >= 0 ? res.TlkString(unchecked((uint)x.Label)) : x.Value.ToString(), value = x.Value }).ToArray(),
                            choice = ForkPsionics.ChoiceOf(w, c, spell), augment2 = ForkPsionics.Augment2Step(w, spell), action = ForkPsionics.ActionOf(w, spell, c, cl.Class),
                            amount = AmountEntry(w, c, ci, cl.Class, spell), split = ForkPsionics.CanSplit(w, spell) ? c.Locals.Strings.GetValueOrDefault(ForkPsionics.LocalSplit + spell, "") : null,
                        });
                    }
                }
                else if (prcPsi)
                {
                    max = PrcPsionics.MaxPoints(w, c);
                    left = PrcPsionics.Points(c);
                    foreach (var p in powers.Where(p => p.Level == level && SpellTable.Exists(w, p.Spell)))
                    {
                        used.Add(p.Spell);
                        // always offered: PRC's script works out the cost with the augmentation and refuses it itself
                        entries.Add(new { spell = p.Spell, meta = 0, ready = 1, total = 1, psiFeat = p.Feat, psiSub = p.Sub });
                    }
                }
                else if (prcKnown)
                {
                    max = left = 0;
                    var spellRows = res.TwoDA("spells");
                    foreach (var (_, spell, feat) in knownPrc.Where(k => k.Level == level && SpellTable.Exists(w, k.Spell)))
                    {
                        // Law of Sequence: an utterance still in effect can't be spoken again (true_inc_trufunc CheckLawOfSequence).
                        bool sequence = PrcKnownControls.InSequence(w, c, cl.Class, spell);
                        // a radial one (an utterance's normal and reversed) as its choices
                        var subs = Enumerable.Range(1, 5).Select(i => spellRows.GetInt(spell, "SubRadSpell" + i, 0)).Where(x => x > 0 && SpellTable.Exists(w, x)).ToList();
                        foreach (var (shown, sub) in subs.Count > 0 ? subs.Select(x => (x, x)) : [(spell, 0)])
                        {
                            used.Add(shown);
                            // ForkAtWill: an ordinary cast of the known spell, no slot spent; without it PRC8's feat casts it
                            // A16 native truename / shadow magic: resist (Law of Resistance today), uses/usesMax (-1 at will), mode (1 arcane 2 spell-like 3 supernatural); null under PRC8
                            var card = PrcKnownControls.CardOf(w, c, cl.Class, shown, level);
                            entries.Add(new { spell = shown, meta = 0, ready = sequence ? 0 : 1, total = 1, psiFeat = atWill ? 0 : Math.Max(0, feat), psiSub = atWill ? 0 : sub, atWill = true, sequence,
                                resist = card.Resist, uses = card.Uses, usesMax = card.UsesMax, mode = card.Mode });
                        }
                    }
                }
                else if (memorizes)
                {
                    max = CreatureRules.MemorizedSlotCount(w, c, cl.Class, level);
                    var mem = cl.Memorized[level];
                    // 5 版风格准备：剩余的是这一环的法术位，不是某个具体准备格
                    left = fiveE ? CreatureRules.SlotsLeft(w, c, ci, level) : 0;
                    // Memorised slots, grouped by spell and metamagic.
                    // Empty slots hold no spell (65535 in character files) and aren't listed.
                    foreach (var g in mem.Where(m => SpellTable.Exists(w, m.Spell)).GroupBy(m => (m.Spell, m.Meta)))
                    {
                        used.Add(g.Key.Spell);
                        entries.Add(new
                        {
                            spell = g.Key.Spell, meta = g.Key.Meta, metaName = g.Key.Meta != 0 ? MetaName(w, g.Key.Meta) : "",
                            // 无限戏法：0 环普通戏法永远显示「可用」，超魔戏法照常按已准备的算
                            ready = fiveE ? (left > 0 && g.Any(m => m.Ready) ? left : 0) : g.Key.Meta == 0 && unlimited ? g.Count() : g.Count(m => m.Ready),
                            total = fiveE ? max : g.Count(),
                        });
                    }
                    // Every slot in order, empty ones included, for preparing spells.
                    if (!fiveE) left = 0;
                    var reservedSlots = ReservedSlots(w, c, ci, level);
                    for (int i = 0; i < max; i++)
                    {
                        var m = i < mem.Count ? mem[i] : (Spell: -1, Meta: 0, Ready: false);
                        bool exists = SpellTable.Exists(w, m.Spell);
                        if (!fiveE && exists && m.Ready) left++;
                        slots.Add(new { index = i, spell = exists ? m.Spell : -1, meta = exists ? m.Meta : 0, metaName = exists && m.Meta != 0 ? MetaName(w, m.Meta) : "", ready = exists && (fiveE || m.Ready), domain = c.DomainSlots.Contains((ci, level, i)) || reservedSlots.Contains(i) });
                    }
                    // 没有法术位也列出已学法术（PRC 的书就是这样），方便查看整本书
                    if (true)
                    {
                        available.AddRange(Preparable(w, c, ci, level));
                        foreach (var s in DomainSpells(w, c, cl, level)) if (!available.Contains(s)) available.Add(s);
                    }
                    foreach (var s in available) used.Add(s);
                }
                else
                {
                    max = CreatureRules.SpellSlots(w, c, cl.Class, level);
                    left = unlimited ? max : CreatureRules.SlotsLeft(w, c, ci, level);
                    foreach (var spell in cl.KnownSpells[level].Where(s => SpellTable.Exists(w, s)))
                    {
                        used.Add(spell);
                        entries.Add(new { spell, meta = 0, ready = left, total = max });
                    }
                }
                if (entries.Count > 0 || slots.Count > 0)
                    levels.Add(new { level, spells = entries, slots, available, max, left, unlimited, fiveE, domainKept = !fiveE && slots.Count > 0 && ReservedSlots(w, c, ci, level).Count > 0, keptSpells = slots.Count > 0 ? KeptSpells(w, c, ci, level, available) : new List<int>() });
            }
            // 等级标签的悬浮提示：把这一项的等级拆成「谁给了多少」。
            // 施法/显能等级由引擎的 ClassCasterLevel / ManifesterLevel 决定；武术家显示先攻等级（InitiatorLevel）。
            bool martialClass = manSummary != null;
            int shownLevel = manifest != null ? ForkPsionics.ManifesterLevel(w, c, cl.Class)
                : prcPsi ? PrcPsionics.ManifesterLevel(w, c, cl.Class)
                : prcKnown ? PrcKnownLearning.Level(w, c, cl.Class)
                : martialClass ? PrcManeuvers.InitiatorLevel(w, c, cl.Class)
                : SpellSlots.ClassCasterLevel(w, c, cl.Class);
            List<LevelSource> levelSources;
            int engineLevel = shownLevel;
            List<string> conditional = [];
            if (martialClass)
            {
                int own = CreatureRules.ClassLevel(c, cl.Class);
                levelSources = new List<LevelSource> { new("class", ProgressionRules.ClassName(w, cl.Class), own) };
                // 剑术进阶职业的等级全算，其余等级折半（ToB p39）；总数与 InitiatorLevel 一致
                int martial = own;
                foreach (int pc in PrcManeuvers.BladeMagicPrcClasses)
                    if (CreatureRules.ClassLevel(c, pc) is > 0 and var pl)
                    {
                        levelSources.Add(new LevelSource("class", ProgressionRules.ClassName(w, pc), pl));
                        martial += pl;
                    }
                int half = shownLevel - martial;
                if (half != 0) levelSources.Add(new LevelSource("initiatorHalf", Math.Max(0, c.TotalLevel - martial).ToString(), half));
            }
            else if (manifest != null || prcPsi || prcKnown)
            {
                int own = CreatureRules.ClassLevel(c, cl.Class);
                levelSources = new List<LevelSource> { new("class", ProgressionRules.ClassName(w, cl.Class), own) };
                if (shownLevel != own) levelSources.Add(new LevelSource("psionic", "", shownLevel - own));
            }
            else
            {
                levelSources = CasterLevelSources(w, c, cl.Class, shownLevel);
                // PRC 脚本额外加的、对所有法术都加的那部分：列出来并计入总数（只用于显示）
                var prc = PrcCasterLevel.Always(w, c, cl.Class, shownLevel);
                foreach (var b in prc) levelSources.Add(new LevelSource(b.Kind, b.Name, b.Amount));
                shownLevel += prc.Sum(x => x.Amount);
                conditional = PrcCasterLevel.Conditionals(w, c, cl.Class);
            }
            var conversions = memorizes ? SpellSlots.Conversions(w, c, ci) : [];
            foreach (var x in conversions) used.Add(x.Spell);
            var learn = prcPsi ? PrcPsionicLearning.Offer(w, c, c, cl.Class) : null;
            if (learn is { Count: > 0 }) foreach (var choice in learn.Choices) used.Add(choice.Spell);
            var knownLearn = prcKnown && c.IsPC ? PrcKnownLearning.Offer(w, c, c, cl.Class) : null;
            if (knownLearn is { Count: > 0 }) foreach (var choice in knownLearn.Choices) used.Add(choice.Spell);
            classes.Add(new
            {
                @class = cl.Class,
                prcLearn = learn is { Count: > 0, Choices.Count: > 0 }
                    ? new { count = learn.Count, choices = learn.Choices.Select(p => new { spell = p.Spell, level = p.Level, outside = p.Outside }).ToArray() } : null,
                name = res.TlkString(unchecked((uint)classTable.GetInt(cl.Class, "Name", 0))),
                icon = classTable.Get(cl.Class, "Icon").ToLowerInvariant(),
                level = cl.Level,
                casterLevel = shownLevel,
                engineCasterLevel = engineLevel,
                casterLevelConditional = conditional,
                casterLevelSources = levelSources.Select(x => new { kind = x.Kind, name = x.Name, amount = x.Amount }).ToArray(),
                spellDc = SpellDc(w, c, cl.Class, manifest),
                prcPsi = prcPsi ? PrcPsionics.State(w, c) : null,
                knownControls = prcKnown ? PrcKnownControls.State(w, c, cl.Class, used) : null,
                pseudoDomain = PseudoDomainPanel.State(w, c, cl.Class, used),   // 552: a spontaneous caster's domains
                song = ForkSongCast.Has(w, c, cl.Class),                        // 696 G: "spontaneous" lists what is cast unprepared
                // what is still owed, learnt from the book (no PRC8 window): by group for a truenamer's lexicons
                knownLearn = knownLearn is { Count: > 0, Choices.Count: > 0 } ? new
                {
                    count = knownLearn.Count,
                    groups = knownLearn.PerGroup.Where(g => g.Value > 0).Select(g => new { group = g.Key, count = g.Value }).ToArray(),
                    choices = knownLearn.Choices.Select(p => new { spell = p.Spell, level = p.Level, group = p.Group }).ToArray(),
                } : null,
                pathBonus = prcKnown && PrcKnownLearning.SystemOf(cl.Class) == PrcKnownSystem.Mystery ? PrcKnownLearning.PathBonusesOwed(w, c) : 0,
                // A16 native shadow magic: the path feats one may take now (feat ids), answered by shadow-path-feat; null under PRC8
                pathFeatChoices = prcKnown && cl.Class == ForkShadowcasting.Shadowcaster && ForkShadowPaths.Owed(w, c) > 0 ? ForkShadowPaths.Choices(w, c).ToArray() : null,
                knownKind = prcKnown && PrcKnownLearning.SystemOf(cl.Class) is { } knownSystem ? PrcKnownLearning.Kind(knownSystem) : null,
                slotBonus = SlotBonuses(w, c, cl.Class, manifest),
                ability = manifest is { Ability: >= 0 } psi ? new[] { "STR", "DEX", "CON", "INT", "WIS", "CHA" }[psi.Ability]
                    : prcPsi ? new[] { "STR", "DEX", "CON", "INT", "WIS", "CHA" }[PrcPsionics.Ability(cl.Class)]
                    : PrcCastingAbility.Shown(PrcCastingAbility.Slots(w, cl.Class), PrcCastingAbility.DC(w, cl.Class)),
                psionic = manifest == null ? null : new
                {
                    points = ForkPsionics.PointsLeft(w, c), maxPoints = ForkPsionics.MaxPoints(w, c),
                    augment = c.Locals.Ints.GetValueOrDefault(ForkPsionics.LocalAugment),
                    augment2 = c.Locals.Ints.GetValueOrDefault(ForkPsionics.LocalAugment2),
                },
                memorizes,
                fiveE = w.FiveESpellPrep && memorizes,
                // what it can convert its prepared spells into, and how many of them could go
                spontaneous = conversions.Select(x => new { spell = x.Spell, level = x.Level, ready = x.Uses }).ToArray(),
                spellbook = ProgressionRules.HasSpellbook(w, cl.Class),
                // 临时诊断：PRC 表是否读到、列了多少、专长命中多少
                prcTable = PrcSpellLists.TableName(w, cl.Class),
                prcRows = PrcSpellLists.For(w, cl.Class).Count,
                // 卷宗：cls_spell_archv 里有多少纯奥术条目被挡在目录外（0 以外的值才需要看）
                archvDroppedArcane = cl.Class == ArchvSpellbook.ClassArchivist
                    ? ArchvSpellbook.Statistics(w).DroppedArcane : 0,
                prcKnown = PrcSpellLists.Known(w, c, cl.Class).Count(),
                // 临时诊断：PC 本地变量里是否真的有 PRC 的已学数组
                prcLocals = PrcSpellLists.LocalCount(w, c, cl.Class),
                prcSample = PrcDump(c),
                saveDebug = PrcSpellLists.SaveDebug,
                // 九剑（Tome of Battle）招式：没有法术的武术职业也要能在书里看到、准备、使用。
                // 武术职业没有法术环，所以把招式的「环」当作法术等级喂给客户端，页签/分组/准备页都能直接复用。
                levels = manLevels ?? levels,
                maneuvers = manSummary,
            });
        }
        static string PrcDump(Creature c)
        {
            var ints = string.Join(";", c.Locals.Ints.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value}"));
            var strs = string.Join(";", c.Locals.Strings.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value}"));
            var feats = string.Join(",", c.Feats.OrderBy(x => x));
            var tmpl = string.Join(";", c.Template.GetList("VarTable").Select(v =>
            {
                string n = v.GetString("Name");
                long t = v.GetInt("Type");
                return t == 1 ? $"{n}=i{v.GetInt("Value")}" : t == 3 ? $"{n}=s{v.GetString("Value")}" : $"{n}=t{t}";
            }));
            return "##INTS##" + ints + "##STRS##" + strs + "##FEATS##" + feats + "##TMPL##" + tmpl;
        }

        var formAbilities = EffectSystem.FormAbilities(w, c).Select(s => SpellTable.Exists(w, s) ? s : -1).ToArray();
        foreach (int s in formAbilities) if (s >= 0) used.Add(s);
        var abilities = c.SpellAbilities.Where(a => SpellTable.Exists(w, a.Spell)).GroupBy(a => a.Spell)
            .Select(g => new { spell = g.Key, ready = g.Count(a => a.Ready), total = g.Count() }).ToArray();
        foreach (var ability in abilities) used.Add(ability.spell);
        var schools = res.TwoDA("spellschools");
        string SchoolName(string letter)
        {
            for (int i = 0; i < schools.RowCount; i++)
                if (string.Equals(schools.Get(i, "Letter"), letter, StringComparison.OrdinalIgnoreCase))
                    return schools.GetInt(i, "StringRef", -1) is var s and >= 0 ? res.TlkString(unchecked((uint)s)) : schools.Get(i, "Label");
            return "";
        }
        var featTable = res.TwoDA("feat");
        // The spellthief's stolen spells: a page of their own, cast (and put on the quickbar) through the cast-stolen-spell feat's sub.
        var held = ClassPanels.HeldStolen(w, c);
        foreach (var h in held) used.Add(h.Spell);
        object? stolen = held.Count == 0 ? null : new
        {
            feat = ClassPanels.FeatCastStolen,
            canCast = CreatureRules.HasFeat(w, c, ClassPanels.FeatCastStolen, ignoreUses: true),
            spells = held.Select(h => new { id = h.Id, sub = h.Sub, spell = h.Spell, level = h.Level, casterLevel = h.CasterLevel, sla = h.Sla, left = Math.Max(0, (int)Math.Ceiling(h.End - w.Time)) }).ToArray(),
        };
        // Request 773: a spell with sub-spells is picked as one of them, so the client needs them too.
        foreach (int s in used.ToList())
            foreach (int part in Spells.SpellSlots.SubSpells(w, s)) used.Add(part);
        return new
        {
            classes,
            stolen,
            // Metamagic armed before a cast (Sudden feats, Instant Metamagic): switches above the spells.
            arm = ClassPanels.ArmMetamagic(w, c),
            abilities,
            // Power points whatever the classes (a psionic race has some with no manifesting class); null without any.
            powerPoints = ForkPsionics.MaxPoints(w, c) is var mostPoints and > 0
                ? new { points = ForkPsionics.PointsLeft(w, c), maxPoints = mostPoints, innate = ForkPsionics.InnatePoints(w, c) } : null,
            psionicFocus = PsionicFocus.Has(c),
            // Polymorphed, the original greys out the character's spells on the quickbar (they stay there,
            // with their counts) and refuses them; items and feats stay usable (visual scene polymorphpc).
            polymorphed = c.PolymorphForm != null,
            // The form's SPELL1-3 (-1 for an empty column), for the radial's Cast Spell wedge.
            formAbilities,
            // Metamagic feats the character has, for preparing spells with them.
            metamagic = MetaFeatsOf(w).Where(m => CreatureRules.HasFeat(w, c, m.Feat, ignoreUses: true))
                .Select(m => new { meta = m.Meta, name = m.Name, levels = CreatureRules.MetaMagicCost(w, c, m.Meta), group = MetaGroup(m.Meta), flags = ForkMetaMagic.Base(m.Meta), icon = featTable.Get(m.Feat, "ICON").ToLowerInvariant() }).ToArray(),
            info = used.Select(spell => new
            {
                spell,
                name = Name(spell),
                icon = spells.Get(spell, "IconResRef").ToLowerInvariant(),
                range = spells.Get(spell, "Range"),
                // 招式的 School 列被 PRC 挪用成流派字母，所以招式改用流派中文名
                school = maneuverLevels.TryGetValue(spell, out var mv) ? mv.Discipline : SchoolName(spells.Get(spell, "School")),
                components = spells.Get(spell, "VS").ToUpperInvariant(),
                innate = maneuverLevels.TryGetValue(spell, out var ml) ? ml.Level : spells.GetInt(spell, "Innate", -1),
                metamagic = SpellTable.MetaMagicMask(w, spell),
                // Bit flags from spells.2da TargetType: 1 self, 2 creature, 4 area/ground, 8 item, 16 door, 32 placeable, 64 trigger.
                targetType = Convert.ToInt32(spells.Get(spell, "TargetType") is { Length: > 2 } hex && hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? hex[2..] : "0", 16),
                hostile = SpellTable.Hostile(w, spell),
                subs = Spells.SpellSlots.SubSpells(w, spell),
                master = Spells.SpellSlots.MasterOf(w, spell),
            }).ToArray(),
        };
    }
}
