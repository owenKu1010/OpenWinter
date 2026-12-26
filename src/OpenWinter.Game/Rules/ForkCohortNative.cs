using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Functions;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Cohorts made, equipped, stored and raised by the engine in place of PRC8's scripts (a fork addition, docs/COHORT.md).
/// Off until it has been tried in the game: the module integer <see cref="Switch"/> turns it on; without it
/// <see cref="ForkCohortRecruit"/> goes on running PRC8's handbook step. A cohort made here is tagged as PRC8's are,
/// runs the henchman AI (<see cref="Behaviour"/>) and is marked <see cref="Mark"/>.
/// </summary>
public static class ForkCohortNative
{
    public const string Switch = "OW_COHORT_NATIVE", Mark = "OW_COHORT", MastersXp = "MastersXP", LevelLag = "CohortLevelLag";
    const int SlotChest = 1, SlotRightHand = 4, SlotLeftHand = 5, SlotArrows = 11, Slots = 14;

    public static bool On(World w) => w.Module.Locals.Ints.GetValueOrDefault(Switch) != 0;

    /// <summary>Experience that reaches <paramref name="level"/>.</summary>
    public static int Xp(int level) => level * (level - 1) * 500;

    // ---------------------------------------------------------------- making one

    /// <summary>A custom cohort from PRC8's blueprint, raised to <paramref name="level"/> and given to <paramref name="pc"/>.</summary>
    public static Creature? Custom(World w, Creature pc, int race, int cls, int gender, int order, int moral, int level)
    {
        if (Spot(pc) is not { } at) return null;
        if (ObjectFunctions.Spawn(w, 1, ForkCohortRecruit.Blueprint(race, cls, gender), at.Area, at.Position, pc.Facing)
            is not Creature c) return null;
        c.LawfulChaotic = order;
        c.GoodEvil = moral;
        if (ForkCohortRecruit.SwitchValue(w, "PRC_XP_USE_SIMPLE_RACIAL_HD") != 0)
        {
            var ecl = w.Resources.TwoDA("ECL");
            for (int i = 0, hd = ecl.GetInt(c.Race, "RaceHD", 0); i < hd; i++)
                HenchmanLevels.LevelUp(w, c, ecl.GetInt(c.Race, "RaceClass", HenchmanLevels.ClassInvalid), true, HenchmanLevels.ClassInvalid);
        }
        Raise(w, c, level);
        Rename(w, c);
        Restyle(w, c);
        Join(w, pc, c, level);
        return c;
    }

    /// <summary>A registered cohort out of the campaign database, brought to <paramref name="level"/>.</summary>
    public static Creature? Stored(World w, Creature pc, int id, int level)
    {
        if (Spot(pc) is not { } at) return null;
        var bytes = CampaignDatabase.Read(w, ForkCohortRecruit.Database, $"Cohort_{id}_obj", "", CampaignDatabase.TypeObject,
            v => v.Blob(), null);
        if (bytes == null) return null;
        var where = new Location(at.Area.Id, at.Position, pc.FacingDegrees);
        if (ObjectSerializer.FromBytes(w, bytes, where, null) is not Creature c) return null;
        c.Tag = ForkCohortTalk.CohortTag;
        while (c.TotalLevel > Math.Max(1, level) && CreatureRules.RemoveLastLevel(w, c)) { }
        Raise(w, c, level);
        Join(w, pc, c, level);
        return c;
    }

    static (Area Area, Vector3 Position)? Spot(Creature pc)
    {
        if (pc.Area is not { } area) return null;
        var pos = pc.Position + new Vector3(MathF.Cos(pc.Facing + MathF.PI * 0.75f), MathF.Sin(pc.Facing + MathF.PI * 0.75f), 0) * 1.5f;
        if (area.Walkmesh?.GroundHeight(pos.X, pos.Y, pos.Z, 2f) is { } z) pos.Z = z;
        else pos = pc.Position;
        return (area, pos);
    }

    static void Raise(World w, Creature c, int level)
    {
        for (int i = c.TotalLevel; i < level; i++)
            if (HenchmanLevels.LevelUp(w, c, HenchmanLevels.ClassInvalid, true, HenchmanLevels.ClassInvalid) <= 0) break;
    }

    /// <summary>The tag, the service, the experience, new gear and the henchman AI.</summary>
    static void Join(World w, Creature pc, Creature c, int level)
    {
        c.Tag = ForkCohortTalk.CohortTag;
        AssociateService.Add(w, pc, c, AssociateService.Henchman);
        c.Experience = Xp(Math.Max(1, level));
        SetInt(c, Mark, 1);
        SetInt(c, MastersXp, pc.Experience);
        SetInt(c, LevelLag, 2);
        c.Lootable = true;
        c.IsDestroyable = false;
        c.IsRaiseable = true;
        Strip(w, c);
        if (ForkCohortRecruit.SwitchValue(w, "PRC_DISABLE_COHORT_STARTING_GEAR") == 0) Equip(w, c);
        c.MaxHitPoints = CreatureRules.MaxHitPoints(w, c);
        c.CurrentHitPoints = c.MaxHitPoints;
        Behaviour(w, c);
        w.MarkChanged(c);
    }

