using OpenWinter.Client.Preferences;
using Godot;

namespace OpenWinter.Client.Rendering;

/// <summary>
/// The enhanced style's water (Options, "Water"), OpenWinter's own: moving ripples, the sky's colour at glancing angles
/// and glints of the area's lights; at full quality also depth and foam where water meets land or creatures,
/// and with reflections a mirror image of what is on screen (nothing off screen, behind something or see-through).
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
    static Shader? _simple, _full, _reflections;
    static NoiseTexture2D? _ripples, _foam;
    static float _rain;
    static Color _sky = new(0.3f, 0.35f, 0.4f);
    /// <summary>The colour of the sky that surfaces reflect.</summary>
    public static Color Sky => _sky;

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
        m.Shader = _quality switch
        {
            WaterQuality.Reflections => _reflections ??= new Shader { Code = Code.Replace("//FULL", "#define FULL\n#define REFLECTIONS") },
            WaterQuality.Full => _full ??= new Shader { Code = Code.Replace("//FULL", "#define FULL") },
            _ => _simple ??= new Shader { Code = Code },
        };
        m.SetShaderParameter("ripples", _ripples);
        m.SetShaderParameter("foam_noise", _foam);
        m.SetShaderParameter("rain", _rain);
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

    /// <summary>How hard it rains on the water (0 to 1): rings spread on the surface.</summary>
    public static void SetRain(float rain)
    {
        if (Mathf.IsEqualApprox(rain, _rain)) return;
        _rain = rain;
        if (_quality == WaterQuality.Original) return;
        foreach (var (weak, _) in Materials)
            if (weak.TryGetTarget(out var m)) m.SetShaderParameter("rain", rain);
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
uniform float rain = 0.0;
#ifdef FULL
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
#endif

#ifdef REFLECTIONS
uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;
#endif

""" + FarCut.ShaderCode + """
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

// The slope of rings spreading from drops, one drop at a time in each square of the surface.
vec2 rings(vec2 p, float offset) {
	vec2 cell = floor(p + offset);
	float seed = fract(sin(dot(cell, vec2(12.9898, 78.233)) + offset * 7.0) * 43758.5453);
	float t = TIME * 1.4 + seed * 10.0;
	float turn = fract(t);
	vec2 middle = vec2(0.3) + 0.4 * vec2(fract(seed * 57.3 + floor(t) * 0.618), fract(seed * 113.7 + floor(t) * 0.414));
	vec2 from = fract(p + offset) - middle;
	float d = length(from);
	float band = 1.0 - smoothstep(0.0, 0.06, abs(d - turn * 0.3));
	return from / max(d, 0.001) * band * (1.0 - turn);
}

#ifdef REFLECTIONS
float scene_view_z(sampler2D depths, vec2 uv, mat4 inv_projection) {
	vec4 v = inv_projection * vec4(uv * 2.0 - 1.0, textureLod(depths, uv, 0.0).r, 1.0);
	return v.z / v.w;
}

vec2 to_screen(vec3 view, mat4 projection) {
	vec4 clip = projection * vec4(view, 1.0);
	return clip.xy / clip.w * 0.5 + 0.5;
}

// Follows a ray (view space) over the depth of the view: where it meets something (xy) and how much to trust it (z).
vec3 trace(vec3 from, vec3 dir, float jitter, sampler2D depths, mat4 projection, mat4 inv_projection) {
	float at = 0.0, before = 0.0, stride = 0.12;
	for (int i = 0; i < 32; i++) {
		before = at;
		at += stride * (i == 0 ? 0.5 + jitter : 1.0);
		stride *= 1.14;
		vec3 p = from + dir * at;
		if (p.z > -0.1) break;
		vec2 uv = to_screen(p, projection);
		if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) break;
		float behind = scene_view_z(depths, uv, inv_projection) - p.z;
		if (behind <= 0.0 || behind > stride * 1.6 + 0.25) continue;
		float near = before, far = at;
		for (int k = 0; k < 5; k++) {
			float mid = (near + far) * 0.5;
			vec3 q = from + dir * mid;
			if (scene_view_z(depths, to_screen(q, projection), inv_projection) > q.z) far = mid; else near = mid;
		}
		uv = to_screen(from + dir * far, projection);
		vec2 edge = smoothstep(vec2(0.0), vec2(0.12), uv) * smoothstep(vec2(0.0), vec2(0.12), 1.0 - uv);
		return vec3(uv, edge.x * edge.y * (1.0 - smoothstep(20.0, 45.0, far)));
	}
	return vec3(0.0);
}
#endif

