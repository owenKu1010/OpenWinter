using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>One row of fork_shiftprofile.2da: what a creature gains, keeps and loses when it changes shape this way.</summary>
public sealed record ShiftProfile(string Label, int Row, bool ReplaceAbilities, string Gear, bool Natural, bool NatAC, bool Move,
    int SpeedCap, int FlyCap, bool ExQualities, bool NoSpeech, int Heal, bool Stays, int SkillId, int SkillBonus,
    bool ExAttacks, bool SuSp, bool Feats, bool Object = false);

/// <summary>What a shape change (<see cref="ForkShift"/>) put on a creature beyond what a polymorph does, and what it had before.</summary>
public sealed class ShiftState
{
    public string Profile = "", Form = "";
    /// <summary>The blueprint's racial type, whose adjustments go with its scores.</summary>
    public int FormRace;
    /// <summary>The shape is a thing (fork_shiftprofile Object, request 706): it neither moves nor attacks.</summary>
    public bool Object;
    /// <summary>The equipment stayed on (and may be changed).</summary>
    public bool GearKept;
    /// <summary>No speech and no hands fit for gestures (Natural Spell makes up for both).</summary>
    public bool NoSpeech;
    public ShiftLook Before = null!;
    /// <summary>The form's abilities and feats the creature has while changed (request 660).</summary>
    public readonly List<SpellAbility> Abilities = new();
    public readonly List<int> Feats = new();

    internal void Give(Creature c)
    {
        c.SpellAbilities.AddRange(Abilities);
        c.Feats.AddRange(Feats);
    }

    internal void TakeBack(Creature c)
    {
        foreach (var ability in Abilities) c.SpellAbilities.Remove(ability);
        foreach (var feat in Feats) c.Feats.Remove(feat);
    }
}

/// <summary>The parts of a creature a polymorph does not save and a shape change does.</summary>
public sealed record ShiftLook(ushort[] BodyParts, byte[] Colors, int Tail, int Wings, byte Gender, byte Phenotype,
    int RateIndex, float Walk, float Run, Dictionary<string, int?> Locals, Dictionary<string, string?> Texts)
{
    public static ShiftLook Of(Creature c, IEnumerable<string> locals, IEnumerable<string> texts) => new((ushort[])c.BodyParts.Clone(), (byte[])c.Colors.Clone(),
        c.Tail, c.Wings, c.Gender, c.Phenotype, c.MovementRateIndex, c.WalkRate, c.RunRate,
        locals.ToDictionary(n => n, n => c.Locals.Ints.TryGetValue(n, out int v) ? v : (int?)null),
        texts.ToDictionary(n => n, n => c.Locals.Strings.GetValueOrDefault(n)));

    public void PutOn(Creature c)
    {
        c.BodyParts = (ushort[])BodyParts.Clone();
        c.Colors = (byte[])Colors.Clone();
        c.Tail = Tail; c.Wings = Wings; c.Gender = Gender; c.Phenotype = Phenotype;
        c.MovementRateIndex = RateIndex; c.WalkRate = Walk; c.RunRate = Run;
        foreach (var (name, value) in Locals)
        {
            if (value is { } v) c.Locals.Ints[name] = v; else c.Locals.Ints.Remove(name);
            c.Locals.Touch(name);
        }
        foreach (var (name, value) in Texts)
        {
            if (value != null) c.Locals.Strings[name] = value; else c.Locals.Strings.Remove(name);
            c.Locals.Touch(name);
        }
    }
}

