using System.Globalization;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 631: how a ranged weapon looks and sounds when it is not a bow, crossbow, sling or thrown one (a firearm). fork_gunfx.2da, one row per weapon: Weapon (a fork_weapons.2da row, for a weapon made on a borrowed base item: the
/// firearms are hand and heavy crossbows underneath) or, with no Weapon, BaseItem (baseitems row), and, each optional (**** = leave as the base item
/// does): Ready and Shot (the model's clips for standing ready and for firing, e.g. a pistol 1hreadyr / 1hstab), Idle and Walk (arm clips laid over idling, and over walking and running), Muzzle (a model flashed at the muzzle),
/// Sound (the report, played at the shooter instead of the bow's shot sound), Projectile (a model that flies to the target), Speed (metres a second, 40), Path (empty straight, ballistic or highballistic arc), Beam (a colour as
/// RRGGBB: a beam from muzzle to target instead of a projectile), Delay (seconds into the shot when it fires, 0.25), Barrel (metres the muzzle is ahead of the hand, 0.4). Looks and sounds only: hitting and damage are as before.
/// Read by the server (the stance and clip of the attack) and the client (the same, and what is drawn). A weapon with no row is as it was.
/// </summary>
public static class ForkGunFx
{
    public const string Table = "fork_gunfx";

    public sealed record Row(string Ready, string Shot, string Idle, string Walk, string Muzzle, string Sound, string Projectile, float Speed, string Path, string Beam, float Delay, float Barrel);

    /// <summary>The row for a weapon: one whose Weapon is its fork_weapons row (<paramref name="weapon"/>), else one with no Weapon whose BaseItem it is.</summary>
    public static Row? Find(TwoDA table, int baseItem, int weapon = -1)
    {
        if (baseItem < 0) return null;
        int found = -1;
        for (int r = 0; r < table.RowCount; r++)
        {
            int own = table.GetInt(r, "Weapon", -1);
            if (own >= 0)
            {
                if (own != weapon) continue;
                found = r;
                break;
            }
            if (found < 0 && table.GetInt(r, "BaseItem", -1) == baseItem) found = r;
        }
        if (found >= 0)
        {
            int r = found;
            string S(string column) => table.Get(r, column).Trim() is var v && v != "****" ? v : "";
            float F(string column, float fallback) =>
                float.TryParse(S(column), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v >= 0 ? v : fallback;
            return new Row(S("Ready"), S("Shot"), S("Idle"), S("Walk"), S("Muzzle"), S("Sound"), S("Projectile"), Math.Max(1f, F("Speed", 40f)), S("Path"), S("Beam"), F("Delay", 0.25f), F("Barrel", 0.4f));
        }
        return null;
    }
}
