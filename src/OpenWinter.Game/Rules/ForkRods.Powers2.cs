using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 397, third batch (3.5 DMG p.233-239), tabletop rules only. A row's optional Base column is the base item the rod is made on
/// (<see cref="RodMaking.Finish"/>; empty: the blank rod, base 44, which can't be held): the rods that are maces are light or heavy maces.
/// <list type="bullet">
/// <item>Absorption: a spell or spell-like ability aimed at the bearer alone (not at a place, not her own) is drawn into the rod and does
/// nothing; the rod keeps its levels (item ints OW_ROD_STORED now, OW_ROD_ABSORBED ever, at most 50; a spell of more levels than the rod
/// can still take gets through). Used, the rod's energy pays for the next spell of a slot (within a minute): the slot isn't spent and the
/// stored levels go down by the spell's level, when there are enough. Not as the book: the rod counts as in hand when carried (a blank rod
/// can't be held).</item>
/// <item>Alertness (a +1 light mace): +1 insight to initiative while wielded; used, the holder chooses one of the spells the book lists that
/// the game has (detect evil / good / chaos / law, detect magic, discern lies, light, see invisibility, looked up by label), cast on her at
/// caster level 11, or plants the rod (<see cref="Plant"/>: the warning of those who mean her harm with Prayer, and Animate Objects, once a day each).</item>
/// <item>Flailing: used, the holder chooses its form (rod, or a +3 dire flail: a dire mace, the game's double weapon of the same dice) or
/// its protection (+4 deflection to AC and +4 resistance on saves for 10 minutes, once a day).</item>
/// <item>Lordly Might (a +1 light mace): hold person on a touch (Will DC 14; the Hold Person spell at caster level 19), fear on the enemies
/// within 10 feet (Will DC 16: panicked 19 rounds; not done: shaken on a save), a draining touch (2d4, Will DC 17 half, the wielder healed as
/// much), each once a day; and its forms: light mace, +1 flaming longsword, +4 battleaxe, +3 shortspear. Not done: the climbing pole, the
/// ram and the compass (the game has no climbing or digging).</item>
/// </list>
/// </summary>
public static partial class ForkRods
{
    public const string EffectAbsorb = "absorb", EffectAlert = "alert", EffectFlail = "flail", EffectLordly = "lordly";
    public const string StoredLocal = "OW_ROD_STORED", AbsorbedLocal = "OW_ROD_ABSORBED", ReleaseLocal = "OW_ROD_RELEASE", FormLocal = "OW_ROD_FORM";
    public const int AbsorbMax = 50;
    public const float AlarmRange = 36.6f, FearRange = 3.05f, PrayerRange = 6.1f, AnimateReach = 1.5f;
    public const int PlantWarning = -2, PlantAnimate = -3;
    const int BaseRod = 44, DireMace = 32, Longsword = 1, Battleaxe = 2, Shortspear = 58;
    static readonly string[] AlertSpells = ["Detect_Evil", "Detect_Good", "Detect_Chaos", "Detect_Law", "DetectMagic", "Discern_Lies", "Light", "See_Invisibility"];

    /// <summary>The row's Base column (-1: none).</summary>
    public static int BaseOf(World w, int row) => w.Resources.TwoDA(Table).GetInt(row, "Base", -1);

    static int RowEffect(World w, Item item, out string effect)
    {
        effect = "";
        int row = RowOf(item);
        var t = w.Resources.TwoDA(Table);
        if (row < 0 || row >= t.RowCount) return -1;
        effect = t.Get(row, "Effect");
        return row;
    }

    /// <summary>The third batch's uses; null for another rod.</summary>
    static bool? Power2(World w, Creature holder, Item rod, string effect, GameObject? target) => effect switch
    {
        EffectAbsorb => Release(w, holder, rod),
        EffectAlert => Ask(w, holder, "Rod of Alertness", AlertOptions(w).Select(o => o.Text).ToList(), i => Alert(w, holder, rod, i)),
        EffectFlail => Ask(w, holder, "Rod of Flailing", FlailOptions, i => Flail(w, holder, rod, i)),
        EffectLordly => Ask(w, holder, "Rod of Lordly Might", LordlyOptions, i => Lordly(w, holder, rod, i, target)),
        _ => null,
    };

