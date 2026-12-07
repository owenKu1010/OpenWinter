using System.Runtime.CompilerServices;
using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Rods (DMG 3.5 "Rods", Magic Item Compendium, Complete Arcane; interface request 397). Every rod a character can make is a row of
/// <c>fork_rod.2da</c>; the engine has its own table (<see cref="BuiltIn"/>, made on first use) wherever a module has none of that
/// name, and a module's own always wins. Columns: Key (a short name; also the label), Name (English; localised through the string table),
/// Price (market gold), CasterLevel, Spells (prerequisite spells.2da rows, comma separated, empty for none), Feats (prerequisite feats,
/// comma separated), Props (item properties a rod gets when made, "type,sub,cost,costValue,param,paramValue" each, ";" between them),
/// Effect (what the engine does with the rod when used: "metamagic"; empty for a rod that is only its properties), Meta (the METAMAGIC value
/// a metamagic rod gives), MaxLevel (the highest spell level it takes), Uses (uses a day).
/// A made rod is a blank rod (base item 44, blueprint nw_wmgrd002) with the table's properties and the item int <see cref="Local"/> = its row + 1
/// (0: not a made rod). Rows are only ever appended: items store the number.
/// <para>
/// Metamagic rods (DMG p.236): the holder uses the rod (an activated item: Unique Power, three uses a day) and the next spell of a low
/// enough level (lesser 3, normal 6, greater 9) takes the metamagic without a higher slot. One rod at a time; the holder's own metamagic feats
/// still apply and are what raise the slot. The rod waits like a Sudden ... feat (<see cref="ForkMetaMagic.PendingSudden"/>) for
/// <see cref="Window"/> seconds, then lapses (the use is lost, as when a rod is used and no spell follows). Tabletop rules only.
/// </para>
/// </summary>
public static partial class ForkRods
{
    public const string Table = "fork_rod", Local = "OW_ROD", EffectMetamagic = "metamagic", EffectWithering = "withering", EffectViper = "viper", EffectEnemies = "enemies", EffectMetal = "metal", EffectCancel = "cancel", EffectRule = "rule", EffectThunder = "thunder";
    public const string ArmedLocal = "OW_ROD_ARMED", NextLocal = "OW_ROD_NEXT";
    public const string MetaLocal = "OW_ROD_META", MaxLocal = "OW_ROD_MAX", UntilLocal = "OW_ROD_UNTIL";
    /// <summary>How long a used metamagic rod waits for the spell it is to be applied to.</summary>
    public const int Window = 60;
    const string UniquePower = "NW_S3_ActItem01";

    /// <summary>The row of fork_rod a made rod is (-1: it isn't one).</summary>
    public static int RowOf(Item item) => item.Locals.Ints.GetValueOrDefault(Local) - 1;

    // ------------------------------------------------------------------ the table the engine has of its own

    [ModuleInitializer]
    internal static void Register() => ResMan.BuiltInTables.TryAdd(Table, BuiltIn);

    sealed record Spec(string Key, string Name, int Meta, int Cl, int[] Prices);

    // 3.5 DMG p.236 and the entries of MIC (Energy Substitution) and Complete Arcane (Chaining): lesser / normal / greater.
    static readonly Spec[] Specs =
    [
        new("Empower", "Empower", 1, 17, [9000, 32500, 73000]),
        new("Enlarge", "Enlarge", ForkMetaMagic.Enlarge, 17, [3000, 11000, 24500]),
        new("Extend", "Extend", 2, 17, [3000, 11000, 24500]),
        new("Maximize", "Maximize", 4, 17, [14000, 54000, 121500]),
        new("Quicken", "Quicken", 8, 17, [35000, 75500, 170000]),
        new("Silent", "Silent", 16, 17, [3000, 11000, 24500]),
        new("Chaining", "Chaining", ForkMetaMagic.Chain, 17, [14000, 54000, 121500]),
        new("Acid", "Energy Substitution (acid)", ForkMetaMagic.EnergyMeta(1), 17, [2700, 10500, 24300]),
        new("Cold", "Energy Substitution (cold)", ForkMetaMagic.EnergyMeta(2), 17, [2700, 10500, 24300]),
        new("Electricity", "Energy Substitution (electricity)", ForkMetaMagic.EnergyMeta(3), 17, [2700, 10500, 24300]),
        new("Fire", "Energy Substitution (fire)", ForkMetaMagic.EnergyMeta(4), 17, [2700, 10500, 24300]),
    ];
    static readonly string[] Tier = ["Lesser", "", "Greater"];
    static readonly int[] TierMax = [3, 6, 9];
    static readonly int[] OriginalBit = [1, 2, 4, 8, 16, 32];
    static readonly int[] OriginalFeat = [11, 12, 25, 29, 33, 37];   // Empower, Extend, Maximize, Quicken, Silent, Still