    static void SetInt(Creature c, string name, int value) { c.Locals.Ints[name] = value; c.Locals.Touch(name); }

    /// <summary>
    /// The creature's event scripts: the base game's henchman AI, which casts and uses feats through the talent system.
    /// Where PRC8 is loaded, its wrapper of each (prc_ai_mob_*: the same script, then PRC8's upkeep of any NPC, without
    /// which PRC8 abilities do nothing on it).
    /// </summary>
    public static readonly (string Field, string Stock, string Prc)[] AiScripts =
    [
        ("ScriptAttacked", "x0_ch_hen_attack", "prc_ai_mob_attck"), ("ScriptDamaged", "x0_ch_hen_damage", "prc_ai_mob_damag"),
        ("ScriptDeath", "x2_hen_death", "prc_ai_mob_death"), ("ScriptDialogue", "x0_ch_hen_conv", ""),
        ("ScriptDisturbed", "x0_ch_hen_distrb", "prc_ai_mob_distb"), ("ScriptEndRound", "x0_ch_hen_combat", "prc_ai_mob_combt"),
        ("ScriptHeartbeat", "x0_ch_hen_heart", "prc_ai_mob_heart"), ("ScriptOnBlocked", "x0_ch_hen_block", "prc_ai_mob_block"),
        ("ScriptOnNotice", "x0_ch_hen_percep", "prc_ai_mob_percp"), ("ScriptRested", "x0_ch_hen_rest", "prc_ai_mob_rest"),
        ("ScriptSpawn", "x0_ch_hen_spawn", "prc_ai_mob_spawn"), ("ScriptSpellAt", "x2_hen_spell", "prc_ai_mob_spell"),
        ("ScriptUserDefine", "x0_ch_hen_usrdef", "prc_ai_mob_userd"),
    ];

    /// <summary>Sets the scripts and runs the spawn one, which sets the AI up (a spawn from the blueprint ran its old one).</summary>
    public static void Behaviour(World w, Creature c)
    {
        foreach (var (field, stock, prc) in AiScripts)
            c.Scripts[field] = prc.Length > 0 && w.Resources.Contains(prc, ResType.Ncs) ? prc : stock;
        w.Scripts?.Run(c.Scripts["ScriptSpawn"], c.Id);
    }

    // ---------------------------------------------------------------- name and looks

    /// <summary>The seven core races (racialtypes rows 0-6): first names (male, female) and surnames of nwscript's NAME_*.</summary>
    static readonly int[] NameBase = [2, 5, 8, 14, 11, 17, 20];

    static void Rename(World w, Creature c)
    {
        if (c.Race >= NameBase.Length) return;
        int first = NameBase[c.Race] + (c.Gender == 1 ? 1 : 0), last = NameBase[c.Race] + 2;
        var name = (MiscFunctions.RandomName(w.Resources, first) + " " + MiscFunctions.RandomName(w.Resources, last)).Trim();
        if (name.Length > 0) c.Name = new LocString(name);
    }

    // PRC8's DoRandomAppearance: per race and gender (male, female) the heads and the portraits.2da rows to pick from.
    static readonly (int Heads, int From, int To)[][] Looks =
    [
        [(10, 9, 17), (12, 1, 8)],        // dwarf
        [(10, 31, 40), (16, 18, 30)],     // elf
        [(11, 47, 53), (9, 41, 46)],      // gnome
        [(8, 61, 66), (11, 54, 59)],      // halfling
        [(18, 93, 112), (15, 67, 92)],    // half-elf
        [(11, 134, 139), (1, 130, 133)],  // half-orc
        [(18, 93, 112), (15, 67, 92)],    // human
    ];

    // nwscript's CREATURE_PART_*: those with tattooed variants (shins, thighs, torso, forearms, biceps), and the head.
    static readonly int[] TattooParts = [2, 3, 4, 5, 7, 10, 11, 12, 13];
    const int PartHead = 20;

    static void SetPart(Creature c, int part, int model)
    {
        int at = CreatureAppearanceFunctions.PartIndex(part);
        if (at >= 0 && at < c.BodyParts.Length) c.BodyParts[at] = (ushort)model;
    }

