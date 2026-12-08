using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.UI;

public enum MechButtonTone
{
    Neutral,
    Ember,
    Ion,
    Fusion,
    Danger
}

public enum LedState
{
    Off,
    Ember,
    Ion,
    Mint,
    Gold,
    Crimson,
    Lime
}

/// <summary>
/// Loads & caches the 2x High-bit Pixel Art UI sprites from Assets/Sprites/UI/
/// (with direct Image.LoadFromFile fallback before Godot .import generation) and
/// provides 9-Slice StyleBoxTexture builders & ShaderMaterials.
/// </summary>
public sealed class UiAtlas
{
    private readonly Dictionary<string, Texture2D> _textures = new(StringComparer.OrdinalIgnoreCase);
    private Shader? _energyFlowShader;
    private Shader? _armorSheenShader;

    public void LoadAll()
    {
        _textures.Clear();
        _energyFlowShader = LoadShaderOptional("res://Assets/Shaders/ui_energy_flow.gdshader");
        _armorSheenShader = LoadShaderOptional("res://Assets/Shaders/ui_armor_sheen.gdshader");

        string[] keys =
        {
            // 9-slice armor panels
            "panel_armor_main", "panel_armor_sub", "panel_armor_alert",
            "panel_slot_active", "panel_slot_tractor", "panel_slot_empty",
            "panel_slot_fusion", "panel_slot_drop_target",
            "panel_supply_bay", "panel_inspector",
            // 9-slice mechanical buttons
            "btn_mech_normal", "btn_mech_hover", "btn_mech_pressed", "btn_mech_disabled",
            "btn_ember_normal", "btn_ember_hover", "btn_ember_pressed",
            "btn_ion_normal", "btn_ion_hover", "btn_ion_pressed",
            "btn_fusion_normal", "btn_fusion_hover", "btn_fusion_pressed",
            "btn_danger_normal", "btn_danger_hover", "btn_danger_pressed",
            // Signature hardware
            "coupler_hitch_active", "coupler_hitch_empty", "coupler_hitch_aura",
            "energy_bar_frame", "hazard_strip_tile",
            // Status LEDs
            "led_off", "led_ember", "led_ion", "led_mint", "led_gold", "led_crimson", "led_lime",
            // Pixel icons (zero emojis)
            "icon_scrap", "icon_convoy", "icon_reroll", "icon_fusion",
            "icon_launch", "icon_dismantle", "icon_shield", "icon_nitro",
            "icon_wave", "icon_skull", "icon_lock", "icon_arrow_l", "icon_arrow_r",
            "icon_role_gun", "icon_role_saw", "icon_role_gen", "icon_role_sup",
            "icon_pip_filled", "icon_pip_empty",
            "emblem_ember_convoy"
        };

        for (int i = 0; i < keys.Length; i++)
        {
            var tex = LoadTextureOptional($"res://Assets/Sprites/UI/{keys[i]}.png");
            if (tex != null) _textures[keys[i]] = tex;
        }
    }

    public Texture2D? Get(string key) => _textures.TryGetValue(key, out var tex) ? tex : null;

    public Texture2D? GetLed(LedState state) => state switch
    {
        LedState.Ember => Get("led_ember"),
        LedState.Ion => Get("led_ion"),
        LedState.Mint => Get("led_mint"),
        LedState.Gold => Get("led_gold"),
        LedState.Crimson => Get("led_crimson"),
        LedState.Lime => Get("led_lime"),
        _ => Get("led_off")
    };

    public Texture2D? GetRoleIcon(CarriageType type, bool isMainTractor = false)
    {
        if (isMainTractor) return Get("icon_convoy");
        return type switch
        {
            CarriageType.Gun => Get("icon_role_gun"),
            CarriageType.Saw => Get("icon_role_saw"),
            CarriageType.Gen => Get("icon_role_gen"),
            CarriageType.Sup => Get("icon_role_sup"),
            _ => Get("icon_convoy")
        };
    }

