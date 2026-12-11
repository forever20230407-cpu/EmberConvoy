shader_type canvas_item;

// Crisp 1-pixel outer silhouette outline for Sprite-Stacked 2.5D entities.
// Runs on the transparent EntitySubViewport texture so internal Z-slices never outline each other.
uniform vec4 outline_color : source_color = vec4(0.065, 0.062, 0.082, 0.96);

void fragment() {
    vec4 center = texture(TEXTURE, UV);
    if (center.a > 0.45) {
        COLOR = vec4(center.rgb * COLOR.rgb, center.a * COLOR.a);
    } else {
        vec2 px = TEXTURE_PIXEL_SIZE;
        float a_up = texture(TEXTURE, UV + vec2(0.0, -px.y)).a;
        float a_dn = texture(TEXTURE, UV + vec2(0.0,  px.y)).a;
        float a_lf = texture(TEXTURE, UV + vec2(-px.x, 0.0)).a;
        float a_rt = texture(TEXTURE, UV + vec2( px.x, 0.0)).a;
        float neighbor = max(max(a_up, a_dn), max(a_lf, a_rt));
        if (neighbor > 0.45) {
            COLOR = vec4(outline_color.rgb, outline_color.a * COLOR.a);
        } else {
            COLOR = vec4(0.0);
        }
    }
}
