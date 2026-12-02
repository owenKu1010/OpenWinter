using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Skills;

/// <summary>
/// In-game uses for the 3.5 skills a module adds to skills.2da past the original rows (a fork addition; the original
/// game has none of them). Everything here follows the tabletop rules and is switched off as a whole by the module
/// variable <see cref="ClassicRulesVariable"/>. Skills are found by their skills.2da Label, so a module whose extra
/// rows are something else is left alone.
/// </summary>
public sealed partial class SkillSystem
{
    /// <summary>Module local int: 1 = classic NWN rules (these uses are off); unset = tabletop rules.</summary>
    public const string ClassicRulesVariable = "OW_RULES_CLASSIC";

    public bool PnpRules => _world.Module.Locals.Ints.GetValueOrDefault(ClassicRulesVariable) == 0;

    const int FirstAddedSkill = 39; // rows below are the original's
    const int RangerClass = 7;
    const float TrackRange = 60f, GossipRange = 3f;
    const int WeekDays = 7;

    public const string SkillSurvival = "Survival", SkillGatherInformation = "GatherInformation", SkillEscapeArtist = "EscapeArtist",
        SkillAutohypnosis = "Autohypnosis", SkillProfession = "Profession", SkillUseRope = "UseRope", SkillDisguise = "Disguise";