    static bool Ask(World w, Creature holder, string title, List<string> options, Action<int> then) => w.Output != null && ForkPrompt.Choose(w, holder, title, options, then);

    // ------------------------------------------------------------------ absorption

    static Item? AbsorbingRod(World w, Creature c) =>
        w.Inventory.AllItems(c).FirstOrDefault(i => !i.IsDestroyed && RowEffect(w, i, out var e) >= 0 && e == EffectAbsorb);

    /// <summary>
    /// A spell lands (before turning): when it is aimed at a bearer of a Rod of Absorption alone and the rod can still take its levels, the rod
    /// draws it in and the spell does nothing. True when it was absorbed.
    /// </summary>
    public static bool Absorb(World w, GameObject caster, SpellCastInfo info)
    {
        if (ForkMetaMagic.Classic(w) || info.Target == GameObject.InvalidId || info.Target == caster.Id || w.Get(info.Target) is not Creature bearer) return false;
        if (AbsorbingRod(w, bearer) is not { } rod) return false;
        var table = SpellTable.Table(w);
        if (table.Get(info.SpellId, "Range").Trim().ToUpperInvariant() is "P" or "") return false;
        string raw = table.Get(info.SpellId, "TargetType").Trim();
        bool hex = raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        int.TryParse(hex ? raw[2..] : raw, hex ? System.Globalization.NumberStyles.HexNumber : System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int bits);
        if ((bits & 0x04) != 0) return false;   // aimed at a place: an area
        int level = Math.Max(0, info.SpellLevel >= 0 ? info.SpellLevel : SpellTable.Innate(w, info.SpellId));
        int ever = rod.Locals.Ints.GetValueOrDefault(AbsorbedLocal);
        if (ever + level > AbsorbMax) return false;
        rod.Locals.Ints[AbsorbedLocal] = ever + level;
        rod.Locals.Ints[StoredLocal] = rod.Locals.Ints.GetValueOrDefault(StoredLocal) + level;
        rod.Locals.Touch(AbsorbedLocal); rod.Locals.Touch(StoredLocal);
        w.Output?.SendMessage(bearer, $"The rod absorbs a spell of level {level}: {rod.Locals.Ints[StoredLocal]} levels stored, {AbsorbMax - ever - level} more it can take.");
        return true;
    }

    static bool Release(World w, Creature c, Item rod)
    {
        int stored = rod.Locals.Ints.GetValueOrDefault(StoredLocal);
        w.Output?.SendMessage(c, $"The rod holds {stored} spell levels and can still absorb {AbsorbMax - rod.Locals.Ints.GetValueOrDefault(AbsorbedLocal)}.");
        if (stored <= 0) return false;
        c.Locals.Ints[ReleaseLocal] = (int)w.Time + Window;
        c.Locals.Touch(ReleaseLocal);
        w.Output?.SendMessage(c, "Your next spell draws on the rod's energy.");
        return true;
    }

    /// <summary>
    /// A spell of a slot is being paid for: when the caster used a Rod of Absorption within the minute and it holds enough levels, the rod
    /// pays (its stored levels go down by <paramref name="level"/>) and the slot is kept. True when the rod paid.
    /// </summary>
    public static bool PayFromRod(World w, Creature c, SlotKind kind, int level)
    {
        if (kind is SlotKind.Ability or SlotKind.Power || !c.Locals.Ints.TryGetValue(ReleaseLocal, out int until)) return false;
        c.Locals.Ints.Remove(ReleaseLocal); c.Locals.Touch(ReleaseLocal);
        if (until < (int)w.Time || AbsorbingRod(w, c) is not { } rod) return false;
        int stored = rod.Locals.Ints.GetValueOrDefault(StoredLocal);
        if (stored < Math.Max(0, level)) { w.Output?.SendMessage(c, "The rod holds too little energy for that spell."); return false; }
        rod.Locals.Ints[StoredLocal] = stored - Math.Max(0, level);
        rod.Locals.Touch(StoredLocal);
        return true;
    }

