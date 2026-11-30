using OpenWinter.Client.Preferences;
using Godot;

namespace OpenWinter.Client.Rendering;

/// <summary>
/// The enhanced style's water (Options, "Water"), OpenWinter's own: moving ripples, the sky's colour at glancing angles
/// and glints of the area's lights; at full quality also depth and foam where water meets land or creatures.
/// It draws the surfaces whose texture is the original's water (TXI "proceduretype arturo": rivers, lakes, the sea, and
/// placeables that use such a texture), unless the module brings its own water program (ModuleShaders.Water).
/// A water material is one <see cref="ShaderMaterial"/> whose shader is exchanged when the option changes, so everything
/// that holds the material (explored tiles, shared meshes) follows. Enhanced water isn't keyholed: it is see-through
/// anyway, and a hole in the surface round a wading player shows the dry bed.
/// </summary>
public static class Water
{
    /// <summary>Metadata on a world material that is water.</summary>
    public const string Meta = "ow_water";

    static WaterQuality _quality;
    static readonly List<(WeakReference<ShaderMaterial> Material, Shader Original)> Materials = new();
    static Shader? _simple, _full;
    static NoiseTexture2D? _ripples, _foam;
    static Color _sky = new(0.3f, 0.35f, 0.4f);

    /// <summary>The tilesets also animate lava, molten metal and fog this way: those keep their own look.</summary>
    public static bool IsWater(string name, TextureFactory.Entry tex) =>
        tex.Info.Procedure == "arturo" && tex.Info.Blending == "default" && tex.HasAlpha
        && (tex.Info.BumpyShiny.Length > 0 || name.Contains("water", StringComparison.OrdinalIgnoreCase) || name.Contains("wtsea", StringComparison.OrdinalIgnoreCase));

    /// <summary>Not for a blacked-out (unexplored) copy of water, nor when a script replaced its texture.</summary>
    public static bool Wants(StandardMaterial3D m) =>
        m.HasMeta(Meta) && !m.HasMeta("openwinter_swap") && m.ShadingMode == BaseMaterial3D.ShadingModeEnum.PerPixel;

    /// <summary>Takes over a water material (its parameters are those of the keyholed world materials).</summary>
    public static void Register(ShaderMaterial material)
    {
        Materials.RemoveAll(m => !m.Material.TryGetTarget(out _));
        Materials.Add((new WeakReference<ShaderMaterial>(material), material.Shader));
        Apply(material, material.Shader);
    }

    public static void SetQuality(WaterQuality quality)
    {
        if (_quality == quality) return;
        _quality = quality;
        foreach (var (weak, original) in Materials)
            if (weak.TryGetTarget(out var m)) Apply(m, original);
    }

    static void Apply(ShaderMaterial m, Shader original)
    {
        if (_quality == WaterQuality.Original) { m.Shader = original; return; }
        _ripples ??= Noise(0.012f, normal: true);
        _foam ??= Noise(0.03f, normal: false);
        m.Shader = _quality == WaterQuality.Full
            ? _full ??= new Shader { Code = Code.Replace("//FULL", "#define FULL") }
            : _simple ??= new Shader { Code = Code };
        m.SetShaderParameter("ripples", _ripples);
        m.SetShaderParameter("foam_noise", _foam);
        Tint(m);
    }

    static NoiseTexture2D Noise(float frequency, bool normal) => new()
    {
        Width = 256, Height = 256, Seamless = true, GenerateMipmaps = true, AsNormalMap = normal, BumpStrength = 8f,
        Noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = frequency, FractalOctaves = 4, Seed = normal ? 7 : 19 },
    };

    /// <summary>The colour the surface reflects, from the area's fog and ambient light (both follow the time of day).</summary>
    public static void SetSky(Color fog, Color ambient, bool interior)
    {
        // Under a roof there is no sky to reflect, only a little of the room.
        var sky = interior ? ambient.Lerp(fog, 0.5f) * 0.35f : fog.Lerp(ambient, 0.25f);
        // Fog colours are often strongly tinted; a whole lake of one looks painted.
        float grey = 0.2126f * sky.R + 0.7152f * sky.G + 0.0722f * sky.B;
        sky = sky.Lerp(new Color(grey, grey, grey), 0.4f);
        sky.A = 1;
        bool same = sky.IsEqualApprox(_sky);
        _sky = sky;
        if (same || _quality == WaterQuality.Original) return;
        foreach (var (weak, _) in Materials)
            if (weak.TryGetTarget(out var m)) Tint(m);
    }

    static void Tint(ShaderMaterial m) => m.SetShaderParameter("sky_color", _sky);

    const string Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_disabled, diffuse_lambert, specular_schlick_ggx;
//FULL

