shader_type canvas_item;

uniform vec4 sheen_color : source_color = vec4(1.0, 0.92, 0.65, 0.32);
uniform float speed = 0.55;
uniform float band_width = 0.14;
uniform float interval = 3.2;

void fragment() {
    vec4 tex = texture(TEXTURE, UV);
    float t = mod(TIME * speed, interval);
    float diag = UV.x * 0.75 + UV.y * 0.45;
    float dist = abs(diag - (t - 0.35));
    // Hard-stepped dual band for high-bit pixel metallic gleam
    float sheen = step(dist, band_width) * 0.55 + step(dist, band_width * 0.38) * 0.45;
    vec3 col = mix(tex.rgb, tex.rgb + sheen_color.rgb, sheen * sheen_color.a);
    COLOR = vec4(col, tex.a * COLOR.a);
}
