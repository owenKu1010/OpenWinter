using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 711, the reincarnate spell (Player's Handbook p.270): a character comes back in the body of another playable race.
/// The old race's feats and picks go and the new race's feats come; classes, chosen feats and skill ranks stay. No ability
/// adjustment of the new race applies: Strength, Dexterity and Constitution take the numbers the script gives, the other three
/// none. Speed, senses, natural armour and weapons, spell-like abilities, size and level adjustment follow the new race. The
/// languages it spoke stay and none of the new race's come. It looks like the new race, as old as an adult of it, and gets no
/// racial hit dice. <see cref="RaceLocal"/> keeps the race it was born as, for wish and miracle to give back.
/// Both rule sets.
/// </summary>
public static class ForkReincarnate
{
    /// <summary>Creature int: the racialtypes row it was first born as, plus one. Set only while it is in another body.</summary>
    public const string RaceLocal = "OW_REINC_RACE";
    /// <summary>Creature ints: the ability adjustments the reincarnation gave.</summary>
    public const string StrLocal = "OW_REINC_STR", DexLocal = "OW_REINC_DEX", ConLocal = "OW_REINC_CON";
    /// <summary>Creature strings: the first body's looks, and the race choices made in it.</summary>
    public const string LookLocal = "OW_REINC_LOOK", ChoiceLocal = "OW_REINC_CHOICE";
    /// <summary>Creature int: 1 while it is dead of a death effect.</summary>
    public const string DeathLocal = "OW_DIED_OF_DEATH_EFFECT";
    public const int Done = 1, NotApplicable = 2, NoSuchRow = -1;

    public static bool Reincarnated(Creature c) => c.Locals.Ints.ContainsKey(RaceLocal);

    /// <summary>The race its levels were first taken as.</summary>
    public static int Born(Creature c) => c.Locals.Ints.GetValueOrDefault(RaceLocal) is > 0 and var row ? row - 1 : c.Race;

    /// <summary>The ability adjustment in place of the race's own; null when it is in the body it was born in.</summary>
    public static int? Adjustment(Creature c, int ability) =>
        !Reincarnated(c) ? null
        : ability == NwRules.AbilityStr ? c.Locals.Ints.GetValueOrDefault(StrLocal)
        : ability == NwRules.AbilityDex ? c.Locals.Ints.GetValueOrDefault(DexLocal)
        : ability == NwRules.AbilityCon ? c.Locals.Ints.GetValueOrDefault(ConLocal)
        : 0;

    static bool Playable(World w, int race) => w.Resources.TwoDA("racialtypes").GetInt(race, "PlayerRace") == 1;

    static bool Exists(World w, int race)
    {
        var races = w.Resources.TwoDA("racialtypes");
        return race >= 0 && race < races.RowCount && races.Get(race, "Label").Length > 0;
    }

    public static int Apply(World w, Creature c, int race, int str, int dex, int con)
    {
        if (!Exists(w, race)) return NoSuchRow;
        if (!Playable(w, race) || c.PolymorphForm != null) return NotApplicable;
        if (c.IsDead && ForkSoulBind.IsBound(w, c)) return NotApplicable;   // request 731 item 4: no new body for a destroyed or held soul
        Disguise.Remove(w, c);
        if (!Reincarnated(c))
        {
            c.Locals.Ints[RaceLocal] = c.Race + 1;
            c.Locals.Strings[LookLocal] = Look(c);
            string choices = string.Join("\n", Choices(c).Select(k => k + "\t" + c.Locals.Strings[k]));
            if (choices.Length > 0) c.Locals.Strings[ChoiceLocal] = choices;
        }
        foreach (var (name, value) in new[] { (StrLocal, str), (DexLocal, dex), (ConLocal, con) })
            if (value != 0) c.Locals.Ints[name] = value;
            else c.Locals.Ints.Remove(name);

        int old = c.Race;
        // What it spoke stays, also what it had only by birth and had not been written down yet.
        if (c.Locals.Ints.GetValueOrDefault(ForkLanguages.InitLocal) != 0)
            foreach (int language in ForkLanguages.RaceAutoRows(w, old)) ForkLanguages.Teach(c, language);
        Swap(w, c, race);
        NewLooks(w, c, old, race);
        NewAge(w, c);
        Finish(w, c);
        return Done;
    }

    /// <summary>Wish or miracle: back to the race it was born as, in that body.</summary>
    public static int Undo(World w, Creature c)
    {
        if (!Reincarnated(c) || c.PolymorphForm != null) return NotApplicable;
        Disguise.Remove(w, c);
        var look = (c.Locals.Strings.GetValueOrDefault(LookLocal) ?? "").Split('|');
        var choices = c.Locals.Strings.GetValueOrDefault(ChoiceLocal) ?? "";
        Swap(w, c, Born(c));
        foreach (var line in choices.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            if (line.Split('\t') is [var key, var text]) { c.Locals.Strings[key] = text; c.Locals.Touch(key); }
        foreach (var name in new[] { RaceLocal, StrLocal, DexLocal, ConLocal }) c.Locals.Ints.Remove(name);
        c.Locals.Strings.Remove(LookLocal);
        c.Locals.Strings.Remove(ChoiceLocal);
        if (look.Length >= 10)
        {
            c.AppearanceType = int.Parse(look[0]);
            var parts = look[1].Split(',');
            for (int i = 0; i < c.BodyParts.Length && i < parts.Length; i++) c.BodyParts[i] = ushort.Parse(parts[i]);
            var colors = look[2].Split(',');
            for (int i = 0; i < c.Colors.Length && i < colors.Length; i++) c.Colors[i] = byte.Parse(colors[i]);
            c.Wings = int.Parse(look[3]);
            c.Tail = int.Parse(look[4]);
            SetScale(c, float.Parse(look[5], System.Globalization.CultureInfo.InvariantCulture));
            c.Phenotype = byte.Parse(look[6]);
            ForkAging.SetAge(w, c, int.Parse(look[7]));
            c.Template.SetInt("Age", c.Age);
            c.AgeLife = int.Parse(look[8]);
            c.Subrace = string.Join("|", look[9..]);
        }
        Finish(w, c);
        return Done;
    }

    /// <summary>What goes with the character to another module.</summary>
    public static List<GffStruct> Carried(Creature c)
    {
        var list = new List<GffStruct>();
        if (!Reincarnated(c)) return list;
        foreach (string name in new[] { RaceLocal, StrLocal, DexLocal, ConLocal })
            if (c.Locals.Ints.TryGetValue(name, out int v))
                list.Add(new GffStruct(0).SetString("Name", name).SetDWord("Type", 1).SetInt("Value", v));
        foreach (string name in new[] { LookLocal, ChoiceLocal }.Concat(Choices(c)))
            if (c.Locals.Strings.TryGetValue(name, out var text))
                list.Add(new GffStruct(0).SetString("Name", name).SetDWord("Type", 3).SetString("Value", text));
        return list;
    }

    static List<string> Choices(Creature c) =>
        c.Locals.Strings.Keys.Where(k => k.StartsWith(ForkRaceChoice.Local, StringComparison.Ordinal)).ToList();

    static string Look(Creature c) => string.Join("|", c.AppearanceType, string.Join(",", c.BodyParts), string.Join(",", c.Colors),
        c.Wings, c.Tail, c.Locals.Floats.GetValueOrDefault(ForkRaceLooks.ScaleLocal).ToString(System.Globalization.CultureInfo.InvariantCulture),
        c.Phenotype, c.Age, c.AgeLife, c.Subrace);

    /// <summary>The race itself: its feats for the old one's, a race laid over the old one gone, the old picks gone.</summary>
    static void Swap(World w, Creature c, int race)
    {
        var gone = ProgressionRules.RaceFeats(w, c.Race);
        if (ForkRaceOverlay.Of(c) is >= 0 and var over) gone.AddRange(ProgressionRules.RaceFeats(w, over));
        var come = ProgressionRules.RaceFeats(w, race);
        c.Feats.RemoveAll(f => gone.Contains(f) && !come.Contains(f));
        foreach (int f in come) if (!c.Feats.Contains(f)) c.Feats.Add(f);
        c.Locals.Ints.Remove(ForkRaceOverlay.Local);
        foreach (var key in Choices(c)) c.Locals.Strings.Remove(key);
        c.Race = (ushort)race;
        c.Subrace = "";
    }

    static void SetScale(Creature c, float scale)
    {
        if (scale > 0) c.Locals.Floats[ForkRaceLooks.ScaleLocal] = scale;
        else c.Locals.Floats.Remove(ForkRaceLooks.ScaleLocal);
    }

    /// <summary>The new race's body: its model, a head it may have, its colours, wings and tail.</summary>
    static void NewLooks(World w, Creature c, int old, int race)
    {
        var table = w.Resources.TwoDA(ForkRaceLooks.Table);
        var appearance = w.Resources.TwoDA("appearance");
        int row = w.Resources.TwoDA("racialtypes").GetInt(race, "Appearance", -1);
        if (row >= 0) c.AppearanceType = row;
        var was = ForkRaceLooks.Defaults(table, old, c.Gender);
        var now = ForkRaceLooks.Defaults(table, race, c.Gender);
        // A colour, wings or tail only the old race gave does not stay.
        if (c.Colors.Length > 0)
        {
            if (now.Skin is { } skin) c.Colors[0] = (byte)skin;
            else if (was.Skin != null) c.Colors[0] = 1;
        }
        if (now.Hair is { } hair && c.Colors.Length > 1) c.Colors[1] = (byte)hair;
        if (now.Tattoo1 is { } first && c.Colors.Length > 2) c.Colors[2] = (byte)first;
        if (now.Tattoo2 is { } second && c.Colors.Length > 3) c.Colors[3] = (byte)second;
        if (now.Wings is { } wings) c.Wings = wings; else if (was.Wings != null) c.Wings = 0;
        if (now.Tail is { } tail) c.Tail = tail; else if (was.Tail != null) c.Tail = 0;
        SetScale(c, now.Scale ?? 0);
        if (c.BodyParts.Length == 0 || row < 0 || !appearance.Get(row, "MODELTYPE").Contains('P', StringComparison.OrdinalIgnoreCase)) return;
        string prefix = $"p{ForkRaceLooks.PartGender(appearance, row, c.Gender)}{appearance.Get(row, "RACE").ToLowerInvariant()}{c.Phenotype}_head";
        var made = Enumerable.Range(1, 255).Where(n => w.Resources.Read(prefix + n.ToString("000"), ResType.Mdl) != null).ToList();
        int line = ForkRaceLooks.Row(table, race, c.Gender);
        var heads = made.Count > 0 ? ForkRaceLooks.Heads(table, race, c.Gender, made)
            : line >= 0 ? ForkRaceLooks.Numbers(table.Get(line, "Heads")).Order().ToList() : [];
        if (now.Head is { } head && (heads.Count == 0 || heads.Contains(head))) c.BodyParts[0] = (ushort)head;
        else if (heads.Count == 0) c.BodyParts[0] = 1;
        else if (!heads.Contains(c.BodyParts[0])) c.BodyParts[0] = (ushort)heads[0];
    }

    static void NewAge(World w, Creature c)
    {
        c.AgeLife = 0;
        c.Locals.Ints.Remove(ForkAgeSystem.ExpiredVariable);
        c.Locals.Ints.Remove(ForkAgeSystem.DeathVariable);
        int born = w.Resources.TwoDA("racialtypes").GetInt(c.Race, "AGE", 0);
        if (born > 0) c.Age = born;
        ForkAging.Reborn(w, c);   // an adult of the race by fork_age, where it has a row
        c.Template.SetInt("Age", c.Age);
    }

    /// <summary>Size and what follows from the body: weapons too big go back to the pack, hit points are worked out again.</summary>
    static void Finish(World w, Creature c)
    {
        c.Size = CreatureRules.AppearanceSize(w, c.AppearanceType) + c.SizeShift;
        w.System<Inventory.InventorySystem>().UnequipUnfit(c);
        CreatureRules.SyncHitPoints(w, c);
        w.MarkChanged(c);
    }

    /// <summary>Reincarnate (push the creature, the racialtypes row, then the Str, Dex and Con adjustments; pops 1 done, 2 not applicable, -1 no such row).</summary>
    [NwnxFunc("OpenWinter", "Reincarnate")]
    static void ReincarnateCall(NwnxCall n)
    {
        int con = n.PopInt(), dex = n.PopInt(), str = n.PopInt(), race = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? Apply(n.World, c, race, str, dex, con) : NotApplicable);
    }

    /// <summary>ReincarnateUndo (push the creature; pops 1 restored, 2 it was never reincarnated).</summary>
    [NwnxFunc("OpenWinter", "ReincarnateUndo")]
    static void UndoCall(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Undo(n.World, c) : NotApplicable);

    /// <summary>DiedOfDeathEffect (push the creature; pops 1 when a death effect killed it).</summary>
    [NwnxFunc("OpenWinter", "DiedOfDeathEffect")]
    static void DiedCall(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? c.Locals.Ints.GetValueOrDefault(DeathLocal) : 0);
}
