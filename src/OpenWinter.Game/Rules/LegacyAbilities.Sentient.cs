using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 718, SCRIPT code "sentient": an intelligent legacy item (DMG p.268-272). The table's number is two of Intelligence,
/// Wisdom and Charisma, the third is 10; by it the item speaks and senses (table 7-30: 13 empathy, sight and hearing 60 feet;
/// 16 speech and reading, darkvision 60 feet; 19 speech and telepathy, every language, darkvision 120 feet and blindsense).
/// It wakes with its first wearer's alignment. Its Ego adds up by the book (enhancement and other special bonuses, telepathy,
/// reading, the ability modifiers). A wearer whose alignment doesn't suit it bears negative levels while wearing it (1; 2 at
/// Ego 20, 3 at 30) and once a day makes a Will save against its Ego, or the item has the upper hand for a day and refuses
/// to be used. It warns its wearer of an enemy it senses and the wearer doesn't see. All of it is item locals, saved with it.
/// </summary>
public static partial class LegacyAbilities
{
    public const string ItemIntLocal = "OW_ITEM_INT", ItemWisLocal = "OW_ITEM_WIS", ItemChaLocal = "OW_ITEM_CHA";
    /// <summary>The item's alignment: law 1 lawful, 2 neutral, 3 chaotic; good 1 good, 2 neutral, 3 evil.</summary>
    public const string ItemLawLocal = "OW_ITEM_LAW", ItemGoodLocal = "OW_ITEM_GOOD";
    public const string ItemEgoLocal = "OW_ITEM_EGO";
    /// <summary>On the item (floats, game time): until when it has the upper hand, and when the wearer is tried again.</summary>
    public const string ItemMasterLocal = "OW_ITEM_MASTER", ItemTriedLocal = "OW_ITEM_TRIED", ItemWarnedLocal = "OW_ITEM_WARNED";
    /// <summary>On the creature: 1 while it wears a sentient item.</summary>
    public const string SentientLocal = "OW_LEG_SENTIENT";
    public const string EgoTag = "OW_LEGACY_EGO";
    public const string Refused = "Your legacy item refuses you.";

    static int Side(int value) => value >= 70 ? 1 : value <= 30 ? 3 : 2;

    /// <summary>The item wakes: its three scores (the one that is 10 is chosen once), alignment and Ego.</summary>
    static void Wake(World w, Creature c, Item item, int score)
    {
        if (item.Locals.Ints.GetValueOrDefault(ItemIntLocal) == 0)
        {
            int low = Random.Shared.Next(3);
            Keep(item, ItemIntLocal, low == 0 ? 10 : score);
            Keep(item, ItemWisLocal, low == 1 ? 10 : score);
            Keep(item, ItemChaLocal, low == 2 ? 10 : score);
            Keep(item, ItemLawLocal, Side(c.LawfulChaotic));
            Keep(item, ItemGoodLocal, Side(c.GoodEvil));
            var s = item.Locals.Ints;
            string law = s[ItemLawLocal] == 1 ? "守序" : s[ItemLawLocal] == 3 ? "混乱" : "中立";
            string good = s[ItemGoodLocal] == 1 ? "善良" : s[ItemGoodLocal] == 3 ? "邪恶" : "中立";
            string talk = score >= 19 ? "说话与心灵感应" : score >= 15 ? "说话与阅读" : "同感";
            string sense = score >= 19 ? "120 尺黑暗视觉、盲感与听觉" : score >= 15 ? "60 尺黑暗视觉与听觉" : "60 尺视觉与听觉";
            Keep(item, ItemEgoLocal, Ego(w, item, score));
            Tell(w, c, item, $"苏醒了：智力 {s[ItemIntLocal]}、感知 {s[ItemWisLocal]}、魅力 {s[ItemChaLocal]}，{law}{good}，沟通：{talk}，感官：{sense}，自我意识 {s[ItemEgoLocal]}。");
        }
        else Keep(item, ItemEgoLocal, Ego(w, item, score));
    }

    /// <summary>The item's Ego (DMG p.271).</summary>
    public static int Ego(World w, Item item, int score)
    {
        int enhancement = 0, special = 0;
        foreach (var p in item.Properties)
            if (p.Type == CombatK.IpEnhancement) enhancement = Math.Max(enhancement, CreatureRules.PropertyValue(w, p));
            else special++;
        int telepathy = score >= 19 ? 1 : 0, reading = score >= 19 ? 2 : score >= 15 ? 1 : 0;   // reading, then read magic
        return enhancement + special + telepathy + reading + 2 * ((score - 10) / 2);
    }