/// <summary>
/// Request 657: a creature takes the shape of a creature blueprint by the rules of a fork_shiftprofile.2da row (wild shape,
/// change shape, Alter Self ...; PHB p.37, MM "alternate form", Rules Compendium "changing forms"). It is an EffectPolymorph
/// like <see cref="ForkPolymorphAs"/>'s (cancel, death, rest, duration; saves keep the creature's own form), whose state says
/// what differs: the whole look (body parts, wings, tail, gender, colours), the form's movement, natural weapons and armour,
/// Strength, Dexterity and Constitution or the creature's own, gear melded or kept, the casting it can still do. The racial
/// type, hit points (not moved by the form's Constitution), feats and spellbook stay the creature's. Only with the new
/// version of the system <see cref="System"/> under the tabletop rules.
/// </summary>
public static class ForkShift
{
    public const string System = "SHAPECHANGE", Table = "fork_shiftprofile", Mark = "OW_SHIFT|", Event = "OW_ON_SHIFT", Tag = "OW_SHIFT";
    public const int Done = 0, Classic = 1, NoSuchForm = 2, NoSuchProfile = 3, NotAllowed = 4, Skipped = 5;
    public const int NaturalSpell = 2917;
    /// <summary>fork_shiftability.2da (Spell or Feat, Type ex, su or sp): which of a blueprint's abilities are extraordinary.</summary>
    public const string AbilityTable = "fork_shiftability", SpentLocal = "OW_SHIFT_SPENT";
    /// <summary>Creature locals that are extraordinary special attacks.</summary>
    static readonly string[] Attacks =
    {
        "OW_GRAB", "OW_GRAB_HOLD", "OW_GRAB_TRIGGER", "OW_CONSTRICT", "OW_CONSTRICT_STR", "OW_POUNCE", "OW_POUNCE_DMG", "OW_RAKE",
        "OW_RAKE_CLAW", "OW_REND", "OW_REND_CLAW", "OW_REND_STR", "OW_TRIP_BITE", "OW_TRIP_DROP", "OW_TRAMPLE", "OW_TRAMPLE_AOO",
        "OW_SWALLOW", "OW_SWALLOW_DAMAGE", "OW_SWALLOW_AC", "OW_SWALLOW_CUT", "OW_SWALLOW_HOLD", "OW_SWALLOW_SUFFOCATE",
        "OW_SWALLOW_BREATH", "OW_ATTACH", "OW_BLOOD_DRAIN", "OW_CHARGE_THROUGH",
    };

    /// <summary>fork_monster columns that are a way of moving, and those that are an extraordinary quality of the body.</summary>
    static readonly string[] Movement = { "Speed", "Fly", "FlyMan", "Hover", "Glide", "Climb", "Swim", "Burrow" };
    static readonly string[] Body = { "Reach", "NoHands" };
    static readonly string[] Qualities = { "Darkvision", "LowLight", "Blindsense", "Blindsight", "NoBreath", "WaterBreath" };
    /// <summary>Racial types shaped enough like people to wear what people wear.</summary>
    static readonly int[] Upright = { 0, 1, 2, 3, 4, 5, 6, 12, 13, 14, 15, 18, 20 };

    public static bool On(World w) => ForkSystems.On(w, System);

    public static ShiftState? State(Creature c) => c.PolymorphForm is { Ending: false } p ? p.Shift : null;

