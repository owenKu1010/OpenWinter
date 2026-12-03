using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.Rendering;
using OpenWinter.Content;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.Views;

/// <summary>Draws an area's tiles, lighting and atmosphere from a LoadArea message.</summary>
public partial class AreaView : Node3D
{
    public LoadAreaMessage Info = null!;
    /// <summary>Walkable tile faces in area (Z-up) space; walls must not intercept ground picks.</summary>
    public readonly List<Vector3> WalkTriangles = new();
    /// <summary>Faces of water too deep to walk in: ground only for swimmers.</summary>
    public readonly List<Vector3> SwimTriangles = new();
    /// <summary>How far under its tile's ground level a swimmer's feet are drawn (metres).</summary>
    const float SwimDepth = 1.0f;
    /// <summary>The same for the feet of a creature walking on the water (metres).</summary>
    const float SurfaceDepth = 0.15f;
    float _heightStep = 5f;

    /// <summary>
    /// The height to draw a swimmer at. Tilesets put the deep-water faces anywhere from the water's surface down to its
    /// bed (metres below), so the height follows the tile's ground level instead of the face under the swimmer.
    /// </summary>
    public float SwimHeight(float x, float y) => TileGround(x, y) - SwimDepth;

    /// <summary>The height to draw a creature walking on the water at.</summary>
    public float SurfaceHeight(float x, float y) => TileGround(x, y) - SurfaceDepth;

    float TileGround(float x, float y)
    {
        int column = Math.Clamp((int)(x / 10f), 0, Math.Max(0, Info.Width - 1));
        int index = Math.Max(0, (int)(y / 10f)) * Info.Width + column;
        float ground = index >= 0 && index < Info.Tiles.Length ? Info.Tiles[index].Height * _heightStep : 0f;
        return ground;
    }

