shader_type canvas_item;

uniform vec4 core_color : source_color = vec4(1.0, 0.54, 0.17, 1.0);
uniform vec4 highlight_color : source_color = vec4(1.0, 0.86, 0.45, 1.0);
uniform float speed = 1.6;
uniform float pulse_strength = 0.28;
uniform float pixel_steps = 24.0;

void fragment() {
    vec4 base = texture(TEXTURE, UV);
    // Quantize UV along flow axis so the energy shimmer respects pixel art crispness
    float qx = floor(UV.x * pixel_steps) / pixel_steps;
    float wave = 0.5 + 0.5 * sin(qx * 14.0 - TIME * speed * 4.5);
    float band = smoothstep(0.68, 0.96, wave);
    vec3 col = mix(base.rgb * core_color.rgb, highlight_color.rgb, band * pulse_strength);
    COLOR = vec4(col, base.a * COLOR.a);
}