    static void Restyle(World w, Creature c)
    {
        if (c.Race >= Looks.Length) return;
        var (heads, from, to) = Looks[c.Race][c.Gender == 1 ? 1 : 0];
        c.AppearanceType = c.Race;
        foreach (int part in TattooParts) SetPart(c, part, Random.Shared.Next(1, 3));
        SetPart(c, PartHead, Random.Shared.Next(1, heads + 1));
        c.PortraitId = Random.Shared.Next(from, to + 1);
        var portrait = w.Resources.TwoDA("portraits").Get(c.PortraitId, "BaseResRef");
        if (portrait.Length > 1) c.Portrait = "po_" + portrait;
    }

    // ---------------------------------------------------------------- gear

    static void Strip(World w, Creature c)
    {
        foreach (var item in c.Equipment.Where(e => e.Key < 1 << Slots).Select(e => e.Value)
                     .Concat(c.Inventory.Where(i => !i.Tag.Equals("HideToken", StringComparison.OrdinalIgnoreCase))).ToList())
            w.Destroy(item);
        c.Gold = 0;
    }

    /// <summary>What each base class (rows 0-10) starts with: armour, weapon, shield, ranged ammunition ("" none).</summary>
    public static readonly (string Armor, string Weapon, string Shield, string Ammo)[] Kit =
    [
        ("nw_aarcl008", "nw_waxgr001", "", ""),                 // barbarian
        ("nw_aarcl001", "nw_wswss001", "", ""),                 // bard
        ("nw_aarcl004", "nw_wblms001", "nw_ashlw001", ""),     // cleric
        ("nw_aarcl008", "nw_wdbqs001", "", ""),                 // druid
        ("nw_aarcl007", "nw_wswls001", "nw_ashlw001", ""),      // fighter
        ("nw_cloth016", "", "", ""),                            // monk
        ("nw_aarcl007", "nw_wswls001", "nw_ashlw001", ""),      // paladin
        ("nw_aarcl002", "nw_wbwln001", "", "nw_wamar001"),      // ranger
        ("nw_aarcl002", "nw_wswss001", "", ""),                 // rogue
        ("nw_cloth005", "nw_wswdg001", "", ""),                 // sorcerer
        ("nw_cloth005", "nw_wdbqs001", "", ""),                 // wizard
    ];

    /// <summary>The enhancement of the weapon and armour at a level: none below 5th, then one step each four levels, +5 at most.</summary>
    public static int Enhancement(int level) => Math.Clamp((level - 1) / 4, 0, 5);

    static void Equip(World w, Creature c)
    {
        // The kit is the class it has most levels in among the base classes.
        int cls = c.Classes.Where(k => k.Class < Kit.Length).OrderByDescending(k => k.Level).Select(k => (int)k.Class)
            .DefaultIfEmpty(4).First();
        var kit = Kit[cls];
        int plus = Enhancement(c.TotalLevel);
        var k = EffectConstants.Of(w);
        Put(w, c, kit.Armor, SlotChest, k["ITEM_PROPERTY_AC_BONUS"], plus);
        // A small creature takes the short sword when the class weapon is too big for it.
        if (kit.Weapon.Length > 0 && !Put(w, c, kit.Weapon, SlotRightHand, k["ITEM_PROPERTY_ENHANCEMENT_BONUS"], plus))
            Put(w, c, "nw_wswss001", SlotRightHand, k["ITEM_PROPERTY_ENHANCEMENT_BONUS"], plus);
        if (kit.Shield.Length > 0) Put(w, c, kit.Shield, SlotLeftHand, k["ITEM_PROPERTY_AC_BONUS"], plus);
        if (kit.Ammo.Length > 0) Put(w, c, kit.Ammo, SlotArrows, 0, 0, 99);
    }

    static bool Put(World w, Creature c, string resref, int slot, int property, int plus, int stack = 1)
    {
        var item = w.Inventory.CreateOn(resref, c, stack, "");
        if (item == null) return false;
        item.Identified = true;
        item.Droppable = false;
        item.Cursed = item.Stolen = true;
        item.Plot = true;
        if (plus > 0 && property > 0)
        {
            var ip = ItemPropertyRules.Make(w, property, -1, plus, -1);
            if (w.Inventory.Rules.AllowsProperty(item.BaseItem, ip.Type))
            {
                w.System<EffectSystem>().AddItemProperty(item, ip, Inventory.ItemRules.DurationPermanent, 0);
                item.Reprice();
            }
        }
        if (w.Inventory.Equip(c, item, slot)) return true;
        w.Destroy(item);
        return false;
    }

    // ---------------------------------------------------------------- registering and forgetting

    static void Write(World w, string name, int value) =>
        CampaignDatabase.Set(w, ForkCohortRecruit.Database, name, null, CampaignDatabase.TypeInt, (q, i) => q.BindInt(i, value));

    static void Write(World w, string name, string value) =>
        CampaignDatabase.Set(w, ForkCohortRecruit.Database, name, null, CampaignDatabase.TypeString, (q, i) => q.BindText(i, value));

