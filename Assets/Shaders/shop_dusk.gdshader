shader_type canvas_item;

// Use logical pixels so the two fades follow the controls on wide and tall viewports.
uniform float height = 720.0;
uniform float shelf = 474.0;

void fragment() {
    float y = UV.y * height;
    float edges = smoothstep(0.30, 0.55, abs(UV.x - 0.5));
    float top = 1.0 - smoothstep(24.0, 161.0, y);
    float ground = smoothstep(shelf - 215.0, shelf + 66.0, y);
    float foot = smoothstep(shelf, height, y);
    vec3 ink = mix(vec3(.060, .050, .050), vec3(.045, .041, .048), foot);
    float alpha = max(ground * .88 + .10 * foot, .79 * top) + .27 * edges * (1.0 - ground);
    COLOR = vec4(ink, min(.98, alpha) * COLOR.a);
}