void fragment() {
	if (past_fog(VERTEX, INV_VIEW_MATRIX, CAMERA_POSITION_WORLD)) discard;
	// Ripples run over the world, so they join up across tiles; a steep surface (a fall) uses its own texture space.
	bool flat_water = abs(normalize(world_normal).y) > 0.5;
	vec2 at = flat_water ? world_pos.xz : UV * 4.0;
	vec2 a = texture(ripples, at * 0.085 + TIME * vec2(0.021, 0.013)).xy * 2.0 - 1.0;
	vec2 b = texture(ripples, at * 0.21 + TIME * vec2(-0.027, 0.019)).xy * 2.0 - 1.0;
	vec2 c = texture(ripples, at * 0.034 + TIME * vec2(0.007, -0.011)).xy * 2.0 - 1.0;
	vec2 wave = a * 0.5 + b * 0.35 + c * 0.45;
	// Close by, the broad swell alone looks still: two finer, quicker layers crossing each other, gone further off.
	float close_by = 1.0 - smoothstep(8.0, 24.0, distance(CAMERA_POSITION_WORLD, world_pos));
	if (close_by > 0.0) {
		vec2 d = texture(ripples, at * 0.75 + TIME * vec2(0.11, 0.07)).xy * 2.0 - 1.0;
		vec2 e = texture(ripples, at.yx * 1.3 + TIME * vec2(-0.09, 0.13)).xy * 2.0 - 1.0;
		wave += (d * 0.4 + e * 0.3) * close_by;
	}
	if (rain > 0.0 && flat_water) wave += (rings(world_pos.xz * 1.3, 0.0) + rings(world_pos.xz * 1.7, 0.37)) * rain * 1.4;
	vec3 to_camera = normalize(CAMERA_POSITION_WORLD - world_pos);
	vec3 n = flat_water ? normalize(vec3(wave.x * 0.45, to_camera.y < 0.0 ? -1.0 : 1.0, wave.y * 0.45)) : normalize(world_normal + vec3(wave.x, 0.0, wave.y) * 0.2);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);

	vec4 surface = texture(texture_albedo, UV + wave * (0.035 + 0.03 * close_by) + TIME * vec2(0.006, 0.004));
	// Close by, a second copy of the texture drifting the other way over the first: the pattern itself moves.
	if (close_by > 0.0) {
		vec4 drift = texture(texture_albedo, UV * 1.37 + vec2(0.31, 0.57) + wave * 0.05 - TIME * vec2(0.013, -0.009));
		surface = mix(surface, drift, 0.45 * close_by);
	}
	surface *= albedo;
	float fresnel = min(0.06 + 0.94 * pow(1.0 - clamp(dot(n, to_camera), 0.0, 1.0), 5.0), 0.75);
	// A soft gradient: the horizon's colour low down, darker overhead.
	float up = clamp(reflect(-to_camera, n).y, 0.0, 1.0);
	vec3 sky = sky_color.rgb * mix(1.0, 0.55, up);
#ifdef REFLECTIONS
	if (flat_water && to_camera.y > 0.0) {
		// A calmer surface than the one that glints, so the image holds together.
		vec3 calm = normalize(vec3(wave.x * 0.07, 1.0, wave.y * 0.07));
		vec3 dir = normalize((VIEW_MATRIX * vec4(reflect(-to_camera, calm), 0.0)).xyz);
		float jitter = fract(sin(dot(FRAGCOORD.xy, vec2(12.9898, 78.233))) * 43758.5453);
		vec3 hit = trace(VERTEX, dir, jitter, depth_texture, PROJECTION_MATRIX, INV_PROJECTION_MATRIX);
		if (hit.z > 0.0) {
			// Only what stands above the water: the bed isn't mirrored.
			vec3 seen = scene_position(textureLod(depth_texture, hit.xy, 0.0).r, hit.xy, INV_PROJECTION_MATRIX, INV_VIEW_MATRIX);
			float trust = hit.z * smoothstep(0.0, 0.15, seen.y - world_pos.y);
			// Seen from above, true water mirrors little; an image needs somewhat more to show.
			float mirror = min(0.16 + 0.84 * pow(1.0 - clamp(to_camera.y, 0.0, 1.0), 3.0), 0.8);
			sky = mix(sky, textureLod(screen_texture, hit.xy, 0.0).rgb, trust);
			fresnel = mix(fresnel, mirror, trust);
		}
	}
#endif
	ROUGHNESS = 0.16;
	METALLIC = 0.0;
	SPECULAR = 0.5;
#ifdef FULL
	// What is behind is blended, not read back from the screen: ground overlays, particles and other translucent things
	// under the surface are missing from the screen texture (it showed holes in the bed there).
	vec3 behind = scene_position(textureLod(depth_texture, SCREEN_UV, 0.0).r, SCREEN_UV, INV_PROJECTION_MATRIX, INV_VIEW_MATRIX);
	float body = max(1.0 - exp(-distance(behind, world_pos) * 0.36), surface.a * 0.7);
	float depth = abs(world_pos.y - behind.y);
	// Foam gathers where the bed rises through the surface; a flat bed a hand below it (a marsh) has none.
	float level_bed = abs(normalize(cross(dFdx(behind), dFdy(behind)) + vec3(0.0, 1e-9, 0.0)).y);
	float edge = flat_water ? (1.0 - smoothstep(0.0, 0.35, depth)) * (1.0 - smoothstep(0.94, 0.985, level_bed)) : 0.0;
	// Blades of grass and railings break the surface too, but a pixel-wide thing has no foam of its own.
	edge *= 1.0 - smoothstep(0.01, 0.03, max(length(dFdx(behind)), length(dFdy(behind))) / distance(CAMERA_POSITION_WORLD, world_pos));
	float bubbles = texture(foam_noise, at * 0.35 + wave * 0.06 + TIME * vec2(0.03, -0.02)).r;
	float foam = smoothstep(0.66, 0.98, edge * 0.62 + bubbles * 0.5) * 0.4;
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