    static void Tell(World w, Creature c, Item item, string words) =>
        w.Output?.SendMessage(c, $"〔{item.DisplayName(w.Resources.Talk)}〕{words}");

    /// <summary>Whether the wearer's alignment suits the item: the same, or (CN, NE, LN, NG) its part that isn't neutral.</summary>
    public static bool Suits(Item item, Creature c)
    {
        int law = item.Locals.Ints.GetValueOrDefault(ItemLawLocal), good = item.Locals.Ints.GetValueOrDefault(ItemGoodLocal);
        if (law == 0) return true;
        if ((law == 2) != (good == 2))
            return law == 2 ? Side(c.GoodEvil) == good : Side(c.LawfulChaotic) == law;
        return Side(c.LawfulChaotic) == law && Side(c.GoodEvil) == good;
    }

    public static bool Dominates(World w, Item item) => item.Locals.Floats.GetValueOrDefault(ItemMasterLocal) > Now(w);

    /// <summary>Called as the worn item's lasting abilities are set.</summary>
    static void Awaken(World w, Creature c, Item? item, List<Entry> worn)
    {
        int score = item == null ? 0 : worn.Where(e => e.Ability.Kind == "SCRIPT" && e.Ability.Param1 == "sentient")
            .Select(e => Number(e.Ability.Param2, 13)).DefaultIfEmpty(0).Max();
        if (score > 0) Wake(w, c, item!, score);
        Set(w, c, SentientLocal, score);
        Mind(w, c);
    }

    /// <summary>Once a round: the negative levels, the clash of wills and the warnings of a worn sentient item.</summary>
    public static void Mind(World w, Creature c)
    {
        var item = Flag(c, SentientLocal) > 0 ? c.Equipment.Values.FirstOrDefault(i => i.Locals.Ints.GetValueOrDefault(ItemIntLocal) > 0) : null;
        var effects = w.System<EffectSystem>();
        int ego = item?.Locals.Ints.GetValueOrDefault(ItemEgoLocal) ?? 0;
        int owed = item == null || Suits(item, c) ? 0 : ego >= 30 ? 3 : ego >= 20 ? 2 : 1;
        int borne = c.Effects.Where(e => e.Tag == EgoTag).Sum(e => e.Ints[0]);
        if (owed != borne)
        {
            effects.RemoveWhere(c, e => e.Tag == EgoTag);
            if (owed > 0)
            {
                var k = EffectConstants.Of(w);
                var level = new Effect { Type = CombatK.EffectNegativeLevel, SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = EgoTag };
                level.Ints[0] = owed;
                effects.Apply(level, k.Permanent, c, 0);
            }
        }
        if (item == null) return;
        float day = Hours(w, 24);
        if (owed > 0 && item.Locals.Floats.GetValueOrDefault(ItemTriedLocal) <= Now(w))
        {
            item.Locals.Floats[ItemTriedLocal] = Now(w) + day;
            item.Locals.Touch(ItemTriedLocal);
            if (CreatureRules.RollSave(w, c, 3, ego) == CreatureRules.SaveFailed)
            {
                item.Locals.Floats[ItemMasterLocal] = Now(w) + day;
                item.Locals.Touch(ItemMasterLocal);
                Tell(w, c, item, "占了上风，一天之内不听你使唤。");
            }
        }
        Warn(w, c, item);
    }

    static void Warn(World w, Creature c, Item item)
    {
        if (c.Area == null || item.Locals.Floats.GetValueOrDefault(ItemWarnedLocal) > Now(w)) return;
        int score = Flag(c, SentientLocal);
        float range = (score >= 19 ? 120 : 60) * 0.3048f;
        var unseen = c.Area.Objects.OfType<Creature>().FirstOrDefault(o => o != c && !o.IsDead && !o.IsDestroyed
            && System.Numerics.Vector3.Distance(o.Position, c.Position) <= range && w.Factions.IsEnemy(o, c)
            && !CombatVision.CanSee(w, c, o)
            && (score >= 19 || !o.Effects.Any(e => e.Type is CombatK.EffectInvisibility or CombatK.EffectImprovedInvisibility)));
        if (unseen == null) return;
        item.Locals.Floats[ItemWarnedLocal] = Now(w) + 60;
        item.Locals.Touch(ItemWarnedLocal);
        Tell(w, c, item, score >= 15 ? "小心，附近有你没看见的敌人。" : "传来一阵强烈的不安。");
    }
}
