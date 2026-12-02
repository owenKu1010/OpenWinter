namespace OpenWinter.Game;

/// <summary>
/// A campaign's time (request 158). The hours played since the campaign began are counted across its modules whatever
/// the rules; under the tabletop rules (<see cref="PnpRule.CampaignTime"/>) the calendar itself goes on too.
/// </summary>
public sealed partial class World
{
    /// <summary>Module local int: the calendar's hour (<see cref="GameClock.TotalHours"/>) the campaign counts from.</summary>
    public const string CampaignHourVariable = "OW_CAMPAIGN_HOUR0";

    /// <summary>
    /// Set before <see cref="LoadModule"/> when the players come from another module: its calendar's day, its time of
    /// day in hours, and the campaign's hours so far.
    /// </summary>
    public (long Day, double HourOfDay, long Hours)? CampaignFrom;

    /// <summary>
    /// Game hours since the campaign began: it never goes back when a module starts its own calendar earlier. A
    /// module (or a saved game) without the count starts it now.
    /// </summary>
    public long CampaignHours
    {
        get
        {
            long now = Clock.TotalHours;
            if (!Module.Locals.Ints.TryGetValue(CampaignHourVariable, out int from)) SetCampaignHours(0);
            else return Math.Max(0, now - from);
            return 0;
        }
    }

    /// <summary>Whole game days since the campaign began.</summary>
    public long CampaignDays => CampaignHours / 24;

    void SetCampaignHours(long hours)
    {
        Module.Locals.Ints[CampaignHourVariable] = (int)(Clock.TotalHours - hours);
        Module.Locals.Touch(CampaignHourVariable);
    }

    /// <summary>After the module's own calendar is read: takes up the calendar and the count of the module left.</summary>
    void StartCampaignTime()
    {
        if (CampaignFrom is not { } from) { SetCampaignHours(0); return; }
        if (Pnp(PnpRule.CampaignTime)) Clock.ContinueFrom(from.Day, from.HourOfDay);
        SetCampaignHours(from.Hours);
    }
}
