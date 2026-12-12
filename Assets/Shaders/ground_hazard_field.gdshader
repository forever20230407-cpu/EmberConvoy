shader_type canvas_item;
render_mode blend_mix;

// 40x6 RGBAFloat 数据纹理：
// Row 0: 酸液池主数据 (pos.x, pos.y, radius, life_alpha)
// Row 1: 酸液池细节 (age, wetness, seed, splash_energy)
// Row 2: 飞行中酸液落点主数据 (target.x, target.y, radius, progress)
// Row 3: 飞行中酸液落点细节 (seed, height_ratio, 0, 0)
// Row 4: 引爆中自爆怪主数据 (pos.x, pos.y, radius, fuse_progress)
// Row 5: 引爆中自爆怪细节 (seed, jump_z, 0, 0)
uniform sampler2D data_tex : filter_nearest, repeat_disable;
uniform int acid_count = 0;
uniform int landing_count = 0;
uniform int boomer_count = 0;
uniform float u_time = 0.0;
uniform float pixel_size = 1.0;

const int MAX_ACID = 40;
const int MAX_LANDING = 24;
const int MAX_BOOMER = 32;

varying vec2 v_world_pos;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

vec2 hash22(vec2 p) {
    float n = hash21(p);
    return vec2(n, hash21(p + vec2(37.1, 19.7)));
}

float vnoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm2(vec2 p) {
    return vnoise(p) * 0.65 + vnoise(p * 2.07 + vec2(17.3, 9.1)) * 0.35;
}

// 纯算术 4x4 Bayer 有序抖动，将半透明渐变转为干净的像素颗粒过渡
float bayer4(vec2 px) {
    vec2 p = mod(floor(px), 4.0);
    vec2 p2 = mod(p, 2.0);
    vec2 p4 = floor(p * 0.5);
    float b0 = mod(p2.x * 2.0 + p2.y * 3.0, 4.0);
    float b1 = mod(p4.x * 2.0 + p4.y * 3.0, 4.0);
    return (b0 * 4.0 + b1) / 16.0;
}

float smin(float a, float b, float k) {
    float h = clamp(0.5 + 0.5 * (b - a) / k, 0.0, 1.0);
    return mix(b, a, h) - k * h * (1.0 - h);
}

vec4 blend_over(vec4 dst, vec4 src) {
    float out_a = src.a + dst.a * (1.0 - src.a);
    if (out_a <= 0.0001) {
        return vec4(0.0);
    }
    vec3 out_rgb = (src.rgb * src.a + dst.rgb * dst.a * (1.0 - src.a)) / out_a;
    return vec4(out_rgb, out_a);
}

// 酸液表面沸腾气泡（返回 x=外暗边, y=亮泡体/高光）
vec2 evaluate_acid_bubbles(vec2 p, float t) {
    const float cell_size = 13.0;
    vec2 cell = floor(p / cell_size);
    vec2 local = fract(p / cell_size) * cell_size;

    vec2 rnd = hash22(cell);
    float speed = 0.62 + rnd.x * 0.58;
    float phase = fract(t * speed + rnd.y * 6.2831);

    // 仅在周期前半段活跃冒泡，避免满屏过密
    if (phase > 0.68 || rnd.x < 0.28) {
        return vec2(0.0);
    }

    float life = phase / 0.68;
    vec2 center = vec2(3.2, 3.2) + hash22(cell + vec2(11.7, 23.4)) * (cell_size - 6.4);
    float max_r = 1.6 + rnd.y * 2.1;

    float d = length(local - center);
    if (life < 0.78) {
        float r = max_r * smoothstep(0.0, 0.78, life);
        float rim = step(d, r + 1.0) * (1.0 - step(d, max(0.0, r - 0.8)));
        float body = step(d, r);
        float spec = step(length(local - (center + vec2(0.6, -0.6))), max(0.7, r * 0.48));
        return vec2(rim, max(body * 0.45, spec));
    } else {
        // 气泡破裂瞬间的小像素涟漪环
        float pop_t = (life - 0.78) / 0.22;
        float pop_r = max_r * (1.0 + pop_t * 0.65);
        float ring = step(abs(d - pop_r), 0.75) * (1.0 - pop_t);
        return vec2(0.0, ring * 0.75);
    }
}

