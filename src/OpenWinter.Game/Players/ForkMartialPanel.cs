using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Players;

/// <summary>
/// What a client needs for the native martial choices (<see cref="ForkMartial"/>, system MARTIAL, A15). Protocol in
/// 專案資料/a15_tob/協定-九劍原生.md. Using one of the entry feats while the system is on sends "martial-open" {kind, class?}
/// and a "martial-state" in place of PRC8's conversation; each request is answered with "martial-result" {op, code} (code:
/// <see cref="ForkMartial.Error"/>, 0 done) and a fresh state. Nothing here changes a rule: every press goes through ForkMartial.
/// </summary>
public static class ForkMartialPanel
{
    public const string OpenKind = "martial-open", StateKind = "martial-state", ResultKind = "martial-result";

    /// <summary>
    /// Use-feat: a feat that opened one of PRC8's martial conversations opens the native panel instead (true: handled).
    /// Kinds: sudden, renew, aptitude, eternal, jpm (with ability wrath/mystic/firebird or "" to pick), adaptive (Adaptive
    /// Style mid-encounter: the spellbook's readying page), recover (a swordsage's recovery: the spellbook, a maneuver to pick).
    /// </summary>
    public static bool Entered(World w, Creature c, int feat)
    {
        if (!ForkMartial.On(w)) return false;
        int spell = w.Resources.TwoDA("feat").GetInt(feat, "SPELLID", -1);
        (string Kind, string Ability, int Class)? open = feat switch
        {
            ForkMartial.FeatSuddenRecovery => ("sudden", "", 0),
            ForkMartial.FeatPsychicRenewal => ("renew", "", 0),
            ForkMartial.FeatWeaponAptitude => ("aptitude", "", 0),
            ForkMartial.FeatEternalTraining => ("eternal", "", 0),
            _ => spell switch
            {
                ForkMartial.SpellEternalSelect => ("eternal", "", 0),
                ForkMartial.SpellJpmSelect => ("jpm", "", 0),
                ForkMartial.SpellArcaneWrath => ("jpm", "wrath", 0),
                ForkMartial.SpellMysticPhoenixAugmented => ("jpm", "mystic", 0),
                ForkMartial.SpellFirebirdAugmented => ("jpm", "firebird", 0),
                _ => null,
            },
        };
        if (open is null)
            foreach (int cls in PrcManeuvers.Classes)
            {
                if (!PrcManeuvers.Exists(w, cls) || CreatureRules.ClassLevel(c, cls) <= 0) continue;
                var (ready, recover) = PrcManeuvers.Controls(w, cls);
                if (feat == ready && feat > 0 && c.InCombat && PrcManeuvers.HasAdaptiveStyle(w, c)) open = ("adaptive", "", cls);
                else if (feat == recover && feat > 0 && cls == ForkMartial.ClassSwordsage) open = ("recover", "", cls);
            }
        if (open is not { } o) return false;
        w.Output?.Notify(OpenKind, c, new { kind = o.Kind, ability = o.Ability, @class = o.Class }, c);
        w.Output?.Notify(StateKind, c, State(w, c), c);
        return true;
    }

    /// <summary>Everything the panel shows; see the protocol file for the fields.</summary>
    public static object State(World w, Creature c)
    {
        var classes = new List<object>();
        foreach (int cls in PrcManeuvers.Classes)
        {
            if (!PrcManeuvers.Exists(w, cls) || CreatureRules.ClassLevel(c, cls) <= 0) continue;
            var expended = PrcManeuvers.Expended(w, c, cls);
            classes.Add(new
            {
                @class = cls,
                expended = PrcManeuvers.Readied(w, c, cls).Where(expended.Contains)
                    .Select(s => new { spell = s, level = ManeuverLearning.Entry(w, cls, s)?.Level ?? 0, name = SpellName(w, s) }).ToList(),
            });
        }
        var races = w.Resources.TwoDA("racialtypes");
        var raceList = new List<object>();
        for (int r = 0; r < races.RowCount; r++)
            if (!races.IsEmpty(r, "Label") && races.GetInt(r, "PlayerRace", 0) is >= 0 && races.GetInt(r, "Name", -1) is >= 0 and var strref)
                raceList.Add(new { race = r, name = w.Resources.TlkString((uint)strref) });
        var weapons = ForkMartial.AptitudeWeapons(w, c).Select(b => new
        {
            baseItem = b,
            name = BaseName(w, b),
            feats = ForkMartial.OwnWeaponFeats(w, c, b).Select(f => new { column = f.Column, feat = f.Feat }).ToList(),
        }).ToList();
        var carried = w.Inventory.AllItems(c).Where(i => !i.IsDestroyed && w.Resources.TwoDA("baseitems").GetInt(i.BaseItem, "WeaponType", 0) > 0)
            .Select(i => i.BaseItem).Distinct().Select(b => new { baseItem = b, name = BaseName(w, b) }).ToList();
        return new
        {
            on = ForkMartial.On(w),
            classes,
            sudden = new { has = CreatureRules.HasFeat(w, c, ForkMartial.FeatSuddenRecovery, ignoreUses: true), used = c.Locals.Ints.GetValueOrDefault(ForkMartial.SuddenUsed) != 0 },
            renew = new { has = CreatureRules.HasFeat(w, c, ForkMartial.FeatPsychicRenewal, ignoreUses: true), focus = PsionicFocus.Has(c), points = Combat.SoulknifeRules.PowerPoints(w, c) },
            aptitude = new
            {
                has = CreatureRules.HasFeat(w, c, ForkMartial.FeatWeaponAptitude, ignoreUses: true),
                used = c.Locals.Ints.GetValueOrDefault(ForkMartial.AptitudeUsed) != 0,
                inCombat = c.InCombat,
                weapons,
                carried,
            },
            eternal = new
            {
                level = CreatureRules.ClassLevel(c, ForkMartial.ClassEternalBlade),
                usesLeft = ForkMartial.EternalUsesLeft(w, c),
                encounterUsed = c.Locals.Ints.GetValueOrDefault(ForkMartial.EternalEncounter) != 0,
                bonus = Math.Max(0, CreatureRules.AbilityModifier(w, c, NwRules.AbilityInt)),
                lent = c.Locals.Ints.GetValueOrDefault(ForkMartial.EternalTemp),
                races = raceList,
                maneuvers = ForkMartial.EternalManeuvers(w, c).OrderBy(p => p.Key)
                    .SelectMany(p => p.Value.Select(s => new { spell = s, level = p.Key, name = SpellName(w, s) })).ToList(),
            },
            jpm = new
            {
                level = CreatureRules.ClassLevel(c, ForkMartial.ClassJadePhoenixMage),
                mystic = c.Locals.Ints.GetValueOrDefault(ForkMartial.MysticOn) != 0,
                firebird = c.Locals.Ints.GetValueOrDefault(ForkMartial.FirebirdOn) != 0,
                wrathReady = c.Locals.Ints.GetValueOrDefault(ForkMartial.WrathLocal),
                fuel = ForkMartial.ArcaneFuel(w, c).Select(f => new { @class = f.Class, level = f.Level, count = f.Count }).ToList(),
            },
        };
    }

