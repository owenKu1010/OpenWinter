using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    /// <summary>
    /// Whether a feat that works as a switch is on now, and a short line on how it stands, for the action bar: a war chanter's song
    /// (tabletop rules) and who hears it, a Sudden feat that waits on the next spell, Flurry of Strikes, which end of a double weapon
    /// the extra attacks use, dropping the weapon on a failed trip, the bear form the warrior is in, the kensai's Power Surge and the class switches of <see cref="Switches"/>.
    /// Feats that aren't switches give (false, "").
    /// </summary>
    public static (bool On, string State, string[] Args) FeatState(World w, Creature pc, int feat)
    {
        var ints = pc.Locals.Ints;
        foreach (var s in WarSongs)
        {
            if (s.Feat != feat) continue;
            if (!ForkClassRules.Pnp(w) || ints.GetValueOrDefault("WC" + s.Spell + "ON") == 0) return (false, "", []);
            string heard = ints.GetValueOrDefault("WC" + s.Spell + "N").ToString();
            return s.Best
                ? (true, "Singing: {0} listeners, best base attack +{1}", [heard, ints.GetValueOrDefault("WC" + s.Spell + "BEST").ToString()])
                : (true, "Singing: {0} listeners", [heard]);
        }
        foreach (var s in Sudden)
            if (s.Feat == feat)
                return (ints.GetValueOrDefault(ForkMetaMagic.SuddenLocal) & s.Bit) != 0 ? (true, "Waits on your next spell", []) : (false, "", []);
        foreach (var s in ClassSwitches)
        {
            if (s.Feat != feat) continue;
            var now = s.State(pc);
            return (now.On, now.Value, []);
        }
        switch (feat)
        {
            case FeatEwmFlurry:
                if (!pc.ActionModes.Contains(CombatK.ModeFlurry)) return (false, "", []);
                return ForkClassRules.StrikesFlurry(w, pc, pc.Equipment.GetValueOrDefault(EquipSlot.RightHand))
                    ? (true, "On: one more attack, every attack at -2", []) : (true, "On, but not with the weapon in your hand", []);
            case FeatOtherEnd:
                if (!ForkClassRules.Pnp(w)) return (false, "", []);
                return ints.GetValueOrDefault(ForkClassRules.EndLocal) == 1 ? (true, "Extra attacks and throws use the other end", [])
                    : (false, "Extra attacks and throws use this end", []);
            case FeatTripDrop:
                return ints.GetValueOrDefault(ForkClassRules.TripDropLocal) != 0 ? (true, "You drop it instead of being tripped back", [])
                    : (false, "You keep it and may be tripped back", []);
            case ForkCompanion.FeatShareSpells:   // the dragonkith's panel has its row; classic rules share always
                return !ForkClassRules.Pnp(w) || ints.GetValueOrDefault(ForkCompanion.ShareOffLocal) == 0 ? (true, "On", []) : (false, "Off", []);
            case FeatKensaiSurge:
                return pc.Effects.Any(e => e.Tag == KsSurgeTag && e.ExpiresAt > w.Time) ? (true, "Power Surge (+8 Strength) is on", []) : (false, "", []);
        }
        foreach (var f in BearForms)
        {
            if (f.Feat != feat) continue;
            // The form the warrior is in is the one whose feat cast the polymorph effect it wears.
            int spell = w.Resources.TwoDA("feat").GetInt(feat, "SPELLID", -1);
            bool inIt = pc.PolymorphForm is { } form && spell >= 0
                && pc.Effects.Any(e => e.UniqueId == form.EffectId && e.SpellId == spell);
            return inIt ? (true, "In this form", []) : (false, "", []);
        }
        return (false, "", []);
    }
}
