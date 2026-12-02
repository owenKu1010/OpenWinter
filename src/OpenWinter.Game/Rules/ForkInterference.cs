using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// An aura that makes others near it pass a check to cast or perform (PnP rules only): Complete Arcane's seeker of the
/// song (dirge of discord against a caster's Concentration, requiem against another's song), Book of Exalted Deeds'
/// starsinger's holy voice (evil creatures need Concentration DC 15 + spell level), and the like.
/// <para>
/// A script registers it on an object by tag: radius (feet), what it disturbs (1 spells and spell-like abilities, 2
/// performances, 3 both), whom (0 every other creature, 1 its enemies, 2 evil creatures), the skill the disturbed one
/// rolls, a DC, whether the spell's level is added, the skill the aura's owner rolls against it (its roll is added to
/// the DC; -1 for none), and whether only creatures that can hear are disturbed. The engine asks once as conjuring ends,
/// after the counterspell and before the spell takes effect; failing loses the spell, with a message to the caster.
/// Performances are asked by their scripts (<see cref="Check"/> with kind 2).
/// </para>
/// It is kept in the owner's locals, so it is saved with it; the owner has to stand within the radius and be alive.
/// </summary>
public static class ForkInterference
{
    public const string LocalTags = "OW_INTERF_TAGS", LocalPrefix = "OW_INTERF_";
    /// <summary>NWNX event on the disturbed creature before the check: TAG, SOURCE, KIND, SPELL_ID, DC. Skipping it lets it through.</summary>
    public const string Event = "OW_ON_INTERFERE";
    public const int KindSpell = 1, KindPerform = 2;
    public const int WhoAll = 0, WhoEnemies = 1, WhoEvil = 2;
    const float Foot = 0.3048f;

    public sealed class Aura
    {
        public string Tag = "";
        public float Feet = 30;
        public int Kinds = KindSpell, Who = WhoAll, Skill = 1, Dc = 15, Opposed = -1;
        public bool AddLevel, Hearing;

        public string Text() => string.Join('|', new[] { Kinds, Who, Skill, Dc, AddLevel ? 1 : 0, Opposed, Hearing ? 1 : 0 }
            .Select(v => v.ToString(CultureInfo.InvariantCulture)).Prepend(Feet.ToString("R", CultureInfo.InvariantCulture)));

        public static Aura? Parse(string tag, string? text)
        {
            var p = (text ?? "").Split('|');
            if (p.Length < 8) return null;
            int I(int i) => int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
            return new Aura
            {
                Tag = tag, Feet = float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 30,
                Kinds = I(1), Who = I(2), Skill = I(3), Dc = I(4), AddLevel = I(5) != 0, Opposed = I(6), Hearing = I(7) != 0,
            };
        }
    }

    static string Clean(string tag) => tag.Replace("|", "");

    public static List<string> Tags(GameObject o) =>
        (o.Locals.Strings.GetValueOrDefault(LocalTags) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>Gives the object the aura, in place of one of the same tag. False with an empty tag or nothing disturbed.</summary>
    public static bool Add(GameObject owner, Aura a)
    {
        a.Tag = Clean(a.Tag);
        if (a.Tag.Length == 0 || (a.Kinds & (KindSpell | KindPerform)) == 0) return false;
        var tags = Tags(owner);
        if (!tags.Contains(a.Tag)) tags.Add(a.Tag);
        owner.Locals.Strings[LocalTags] = string.Join('|', tags);
        owner.Locals.Strings[LocalPrefix + a.Tag] = a.Text();
        return true;
    }

    /// <summary>Takes the aura of the tag away, or every one with "". True when one went.</summary>
    public static bool Remove(GameObject owner, string tag)
    {
        var tags = Tags(owner);
        var gone = tag.Length == 0 ? tags.ToList() : tags.Where(t => t == Clean(tag)).ToList();
        foreach (string t in gone) { owner.Locals.Strings.Remove(LocalPrefix + t); tags.Remove(t); }
        if (tags.Count == 0) owner.Locals.Strings.Remove(LocalTags);
        else owner.Locals.Strings[LocalTags] = string.Join('|', tags);
        return gone.Count > 0;
    }

    public static Aura? Get(GameObject owner, string tag) => Aura.Parse(Clean(tag), owner.Locals.Strings.GetValueOrDefault(LocalPrefix + Clean(tag)));

    /// <summary>
    /// The creature casts (kind 1, with the spell and its level) or performs (kind 2): every aura around it that reaches
    /// it asks its check. True when one failed (the spell or performance is lost). Always false under the classic rules.
    /// </summary>
    public static bool Check(World w, Creature c, int kind, int spell = -1, int spellLevel = 0)
    {
        if (c.Area == null || !Combat.ForkClassRules.Pnp(w)) return false;
        foreach (var owner in c.Area.Objects.ToList())
        {
            if (owner == c || !owner.Locals.Strings.ContainsKey(LocalTags) || owner is Creature { IsDead: true }) continue;
            foreach (string tag in Tags(owner))
            {
                if (Get(owner, tag) is not { } a || (a.Kinds & kind) == 0) continue;
                if (Vector3.Distance(owner.Position, c.Position) > a.Feet * Foot) continue;
                if (!Reaches(w, owner, c, a)) continue;
                int dc = a.Dc + (a.AddLevel ? Math.Max(0, spellLevel) : 0);
                if (a.Opposed >= 0 && owner is Creature singer) dc += Random.Shared.Next(20) + 1 + Math.Max(0, CreatureRules.SkillRank(w, singer, a.Opposed));
                var ev = NwnxEvent.Begin(w, Event, c);
                if (ev != null && ev.Add("TAG", tag).Add("SOURCE", owner).Add("KIND", kind).Add("SPELL_ID", spell).Add("DC", dc).Fire()) continue;
                if (CreatureRules.SkillCheck(w, c, a.Skill, dc, versus: owner)) continue;
                if (c.IsPC) w.Output?.SendMessage(c, kind == KindSpell ? "Your spell is disrupted by a nearby power." : "Your performance is disrupted by a nearby power.");
                return true;
            }
        }
        return false;
    }

    static bool Reaches(World w, GameObject owner, Creature c, Aura a)
    {
        if (a.Hearing && (EffectQueries.Has(c, EffectConstants.Of(w)["EFFECT_TYPE_DEAF"]) || EffectQueries.Has(c, EffectConstants.Of(w)["EFFECT_TYPE_SILENCE"])))
            return false;
        return a.Who switch
        {
            WhoEnemies => w.Factions.ReputationOf(owner, c) is var r && r >= 0 && r <= FactionTable.HostileTo,
            WhoEvil => c.GoodEvil <= 30,
            _ => true,
        };
    }
}