    static string SpellName(World w, int spell) =>
        w.Resources.TwoDA("spells").GetInt(spell, "Name", -1) is >= 0 and var s ? w.Resources.TlkString((uint)s) : spell.ToString();

    static string BaseName(World w, int baseItem) =>
        w.Resources.TwoDA("baseitems").GetInt(baseItem, "Name", -1) is >= 0 and var s ? w.Resources.TlkString((uint)s) : baseItem.ToString();

    static void Result(World w, Creature c, string op, ForkMartial.Error code)
    {
        w.Output?.Notify(ResultKind, c, new { op, code = (int)code }, c);
        w.Output?.Notify(StateKind, c, State(w, c), c);
        if (code == ForkMartial.Error.None) w.System<AbilitiesFeed>().Soon(c);
    }

    static bool Able(Request r) => !r.Player.IsDead && r.Player.Commandable && r.Player.Area != null;

    [ClientRequest("martial-state")]
    static void Ask(Request r) => r.World.Output?.Notify(StateKind, r.Player, State(r.World, r.Player), r.Player);

    /// <summary>Sudden Recovery: {class, spell}.</summary>
    [ClientRequest("martial-sudden")]
    static void Sudden(Request r)
    {
        if (!Able(r)) return;
        Result(r.World, r.Player, "sudden", ForkMartial.SuddenRecovery(r.World, r.Player, r.Int("class", -1), r.Int("spell", -1)));
    }

    /// <summary>Psychic Renewal: {class, spell}.</summary>
    [ClientRequest("martial-renew")]
    static void Renew(Request r)
    {
        if (!Able(r)) return;
        Result(r.World, r.Player, "renew", ForkMartial.PsychicRenewal(r.World, r.Player, r.Int("class", -1), r.Int("spell", -1)));
    }

    /// <summary>Weapon Aptitude: {from, to} (base items).</summary>
    [ClientRequest("martial-aptitude")]
    static void Aptitude(Request r)
    {
        if (!Able(r)) return;
        Result(r.World, r.Player, "aptitude", ForkMartial.WeaponAptitude(r.World, r.Player, r.Int("from", -1), r.Int("to", -1)));
    }

    /// <summary>Eternal Training: {race} for the insight bonus, or {spell} for a lent maneuver.</summary>
    [ClientRequest("martial-eternal")]
    static void Eternal(Request r)
    {
        if (!Able(r)) return;
        var code = r.Element("spell") != null
            ? ForkMartial.EternalManeuver(r.World, r.Player, r.Int("spell", -1))
            : ForkMartial.EternalRace(r.World, r.Player, r.Int("race", -1));
        Result(r.World, r.Player, "eternal", code);
    }

    /// <summary>Jade phoenix mage: {ability: "wrath"|"mystic"|"firebird", class, level}.</summary>
    [ClientRequest("martial-jpm")]
    static void Jpm(Request r)
    {
        if (!Able(r)) return;
        var ability = r.Str("ability") switch
        {
            "wrath" => ForkMartial.JpmAbility.Wrath,
            "mystic" => ForkMartial.JpmAbility.Mystic,
            "firebird" => ForkMartial.JpmAbility.Firebird,
            _ => (ForkMartial.JpmAbility)0,
        };
        Result(r.World, r.Player, "jpm", ForkMartial.JadePhoenix(r.World, r.Player, ability, r.Int("class", -1), r.Int("level", -1)));
    }
}
