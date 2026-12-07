using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 610 (a performance kept up, the bard's songs and the like; tabletop rules only): fork_song.2da, one row a song. Columns: Label; Feat (feat.2da row the singer
/// needs; empty: none); Skill (a skill name, as the other tables write them: "Perform") and Rank (its ranks the singer needs); Rounds (how many rounds it can go on, 0
/// for as long as the singer concentrates); Mode (Concentration, the default: kept up as a spell is, a hit asks for a check, and the singer can do nothing else that
/// asks for concentration; the performance ends with it). <see cref="Begin"/> starts it (ending the one before: a performer sings one song) and puts its label in the creature
/// string <see cref="Local"/>; fork_auraeffect rows with that label in their Song column are then the aura it spreads (the bonuses, the saves, the fear: all the
/// effects of that table), and are gone when it ends. <see cref="End"/>, the end of the concentration, death, or the rounds running out stop it.
/// </summary>
public sealed class ForkSong(World world) : IWorldSystem
{
    public const string Table = "fork_song", Local = "OW_SONG", StartLocal = "OW_SONG_START";
    public const string ConcentrationTag = "SONG";
    const float Scan = 3f, Round = 6f;
    float _wait;

    public static bool Singing(Creature c, string label) => c.Locals.Strings.GetValueOrDefault(Local) is { Length: > 0 } now && now.Equals(label, StringComparison.OrdinalIgnoreCase);

    static int Row(World w, string label)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "Label").Trim().Equals(label.Trim(), StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    /// <summary>Whether the creature can perform the song now: the feat and the ranks it asks for.</summary>
    public static bool Can(World w, Creature c, string label)
    {
        int r = Row(w, label);
        if (r < 0 || !ForkRaceGaps.Tabletop(w) || c.IsDead) return false;
        var t = w.Resources.TwoDA(Table);
        if (!t.IsEmpty(r, "Feat") && !CreatureRules.HasFeat(w, c, t.GetInt(r, "Feat", -1), ignoreUses: true)) return false;
        string skill = t.Get(r, "Skill").Trim();
        if (skill.Length > 0 && skill != "****")
        {
            int s = ForkTemplates.SkillRow(w, skill);
            if (s < 0 || CreatureRules.SkillRank(w, c, s) < t.GetInt(r, "Rank", 0)) return false;
        }
        return true;
    }

    /// <summary>Starts the song. False when it can't be performed or is no song.</summary>
    public bool Begin(Creature c, string label)
    {
        if (!Can(world, c, label)) return false;
        if (!ForkConcentration.Begin(world, c, ConcentrationTag + "_" + label.ToUpperInvariant(), -1)) return false;
        c.Locals.Strings[Local] = label.Trim(); c.Locals.Touch(Local);
        c.Locals.Ints[StartLocal] = (int)world.Time; c.Locals.Touch(StartLocal);
        return true;
    }

    public bool End(Creature c)
    {
        if (!c.Locals.Strings.Remove(Local)) return false;
        c.Locals.Touch(Local);
        if (c.Locals.Ints.Remove(StartLocal)) c.Locals.Touch(StartLocal);
        if (ForkConcentration.Current(c) is { } cur && cur.Tag.StartsWith(ConcentrationTag + "_", StringComparison.Ordinal)) ForkConcentration.End(world, c);
        return true;
    }

    public void Step(float dt)
    {
        if ((_wait += dt) < Scan) return;
        _wait = 0;
        var t = world.Resources.TwoDA(Table);
        if (t.RowCount == 0) return;
        foreach (var c in world.AllObjects.OfType<Creature>().ToList())
        {
            if (c.Locals.Strings.GetValueOrDefault(Local) is not { Length: > 0 } label) continue;
            bool going = !c.IsDead && !c.IsDestroyed && ForkConcentration.Current(c) is { } cur && cur.Tag == ConcentrationTag + "_" + label.ToUpperInvariant();
            int r = Row(world, label);
            if (going && r >= 0 && t.GetInt(r, "Rounds", 0) is > 0 and var rounds && world.Time - c.Locals.Ints.GetValueOrDefault(StartLocal) >= rounds * Round) going = false;
            if (!going) End(c);
        }
    }
}