    public StyleBox MakeNineSlice(
        string textureKey,
        float margin,
        float padL,
        float padT,
        float padR,
        float padB,
        Color? modulate = null)
    {
        var tex = Get(textureKey);
        if (tex == null)
        {
            return new StyleBoxFlat
            {
                BgColor = WastelandTheme.ArmorBase,
                BorderColor = WastelandTheme.ArmorTrim,
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                ContentMarginLeft = padL,
                ContentMarginTop = padT,
                ContentMarginRight = padR,
                ContentMarginBottom = padB
            };
        }

        return new StyleBoxTexture
        {
            Texture = tex,
            TextureMarginLeft = margin,
            TextureMarginTop = margin,
            TextureMarginRight = margin,
            TextureMarginBottom = margin,
            ContentMarginLeft = padL,
            ContentMarginTop = padT,
            ContentMarginRight = padR,
            ContentMarginBottom = padB,
            AxisStretchHorizontal = StyleBoxTexture.AxisStretchMode.Stretch,
            AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Stretch,
            ModulateColor = modulate ?? Colors.White
        };
    }

    public StyleBox MakeButtonBox(MechButtonTone tone, string state, float padX, float padY)
    {
        if (state == "disabled")
        {
            return MakeNineSlice("btn_mech_disabled", 16f, padX, padY, padX, padY);
        }

        string prefix = tone switch
        {
            MechButtonTone.Ember => "btn_ember",
            MechButtonTone.Ion => "btn_ion",
            MechButtonTone.Fusion => "btn_fusion",
            MechButtonTone.Danger => "btn_danger",
            _ => "btn_mech"
        };

        float margin = tone == MechButtonTone.Ember ? 20f : 16f;
        float yShift = state == "pressed" ? 2f : 0f;
        return MakeNineSlice($"{prefix}_{state}", margin, padX, padY + yShift, padX, Mathf.Max(2f, padY - yShift));
    }

    public TextureRect CreateIcon(string key, float sizePx, Color? modulate = null)
    {
        return new TextureRect
        {
            Texture = Get(key),
            CustomMinimumSize = new Vector2(sizePx, sizePx),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Modulate = modulate ?? Colors.White,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    public ShaderMaterial? CreateEnergyFlowMaterial(Color core, Color highlight, float speed = 1.6f)
    {
        if (_energyFlowShader == null) return null;
        var mat = new ShaderMaterial { Shader = _energyFlowShader };
        mat.SetShaderParameter("core_color", core);
        mat.SetShaderParameter("highlight_color", highlight);
        mat.SetShaderParameter("speed", speed);
        return mat;
    }

    public ShaderMaterial? CreateArmorSheenMaterial(Color sheen, float speed = 0.55f, float interval = 3.2f)
    {
        if (_armorSheenShader == null) return null;
        var mat = new ShaderMaterial { Shader = _armorSheenShader };
        mat.SetShaderParameter("sheen_color", sheen);
        mat.SetShaderParameter("speed", speed);
        mat.SetShaderParameter("interval", interval);
        return mat;
    }

    private static Texture2D? LoadTextureOptional(string resPath)
    {
        if (ResourceLoader.Exists(resPath))
        {
            var res = ResourceLoader.Load<Texture2D>(resPath);
            if (res != null) return res;
        }

        string abs = ProjectSettings.GlobalizePath(resPath);
        if (!File.Exists(abs)) return null;
        var img = Image.LoadFromFile(abs);
        return img != null ? ImageTexture.CreateFromImage(img) : null;
    }

    private static Shader? LoadShaderOptional(string resPath)
    {
        if (ResourceLoader.Exists(resPath))
        {
            var res = ResourceLoader.Load<Shader>(resPath);
            if (res != null) return res;
        }

        string abs = ProjectSettings.GlobalizePath(resPath);
        if (!File.Exists(abs)) return null;
        return new Shader { Code = File.ReadAllText(abs) };
    }
}
