using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 708, Simulacrum (PHB p.279): a duplicate of a creature with half its levels and Hit Dice (each class halved, rounded
/// down, at least one level in all) and the hit points, feats, skill ranks and spells that go with them. It has the original's
/// looks and its equipment without any magic, nothing in its pack, serves its maker as a henchman (so party control commands
/// it; it takes no summoning slot), never gains a level, and at 0 hit points turns to snow: no body, no raising. A saved game
/// keeps it as any henchman. Without a level history (a monster from a blueprint) the classes, hit points, skill ranks and the
/// general feats of the lost Hit Dice are cut back instead.
/// </summary>
public static class ForkSimulacrum
{
    public const string Local = "OW_SIMULACRUM";

    static readonly (string Event, string Script)[] HenchmanScripts =
    {
        ("ScriptAttacked", "nw_ch_ac5"), ("ScriptDamaged", "nw_ch_ac6"), ("ScriptDialogue", "nw_ch_ac4"), ("ScriptDisturbed", "nw_ch_ac8"),
        ("ScriptEndRound", "nw_ch_ac3"), ("ScriptHeartbeat", "nw_ch_ac1"), ("ScriptOnBlocked", "nw_ch_ace"), ("ScriptOnNotice", "nw_ch_ac2"),
        ("ScriptRested", "nw_ch_aca"), ("ScriptSpellAt", "nw_ch_acb"), ("ScriptUserDefine", "nw_ch_acd"),
    };

    public static bool Is(Creature c) => c.Locals.Ints.GetValueOrDefault(Local) > 0;

    /// <summary>The levels each class of a copy has, in the original's class order.</summary>
    public static int[] Halved(Creature original)
    {
        var levels = original.Classes.Select(c => c.Level / 2).ToArray();
        if (levels.Length > 0 && levels.Sum() == 0) levels[0] = 1;
        return levels;
    }

    /// <summary>The Hit Dice a copy of <paramref name="original"/> would have (what the spell's ruby and experience are reckoned by).</summary>
    public static int HitDice(Creature original) => Halved(original).Sum();

    /// <summary>
    /// Makes the copy at <paramref name="at"/> serving <paramref name="master"/>. Null: no such place, a dead original, a copy of a
    /// copy's remains, or one with more Hit Dice than twice <paramref name="casterLevel"/>.
    /// </summary>
    public static Creature? Create(World w, Creature original, Location at, Creature master, int casterLevel)
    {
        if (original.IsDead || original.IsDestroyed || original.Classes.Count == 0 || original.TotalLevel > 2 * casterLevel) return null;
        if (w.Get(at.Area) is not Areas.Area area) return null;
        if (ObjectSerializer.ToBytes(w, original, saveObjectState: true) is not { } data
            || ObjectSerializer.FromBytes(w, data, at, null, loadObjectState: true) is not Creature copy) return null;

        var effects = w.System<EffectSystem>();
        effects.EndPolymorphNow(copy);
        effects.RemoveWhere(copy, _ => true, includeHidden: false);
        copy.Locals.Ints.Clear(); copy.Locals.Floats.Clear(); copy.Locals.Strings.Clear(); copy.Locals.Objects.Clear(); copy.Locals.Locations.Clear();
        foreach (var key in copy.Locals.Jsons.Keys.ToList()) copy.Locals.Jsons.Remove(key);
        copy.Name = original.Name.Clone();
        foreach (var item in copy.Inventory.ToList()) w.Destroy(item);
        copy.Inventory.Clear();
        foreach (var item in copy.Equipment.Values)
        {
            item.Properties.Clear();   // the look only: no magic is copied
            item.Droppable = false;
        }
        copy.Gold = 0;
        copy.Experience = 0;

        Weaken(w, copy, original);

        foreach (var (name, script) in HenchmanScripts) copy.Scripts[name] = script;
        copy.Scripts.Remove("ScriptDeath");
        copy.Scripts.Remove("ScriptSpawn");
        copy.Lootable = false;
        copy.IsRaiseable = false;
        copy.Plot = false;
        copy.Locals.Ints[Local] = 1;
        copy.Locals.Touch(Local);

        var pos = at.Position;
        if (area.Walkmesh.GroundHeight(pos.X, pos.Y, pos.Z, 2f) is { } z) pos.Z = z;
        if (copy.Area == null) w.AddToArea(copy, area, pos, at.FacingDegrees * MathF.PI / 180f);
        CreatureRules.SyncHitPoints(w, copy);
        copy.CurrentHitPoints = CreatureRules.MaxHitPoints(w, copy);
        AssociateService.Add(w, master, copy, AssociateService.Henchman);
        w.MarkChanged(copy);
        return copy;
    }

    static void Weaken(World w, Creature copy, Creature original)
    {
        var want = original.Classes.Zip(Halved(original), (c, level) => (c.Class, level)).ToDictionary(x => x.Class, x => x.level);
        int before = copy.TotalLevel;
        // Levels with a history come off newest first, each taking what it gave.
        var history = copy.Template.GetList("LvlStatList");
        if (history.Count == before)
            for (int at = history.Count - 1; at >= 0; at--)
            {
                int cls = (int)history[at].GetInt("LvlStatClass");
                if (copy.Classes.FirstOrDefault(c => c.Class == cls) is { } cc && cc.Level > want.GetValueOrDefault(cls))
                    CreatureRules.RemoveLevelAt(w, copy, at);
            }
        int left = copy.TotalLevel;
        // What had no history (or would not come off): the class levels themselves, and a share of the rest.
        foreach (var cc in copy.Classes.ToList())
        {
            int level = want.GetValueOrDefault(cc.Class);
            if (cc.Level <= level) continue;
            cc.Level = level;
            if (level <= 0) copy.Classes.Remove(cc);
        }
        int now = copy.TotalLevel;
        if (now >= left) return;
        CreatureRules.MaxHitPoints(w, original);
        copy.BaseHitPoints = Math.Max(1, copy.BaseHitPoints * now / Math.Max(1, left));
        for (int i = 0; i < copy.Skills.Length; i++) copy.Skills[i] = Math.Min(copy.Skills[i] * now / Math.Max(1, left), now + 3);
        for (int spare = left / 3 - now / 3; spare > 0 && copy.Feats.Count > 0; spare--) copy.Feats.RemoveAt(copy.Feats.Count - 1);
        w.MarkChanged(copy);
    }

    /// <summary>A copy at 0 hit points: snow. It goes once its death has been dealt with.</summary>
    public static void Died(World w, Creature c)
    {
        if (!Is(c)) return;
        w.After(0, () =>
        {
            if (c.IsDestroyed) return;
            if (w.Get<Creature>(c.Master) is { } master)
            {
                w.Output?.SendMessage(master, $"{c.DisplayName(w.Resources.Talk)}化成了一堆冰雪。");
                AssociateService.Remove(w, master, c);
            }
            foreach (var item in c.Equipment.Values.Concat(c.Inventory).ToList()) w.Destroy(item);
            c.Equipment.Clear(); c.Inventory.Clear();
            w.Destroy(c);
        });
    }
}