    public static ShiftProfile? Profile(World w, string label)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!t.Get(r, "Label").Trim().Equals(label.Trim(), StringComparison.OrdinalIgnoreCase) || label.Length == 0) continue;
            string Text(string column) => t.Get(r, column).Trim().ToLowerInvariant();
            bool Flag(string column) => t.GetInt(r, column, 0) != 0;
            return new ShiftProfile(t.Get(r, "Label").Trim().ToLowerInvariant(), r, Text("Abilities") == "replace",
                Text("Gear") is { Length: > 0 } gear ? gear : "meld", Flag("Natural"), Flag("NatAC"), Flag("Move"),
                t.GetInt(r, "SpeedCap", 0), t.GetInt(r, "FlyCap", 0), Flag("ExQualities"), Text("Cast") == "nospeech",
                t.GetInt(r, "Heal", 0), Text("Rest") == "stay", t.GetInt(r, "SkillId", -1), t.GetInt(r, "SkillBonus", 0),
                Flag("ExAttacks"), Flag("SuSp"), Flag("Feats"), Flag("Object"));
        }
        return null;
    }

    public static GffStruct? Blueprint(World w, string resref) =>
        resref.Length is > 0 and <= 16 ? w.Resources.ReadGff(resref.ToLowerInvariant(), ResType.Utc) : null;

    /// <summary>
    /// Changes the creature into the blueprint by the profile, for <paramref name="seconds"/> (0: until changed back).
    /// <paramref name="keepGear"/> chooses for a profile whose Gear is "choose". Whether it may take that form at all, and
    /// what it costs, is the caller's business.
    /// </summary>
    public static int To(World w, Creature c, string resref, string profile, float seconds, bool keepGear = false)
    {
        if (!On(w)) return Classic;
        if (Profile(w, profile) is not { } rules) return NoSuchProfile;
        if (Blueprint(w, resref) is null) return NoSuchForm;
        resref = resref.ToLowerInvariant();
        var ev = Nwnx.NwnxEvent.Begin(w, Event, c)?.Add("FORM", resref).Add("PROFILE", rules.Label);
        if (ev != null && ev.Before()) return Skipped;
        if (ForkForms.Current(c).Length > 0) ForkForms.Shift(w, c, "");
        ForkShapechange.End(w, c);
        var effects = w.System<EffectSystem>();
        effects.FinishPolymorphEnd(c);
        var k = EffectConstants.Of(w);
        // An extraordinary effect goes at a rest, a supernatural one stays; neither can be dispelled.
        var e = new Effect { Type = k["EFFECT_TYPE_POLYMORPH"], SubType = rules.Stays ? k.Supernatural : k.Extraordinary, Creator = c.Id, SpellId = -1, Tag = Tag };
        e.Ints[0] = -1;
        e.Strings[3] = Mark + rules.Label + "|" + (keepGear ? "1" : "0") + "|" + resref;
        var before = c.PolymorphForm;
        effects.Apply(e, seconds > 0 ? k.Temporary : k.Permanent, c, Math.Max(0, seconds));
        if (c.PolymorphForm == null || c.PolymorphForm == before) { ev?.After(); return NotAllowed; }
        if (rules.SkillId >= 0 && rules.SkillBonus > 0)
        {
            var bonus = new Effect { Type = k["EFFECT_TYPE_SKILL_INCREASE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = Tag + "_SKILL" };
            bonus.Ints[0] = rules.SkillId;
            bonus.Ints[1] = rules.SkillBonus;
            effects.Apply(bonus, k.Permanent, c, 0);
        }
        if (rules.Object)
            effects.Apply(new Effect { Type = k["EFFECT_TYPE_CUTSCENEIMMOBILIZE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = Tag + "_STILL" }, k.Permanent, c, 0);
        // PHB p.37: changing shape restores hit points as a night's rest does.
        if (rules.Heal > 0 && !c.IsDead && c.CurrentHitPoints < c.MaxHitPoints)
            c.CurrentHitPoints = Math.Min(c.MaxHitPoints, c.CurrentHitPoints + rules.Heal * Math.Max(1, c.TotalLevel));
        ev?.After();
        return Done;
    }

    /// <summary>Takes the creature's own shape again. False when this system had not changed it.</summary>
    public static bool Back(World w, Creature c)
    {
        if (c.PolymorphForm?.Shift == null) return false;
        var ev = Nwnx.NwnxEvent.Begin(w, Event, c)?.Add("FORM", "").Add("PROFILE", c.PolymorphForm.Shift.Profile);
        if (ev != null && ev.Before()) return false;
        w.System<EffectSystem>().EndPolymorphNow(c);
        ev?.After();
        return true;
    }

    /// <summary>The effect's mark read back: the polymorph row to take and the shape change's own state, or null.</summary>
    internal static (TwoDA Row, ShiftState State, ShiftProfile Rules, GffStruct Utc)? Read(World w, Creature c, string mark)
    {
        var parts = mark[Mark.Length..].Split('|');
        if (parts.Length != 3 || Profile(w, parts[0]) is not { } rules || Blueprint(w, parts[2]) is not { } utc) return null;
        bool keep = rules.Gear == "keep" || rules.Gear == "choose" && parts[1] == "1";
        var slots = new Dictionary<int, string>();
        foreach (var entry in utc.GetList("Equip_ItemList"))
            if (entry.GetString("EquippedRes") is { Length: > 0 } item) slots[(int)entry.StructType] = item;
        string Slot(int slot) => rules.Natural && slots.TryGetValue(slot, out var item) ? item : "****";
        long N(string field) => utc.GetInt(field);
        string Score(string field) => rules.ReplaceAbilities ? N(field).ToString() : "0";
        string sound = utc.Has("SoundSetFile") && N("SoundSetFile") != 0xFFFF ? N("SoundSetFile").ToString() : "****";
        var text = "2DA V2.0\r\n\r\n   STR DEX CON NATURALACBONUS CreatureWeapon1 CreatureWeapon2 CreatureWeapon3 AppearanceType SoundSet PortraitId\r\n"
            + $"0  {Score("Str")} {Score("Dex")} {Score("Con")} {(rules.NatAC ? N("NaturalAC") : c.NaturalAC)} "
            + $"{Slot(EquipSlot.CreatureLeft)} {Slot(EquipSlot.CreatureRight)} {Slot(EquipSlot.CreatureBite)} {N("Appearance_Type")} {sound} "
            + $"{(utc.Has("PortraitId") && N("PortraitId") > 0 ? N("PortraitId").ToString() : "****")}\r\n";
        var state = new ShiftState
        {
            Profile = rules.Label, Form = parts[2], GearKept = keep && Upright.Contains((int)N("Race")),
            Object = rules.Object, NoSpeech = rules.NoSpeech, FormRace = (int)N("Race"),
        };
        return (TwoDA.Parse(Encoding.ASCII.GetBytes(text)), state, rules, utc);
    }

    /// <summary>
    /// Whether the item in this slot is put away for the form. The creature's hide stays (it carries class abilities);
    /// its own natural weapons go when the form brings others; kept gear stays on a form that can wear it, and rings,
    /// amulet, belt and cloak stay on any.
    /// </summary>
    internal static bool Leaves(ShiftProfile rules, ShiftState state, int slot, bool chosenKeep)
    {
        if (slot == EquipSlot.CreatureArmour) return false;
        if (slot is EquipSlot.CreatureLeft or EquipSlot.CreatureRight or EquipSlot.CreatureBite) return rules.Natural;
        if (!chosenKeep) return true;
        return !state.GearKept && slot is not (EquipSlot.LeftRing or EquipSlot.RightRing or EquipSlot.Neck or EquipSlot.Belt or EquipSlot.Cloak);
    }

    internal static bool Chosen(ShiftProfile rules, string mark) => rules.Gear == "keep" || rules.Gear == "choose" && mark[Mark.Length..].Split('|')[1] == "1";

    /// <summary>The rest of the look and the way of moving, once the polymorph has taken the creature.</summary>
    internal static void PutOnLook(World w, Creature c, ShiftState state, ShiftProfile rules, GffStruct utc)
    {
        var locals = new Dictionary<string, int?>();
        var monster = w.Resources.TwoDA(ForkMonster.Table);
        int appearance = (int)utc.GetInt("Appearance_Type"), row = -1;
        for (int r = 0; r < monster.RowCount; r++)
        {
            string blueprint = monster.Get(r, "ResRef").Trim();
            if (blueprint.Equals(state.Form, StringComparison.OrdinalIgnoreCase)) { row = r; break; }
            if (row < 0 && blueprint.Length == 0 && monster.GetInt(r, "Appearance", -1) == appearance) row = r;
        }
        var own = new Dictionary<string, int>();
        foreach (var v in utc.GetList("VarTable"))
            if (v.GetInt("Type") == 1) own[v.GetString("Name")] = (int)v.GetInt("Value");
        void Take(string[] columns, bool take)
        {
            if (!take) return;
            foreach (var column in columns)
            {
                if (ForkMonster.IntColumns.FirstOrDefault(x => x.Column == column).Local is not { } local) continue;
                int value = own.TryGetValue(local, out int mine) ? mine : row >= 0 ? monster.GetInt(row, column, 0) : 0;
                if (column == "Fly" && rules.FlyCap > 0) value = Math.Min(value, rules.FlyCap);
                if (column == "Speed" && rules.SpeedCap > 0) value = Math.Min(value, rules.SpeedCap);
                locals[local] = value != 0 ? value : null;
            }
        }
        Take(Movement, rules.Move);
        Take(Body, rules.Natural);
        // A quality the creature already has stays; the form's are added.
        if (rules.ExQualities)
        {
            Take(Qualities, true);
            foreach (var name in locals.Keys.Where(n => locals[n] == null && Qualities.Any(q => ForkMonster.IntColumns.Any(x => x.Column == q && x.Local == n))).ToList())
                locals.Remove(name);
        }
        var texts = new Dictionary<string, string?>();
        if (rules.ExAttacks)
        {
            // The form's special attacks, from its row's Vars and the blueprint's own variables.
            if (row >= 0)
                foreach (var pair in monster.Get(row, "Vars").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var kv = pair.Split('=', 2, StringSplitOptions.TrimEntries);
                    if (kv.Length != 2 || !Attacks.Contains(kv[0])) continue;
                    if (int.TryParse(kv[1], out int number)) locals[kv[0]] = number; else texts[kv[0]] = kv[1];
                }
            foreach (var v in utc.GetList("VarTable"))
            {
                string name = v.GetString("Name");
                if (!Attacks.Contains(name)) continue;
                if (v.GetInt("Type") == 1) locals[name] = (int)v.GetInt("Value");
                else if (v.GetInt("Type") == 3) texts[name] = v.GetString("Value");
            }
        }
        state.Before = ShiftLook.Of(c, locals.Keys, texts.Keys);
        GiveAbilities(w, c, state, rules, utc);

        var now = state.Before with { Locals = locals, Texts = texts };
        var parts = new ushort[c.BodyParts.Length];
        for (int i = 0; i < parts.Length && i < CreatureFactory.BodyPartFields.Length; i++) parts[i] = (ushort)utc.GetInt(CreatureFactory.BodyPartFields[i]);
        var colors = new[] { (byte)utc.GetInt("Color_Skin"), (byte)utc.GetInt("Color_Hair"), (byte)utc.GetInt("Color_Tattoo1"), (byte)utc.GetInt("Color_Tattoo2") };
        now = now with
        {
            BodyParts = parts, Colors = colors,
            Tail = (int)utc.GetInt("Tail_New", utc.GetInt("Tail")), Wings = (int)utc.GetInt("Wings_New", utc.GetInt("Wings")),
            Gender = (byte)utc.GetInt("Gender"), Phenotype = (byte)utc.GetInt("Phenotype"),
        };
        if (rules.Move)
        {
            var speeds = w.Resources.TwoDA("creaturespeed");
            int rate = (int)utc.GetInt("WalkRate", 4);
            if (rate == 7) rate = speeds.Find("2DAName", w.Resources.TwoDA("appearance").Get(appearance, "MOVERATE")) is int found && found >= 0 ? found : 4;
            float walk = speeds.GetFloat(rate, "WALKRATE", 1.75f), run = speeds.GetFloat(rate, "RUNRATE", 3.5f);
            // A player's 30 feet run at 4 m/s.
            if (rules.SpeedCap > 0 && run > rules.SpeedCap * 4f / 30f) { walk *= rules.SpeedCap * 4f / 30f / run; run = rules.SpeedCap * 4f / 30f; }
            now = now with { RateIndex = rate, Walk = walk, Run = run };
        }
        now.PutOn(c);
        w.MarkChanged(c);
    }

    /// <summary>
    /// Request 660: the form's special attacks that are abilities (the blueprint's SpecAbilityList, an entry a use a day) and
    /// its feats. Extraordinary ones (fork_shiftability) with ExAttacks, supernatural and spell-like ones with SuSp, every
    /// feat of the blueprint with Feats. Uses spent in a form stay spent until a rest.
    /// </summary>
    static void GiveAbilities(World w, Creature c, ShiftState state, ShiftProfile rules, GffStruct utc)
    {
        var t = w.Resources.TwoDA(AbilityTable);
        var extraordinary = new HashSet<(bool Feat, int Id)>();
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!t.Get(r, "Type").Trim().Equals("ex", StringComparison.OrdinalIgnoreCase)) continue;
            if (t.GetInt(r, "Spell", -1) is >= 0 and var spell) extraordinary.Add((false, spell));
            if (t.GetInt(r, "Feat", -1) is >= 0 and var feat) extraordinary.Add((true, feat));
        }
        var spent = Spent(c);
        foreach (var entry in utc.GetList("SpecAbilityList"))
        {
            int spell = (int)entry.GetInt("Spell", -1);
            if (spell < 0 || !(extraordinary.Contains((false, spell)) ? rules.ExAttacks : rules.SuSp)) continue;
            var ability = new SpellAbility { Spell = spell, CasterLevel = (int)entry.GetInt("SpellCasterLevel", 1) };
            if (spent.GetValueOrDefault(spell) > 0) { ability.Ready = false; spent[spell]--; }
            state.Abilities.Add(ability);
        }
        foreach (var entry in utc.GetList("FeatList"))
        {
            int feat = (int)entry.GetInt("Feat", -1);
            if (feat >= 0 && !c.Feats.Contains(feat) && !state.Feats.Contains(feat) && (rules.Feats || rules.ExAttacks && extraordinary.Contains((true, feat))))
                state.Feats.Add(feat);
        }
        state.Give(c);
    }

    static Dictionary<int, int> Spent(Creature c) =>
        (c.Locals.Strings.GetValueOrDefault(SpentLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Split(':')).ToDictionary(x => int.Parse(x[0]), x => int.Parse(x[1]));

    /// <summary>A rest gives back the uses of forms' abilities.</summary>
    public static void Rested(Creature c)
    {
        if (c.Locals.Strings.Remove(SpentLocal)) c.Locals.Touch(SpentLocal);
        foreach (var ability in c.PolymorphForm?.Shift?.Abilities ?? Enumerable.Empty<SpellAbility>()) ability.Ready = true;
    }

    /// <summary>Gives the creature back what <see cref="PutOnLook"/> changed (the polymorph restores the rest).</summary>
    internal static void TakeOffLook(World w, Creature c, ShiftState state)
    {
        var used = state.Abilities.Where(a => !a.Ready).GroupBy(a => a.Spell).ToList();
        if (used.Count > 0)
        {
            var spent = Spent(c);
            foreach (var group in used)
                spent[group.Key] = Math.Max(spent.GetValueOrDefault(group.Key), group.Count());
            c.Locals.Strings[SpentLocal] = string.Join(';', spent.Select(kv => kv.Key + ":" + kv.Value));
            c.Locals.Touch(SpentLocal);
        }
        state.TakeBack(c);
        state.Before.PutOn(c);
        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == Tag + "_SKILL" || e.Tag == Tag + "_STILL", includeHidden: true);
    }

    /// <summary>
    /// While held, the creature has its own look, movement and locals again, for what writes a character file or a copy.
    /// Null when no shape change is on.
    /// </summary>
    public static IDisposable? Unshifted(Creature c)
    {
        if (c.PolymorphForm?.Shift is not { Before: not null } state) return null;
        var now = ShiftLook.Of(c, state.Before.Locals.Keys, state.Before.Texts.Keys);
        state.TakeBack(c);
        state.Before.PutOn(c);
        return new Again(c, state, now);
    }

    sealed class Again(Creature c, ShiftState state, ShiftLook look) : IDisposable
    {
        public void Dispose()
        {
            look.PutOn(c);
            state.Give(c);
        }
    }
}