    /// <summary>The table's text: rows are appended only (item ints keep the number): all the metamagic rods, each as lesser, normal and greater.</summary>
    public static string BuiltIn(ResMan r)
    {
        int unique = UniquePowerRow(r);
        string props = unique >= 0 ? $"15,{unique},3,10,0,0" : "****";   // Cast Spell: Unique Power, three uses a day
        var extra = r.TwoDA("fork_metamagic");
        var sb = new StringBuilder("2DA V2.0\n\n").Append("Key Name Price CasterLevel Spells Feats Props Effect Meta MaxLevel Uses Base Summon Align\n");
        int row = 0;
        foreach (var spec in Specs)
            for (int t = 0; t < 3; t++)
            {
                int feat = Array.IndexOf(OriginalBit, spec.Meta) is >= 0 and var i ? OriginalFeat[i] : -1;
                for (int x = 0; feat < 0 && x < extra.RowCount; x++)
                    if (extra.GetInt(x, "Meta", 0) == ForkMetaMagic.Base(spec.Meta)) feat = extra.GetInt(x, "Feat", -1);
                string name = (Tier[t].Length > 0 ? Tier[t] + " " : "") + "Metamagic Rod: " + spec.Name;
                sb.Append(row++).Append(' ').Append(Tier[t]).Append("Meta").Append(spec.Key).Append(" \"").Append(name).Append("\" ")
                  .Append(spec.Prices[t]).Append(' ').Append(spec.Cl).Append(" **** ")
                  .Append(feat >= 0 ? feat.ToString() : "****").Append(' ').Append(props).Append(' ')
                  .Append(EffectMetamagic).Append(' ').Append(spec.Meta).Append(' ').Append(TierMax[t]).Append(" 3 **** **** ****\n");
            }
        // The rods with no engine effect of their own: what they are is their item properties (DMG p.237-). Rows are only ever appended.
        foreach (var o in Others)
        {
            string p = o.Props switch { "greater-dispelling" => CastRow(r, 67, 3, 10), "dispel" => CastRow(r, 41, 3, 10), "unique-3day" => UniquePowerRow(r) is >= 0 and var u3 ? $"15,{u3},3,10,0,0" : "****", _ when o.Props.Contains("unique-atwill") => o.Props.Replace("unique-atwill", UniquePowerRow(r) is >= 0 and var ua ? $"15,{ua},3,13,0,0" : "****").Replace(";****", ""), "viper" => "6,0,2,2,0,0;" + (UniquePowerRow(r) is >= 0 and var u ? $"15,{u},3,8,0,0" : "6,0,2,2,0,0"), _ => o.Props };
            sb.Append(row++).Append(' ').Append(o.Key).Append(" \"").Append(o.Name).Append("\" ").Append(o.Price).Append(' ').Append(o.Cl).Append(' ')
              .Append(o.Spells.Length > 0 ? o.Spells : "****").Append(" **** ").Append(p).Append(' ').Append(o.Effect.Length > 0 ? o.Effect : "****").Append(" **** **** ").Append(o.Uses >= 0 ? o.Uses.ToString() : "****").Append(' ').Append(o.Base >= 0 ? o.Base.ToString() : "****").Append(' ').Append(o.Summon.Length > 0 ? o.Summon : "****").Append(' ').Append(o.Align.Length > 0 ? o.Align : "****").Append("\n");
        }
        return sb.ToString();
    }

    sealed record Other(string Key, string Name, int Price, int Cl, string Spells, string Props, string Effect = "", int Base = -1, string Summon = "", int Uses = -1, string Align = "");

