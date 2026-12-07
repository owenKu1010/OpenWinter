using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The Touchstone feat (Sandstorm): a link to a far place of power. The character travels there from the adventurer's
/// handbook (the journey passes off screen), meets the site's recharge condition and gains its base ability and a number
/// of uses of its higher-order ability. One link is held for each time the feat is taken; a new site may take the place
/// of an old link. PnP rules only.
/// <para>
/// The book gives no travel time or price; <see cref="TravelDays"/> and <see cref="TravelGold"/> are the engine's. The
/// first link costs a day, 10 XP and 250 gp, as in the book. Not acted out: the sites' encounters.
/// </para>
/// </summary>
public static class ForkTouchstone
{
    public const string FeatLabel = "ZH_Touchstone";
    public const int TravelDays = 3, TravelGold = 100, LinkGold = 250, LinkXp = 10, LoreNeeded = 8;
    public const string SiteLocal = "OW_TS_SITE", UsesLocal = "OW_TS_USES", BaseDayLocal = "OW_TS_BASEDAY",
        HighDayLocal = "OW_TS_HIGHDAY", LinkedLocal = "OW_TS_LINKED", EffectTag = "OW_TOUCHSTONE";
    const int TurnUndead = 294, SkillConcentration = 1, SkillLore = 7;

    public enum Recharge { TurnUndead, Grapple, Climb, Pray, Decipher }

    public sealed record Site(int Id, string Name, Recharge Recharge, int Uses, bool Weekly = false);

    public static readonly Site[] Sites =
    [
        new(1, "Shrine at Kahar", Recharge.TurnUndead, 12),
        new(2, "Sunken City of Pazar", Recharge.Grapple, 4),
        new(3, "Healing Waters of Abu-Ima", Recharge.TurnUndead, 2, Weekly: true),
        new(4, "Pyramid of Amun-Re", Recharge.Climb, 6),
        new(5, "Crypt of Badr al-Mosak", Recharge.Pray, 2),
        new(6, "City of the Dead", Recharge.Decipher, 4, Weekly: true),
    ];

    public enum Error { None, Off, NoFeat, InCombat, Gold, Experience, Failed, NoLink, Used, NoUses, Concentration, Target }

    public static string Text(Error e) => e switch
    {
        Error.Off => "Touchstones need the tabletop rules.",
        Error.NoFeat => "You don't have the Touchstone feat.",
        Error.InCombat => "You can't do that while fighting.",
        Error.Gold => "You don't have the gold for the journey.",
        Error.Experience => "Forging the link would cost you a level.",
        Error.Failed => "You could not meet the site's demand; no link is forged.",
        Error.NoLink => "You are not linked to a touchstone.",
        Error.Used => "That ability is not ready again yet.",
        Error.NoUses => "No uses are left; return to the site.",
        Error.Concentration => "You lose your concentration.",
        Error.Target => "That is no target for this ability.",
        _ => "",
    };

