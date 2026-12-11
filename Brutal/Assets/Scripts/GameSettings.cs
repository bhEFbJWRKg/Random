// Graphics settings: F2 opens them (the game pauses). Five presets (MAX LOW, Low, Medium, High, Ultra) or set each thing
// yourself; every change shows straight away and is saved (PlayerPrefs). Nothing saved yet: it starts on High, 60 fps.
//
// What they change:
//  - View distance: how far the ground is made (and the haze that hides its edge moves out with it)
//  - Detail distance: how far out trees, rocks and bushes are built
//  - Shadows: how far the sun's shadows reach, how sharp (shadow map size, cascades) and how soft their edges are
//  - Object shadows: trees, rocks and buildings casting them;  Ground shadows: hills casting them on the land
//  - Ambient occlusion: darker in the gaps and corners (the renderer's SSAO)
//  - Anti-aliasing: none, FXAA, SMAA, or MSAA 4x with SMAA on top
//  - Render scale: draw fewer pixels and stretch them (much cheaper on a laptop's graphics)
//  - Post effects: the filmic colour (ACES), a little bloom, warmth, cool shadows and warm highlights, and vignette
//  - Grass: how thick the tall grass is and how far it's drawn (new ground only, the ground already made keeps its own)
//  - Far horizon: low-detail land past the real ground, out to 250 or 400 m (VoxelHorizon)
//  - Mist and sun rays: low mist in the valleys and over the water (thickest at dawn and dusk), and shafts of
//    sunlight through the trees (needs shadows)
//  - Depth of field: the far distance a touch soft
//  - Anti-aliasing also has TAA (temporal, with sharpening): the smoothest, and it calms the shimmer of grass and
//    far cubes
//  - Frame limit: VSync, 30, 60, 120 or none
// And two that aren't part of the presets (they're taste, not speed):
//  - Time of day: morning, day, golden hour, dusk, night (stars and the moon), or a cycle through them all
//  - Colour: Natural, Warm, Vivid or Moody (the post effects' grading; needs post effects on)
// The sun, sky and fill colours for each time of day are in Times below: change them there.
// MAX LOW: every setting at its very lowest, and on top of that the shaders' extra touches are off (the sky's clouds,
// the cubes' own shades and edges, the cool shade and the sun-warmed haze: _HL_Plain), and the picture is kept in
// plain colour range (no HDR), for the weakest computers.
//
// The render pipeline asset is copied when the game starts and the copy is what changes, so the project's own
// PC_RPAsset is never touched (in the editor, changes to the real one would be saved into it). The ambient occlusion
// switch is on the renderer, which is shared: it's put back how it was when the game stops.
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class GameSettings : MonoBehaviour
{
    public static GameSettings Instance { get; private set; }
    public static bool IsOpen => Instance != null && Instance.open;

    // ---------------------------------------------------------------- the settings
    enum S { View, Detail, Horizon, Shadows, ObjectShadows, GroundShadows, AO, AA, Scale, Post, Grass, Atmosphere, DOF, Time, Colour, FrameLimit, Count }
    static readonly string[] Names =
    {
        "View distance", "Detail distance", "Far horizon", "Shadows", "Object shadows", "Ground shadows", "Ambient occlusion",
        "Anti-aliasing", "Render scale", "Post effects", "Grass", "Mist and sun rays", "Depth of field",
        "Time of day", "Colour", "Frame limit",
    };
    static readonly string[] Help =
    {
        "How far the real land goes. The biggest cost on the processor.",
        "Trees and rocks reach as far as you can see; this is how far they're the real, breakable ones.",
        "Low-detail hills and lakes past the real land, so the world rolls on into the haze.",
        "How far the sun's shadows reach and how sharp they are. The biggest cost on the graphics card.",
        "Trees, rocks and buildings casting shadows.",
        "Hills casting shadows on the land.",
        "Darker in the gaps between cubes and in corners.",
        "Smooths jagged edges. TAA is the smoothest and calms shimmering grass; MSAA is the crispest.",
        "Draws fewer pixels and stretches them. Lower it first if the graphics card struggles.",
        "Filmic colour, a little glow round bright things, and darker corners.",
        "The tall grass and flowers: how thick, and how far (new ground only).",
        "Mist low in the valleys and over water (dawn and dusk most), and shafts of sunlight (needs shadows).",
        "The far distance goes a touch soft, like a camera.",
        "Not part of the presets. The cycle runs a whole day in about 20 minutes.",
        "The colour grading (needs post effects). Not part of the presets.",
        "60 is the default: uncapped (or VSync on a fast screen) runs your graphics card flat out. Not part of the presets.",
    };
    static readonly string[][] Labels =
    {
        new[] { "48 m", "64 m", "80 m", "96 m", "112 m", "128 m" },
        new[] { "32 m", "48 m", "64 m", "80 m", "96 m", "112 m" },
        new[] { "Off", "250 m", "400 m" },
        new[] { "Off", "Low", "Medium", "High", "Ultra" },
        new[] { "Off", "On" },
        new[] { "Off", "On" },
        new[] { "Off", "On" },
        new[] { "Off", "FXAA", "SMAA", "MSAA 4x + SMAA", "TAA + sharpen" },
        new[] { "50%", "67%", "75%", "85%", "100%" },
        new[] { "Off", "On" },
        new[] { "Off", "Sparse", "Normal", "Dense" },
        new[] { "Off", "Mist", "Mist + sun rays" },
        new[] { "Off", "On" },
        new[] { "Morning", "Day", "Golden hour", "Dusk", "Night", "Day and night cycle" },
        new[] { "Natural", "Warm", "Vivid", "Moody" },
        new[] { "VSync", "30", "60", "120", "Unlimited" },
    };
    static readonly string[] PresetNames = { "MAX LOW", "Low", "Medium", "High", "Ultra" };
    // each preset: view, detail, horizon, shadows, object shadows, ground shadows, AO, AA, scale, post, grass, mist and
    // rays, depth of field (not the time of day, the colour or the frame limit)
    static readonly int[][] Presets =
    {
        new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },   // MAX LOW: everything at its lowest (48 m, 50% scale, no grass), plain shaders
        new[] { 1, 1, 0, 0, 0, 0, 0, 0, 3, 0, 1, 0, 0 },   // Low: 64 m, no shadows, 85% scale, no post effects, sparse grass
        new[] { 2, 2, 1, 2, 1, 0, 0, 1, 4, 1, 2, 1, 0 },   // Medium: a 250 m horizon, mist
        new[] { 3, 3, 1, 3, 1, 1, 1, 4, 4, 1, 2, 2, 0 },   // High: 96 m and a 250 m horizon, sun rays, TAA (where it starts)
        new[] { 5, 4, 2, 4, 1, 1, 1, 4, 4, 1, 3, 2, 1 },   // Ultra: 128 m and a 400 m horizon, long soft shadows, AO, TAA, dense grass, depth of field
    };
    const int PresetCount = (int)S.Time;   // the settings a preset sets

    // shadow levels: how far (m), cascades, shadow map size, soft edges (0 hard, then low/medium/high)
    static readonly float[] ShadowDist = { 0f, 35f, 55f, 80f, 100f };
    static readonly int[] ShadowCascades = { 1, 2, 2, 2, 3 };   // (each cascade draws every tree and rock again: one fewer on High and Ultra)
    static readonly int[] ShadowRes = { 512, 1024, 2048, 2048, 4096 };
    static readonly int[] ShadowSoft = { 0, 0, 1, 2, 3 };
    static readonly float[] Scales = { 0.5f, 0.67f, 0.75f, 0.85f, 1f };
    static readonly float[] GrassDensity = { 0f, 0.5f, 1f, 1.6f };
    static readonly float[] GrassDistance = { 0f, 25f, 40f, 60f };

    readonly int[] cur = new int[(int)S.Count];
    int preset = 3;   // -1: your own mix

    // ---------------------------------------------------------------- the look: the time of day
    // The day as a list of moments; between two, everything is blended. Each: the hour, the sun's height (degrees; under
    // the horizon at night, when the light is the moon's), the light's colour and strength, the sky fill and ground
    // bounce, the sky overhead, at the horizon (the haze is exactly this) and below it, the glow round the sun, how
    // thick the valley mist is, and how much night it is (stars, moon).
    // 15:00 is the look you set up (the "Day" setting): the sun at 38 degrees, warm, the blue sky.
    struct Moment
    {
        public float hour, elev, intensity, mist, night;
        public Color light, sky, ground, zenith, horizon, below, glow;
        public Moment(float hour, float elev, Color light, float intensity, Color sky, Color ground, Color zenith, Color horizon, Color below, Color glow, float mist, float night)
        { this.hour = hour; this.elev = elev; this.light = light; this.intensity = intensity; this.sky = sky; this.ground = ground; this.zenith = zenith; this.horizon = horizon; this.below = below; this.glow = glow; this.mist = mist; this.night = night; }
    }
    static Color C(float r, float g, float b) => new Color(r, g, b);
    static readonly Color MoonLight = C(0.55f, 0.66f, 0.95f);
    static readonly Moment NightM = new Moment(0f, -30f, MoonLight, 0.3f, C(0.12f, 0.15f, 0.26f), C(0.05f, 0.05f, 0.07f), C(0.012f, 0.02f, 0.055f), C(0.05f, 0.075f, 0.14f), C(0.03f, 0.04f, 0.07f), C(0.75f, 0.8f, 1f), 0.55f, 1f);
    static readonly Moment[] Times =
    {
        NightM,
        new Moment(5.0f, -14f, MoonLight, 0.3f, C(0.12f, 0.15f, 0.26f), C(0.05f, 0.05f, 0.07f), C(0.012f, 0.02f, 0.055f), C(0.05f, 0.075f, 0.14f), C(0.03f, 0.04f, 0.07f), C(0.75f, 0.8f, 1f), 0.75f, 1f),
        new Moment(5.8f, -4f, C(1f, 0.6f, 0.4f), 0.05f, C(0.22f, 0.24f, 0.36f), C(0.08f, 0.07f, 0.08f), C(0.06f, 0.09f, 0.22f), C(0.42f, 0.32f, 0.36f), C(0.2f, 0.2f, 0.26f), C(1f, 0.55f, 0.35f), 1f, 0.5f),
        new Moment(6.6f, 4f, C(1f, 0.66f, 0.45f), 0.7f, C(0.40f, 0.44f, 0.60f), C(0.20f, 0.17f, 0.15f), C(0.16f, 0.28f, 0.58f), C(0.92f, 0.66f, 0.52f), C(0.5f, 0.5f, 0.55f), C(1f, 0.62f, 0.38f), 1f, 0f),
        new Moment(8.0f, 16f, C(1f, 0.86f, 0.70f), 1.0f, C(0.48f, 0.55f, 0.74f), C(0.28f, 0.24f, 0.19f), C(0.22f, 0.42f, 0.80f), C(0.74f, 0.78f, 0.86f), C(0.5f, 0.57f, 0.66f), C(1f, 0.82f, 0.6f), 0.7f, 0f),
        new Moment(12f, 62f, C(1f, 0.97f, 0.92f), 1.25f, C(0.52f, 0.62f, 0.82f), C(0.31f, 0.27f, 0.21f), C(0.20f, 0.44f, 0.88f), C(0.56f, 0.72f, 0.92f), C(0.48f, 0.57f, 0.68f), C(1f, 0.9f, 0.75f), 0f, 0f),
        new Moment(15f, 38f, C(1f, 0.93f, 0.82f), 1.15f, C(0.50f, 0.60f, 0.80f), C(0.30f, 0.26f, 0.20f), C(0.22f, 0.45f, 0.86f), C(0.58f, 0.72f, 0.90f), C(0.48f, 0.57f, 0.68f), C(1f, 0.86f, 0.62f), 0f, 0f),
        new Moment(17.5f, 11f, C(1f, 0.72f, 0.44f), 1.1f, C(0.46f, 0.48f, 0.62f), C(0.33f, 0.25f, 0.17f), C(0.22f, 0.36f, 0.70f), C(0.96f, 0.76f, 0.56f), C(0.55f, 0.5f, 0.5f), C(1f, 0.62f, 0.32f), 0.35f, 0f),
        new Moment(19.0f, 1.5f, C(1f, 0.48f, 0.26f), 0.55f, C(0.30f, 0.28f, 0.42f), C(0.14f, 0.10f, 0.09f), C(0.10f, 0.14f, 0.34f), C(0.88f, 0.48f, 0.34f), C(0.35f, 0.28f, 0.32f), C(1f, 0.45f, 0.22f), 0.9f, 0.1f),
        new Moment(19.8f, -4f, C(1f, 0.4f, 0.3f), 0.05f, C(0.18f, 0.19f, 0.32f), C(0.07f, 0.06f, 0.07f), C(0.05f, 0.07f, 0.19f), C(0.36f, 0.24f, 0.28f), C(0.15f, 0.14f, 0.2f), C(1f, 0.4f, 0.3f), 1f, 0.5f),
        new Moment(20.8f, -16f, MoonLight, 0.3f, C(0.12f, 0.15f, 0.26f), C(0.05f, 0.05f, 0.07f), C(0.012f, 0.02f, 0.055f), C(0.05f, 0.075f, 0.14f), C(0.03f, 0.04f, 0.07f), C(0.75f, 0.8f, 1f), 0.7f, 1f),
        new Moment(24f, -30f, MoonLight, 0.3f, C(0.12f, 0.15f, 0.26f), C(0.05f, 0.05f, 0.07f), C(0.012f, 0.02f, 0.055f), C(0.05f, 0.075f, 0.14f), C(0.03f, 0.04f, 0.07f), C(0.75f, 0.8f, 1f), 0.55f, 1f),
    };
    static readonly float[] SettingHours = { 8f, 15f, 17.5f, 19.05f, 23f };   // Morning, Day, Golden hour, Dusk, Night
    const float CycleMinutes = 20f;            // a whole day and night in the cycle (night goes by three times as fast)
    static readonly Vector3 MoonAngle = new Vector3(38f, 130f, 0f);
    float hour = 15f;
    Color skyFill = C(0.50f, 0.60f, 0.80f), groundFill = C(0.30f, 0.26f, 0.20f);

    static Moment At(float h)
    {
        h = Mathf.Repeat(h, 24f);
        int i = 0;
        while (i < Times.Length - 2 && Times[i + 1].hour <= h) i++;
        Moment a = Times[i], b = Times[i + 1];
        float t = Mathf.InverseLerp(a.hour, b.hour, h);
        t = t * t * (3f - 2f * t);
        return new Moment(h, Mathf.Lerp(a.elev, b.elev, t), Color.Lerp(a.light, b.light, t), Mathf.Lerp(a.intensity, b.intensity, t),
            Color.Lerp(a.sky, b.sky, t), Color.Lerp(a.ground, b.ground, t), Color.Lerp(a.zenith, b.zenith, t), Color.Lerp(a.horizon, b.horizon, t),
            Color.Lerp(a.below, b.below, t), Color.Lerp(a.glow, b.glow, t), Mathf.Lerp(a.mist, b.mist, t), Mathf.Lerp(a.night, b.night, t));
    }

    // ---------------------------------------------------------------- starting and stopping
    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
        Load();
        hour = cur[(int)S.Time] < SettingHours.Length ? SettingHours[cur[(int)S.Time]] : 7.5f;
    }

    void Start() { Apply(); }

    void OnDestroy()
    {
        if (Instance != this) return;
        if (open) Time.timeScale = savedScale;
        // the shared renderer's ambient occlusion back how it was, and the project's own pipeline asset back in use
        foreach (var kv in featureWas) if (kv.Key != null) kv.Key.SetActive(kv.Value);
        featureWas.Clear();
        if (rp != null) { QualitySettings.renderPipeline = originalRp; Destroy(rp); rp = null; }
        if (profile != null) Destroy(profile);
        Instance = null;
    }

    // ---------------------------------------------------------------- saving
    const string Key = "gfx3_";   // (changed again: everything starts fresh, on High at 60 fps)
    void Load()
    {
        if (PlayerPrefs.GetInt(Key + "saved", 0) == 0) { SetPreset(3, false); cur[(int)S.FrameLimit] = 2; cur[(int)S.Time] = 1; cur[(int)S.Colour] = 0; return; }   // first time: High, 60 fps, the day
        for (int i = 0; i < cur.Length; i++) cur[i] = Mathf.Clamp(PlayerPrefs.GetInt(Key + i, 0), 0, Labels[i].Length - 1);
        preset = MatchPreset();
    }
    void Save()
    {
        for (int i = 0; i < cur.Length; i++) PlayerPrefs.SetInt(Key + i, cur[i]);
        PlayerPrefs.SetInt(Key + "saved", 1);
        PlayerPrefs.Save();
    }
    int MatchPreset()
    {
        for (int p = 0; p < Presets.Length; p++)
        {
            bool same = true;
            for (int i = 0; i < PresetCount && same; i++) same = cur[i] == Presets[p][i];
            if (same) return p;
        }
        return -1;
    }
    void SetPreset(int p, bool apply = true)
    {
        for (int i = 0; i < PresetCount; i++) cur[i] = Presets[p][i];
        preset = p;
        if (apply) { Apply(); Save(); }
    }
    void Set(S s, int v)
    {
        int i = (int)s;
        cur[i] = (v + Labels[i].Length) % Labels[i].Length;
        preset = MatchPreset();
        if (s == S.Time) hour = cur[i] < SettingHours.Length ? SettingHours[cur[i]] : 7.5f;   // (the cycle starts in the morning)
        Apply(); Save();
    }

    // ---------------------------------------------------------------- putting them into effect
    UniversalRenderPipelineAsset rp;              // our copy of the pipeline asset
    RenderPipelineAsset originalRp;               // what the quality level used before (put back at the end)
    readonly Dictionary<ScriptableRendererFeature, bool> featureWas = new Dictionary<ScriptableRendererFeature, bool>();
    VolumeProfile profile; Volume volume;
    Material skyMat;
    HumanLight humanLight;

    UniversalRenderPipelineAsset Pipeline()
    {
        if (rp != null) return rp;
        var current = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (current == null) return null;
        originalRp = QualitySettings.renderPipeline;
        rp = Instantiate(current);
        rp.name = current.name + " (graphics settings)";
        QualitySettings.renderPipeline = rp;
        return rp;
    }

    static Light Sun()
    {
        var sun = RenderSettings.sun;
        if (sun == null) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
        return sun;
    }

    // switch one of the renderer's features (by its type's name) on or off, remembering how it was
    void Feature(string typeName, bool on)
    {
        if (rp == null) return;
        var field = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
        if (!(field?.GetValue(rp) is ScriptableRendererData[] list)) return;
        foreach (var data in list)
        {
            if (data == null) continue;
            foreach (var f in data.rendererFeatures)
            {
                if (f == null || f.GetType().Name != typeName) continue;
                if (!featureWas.ContainsKey(f)) featureWas[f] = f.isActive;
                f.SetActive(on);
            }
        }
    }

    public void Apply()
    {
        var pipe = Pipeline();
        var cam = Camera.main;
        var sun = Sun();
        int shadows = cur[(int)S.Shadows], aa = cur[(int)S.AA];
        bool post = cur[(int)S.Post] == 1;
        bool maxLow = MatchPreset() == 0;
        Shader.SetGlobalFloat("_HL_Plain", maxLow ? 1f : 0f);   // the shaders' extra touches off
        VoxelTerrain.CornerShading = !maxLow;                     // (the ground's baked corner shading: new ground only)
        atmosphere = shadows > 0 ? cur[(int)S.Atmosphere] : Mathf.Min(cur[(int)S.Atmosphere], 1);   // (the rays are made from the shadows)

        // ---- distance
        int view = 3 + cur[(int)S.View], detail = Mathf.Min(view, 2 + cur[(int)S.Detail]);
        float farRadius = cur[(int)S.Horizon] == 0 ? 0f : cur[(int)S.Horizon] == 1 ? 250f : 400f;
        var world = VoxelTerrain.Main;
        if (world != null)
        {
            world.viewChunks = view;
            world.growChunks = detail;
            // the haze is thick by the edge of what's made: the real ground's, or the far horizon's
            world.hazeDistance = (farRadius > 0f ? farRadius : view * VoxelTerrain.Size) / 1.75f;
            world.grassDistance = GrassDistance[cur[(int)S.Grass]];
        }
        VoxelTerrain.GrassDensity = GrassDensity[cur[(int)S.Grass]];
        VoxelHorizon.Set(farRadius);
        if (cam != null) cam.farClipPlane = Mathf.Max(view * VoxelTerrain.Size, farRadius) * 1.6f + 250f;   // (the Titan peaks stand 600 m tall: seen from far off)

        // ---- shadows, anti-aliasing, render scale (the pipeline asset)
        if (pipe != null)
        {
            pipe.shadowDistance = Mathf.Max(1f, ShadowDist[shadows]);
            pipe.shadowCascadeCount = ShadowCascades[shadows];
            pipe.cascade2Split = 0.25f;
            pipe.cascade3Split = new Vector2(0.1f, 0.3f);
            pipe.cascade4Split = new Vector3(0.067f, 0.2f, 0.467f);   // (most of the detail close to you)
            pipe.mainLightShadowmapResolution = ShadowRes[shadows];
            pipe.shadowDepthBias = 1f; pipe.shadowNormalBias = 1f;   // (cube faces lined up with the light don't shadow themselves)
            pipe.msaaSampleCount = aa == 3 ? 4 : 1;   // (TAA can't run with MSAA)
            pipe.supportsCameraDepthTexture = true;   // (the water reads it: how deep it is, and its soft shores)
            pipe.renderScale = Scales[cur[(int)S.Scale]];
            pipe.supportsHDR = !maxLow;   // (bloom needs the bright parts kept; MAX LOW has no bloom and saves the memory)
            pipe.useSRPBatcher = true;   // (draws everything sharing a material without setting it up per object: far fewer set-ups a frame)
        }
        if (sun != null)
        {
            sun.shadows = shadows == 0 ? LightShadows.None : ShadowSoft[shadows] == 0 ? LightShadows.Hard : LightShadows.Soft;
            sun.shadowStrength = 1f;   // (the sky fill is what lights the shade: the sun itself is fully blocked)
            var sd = sun.GetUniversalAdditionalLightData();
            if (sd != null) sd.softShadowQuality = ShadowSoft[shadows] <= 1 ? SoftShadowQuality.Low : ShadowSoft[shadows] == 2 ? SoftShadowQuality.Medium : SoftShadowQuality.High;
        }
        VoxelWorld.SetShadows(shadows > 0 && cur[(int)S.ObjectShadows] == 1);
        VoxelTerrain.SetGroundShadows(shadows > 0 && cur[(int)S.GroundShadows] == 1);
        Feature("ScreenSpaceAmbientOcclusion", cur[(int)S.AO] == 1);

        // ---- the camera
        if (cam != null)
        {
            var cd = cam.GetUniversalAdditionalCameraData();
            cd.renderShadows = shadows > 0;
            cd.renderPostProcessing = post || aa > 0;   // (FXAA, SMAA and TAA run as part of post-processing)
            cd.antialiasing = aa == 0 ? AntialiasingMode.None : aa == 1 ? AntialiasingMode.FastApproximateAntialiasing
                            : aa == 4 ? AntialiasingMode.TemporalAntiAliasing : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cd.antialiasingQuality = AntialiasingQuality.High;
            if (aa == 4)
            {
                // TAA: smooth, steady edges; its sharpening puts back the crispness the blending takes off
                cd.taaSettings.quality = TemporalAAQuality.High;
                cd.taaSettings.contrastAdaptiveSharpening = 0.55f;
            }
            cd.requiresDepthOption = CameraOverrideOption.On;
            cam.allowMSAA = aa == 3;
        }
        Look(post);

        // ---- frame limit
        int fl = cur[(int)S.FrameLimit];
        QualitySettings.vSyncCount = fl == 0 ? 1 : 0;
        Application.targetFrameRate = fl == 1 ? 30 : fl == 2 ? 60 : fl == 3 ? 120 : -1;
    }

    // the sun (or the moon), the sky and the fills for the time of day, and the post effects
    void Look(bool post)
    {
        Sky();
        // the post effects: our own volume, over the scene's. Off, it holds everything at nothing (rather than switching
        // itself off), so the scene's own Global Volume can't creep back in while FXAA or SMAA keep post-processing running.
        if (volume == null)
        {
            var go = new GameObject("Game Look (post effects)");
            go.transform.SetParent(transform, false);
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 50f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;
            tonemap = profile.Add<Tonemapping>(true);
            colour = profile.Add<ColorAdjustments>(true); colour.colorFilter.value = Color.white; colour.hueShift.value = 0f;
            warmth = profile.Add<WhiteBalance>(true);
            bloom = profile.Add<Bloom>(true); bloom.threshold.value = 1.05f; bloom.scatter.value = 0.65f; bloom.tint.value = Color.white;
            vignette = profile.Add<Vignette>(true); vignette.smoothness.value = 0.45f; vignette.color.value = Color.black;
            toning = profile.Add<SplitToning>(true);   // cool shadows, warm highlights (grey = no change)
            focus = profile.Add<DepthOfField>(true);
        }
        // the colour grading: Natural (the look you set up), Warm, Vivid, Moody
        var g = Grades[cur[(int)S.Colour]];
        tonemap.mode.value = post ? TonemappingMode.ACES : TonemappingMode.None;
        colour.postExposure.value = post ? g.exposure : 0f; colour.contrast.value = post ? g.contrast : 0f; colour.saturation.value = post ? g.saturation : 0f;
        warmth.temperature.value = post ? g.temperature : 0f; warmth.tint.value = post ? g.tint : 0f;
        bloom.intensity.value = post ? g.bloom : 0f;
        vignette.intensity.value = post ? g.vignette : 0f;
        toning.shadows.value = post ? g.shadows : new Color(0.5f, 0.5f, 0.5f);
        toning.highlights.value = post ? g.highlights : new Color(0.5f, 0.5f, 0.5f);
        toning.balance.value = 0f;
        // depth of field: only the far distance, and only a little (the fight up close stays sharp)
        bool dof = post && cur[(int)S.DOF] == 1;
        focus.mode.value = dof ? DepthOfFieldMode.Gaussian : DepthOfFieldMode.Off;
        focus.gaussianStart.value = 70f; focus.gaussianEnd.value = 300f;
        focus.gaussianMaxRadius.value = 0.8f; focus.highQualitySampling.value = true;
    }
    struct Grade
    {
        public float exposure, contrast, saturation, temperature, tint, bloom, vignette; public Color shadows, highlights;
        public Grade(float exposure, float contrast, float saturation, float temperature, float tint, float bloom, float vignette, Color shadows, Color highlights)
        { this.exposure = exposure; this.contrast = contrast; this.saturation = saturation; this.temperature = temperature; this.tint = tint; this.bloom = bloom; this.vignette = vignette; this.shadows = shadows; this.highlights = highlights; }
    }
    static readonly Grade[] Grades =
    {
        new Grade(0.12f, 12f, 6f, 6f, 0f, 0.3f, 0.22f, C(0.45f, 0.5f, 0.6f), C(0.57f, 0.52f, 0.45f)),        // Natural: rich, not neon
        new Grade(0.16f, 10f, 10f, 20f, 3f, 0.4f, 0.22f, C(0.5f, 0.47f, 0.52f), C(0.62f, 0.52f, 0.4f)),      // Warm: a summer afternoon
        new Grade(0.14f, 20f, 24f, 4f, 0f, 0.32f, 0.18f, C(0.44f, 0.5f, 0.62f), C(0.56f, 0.53f, 0.46f)),     // Vivid: punchy colour
        new Grade(-0.05f, 24f, -22f, -10f, -3f, 0.25f, 0.36f, C(0.38f, 0.48f, 0.6f), C(0.55f, 0.53f, 0.5f)), // Moody: cold, low colour, dark corners
    };

    // the time of day put on everything: the light, the fills, the sky, the haze, the mist and sun rays, the night sky
    int atmosphere;
    void Sky()
    {
        var m = At(hour);
        var sun = Sun();
        float yaw = -50f + (hour - 15f) * 15f;   // (the sun goes round: east in the morning, west in the evening)
        Vector3 sunDir = Quaternion.Euler(Mathf.Max(m.elev, -10f), yaw, 0f) * Vector3.back;
        bool moonLit = m.elev < -3.5f;            // (the light switches to the moon's when it's at its dimmest)
        if (sun != null)
        {
            sun.transform.rotation = moonLit ? Quaternion.Euler(MoonAngle) : Quaternion.Euler(Mathf.Max(m.elev, 2f), yaw, 0f);
            sun.color = m.light; sun.intensity = m.intensity;
        }
        skyFill = m.sky; groundFill = m.ground;
        if (humanLight == null) humanLight = FindAnyObjectByType<HumanLight>();
        if (humanLight != null) { humanLight.sky = skyFill; humanLight.ground = groundFill; }
        var world = VoxelTerrain.Main;
        if (world != null) world.haze = m.horizon;

        Shader.SetGlobalVector("_HL_SunDir", new Vector4(sunDir.x, sunDir.y, sunDir.z, 1f));
        Vector3 moonDir = Quaternion.Euler(MoonAngle) * Vector3.back;
        Shader.SetGlobalVector("_HL_Moon", new Vector4(moonDir.x, moonDir.y, moonDir.z, m.night));
        Shader.SetGlobalFloat("_HL_Night", m.night);
        // the mist (thickest at dawn and dusk, a little at night) lies up to 3 m up, over the water and the low ground;
        // the rays are strongest with the sun low
        Shader.SetGlobalVector("_HL_Mist", new Vector4(atmosphere > 0 ? m.mist : 0f, 3f, 0f, 0f));
        float low = 1f - Mathf.Clamp01((m.elev - 8f) / 50f);
        Shader.SetGlobalVector("_HL_Rays", new Vector4(atmosphere > 1 && !moonLit ? Mathf.Lerp(0.55f, 1.1f, low) : 0f, 50f, 6f, 0f));   // (6 looks along the way: the anti-aliasing smooths the grain)

        if (skyMat == null)
        {
            var sh = Shader.Find("Human/Sky");
            if (sh != null) skyMat = new Material(sh) { name = "Sky" };
            else Debug.LogWarning("Human/Sky shader not found: put HumanSky.shader in Assets/Resources/Shaders");
        }
        if (skyMat != null)
        {
            Shader.SetGlobalColor("_HL_SkyTop", m.zenith); Shader.SetGlobalColor("_HL_SkyHor", m.horizon);   // (the world's haze matches the sky)
            skyMat.SetColor("_Zenith", m.zenith); skyMat.SetColor("_Horizon", m.horizon); skyMat.SetColor("_Below", m.below); skyMat.SetColor("_SunCol", m.glow);
            if (RenderSettings.skybox != skyMat) RenderSettings.skybox = skyMat;
            var cam = Camera.main;
            if (cam != null) cam.clearFlags = CameraClearFlags.Skybox;
        }
    }
    Tonemapping tonemap; ColorAdjustments colour; WhiteBalance warmth; Bloom bloom; Vignette vignette; SplitToning toning; DepthOfField focus;

    // ---------------------------------------------------------------- the menu
    bool open; float savedScale = 1f; bool savedLocked;
    void Update()
    {
        var k = Keyboard.current;
        if (k == null) return;
        if (!open && k.f2Key.wasPressedThisFrame && !HumanPowers.MenuOpen) Open(true);
        else if (open && (k.f2Key.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame)) Open(false);
        if (open) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        // the day and night cycle: the clock runs (night three times as fast), and the sky follows it
        if (cur[(int)S.Time] == SettingHours.Length && Time.deltaTime > 0f)
        {
            float rate = 24f / (CycleMinutes * 60f) * (At(hour).night > 0.5f ? 3f : 1f);
            hour = Mathf.Repeat(hour + Time.deltaTime * rate, 24f);
            Sky();
        }
    }

    void LateUpdate()
    {
        // (the light script appears with the first stickman, after this starts)
        if (humanLight == null && (humanLight = FindAnyObjectByType<HumanLight>()) != null) { humanLight.sky = skyFill; humanLight.ground = groundFill; }
    }

    void Open(bool on)
    {
        if (on == open) return;
        open = on;
        if (on)
        {
            savedScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            savedLocked = Cursor.lockState == CursorLockMode.Locked;
            Time.timeScale = 0f;
        }
        else
        {
            Time.timeScale = savedScale;
            Cursor.lockState = savedLocked ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !savedLocked;
            HumanPowers.ClosedFrame = Time.frameCount;   // (so the key doesn't also do something in the game)
        }
    }

    const float H = 900f;   // laid out on a screen 900 tall, then scaled (like the power menus)
    Texture2D white; GUIStyle title, label, value, help, button, small;
    void Styles()
    {
        if (white != null) return;
        white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply();
        title = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        label = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        value = new GUIStyle(GUI.skin.label) { fontSize = 17, alignment = TextAnchor.MiddleCenter };
        help = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft, wordWrap = true };
        small = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
        button = new GUIStyle(GUI.skin.button) { fontSize = 16, fontStyle = FontStyle.Bold };
        foreach (var st in new[] { title, label, value, small }) st.normal.textColor = Color.white;
        help.normal.textColor = new Color(0.75f, 0.78f, 0.82f);
    }
    void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, white); GUI.color = Color.white; }

    void OnGUI()
    {
        Styles();
        float s = Screen.height / H, W = Screen.width / s;
        var keep = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        if (!open)
        {
            if (!HumanPowers.MenuOpen) { GUI.color = new Color(1f, 1f, 1f, 0.75f); GUI.Label(new Rect(W - 190, H - 35, 180, 26), "F2  graphics", small); GUI.color = Color.white; }
            GUI.matrix = keep;
            return;
        }
        Fill(new Rect(0, 0, W, H), new Color(0.03f, 0.03f, 0.05f, 0.8f));
        int rows = ((int)S.Count + 1) / 2;   // two columns of settings
        float rh = 54f, colW = Mathf.Min(640f, (W - 60f) / 2f);
        float pw = colW * 2f + 40f, ph = 150f + rows * rh + 46f, x0 = (W - pw) / 2f, y0 = Mathf.Max(10f, (H - ph) / 2f);
        Fill(new Rect(x0, y0, pw, ph), new Color(0.07f, 0.08f, 0.1f, 0.96f));
        GUI.Label(new Rect(x0, y0 + 14, pw, 40), "GRAPHICS", title);

        // the presets
        int np = PresetNames.Length;
        float bw = 142f, gap = 10f, bx = x0 + (pw - (np * bw + (np - 1) * gap)) / 2f, by = y0 + 66;
        for (int p = 0; p < np; p++)
        {
            Rect r = new Rect(bx + p * (bw + gap), by, bw, 38);
            if (preset == p) Fill(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), new Color(1f, 0.78f, 0.3f));
            if (GUI.Button(r, PresetNames[p], button)) SetPreset(p);
        }
        GUI.Label(new Rect(x0, by + 42, pw, 22), preset < 0 ? "Your own mix" : preset == 0 ? "Preset: MAX LOW (everything at its lowest, plain shaders: no clouds or extra shading)" : "Preset: " + PresetNames[preset], small);

        // one row each: name, < value >, what it does
        float ry = by + 74;
        for (int i = 0; i < (int)S.Count; i++)
        {
            float cx = x0 + 20f + (i / rows) * colW, y = ry + (i % rows) * rh;
            if (i % 2 == 0) Fill(new Rect(cx, y, colW - 10f, rh - 4), new Color(1f, 1f, 1f, 0.035f));
            if (i == PresetCount) Fill(new Rect(cx, y - 3, colW - 10f, 2), new Color(1f, 0.78f, 0.3f, 0.5f));   // (the line under the presets' settings)
            GUI.Label(new Rect(cx + 12, y + 2, 260, 26), Names[i], label);
            GUI.Label(new Rect(cx + 12, y + 26, colW - 300f, 26), Help[i], help);
            float vx = cx + colW - 296f;
            if (GUI.Button(new Rect(vx, y + 9, 36, 32), "<", button)) Set((S)i, cur[i] - 1);
            GUI.Label(new Rect(vx + 38, y + 9, 200, 32), Labels[i][cur[i]], value);
            if (GUI.Button(new Rect(vx + 240, y + 9, 36, 32), ">", button)) Set((S)i, cur[i] + 1);
        }
        GUI.Label(new Rect(x0, y0 + ph - 38, pw, 26), "F2 or Esc: back to the game.   Changes are saved.", small);
        GUI.matrix = keep;
    }
}