    /// <summary>
    /// Rods that are their properties alone. Splendor (DMG p.239): Charisma +4 (the clothes and the pavilion are the module's). Negation (DMG p.238):
    /// the ray is a Greater Dispelling three times a day at caster level 15 (it reaches creatures as well as items here; the book's
    /// "Limited Wish or Miracle" prerequisite is one spell of two, and the table takes spells as a list of all, so only Dispel Magic is asked).
    /// </summary>
    static readonly Other[] Others =
    [
        new("Splendor", "Rod of Splendor", 25000, 12, "", "0,5,2,4,0,0"),
        new("Negation", "Rod of Negation", 37000, 15, "41", "greater-dispelling"),
        // 7 = enhancement bonus +1 / +2 (cost table 2); "withering" and "viper" are done by OnHit and Use below.
        new("Withering", "Rod of Withering", 25000, 13, "", "6,0,2,1,0,0", EffectWithering, 9),
        new("Viper", "Rod of the Viper", 19000, 10, "", "viper", EffectViper, 122),
        new("EnemyDetection", "Rod of Enemy Detection", 23500, 10, "186", "unique-3day", EffectEnemies),
        // request 397, second batch (ForkRods.Powers.cs): their Unique Power can be used at will, the limits are the engine's.
        new("MetalDetection", "Rod of Metal and Mineral Detection", 10500, 9, "", "unique-atwill", EffectMetal),
        new("Cancellation", "Rod of Cancellation", 11000, 17, "", "unique-atwill", EffectCancel),
        new("Rulership", "Rod of Rulership", 60000, 20, "", "unique-atwill", EffectRule),
        new("ThunderLightning", "Rod of Thunder and Lightning", 33000, 9, "", "6,0,2,2,0,0;unique-atwill", EffectThunder, 9),
        // the third batch (ForkRods.Powers2.cs); the maces among them are made on a mace (Base)
        new("Absorption", "Rod of Absorption", 50000, 15, "", "unique-atwill", EffectAbsorb),
        new("Alertness", "Rod of Alertness", 85000, 11, "", "6,0,2,1,0,0;unique-atwill", EffectAlert, 9),
        new("Flailing", "Rod of Flailing", 50000, 9, "", "unique-atwill", EffectFlail),
        new("LordlyMight", "Rod of Lordly Might", 70000, 19, "", "6,0,2,1,0,0;unique-atwill", EffectLordly, 9),
        // the fourth batch (ForkRods.Powers3.cs); the python is a quarterstaff, its snake Q's blueprint
        new("Python", "Rod of the Python", 13000, 10, "", "6,0,2,1,0,0;unique-atwill", EffectPython, 50, "zh_rod_python"),
        new("Immovable", "Immovable Rod", 5000, 10, "", "unique-atwill", EffectImmovable),
        new("Security", "Rod of Security", 61000, 20, "", "unique-atwill", EffectSecurity),
        // the last batch (ForkRods.Powers4.cs): flame extinguishing wants Pyrotechnics (3680), wonder Confusion (26)
        new("FlameExtinguishing", "Rod of Flame Extinguishing", 15000, 12, "3680", "unique-atwill", EffectFlame, -1, "", 10),
        new("Wonder", "Rod of Wonder", 12000, 10, "26", "unique-atwill", EffectWonder, -1, "", -1, "C"),
    ];

    /// <summary>The Cast Spell property of a spell (the iprp_spells row whose SpellIndex it is) with the cost table and value; "****" when there is none.</summary>
    static string CastRow(ResMan r, int spell, int costTable, int costValue)
    {
        var ip = r.TwoDA("iprp_spells");
        for (int i = 0; i < ip.RowCount; i++)
            if (ip.GetInt(i, "SpellIndex", -1) == spell) return $"15,{i},{costTable},{costValue},0,0";
        return "****";
    }