    /// <summary>The row of an added skill, or -1 when the module doesn't have it or classic rules are on.</summary>
    public int Added(string label)
    {
        if (!PnpRules) return -1;
        var t = _world.Resources.TwoDA("skills");
        for (int i = FirstAddedSkill; i < t.RowCount; i++)
            if (string.Equals(t.Get(i, "Label"), label, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    bool Trained(Creature c, int skill) => skill >= 0 && Ranks(c, skill) > 0;

    /// <summary>The added skills a player uses on purpose, as radial menu entries: (row, on itself, label).</summary>
    public IEnumerable<(int Skill, bool Self, string Label)> AddedActiveSkills()
    {
        foreach (var (label, self) in new[] { (SkillSurvival, true), (SkillEscapeArtist, true), (SkillGatherInformation, false), (SkillUseRope, false), (SkillDisguise, false), (SkillDecipher, false), (SkillForgery, false) })
            if (Added(label) is var row and >= 0) yield return (row, self, label);
    }

    /// <summary>ActionUseSkill on an added skill.</summary>
    public bool UseAdded(Creature c, int skill, GameObject target)
    {
        var use = AddedActiveSkills().FirstOrDefault(s => s.Skill == skill);
        if (use.Label == null || !CanUse(c, skill)) return false;
        return use.Label switch
        {
            SkillSurvival => Track(c, skill),
            SkillEscapeArtist => EscapeBonds(c, skill),
            SkillUseRope => target is Creature bound && BindWithRope(c, bound, skill),
            SkillDisguise => target is Creature model && DisguiseAs(c, model, skill),
            SkillDecipher => target is Item script && Decipher(c, script, skill),
            SkillForgery => target is Item doc && Forge(c, doc, skill),
            _ => target is Creature who && GatherInformation(c, who, skill),
        };
    }

    // ------------------------------------------------------------------ Knowledge: what is that creature?

    /// <summary>Which Knowledge skill identifies a creature of this RACIAL_TYPE_* (Monster Manual / SRD).</summary>
    public static (string Skill, string Type) KnowledgeFor(int race) => race switch
    {
        7 => ("KnowDungeon", "异怪"),
        8 => ("KnowNature", "动物"),
        9 => ("KnowNature", "野兽"),
        10 => ("KnowArcana", "构装体"),
        11 => ("KnowArcana", "龙类"),
        12 or 14 or 15 => ("KnowLocal", "类人生物"),
        13 => ("KnowNature", "怪物类人生物"),
        16 => ("KnowPlanes", "元素生物"),
        17 => ("KnowNature", "精类"),
        18 => ("KnowNature", "巨人"),
        19 => ("KnowArcana", "魔法兽"),
        20 => ("KnowPlanes", "异界生物"),
        23 => ("KnowNature", "变形生物"),
        24 => ("KnowReligion", "不死生物"),
        25 => ("KnowNature", "虫类"),
        29 => ("KnowDungeon", "软泥怪"),
        _ => ("KnowLocal", "类人生物"), // the playable races, the original's and any added rows
    };

    static readonly (int Immunity, string Name)[] KnownImmunities =
    {
        (NwRules.ImmunityMind, "影响心灵"), (NwRules.ImmunityPoison, "毒素"), (NwRules.ImmunityDisease, "疾病"),
        (NwRules.ImmunityFear, "恐惧"), (NwRules.ImmunityParalysis, "麻痹"), (NwRules.ImmunitySleep, "睡眠"),
        (NwRules.ImmunityCriticalHit, "重击"), (NwRules.ImmunitySneakAttack, "偷袭"), (NwRules.ImmunityKnockdown, "击倒"),
        (NwRules.ImmunityDeath, "即死"),
    };

    /// <summary>
    /// What <paramref name="viewer"/> knows about a creature, for the examine window: a trained Knowledge check against
    /// DC 10 + hit dice, one more piece for every 5 points over. There is no retry until the viewer has more ranks, so
    /// the roll is kept in the viewer's local variables (saved with the character).
    /// </summary>
    public string KnowledgeNotes(Creature viewer, Creature target)
    {
        if (viewer == target || target.IsPC || !viewer.HasPlayer) return "";
        var (label, type) = KnowledgeFor(target.Race);
        int skill = Added(label);
        if (!Trained(viewer, skill)) return "";
        string key = $"OW_KNOW_{(target.ResRef.Length > 0 ? target.ResRef : Name(target))}_{Ranks(viewer, skill)}";
        int dc = 10 + target.TotalLevel;
        if (!viewer.Locals.Ints.TryGetValue(key, out int stored))
        {
            var r = Check(viewer, skill, dc);
            stored = r.Total + 1; // 0 would read as unset
            viewer.Locals.Ints[key] = stored;
            viewer.Locals.Touch(key);
        }
        int margin = stored - 1 - dc;
        if (margin < 0) return $"【{SkillName(skill)}】你认不出这个生物。";
        var lines = new List<string> { $"【{SkillName(skill)}】{type}，生命骰 {target.TotalLevel}。" };
        if (margin >= 5)
        {
            var immune = KnownImmunities.Where(i => CreatureRules.IsImmune(_world, target, i.Immunity)).Select(i => i.Name).ToList();
            lines.Add("免疫：" + (immune.Count > 0 ? string.Join("、", immune) : "没有特别的免疫") + "。");
        }
        if (margin >= 10)
            lines.Add($"豁免：强韧 {CreatureRules.SavingThrow(_world, target, NwRules.SaveFort):+0;-0}，反射 {CreatureRules.SavingThrow(_world, target, NwRules.SaveReflex):+0;-0}，意志 {CreatureRules.SavingThrow(_world, target, NwRules.SaveWill):+0;-0}。");
        if (margin >= 15)
            lines.Add($"防御等级 {CreatureRules.ArmorClass(_world, target).Total}，生命值上限 {CreatureRules.MaxHitPoints(_world, target)}。");
        return string.Join("\n", lines);
    }

    // ------------------------------------------------------------------ Autohypnosis

    /// <summary>
    /// Resist fear: after a failed save against a fear effect, a trained Autohypnosis check at the same DC shrugs it
    /// off. (The book gives the check on the next round; here it follows the save at once.)
    /// </summary>
    public bool ResistFear(Creature c, int dc)
    {
        int skill = Added(SkillAutohypnosis);
        return Trained(c, skill) && Check(c, skill, dc).Success;
    }

    /// <summary>
    /// Tolerate poison: an Autohypnosis check may be rolled instead of the Fortitude save against a poison's secondary
    /// damage. Returns null when the creature would not (untrained, or the save is the better roll).
    /// </summary>
    public bool? ToleratePoison(Creature c, int dc)
    {
        int skill = Added(SkillAutohypnosis);
        if (!Trained(c, skill) || Bonus(c, skill) <= CreatureRules.SavingThrow(_world, c, NwRules.SaveFort, NwRules.SaveTypePoison)) return null;
        return Check(c, skill, dc).Success;
    }

    // ------------------------------------------------------------------ Escape Artist

    /// <summary>Slips out of an entanglement: DC 20, or 25 for the Web spell's strands.</summary>
    bool EscapeBonds(Creature c, int skill)
    {
        // A grapple: the holder lets go; the held creature rolls its Escape Artist against the holder's grapple check.
        var grapple = _world.System<GrappleSystem>();
        if (grapple.IsHolding(c)) { grapple.Release(c); return true; }
        if (grapple.HolderOf(c) != null) return grapple.TryEscape(c, Bonus(c, skill));
        var held = c.Effects.Where(e => e.Type == NwRules.EffectEntangle).ToList();
        if (held.Count == 0 && NetWeapon.IsNetted(c)) return NetWeapon.TryFree(_world, c, Bonus(c, skill));
        if (held.Count == 0) { Tell(c, "You are not held by anything."); return false; }
        var spells = _world.Resources.TwoDA("spells");
        bool web = held.Any(e => e.SpellId >= 0 && e.SpellId < spells.RowCount && spells.Get(e.SpellId, "Label").Equals("Web", StringComparison.OrdinalIgnoreCase));
        // Rope: the DC is 10 + the binder's Use Rope check.
        int dc = held.Where(e => e.Tag is RopeTag or NetWeapon.Tag).Select(e => e.Ints.Length > 0 ? e.Ints[0] : 0).DefaultIfEmpty(0).Max();
        if (dc <= 0) dc = web ? 25 : 20;
        if (!Check(c, skill, dc).Success) return false;
        _world.System<EffectSystem>().RemoveWhere(c, e => e.Type == NwRules.EffectEntangle);
        Tell(c, "You break free of your bonds.");
        return true;
    }

    /// <summary>
    /// Takes the look of another humanoid of about the same size, or takes the disguise off (the skill used on oneself, or on the one
    /// being copied). The Disguise check is kept (OW_DISG_CHECK) as the number others' Spot checks have to beat.
    /// </summary>
    bool DisguiseAs(Creature c, Creature model, int skill)
    {
        if (model == c || (Disguise.IsDisguised(c) && c.Locals.Ints.GetValueOrDefault(Disguise.ModelLocal) == (int)model.Id))
        {
            if (!Disguise.IsDisguised(c)) { Tell(c, "You are not disguised."); return false; }
            Disguise.Remove(_world, c);
            Tell(c, "You drop your disguise.");
            return true;
        }
        if (!Disguise.CanImitate(_world, c, model, out var why)) { Tell(c, why); return false; }
        var roll = Check(c, skill, 0, feedback: false);
        Disguise.Put(_world, c, model, roll.Total);
        Tell(c, $"你扮成了 {Name(model)} 的样子（易容检定 {roll.Total}）。");
        return true;
    }

    public const string RopeTag = "OW_ROPE";

    /// <summary>
    /// Ties up a creature that is helpless or that the user holds in a grapple: no check to bind it, but the knots hold against
    /// Escape Artist at DC 10 + the Use Rope check (tabletop: the result of the check sets the DC).
    /// </summary>
    bool BindWithRope(Creature c, Creature target, int skill)
    {
        var grapple = _world.System<GrappleSystem>();
        if (target == c || target.IsDead) return false;
        bool held = grapple.HolderOf(target) == c;
        if (!held && !Combat.CombatVision.Helpless(target)) { Tell(c, "Your target is neither held by you nor helpless, so it cannot be bound."); return false; }
        if (target.Effects.Any(e => e.Tag == RopeTag)) { Tell(c, "Your target is already bound."); return false; }
        var roll = Check(c, skill, 0, feedback: false);
        int dc = 10 + roll.Total;
        _world.System<EffectSystem>().Apply(new Scripting.Effect { Type = NwRules.EffectEntangle, Tag = RopeTag, Creator = c.Id, Ints = new[] { dc } },
            Scripting.EffectConstants.Of(_world).Permanent, target, 0);
        if (held) grapple.Release(c);
        Tell(c, $"你把对方绑住了（挣脱难度 {dc}）。");
        return true;
    }

    // ------------------------------------------------------------------ Survival: tracking

    /// <summary>The Track feat: rangers get it at 1st level (the original game has no such feat to look for).</summary>
    static bool HasTrack(Creature c) => c.Classes.Any(x => x.Class == RangerClass && x.Level > 0);

    /// <summary>
    /// Follows the tracks of creatures nearby. The ground sets the DC (soft natural ground 15, hard floors 20), one less
    /// for every three creatures of a kind; a creature with Scent needs DC 10 anywhere; without Track only DC 10 or lower can be followed. A failed search can't be
    /// repeated for an hour outdoors, ten minutes indoors.
    /// </summary>
    bool Track(Creature c, int skill)
    {
        if (c.Area is not { } area) return false;
        const string retry = "OW_TRACK_AGAIN";
        long now = _world.Clock.TotalMs;
        // Kept as game seconds; an int holds the original calendar's seconds for any module year.
        int nowSeconds = unchecked((int)(now / 1000));
        string key = $"{retry}_{area.ResRef}";
        if (c.Locals.Ints.TryGetValue(key, out int until) && nowSeconds < until) { Tell(c, "You searched this area just now; try again later."); return false; }
        // Scent (Monster Manual): follows tracks by smell on any ground, DC 10, without the Track feat, by Wisdom if that is better.
        bool scent = Combat.ForkClassRules.HasScent(_world, c);
        int ground = scent ? 10 : area.IsNatural ? 15 : 20;
        var groups = area.Objects.OfType<Creature>()
            .Where(o => o != c && !o.IsDead && o.Master != c.Id && !o.IsPC && Distance2D(o, c) <= TrackRange)
            .GroupBy(o => Name(o))
            .Select(g => (Name: g.Key, Count: g.Count(), Nearest: g.MinBy(o => Distance2D(o, c))!))
            .OrderBy(g => Distance2D(g.Nearest, c)).ToList();
        if (groups.Count == 0) { Tell(c, "No tracks are found nearby."); return true; }
        int byWisdom = scent ? Math.Max(0, CreatureRules.AbilityModifier(_world, c, NwRules.AbilityWis) - Bonus(c, skill)) : 0;
        var roll = Check(c, skill, ground, byWisdom);
        bool tracker = scent || HasTrack(c);
        var found = groups.Where(g => TrackDc(ground, g.Count, g.Nearest.Size, scent, PoorLight(area)) is var dc && (tracker || dc <= 10) && roll.Total >= dc).Take(5).ToList();
        if (found.Count == 0)
        {
            int wait = (int)((area.IsInterior ? _world.Clock.HourMs / 6 : _world.Clock.HourMs) / 1000);
            c.Locals.Ints[key] = nowSeconds + wait;
            c.Locals.Touch(key);
            Tell(c, tracker ? "You fail to make out the tracks." : "The ground is too hard: without the Track feat (ranger) only obvious tracks can be followed.");
            return false;
        }
        foreach (var g in found)
        {
            float far = Distance2D(g.Nearest, c);
            Tell(c, $"踪迹：{g.Name}{(g.Count > 1 ? $" ×{g.Count}" : "")}，{Compass(g.Nearest.Position - c.Position)}方约 {Math.Max(5, (int)MathF.Round(far / 5) * 5)} 米。");
        }
        return true;
    }

    /// <summary>
    /// The DC to follow a group's tracks (Player's Handbook, Survival): the ground's, one less for every three creatures, and by size
    /// (tiny +2, small +1, large -1, huge -2); outdoors at night +3 (moonlight; the game has no moonless nights) when it is seen, not smelled.
    /// </summary>
    public static int TrackDc(int ground, int count, int size, bool scent, bool poorLight) =>
        ground - count / 3 + (size switch { SkillIds.SizeTiny => 2, SkillIds.SizeSmall => 1, SkillIds.SizeLarge => -1, >= SkillIds.SizeHuge => -2, _ => 0 })
        + (poorLight && !scent ? 3 : 0);

    bool PoorLight(OpenWinter.Game.Areas.Area area) => !area.IsInterior && _world.Clock.IsNight;

    /// <summary>The eight-point direction of an offset (+X is east, +Y north).</summary>
    public static string Compass(System.Numerics.Vector3 d)
    {
        string[] names = { "东", "东北", "北", "西北", "西", "西南", "南", "东南" };
        int i = (int)MathF.Round(MathF.Atan2(d.Y, d.X) / (MathF.PI / 4));
        return names[(i + 8) % 8];
    }

    // ------------------------------------------------------------------ Gather Information

    /// <summary>
    /// Asking around: a few gold pieces for drinks and a check against DC 10 to hear who is about, DC 15 to learn the
    /// layout of the area (the map is revealed). Once a day for each area.
    /// </summary>
    bool GatherInformation(Creature c, Creature who, int skill)
    {
        if (c.Area is not { } area || who == c) return false;
        if (who.IsPC || who.IsDead || _world.Factions.IsEnemyOf(who, c) || InCombat(c) || InCombat(who)
            || who.Race is SkillIds.RaceAnimal or SkillIds.RaceBeast or 10 or 25 or 29)
        {
            Tell(c, "That one has no news for you.");
            return false;
        }
        string key = $"OW_GOSSIP_{area.ResRef}";
        int today = unchecked((int)_world.Clock.DayNumber);
        if (c.Locals.Ints.GetValueOrDefault(key) == today) { Tell(c, "You have already heard everything there is to hear here today."); return false; }
        int price = Dice(4);
        if (c.Gold < price) { Tell(c, "You do not have enough coin even to buy someone a drink."); return false; }
        _world.Inventory.AddGold(c, -price);
        c.Locals.Ints[key] = today;
        c.Locals.Touch(key);
        var r = Check(c, skill, 10, versus: who);
        Tell(c, $"你花了 {price} 金币打听消息。");
        if (!r.Success) { Tell(c, "You hear nothing useful."); return false; }
        var names = area.Objects.OfType<Creature>()
            .Where(o => o != c && o != who && !o.IsPC && !o.IsDead && o.Master == GameObject.InvalidId && !_world.Factions.IsEnemyOf(o, c) && o.Race < 7)
            .Select(Name).Where(n => n.Length > 0).Distinct().Take(5).ToList();
        Tell(c, names.Count > 0 ? "听说附近有这些人：" + string.Join("、", names) + "。" : "听说这一带没什么特别的人物。");
        if (r.Total >= 15)
        {
            Scripting.Functions.AreaFunctions.RevealArea(_world, area, c);
            Tell(c, "You learn the roads around here; the map is filled in.");
        }
        return true;
    }

    // ------------------------------------------------------------------ Profession

    /// <summary>
    /// A week's wage: half the Profession check in gold. Paid when a trained character finishes resting and at least
    /// seven game days have passed since the last pay; weeks don't pile up. The first rest only starts the count.
    /// </summary>
    public int PayWage(Creature c)
    {
        int skill = Added(SkillProfession);
        if (!c.IsPC || !Trained(c, skill)) return 0;
        const string key = "OW_WAGE_DAY";
        int today = unchecked((int)_world.Clock.DayNumber);
        bool started = c.Locals.Ints.TryGetValue(key, out int since) && since != 0;
        if (started && today - since < WeekDays) return 0;
        c.Locals.Ints[key] = today;
        c.Locals.Touch(key);
        if (!started) return 0;
        int roll = Dice(20);
        int gold = Math.Max(0, (roll + Bonus(c, skill)) / 2);
        _world.Inventory.AddGold(c, gold);
        Tell(c, $"{SkillName(skill)}：这一周的工钱是 {gold} 金币。");
        return gold;
    }
}