    public static int FeatId(World w)
    {
        var t = w.Resources.TwoDA("feat");
        for (int i = t.RowCount - 1; i >= 0; i--)
            if (t.Get(i, "LABEL").Equals(FeatLabel, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    public static bool Has(World w, Creature c) => FeatId(w) is > 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    public static Site? Linked(Creature c, int link = 0) => Sites.FirstOrDefault(s => s.Id == c.Locals.Ints.GetValueOrDefault(At(SiteLocal, link)));

    /// <summary>The local of a link: the first keeps the bare name.</summary>
    public static string At(string local, int link) => link == 0 ? local : local + "_" + link;

    /// <summary>How many links the character may hold: one each time the feat was taken.</summary>
    public static int Links(World w, Creature c) => Math.Clamp(FeatId(w) is > 0 and var feat ? c.Feats.Count(f => f == feat) : 0, 1, Sites.Length);

    /// <summary>The link a journey to that site fills: the one already there, else a free one, else the one to give up.</summary>
    static int LinkFor(World w, Creature c, int site, int giveUp)
    {
        int links = Links(w, c);
        for (int i = 0; i < links; i++) if (Linked(c, i)?.Id == site) return i;
        for (int i = 0; i < links; i++) if (Linked(c, i) == null) return i;
        return Math.Clamp(giveUp, 0, links - 1);
    }

    static int Today(World w) => (int)w.Clock.DayNumber;

    static Error Common(World w, Creature c)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return Error.Off;
        if (c.IsDead || !Has(w, c)) return Error.NoFeat;
        return w.System<SkillSystem>().InCombat(c) ? Error.InCombat : Error.None;
    }

    // ------------------------------------------------------------------ the journey

    public static Error CheckTravel(World w, Creature c)
    {
        var error = Common(w, c);
        if (error != Error.None) return error;
        bool first = c.Locals.Ints.GetValueOrDefault(LinkedLocal) == 0;
        if (c.Gold < TravelGold + (first ? LinkGold : 0)) return Error.Gold;
        return first && c.Experience - LinkXp < ItemCrafting.XpFloor(w, c) ? Error.Experience : Error.None;
    }

    /// <summary>Travels to the site, tries its recharge condition and, meeting it, links and fills the uses.</summary>
    public static Error Travel(World w, Creature c, int id, int giveUp = 0)
    {
        var error = CheckTravel(w, c);
        if (error != Error.None) return error;
        if (Sites.FirstOrDefault(s => s.Id == id) is not { } site) return Error.NoLink;
        bool first = c.Locals.Ints.GetValueOrDefault(LinkedLocal) == 0;
        w.Inventory.ChangeGold(c, -TravelGold);
        if (w.AllObjects.OfType<Creature>().Count(p => p is { IsPC: true, HasPlayer: true }) <= 1)
            w.Clock.AddHours(24 * (TravelDays + (first ? 1 : 0)));
        if (!Meet(w, c, site)) return Error.Failed;
        if (first)
        {
            w.Inventory.ChangeGold(c, -LinkGold);
            CreatureRules.SetXP(w, c, c.Experience - LinkXp);
            c.Locals.Ints[LinkedLocal] = 1;
        }
        int link = LinkFor(w, c, site.Id, giveUp);
        Unlink(w, c, link);
        c.Locals.Ints[At(SiteLocal, link)] = site.Id;
        c.Locals.Ints[At(UsesLocal, link)] = site.Uses;
        c.Locals.Ints.Remove(At(HighDayLocal, link));
        if (site.Id == 6) Insight(w, c, link);
        return Error.None;
    }

    static bool Meet(World w, Creature c, Site site)
    {
        var dice = w.System<Combat.CombatSystem>().Dice;
        switch (site.Recharge)
        {
            case Recharge.TurnUndead:
                if (!CreatureRules.HasFeat(w, c, TurnUndead)) return false;
                CreatureRules.AdjustFeatUses(w, c, TurnUndead, -1);
                return true;
            case Recharge.Grapple:                                            // the genie of the lamp, grapple +11
                return dice.Roll(20) + CreatureRules.BaseAttackBonus(w, c) + CreatureRules.AbilityModifier(w, c, 0)
                    >= dice.Roll(20) + 11;
            case Recharge.Climb: return ForkClimb.Bonus(w, c) + 10 >= 15;
            case Recharge.Decipher: return CreatureRules.SkillRank(w, c, SkillLore) + dice.Roll(20) >= 35;
            default: return true;
        }
    }

    static void Unlink(World w, Creature c, int link)
    {
        var effects = w.System<EffectSystem>();
        string tag = At(EffectTag, link);
        foreach (var e in c.Effects.Where(e => e.Tag == tag).ToList()) effects.Remove(c, e);
    }

    // ------------------------------------------------------------------ the abilities

    /// <summary>The spells a site's ability copies (spells.2da labels), and the caster level for them.</summary>
    public static string[] BaseSpells(Site s) => s.Id switch
    {
        1 => ["Aid", "Cure_Moderate_Wounds", "Lesser_Restoration", "Remove_Paralysis"],
        3 => ["Cure_Critical_Wounds", "Remove_Disease"],
        _ => [],
    };

    static string[] HighSpells(Site s) => s.Id switch
    {
        3 => ["Raise_Dead"], 5 => ["Undeath_to_Death"], 6 => ["Mass_Charm"], _ => [],
    };

    static int SpellByLabel(World w, string label)
    {
        var t = w.Resources.TwoDA("spells");
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    static int ClericLevel(Creature c) => Math.Max(1, CreatureRules.EffectiveClassLevel(c, 2));
    static int CharacterLevel(Creature c) => Math.Max(1, c.Classes.Sum(k => k.Level));

    static bool Concentrates(World w, Creature c)
    {
        if (CreatureRules.SkillRank(w, c, SkillConcentration) + w.System<Combat.CombatSystem>().Dice.Roll(20) >= 15) return true;
        w.Output?.SendMessage(c, Text(Error.Concentration));
        return false;
    }

    /// <summary>The base ability, once a day. <paramref name="choice"/> picks among a site's spells.</summary>
    public static Error UseBase(World w, Creature c, int choice = 0, GameObject? target = null, int link = 0)
    {
        var error = Common(w, c);
        if (error == Error.InCombat) error = Error.None;
        if (error != Error.None) return error;
        if (Linked(c, link) is not { } site) return Error.NoLink;
        if (site.Id == 6) return Error.None;                                  // always on
        if (c.Locals.Ints.GetValueOrDefault(At(BaseDayLocal, link)) == Today(w) + 1) return Error.Used;
        var spells = BaseSpells(site);
        if (spells.Length > 0)
        {
            int spell = SpellByLabel(w, spells[Math.Clamp(choice, 0, spells.Length - 1)]);
            if (!ForkCastAs.Cast(w, c, spell, target ?? c, c.Location, ClericLevel(c))) return Error.Target;
        }
        else if (site.Id == 2) ForkSizeChange.Change(w, c, 1, 60f, c.Id, CharacterLevel(c));
        else if (Concentrates(w, c)) Stone(w, c, site, 3600f);               // away from the place: Concentration DC 15
        c.Locals.Ints[At(BaseDayLocal, link)] = Today(w) + 1;
        return Error.None;
    }

    /// <summary>The higher-order ability: one of the uses filled at the site.</summary>
    public static Error UseHigher(World w, Creature c, GameObject? target = null, int link = 0)
    {
        var error = Common(w, c);
        if (error == Error.InCombat) error = Error.None;
        if (error != Error.None) return error;
        if (Linked(c, link) is not { } site) return Error.NoLink;
        int uses = c.Locals.Ints.GetValueOrDefault(At(UsesLocal, link));
        if (uses < 1) return Error.NoUses;
        if (site.Weekly && c.Locals.Ints.GetValueOrDefault(At(HighDayLocal, link)) is > 0 and var last && Today(w) + 1 - last < 7) return Error.Used;
        switch (site.Id)
        {
            case 1: Provide(w, c); break;
            case 2: ForkSizeChange.Change(w, c, 1, 8 * 3600f, c.Id, CharacterLevel(c)); break;
            case 4: Stone(w, c, site, 24 * 3600f); break;
            default:
                int spell = SpellByLabel(w, HighSpells(site)[0]);
                if (!ForkCastAs.Cast(w, c, spell, target ?? c, c.Location, CharacterLevel(c))) return Error.Target;
                break;
        }
        c.Locals.Ints[At(UsesLocal, link)] = uses - 1;
        c.Locals.Ints[At(HighDayLocal, link)] = Today(w) + 1;
        return Error.None;
    }

    /// <summary>Create Food and Water: the character and the companions by them are fed and watered.</summary>
    static void Provide(World w, Creature c)
    {
        var weather = w.System<ForkWeatherSystem>();
        foreach (var o in Society.AssociateService.AllAssociates(w, c).Prepend(c).Where(o => o.Area == c.Area && !o.IsDead).ToList())
        {
            weather.Eat(o);
            weather.Drink(o);
        }
        w.Output?.SendMessage(c, "Food and clean water appear.");
    }

    static void Put(World w, Creature c, string type, float seconds, params int[] ints) => Put(w, c, EffectTag, type, seconds, ints);

    static void Put(World w, Creature c, string tag, string type, float seconds, int[] ints)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = tag };
        for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
        w.System<EffectSystem>().Apply(e, seconds > 0 ? k.Temporary : k.Permanent, c, seconds);
    }

    /// <summary>Amun-Re: temporary hit points equal to the character level. Badr al-Mosak: +4 on saves against death and
    /// negative energy (the book says necromancy and the special attacks of the undead).</summary>
    static void Stone(World w, Creature c, Site site, float seconds)
    {
        if (site.Id == 4) Put(w, c, "TEMPORARY_HITPOINTS", seconds, CharacterLevel(c));
        else
        {
            Put(w, c, "SAVING_THROW_INCREASE", seconds, 0, 4, 11);
            Put(w, c, "SAVING_THROW_INCREASE", seconds, 0, 4, 10);
        }
    }

    /// <summary>City of the Dead: +1 on every Charisma skill while linked.</summary>
    static void Insight(World w, Creature c, int link)
    {
        var skills = w.Resources.TwoDA("skills");
        for (int i = 0; i < skills.RowCount; i++)
            if (skills.Get(i, "KeyAbility").Equals("CHA", StringComparison.OrdinalIgnoreCase)) Put(w, c, At(EffectTag, link), "SKILL_INCREASE", 0, [i, 1]);
    }

    // ------------------------------------------------------------------ the handbook's menu

    /// <summary>The handbook's touchstone page: the engine asks with its own choice window. Client request "touchstone".</summary>
    [ClientRequest("touchstone")]
    static void OnMenu(Request r) => Menu(r.World, r.Player);

    public static void Menu(World w, Creature c)
    {
        void Say(Error e) { if (e != Error.None) w.Output?.SendMessage(c, Text(e)); }
        var common = Common(w, c);
        if (common is Error.Off or Error.NoFeat) { Say(common); return; }
        var options = new List<(string Text, Action Do)> { ("Travel to a touchstone", () => TravelMenu(w, c)) };
        void Abilities(int link, Site site)
        {
            var spells = BaseSpells(site);
            if (spells.Length > 0)
                foreach (var (label, i) in spells.Select((s, i) => (s, i)))
                    options.Add(($"Base ability: {label.Replace('_', ' ')}", () => Say(UseBase(w, c, i, null, link))));
            else if (site.Id != 6) options.Add(("Base ability", () => Say(UseBase(w, c, 0, null, link))));
            options.Add(("Higher ability", () => Say(UseHigher(w, c, null, link))));
        }
        void Show(string head) => ForkPrompt.Choose(w, c, head, options.Select(o => o.Text).ToList(), i => options[i].Do());
        string Head(int link, Site site) => $"{site.Name} ({c.Locals.Ints.GetValueOrDefault(At(UsesLocal, link))})";

        var held = Enumerable.Range(0, Links(w, c)).Where(n => Linked(c, n) != null).Select(n => (Link: n, Site: Linked(c, n)!)).ToList();
        if (held.Count == 1) { Abilities(held[0].Link, held[0].Site); Show(Head(held[0].Link, held[0].Site)); return; }
        // More than one link: pick the place first, then what to draw from it.
        foreach (var (link, site) in held)
            options.Add((site.Name, () =>
            {
                options.Clear();
                Abilities(link, site);
                Show(Head(link, site));
            }));
        Show("Touchstone");
    }

    static void TravelMenu(World w, Creature c)
    {
        var error = CheckTravel(w, c);
        if (error != Error.None) { w.Output?.SendMessage(c, Text(error)); return; }
        ForkPrompt.Choose(w, c, "Which touchstone? The journey takes three days and 100 gold.", Sites.Select(s => s.Name).ToList(), i =>
        {
            void Go(int giveUp)
            {
                var result = Travel(w, c, Sites[i].Id, giveUp);
                w.Output?.SendMessage(c, result == Error.None ? "The link is forged." : Text(result));
            }
            var held = Enumerable.Range(0, Links(w, c)).Select(n => Linked(c, n)).ToList();
            if (held.Count > 1 && held.All(h => h != null && h.Id != Sites[i].Id))
                ForkPrompt.Choose(w, c, "Which link will you give up for it?", held.Select(h => h!.Name).ToList(), Go);
            else Go(0);
        });
    }
}
