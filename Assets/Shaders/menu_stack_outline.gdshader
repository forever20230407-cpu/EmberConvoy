shader_type canvas_item;

// Refined 1-pixel outer silhouette rim for High-bit Pixel Art Sprite Stacks.
// Runs at native 1x resolution with restrained translucent dark ink so fine mechanical
// edges stay crisp without thick black borders swallowing small details.
uniform vec4 outline_color : source_color = vec4(0.055, 0.058, 0.078, 0.62);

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
