using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 636 (Draconomicon, dragoncraft items): what the finished things do. All of it is extraordinary, so it works in an antimagic field. An item says what
/// it is in its local string <see cref="Local"/> (a fork_dragoncraft.2da label) and what dragon it came from in OW_DRAGON_KIND and OW_DRAGON_ENERGY
/// (<see cref="ForkDragonParts"/>). Armour, shields and the hide mantle give resistance 5 to the dragon's energy; a dragonfang weapon deals 1 point of it on each
/// hit; the mantle's wearer has +2 on Intimidate against dragons; the blood elixir is drunk for ten minutes of +2 Strength (a chromatic dragon) or Charisma (a
/// metallic one). A black dragon's elixir adds darkvision and a bronze one's water breathing; for any other extra of a kind a script <c>zh_elix_&lt;kind&gt;</c>
/// (kind in lower case), if there is one, runs on the drinker. Tabletop rules only. (The armour being lighter and its smaller check penalty are fork_material's
/// Lighter and CheckCut. A dragonbone bow's range increment is 20 feet longer: <see cref="RangeAddFeet"/>, in ForkWeaponRange.)
/// </summary>
public static class ForkDragonCraft
{
    public const string Local = "OW_DRAGONCRAFT", Elixir = "bloodelixir", Mantle = "dragonhidemantle", Fang = "dragonfangweapon";
    public const string ElixirTag = "OW_DRAGON_ELIXIR", ElixirScriptPrefix = "zh_elix_";
    public const int Resistance = 5, ElixirSeconds = 600;
    const int DragonRace = 11;

    static bool On(World w) => !w.ClassicRules && Combat.ForkClassRules.Pnp(w);

    static string What(Item item) => item.Locals.Strings.GetValueOrDefault(Local, "").Trim().ToLowerInvariant();

    /// <summary>The damage type of the item's dragon (OW_DRAGON_ENERGY), 0 when it has none of the five.</summary>
    public static int Energy(Item item) => item.Locals.Strings.GetValueOrDefault(ForkDragonParts.EnergyLocal, "").Trim().ToLowerInvariant() switch
    {
        "acid" => Combat.CombatK.DamageAcid, "cold" => Combat.CombatK.DamageCold, "fire" => Combat.CombatK.DamageFire,
        "electrical" or "electricity" => Combat.CombatK.DamageElectrical, "sonic" => Combat.CombatK.DamageSonic, _ => 0,
    };

    /// <summary>Resistance to the damage type from worn dragoncraft armour, shield or mantle (it doesn't add to other resistance).</summary>
    public static int Resist(World w, GameObject o, int damageType)
    {
        if (o is not Creature c || c.Equipment.Count == 0 || w.ClassicRules) return 0;
        foreach (var item in c.Equipment.Values.Distinct())
        {
            string what = What(item);
            if ((what.StartsWith("dragoncraftarmor", StringComparison.Ordinal) || what == "dragoncraftshield" || what == Mantle) && (Energy(item) & damageType) != 0)
                return Resistance;
        }
        return 0;
    }

    /// <summary>The damage type a dragonfang weapon adds 1 point of, 0 for any other weapon.</summary>
    public static int FangEnergy(World w, Item? weapon) => weapon == null || w.ClassicRules || What(weapon) != Fang ? 0 : Energy(weapon);

    /// <summary>The mantle's +2 on Intimidate against a dragon.</summary>
    public static int Intimidate(World w, Creature c, GameObject? versus, int skill)
    {
        if (versus is not Creature { Race: DragonRace } || w.ClassicRules || w.Resources.TwoDA("skills").Get(skill, "Label") != "Intimidate") return 0;
        return c.Equipment.Values.Any(i => What(i) == Mantle) ? 2 : 0;
    }

    /// <summary>Feet a dragonbone bow adds to its range increment (Dra p.116: 20).</summary>
    public static int RangeAddFeet(World w, Item weapon) => !w.ClassicRules && What(weapon) == "dragonbonebow" ? 20 : 0;

    static bool Metallic(string kind) => new[] { "brass", "bronze", "copper", "gold", "silver" }.Any(m => kind.Contains(m, StringComparison.OrdinalIgnoreCase));

    /// <summary>Gives a blood elixir the "use" it needs to be drunk (a single-use unique power), when it has none.</summary>
    public static void EnsureUse(World w, Item item)
    {
        if (item.Locals.Strings.Count == 0 || What(item) != Elixir || !On(w)) return;
        if (item.Properties.Any(p => p.Type == Inventory.ItemRules.PropCastSpell)) return;
        int row = ForkRods.UniquePowerRow(w.Resources);
        if (row < 0) return;
        item.Properties.Add(new ItemProperty { Type = Inventory.ItemRules.PropCastSpell, SubType = row, CostTable = 3, CostTableValue = 1, DurationType = 2 });
        w.MarkChanged(item);
    }

    public static bool IsElixir(World w, Item item) => On(w) && item.Locals.Strings.Count > 0 && What(item) == Elixir;

    /// <summary>The elixir's ten minutes on the drinker. A second one starts the time again.</summary>
    public static void Drink(World w, Creature c, Item item)
    {
        var k = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        string kind = item.Locals.Strings.GetValueOrDefault(ForkDragonParts.KindLocal, "").Trim().ToLowerInvariant();
        foreach (var old in c.Effects.Where(e => e.Tag == ElixirTag).ToList()) effects.Remove(c, old);
        ForkTempSpellLike.End(w, c, ElixirTag);   // request 656: the old elixir's unused power goes with it
        void Give(Effect e)
        {
            e.SubType = k["SUBTYPE_EXTRAORDINARY"];
            e.Tag = ElixirTag;
            effects.Apply(e, k.Temporary, c, ElixirSeconds);
        }
        var ability = new Effect { Type = k["EFFECT_TYPE_ABILITY_INCREASE"] };
        ability.Ints[0] = Metallic(kind) ? NwRules.AbilityCha : NwRules.AbilityStr;
        ability.Ints[1] = 2;
        Give(ability);
        if (kind.Contains("black", StringComparison.Ordinal)) Give(new Effect { Type = k["EFFECT_TYPE_ULTRAVISION"] });
        if (kind.Contains("bronze", StringComparison.Ordinal))
        {
            var air = new Effect { Type = k.Icon };
            air.Strings[3] = WaterMark;
            Give(air);
        }
        if (kind.Length is > 0 and <= 8 && w.Scripts != null) w.Scripts.Run(ElixirScriptPrefix + kind, c.Id);
    }

    const string WaterMark = "OW_ELIXIR_WATER";

    public static bool BreathesWater(Creature c) => c.Effects.Any(e => e.Tag == ElixirTag && e.Strings.Length > 3 && e.Strings[3] == WaterMark);
}
