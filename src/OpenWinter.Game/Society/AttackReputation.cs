using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Society;

/// <summary>
/// What a player's hostile act does to reputations, from the game's repadjust.2da (row "Attack": an attack or a
/// harmful spell). PERSONALREP: the victim toward the player. FACTIONREP: the victim's faction, when it has the
/// Global Effect flag. WIT{FRI,NEU,ENE}{A,B,C}: for a witness (friendly / neutral / enemy to the victim; the two see
/// each other) A moves the victim's faction, B the witness itself, C the witness's faction; the faction columns need
/// Global Effect on the faction they move and on the witness. Column meanings are the community description (nwn.wiki,
/// "repadjust.2da"); not measured on the original. NPC attackers and player targets change nothing.
/// </summary>
public static class AttackReputation
{
    public static void Attacked(World world, Creature offender, Creature victim)
    {
        if (!offender.IsPC || offender == victim || victim.IsPC || victim.Plot || Serves(world, victim)) return;
        var table = world.Resources.TwoDA("repadjust");
        int row = table.Find("LABEL", "Attack");
        if (row < 0) return;
        var factions = world.Factions;
        bool Global(GameObject o) => factions.FactionOf(o) is { } f && f >= 0 && f < factions.Factions.Count && factions.Factions[f].Global;

        // What each witness thinks of the victim, read before the attack changes anything.
        var witnesses = new List<(Creature Who, string Kind)>();
        if (victim.Area is { } area)
            foreach (var w in area.Objects.OfType<Creature>())
            {
                if (w == victim || w.IsPC || w.IsDead || Serves(world, w)) continue;
                if (!w.Society.Seen.Contains(victim.Id) || !victim.Society.Seen.Contains(w.Id)) continue;
                int rep = factions.ReputationOf(w, victim);
                if (rep < 0) continue;
                witnesses.Add((w, rep >= FactionTable.FriendFrom ? "FRI" : rep <= FactionTable.HostileTo ? "ENE" : "NEU"));
            }

        Personal(victim, table.GetInt(row, "PERSONALREP"));
        bool victimGlobal = Global(victim);
        if (victimGlobal) Faction(victim, table.GetInt(row, "FACTIONREP"));

        // The faction columns count once an attack; friendly global witnesses leave the neutral and enemy ones
        // nothing to say about the victim's faction, neutral ones the enemy one.
        string? speaks = new[] { "FRI", "NEU", "ENE" }.FirstOrDefault(k => witnesses.Any(w => w.Kind == k && Global(w.Who)));
        if (victimGlobal && speaks != null) Faction(victim, table.GetInt(row, $"WIT{speaks}A"));
        var told = new HashSet<int>();
        foreach (var (who, kind) in witnesses)
        {
            Personal(who, table.GetInt(row, $"WIT{kind}B"));
            if (Global(who) && factions.FactionOf(who) is { } f && told.Add(f)) Faction(who, table.GetInt(row, $"WIT{kind}C"));
        }

        void Personal(Creature of, int change)
        {
            if (change == 0) return;
            int now = factions.ReputationOf(of, offender);
            int next = Math.Clamp(now + change, 0, 100);
            if (now >= 0 && next != now) factions.SetTemporary(of, offender, next, false, 0);
        }

        void Faction(Creature member, int change)
        {
            if (change != 0) factions.Adjust(offender, member, change);
        }
    }

    /// <summary>A player's henchman, summon or other associate (and anything a player is playing).</summary>
    static bool Serves(World world, Creature c) =>
        world.ControllingPlayer(c) != null || world.Get<Creature>(c.Master) is { IsPC: true };
}
