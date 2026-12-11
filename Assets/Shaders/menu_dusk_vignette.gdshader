shader_type canvas_item;

// Cinematic dusk-to-night atmosphere overlay:
// - Wide, natural, soft outer vignette around all four screen borders
// - Deep, uncluttered dark twilight negative space across the left ~42% for Logo & menu UI
// - Restrained dusk horizon warmth on upper-right edge (no neon, no overexposure)
uniform float u_time = 0.0;
uniform float fade_black : hint_range(0.0, 1.0) = 0.0;
uniform vec3 vignette_color : source_color = vec3(0.032, 0.036, 0.052);
uniform vec3 dusk_warm_tint : source_color = vec3(0.32, 0.16, 0.09);

float hash12(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

void fragment() {
    vec2 uv = UV;

    // 1. Wide, natural elliptical vignette centered over the right-side highway convoy
    vec2 v_delta = (uv - vec2(0.68, 0.50)) * vec2(1.16, 1.08);
    float v_dist = length(v_delta);
    float outer_vig = smoothstep(0.32, 1.02, v_dist);
    outer_vig = outer_vig * outer_vig * 0.76;

    // 2. Soft dark negative-space curtain across the left ~42% for Logo & menu legibility
    float left_curtain = (1.0 - smoothstep(0.14, 0.56, uv.x));
    left_curtain = smoothstep(0.0, 1.0, left_curtain) * 0.82;

    // 3. Gentle top/bottom cinema framing falloff
    float top_dark = (1.0 - smoothstep(0.0, 0.22, uv.y)) * 0.30;
    float bot_dark = smoothstep(0.80, 1.0, uv.y) * 0.36;

    float darkness = clamp(max(outer_vig, left_curtain) + top_dark * 0.50 + bot_dark * 0.58, 0.0, 0.92);

    // 4. Very subtle dying-dusk horizon kiss on upper-right (low saturation, restrained)
    float horizon_kiss = smoothstep(0.42, 1.0, uv.x) * (1.0 - smoothstep(0.0, 0.58, uv.y));
    float dusk_breath = 0.92 + 0.08 * sin(u_time * 0.45);
    vec3 tint = mix(vignette_color, mix(vignette_color, dusk_warm_tint, 0.24), horizon_kiss * dusk_breath);

    // Fine 1x native filmic dither to prevent banding without disturbing High-bit pixel crispness
    float grain = (hash12(floor(FRAGCOORD.xy) + floor(u_time * 10.0)) - 0.5) * 0.009;
    vec3 out_rgb = mix(tint + vec3(grain), vec3(0.0), fade_black);
    float out_alpha = clamp(mix(darkness, 1.0, fade_black), 0.0, 1.0);

    COLOR = vec4(out_rgb, out_alpha);
}