    // ------------------------------------------------------------------ alertness

    /// <summary>+1 insight on initiative for a Rod of Alertness in hand.</summary>
    public static int Initiative(World w, Creature c)
    {
        if (ForkMetaMagic.Classic(w)) return 0;
        foreach (int slot in new[] { EquipSlot.RightHand, EquipSlot.LeftHand })
            if (c.Equipment.GetValueOrDefault(slot) is { } held && RowEffect(w, held, out var e) >= 0 && e == EffectAlert) return 1;
        return 0;
    }

    public static List<(string Text, int Spell)> AlertOptions(World w)
    {
        var list = new List<(string, int)>();
        var t = SpellTable.Table(w);
        foreach (var label in AlertSpells)
            for (int r = 0; r < t.RowCount; r++)
                if (t.Get(r, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) { list.Add((label.Replace('_', ' ').Replace("DetectMagic", "Detect Magic"), r)); break; }
        list.Add(("Plant the rod: it warns of those who mean you harm", PlantWarning));
        list.Add(("Plant the rod: animate objects", PlantAnimate));
        return list;
    }

    public static bool Alert(World w, Creature c, Item rod, int choice)
    {
        var options = AlertOptions(w);
        if (rod.IsDestroyed || choice < 0 || choice >= options.Count) return false;
        if (options[choice].Spell < 0) return Plant(w, c, rod, options[choice].Spell);
        w.System<SpellSystem>().RunImpact(c, new SpellCastInfo { SpellId = options[choice].Spell, CasterLevel = 11, Target = c.Id, TargetLocation = c.Location, SpellLevel = SpellTable.Innate(w, options[choice].Spell), CastItem = rod.Id });
        return true;
    }

    /// <summary>
    /// The rod's head is pushed into the ground (a standard action). Warning (once a day): the rod lies on the ground ten minutes
    /// (<see cref="ForkRodAlert"/>) feeling those within 120 feet who mean the holder harm; at once the creatures friendly to her within 20 feet are
    /// blessed as by Prayer (caster level 11) and told where those hostile within 120 feet are (notify "rod-detect" kind "alert"). Animate objects (once a day):
    /// the spell at caster level 11 where the rod stands (eleven small objects for eleven rounds).
    /// </summary>
    public static bool Plant(World w, Creature c, Item rod, int mode)
    {
        if (c.Area is not { } area || !Once(w, c, rod, mode == PlantWarning ? "plant" : "animate")) return false;
        var spot = c.Position + new Vector3(MathF.Cos(c.Facing * MathF.PI / 180), MathF.Sin(c.Facing * MathF.PI / 180), 0) * AnimateReach;
        var at = new Location(area.Id, spot, c.Facing);
        if (!w.Inventory.Drop(rod, at, c)) return false;
        if (mode == PlantAnimate)
        {
            int spell = Math.Max(SpellNamed(w, "Animate_Objects"), SpellNamed(w, "AnimateObjects"));
            if (spell < 0) { w.Output?.SendMessage(c, "The rod stirs nothing."); return true; }
            w.System<SpellSystem>().RunImpact(c, new SpellCastInfo { SpellId = spell, CasterLevel = 11, Target = GameObject.InvalidId, TargetLocation = new Location(area.Id, rod.Position, c.Facing), SpellLevel = SpellTable.Innate(w, spell), CastItem = rod.Id });
            return true;
        }
        rod.Locals.Ints[ForkRodAlert.UntilLocal] = (int)w.Time + ForkRodAlert.Minutes * 60;
        rod.Locals.Ints[HolderLocal] = (int)c.Id;
        rod.Locals.Touch(ForkRodAlert.UntilLocal); rod.Locals.Touch(HolderLocal);
        w.System<ForkRodAlert>().Watch(rod);
        if (SpellNamed(w, "Prayer") is >= 0 and var prayer)
            w.System<SpellSystem>().RunImpact(c, new SpellCastInfo { SpellId = prayer, CasterLevel = 11, Target = c.Id, TargetLocation = c.Location, SpellLevel = SpellTable.Innate(w, prayer), CastItem = rod.Id });
        var hostile = ForkRodAlert.Hostiles(w, c, rod.Position, AlarmRange);
        var list = hostile.Select(o => { var d = o.Position - rod.Position; return new { id = o.Id, bearing = (int)Math.Round((Math.Atan2(d.X, d.Y) * 180 / Math.PI + 360) % 360), distance = Math.Round(Vector3.Distance(o.Position, rod.Position), 1) }; }).ToList();
        foreach (var friend in area.Objects.OfType<Creature>().Where(o => !o.IsDead && !o.IsDestroyed && o.HasPlayer && Vector3.Distance(o.Position, rod.Position) <= PrayerRange && (o == c || !w.Factions.IsEnemyOf(o, c) && !w.Factions.IsEnemyOf(c, o))))
        {
            w.Output?.Notify("rod-detect", friend, new { kind = "alert", count = list.Count, nearest = list.FirstOrDefault(), list }, friend);
            w.Output?.SendMessage(friend, list.Count == 0 ? "The rod is planted: no enemies are near." : $"The rod is planted: {list.Count} not friendly within 120 feet.");
        }
        return true;
    }

    // ------------------------------------------------------------------ forms

    /// <summary>The rod takes a form: its base item and its row's properties, the enhancement the form's (0: the row's own), and extra properties.</summary>
    static void Shape(World w, Creature holder, Item rod, int form, int baseItem, int enhancement, params ItemProperty[] extra)
    {
        int row = RowOf(rod);
        var t = w.Resources.TwoDA(Table);
        if (baseItem == BaseRod && holder.Equipment.ContainsValue(rod)) w.Inventory.Unequip(holder, rod, force: true);
        rod.BaseItem = baseItem;
        rod.Properties.RemoveAll(p => p.OnItem);
        foreach (var text in t.Get(row, "Props").Split(';', StringSplitOptions.RemoveEmptyEntries))
            if (ItemEnchanting.Parse(text, t.GetInt(row, "CasterLevel", 9)) is { } p && !(enhancement > 0 && p.Type == 6)) rod.Properties.Add(p);
        if (enhancement > 0) rod.Properties.Add(new ItemProperty { Type = 6, SubType = 0, CostTable = 2, CostTableValue = enhancement, Param1 = 0, Param1Value = 0, OnItem = true });
        rod.Properties.AddRange(extra);
        rod.Locals.Ints[FormLocal] = form;
        rod.Locals.Touch(FormLocal);
        rod.Reprice();
        w.MarkChanged(rod);
        if (holder.Equipment.ContainsValue(rod)) w.MarkChanged(holder);
    }

    static bool Once(World w, Creature c, Item rod, string power)
    {
        if (Spent(w, rod, power)) { w.Output?.SendMessage(c, "That power of the rod is spent for now."); return false; }
        Spend(w, rod, power);
        return true;
    }

    // ------------------------------------------------------------------ flailing

    public static readonly List<string> FlailOptions = ["Rod form", "Dire flail form", "Protection: +4 to armour class and saves"];

    public static bool Flail(World w, Creature c, Item rod, int choice)
    {
        if (rod.IsDestroyed) return false;
        switch (choice)
        {
            case 0: Shape(w, c, rod, 0, BaseRod, 0); return true;
            case 1: Shape(w, c, rod, 1, DireMace, 3); return true;
            case 2:
                if (!Once(w, c, rod, "guard")) return false;
                var k = EffectConstants.Of(w);
                var ac = new Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], SubType = k.Magical, Creator = c.Id, SpellId = -1 };
                ac.Ints[0] = 4; ac.Ints[1] = k["AC_DEFLECTION_BONUS"]; ac.Ints[2] = k["AC_VS_DAMAGE_TYPE_ALL"];
                var saves = new Effect { Type = k["EFFECT_TYPE_SAVING_THROW_INCREASE"], SubType = k.Magical, Creator = c.Id, SpellId = -1 };
                saves.Ints[0] = NwRules.SaveAll; saves.Ints[1] = 4; saves.Ints[2] = NwRules.SaveTypeAll;
                w.System<EffectSystem>().Apply(ac, k.Temporary, c, 600f);
                w.System<EffectSystem>().Apply(saves, k.Temporary, c, 600f);
                return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ lordly might

    public static readonly List<string> LordlyOptions = ["Hold person (touch)", "Fear", "Drain (touch)", "Mace form", "Flaming longsword form", "Battleaxe form", "Spear form"];

    public static bool Lordly(World w, Creature c, Item rod, int choice, GameObject? target)
    {
        if (rod.IsDestroyed) return false;
        var combat = w.System<CombatSystem>();
        var k = EffectConstants.Of(w);
        switch (choice)
        {
            case 0:
            {
                if (target is not Creature held || held == c) { w.Output?.SendMessage(c, "Touch a creature."); return false; }
                if (!Once(w, c, rod, "hold")) return false;
                if (combat.TouchAttack(c, held, ranged: false, feedback: true) == 0) return true;
                int hold = SpellNamed(w, "Hold_Person");
                if (hold >= 0) w.System<SpellSystem>().RunImpact(c, new SpellCastInfo { SpellId = hold, CasterLevel = 19, SaveDC = 14, Target = held.Id, TargetLocation = held.Location, SpellLevel = 3, CastItem = rod.Id });
                return true;
            }
            case 1:
                if (!Once(w, c, rod, "fear")) return false;
                foreach (var foe in (c.Area?.Objects.OfType<Creature>() ?? []).Where(o => o != c && !o.IsDead && Vector3.Distance(o.Position, c.Position) <= FearRange && w.Factions.IsEnemyOf(o, c)).ToList())
                    if (combat.SavingThrow(foe, NwRules.SaveWill, 16, NwRules.SaveTypeFear, c) == 0)
                        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_FRIGHTENED"], SubType = k.Magical, Creator = c.Id, SpellId = -1 }, k.Temporary, foe, 19 * 6f);
                return true;
            case 2:
            {
                if (target is not Creature victim || victim == c) { w.Output?.SendMessage(c, "Touch a creature."); return false; }
                if (!Once(w, c, rod, "drain")) return false;
                if (combat.TouchAttack(c, victim, ranged: false, feedback: true) == 0) return true;
                int amount = combat.Dice.Roll(2, 4);
                if (combat.SavingThrow(victim, NwRules.SaveWill, 17, NwRules.SaveTypeAll, c) != 0) amount /= 2;
                int dealt = HitPoints.Damage(w, victim, c.Id, amount, CombatK.DamageMagical);
                if (dealt > 0) HitPoints.Heal(w, c, dealt);
                return true;
            }
            case 3: Shape(w, c, rod, 0, BaseOf(w, RowOf(rod)) is >= 0 and var mace ? mace : 9, 0); return true;
            case 4: Shape(w, c, rod, 4, Longsword, 1, new ItemProperty { Type = 16, SubType = 10, CostTable = 4, CostTableValue = 7, Param1 = 0, Param1Value = 0, OnItem = true }); return true;
            case 5: Shape(w, c, rod, 5, Battleaxe, 4); return true;
            case 6: Shape(w, c, rod, 6, Shortspear, 3); return true;
        }
        return false;
    }

    static int SpellNamed(World w, string label)
    {
        var t = SpellTable.Table(w);
        for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }
}