uniform vec4 albedo : source_color;
uniform sampler2D texture_albedo : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 uv1_scale;
uniform vec3 uv1_offset;
uniform sampler2D ripples : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D foam_noise : hint_default_black, filter_linear_mipmap, repeat_enable;
uniform vec4 sky_color : source_color = vec4(0.3, 0.35, 0.4, 1.0);
#ifdef FULL
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
#endif

varying vec3 world_pos;
varying vec3 world_normal;

void vertex() {
	UV = UV * uv1_scale.xy + uv1_offset.xy;
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize(MODEL_NORMAL_MATRIX * NORMAL);
}

#ifdef FULL
vec3 scene_position(float depth, vec2 uv, mat4 inv_projection, mat4 inv_view) {
	vec4 view = inv_projection * vec4(uv * 2.0 - 1.0, depth, 1.0);
	return (inv_view * vec4(view.xyz / view.w, 1.0)).xyz;
}
#endif

void fragment() {
	// Ripples run over the world, so they join up across tiles; a steep surface (a fall) uses its own texture space.
	bool flat_water = abs(normalize(world_normal).y) > 0.5;
	vec2 at = flat_water ? world_pos.xz : UV * 4.0;
	vec2 a = texture(ripples, at * 0.085 + TIME * vec2(0.021, 0.013)).xy * 2.0 - 1.0;
	vec2 b = texture(ripples, at * 0.21 + TIME * vec2(-0.027, 0.019)).xy * 2.0 - 1.0;
	vec2 c = texture(ripples, at * 0.034 + TIME * vec2(0.007, -0.011)).xy * 2.0 - 1.0;
	vec2 wave = a * 0.5 + b * 0.35 + c * 0.45;
	vec3 to_camera = normalize(CAMERA_POSITION_WORLD - world_pos);
	vec3 n = flat_water ? normalize(vec3(wave.x * 0.45, to_camera.y < 0.0 ? -1.0 : 1.0, wave.y * 0.45)) : normalize(world_normal + vec3(wave.x, 0.0, wave.y) * 0.2);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);

	vec4 surface = texture(texture_albedo, UV + wave * 0.035 + TIME * vec2(0.006, 0.004)) * albedo;
	float fresnel = min(0.06 + 0.94 * pow(1.0 - clamp(dot(n, to_camera), 0.0, 1.0), 5.0), 0.75);
	// A soft gradient: the horizon's colour low down, darker overhead.
	float up = clamp(reflect(-to_camera, n).y, 0.0, 1.0);
	vec3 sky = sky_color.rgb * mix(1.0, 0.55, up);
	ROUGHNESS = 0.16;
	METALLIC = 0.0;
	SPECULAR = 0.5;
#ifdef FULL
	// What is behind is blended, not read back from the screen: ground overlays, particles and other translucent things
	// under the surface are missing from the screen texture (it showed holes in the bed there).
	vec3 behind = scene_position(textureLod(depth_texture, SCREEN_UV, 0.0).r, SCREEN_UV, INV_PROJECTION_MATRIX, INV_VIEW_MATRIX);
	float body = max(1.0 - exp(-distance(behind, world_pos) * 0.36), surface.a * 0.3);
	float depth = abs(world_pos.y - behind.y);
	// Foam gathers where the bed rises through the surface; a flat bed a hand below it (a marsh) has none.
	float level_bed = abs(normalize(cross(dFdx(behind), dFdy(behind)) + vec3(0.0, 1e-9, 0.0)).y);
	float edge = flat_water ? (1.0 - smoothstep(0.0, 0.35, depth)) * (1.0 - smoothstep(0.94, 0.985, level_bed)) : 0.0;
	// Blades of grass and railings break the surface too, but a pixel-wide thing has no foam of its own.
	edge *= 1.0 - smoothstep(0.01, 0.03, max(length(dFdx(behind)), length(dFdy(behind))) / distance(CAMERA_POSITION_WORLD, world_pos));
	float bubbles = texture(foam_noise, at * 0.35 + wave * 0.06 + TIME * vec2(0.03, -0.02)).r;
	float foam = smoothstep(0.66, 0.98, edge * 0.62 + bubbles * 0.5) * 0.5;
	float cover = 1.0 - (1.0 - body) * (1.0 - fresnel) * (1.0 - foam);
	ALBEDO = mix(surface.rgb * vec3(1.05, 1.3, 1.35) * body, vec3(0.8), foam) / cover;
	EMISSION = sky * fresnel * (1.0 - foam) / cover;
	// Fades in over the last few centimetres, so the waterline is no hard cut.
	ALPHA = cover * smoothstep(0.0, 0.06, depth);
#else
	ALBEDO = surface.rgb * (1.0 - 0.6 * fresnel);
	EMISSION = sky * fresnel;
	ALPHA = clamp(mix(surface.a, 1.0, fresnel), 0.0, 0.98);
#endif
}
""";
}