    /// <summary>The iprp_spells row of the Unique Power (Activate Item) property: the one whose spell's impact script signals the module (-1: none).</summary>
    public static int UniquePowerRow(ResMan r)
    {
        var ip = r.TwoDA("iprp_spells");
        var spells = r.TwoDA("spells");
        for (int i = 0; i < ip.RowCount; i++)
            if (ip.GetInt(i, "SpellIndex", -1) is >= 0 and var s && spells.Get(s, "ImpactScript").Equals(UniquePower, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    // ------------------------------------------------------------------ using a rod

    /// <summary>
    /// A made rod is used (its Unique Power). A metamagic rod is armed for the next spell; false when it can't be (the tabletop rules are off,
    /// another rod is waiting), so that no use is spent. True for a made rod with no effect of the engine's: its use is the module's.
    /// </summary>
    public static bool Use(World w, GameObject user, Item item, GameObject? target = null)
    {
        int row = RowOf(item);
        if (row < 0) return true;
        var t = w.Resources.TwoDA(Table);
        if (row >= t.RowCount) return true;
        if (t.Get(row, "Effect") == EffectViper) return Arm(w, user, item);
        if (t.Get(row, "Effect") == EffectEnemies) return user is Creature seeker && Detect(w, seeker);
        if (user is Creature holder && Power(w, holder, item, t.Get(row, "Effect"), target) is { } done) return done;
        if (t.Get(row, "Effect") != EffectMetamagic) return true;
        if (user is not Creature c) return false;
        if (ForkMetaMagic.Classic(w)) { w.Output?.SendMessage(c, "Metamagic rods are for the tabletop rules."); return false; }
        if (Waiting(w, c)) { w.Output?.SendMessage(c, "Another metamagic rod is ready; use one at a time."); return false; }
        int meta = t.GetInt(row, "Meta", 0), max = t.GetInt(row, "MaxLevel", 0);
        if (meta == 0 || max <= 0) return false;
        c.Locals.Ints[MetaLocal] = meta;
        c.Locals.Ints[MaxLocal] = max;
        c.Locals.Ints[UntilLocal] = (int)w.Time + Window;
        foreach (var k in new[] { MetaLocal, MaxLocal, UntilLocal }) c.Locals.Touch(k);
        w.Output?.SendMessage(c, "The rod is ready: your next spell takes its metamagic.");
        return true;
    }

    public const float DetectRange = 18.3f;   // 60 feet

    /// <summary>
    /// The Rod of Enemy Detection (DMG p.237): it points to creatures hostile to the holder within 60 feet, unseen, invisible or disguised as they may be, the nearest
    /// first. The client is told (notify "rod-detect" {count, nearest, list:[{id, bearing, distance}]}, bearing in degrees clockwise from north) and the holder is
    /// told in a line. One reading a use (the book's ten minutes of throbbing are one look here). False when there is nobody to tell.
    /// </summary>
    public static bool Detect(World w, Creature holder, float range = DetectRange)
    {
        var found = (holder.Area?.Objects.OfType<Creature>() ?? [])
            .Where(o => o != holder && !o.IsDead && !o.IsDestroyed && Vector3.Distance(o.Position, holder.Position) <= range && (w.Factions.IsEnemy(o, holder) || w.Factions.IsEnemy(holder, o)))
            .OrderBy(o => Vector3.Distance(o.Position, holder.Position)).ToList();
        var list = found.Select(o =>
        {
            var d = o.Position - holder.Position;
            double bearing = (Math.Atan2(d.X, d.Y) * 180 / Math.PI + 360) % 360;
            return new { id = o.Id, bearing = (int)Math.Round(bearing), distance = Math.Round(Vector3.Distance(o.Position, holder.Position), 1) };
        }).ToList();
        w.Output?.Notify("rod-detect", holder, new { count = list.Count, nearest = list.FirstOrDefault(), list }, holder);
        w.Output?.SendMessage(holder, list.Count == 0 ? "The rod lies still: no enemies are near." : "The rod throbs in your hand, pointing at your enemies.");
        return true;
    }

    /// <summary>
    /// The Rod of the Viper (DMG p.239): only an evil creature can use it; its head turns into a snake for ten minutes, once a week (the item int
    /// <see cref="ArmedLocal"/> is when it ends, <see cref="NextLocal"/> the day of the world's clock it can be used again). False when it can't.
    /// </summary>
    static bool Arm(World w, GameObject user, Item item)
    {
        if (user is not Creature c) return false;
        if (c.GoodEvil > 30) { w.Output?.SendMessage(c, "Only an evil creature can use this rod."); return false; }
        if (item.Locals.Ints.GetValueOrDefault(NextLocal) > (int)w.Clock.DayNumber) { w.Output?.SendMessage(c, "The rod's snake has been loosed this week."); return false; }
        item.Locals.Ints[ArmedLocal] = (int)w.Time + 600;
        item.Locals.Ints[NextLocal] = (int)w.Clock.DayNumber + 7;
        item.Locals.Touch(ArmedLocal); item.Locals.Touch(NextLocal);
        w.Output?.SendMessage(c, "The rod's head becomes a viper.");
        return true;
    }

    /// <summary>
    /// A blow of a Rod of Withering or of the Viper (the combat system calls it for every hit that did damage). Withering: 1d4 temporary Strength damage
    /// and 1d4 Constitution damage unless Fortitude (DC 17) is passed, permanent drain instead on a critical hit (the book's "no hit point damage" is not
    /// done: the rod strikes as a rod). Viper, while its snake is out: Constitution 1d10 now and again 1d10 a minute later, Fortitude DC 14 each.
    /// </summary>
    public static void OnHit(World w, AttackOutcome o)
    {
        var a = o.Context;
        if (a.Ranged || a.Weapon is not { } rod || a.Target is not Creature t || t == a.Attacker || t.IsDead || ForkMetaMagic.Classic(w)) return;
        int row = RowOf(rod);
        if (row < 0) return;
        var table = w.Resources.TwoDA(Table);
        if (row >= table.RowCount) return;
        string effect = table.Get(row, "Effect");
        if (effect == EffectWithering)
        {
            if (t.Race is CombatK.RaceUndead or CombatK.RaceConstruct) return;
            if (w.System<CombatSystem>().SavingThrow(t, NwRules.SaveFort, 17, NwRules.SaveTypeAll, a.Attacker) != 0) return;
            foreach (int ability in new[] { NwRules.AbilityStr, NwRules.AbilityCon }) Hurt(w, a, t, ability, a.Dice.Roll(4), permanent: o.Critical);
        }
        else if (effect == EffectThunder) Strike(w, a, rod, t);
        else if (effect == EffectViper && rod.Locals.Ints.TryGetValue(ArmedLocal, out int until) && until >= (int)w.Time)
        {
            Venom(w, a, t);
            uint attacker = a.Attacker.Id, target = t.Id;
            w.After(60, () =>
            {
                if (w.Get(target) is Creature again && !again.IsDead && w.Get(attacker) is Creature by) Venom(w, new AttackContext { World = w, Attacker = by, Target = again, Dice = a.Dice }, again);
            });
        }
    }

    static void Venom(World w, AttackContext a, Creature t)
    {
        if (t.Race is CombatK.RaceUndead or CombatK.RaceConstruct) return;
        if (w.System<CombatSystem>().SavingThrow(t, NwRules.SaveFort, 14, NwRules.SaveTypeAll, a.Attacker) != 0) return;
        Hurt(w, a, t, NwRules.AbilityCon, a.Dice.Roll(10), permanent: false);
    }

    static void Hurt(World w, AttackContext a, Creature t, int ability, int amount, bool permanent)
    {
        if (amount <= 0) return;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Supernatural, Creator = a.Attacker.Id, SpellId = -1 };
        e.Ints[0] = ability; e.Ints[1] = amount; e.Ints[2] = permanent ? 0 : 1;
        if (permanent) e.Tag = ForkAbilityRecovery.DrainTag;     // drain, not damage: it doesn't wear off
        w.System<EffectSystem>().Apply(e, k.Permanent, t, 0);
        w.Output?.SendMessage(t, permanent ? $"Your {ability switch { NwRules.AbilityStr => "Strength", _ => "Constitution" }} is drained: {amount}." : $"{(ability == NwRules.AbilityStr ? "Strength" : "Constitution")} damage: {amount}.");
    }

    /// <summary>The same waiting metamagic for something else that gives it (a legacy ability). "" or why not.</summary>
    public static string ArmMeta(World w, Creature c, int meta, int max)
    {
        if (ForkMetaMagic.Classic(w)) return "That ability needs the tabletop rules.";
        if (Waiting(w, c)) return "A metamagic is waiting already.";
        if (meta == 0 || max <= 0) return "Something it needs isn't in the game yet.";
        c.Locals.Ints[MetaLocal] = meta;
        c.Locals.Ints[MaxLocal] = max;
        c.Locals.Ints[UntilLocal] = (int)w.Time + Window;
        foreach (var k in new[] { MetaLocal, MaxLocal, UntilLocal }) c.Locals.Touch(k);
        return "";
    }

    /// <summary>Whether a metamagic rod has been used and not yet applied (it lapses after <see cref="Window"/> seconds).</summary>
    public static bool Waiting(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(MetaLocal) == 0) return false;
        if (c.Locals.Ints.GetValueOrDefault(UntilLocal) >= (int)w.Time) return true;
        Spend(c);
        return false;
    }

    /// <summary>The metamagic the waiting rod gives a spell of this level (0: none, a spell that can't take it, or one that has it already).</summary>
    public static int Pending(World w, Creature c, int spell, int slotMeta, int level)
    {
        if (!Waiting(w, c)) return 0;
        int meta = c.Locals.Ints.GetValueOrDefault(MetaLocal), bit = ForkMetaMagic.Base(meta);
        if (level < 0) level = Spells.SpellTable.Innate(w, spell);
        if (level > c.Locals.Ints.GetValueOrDefault(MaxLocal)) return 0;
        if ((ForkMetaMagic.Base(slotMeta) & bit) != 0 || (Spells.SpellTable.MetaMagicMask(w, spell) & bit) != bit) return 0;
        return meta;
    }

    /// <summary>The waiting rod is used up.</summary>
    public static void Spend(Creature c)
    {
        foreach (var k in new[] { MetaLocal, MaxLocal, UntilLocal })
            if (c.Locals.Ints.Remove(k)) c.Locals.Touch(k);
    }
}