    /// <summary>
    /// Stores the character as it is now, in PRC8's own records (so either side reads the other's). A recruit is brought
    /// down or up to the Leadership level then, so no climb to level 40 is needed. False when it could not be written.
    /// </summary>
    public static bool Register(World w, Creature pc)
    {
        if (ObjectSerializer.ToBytes(w, pc) is not { } bytes) return false;
        int count = CampaignDatabase.Read(w, ForkCohortRecruit.Database, "CohortCount", "", CampaignDatabase.TypeInt, v => (int)v.Int(), 0);
        int id = Enumerable.Range(1, count).FirstOrDefault(i => CampaignDatabase.Read(w, ForkCohortRecruit.Database,
            $"Cohort_{i}_deleted", "", CampaignDatabase.TypeInt, v => (int)v.Int(), 0) != 0);
        if (id == 0) { id = count + 1; Write(w, "CohortCount", id); }
        var packed = CompressedBuffer.Wrap("CPDB", bytes);
        CampaignDatabase.Set(w, ForkCohortRecruit.Database, $"Cohort_{id}_obj", null, CampaignDatabase.TypeObject,
            (q, i) => q.BindBlob(i, packed), compressed: true);
        Write(w, $"Cohort_{id}_name", pc.DisplayName(w.Resources.Talk));
        Write(w, $"Cohort_{id}_race", pc.Race);
        for (int i = 0; i < 8; i++) Write(w, $"Cohort_{id}_class{i + 1}", i < pc.Classes.Count ? (int)pc.Classes[i].Class : 255);
        Write(w, $"Cohort_{id}_order", pc.LawfulChaotic);
        Write(w, $"Cohort_{id}_moral", pc.GoodEvil);
        Write(w, $"Cohort_{id}_ethran", 0);
        Write(w, $"Cohort_{id}_cdkey", "");
        Write(w, $"Cohort_{id}_deleted", 0);
        return true;
    }

    public static void Forget(World w, int id) => Write(w, $"Cohort_{id}_deleted", 1);

    // ---------------------------------------------------------------- experience

    /// <summary>
    /// PRC8's cohort heartbeat (prc_ai_coh_hb): what the master gained, scaled by their effective levels, goes to the
    /// cohort up to its lag below the master; a level is taken when it is reached.
    /// </summary>
    public static void Share(World w, Creature master, Creature c)
    {
        int gained = master.Experience - c.Locals.Ints.GetValueOrDefault(MastersXp);
        SetInt(c, MastersXp, master.Experience);
        if (gained <= 0) return;
        var ecl = w.Resources.TwoDA("ECL");
        bool racialHd = ForkCohortRecruit.SwitchValue(w, "PRC_XP_INCLUDE_RACIAL_HIT_DIE_IN_LA") != 0;
        if (ForkCohortRecruit.SwitchValue(w, "PRC_XP_USE_SIMPLE_LA") != 0)
        {
            int level = master.TotalLevel, adj = ecl.GetInt(master.Race, "LA", 0) + (racialHd ? ecl.GetInt(master.Race, "RaceHD", 0) : 0);
            gained = (int)(gained * ((double)Xp(level + 1 + adj) / Math.Max(1, Xp(level + 1))));
        }
        int mine = ForkCohortRecruit.Ecl(w, master), its = Math.Max(1, ForkCohortRecruit.Ecl(w, c));
        int top = mine - c.Locals.Ints.GetValueOrDefault(LevelLag) - ecl.GetInt(c.Race, "LA", 0) - (racialHd ? ecl.GetInt(c.Race, "RaceHD", 0) : 0);
        int cap = Math.Max(0, top * (top + 1) * 500 - 1);
        int now = (int)Math.Min(c.Experience + (long)((double)gained * mine / its), cap);
        if (now <= c.Experience) return;
        CreatureRules.SetXP(w, c, now);
        if (now >= its * (its + 1) * 500)
            HenchmanLevels.LevelUp(w, c, HenchmanLevels.ClassInvalid, true, HenchmanLevels.ClassInvalid);
    }
}

/// <summary>Every round, the engine's cohorts take their share of their masters' experience.</summary>
public sealed class ForkCohortSystem : IWorldSystem
{
    readonly World _world;
    float _wait;

    public ForkCohortSystem(World world) { _world = world; }

    public void Step(float dt)
    {
        if ((_wait += dt) < 6) return;
        _wait = 0;
        foreach (var c in _world.AllObjects.OfType<Creature>()
                     .Where(c => !c.IsDestroyed && c.Locals.Ints.GetValueOrDefault(ForkCohortNative.Mark) != 0).ToList())
            if (_world.Get<Creature>(c.Master) is { } master) ForkCohortNative.Share(_world, master, c);
    }
}
