using System.Text.Json;
using OpenWinter.Client.Rendering;
using OpenWinter.Client.Views.WorldFx.Logic;
using OpenWinter.Game.Combat;
using Godot;

namespace OpenWinter.Client.Views;

/// <summary>Request 631: the muzzle flash, report and projectile or beam of a weapon that fork_gunfx.2da gives them (<see cref="ForkGunFx"/>).</summary>
public partial class SpellFx
{
    void GunShot(JsonElement d)
    {
        var content = Session.Content;
        if (content == null || !d.TryGetProperty("ranged", out var ranged) || !ranged.GetBoolean()) return;
        if (S(d, "animation").Length == 0) return;                       // a follow-up hit of the same swing
        uint attacker = d.GetProperty("attacker").GetUInt32(), target = d.GetProperty("target").GetUInt32();
        if (Session.Objects.GetValueOrDefault(attacker) is not CreatureView { CurrentAppearance: { } look } shooter) return;
        bool offHand = d.TryGetProperty("offHand", out var off) && off.GetBoolean();
        int slot = offHand ? PartBasedBuilder.SlotLeft : PartBasedBuilder.SlotRight;
        if (look.Equipment.FirstOrDefault(e => e.Slot == slot) is not { } held) return;
        if (ForkGunFx.Find(content.Resources.TwoDA(ForkGunFx.Table), held.BaseItem, held.WeaponRow) is not { } gun) return;
        if (gun.Sound.Length == 0 && gun.Muzzle.Length == 0 && gun.Projectile.Length == 0 && gun.Beam.Length == 0) return;
        GetTree().CreateTimer(Math.Max(0.01, gun.Delay)).Timeout += () => Fire(gun, shooter, attacker, target, offHand);
    }

    void Fire(ForkGunFx.Row gun, CreatureView shooter, uint attacker, uint target, bool offHand)
    {
        if (!IsInstanceValid(this) || !IsInstanceValid(shooter)) return;
        var hand = Anchor(attacker, offHand ? "lhand" : "rhand", "handconjure", "impact");
        var to = Anchor(target, "impact", "torso_g");
        Sound(null, gun.Sound, shooter);
        if (hand == null || to == null) return;
        var toward = to.Value - hand.Value;
        var muzzle = toward.LengthSquared() > 1e-6f ? hand.Value + toward.Normalized() * gun.Barrel : hand.Value;
        float distance = muzzle.DistanceTo(to.Value);
        if (gun.Muzzle.Length > 0 && Effects.BuildModel(gun.Muzzle, burst: true) is { } flash)
        {
            Session.Space.AddChild(flash);
            flash.Position = muzzle;
            if (toward.LengthSquared() > 1e-6f) flash.Quaternion = Rendering.Convert.Q(ProjectileOrientation.Rotation(Rendering.Convert.N(toward)));
            GetTree().CreateTimer(0.15).Timeout += () => { if (IsInstanceValid(flash)) Effects.EndEffect(flash); };
        }
        if (gun.Beam.Length > 0 && distance > 0.05f) Beam(muzzle, to.Value, gun.Beam);
        else if (gun.Projectile.Length > 0)
            _projectiles.Add(new Projectile
            {
                Model = gun.Projectile, Spawn = "", Path = gun.Path, Orientation = "path",
                Caster = attacker, Target = target, From = muzzle, To = to.Value, Travel = Math.Max(0.03f, distance / gun.Speed),
            });
    }

    // A laser: a thin glowing rod from muzzle to target for a moment (Space is Aurora's Z-up; the cylinder's own axis is Y).
    void Beam(Vector3 from, Vector3 to, string colour)
    {
        if (!Color.HtmlIsValid(colour)) return;
        var tint = Color.FromHtml(colour);
        var line = to - from;
        float length = line.Length();
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = tint, EmissionEnabled = true, Emission = tint,
            EmissionEnergyMultiplier = 3f, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        };
        var rod = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.02f, Height = length, RadialSegments = 6, Rings = 1, Material = material },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        Session.Space.AddChild(rod);
        rod.Position = (from + to) / 2f;
        var axis = line / length;
        rod.Quaternion = axis.Dot(Vector3.Up) < -0.9999f ? new Quaternion(Vector3.Right, Mathf.Pi) : new Quaternion(Vector3.Up, axis);
        GetTree().CreateTimer(0.12).Timeout += () => { if (IsInstanceValid(rod)) rod.QueueFree(); };
    }
}