    public static AreaView Build(LoadAreaMessage msg, ClientContent content, out Godot.Environment env, out DirectionalLight3D sun)
    {
        NextAreaShapes();
        var view = new AreaView { Name = "Area_" + msg.ResRef, Info = msg };
        var set = Ini.Parse(content.Resources.Read(msg.Tileset, ResType.Set) ?? Array.Empty<byte>());
        float step = set.GetFloat("GENERAL", "Transition", 5f);
        view._heightStep = step;
        var tiles = new Node3D { Name = "Tiles" };
        view.AddChild(tiles);
        view.BuildTiles(content, set, step, tiles);
        view.InitExploration();

        // The original lights in linear space with no tone mapping: the area's ambient colour everywhere plus its
        // sun or moon diffuse colour times N.L, measured with parity/visual (scene lightcal). Its output curve is a
        // plain 2.2 power where ours is sRGB's, which makes strong light come out brighter here: with the sun or moon
        // in the original's fixed direction (49 degrees up, scene sundir), SunEnergy matches the original's ground
        // within a few percent from moonlight to full sun.
        Color ambient = Rendering.Convert.Bgr(msg.IsNight ? msg.MoonAmbient : msg.SunAmbient);
        Color diffuse = Rendering.Convert.Bgr(msg.IsNight ? msg.MoonDiffuse : msg.SunDiffuse);
        Color fog = Rendering.Convert.Bgr(msg.IsNight ? msg.MoonFogColor : msg.SunFogColor);
        env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = fog,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = ambient,
            AmbientLightEnergy = AmbientEnergy,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
            SsaoEnabled = true,
        };
        ApplyFog(env, msg.IsNight ? msg.MoonFogAmount : msg.SunFogAmount, fog, msg.FogClipDistance);
        sun = new DirectionalLight3D
        {
            LightColor = diffuse,
            LightEnergy = SunEnergy,
            ShadowOpacity = msg.ShadowOpacity / 100f,
            DirectionalShadowMaxDistance = 80f,
        };
        AimLight(sun, Area(WorldFx.Logic.AreaLightDirection.Default));
        sun.SetMeta(Preferences.GraphicsApply.AreaShadowsMeta, msg.IsNight ? msg.MoonShadows : msg.SunShadows);
        // Past the distance fog (and the camera's own distance from the player) no shadow shows.
        env.SetMeta(Preferences.GraphicsApply.AreaInteriorMeta, msg.IsInterior);
        sun.LightVolumetricFogEnergy = 1.6f;
        sun.SetMeta(Preferences.GraphicsApply.AreaShadowDistanceMeta, Math.Clamp((msg.FogClipDistance > 1f ? msg.FogClipDistance : 45f) * 35f / 45f + 20f, 40f, 80f));
        // Options, Graphics (SSAO, glow, brightness, gamma, shadows) now and whenever they change.
        Preferences.GraphicsApply.RegisterEnvironment(env, sun);
        return view;
    }

    /// <summary>Energy of the sun and moon light (see <see cref="Build"/>).</summary>
    const float SunEnergy = 0.915f, AmbientEnergy = 0.85f;

    Godot.Environment? _env;
    DirectionalLight3D? _sun;
    ClientContent? _content;
    TimeMessage _time = new();
    double _minuteClock;
    Node3D? _sky;
    // Enhanced style (Options, "Sky"): the last sky fades out over the new one, and stars shine at night.
    Node3D? _skyOld;
    readonly List<StandardMaterial3D> _skyFading = new();
    float _skyFade;
    const float SkyFadeSeconds = 8f;
    MeshInstance3D? _stars;
    ShaderMaterial? _starMaterial;
    string _skyModel = "";

    /// <summary>
    /// Where the distance fog counts from when no player is followed (the main menu's circling camera looks at the
    /// middle of the area from tens of metres up, which would otherwise put the whole area in the fog).
    /// </summary>
    public Vector3? FogCentre;

    public void Bind(Godot.Environment env, DirectionalLight3D sun, ClientContent content)
    {
        _env = env;
        _sun = sun;
        _content = content;
        AddChild(new Rendering.LightShadows { Name = "LightShadows" });
    }

    /// <summary>Game time of day in minutes since midnight (advances between server updates).</summary>
    public double ClockMinutes => _minuteClock;
    /// <summary>The module's clock settings (minutes per hour, dawn and dusk) from the server.</summary>
    public int MinutesPerHour => _time.MinutesPerHour;
    public int DawnHour => _time.DawnHour;
    public int DuskHour => _time.DuskHour;
    public bool IsDaytime => Daylight() >= 0.5f;

    public void SetTime(TimeMessage t)
    {
        _time = t;
        // An hour has MinutesPerHour minutes of 60 real seconds; the clock here counts 60 per hour.
        _minuteClock = t.Hour * 60 + (t.Minute * 60 + t.Second) / (double)Math.Max(1, t.MinutesPerHour);
    }

    /// <summary>0 = full night, 1 = full day; dawn and dusk hours blend.</summary>
    float Daylight()
    {
        if (!Info.DayNightCycle) return Info.IsNight ? 0 : 1;
        double h = _minuteClock / 60.0 % 24;
        double dawn = _time.DawnHour, dusk = _time.DuskHour;
        if (h >= dawn + 1 && h < dusk) return 1;
        if (h >= dawn && h < dawn + 1) return (float)(h - dawn);
        if (h >= dusk && h < dusk + 1) return (float)(1 - (h - dusk));
        return 0;
    }

    /// <summary>How the viewer's creature sees in the dark: 0 normal, 1 low-light, 2 darkvision.</summary>
    public Func<int>? NightSight;
    /// <summary>Feet of darkvision (0: the usual 60); a longer range is drawn a little brighter, a shorter one darker.</summary>
    public Func<int>? NightFeet;
    /// <summary>The least ambient brightness (0..1, Rec. 709) a viewer with low-light vision or darkvision gets.</summary>
    const float LowLightFloor = 0.42f, AdvancedLowLightFloor = 0.50f, DarkvisionFloor = 0.60f;
    float _sightFloor;

    /// <summary>The darkvision floor for a range: 0.60 at the usual 60 feet, 0.002 more or less per foot, between 0.50 and 0.72.</summary>
    public static float DarkvisionFloorFor(int feet) => feet <= 0 ? DarkvisionFloor : Mathf.Clamp(DarkvisionFloor + 0.002f * (feet - 60), 0.50f, 0.72f);

    /// <summary>
    /// Lifts a dark ambient colour to the viewer's floor, adding the same amount to each channel so the area keeps its
    /// tint; places already brighter than the floor are unchanged. Fades over about half a second when control changes.
    /// </summary>
    Color SeeInDark(Color ambient, float delta)
    {
        float wanted = (NightSight?.Invoke() ?? 0) switch { 2 => DarkvisionFloorFor(NightFeet?.Invoke() ?? 0), 3 => AdvancedLowLightFloor, 1 => LowLightFloor, _ => 0f };
        _sightFloor = Mathf.MoveToward(_sightFloor, wanted, delta * 1.2f);
        float lift = _sightFloor - (0.2126f * ambient.R + 0.7152f * ambient.G + 0.0722f * ambient.B);
        return lift <= 0 ? ambient
            : new Color(Mathf.Min(1, ambient.R + lift), Mathf.Min(1, ambient.G + lift), Mathf.Min(1, ambient.B + lift), ambient.A);
    }

    public override void _ExitTree() => Rendering.FarCut.Set(null, 0f);

    public override void _Process(double delta)
    {
        if (_env == null || _sun == null) return;
        // Advance the clock locally between server updates: a game minute lasts MinutesPerHour real seconds.
        _minuteClock = (_minuteClock + delta / Math.Max(1, _time.MinutesPerHour)) % (24 * 60);
        float f = ScriptDaylight(Daylight(), delta);
        Color Mix(uint night, uint day) => Rendering.Convert.Bgr(night).Lerp(Rendering.Convert.Bgr(day), f);
        var fog = Mix(Info.MoonFogColor, Info.SunFogColor);
        _env.AmbientLightColor = SeeInDark(Mix(Info.MoonAmbient, Info.SunAmbient), (float)delta);
        _env.BackgroundColor = fog;
        // The air takes a little of the fog's tint (only used with Light in the air).
        if (_env.VolumetricFogEnabled) _env.VolumetricFogAlbedo = Colors.White.Lerp(fog, 0.35f);
        Rendering.Water.SetSky(fog, _env.AmbientLightColor, Info.IsInterior);
        Rendering.DanglySway.Breeze = Info.IsInterior ? 0.35f : 1f;
        var camera = GetViewport()?.GetCamera3D();
        float cameraDistance = camera is Gameplay.OrbitCamera { Target: { } t } cam && IsInstanceValid(t)
            ? cam.GlobalPosition.DistanceTo(t.GlobalPosition + Vector3.Up * cam.HeightOffset)
            : camera != null && FogCentre is { } centre ? camera.GlobalPosition.DistanceTo(centre) : 0f;
        ApplyFog(_env, f > 0.5f ? Info.SunFogAmount : Info.MoonFogAmount, fog, Info.FogClipDistance, cameraDistance);
        // Past solid fog there is nothing to see but a sky, if the area has one.
        Rendering.FarCut.Set(camera, _sky != null && _env.FogEnabled && _env.FogDensity >= 1f ? _env.FogDepthEnd : 0f,
            Preferences.GraphicsApply.Current.Style == Preferences.VisualStyle.Enhanced);
        _sun.LightColor = Mix(Info.MoonDiffuse, Info.SunDiffuse);
        bool shadows = f > 0.5f ? Info.SunShadows : Info.MoonShadows;
        if (!_sun.HasMeta(Preferences.GraphicsApply.AreaShadowsMeta) || _sun.GetMeta(Preferences.GraphicsApply.AreaShadowsMeta).AsBool() != shadows)
        {
            _sun.SetMeta(Preferences.GraphicsApply.AreaShadowsMeta, shadows);
            _sun.ShadowEnabled = shadows && Preferences.GraphicsApply.ShadowsOn;
        }
        AimLight(f, delta);
        UpdateSky(f, (float)delta);
    }

    /// <summary>
    /// The area's fog as the original draws it, measured with parity/visual. Every area fades into its fog colour
    /// with distance from the player whatever its fog amount: nothing to about 45% of FogClipDist, then evenly
    /// thicker up to FogClipDist, where it is solid (scene fogcal, the "low" view: tools/visual/clipfog.py). That is the beige
    /// distance in the Chapter 1 woods at night and the haze round every exterior. SunFogAmount / MoonFogAmount
    /// (0-15) add nothing up to 8 and then a haze that is there close up (amount 15: about 14% at 6 m).
    /// </summary>
    static void ApplyFog(Godot.Environment env, int amount, Color color, float clipDistance, float cameraDistance = 0f)
    {
        var (density, begin, end, curve) = FogCurve(amount, clipDistance);
        // The distance fog counts from the player, not the camera (from straight above, the ground round the
        // player stays clear however high the camera): Godot's fog counts from the camera, so push it out by
        // the camera's distance from the player. The amount haze does count from the camera.
        if (amount <= 8) { begin += cameraDistance; end += cameraDistance; }
        // Thick fog (above 15) closes in on the player, so it counts from her more and more, or a high camera would see nothing.
        else if (amount > 15) { float near = cameraDistance * (1f - 15f / amount); begin += near; end += near; }
        env.FogEnabled = density > 0;
        env.FogMode = Godot.Environment.FogModeEnum.Depth;
        env.FogLightColor = color;
        env.FogLightEnergy = 1f;
        env.FogDensity = density;
        env.FogDepthBegin = begin;
        env.FogDepthEnd = end;
        env.FogDepthCurve = curve;
        env.FogSkyAffect = 0f;
    }

    /// <summary>
    /// Godot depth fog (maximum, begin and end in metres, curve) for a fog amount and clip distance. Up to amount 8:
    /// the original's distance fog (fitted at FogClipDist 45, scaled with it). Above: its amount haze, fitted at 6 to
    /// 36 m (scene fogcal), which there outweighs the distance fog. Above 15, which modules use up to 100, that haze
    /// closes in as the amount grows and with a shorter clip distance (not measured against the original).
    /// </summary>
    public static (float Density, float Begin, float End, float Curve) FogCurve(int amount, float clipDistance = 45f)
    {
        float clip = clipDistance > 1f ? clipDistance : 45f;
        // From the player: clear to about a seventh of the clip distance... solid at three quarters of it
        // (measured from a camera 10 m behind the player: clear to 20 m, solid at 43 m).
        if (amount <= 8) return (1f, -6.5f * clip / 45f, 35f * clip / 45f, 2.9f);
        float near = amount <= 15 ? 1f : 15f / amount * Math.Min(1f, clip / 45f);
        return (Math.Clamp((amount - 8) / 7f, 0f, 1f), -145f * near, 88f * near, 6.5f);
    }

    /// <summary>Makes a sky that is being replaced see-through, so it can fade out over the next. False if it can't (custom shaders).</summary>
    bool FadeOut(Node3D sky)
    {
        var faded = new List<(MeshInstance3D, int, StandardMaterial3D)>();
        foreach (var mi in sky.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
            for (int s = 0; s < (mi.Mesh?.GetSurfaceCount() ?? 0); s++)
            {
                if (mi.GetActiveMaterial(s) is not StandardMaterial3D sm) return false;
                var copy = (StandardMaterial3D)sm.Duplicate();
                copy.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                copy.RenderPriority = -99;
                faded.Add((mi, s, copy));
            }
        _skyFading.Clear();
        foreach (var (mi, s, copy) in faded) { mi.SetSurfaceOverrideMaterial(s, copy); _skyFading.Add(copy); }
        return faded.Count > 0;
    }

    void DropOldSky()
    {
        if (_skyOld != null && IsInstanceValid(_skyOld)) _skyOld.QueueFree();
        _skyOld = null;
        _skyFading.Clear();
    }

    const string StarShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled, skip_vertex_transform;
uniform float brightness = 0.0;
varying vec3 dir;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void vertex() {
    // A dome at the far plane that only turns with the view: anything in the world covers it.
    dir = VERTEX;
    VERTEX = (VIEW_MATRIX * vec4(VERTEX, 0.0)).xyz;
    POSITION = PROJECTION_MATRIX * vec4(VERTEX, 1.0);
    POSITION.z = POSITION.w * 0.000001;
}
void fragment() {
    vec3 d = normalize(dir);
    vec3 a = abs(d);
    vec2 p; float face;
    if (a.y >= a.x && a.y >= a.z) { p = d.xz / a.y; face = 0.0; }
    else if (a.x >= a.z) { p = d.zy / a.x; face = 1.0 + step(0.0, d.x); }
    else { p = d.xy / a.z; face = 3.0 + step(0.0, d.z); }
    vec2 g = p * 42.0;
    vec2 c = floor(g) + face * 71.0;
    vec2 f = fract(g);
    float h = hash(c);
    vec2 at = vec2(hash(c + 3.1), hash(c + 7.7)) * 0.7 + 0.15;
    float size = mix(0.05, 0.12, hash(c + 5.3));
    float star = step(0.8, h) * smoothstep(size, 0.0, length(f - at));
    float twinkle = 0.72 + 0.28 * sin(TIME * (1.2 + h * 3.0) + h * 40.0);
    vec3 tint = mix(vec3(0.78, 0.86, 1.0), vec3(1.0, 0.92, 0.78), hash(c + 1.3));
    ALBEDO = tint * star * twinkle * smoothstep(0.1, 0.4, d.y) * brightness;
}";

    /// <summary>Stars over an outdoor area with a sky, at night and when the weather is clear (enhanced style).</summary>
    void UpdateStars(float daylight, Camera3D? cam)
    {
        float shine = Preferences.GraphicsApply.Current.DetailedSky && _sky != null && !Info.IsInterior
            ? (1f - daylight) * (1f - daylight) * (1f - Mathf.Clamp(WorldFx.WeatherFx.Cover, 0f, 1f)) : 0f;
        if (shine < 0.01f) { if (_stars != null) _stars.Visible = false; return; }
        if (_stars == null)
        {
            _starMaterial = new ShaderMaterial { Shader = new Shader { Code = StarShader } };
            _stars = new MeshInstance3D
            {
                Name = "Stars", Mesh = new BoxMesh { Size = Vector3.One * 20f, Material = _starMaterial },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 1000f,
            };
            AddChild(_stars);
        }
        _stars.Visible = true;
        _starMaterial!.SetShaderParameter("brightness", shine * 0.9f);
        if (cam != null) _stars.GlobalPosition = cam.GlobalPosition;
    }

    void UpdateSky(float daylight, float delta = 0f)
    {
        UpdateStars(daylight, GetViewport()?.GetCamera3D());
        if (_skyOld != null)
        {
            _skyFade -= delta / SkyFadeSeconds;
            if (_skyFade <= 0f || !IsInstanceValid(_skyOld)) DropOldSky();
            else foreach (var m in _skyFading) m.AlbedoColor = new Color(m.AlbedoColor, Mathf.SmoothStep(0f, 1f, _skyFade));
        }
        if (_content == null || !int.TryParse(Info.SkyBox, out int row) || row <= 0) return;
        var skies = _content.Resources.TwoDA("skyboxes");
        double h = _minuteClock / 60.0 % 24;
        string column = h >= _time.DawnHour && h < _time.DawnHour + 1 ? "DAWN" : h >= _time.DuskHour && h < _time.DuskHour + 1 ? "DUSK" : daylight > 0.5f ? "DAY" : "NIGHT";
        var model = skies.Get(row, column);
        if (model.Length == 0) model = skies.Get(row, "DAY");
        if (!string.Equals(model, _skyModel, StringComparison.OrdinalIgnoreCase))
        {
            bool had = _skyModel.Length > 0;
            _skyModel = model;
            DropOldSky();
            if (had && _sky != null && Preferences.GraphicsApply.Current.DetailedSky && FadeOut(_sky)) { _skyOld = _sky; _skyFade = 1f; }
            else _sky?.QueueFree();
            _sky = null;
            if (_content.Models.Get(model) is { } data)
            {
                var built = Rendering.ModelBuilder.BuildStatic(data, _content.Materials, lights: false, emitters: false);
                _sky = built.Root;
                foreach (var mi in _sky.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
                {
                    mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    if (mi.Mesh is ArrayMesh am)
                        for (int s = 0; s < am.GetSurfaceCount(); s++)
                            if (am.SurfaceGetMaterial(s) is StandardMaterial3D sm)
                            {
                                var sky = (StandardMaterial3D)sm.Duplicate();
                                sky.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                                sky.DisableFog = true;
                                sky.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled;
                                sky.RenderPriority = -100;
                                sky.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                                am.SurfaceSetMaterial(s, sky);
                            }
                            else if (am.SurfaceGetMaterial(s) is ShaderMaterial custom && _content.Materials.Shaders?.Sky(custom) is { } sky)
                                am.SurfaceSetMaterial(s, sky);
                }
                AddChild(_sky);
            }
        }
        // The sky follows the camera so it is always at "infinity".
        if (_sky != null && GetViewport().GetCamera3D() is { } cam)
            _sky.GlobalPosition = cam.GlobalPosition;
        if (_skyOld != null && IsInstanceValid(_skyOld) && GetViewport().GetCamera3D() is { } camera)
            _skyOld.GlobalPosition = camera.GlobalPosition;
    }

    /// <summary>Physics layer used only for camera collision.</summary>
    public const uint CameraLayer = 1 << 19;

    /// <summary>
    /// Gives a static model's meshes trimesh collision on the camera layer. With the model it was built from, the
    /// shapes are made once per model and shared by every copy (an area repeats its tile models many times, and
    /// making the shapes was most of an area's build time).
    /// </summary>
    public static void AddCameraCollision(Node root, ModelData? model = null, IReadOnlyDictionary<string, Vector3[]>? faces = null)
    {
        foreach (var mi in root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
        {
            if (mi.Name.ToString().StartsWith("Fade") || mi.Mesh == null) continue;
            var shape = TrimeshShape(model, mi, faces);
            if (shape == null) continue;
            var body = new StaticBody3D { CollisionLayer = CameraLayer, CollisionMask = 0 };
            body.AddChild(new CollisionShape3D { Shape = shape });
            mi.AddChild(body);
        }
    }

    sealed class SharedShapes
    {
        public readonly Dictionary<string, Shape3D?> Shapes = new();
        public int Used;
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModelData, SharedShapes> Trimeshes = new();

    /// <summary>Lets go of shared shapes no recent area used, with the shared meshes (ModelBuilder.NextArea).</summary>
    static void NextAreaShapes()
    {
        ModelBuilder.NextArea();
        foreach (var (model, shapes) in Trimeshes.ToList())
            if (shapes.Used < ModelBuilder.AreaGeneration - 2) Trimeshes.Remove(model);
    }

    /// <summary>
    /// A mesh's trimesh shape, shared by every mesh of that name built from the same model (ModelBuilder.BuildStatic
    /// builds the same geometry for a model each time; the shape is in the mesh's own space). Made from the builder's
    /// own triangles when it has them: Mesh.CreateTrimeshShape reads the mesh back from the GPU, which was slow.
    /// </summary>
    public static Shape3D? TrimeshShape(ModelData? model, MeshInstance3D mi, IReadOnlyDictionary<string, Vector3[]>? faces = null)
    {
        if (mi.Mesh == null) return null;
        string key = mi.Name;
        Shape3D? Make() => faces != null && faces.TryGetValue(key, out var f)
            ? (f.Length > 0 ? new ConcavePolygonShape3D { Data = f } : null)
            : mi.Mesh.CreateTrimeshShape();
        if (model == null) return Make();
        var shared = Trimeshes.GetOrCreateValue(model);
        shared.Used = ModelBuilder.AreaGeneration;
        if (!shared.Shapes.TryGetValue(key, out var shape)) shared.Shapes[key] = shape = Make();
        return shape;
    }
}