void fragment() {
    if (acid_count <= 0 && landing_count <= 0 && boomer_count <= 0) {
        discard;
    }

    vec2 px_coord = floor(v_world_pos / pixel_size);
    vec2 p = (px_coord + vec2(0.5)) * pixel_size;
    float dither = bayer4(px_coord);
    vec4 final_col = vec4(0.0);

    // =========================================================================
    // 1. 酸液喷吐体：融合腐液沼泽 + 低空漂移毒气（多滩无缝 Smooth-Union 融合）
    // =========================================================================
    float d_acid = 1000.0;
    float d_acid_hard = 1000.0;
    float d_footprint = 1000.0;
    float acid_alpha_max = 0.0;
    float wetness = 0.0;
    float acid_splash_glow = 0.0;

    if (acid_count > 0) {
        float edge_noise = fbm2(p * 0.068 + vec2(u_time * 0.22, -u_time * 0.17));

        for (int i = 0; i < MAX_ACID; i++) {
            if (i >= acid_count) {
                break;
            }
            vec4 r0 = texelFetch(data_tex, ivec2(i, 0), 0);
            vec4 r1 = texelFetch(data_tex, ivec2(i, 1), 0);

            vec2 diff = p - r0.xy;
            float dist_sq = dot(diff, diff);
            float cull_r = r0.z + 24.0;
            if (dist_sq > cull_r * cull_r) {
                continue;
            }

            float dist = sqrt(dist_sq);
            float seed = r1.z;
            float ang = dist > 0.001 ? atan(diff.y, diff.x) : 0.0;
            // 活跃期间仅让表面在液池内部干涸，边沿始终与实际池半径对齐。
            float lobe = sin(ang * 3.0 + seed * 1.7) * 0.018
                       + sin(ang * 5.0 - seed * 2.9 + u_time * 0.65) * 0.014;
            float r_eff = r0.z * (1.0 + lobe) + (edge_noise - 0.5) * 2.4;
            float d_i = dist - r_eff;
            d_footprint = min(d_footprint, dist - r0.z);
            d_acid_hard = min(d_acid_hard, d_i);
            d_acid = smin(d_acid, d_i, 7.0);

            float influence = 1.0 - smoothstep(5.0, 16.0, d_i);
            acid_alpha_max = max(acid_alpha_max, r0.w * influence);
            wetness = max(wetness, r1.y * influence);

            // 刚落地 0.42s 内由中心向边缘翻涌的飞溅泡沫波
            if (r1.w > 0.01) {
                float splash_front = (1.0 - r1.w) * r0.z * 0.95;
                float splash_band = exp(-abs(dist - splash_front) * 0.26) * r1.w;
                acid_splash_glow = max(acid_splash_glow, splash_band);
            }
        }

        // 限制多滩完全重叠时的外扩上限，既保留柔和液面融合又确保伤害边界诚实
        d_acid = max(d_footprint - 1.4, max(d_acid, d_acid_hard - 1.5));

        if (d_acid < 11.0 && acid_alpha_max > 0.01) {
            // 1A. 地面外缘湿润腐蚀暗痕（将毒液牢牢“贴”在混凝土地砖上）
            if (d_acid > -0.5 && d_acid < 5.5) {
                float stain_t = 1.0 - smoothstep(0.0, 5.2, d_acid);
                float stain_mask = step(dither * 0.72, stain_t);
                vec4 stain_col = vec4(0.05, 0.09, 0.04, 0.34 * stain_t * stain_mask * acid_alpha_max);
                final_col = blend_over(final_col, stain_col);
            }

            // 1B. 融合后的酸液主体
            if (d_acid <= 0.2) {
                vec2 flow_uv1 = p * 0.052 + vec2(u_time * 0.32, -u_time * 0.21);
                vec2 flow_uv2 = p * 0.088 + vec2(-u_time * 0.26, u_time * 0.18);
                float swirl = fbm2(flow_uv1 + vec2(vnoise(flow_uv2) * 1.4, -vnoise(flow_uv2 + vec2(5.2, 3.7)) * 1.4));
                float rim_noise = vnoise(p * 0.19 + vec2(u_time * 0.85, -u_time * 0.65));

                // 像素阶梯化毒液层次色（深沼泽底 -> 腐蚀中层 -> 荧光胆汁脉络）
                vec3 deep_sludge = vec3(0.14, 0.20, 0.14);
                vec3 mid_sludge = vec3(0.29, 0.41, 0.20);
                vec3 bright_vein = vec3(0.59, 0.70, 0.26);
                vec3 toxic_hi = vec3(0.87, 0.90, 0.46);

                vec3 body_rgb = deep_sludge;
                if (swirl > 0.44) {
                    body_rgb = mid_sludge;
                }
                if (swirl > 0.64) {
                    body_rgb = bright_vein;
                }
                if (swirl > 0.78) {
                    body_rgb = mix(bright_vein, toxic_hi, 0.55);
                }

                // 越靠深处越幽暗、边缘更鲜活
                float depth_dark = 1.0 - smoothstep(-20.0, -3.0, d_acid);
                body_rgb = mix(body_rgb, body_rgb * 0.76, depth_dark * 0.35);

                // 飞溅初生期的翻涌泡沫高亮
                body_rgb = mix(body_rgb, toxic_hi, clamp(acid_splash_glow * 0.65, 0.0, 0.65));

                // 内部沸腾冒泡点
                if (d_acid < -4.2) {
                    vec2 bub = evaluate_acid_bubbles(p, u_time);
                    body_rgb = mix(body_rgb, vec3(0.10, 0.15, 0.07), bub.x * 0.85);
                    body_rgb = mix(body_rgb, vec3(0.93, 0.94, 0.56), bub.y * 0.92);
                }

                // 融合外轮廓：1.5px 深色油渍像素描边 + 断续嘶嘶冒泡的腐蚀泡沫边
                float residue = smoothstep(0.27, 0.50, swirl + wetness * 0.56);
                float body_alpha = mix(0.68, 0.57, depth_dark) * (0.5 + 0.5 * residue);
                body_rgb = mix(vec3(0.14, 0.16, 0.11), body_rgb, residue);
                if (d_acid > -1.4) {
                    body_rgb = vec3(0.06, 0.13, 0.04);
                    body_alpha = 0.82;
                } else if (d_acid > -4.2) {
                    float fizz = step(0.42, rim_noise + acid_splash_glow * 0.35);
                    vec3 foam_col = mix(vec3(0.61, 0.73, 0.32), toxic_hi, step(0.68, rim_noise));
                    body_rgb = mix(body_rgb, foam_col, fizz * 0.88);
                    body_alpha = mix(body_alpha, 0.74, fizz);
                }

                final_col = blend_over(final_col, vec4(body_rgb, body_alpha * acid_alpha_max));
            }

            // 1C. 低空漂移的毒气瘴雾（贴地漂浮且向边缘柔散，强化“丢毒气”观感）
            vec2 gas_p1 = p * 0.045 + vec2(-u_time * 0.38, u_time * 0.26);
            vec2 gas_p2 = p * 0.075 + vec2(u_time * 0.22, u_time * 0.42);
            float gas_density = fbm2(gas_p1) * 0.60 + vnoise(gas_p2) * 0.40;
            float gas_zone = 1.0 - smoothstep(-10.0, 10.0, d_acid);
            float gas_mask = smoothstep(0.46, 0.78, gas_density) * gas_zone;
            float gas_dithered = step(dither * 0.85, gas_mask) * gas_mask;
            if (gas_dithered > 0.01) {
                vec3 gas_rgb = mix(vec3(0.51, 0.65, 0.31), vec3(0.78, 0.85, 0.44), smoothstep(0.58, 0.82, gas_density));
                final_col = blend_over(final_col, vec4(gas_rgb, gas_dithered * 0.28 * acid_alpha_max));
            }
        }
    }

    // =========================================================================
    // 2. 飞行中酸液弹的地面落点弱提示（置于车体之下、且已覆盖酸液处自动静默融合）
    // =========================================================================
    if (landing_count > 0) {
        float d_land = 1000.0;
        float d_land_hard = 1000.0;
        float land_prog_max = 0.0;
        float land_swirl_core = 0.0;

        for (int i = 0; i < MAX_LANDING; i++) {
            if (i >= landing_count) {
                break;
            }
            vec4 r2 = texelFetch(data_tex, ivec2(i, 2), 0);
            vec4 r3 = texelFetch(data_tex, ivec2(i, 3), 0);

            vec2 diff = p - r2.xy;
            float dist_sq = dot(diff, diff);
            float cull_r = r2.z + 12.0;
            if (dist_sq > cull_r * cull_r) {
                continue;
            }

            float dist = sqrt(dist_sq);
            float prog = clamp(r2.w, 0.0, 1.0);
            float seed = r3.x;
            float ang = dist > 0.001 ? atan(diff.y, diff.x) : 0.0;
            float cur_r = r2.z - 1.0 + prog;
            float organic = sin(ang * 4.0 + seed * 2.1 - u_time * 3.0) * 0.9;
            float d_i = dist - (cur_r + organic);

            d_land_hard = min(d_land_hard, d_i);
            d_land = smin(d_land, d_i, 10.0);

            float w = 1.0 - smoothstep(2.0, 12.0, d_i);
            land_prog_max = max(land_prog_max, prog * w);

            // 落点中心极柔和的溅射预兆暗斑（随毒球下落渐实）
            float core = exp(-dist_sq / (48.0 + prog * 140.0)) * prog;
            land_swirl_core = max(land_swirl_core, core);
        }

        d_land = max(d_land, d_land_hard - 3.5);

        // 若该像素已在现有酸液池内，则大幅抑制落点描边，杜绝圈中套圈
        float bare_ground = smoothstep(-5.0, 4.0, d_acid);
        if (d_land < 4.0 && land_prog_max > 0.04 && bare_ground > 0.05) {
            float appear = smoothstep(0.04, 0.32, land_prog_max) * bare_ground;
            float mist_n = fbm2(p * 0.085 + vec2(-u_time * 0.9, u_time * 0.6));

            // 柔和的中心湿雾斑点，绝非扁平亮绿实心圆
            if (land_swirl_core > 0.04) {
                float core_m = step(dither * 0.85, land_swirl_core * mist_n * 1.45);
                vec4 core_col = vec4(0.60, 0.70, 0.25, 0.24 * land_swirl_core * core_m * appear);
                final_col = blend_over(final_col, core_col);
            }

            // 断续像素腐蚀雾边（低对比度、有机碎裂感，仅提示大致落区而不刺眼）
            if (d_land > -2.6 && d_land < 1.2) {
                float dash_n = vnoise(p * 0.24 + vec2(u_time * 1.6, -u_time * 1.2));
                float seg = step(0.46, dash_n);
                if (seg > 0.5) {
                    vec3 rim_rgb = d_land > -0.6
                        ? vec3(0.08, 0.16, 0.05)
                        : mix(vec3(0.67, 0.72, 0.28), vec3(0.87, 0.93, 0.44), land_prog_max);
                    float rim_a = (d_land > -0.6 ? 0.57 : 0.72) * (0.60 + 0.40 * land_prog_max) * appear;
                    final_col = blend_over(final_col, vec4(rim_rgb, rim_a));
                }
            }
        }
    }

    // =========================================================================
    // 3. 燃料自爆体：统一热浪焦痕危险域 + 核心炙烤熔斑（多只重叠自动融合为单一轮廓）
    // =========================================================================
    if (boomer_count > 0) {
        float d_boomer = 1000.0;
        float d_boomer_hard = 1000.0;
        float max_fuse = 0.0;
        float core_heat = 0.0;
        float shimmer_n = fbm2(p * 0.075 + vec2(u_time * 0.65, -u_time * 0.95));

        for (int i = 0; i < MAX_BOOMER; i++) {
            if (i >= boomer_count) {
                break;
            }
            vec4 r4 = texelFetch(data_tex, ivec2(i, 4), 0);
            vec4 r5 = texelFetch(data_tex, ivec2(i, 5), 0);

            vec2 diff = p - r4.xy;
            float dist_sq = dot(diff, diff);
            float cull_r = r4.z + 18.0;
            if (dist_sq > cull_r * cull_r) {
                continue;
            }

            float dist = sqrt(dist_sq);
            float radius = r4.z;
            float fuse = clamp(r4.w, 0.0, 1.0);
            float jump_z = r5.y;

            // 轻微热浪边界扰动，彻底打破生硬几何圆规线，同时保持 70f 杀伤半径精准可读
            float d_i = dist - radius + (shimmer_n - 0.5) * 3.8;
            d_boomer_hard = min(d_boomer_hard, dist - radius);
            d_boomer = smin(d_boomer, d_i, 10.0);

            float zone_w = 1.0 - smoothstep(radius + 4.0, radius + 16.0, dist);
            max_fuse = max(max_fuse, fuse * zone_w);

            // 仅在自爆怪脚下燃料罐附近的局部高温热辐射（用 max 而非叠加，多只不糊成一团）
            float air_atten = clamp(1.0 - jump_z / 58.0, 0.32, 1.0);
            float heat_spread = 220.0 + fuse * 560.0;
            float c_heat = exp(-dist_sq / heat_spread) * (0.38 + 0.62 * fuse) * air_atten;
            core_heat = max(core_heat, c_heat);
        }

        // 限制多只自爆怪紧贴重叠时的外扩幅度（最多柔和倒角 1.2px），确保 70f 判定绝对诚实
        d_boomer = max(d_boomer, d_boomer_hard - 1.2);

        if (d_boomer < 6.0) {
            float critical = smoothstep(0.68, 1.0, max_fuse);
            float fast_flicker = 0.5 + 0.5 * sin(u_time * 15.0 + max_fuse * 6.28);

            // 3A. 统一外轮廓的贴地焦黑热影（压在水泥地缝上，消除“漂浮在屏幕表面”的廉价感）
            if (d_boomer > -1.5 && d_boomer < 4.5) {
                float shadow_t = 1.0 - smoothstep(-0.5, 4.2, d_boomer);
                float shadow_m = step(dither * 0.70, shadow_t);
                vec4 scorch_rim = vec4(0.09, 0.03, 0.02, 0.42 * shadow_t * shadow_m * (0.55 + 0.45 * max_fuse));
                final_col = blend_over(final_col, scorch_rim);
            }

            // 3B. 内部克制的通透热浪霾 + 随引信临爆由边界向内加深的炙热渐变（彻底摒弃实心红盘与多圈内环）
            if (d_boomer <= 0.0) {
                float heat_wave = fbm2(p * 0.062 + vec2(0.0, u_time * 1.9));
                float rim_depth = mix(10.0, 26.0, max_fuse);
                float inward_glow = smoothstep(-rim_depth, -1.5, d_boomer);

                // 中段保持高度通透，仅靠边界内侧形成像素抖动热浪晕
                float base_haze = (0.032 + 0.055 * max_fuse) * (0.72 + 0.45 * heat_wave);
                float rim_haze = inward_glow * inward_glow * (0.08 + 0.17 * max_fuse) * (0.70 + 0.55 * heat_wave);
                // 工业警戒纹，仅压在危险内缘。
                float hazard_stripe = step(0.49, fract((p.x + p.y) / 9.0));
                float total_haze = base_haze + rim_haze * (0.68 + 0.63 * hazard_stripe);
                float haze_dither = step(dither * 0.85, total_haze * 4.4);

                vec3 haze_rgb = mix(
                    vec3(0.70, 0.16, 0.06),
                    mix(vec3(1.00, 0.44, 0.12), vec3(1.00, 0.84, 0.36), critical * inward_glow),
                    clamp(inward_glow * 0.75 + critical * 0.45, 0.0, 1.0));
                final_col = blend_over(final_col, vec4(haze_rgb, total_haze * (0.62 + 0.38 * haze_dither)));
            }

            // 3C. 统一外边界的断续余烬焦灼警戒线（仅出现在多怪融合后的最外圈，绝无内部交叉线！）
            if (d_boomer > -3.0 && d_boomer <= 0.4) {
                float spark_n = vnoise(p * 0.24 + vec2(u_time * 2.8, -u_time * 2.2));
                // 外层 1px 深焦黑描边 + 内侧断续炽热余烬像素段
                if (d_boomer > -0.8) {
                    float dark_seg = step(0.24, spark_n + critical * 0.25);
                    if (dark_seg > 0.5) {
                        final_col = blend_over(final_col, vec4(0.11, 0.03, 0.02, 0.68));
                    }
                } else {
                    float ember_thresh = mix(0.32, 0.14, critical);
                    float ember_seg = step(ember_thresh, spark_n);
                    if (ember_seg > 0.5) {
                        vec3 ember_lo = vec3(0.92, 0.28, 0.10);
                        vec3 ember_mid = vec3(1.00, 0.56, 0.16);
                        vec3 ember_hot = vec3(1.00, 0.90, 0.48);
                        float hot_mix = clamp(critical * 0.72 + step(0.72, spark_n) * 0.35 + fast_flicker * critical * 0.35, 0.0, 1.0);
                        vec3 rim_rgb = mix(mix(ember_lo, ember_mid, max_fuse), ember_hot, hot_mix);
                        float rim_a = mix(0.56, 0.90, max_fuse) * (0.78 + 0.22 * fast_flicker);
                        final_col = blend_over(final_col, vec4(rim_rgb, rim_a));
                    }
                }
            }

            // 3D. 自爆怪脚下的熔融漏油核心辉光（清晰锁定每一只即将殉爆的怪体本身）
            if (core_heat > 0.05) {
                float core_d = step(dither * 0.78, core_heat * 1.15);
                vec3 core_rgb = mix(
                    vec3(0.98, 0.36, 0.10),
                    vec3(1.00, 0.92, 0.54),
                    smoothstep(0.35, 0.85, core_heat + critical * 0.25));
                float core_a = clamp(core_heat * 0.62, 0.0, 0.68) * (0.70 + 0.30 * core_d);
                final_col = blend_over(final_col, vec4(core_rgb, core_a));
            }
        }
    }

    if (final_col.a <= 0.005) {
        discard;
    }
    COLOR = final_col;
}
