using System.Collections.Generic;
using UnityEngine;

// Added automatically by StickmanController. You can also add it yourself to change the settings.
//
// His body in three layers, generated from your sprites when the game starts (your files are never touched):
//   skin   - his normal dark colour, the surface you see
//   muscle - dark red meat under the skin (inside the head: brain)
//   bone   - a line down the middle of each limb, a skull ring in the head, a spine and ribs in the torso
// Every pixel has its own health. Damage eats through the layers where he's hit: a scrape marks the skin,
// a deep wound opens it to the red muscle and bleeds, crushing goes through to the bone, destroyed flesh leaves a hole.
// Blood then trickles down from open wounds following gravity, and coats the skin around them (never all of him).
public class StickmanBlood : MonoBehaviour
{
    [Header("Skin tone")]
    [Tooltip("Give him a random real human skin tone every time he spawns. Works best with the white sprites: their light and shade is kept, only the colour changes")]
    [SerializeField] private bool randomSkinTone = true;
    [Tooltip("Which part of the human range to pick from. 0 = the palest skin, 1 = the darkest. Leave at 0 to 1 for anyone (every shade in between is possible)")]
    [SerializeField] private Vector2 toneRange = new Vector2(0f, 1f);

    // The tone he was given (white if random skin tone is off)
    public Color SkinTone { get; private set; } = Color.white;
    private Color chosenTone;
    private bool hasChosenTone;

    [Header("Blood on the skin")]
    [SerializeField] private Color freshBlood = new Color(0.42f, 0.02f, 0.04f);
    [Tooltip("A few pixels of fresh blood catch the light")]
    [SerializeField] private Color wetBlood = new Color(0.62f, 0.07f, 0.08f);
    [SerializeField] private Color driedBlood = new Color(0.17f, 0.05f, 0.04f);
    [Tooltip("Seconds for blood to dry to dark brown")]
    [SerializeField] private float dryTime = 40f;
    [Tooltip("Most of a body part that can be coated in blood, so his silhouette always stays readable")]
    [SerializeField, Range(0f, 1f)] private float maxCoverage = 0.33f;
    [Tooltip("Chance a flying drop of blood sticks to him when it touches him (splatter)")]
    [SerializeField, Range(0f, 1f)] private float splatterChance = 0.22f;
    [Tooltip("Extra coverage allowed for splatter from flying blood, on top of Max Coverage")]
    [SerializeField, Range(0f, 0.5f)] private float splatterCoverage = 0.15f;
    [Tooltip("Hits weaker than this leave no mark at all")]
    [SerializeField] private float minWoundDamage = 5f;

    [Header("Tissue")]
    // (what the skin, fat, muscles, bones and organs look like inside is drawn by Anatomy, at the detail set above)
    [Tooltip("A splinter of bone pushed out through the skin")]
    [SerializeField] private Color boneColor = new Color(0.86f, 0.83f, 0.73f);
    [Tooltip("Skin that's been scraped but not opened")]
    [SerializeField] private Color scrape = new Color(0.24f, 0.07f, 0.07f);
    [Tooltip("The torn edge of the skin around a wound (the pale layer of fat and dermis you see in a real cut)")]
    [SerializeField] private Color tornEdge = new Color(0.78f, 0.56f, 0.46f);
    [Tooltip("Bone marrow at a cut bone")]
    [SerializeField] private Color marrow = new Color(0.45f, 0.08f, 0.1f);
    [Tooltip("How tough each layer is. Higher = takes more damage to get through")]
    [SerializeField] private Vector3 skinMuscleBoneToughness = new Vector3(1f, 1.6f, 5f);
    [Tooltip("Wound size per point of damage, in pixels")]
    [SerializeField] private float woundSize = 0.06f;
    [Tooltip("How easily skin and flesh tear open (bone isn't affected). 1 = tough as before, 3 = like real skin against a hard surface, higher = paper")]
    [SerializeField, Range(0.5f, 6f)] private float tearing = 3f;

    [Header("Body shading")]
    [Tooltip("A slightly lighter middle on every part, fading out where parts join so the body reads as one piece. 0 = off")]
    [SerializeField, Range(0f, 1f)] private float bodyShading = 0.7f;
    [Tooltip("Faint unevenness in the skin colour: soft blotches and a fine grain, so big areas of skin aren't perfectly smooth. 0 = smooth")]
    [SerializeField, Range(0f, 2f)] private float skinTexture = 1f;

    [Header("Depth (looks 3D)")]
    [Tooltip("Soft, matte light on his round limbs, coming from one place in the world: his top side is always lit and his underside in shade, however he turns or tumbles. Needs StickmanLit.shader in the project. 0 = flat")]
    [SerializeField, Range(0f, 1.5f)] private float roundness = 1f;
    [Tooltip("Where the light comes from, in degrees: 0 = straight above, negative = from the left")]
    [SerializeField, Range(-90f, 90f)] private float lightAngle = -35f;
    [Tooltip("The colour his shaded side turns (warm and a little purple, like real skin in shade)")]
    [SerializeField] private Color shadeTint = new Color(0.64f, 0.52f, 0.64f);
    [Tooltip("The colour his lit side turns")]
    [SerializeField] private Color lightTint = new Color(1.12f, 1.08f, 0.98f);
    [Tooltip("His head, front arm and front leg throw a soft shadow onto the parts behind them")]
    [SerializeField, Range(0f, 1f)] private float castShadows = 0.55f;
    [Tooltip("His body shades the far arm and leg where they go behind it, so they fade into him instead of looking stuck on")]
    [SerializeField, Range(0f, 1f)] private float bodyOcclusion = 0.7f;
    [Tooltip("The far arm and leg are a little darker and softer, like they're further away (instead of a flat darker colour)")]
    [SerializeField, Range(0f, 1f)] private float farLimbs = 1f;
    [Tooltip("Light glowing red through the skin where the lit side turns into the shaded side, like real skin")]
    [SerializeField, Range(0f, 1f)] private float skinGlow = 1f;
    [Tooltip("Warm light bouncing up off the ground onto his undersides")]
    [SerializeField, Range(0f, 1f)] private float bounceLight = 1f;
    [Tooltip("Where an arm or leg goes into the part above it, its end fades into that part so the joint blends instead of overlapping")]
    [SerializeField, Range(0f, 1f)] private float softJoints = 0.75f;
    [Tooltip("His edges get darker as they turn away from you, so he stands out from the background without an outline")]
    [SerializeField, Range(0f, 1f)] private float edgeShading = 1f;
    [Tooltip("Skin creases on the inside of a bent elbow, knee, hip, shoulder, wrist or ankle: the more it bends, the deeper")]
    [SerializeField, Range(0f, 1f)] private float creases = 1f;
    [Tooltip("Smooths the stair-steps along his edges (and where one part crosses another)")]
    [SerializeField] private bool smoothEdges = true;
    [Tooltip("How far the shadows fall, in pixels of his sprites")]
    [SerializeField, Range(0f, 4f)] private float shadowDistance = 1.5f;
    [Tooltip("The shader for the depth. Found by itself in the editor; for a built game drag StickmanLit.shader in here (or keep it in a Resources folder)")]
    [SerializeField] private Shader litShader;
    private static Material litMaterial;
    private static Material plainMaterial;                       // the ordinary sprite material his body had before the depth
    // For anything that copies the look of his body (gibs, entrails): the ordinary sprite material, never the
    // depth one (that's for his body only, and Unity can mix up a shared depth material's settings between renderers)
    public static Material Unlit(Material m) => m != null && m == litMaterial && plainMaterial != null ? plainMaterial : m;
    private static bool litMissingWarned;

    [Header("Guts")]
    [Tooltip("Exposed intestine pixels in one hit before the guts spill out of the belly")]
    [SerializeField] private int spillAfter = 3;
    [Tooltip("Most times the guts can spill out of one body part")]
    [SerializeField] private int maxSpills = 2;

    [Header("Trickles")]
    [Tooltip("Most blood trickles running at once on his whole body")]
    [SerializeField] private int maxTrickles = 24;
    [Tooltip("Seconds between each pixel a trickle runs")]
    [SerializeField] private float trickleStep = 0.14f;
    [SerializeField] private Vector2Int trickleLength = new Vector2Int(4, 16);

    [Header("Blood loss and rotting")]
    [Tooltip("Skin colour at severe blood loss (he goes grey)")]
    [SerializeField] private Color paleSkin = new Color(0.36f, 0.37f, 0.4f);
    [SerializeField] private Color rotDull = new Color(0.2f, 0.21f, 0.17f);
    [SerializeField] private Color rotOlive = new Color(0.27f, 0.29f, 0.16f);
    [SerializeField] private Color rotBruise = new Color(0.24f, 0.18f, 0.26f);
    [SerializeField] private Color rotBlack = new Color(0.13f, 0.14f, 0.08f);
    [SerializeField] private Color rotMuscle = new Color(0.25f, 0.12f, 0.08f);

    [Header("Healing")]
    [Tooltip("A scab over a wound once it stops bleeding: dark crust, lighter at the healing rim")]
    [SerializeField] private Color scabColor = new Color(0.33f, 0.09f, 0.07f);
    [SerializeField] private Color scabDark = new Color(0.19f, 0.05f, 0.04f);
    [Tooltip("Seconds for a scab to heal into a scar (it closes in from the edges, deep wounds take longer)")]
    [SerializeField] private float healTime = 240f;
    [Tooltip("Healed skin: lighter and pinker than the skin around it, for good")]
    [SerializeField] private Color scarTint = new Color(0.9f, 0.66f, 0.64f);
    [Tooltip("A bruise as it develops: red-purple, then blue-purple, then it fades through green and yellow")]
    [SerializeField] private Color bruiseColor = new Color(0.36f, 0.14f, 0.3f);

    [Header("After death (see Decomposition Time on the StickmanController)")]
    [Tooltip("Livor mortis: blood settles into the lowest side of the body and stains it purple-red (except where he presses on the ground)")]
    [SerializeField] private Color livorColor = new Color(0.42f, 0.14f, 0.28f);
    [Tooltip("Decomposition fluid that leaks out (purge from the mouth and nose, then seepage that stains the ground)")]
    [SerializeField] private Color purgeColor = new Color(0.3f, 0.1f, 0.06f);
    [SerializeField] private Color seepColor = new Color(0.17f, 0.11f, 0.05f);
    [Tooltip("Maggots on the body during active decay")]
    [SerializeField] private bool maggots = true;

    public float DropStickChance => splatterChance;

    [Header("Resolution")]
    [Tooltip("How many pixels the body is drawn with, compared to its sprites. 3 = three times sharper (nine times the pixels). " +
             "The bones, muscles and organs are drawn in at that resolution. Higher costs more memory and time when a body changes")]
    [SerializeField, Range(1, 4)] private int detail = 3;
    // The detail the last stickman was built at (gibs, entrails and flies size themselves by it)
    public static int CurrentDetail { get; private set; } = 1;
    public int Detail => S;
    private int S = 1;

    // What each pixel currently shows: its kind (Guts = an organ). Which layer of its tissue stack is showing is in Layer.lvl
    private const byte Gone = 0, Skin = 1, Muscle = 2, Bone = 3, Guts = 4, Scab = 5;

    // Guts came out of the belly here (StickmanController spills real entrails)
    public event System.Action<Rigidbody2D, Vector2> GutsSpilled;

    private class Layer
    {
        public SpriteRenderer sr;
        public Rigidbody2D rb;
        public Texture2D tex;
        public Color32[] baseCol, px;
        public byte[] layer, lvl;                                // the kind showing, and which layer of the stack it is
        public Anatomy.Data ana;                                 // the tissue stack under every pixel (shared, read only)
        public readonly Dictionary<int, byte> extra = new Dictionary<int, byte>();   // pixels grown outside the body: which stack they use
        public float[] hp, coat, coatAt, rotSeed, rotPick;
        public int w, h, skinCount, coated;
        public Vector2 pivot;
        public float ppu;
        public bool dirty, wet;
        public float ownRot;                                     // a severed limb rots on its own clock
        public bool marrowAt;                                    // has a cut bone (stump) showing marrow
        public readonly List<Vector2Int> spills = new List<Vector2Int>();
        public int gutsThisHit;
        public Vector2Int lastGuts;
        public readonly List<int> wounds = new List<int>();     // pixels open to muscle or bone: where blood comes from (may hold stale ones)
        public readonly HashSet<int> woundSet = new HashSet<int>();
        public byte[] depth, vein;                               // how deep inside the shape; vein network (for marbling)
        public int boneTotal;                                    // pixels with bone somewhere in their stack
        public float[] scar, scabAt, livor, order, bruise, bruiseAt;
        public float[] channel, abrade;                          // a bullet's dark track into the body; the scraped ring round an entry
        public int pad, bodyW;                                   // spare columns each side (for bloating, bones bending); the body's own width
        public int[] kink;                                       // per row: how far a broken bone's lower part is shifted (null = straight)
        public readonly List<int> added = new List<int>();       // pixels grown outside the body (bone shards)
        public int[] bloatK, frontX;                             // per row: pixels swollen out past the front edge, and where that edge was
        public readonly Dictionary<int, Color32> restore = new Dictionary<int, Color32>();
        public float ownDecay;                                   // a severed limb decomposes on its own clock
        public float decayAt = -1f;                              // decomposition last applied
        public readonly List<int> breathPx = new List<int>();    // the chest's front edge, row by row: pushed out when he breathes in
        public readonly List<Vector3> maggots = new List<Vector3>();   // maggot masses: x, y, how far they spread
        public readonly List<Vector2Int> crawlers = new List<Vector2Int>();   // each maggot, where it is now
        public Color32[] disp;
        public float greenDelay;                                 // how long after death the green discolouration reaches this part
        public bool prepared;                                    // ready to decompose
        public bool refresh;                                     // every pixel needs recolouring (done a few layers per frame)
        public int refreshAt;                                    // how far through the recolouring it got (it carries on next frame)
        public int[] src;                                        // crushed: which pixel's tissue each pixel now holds (null = its own)
        public Color32[] undentCol;                              // the picture before any crushing (put back if he's revived)
        public byte[] undentDepth, undentVein;
        public float[] undentSeed, undentPick;
        public byte[] shownA;                                    // which pixels were showing (the shadow is redrawn when that changes)
        public Texture2D ntex;                                   // which way every pixel of the round surface faces
        public SpriteRenderer shsr;                              // the soft shadow this part throws on the parts behind it
        public Texture2D shtex;
        public SpriteMask mask;                                  // where shadows are allowed to land (on him, not on the world)
        public MaterialPropertyBlock mpb;
        public float shBlur, shAlpha;                            // how soft and dark this part's shadow is
        public bool shOffset;                                    // falls away from the light (or straight behind, for the body's shading)
        public bool far;                                         // the far arm or leg
        public HingeJoint2D hinge;                               // its joint to the part above (its end only blends while it's attached)
        public HingeJoint2D childHinge;                          // the joint to the part below it (elbow, knee, wrist, ankle)
        public float ownJointY = -1f, childJointY = -1f, tubeCx, tubeHw;   // in this drawing's pixels
        public bool tube;
    }

    private class Trickle { public Layer l; public int x, y, left, total; public float t, wander; }

    private readonly List<Layer> layers = new List<Layer>();
    private readonly Dictionary<Rigidbody2D, Layer> byBody = new Dictionary<Rigidbody2D, Layer>();
    private readonly List<Trickle> trickles = new List<Trickle>();
    private float rot, pale, dryTimer;
    private bool ready;
    private float decay, breath, healTimer, maggotTimer, fluidTimer;
    private bool breathShown, ruptured, decayStarted;
    public bool Alive { get; set; } = true;                      // only the living heal
    private const int PadPx = 4;                                 // spare columns each side (times the detail)
    private bool hasPelvis;

    private void Start() => Init();

    private void Init()
    {
        if (ready) return;
        ready = true;
        S = Mathf.Clamp(detail, 1, 4);
        CurrentDetail = S;
        HingeJoint2D[] hinges = GetComponentsInChildren<HingeJoint2D>(true);
        hasPelvis = false;
        foreach (Rigidbody2D rb in GetComponentsInChildren<Rigidbody2D>()) if (rb.name.StartsWith("Pelvis")) hasPelvis = true;

        // Read every part's pixels first, so the whole body gets the same skin tone
        var parts = new List<(SpriteRenderer sr, Rigidbody2D rb, Texture2D tex)>();
        foreach (Rigidbody2D rb in GetComponentsInChildren<Rigidbody2D>())
        {
            SpriteRenderer sr = rb.GetComponent<SpriteRenderer>();
            if (sr == null || sr.sprite == null) continue;
            Texture2D tex = ReadSprite(sr);
            if (tex != null) parts.Add((sr, rb, tex));
        }
        if (randomSkinTone || hasChosenTone) ApplySkinTone(parts);

        foreach (var p in parts)
        {
            Layer l = MakeLayer(p.sr, p.rb, hinges, p.tex);
            if (l == null) continue;
            layers.Add(l);
            byBody[p.rb] = l;
        }
        MakeDepth();
    }

    // ================= Skin tone =================
    // Real skin colour, measured the way dermatologists do (CIELAB: lightness, redness, yellowness).
    // Lightness runs continuously from the palest skin to the darkest, the yellowness is richest in the
    // olive, tan and brown middle, and the redness sets the undertone: pink, neutral, golden or olive.
    // Every tone in between is possible, so every stickman gets his own.
    // 'lightest' to 'darkest' (0 to 1) limits the range: 0 is the palest skin, 1 the darkest.
    public static Color RandomSkinTone(float lightest = 0f, float darkest = 1f)
    {
        float t = Random.Range(Mathf.Clamp01(Mathf.Min(lightest, darkest)), Mathf.Clamp01(Mathf.Max(lightest, darkest)));
        float L = 82f - 62f * t + Random.Range(-2f, 2f);                             // 82 = very fair, 20 = deepest brown-black
        float rich = Mathf.Exp(-Mathf.Pow((t - 0.48f) / 0.3f, 2f));                  // the warm middle of the range
        float b = 13f + 11f * rich - 4f * Mathf.Clamp01((t - 0.75f) / 0.25f) + Random.Range(-2.5f, 2.5f);
        float u = Random.value;
        float undertone = u < 0.25f ? 0.15f : u < 0.5f ? -0.12f : u < 0.75f ? 0.05f : 0f;   // pink, olive, golden, neutral
        float a = b * (Random.Range(0.45f, 0.7f) + undertone);
        return LabToRgb(L, a, b);
    }

    private static Color LabToRgb(float L, float a, float b)
    {
        float fy = (L + 16f) / 116f, fx = fy + a / 500f, fz = fy - b / 200f;
        float X = 0.95047f * LabF(fx), Y = LabF(fy), Z = 1.08883f * LabF(fz);
        float r = 3.2406f * X - 1.5372f * Y - 0.4986f * Z;
        float g = -0.9689f * X + 1.8758f * Y + 0.0415f * Z;
        float bl = 0.0557f * X - 0.2040f * Y + 1.0570f * Z;
        return new Color(Gamma(r), Gamma(g), Gamma(bl), 1f);
    }
    private static float LabF(float t) => t * t * t > 0.008856f ? t * t * t : (t - 16f / 116f) / 7.787f;
    private static float Gamma(float c) => Mathf.Clamp01(c <= 0.0031308f ? 12.92f * c : 1.055f * Mathf.Pow(c, 1f / 2.4f) - 0.055f);

    // Pick his skin tone from code instead (a spawner, a character creator). Call it before his first frame.
    public void SetSkinTone(Color tone)
    {
        if (ready) { Debug.LogWarning("StickmanBlood: set the skin tone before he spawns (his body is already made).", this); return; }
        chosenTone = tone;
        hasChosenTone = true;
    }

    private static float Luma(Color c) => c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;

    // Repaints the skin in the chosen tone. The sprites' own light and dark (the back arm and leg are darker,
    // so they read as further away) are kept; strongly coloured pixels (clothes, say) and near-black ones are left alone.
    [Tooltip("How much lighter the far arm and leg are made (they're drawn darker so they read as further away). 0 = as drawn, 1 = same as the near side")]
    [SerializeField, Range(0f, 1f)] private float backLimbsLighter = 0.5f;

    private void ApplySkinTone(List<(SpriteRenderer sr, Rigidbody2D rb, Texture2D tex)> parts)
    {
        SkinTone = hasChosenTone ? chosenTone : RandomSkinTone(toneRange.x, toneRange.y);
        var pixels = new List<Color[]>();
        float brightest = 0.01f;
        foreach (var p in parts)
        {
            Color[] px = p.tex.GetPixels();
            Color tint = p.sr.color;                 // a colour set on the renderer counts as part of his old skin
            for (int i = 0; i < px.Length; i++)
            {
                Color c = px[i] * tint;
                px[i] = c;
                if (c.a >= 0.04f && IsSkin(c)) brightest = Mathf.Max(brightest, Luma(c));
            }
            pixels.Add(px);
        }
        for (int k = 0; k < parts.Count; k++)
        {
            Color[] px = pixels[k];
            for (int i = 0; i < px.Length; i++)
            {
                Color c = px[i];
                if (c.a < 0.04f || !IsSkin(c)) continue;
                float light = Luma(c) / brightest;
                if (light < 0.15f) continue;         // outlines, pupils
                // The far arm and leg are drawn darker so they read as further away; this lifts them back toward the near side
                if (parts[k].sr.name.Contains("_Back")) light = 1f - (1f - light) * (1f - (DepthOn ? 1f : backLimbsLighter));
                Color n = SkinTone * Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(light));
                n.a = c.a;
                px[i] = n;
            }
            parts[k].tex.SetPixels(px);
            parts[k].tex.Apply();
            Color keep = parts[k].sr.color;
            parts[k].sr.color = new Color(1f, 1f, 1f, keep.a);   // the tone is in the pixels now, so the renderer mustn't tint it again
        }
    }

    // Greys, whites and skin-coloured pixels (orange-ish, not too saturated) are skin; anything else is left as it is
    private static bool IsSkin(Color c)
    {
        Color.RGBToHSV(c, out float hue, out float sat, out float val);
        return sat < 0.2f || ((hue < 0.14f || hue > 0.97f) && sat < 0.75f);
    }

    // ================= Building the layers =================
    public static Texture2D ReadSprite(SpriteRenderer sr)
    {
        Sprite s = sr.sprite;
        Rect r = s.rect;
        int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
        if (w <= 0 || h <= 0) return null;

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = s.name + " (layers)" };
        Texture src = s.texture;
        if (src is Texture2D t2 && t2.isReadable)
            tex.SetPixels(t2.GetPixels((int)r.x, (int)r.y, w, h));
        else
        {
            // Not marked Read/Write: copy it through the GPU instead
            RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            Graphics.Blit(src, rt);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(r.x, r.y, w, h), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
        }
        tex.Apply();
        return tex;
    }

    private Layer MakeLayer(SpriteRenderer sr, Rigidbody2D rb, HingeJoint2D[] hinges, Texture2D tex)
    {
        Sprite s = sr.sprite;
        int w0 = tex.width, h0 = tex.height;
        Color32[] low = tex.GetPixels32();
        Destroy(tex);

        // The sprite, S times sharper: a smooth round outline, the colours carried over, spare columns either side
        var lowMask = new bool[w0 * h0];
        for (int i = 0; i < lowMask.Length; i++) lowMask[i] = low[i].a >= 10;
        bool[] hiMask = Anatomy.Upscale(lowMask, w0, h0, S, out int W, out int H);
        int pad = PadPx * S, w = W + 2 * pad, h = H, n = w * h;
        var mask = new bool[n];
        var baseCol = new Color32[n];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!hiMask[y * W + x]) continue;
                int i = y * w + x + pad;
                mask[i] = true;
                int lx = Mathf.Clamp(x / S, 0, w0 - 1), ly = Mathf.Clamp(y / S, 0, h0 - 1);
                Color32 c = low[ly * w0 + lx];
                if (c.a < 10)                                           // the smooth edge reaches past the old one: take the nearest colour
                    for (int r = 1; r <= 2 && c.a < 10; r++)
                        for (int dy = -r; dy <= r && c.a < 10; dy++)
                            for (int dx = -r; dx <= r && c.a < 10; dx++)
                            {
                                int qx = lx + dx, qy = ly + dy;
                                if (qx >= 0 && qy >= 0 && qx < w0 && qy < h0 && low[qy * w0 + qx].a >= 10) c = low[qy * w0 + qx];
                            }
                c.a = 255;
                baseCol[i] = c;
            }

        if (skinTexture > 0f) AddSkinTexture(baseCol, mask, w, h, Random.Range(int.MinValue, int.MaxValue));

        var l = new Layer
        {
            sr = sr, rb = rb, w = w, h = h, pivot = new Vector2(s.pivot.x * S + pad, s.pivot.y * S), ppu = s.pixelsPerUnit * S,
            baseCol = baseCol, layer = new byte[n], lvl = new byte[n], hp = new float[n],
            coat = new float[n], coatAt = new float[n], pad = pad, bodyW = W,
        };
        string part = rb.name;
        bool torso = part.StartsWith("Torso"), pelvis = part.StartsWith("Pelvis"), head = part.StartsWith("Head");

        // What's under every pixel, from the skin in: drawn for this part at this size (shared with every stickman like him)
        l.ana = Anatomy.Build(part.Split('_')[0].Split(' ')[0], w, h, mask, S, hasPelvis);
        l.rotSeed = l.ana.seed; l.rotPick = l.ana.pick;
        l.depth = (byte[])l.ana.depth.Clone();
        l.vein = l.ana.vein;
        for (int i = 0; i < n; i++)
        {
            if (!mask[i]) { l.layer[i] = Gone; continue; }
            l.layer[i] = Skin;
            l.hp[i] = LevelHp(l, i, 0);
            l.skinCount++;
            if (l.ana.FindKind(i, 3) >= 0) l.boneTotal++;
        }
        int maxDepth = 1;
        for (int i = 0; i < n; i++) if (l.depth[i] > maxDepth) maxDepth = l.depth[i];

        // Where this part overlaps its neighbours (round each joint), so the outline isn't drawn across them
        var joints = new List<Vector3>();                   // x, y in this drawing's pixels, radius in pixels
        float selfR = Mathf.Min(W, H) * 0.5f + 2.5f * S;
        float ppu = l.ppu;
        foreach (HingeJoint2D hj in hinges)
        {
            if (hj == null) continue;
            if (hj.attachedRigidbody == rb)                 // his own joint to the part above
                joints.Add(new Vector3(hj.anchor.x * ppu + l.pivot.x, hj.anchor.y * ppu + l.pivot.y, selfR));
            else if (hj.connectedBody == rb)                // a part hanging off this one
            {
                SpriteRenderer csr = hj.GetComponent<SpriteRenderer>();
                float cr = selfR;
                if (byBody.TryGetValue(hj.attachedRigidbody, out Layer cl)) cr = Mathf.Min(cl.bodyW, cl.h) * 0.5f + 2.5f * S;
                else if (csr != null && csr.sprite != null) cr = Mathf.Min(csr.sprite.rect.width, csr.sprite.rect.height) * S * 0.5f + 2.5f * S;
                joints.Add(new Vector3(hj.connectedAnchor.x * ppu + l.pivot.x, hj.connectedAnchor.y * ppu + l.pivot.y, cr));
            }
        }

        // Volume: a thin dark outline, a lit upper edge, a soft roundness across the part, so a flat silhouette reads as a body.
        // Round the joints the outline fades out, so overlapping parts blend into one body
        if (bodyShading > 0f && !DepthOn)
            for (int i = 0; i < n; i++)
            {
                if (!mask[i]) continue;
                int x = i % w, y = i / w, d = l.depth[i];
                Color c = l.baseCol[i];
                float hidden = 0f;
                foreach (Vector3 jt in joints)
                {
                    float dist = Mathf.Sqrt((x + 0.5f - jt.x) * (x + 0.5f - jt.x) + (y + 0.5f - jt.y) * (y + 0.5f - jt.y));
                    hidden = Mathf.Max(hidden, Mathf.InverseLerp(jt.z + 2f * S, jt.z - 1f * S, dist));
                }
                // the edges of a part are a touch darker than its middle, except round a joint, where it carries straight on into the next part
                float round = Mathf.Sqrt(Mathf.Clamp01(d / Mathf.Max(2f, maxDepth * 0.8f)));
                round = Mathf.Lerp(round, 1f, hidden);
                c = c * Mathf.Lerp(1f - 0.08f * bodyShading, 1f, round) + new Color(0.03f, 0.03f, 0.033f) * bodyShading * round;
                c.a = 1f;
                l.baseCol[i] = c;
            }

        l.scar = new float[n]; l.scabAt = new float[n]; l.livor = new float[n]; l.order = new float[n];
        l.bruise = new float[n]; l.bruiseAt = new float[n];
        l.channel = new float[n]; l.abrade = new float[n];
        l.greenDelay = pelvis ? 0f : torso ? 0.015f : part.StartsWith("Thigh") || head ? 0.04f : 0.07f;

        string partBase = part.Split('_')[0].Split(' ')[0];
        foreach (HingeJoint2D hj in hinges)
        {
            if (hj == null) continue;
            if (hj.attachedRigidbody == rb) { l.ownJointY = hj.anchor.y * ppu + l.pivot.y; l.hinge = hj; }
            else if (hj.connectedBody == rb && (partBase == "UpperArm" || partBase == "LowerArm" || partBase == "Thigh" || partBase == "Shin"))
            { l.childJointY = hj.connectedAnchor.y * ppu + l.pivot.y; l.childHinge = hj; }
        }
        l.tube = partBase == "UpperArm" || partBase == "LowerArm" || partBase == "Thigh" || partBase == "Shin";
        l.tubeCx = pad + W * 0.5f; l.tubeHw = Mathf.Max(1f, W * 0.5f);
        l.far = part.Contains("_Back") && !torso && !pelvis && !head;
        l.shownA = new byte[n];
        for (int i = 0; i < n; i++) l.shownA[i] = mask[i] ? (byte)1 : (byte)0;
        l.ntex = BuildNormals(partBase, mask, w, h, pad, W, l.ownJointY);
        l.tex = new Texture2D(l.w, l.h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = s.name + " (layers)" };
        if (torso) FindBreathPixels(l);
        l.px = (Color32[])l.baseCol.Clone();
        l.tex.SetPixels32(l.px);
        l.tex.Apply();
        sr.sprite = Sprite.Create(l.tex, new Rect(0, 0, l.w, l.h), new Vector2(l.pivot.x / l.w, l.pivot.y / l.h), l.ppu, 0, SpriteMeshType.FullRect);
        return l;
    }

    // ================= The tissue stack =================
    // Pixels grown outside the body use one of these little stacks instead: a swollen belly, a splinter of bone
    private const byte ExtraBloat = 0, ExtraShard = 1;
    private static readonly Anatomy.T[][] ExtraStacks =
    {
        new[] { Anatomy.T.Skin, Anatomy.T.Fat, Anatomy.T.Bowel },
        new[] { Anatomy.T.Bone },
    };
    private static readonly Color32[][] ExtraArt =
    {
        new Color32[] { new Color32(255, 255, 255, 255), new Color32(232, 200, 110, 255), new Color32(214, 150, 140, 255) },
        new Color32[] { new Color32(233, 224, 200, 255) },
    };

    private static int Count(Layer l, int i) => l.extra.Count > 0 && l.extra.TryGetValue(i, out byte e) ? ExtraStacks[e].Length : l.ana.cnt[Src(l, i)];
    private static int Src(Layer l, int i) => l.src != null ? l.src[i] : i;
    private static Anatomy.T TisAt(Layer l, int i, int k)
    {
        if (l.extra.Count > 0 && l.extra.TryGetValue(i, out byte e)) return k < ExtraStacks[e].Length ? ExtraStacks[e][k] : Anatomy.T.None;
        return l.ana.Tis(Src(l, i), k);
    }
    private static Color32 ArtAt(Layer l, int i, int k)
    {
        if (l.extra.Count > 0 && l.extra.TryGetValue(i, out byte e)) return ExtraArt[e][Mathf.Min(k, ExtraArt[e].Length - 1)];
        return l.ana.art[Src(l, i) * Anatomy.K + k];
    }
    private static Anatomy.T Cur(Layer l, int i) => l.layer[i] == Gone ? Anatomy.T.None : TisAt(l, i, l.lvl[i]);
    private static byte KindOf(Anatomy.T t) { byte k = Anatomy.Kind(t); return k == 1 ? Skin : k == 2 ? Muscle : k == 3 ? Bone : k == 4 ? Guts : Gone; }
    private static bool IsGut(Anatomy.T t) => t == Anatomy.T.Bowel || t == Anatomy.T.Colon;

    // The first layer at or below 'from' of this kind (Skin, Muscle, Bone, Guts), or -1
    private static int FindLevel(Layer l, int i, byte kind, int from = 0)
    {
        int n = Count(l, i);
        for (int k = Mathf.Max(0, from); k < n; k++) if (KindOf(TisAt(l, i, k)) == kind) return k;
        return -1;
    }
    private static bool HasBone(Layer l, int i) => FindLevel(l, i, Bone) >= 0;
    private static bool HasOrgan(Layer l, int i) => FindLevel(l, i, Guts) >= 0;

    // How much it takes to get through this layer
    private float LevelHp(Layer l, int i, int k)
    {
        Anatomy.T t = TisAt(l, i, k);
        float baseT = Anatomy.Toughness(t);
        byte kind = Anatomy.Kind(t);
        return kind == 1 ? baseT * skinMuscleBoneToughness.x : kind == 3 ? baseT * skinMuscleBoneToughness.z / 5f : baseT * skinMuscleBoneToughness.y / 1.6f;
    }

    // Shows layer k of the stack here (past the end: nothing left)
    private void SetLevel(Layer l, int i, int k)
    {
        if (k < 0 || k >= Count(l, i)) { SetLayer(l, i, Gone); return; }
        l.lvl[i] = (byte)k;
        SetLayer(l, i, KindOf(TisAt(l, i, k)), true);
    }

    // ================= Public =================
    // A wound where he was hit. Returns how many pixels were opened up (0 = a knock that didn't break the skin)
    public int Damage(Rigidbody2D part, Vector2 world, float amount) => Old(DamageRaw(part, world, amount));

    // Pixels opened, counted in the sprite's own pixels (so bleeding, pain and spilling don't depend on the detail)
    private int Old(int px) => px <= 0 ? 0 : Mathf.Max(1, Mathf.RoundToInt(px / (float)(S * S)));

    private int DamageRaw(Rigidbody2D part, Vector2 world, float amount)
    {
        Init();
        if (amount < minWoundDamage || !byBody.TryGetValue(part, out Layer l)) return 0;
        ToPixel(l, world, out int cx, out int cy);
        NearestBody(l, ref cx, ref cy);
        float rp = Mathf.Clamp((0.8f + amount * woundSize) * (1f + 0.15f * (tearing - 1f)), 0.8f, 7f) * S;
        float power = Mathf.Clamp(amount / 12f, 0.4f, 6f);              // how deep it goes
        int r = Mathf.CeilToInt(rp), opened = 0;
        l.gutsThisHit = 0;
        int seed = Random.Range(0, 100000);
        float grain = Mathf.Max(1f, 0.8f * S);                              // torn in little chunks, not single pixels
        for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(l.h - 1, cy + r); y++)
            for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(l.w - 1, cx + r); x++)
            {
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / rp;
                float rag = Anatomy.Noise(x / grain, y / grain, seed);
                if (d > 1f || (d > 0.6f && rag < (d - 0.6f) * 2.2f)) continue;   // ragged edges
                if (Hurt(l, y * l.w + x, power * (1.2f - d) * Mathf.Lerp(0.7f, 1.3f, Anatomy.Noise(x / grain, y / grain, seed + 1)))) opened++;
            }
        // A thin wet ring of blood around the wound
        if (opened > 0) Coat(l, cx, cy, rp + 1.5f * S, 0.7f);
        l.dirty = true;
        CheckSpill(l);
        return opened;
    }

    // Slammed into something hard: as well as the crushed spot, the skin splits open in a tear along the limb,
    // deepest where bone is close under the skin (shins, the skull, elbows, knees). Hard enough, it opens to the bone
    public int Impact(Rigidbody2D part, Vector2 world, float amount)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return 0;
        int opened = DamageRaw(part, world, amount * 0.8f);
        float force = amount * tearing;
        if (force < 15f) return Old(opened);
        ToPixel(l, world, out int cx, out int cy);
        NearestBody(l, ref cx, ref cy);
        // How close the bone is under the skin here
        // (how many layers down the bone is, right here: 2 = just under skin and fat, like the shin or the skull)
        int nearBone = 99;
        for (int y = Mathf.Max(0, cy - 3 * S); y <= Mathf.Min(l.h - 1, cy + 3 * S); y += Mathf.Max(1, S / 2))
            for (int x = Mathf.Max(0, cx - 3 * S); x <= Mathf.Min(l.w - 1, cx + 3 * S); x += Mathf.Max(1, S / 2))
            {
                int k = FindLevel(l, y * l.w + x, Bone);
                if (k >= 0) nearBone = Mathf.Min(nearBone, k);
            }
        float overBone = nearBone <= 2 ? 1.4f : nearBone <= 3 ? 1.15f : 1f;
        float len = Mathf.Clamp(force * 0.12f, 3f, 14f) * S;
        float depth = Mathf.Clamp(force / 40f, 0.7f, 4f) * overBone;
        float a = Random.Range(-25f, 25f) * Mathf.Deg2Rad;                 // roughly along the limb
        Vector2 d = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * len * 0.5f;
        opened += ScratchPx(l, cx - d.x, cy - d.y, cx + d.x, cy + d.y, depth);
        // A really hard one bursts a ragged split either side of it
        if (force > 60f)
            opened += ScratchPx(l, cx - d.x * 0.6f + S, cy - d.y * 0.6f, cx + d.x * 0.6f + S, cy + d.y * 0.6f, depth * 0.7f);
        if (opened > 0) Coat(l, cx, cy, len * 0.5f + S, 0.6f);
        l.dirty = true;
        CheckSpill(l);
        return Old(opened);
    }

    // Enough of the belly torn open in one go: the intestines come out (once per spot)
    private void CheckSpill(Layer l)
    {
        if (l.gutsThisHit < spillAfter * S * S || l.spills.Count >= maxSpills) return;
        foreach (Vector2Int sp in l.spills) if ((sp - l.lastGuts).sqrMagnitude < 36 * S * S) return;
        l.spills.Add(l.lastGuts);
        GutsSpilled?.Invoke(l.rb, ToWorld(l, l.lastGuts.x, l.lastGuts.y));
    }

    public float PixelSize(Rigidbody2D part) => byBody.TryGetValue(part, out Layer l) ? 1f / l.ppu : 1f / 32f;

    // A limb torn off here: the cut face is meat, the bone shows in the middle (with marrow), the skin round it is ragged
    public void Stump(Rigidbody2D part, Vector2 world)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return;
        ToPixel(l, world, out int cx, out int cy);
        NearestBody(l, ref cx, ref cy);
        float r = Mathf.Min(l.bodyW, l.h) * 0.5f + 1.5f * S;
        int ri = Mathf.CeilToInt(r);
        for (int y = Mathf.Max(0, cy - ri); y <= Mathf.Min(l.h - 1, cy + ri); y++)
            for (int x = Mathf.Max(0, cx - ri); x <= Mathf.Min(l.w - 1, cx + ri); x++)
            {
                int i = y * l.w + x;
                if (l.layer[i] == Gone) continue;
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / r;
                if (d > 1f) continue;
                if (d > 0.75f && Random.value < 0.35f) { SetLayer(l, i, Gone); continue; }   // ragged
                // Right at the cut, the flesh has pulled back and the bone end sticks out of the meat
                bool bone = HasBone(l, i);
                if (d < 0.42f && !bone && Random.value < 0.85f) { SetLayer(l, i, Gone); continue; }
                if (bone)
                {
                    // the cut end of the bone: marrow in the middle of it, a ring of bone round that
                    int mk = -1, n = Count(l, i);
                    for (int k = 0; k < n; k++) if (TisAt(l, i, k) == Anatomy.T.Marrow) mk = k;
                    if (mk >= 0 && d < 0.5f) SetLevel(l, i, mk); else SetLayer(l, i, Bone);
                }
                else if (HasOrgan(l, i) && Random.value < 0.6f) SetLayer(l, i, Guts);
                else if (l.layer[i] == Skin || l.layer[i] == Guts) SetLayer(l, i, Muscle);
            }
        l.marrowAt = true;
        Coat(l, cx, cy, r + 2f * S, 0.9f);
        l.dirty = true;
    }

    // A broken bone shows through: the flesh over it opens, and a big break tears it open further
    public void ExposeBone(Rigidbody2D part, Vector2 world, bool open)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return;
        ToPixel(l, world, out int cx, out int cy);
        // the bone pixel nearest the break
        int best = -1; float bestD = float.MaxValue;
        for (int i = 0; i < l.layer.Length; i++)
        {
            if (l.layer[i] == Gone || !HasBone(l, i)) continue;
            float d = (i % l.w - cx) * (i % l.w - cx) + (i / l.w - cy) * (i / l.w - cy);
            if (d < bestD) { bestD = d; best = i; }
        }
        if (best < 0) return;
        int bx = best % l.w, by = best / l.w, r = (open ? 2 : 1) * S;
        for (int y = Mathf.Max(0, by - r); y <= Mathf.Min(l.h - 1, by + r); y++)
            for (int x = Mathf.Max(0, bx - r); x <= Mathf.Min(l.w - 1, bx + r); x++)
            {
                int i = y * l.w + x;
                if (l.layer[i] == Gone) continue;
                if (HasBone(l, i)) SetLayer(l, i, Bone);
                else if (l.layer[i] == Skin && (open || Random.value < 0.5f)) SetLayer(l, i, Muscle);
            }
        Coat(l, bx, by, r + 2f * S, 0.8f);
        l.dirty = true;
    }

    // Where blood comes out of this body part right now. Also starts a trickle running down from it.
    public bool Bleed(Rigidbody2D part, out Vector2 world, out Vector2 outward)
    {
        world = default; outward = Vector2.up;
        if (!byBody.TryGetValue(part, out Layer l) || l.wounds.Count == 0) return false;
        int wi = Random.Range(0, l.wounds.Count), i = l.wounds[wi];
        if (!l.woundSet.Contains(i) || l.layer[i] == Gone || l.layer[i] == Skin || l.layer[i] == Scab)
        {
            l.wounds[wi] = l.wounds[l.wounds.Count - 1];       // gone stale: drop it
            l.wounds.RemoveAt(l.wounds.Count - 1);
            if (l.woundSet.Contains(i) && (l.layer[i] == Gone || l.layer[i] == Skin || l.layer[i] == Scab)) l.woundSet.Remove(i);
            return false;
        }
        world = ToWorld(l, i % l.w, i / l.w);
        outward = (world - (Vector2)l.sr.bounds.center).normalized;
        if (outward.sqrMagnitude < 0.01f) outward = Vector2.up;
        if (trickles.Count < maxTrickles)
        {
            int len = Random.Range(trickleLength.x, trickleLength.y + 1) * S;
            trickles.Add(new Trickle { l = l, x = i % l.w, y = i / l.w, left = len, total = len, wander = Random.Range(-1f, 1f) });
        }
        return true;
    }

    // How much of the flesh around a joint is destroyed, on both sides of it (1 = cut clean through)
    public float CutFraction(Rigidbody2D child, Rigidbody2D parent, Vector2 joint)
    {
        int total = 0, gone = 0;
        float radius = byBody.TryGetValue(child, out Layer cl) ? Mathf.Min(cl.bodyW, cl.h) * 0.5f + S : 4f * S;
        foreach (Rigidbody2D rb in new[] { child, parent })
        {
            if (rb == null || !byBody.TryGetValue(rb, out Layer l)) continue;
            ToPixel(l, joint, out int cx, out int cy);
            int r = Mathf.CeilToInt(radius);
            for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(l.h - 1, cy + r); y++)
                for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(l.w - 1, cx + r); x++)
                {
                    int i = y * l.w + x;
                    if (l.baseCol[i].a < 10 || (x - cx) * (x - cx) + (y - cy) * (y - cy) > radius * radius) continue;
                    total++;
                    if (l.layer[i] == Gone) gone++;
                }
        }
        return total > 0 ? gone / (float)total : 0f;
    }

    // How much of this part's flesh is still there (1 = whole)
    public float IntactFraction(Rigidbody2D part)
    {
        if (!byBody.TryGetValue(part, out Layer l) || l.skinCount == 0) return 1f;
        int left = 0;
        for (int i = 0; i < l.layer.Length; i++) if (l.layer[i] != Gone) left++;
        return left / (float)l.skinCount;
    }

    public bool HasOpenWound(Rigidbody2D part) => byBody.TryGetValue(part, out Layer l) && l.woundSet.Count > 0;

    // Kept for older calls: a bloody wound where he got hurt
    public void Stain(Vector2 world, float amount)
    {
        Init();
        foreach (Layer l in layers)
        {
            ToPixel(l, world, out int x, out int y);
            if (x >= -2 * S && y >= -2 * S && x < l.w + 2 * S && y < l.h + 2 * S) { Damage(l.rb, world, amount); return; }
        }
    }

    // A flying drop landing on him: a speck, or a short streak the way it was flying (splatter)
    public void Splash(Vector2 world) => Splash(world, Vector2.zero, 1);

    public void Splash(Vector2 world, Vector2 velocity, int size)
    {
        Init();
        foreach (Layer l in layers)
        {
            ToPixel(l, world, out int x, out int y);
            if (x < 0 || y < 0 || x >= l.w || y >= l.h || l.layer[y * l.w + x] == Gone) continue;
            Vector2 d = l.sr.transform.InverseTransformDirection(velocity);
            if (l.sr.flipX) d.x = -d.x;
            int len = (Mathf.Clamp(Mathf.RoundToInt(velocity.magnitude * 0.35f), 0, 3) + (size > 1 ? 1 : 0)) * S;
            Vector2 step = d.sqrMagnitude > 1e-4f ? d.normalized : Vector2.zero;
            float rr = Mathf.Max(0.5f, 0.45f * S * (size > 1 ? 1.3f : 1f));
            for (int k = 0; k <= len; k++)
            {
                int sx = x + Mathf.RoundToInt(step.x * k), sy = y + Mathf.RoundToInt(step.y * k);
                if (sx < 0 || sy < 0 || sx >= l.w || sy >= l.h) break;
                float r = rr * (1f - 0.5f * k / Mathf.Max(1f, len));           // a drop, thinning into its streak
                int ri = Mathf.CeilToInt(r);
                for (int yy = Mathf.Max(0, sy - ri); yy <= Mathf.Min(l.h - 1, sy + ri); yy++)
                    for (int xx = Mathf.Max(0, sx - ri); xx <= Mathf.Min(l.w - 1, sx + ri); xx++)
                        if ((xx - sx) * (xx - sx) + (yy - sy) * (yy - sy) <= r * r + 0.25f)
                            AddCoat(l, yy * l.w + xx, k == 0 ? 0.85f : 0.6f, splatterCoverage);
            }
            return;
        }
    }

    public void Drip(Vector2 world) => Splash(world);

    // How bloody this part is right now (for smears): 1 = open wound, less = fresh blood on the skin, 0 = dry
    public float Wetness(Rigidbody2D part)
    {
        if (!byBody.TryGetValue(part, out Layer l)) return 0f;
        if (WetOf(l) <= 0.02f) return 0f;                                  // dry bone leaves no smear
        if (l.woundSet.Count > 0) return WetOf(l);
        int fresh = 0;
        for (int i = 0; i < l.coat.Length; i++)
            if (l.coat[i] > 0f && Time.time - l.coatAt[i] < dryTime * 0.5f) fresh++;
        return Mathf.Clamp01(fresh / (12f * S * S)) * 0.7f;
    }

    // Stepped in a puddle or dragged through one: blood on the underside of this part
    public void SoakFrom(Rigidbody2D part, Vector2 world)
    {
        if (!byBody.TryGetValue(part, out Layer l)) return;
        ToPixel(l, world, out int cx, out int cy);
        NearestBody(l, ref cx, ref cy);
        Coat(l, cx, cy, 1.6f * S, 0.6f);
    }

    // 0 = normal, 1 = severe blood loss (grey)
    public void SetPale(float k)
    {
        k = Mathf.Clamp01(k);
        if (Mathf.Abs(k - pale) < 0.02f) return;
        pale = k;
        RefreshAll();
    }

    // 0 = fresh, 1 = completely rotted
    public void SetRot(float k)
    {
        Init();
        k = Mathf.Clamp01(k);
        if (Mathf.Approximately(k, rot)) return;
        rot = k;
        RefreshAll();
    }

    // A severed limb decomposes by itself (0..1, the same stages as a whole body)
    public void SetPartRot(Rigidbody2D part, float k)
    {
        if (!byBody.TryGetValue(part, out Layer l)) return;
        k = Mathf.Clamp01(k);
        if (Mathf.Abs(k - l.ownDecay) < 0.003f) return;
        if (!l.prepared) PrepareDecay(l);
        l.ownDecay = k;
        DecayStep(l, Mathf.Max(decay, k));
    }

    // Every pixel of flesh in this part, as world positions and colours, for blowing it apart into gibs.
    // Torn meat is mostly muscle, with bits of skin and splinters of bone
    public void FleshPixels(Rigidbody2D part, List<Vector2> world, List<Color32> colors, List<Vector2Int> cells, out float pixelSize)
    {
        pixelSize = 1f / 64f;
        if (!byBody.TryGetValue(part, out Layer l)) return;
        pixelSize = 1f / l.ppu;
        bool bare = Mathf.Max(decay, l.ownDecay) > 0.6f;                   // decomposed: the pieces are what's actually there
        for (int i = 0; i < l.layer.Length; i++)
        {
            if (l.layer[i] == Gone) continue;
            int x = i % l.w, y = i / l.w;
            Color c;
            if (bare)
            {
                world.Add(ToWorld(l, x, y));
                colors.Add(l.px[i]);
                cells.Add(new Vector2Int(l.sr.flipX ? l.w - 1 - x : x, y));
                continue;
            }
            // torn through: what each pixel shows is one of the layers under it, bloody
            int n = Count(l, i);
            if (l.layer[i] == Skin && Random.value < 0.3f) c = l.px[i];
            else if (n <= 1) c = Color.Lerp(l.px[i], freshBlood, 0.4f);
            else
            {
                int k = Mathf.Clamp(Mathf.Max(l.lvl[i], 1) + Mathf.FloorToInt(Random.value * Random.value * (n - 1)), 1, n - 1);
                Anatomy.T t = TisAt(l, i, k);
                c = Color.Lerp(ArtAt(l, i, k), freshBlood, Anatomy.Kind(t) == 3 ? Random.Range(0f, 0.15f) : Random.Range(0.1f, 0.35f));
            }
            world.Add(ToWorld(l, x, y));
            colors.Add(c);
            cells.Add(new Vector2Int(l.sr.flipX ? l.w - 1 - x : x, y));
        }
    }

    // ================= Scratches and bites =================
    // A scratch: a thin line torn across the skin, tapering at both ends.
    // Depth under 1 scrapes the skin raw; 1 and over tears it open to the meat (and those parts bleed).
    // From/To are 0..1 across this part's picture, so it works however the part is turned. Returns the pixels opened.
    public int ScratchUV(Rigidbody2D part, Vector2 from, Vector2 to, float depth)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return 0;
        return Old(ScratchPx(l, UX(l, from.x), from.y * (l.h - 1), UX(l, to.x), to.y * (l.h - 1), depth));
    }

    // Claw marks: 2 to 4 scratches side by side, like fingernails dragged across him
    public int ClawUV(Rigidbody2D part, Vector2 from, Vector2 to, int lines, float spacingPx, float depth)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return 0;
        Vector2 a = new Vector2(UX(l, from.x), from.y * (l.h - 1)), b = new Vector2(UX(l, to.x), to.y * (l.h - 1));
        Vector2 dir = (b - a).sqrMagnitude > 0.01f ? (b - a).normalized : Vector2.up;
        Vector2 side = new Vector2(-dir.y, dir.x);
        int opened = 0;
        for (int k = 0; k < lines; k++)
        {
            float off = (k - (lines - 1) * 0.5f) * spacingPx * S;
            Vector2 jitter = dir * Random.Range(-1.5f, 1.5f) * S;                     // nails never line up exactly
            float len = Random.Range(0.75f, 1.05f);
            Vector2 s = a + side * off + jitter, e = s + (b - a) * len;
            opened += ScratchPx(l, s.x, s.y, e.x, e.y, depth * Random.Range(0.75f, 1.2f));
        }
        return Old(opened);
    }

    // A scratch at a point in the world, in a direction (for attacks). Length in pixels
    public int ScratchWorld(Rigidbody2D part, Vector2 world, Vector2 direction, float lengthPx, float depth, int lines = 1)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return 0;
        ToPixel(l, world, out int cx, out int cy);
        NearestBody(l, ref cx, ref cy);
        Vector2 d = l.sr.transform.InverseTransformDirection(direction);
        if (l.sr.flipX) d.x = -d.x;
        d = d.sqrMagnitude > 1e-4f ? d.normalized : Vector2.up;
        Vector2 side = new Vector2(-d.y, d.x);
        int opened = 0;
        for (int k = 0; k < lines; k++)
        {
            Vector2 c = new Vector2(cx, cy) + side * ((k - (lines - 1) * 0.5f) * 2f * S) + d * Random.Range(-1f, 1f) * S;
            Vector2 s = c - d * lengthPx * S * 0.5f, e = c + d * lengthPx * S * 0.5f;
            opened += ScratchPx(l, s.x, s.y, e.x, e.y, depth * Random.Range(0.8f, 1.2f));
        }
        return Old(opened);
    }

    // ================= Gunshots =================
    // How hard each tissue is to push a bullet through, per centimetre (100 = everything a 9mm has at the muzzle)
    private static float BulletCost(Anatomy.T t)
    {
        switch (t)
        {
            case Anatomy.T.Skin: return 2.5f;
            case Anatomy.T.Fat: return 1.1f;
            case Anatomy.T.Bone: case Anatomy.T.Teeth: return 8f;
            case Anatomy.T.Marrow: case Anatomy.T.Cartilage: return 4f;
            case Anatomy.T.Tendon: return 2.5f;
            case Anatomy.T.Lung: return 0.6f;
            case Anatomy.T.Cavity: return 0.15f;
            case Anatomy.T.None: return 0f;
            default: return Anatomy.Kind(t) == 4 ? 1.3f : 1.6f;
        }
    }

    private float[] shotExposure;
    private readonly List<Anatomy.T> shotOrder = new List<Anatomy.T>();

    // A bullet through this part, along a straight line (world space: from a point before it, in a direction).
    // A small round hole where it went in, and where it came out (if it had the energy) a bigger torn one.
    // What it passed through goes in 'through', in order, once each (for what it did inside: brain, heart, lungs, bone...).
    // energy: 100 = a 9mm at the muzzle; 'used' is what it lost in here. Returns the pixels opened (sprite units).
    public int Bullet(Rigidbody2D part, Vector2 from, Vector2 dir, float energy, float unitsPerMetre, List<Anatomy.T> through,
                      out Vector2 entry, out Vector2 exit, out float used, out bool passed, float rangeM = 10f)
    {
        Init();
        entry = exit = from; used = 0f; passed = true;
        if (!byBody.TryGetValue(part, out Layer l) || dir.sqrMagnitude < 1e-8f) return 0;
        // the line in this picture's pixels
        Vector2 a = l.sr.transform.InverseTransformPoint(from);
        Vector2 d = l.sr.transform.InverseTransformDirection(dir.normalized);
        if (l.sr.flipX) { a.x = -a.x; d.x = -d.x; }
        a = a * l.ppu + l.pivot;
        d = d.normalized;
        float cmPerPx = 100f / Mathf.Max(1e-4f, l.ppu * Mathf.Max(1e-4f, unitsPerMetre));
        const float Step = 0.5f;
        float maxT = (l.w + l.h) * 2f + (a - new Vector2(l.w * 0.5f, l.h * 0.5f)).magnitude;
        float firstT = -1f, lastT = -1f, stopT = -1f;
        // A side-on body: each pixel is a column of tissue going into the picture (skin, fat, muscle, ribs, lung...), and
        // the bullet crosses it at some depth we can't see. So every tissue in the column gets its share of the path,
        // and what it costs to get through is the average down the column
        if (shotExposure == null) shotExposure = new float[(int)Anatomy.T.Count];
        System.Array.Clear(shotExposure, 0, shotExposure.Length);
        shotOrder.Clear();
        for (float t = 0f; t <= maxT; t += Step)
        {
            Vector2 q = a + d * t;
            int y = Mathf.FloorToInt(q.y);
            if (y < 0 || y >= l.h) { if (firstT >= 0f) break; continue; }
            int x = Mathf.FloorToInt(q.x) - (l.kink != null ? l.kink[y] : 0);
            if (x < 0 || x >= l.w) { if (firstT >= 0f) break; continue; }
            int i = y * l.w + x;
            if (l.baseCol[i].a < 10) { if (firstT >= 0f && t - lastT > 3f * S) break; continue; }   // outside the body (small gaps: between the legs...)
            if (firstT < 0f) firstT = t;
            lastT = t;
            if (l.layer[i] == Gone) continue;                                // already blown open here: nothing in the way
            int n = Count(l, i), top = l.lvl[i];
            if (n <= top) continue;
            float share = Step * cmPerPx / (n - top), cost = 0f;
            for (int k = top; k < n; k++)
            {
                Anatomy.T tis = TisAt(l, i, k);
                if (tis == Anatomy.T.None) continue;
                if (shotExposure[(int)tis] == 0f) shotOrder.Add(tis);
                shotExposure[(int)tis] += share;
                cost += BulletCost(tis) * share;
            }
            used += cost;
            if (used >= energy) { used = energy; stopT = t; passed = false; break; }
        }
        // What it actually went through: likely, the more of the path it had (a vital organ ~1.5 cm of it, bone 1 cm)
        foreach (Anatomy.T tis in shotOrder)
        {
            byte kind = Anatomy.Kind(tis);
            float need = tis == Anatomy.T.Brain || tis == Anatomy.T.Heart ? 1.2f : tis == Anatomy.T.Vessel ? 1f : kind == 4 ? 1.5f : kind == 3 ? 1f : 0.3f;
            if (Random.value < Mathf.Clamp01(shotExposure[(int)tis] / need)) through.Add(tis);
        }
        if (firstT < 0f) { passed = true; used = 0f; return 0; }
        float span = (passed ? lastT : stopT) - firstT;
        float pxPerM = l.ppu * unitsPerMetre;
        int opened = 0;
        l.gutsThisHit = 0;
        // Entry: small, neat and round (about the bullet's own width), a dark hole with a thin reddish-brown collar.
        // Fired from close, unburnt powder peppers the skin round it with dark specks
        float rIn = Mathf.Max(1.1f, 0.0055f * pxPerM);
        Vector2 cIn = Unkinked(l, a + d * (firstT + Mathf.Min(rIn * 1.3f, span * 0.3f)));
        opened += EntryWound(l, cIn, rIn, rangeM);
        entry = ToWorldF(l, cIn);
        // Exit: bigger, ragged and split into a star of tears, no collar, bits of what it went through at the bottom
        if (passed)
        {
            float rOut = Mathf.Max(1.6f, 0.011f * pxPerM) * Mathf.Lerp(0.8f, 1.25f, Mathf.InverseLerp(10f, 60f, used));
            Vector2 cOut = Unkinked(l, a + d * (lastT - Mathf.Min(rOut * 1.2f, span * 0.3f)));
            opened += ExitWound(l, cOut, rOut, d);
            exit = ToWorldF(l, cOut);
        }
        else exit = ToWorldF(l, Unkinked(l, a + d * stopT));
        l.dirty = true;
        return Old(opened);
    }

    // One round hole, deep (power: how many layers it goes through); ragged 0..1 tears the edge into points
    private int BulletHole(Layer l, Vector2 c, float r, float power, float ragged)
    {
        int seed = Random.Range(0, 100000), opened = 0, ri = Mathf.CeilToInt(r * (1f + ragged)) + 1;
        int cx = Mathf.RoundToInt(c.x), cy = Mathf.RoundToInt(c.y);
        float spin = Random.Range(0f, 6.283f);
        for (int y = Mathf.Max(0, cy - ri); y <= Mathf.Min(l.h - 1, cy + ri); y++)
            for (int x = Mathf.Max(0, cx - ri); x <= Mathf.Min(l.w - 1, cx + ri); x++)
            {
                float dx = x + 0.5f - c.x, dy = y + 0.5f - c.y;
                float ang = Mathf.Atan2(dy, dx);
                // a torn exit: a few points of split skin around a round hole
                float edge = r * (1f + ragged * (0.55f * Mathf.Max(0f, Mathf.Sin(ang * 5f + spin)) + 0.35f * (Anatomy.Noise(x * 0.7f, y * 0.7f, seed) - 0.5f)));
                float dd = Mathf.Sqrt(dx * dx + dy * dy) / Mathf.Max(0.5f, edge);
                if (dd > 1f) continue;
                if (Hurt(l, y * l.w + x, power * (1.25f - dd))) opened++;
            }
        if (opened > 0) Coat(l, cx, cy, r * (1.6f + ragged) + 0.5f * S, 0.55f + 0.3f * ragged);
        return opened;
    }

    // A bullet's way in: a round hole down to a dark channel, the abrasion collar, and powder specks from close range
    private int EntryWound(Layer l, Vector2 c, float r, float rangeM)
    {
        int opened = 0, cx = Mathf.RoundToInt(c.x), cy = Mathf.RoundToInt(c.y);
        float ring = r + Mathf.Max(0.8f, 0.45f * S);                             // the collar, a pixel or so wide
        int ri = Mathf.CeilToInt(ring) + 1;
        for (int y = Mathf.Max(0, cy - ri); y <= Mathf.Min(l.h - 1, cy + ri); y++)
            for (int x = Mathf.Max(0, cx - ri); x <= Mathf.Min(l.w - 1, cx + ri); x++)
            {
                int i = y * l.w + x;
                if (l.layer[i] == Gone) continue;
                float dist = Mathf.Sqrt((x + 0.5f - c.x) * (x + 0.5f - c.x) + (y + 0.5f - c.y) * (y + 0.5f - c.y));
                if (dist <= r)
                {
                    if (Hurt(l, i, 7f * (1.25f - dist / r))) opened++;
                    l.channel[i] = Mathf.Max(l.channel[i], Mathf.Lerp(0.95f, 0.6f, dist / r));
                    RefreshPx(l, i);
                }
                else if (dist <= ring && l.layer[i] == Skin)
                {
                    l.abrade[i] = Mathf.Max(l.abrade[i], 0.7f * (1f - (dist - r) / (ring - r) * 0.5f));
                    RefreshPx(l, i);
                }
            }
        // stippling: tiny dark burns from unburnt powder, closer = tighter and denser (none past about 60 cm)
        float close = 1f - Mathf.Clamp01(rangeM / 0.6f);
        if (close > 0f)
        {
            int specks = Mathf.RoundToInt(close * 26f);
            float spread = r * Mathf.Lerp(7f, 3f, close);
            for (int k = 0; k < specks; k++)
            {
                Vector2 o = Random.insideUnitCircle * spread;
                int x = Mathf.RoundToInt(c.x + o.x), y = Mathf.RoundToInt(c.y + o.y);
                if (x < 0 || y < 0 || x >= l.w || y >= l.h) continue;
                int i = y * l.w + x;
                if (l.layer[i] != Skin) continue;
                l.abrade[i] = 2f;                                                // (2 = a powder speck)
                RefreshPx(l, i);
            }
        }
        if (opened > 0) Coat(l, cx, cy, r + 0.6f * S, 0.35f);                    // an entry bleeds little on the skin
        l.dirty = true;
        return opened;
    }

    // A bullet's way out: everted, torn skin split into a few points, a dark channel, and bits of bone (or brain) in it
    private int ExitWound(Layer l, Vector2 c, float r, Vector2 dir)
    {
        int opened = 0, cx = Mathf.RoundToInt(c.x), cy = Mathf.RoundToInt(c.y);
        int seed = Random.Range(0, 100000);
        int tears = Random.Range(4, 7);
        float spin = Random.Range(0f, 6.283f);
        int ri = Mathf.CeilToInt(r * 2.4f) + 1;
        for (int y = Mathf.Max(0, cy - ri); y <= Mathf.Min(l.h - 1, cy + ri); y++)
            for (int x = Mathf.Max(0, cx - ri); x <= Mathf.Min(l.w - 1, cx + ri); x++)
            {
                int i = y * l.w + x;
                if (l.layer[i] == Gone) continue;
                float dx = x + 0.5f - c.x, dy = y + 0.5f - c.y;
                float dist = Mathf.Sqrt(dx * dx + dy * dy), ang = Mathf.Atan2(dy, dx);
                float wobble = 0.25f * (Anatomy.Noise(x * 0.6f, y * 0.6f, seed) - 0.5f);
                if (dist <= r * (1f + wobble))
                {
                    if (Hurt(l, i, 6f * (1.25f - dist / r))) opened++;
                    l.channel[i] = Mathf.Max(l.channel[i], Mathf.Lerp(0.85f, 0.45f, dist / r));
                    RefreshPx(l, i);
                    continue;
                }
                // the split skin: thin slits running out from the hole, through the skin only
                float sector = Mathf.Repeat(ang - spin, 6.283f / tears) - 3.1416f / tears;    // angle from the nearest slit
                float slitLen = r * (1.6f + 0.8f * Anatomy.Hash(Mathf.FloorToInt((ang - spin) / (6.283f / tears)), 0, seed));
                float across = Mathf.Abs(sector) * dist;
                if (dist <= slitLen && across < Mathf.Max(0.6f, 0.35f * S) * (1f - dist / slitLen * 0.5f))
                {
                    if (Hurt(l, i, 2.2f)) opened++;
                    l.channel[i] = Mathf.Max(l.channel[i], 0.5f);
                    RefreshPx(l, i);
                }
            }
        // a few bits of what it went through, sitting in the hole: pale bone chips (and brain, in the head)
        int bits = Random.Range(2, 5);
        for (int k = 0; k < bits; k++)
        {
            Vector2 o = Random.insideUnitCircle * r * 0.8f;
            int x = Mathf.RoundToInt(c.x + o.x), y = Mathf.RoundToInt(c.y + o.y);
            if (x < 0 || y < 0 || x >= l.w || y >= l.h) continue;
            int i = y * l.w + x;
            if (l.layer[i] == Gone || l.layer[i] == Skin) continue;
            bool brain = false;
            for (int q = 0; q < Count(l, i) && !brain; q++) brain = TisAt(l, i, q) == Anatomy.T.Brain;
            bool bone = HasBone(l, i);
            if (!bone && !brain) continue;
            l.channel[i] = brain && Random.value < 0.6f ? -2f : -1f;         // (-1 = a bone chip, -2 = brain)
            RefreshPx(l, i);
        }
        if (opened > 0) Coat(l, cx, cy, r * 1.5f + 0.5f * S, 0.6f);
        l.dirty = true;
        return opened;
    }

    // From the straight picture to where its pixels are (the lower part of a broken bone is drawn shifted)
    private static Vector2 Unkinked(Layer l, Vector2 p)
    {
        if (l.kink == null) return p;
        int y = Mathf.Clamp(Mathf.FloorToInt(p.y), 0, l.h - 1);
        return new Vector2(p.x - l.kink[y], p.y);
    }

    private Vector2 ToWorldF(Layer l, Vector2 p)
    {
        int y = Mathf.Clamp(Mathf.FloorToInt(p.y), 0, l.h - 1);
        float kx = l.kink != null ? l.kink[y] : 0f;
        var local = new Vector2((p.x + kx - l.pivot.x) / l.ppu, (p.y - l.pivot.y) / l.ppu);
        if (l.sr.flipX) local.x = -local.x;
        return l.sr.transform.TransformPoint(local);
    }

    // A human bite: two arcs of tooth marks around a torn-out chunk
    public int BiteMark(Rigidbody2D part, Vector2 world, float amount)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return 0;
        int opened = DamageRaw(part, world, amount);
        ToPixel(l, world, out int cx, out int cy);
        NearestBody(l, ref cx, ref cy);
        float r = Mathf.Clamp(1.5f + amount * 0.06f, 2f, 4.5f) * S;
        float tooth = Mathf.Max(0.5f, 0.5f * S);
        for (int arc = 0; arc < 2; arc++)
            for (int k = 0; k < 6; k++)
            {
                float a = (arc == 0 ? 20f : 200f) + k * 28f + Random.Range(-6f, 6f);
                int x = cx + Mathf.RoundToInt(Mathf.Cos(a * Mathf.Deg2Rad) * r * 1.3f), y = cy + Mathf.RoundToInt(Mathf.Sin(a * Mathf.Deg2Rad) * r);
                float p = Random.Range(0.9f, 1.8f);
                int ti = Mathf.CeilToInt(tooth);
                for (int yy = y - ti; yy <= y + ti; yy++)
                    for (int xx = x - ti; xx <= x + ti; xx++)
                    {
                        if (xx < 0 || yy < 0 || xx >= l.w || yy >= l.h || (xx - x) * (xx - x) + (yy - y) * (yy - y) > tooth * tooth + 0.25f) continue;
                        if (Hurt(l, yy * l.w + xx, p)) opened++;
                    }
            }
        Coat(l, cx, cy, r + 2f * S, 0.8f);
        l.dirty = true;
        return Old(opened);
    }

    // 0..1 across this part's picture -> world
    public Vector2 UVToWorld(Rigidbody2D part, Vector2 uv)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return part.position;
        int x = Mathf.Clamp(Mathf.RoundToInt(UX(l, uv.x)), 0, l.w - 1), y = Mathf.Clamp(Mathf.RoundToInt(uv.y * (l.h - 1)), 0, l.h - 1);
        NearestBody(l, ref x, ref y);
        return ToWorld(l, x, y);
    }

    private readonly HashSet<int> scratched = new HashSet<int>();
    private int ScratchPx(Layer l, float x0, float y0, float x1, float y1, float depth)
    {
        float len = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
        int steps = Mathf.Max(1, Mathf.CeilToInt(len * 1.5f)), opened = 0, last = -1;
        scratched.Clear();
        Vector2 dir = len > 0.01f ? new Vector2((x1 - x0) / len, (y1 - y0) / len) : Vector2.up;
        for (int s = 0; s <= steps; s++)
        {
            float t = s / (float)steps;
            int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t)), y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
            if (x < 0 || y < 0 || x >= l.w || y >= l.h) continue;
            int i = y * l.w + x;
            if (i == last || l.layer[i] == Gone) continue;
            last = i;
            float taper = Mathf.Sqrt(Mathf.Sin(Mathf.PI * t));                  // thin at the ends, deepest in the middle
            float p = depth * (0.45f + 0.75f * taper) * Random.Range(0.75f, 1.25f);
            // as wide as a fingernail: a few pixels across at high detail, deepest down its middle
            int wide = Mathf.Max(1, Mathf.RoundToInt(S * (0.6f + 0.5f * taper) + (Random.value < 0.3f * depth * taper ? S * 0.6f : 0f)));
            for (int o = 0; o < wide; o++)
            {
                int off = o - wide / 2;
                int nx = x + Mathf.RoundToInt(-dir.y * off), ny = y + Mathf.RoundToInt(dir.x * off);
                if (nx < 0 || ny < 0 || nx >= l.w || ny >= l.h) continue;
                int j = ny * l.w + nx;
                if (scratched.Contains(j)) continue;
                scratched.Add(j);
                float pj = p * (1f - 0.45f * Mathf.Abs(off) / Mathf.Max(1f, wide * 0.5f + 0.5f));
                if (Hurt(l, j, pj)) opened++;
                else if (l.layer[j] == Skin) l.px[j] = Shade(l, j);
            }
            // A little blood beads along it
            if (p >= 0.8f && Random.value < 0.6f * WetOf(l) / S)
            {
                int br = Mathf.Max(0, S / 2);
                for (int yy = Mathf.Max(0, y - br); yy <= Mathf.Min(l.h - 1, y + br); yy++)
                    for (int xx = Mathf.Max(0, x - br); xx <= Mathf.Min(l.w - 1, x + br); xx++)
                        AddCoat(l, yy * l.w + xx, 0.5f * taper + 0.2f, splatterCoverage);
            }
        }
        l.dirty = true;
        return opened;
    }

    // All the blood on him is old: dark, dried, crusted
    public void DryAll()
    {
        Init();
        foreach (Layer l in layers)
        {
            for (int i = 0; i < l.coatAt.Length; i++)
            {
                l.coatAt[i] = -100000f;
                if (l.baseCol[i].a >= 10) l.px[i] = Shade(l, i);
            }
            l.wet = false;
            l.dirty = true;
        }
    }

    // An old run of blood down the skin from this point (from the mouth, from a wound), following gravity as he stands now
    public void OldStreak(Rigidbody2D part, Vector2 world, int length)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return;
        ToPixel(l, world, out int x, out int y);
        NearestBody(l, ref x, ref y);
        Vector2 down = l.sr.transform.InverseTransformDirection(Vector2.down);
        if (l.sr.flipX) down.x = -down.x;
        int sx = Mathf.Abs(down.x) > 0.38f ? (down.x > 0f ? 1 : -1) : 0;
        int sy = Mathf.Abs(down.y) > 0.38f ? (down.y > 0f ? 1 : -1) : 0;
        int wide = Mathf.Max(1, Mathf.RoundToInt(S * 0.6f));
        for (int k = 0; k < length * S; k++)
        {
            CoatAcross(l, x, y, sx, sy, wide + (Random.value < 0.5f ? 1 : 0), 0.95f);     // a bit wider in places
            int dx = sx;
            if (Random.value < 0.25f / S && sx == 0) dx = Random.value < 0.5f ? -1 : 1;
            int nx = x + dx, ny = y + sy;
            if (nx < 0 || ny < 0 || nx >= l.w || ny >= l.h || l.layer[ny * l.w + nx] == Gone) break;
            x = nx; y = ny;
        }
    }

    // The end of a trickle: blood gathers into a small round drop
    private void Bead(Layer l, int x, int y)
    {
        int r = Mathf.Max(2, S - 1);                                     // a small rounded blob, about a pixel of his sprite
        for (int dy = 0; dy < r; dy++)
            for (int dx = 0; dx < r; dx++)
            {
                if (r > 2 && (dx == 0 || dx == r - 1) && (dy == 0 || dy == r - 1)) continue;   // round off the corners
                int bx = x + dx - r / 2, by = y + dy - r / 2;
                if (bx < 0 || by < 0 || bx >= l.w || by >= l.h || l.layer[by * l.w + bx] == Gone) continue;
                AddCoat(l, by * l.w + bx, 1f, splatterCoverage);
            }
    }

    // Blood across a run that's flowing (sx, sy): 'wide' pixels side by side
    private void CoatAcross(Layer l, int x, int y, int sx, int sy, int wide, float strength)
    {
        int px = sy != 0 ? 1 : 0, py = sy != 0 ? 0 : 1;                   // across the flow
        for (int o = 0; o < wide; o++)
        {
            int ox = x + px * (o - wide / 2), oy = y + py * (o - wide / 2);
            if (ox < 0 || oy < 0 || ox >= l.w || oy >= l.h || l.layer[oy * l.w + ox] == Gone) continue;
            AddCoat(l, oy * l.w + ox, o == wide / 2 ? strength : strength * 0.35f, splatterCoverage);
        }
    }

    // Healed and clean (on revive)
    public void Clean()
    {
        rot = 0f; pale = 0f;
        decay = 0f; breath = 0f; breathShown = false; ruptured = false; decayStarted = false;
        Alive = true;
        trickles.Clear();
        foreach (Layer l in layers)
        {
            // Put back anything grown outside the body (swelling, bone shards) and straighten bent bones
            foreach (int i in l.added) l.baseCol[i] = new Color32(0, 0, 0, 0);
            l.added.Clear();
            foreach (var kv in l.restore) l.baseCol[kv.Key] = kv.Value;
            l.restore.Clear();
            if (l.undentCol != null)
            {
                System.Array.Copy(l.undentCol, l.baseCol, l.baseCol.Length);
                l.depth = l.undentDepth; l.vein = l.undentVein; l.rotSeed = l.undentSeed; l.rotPick = l.undentPick;
                l.undentCol = null; l.src = null;
            }
            l.bloatK = null;
            l.kink = null;
            l.maggots.Clear();
            l.crawlers.Clear();
            l.decayAt = -1f;
            l.ownDecay = 0f;
            l.prepared = false;
            System.Array.Clear(l.livor, 0, l.livor.Length);
            System.Array.Clear(l.bruise, 0, l.bruise.Length);
            System.Array.Clear(l.channel, 0, l.channel.Length);
            System.Array.Clear(l.abrade, 0, l.abrade.Length);
            System.Array.Clear(l.scabAt, 0, l.scabAt.Length);
            for (int i = 0; i < l.layer.Length; i++)
            {
                l.layer[i] = l.baseCol[i].a < 10 ? Gone : Skin;
                l.lvl[i] = 0;
                l.hp[i] = l.layer[i] == Gone ? 0f : LevelHp(l, i, 0);
                l.coat[i] = 0f;
            }
            l.coated = 0;
            l.ownRot = 0f;
            l.marrowAt = false;
            l.spills.Clear();
            l.wounds.Clear();
            l.woundSet.Clear();
            l.extra.Clear();
            l.wet = false;
            System.Array.Copy(l.baseCol, l.px, l.px.Length);
            l.dirty = true;
        }
    }

    // ================= Tissue =================
    // Damages one pixel, a layer at a time from the skin in. Returns true if this opened it up (skin broken through)
    private bool Hurt(Layer l, int i, float power)
    {
        if (l.layer[i] == Gone || power <= 0f) return false;
        bool opened = false;
        for (int guard = 0; power > 0f && l.layer[i] != Gone && guard < Anatomy.K + 2; guard++)
        {
            // Skin tears easily, soft tissue less so, bone not at all (Tearing)
            byte cur = l.layer[i];
            float k = cur == Skin || cur == Scab ? tearing : cur == Muscle || cur == Guts ? Mathf.Sqrt(tearing) : 1f;
            float hpNow = l.hp[i] / Mathf.Max(0.1f, k);
            if (power < hpNow)
            {
                l.hp[i] -= power * k;
                if (cur == Skin) l.px[i] = Shade(l, i);         // scraped
                break;
            }
            power -= hpNow;
            bool thin = Anatomy.Toughness(Cur(l, i)) < 0.5f;     // fat, brain, lung: they don't slow it much
            if (cur == Scab) { opened = true; SetLevel(l, i, l.lvl[i]); }          // a scab tears off: the wound is open again
            else { if (cur == Skin) opened = true; SetLevel(l, i, l.lvl[i] + 1); }
            power *= thin ? 0.88f : 0.7f;                         // each layer soaks up some of the blow
        }
        return opened;
    }

    // Shows this kind of tissue here (the first of it in the stack; soft tissue: the first muscle under the fat).
    // levelSet: the caller already chose the layer
    private void SetLayer(Layer l, int i, byte layer, bool levelSet = false)
    {
        if (!levelSet && layer != Gone && layer != Scab)
        {
            int k;
            if (layer == Skin) k = 0;
            else if (layer == Muscle)
            {
                k = -1;
                int n = Count(l, i);
                for (int q = Mathf.Max(1, l.lvl[i]); q < n && k < 0; q++) if (TisAt(l, i, q) == Anatomy.T.Muscle) k = q;
                if (k < 0) k = FindLevel(l, i, Muscle, 1);
                if (k < 0) k = Mathf.Min(n - 1, Mathf.Max(1, (int)l.lvl[i]));
                if (k < 0) return;
                layer = KindOf(TisAt(l, i, k));
            }
            else k = FindLevel(l, i, layer);
            if (k < 0) return;                                    // nothing like that here
            l.lvl[i] = (byte)k;
        }
        if (l.layer[i] == Skin && l.coat[i] > 0f) l.coated--;
        l.layer[i] = layer;
        l.hp[i] = layer == Gone ? 0f : layer == Scab ? skinMuscleBoneToughness.x * 0.5f : LevelHp(l, i, l.lvl[i]);
        if (layer == Scab) l.scabAt[i] = Time.time;
        if (layer == Muscle || layer == Bone || layer == Guts) { if (l.woundSet.Add(i)) l.wounds.Add(i); }
        else l.woundSet.Remove(i);
        if (layer == Guts && IsGut(Cur(l, i))) { l.gutsThisHit++; l.lastGuts = new Vector2Int(i % l.w, i / l.w); }
        l.px[i] = Shade(l, i);
        // The neighbours' look depends on this one (torn edges, dark holes): refresh them
        int x = i % l.w, y = i / l.w;
        if (x > 0) RefreshPx(l, i - 1);
        if (x < l.w - 1) RefreshPx(l, i + 1);
        if (y > 0) RefreshPx(l, i - l.w);
        if (y < l.h - 1) RefreshPx(l, i + l.w);
        l.dirty = true;
    }

    // The edge of a patch of blood: bare skin on one side, and the patch going on a fair way on the other
    // (so a big patch gets a dried rim, a single drop doesn't turn into a ring)
    private bool CoatEdge(Layer l, int i)
    {
        int x = i % l.w, y = i / l.w, d = Mathf.Max(1, S);
        bool Bare(int j) => l.layer[j] == Skin && l.coat[j] <= 0f;
        bool Wet(int j) => l.coat[j] > 0f;
        d *= 2;                                                          // a thin trickle has no dry rim, only a real patch
        if (x > 0 && Bare(i - 1) && x + d < l.w && Wet(i + d)) return true;
        if (x < l.w - 1 && Bare(i + 1) && x - d >= 0 && Wet(i - d)) return true;
        if (y > 0 && Bare(i - l.w) && y + d < l.h && Wet(i + d * l.w)) return true;
        return false;
    }

    private void RefreshPx(Layer l, int i) { if (l.layer[i] != Gone) l.px[i] = Shade(l, i); }

    // Is this pixel next to an open wound (a body pixel that isn't skin any more)?
    private static bool NextToWound(Layer l, int i, out bool nextToHole)
    {
        nextToHole = false;
        bool wound = false;
        int x = i % l.w, y = i / l.w;
        for (int k = 0; k < 4; k++)
        {
            int j = k == 0 ? (x > 0 ? i - 1 : -1) : k == 1 ? (x < l.w - 1 ? i + 1 : -1) : k == 2 ? (y > 0 ? i - l.w : -1) : (y < l.h - 1 ? i + l.w : -1);
            if (j < 0 || l.baseCol[j].a < 10) continue;
            if (l.layer[j] != Skin) wound = true;
            if (l.layer[j] == Gone) nextToHole = true;
        }
        return wound;
    }

    // ================= Blood coat =================
    private void Coat(Layer l, int cx, int cy, float radius, float strength)
    {
        strength *= WetOf(l);                                            // a decayed body has no blood to coat anything
        if (strength <= 0.02f) return;
        int r = Mathf.CeilToInt(radius);
        int seed = Random.Range(0, 100000);
        float grain = Mathf.Max(1f, 0.9f * S);
        for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(l.h - 1, cy + r); y++)
            for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(l.w - 1, cx + r); x++)
            {
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / Mathf.Max(0.5f, radius);
                if (d > 1f || Anatomy.Noise(x / grain, y / grain, seed) < d * 0.8f) continue;
                AddCoat(l, y * l.w + x, strength * (1.1f - d));
            }
    }

    private void AddCoat(Layer l, int i, float strength, float extraCoverage = 0f)
    {
        if (l.layer[i] == Gone) return;
        bool fresh = l.coat[i] <= 0f;
        if (fresh && l.layer[i] == Skin && l.coated >= l.skinCount * (maxCoverage + extraCoverage)) return;   // coverage limit
        if (fresh && l.layer[i] == Skin) l.coated++;
        l.coat[i] = Mathf.Clamp01(l.coat[i] + strength);
        l.coatAt[i] = Time.time;
        l.px[i] = Shade(l, i);
        l.dirty = true;
        l.wet = true;
    }

    // ================= Colours =================
    private Color Shade(Layer l, int i)
    {
        byte layer = l.layer[i];
        if (layer == Gone) return new Color(0f, 0f, 0f, 0f);
        float dry = dryTime > 0f ? Mathf.Clamp01((Time.time - l.coatAt[i]) / dryTime) : 1f;
        Color blood = Color.Lerp(freshBlood, driedBlood, dry);
        // fresh blood is a little lighter in soft, irregular patches where it's pooled thicker (no regular dot pattern)
        if (dry < 0.3f && l.coat[i] > 0.6f) blood = Color.Lerp(blood, wetBlood, 0.35f * Anatomy.Noise((i % l.w) / (1.5f * S), (i / l.w) / (1.5f * S), 77));

        Color c;
        int x = i % l.w, y = i / l.w;
        bool edge = NextToWound(l, i, out bool hole);
        if (layer == Bone || layer == Muscle || layer == Guts)
        {
            // What's actually there at this depth, drawn in, shadowed by the walls of the wound round it
            c = ArtAt(l, i, l.lvl[i]);
            int lv = l.lvl[i], walls = 0;
            int st = Mathf.Max(1, S / 2);
            if (x >= st && l.layer[i - st] != Gone && l.lvl[i - st] < lv) walls++;
            if (x < l.w - st && l.layer[i + st] != Gone && l.lvl[i + st] < lv) walls++;
            if (y < l.h - st && l.layer[i + st * l.w] != Gone && l.lvl[i + st * l.w] < lv) walls += 2;   // the top lip shades most (light from above)
            if (y >= st && l.layer[i - st * l.w] != Gone && l.lvl[i - st * l.w] < lv) walls++;
            c *= 1f - 0.07f * walls;
            if (hole && layer != Bone) c *= 0.75f;                                            // at the edge of a hole right through: darker
            if (layer == Guts) c = Color.Lerp(c, rotMuscle, Mathf.Max(rot, l.ownRot) * 0.7f);
            else if (layer == Muscle) c = Color.Lerp(c, rotMuscle, Mathf.Max(rot, l.ownRot) * 0.8f);
            c = Color.Lerp(c, blood, layer == Bone ? 0.06f : layer == Guts ? 0.1f : 0.18f + 0.35f * Mathf.Clamp01(l.coat[i]));   // fresh meat is always a bit bloody
            if (layer == Bone && l.marrowAt && edge && Cur(l, i) == Anatomy.T.Bone && Anatomy.Hash(x / Mathf.Max(1, S / 2), y / Mathf.Max(1, S / 2), 5) < 0.25f) c = marrow;
            // a bullet's track: you don't see clean tissue down a gunshot hole, just a dark, blood-filled channel
            if (l.channel[i] > 0f) c = Color.Lerp(c, new Color(0.13f, 0.015f, 0.02f), l.channel[i]);
            else if (l.channel[i] < -1.5f) c = new Color(0.78f, 0.56f, 0.56f);        // a bit of brain in the hole
            else if (l.channel[i] < -0.5f) c = boneColor * 0.9f;                       // a chip of bone in the hole
        }
        else if (layer == Scab)
        {
            // A dark, rough crust; the rim where new skin is creeping in is lighter and pinker
            c = Anatomy.Hash(x / Mathf.Max(1, S / 2), y / Mathf.Max(1, S / 2), 9) < 0.3f ? scabDark : scabColor;
            if (NextToSkin(l, i)) c = Color.Lerp(c, Color.Lerp(SkinBase(l, i), scarTint, 0.5f), 0.45f);
            c = Color.Lerp(c, blood, Mathf.Clamp01(l.coat[i]) * 0.5f);
        }
        else
        {
            c = SkinBase(l, i);
            if (l.hp[i] < skinMuscleBoneToughness.x * 0.6f) c = Color.Lerp(c, scrape, 0.7f); // scraped skin
            // the abrasion collar round a bullet's entry: a thin reddish-brown ring where the skin was scraped as it went in
            if (l.abrade[i] > 1.5f) c = Color.Lerp(c, new Color(0.12f, 0.08f, 0.07f), 0.75f);   // a powder speck
            else if (l.abrade[i] > 0f) c = Color.Lerp(c, new Color(0.45f, 0.17f, 0.12f), l.abrade[i]);
            if (edge) c = Color.Lerp(c, tornEdge, 0.6f);                                   // the torn edge of the skin
            c = Color.Lerp(c, blood, Mathf.Clamp01(l.coat[i]) * 0.85f);
            // Blood dries at its edges first: a darker rim round each patch makes it read as a layer with thickness
            if (l.coat[i] > 0f && CoatEdge(l, i)) c = Color.Lerp(c, driedBlood, 0.3f);
            // Fresh blood is wet: the top edge of a patch catches the light
            if (l.coat[i] > 0.45f && dry < 0.35f && (y >= l.h - S || l.coat[i + l.w * Mathf.Max(1, S / 2)] <= 0f))
                c = Color.Lerp(c, wetBlood, 0.75f * (1f - dry / 0.35f));
        }
        float dec = Mathf.Max(decay, l.ownDecay);
        if (dec > 0f && layer != Skin) c = DecayTissue(l, i, layer, c, dec);
        c.a = l.baseCol[i].a / 255f;
        return c;
    }

    // His own skin colour at this pixel: pale from blood loss, then rotting
    private Color SkinBase(Layer l, int i)
    {
        Color b = l.baseCol[i];
        // Blood loss drains the colour out of any skin tone: ashen and greyer, at his own lightness
        Color ash = paleSkin * (Luma(b) / Mathf.Max(0.01f, Luma(paleSkin)));
        Color c = Color.Lerp(b, new Color(Mathf.Clamp01(ash.r), Mathf.Clamp01(ash.g), Mathf.Clamp01(ash.b), b.a), pale * 0.55f);
        if (l.scar[i] > 0f) c = ScarColor(c, l.scar[i], i);
        if (l.bruise[i] > 0f) c = BruiseColor(c, l.bruise[i], Time.time - l.bruiseAt[i]);
        float dec = Mathf.Max(decay, l.ownDecay);
        if (dec > 0f) c = DecaySkin(l, i, c, dec);
        float rot = Mathf.Max(this.rot, l.ownRot);
        if (rot <= 0f) return c;
        c = Color.Lerp(c, rotDull, 0.4f * rot);
        float seed = l.rotSeed[i], pick = l.rotPick[i];
        if (rot > seed)
        {
            float t = Mathf.Clamp01((rot - seed) * 4f);
            Color patch = pick < 0.4f ? rotOlive : pick < 0.7f ? rotBruise : rotBlack;
            c = Color.Lerp(c, patch, t * 0.85f);
            if (rot > 0.85f && pick > 0.965f && seed < rot - 0.5f) c = boneColor;   // bone showing through at the end
        }
        return c;
    }

    private void RefreshAll()
    {
        foreach (Layer l in layers) { l.refresh = true; l.refreshAt = 0; }   // done a few parts per frame (LateUpdate)
    }

    // Recolours every pixel of the parts waiting for it, up to a budget of pixels per frame
    private int refreshNext, dryNext;
    // (overwhelmed 5: a budget in pixels a frame, carried on where it stopped, even halfway through a layer. It used to
    // finish every layer it started, 30,000 pixels in one go: a 9 ms frame in a build)
    private void RefreshSome(int budget)
    {
        for (int tries = 0; tries <= layers.Count && budget > 0; tries++)
        {
            Layer l = layers[refreshNext % layers.Count];
            if (!l.refresh) { refreshNext++; continue; }
            int end = Mathf.Min(l.px.Length, l.refreshAt + budget);
            for (int i = l.refreshAt; i < end; i++) if (l.baseCol[i].a >= 10) l.px[i] = Shade(l, i);
            budget -= end - l.refreshAt;
            l.refreshAt = end;
            l.dirty = true;
            if (end < l.px.Length) return;                       // (the rest of this layer next frame)
            l.refresh = false; l.refreshAt = 0;
            refreshNext++;
        }
    }

    // ================= Space around the body =================
    private static float UX(Layer l, float u) => l.pad + u * (l.bodyW - 1);
    private static float Smooth01(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    private static float Bell(float x, float c, float w) { float b = Mathf.Exp(-((x - c) / w) * ((x - c) / w)); return b < 0.2f ? 0f : b; }

    // The chest's front edge, row by row (the index of its frontmost pixel): pushed out on each breath in
    private static void FindBreathPixels(Layer l)
    {
        for (int y = Mathf.RoundToInt(l.h * 0.58f); y <= Mathf.RoundToInt(l.h * 0.78f); y++)
        {
            int front = -1;
            for (int x = l.w - 1; x >= 0; x--) if (l.baseCol[y * l.w + x].a >= 10) { front = x; break; }
            if (front >= 2 + l.pad / 2 && front + l.pad / 2 < l.w) l.breathPx.Add(y * l.w + front);
        }
    }

    private static bool NextToSkin(Layer l, int i)
    {
        int x = i % l.w, y = i / l.w;
        return (x > 0 && l.layer[i - 1] == Skin) || (x < l.w - 1 && l.layer[i + 1] == Skin)
            || (y > 0 && l.layer[i - l.w] == Skin) || (y < l.h - 1 && l.layer[i + l.w] == Skin);
    }

    private static bool NextTo(Layer l, int i, byte layer)
    {
        int x = i % l.w, y = i / l.w;
        return (x > 0 && l.layer[i - 1] == layer) || (x < l.w - 1 && l.layer[i + 1] == layer)
            || (y > 0 && l.layer[i - l.w] == layer) || (y < l.h - 1 && l.layer[i + l.w] == layer);
    }

    // ================= Scars and bruises =================
    // Healed skin is paler and pinker than the skin around it, with the odd shiny pixel. It stays for good.
    private Color ScarColor(Color c, float k, int i)
    {
        Color s = Color.Lerp(c, scarTint * (0.45f + Luma(c) * 0.75f), 0.55f);
        if ((i * 7919) % 9 == 0) s = Color.Lerp(s, Color.white, 0.12f);
        return Color.Lerp(c, s, Mathf.Clamp01(k));
    }

    // A bruise darkens over the first moments, goes blue-purple, then fades through green and yellow
    private Color BruiseColor(Color c, float k, float age)
    {
        float a = age / Mathf.Max(1f, healTime);
        Color green = new Color(0.4f, 0.45f, 0.25f), yellow = new Color(0.62f, 0.56f, 0.3f);
        Color tint; float strength = 1f;
        if (a < 0.06f) { tint = new Color(0.55f, 0.12f, 0.16f); strength = Mathf.Lerp(0.35f, 1f, a / 0.06f); }
        else if (a < 0.5f) tint = bruiseColor;
        else if (a < 0.9f) tint = Color.Lerp(bruiseColor, green, (a - 0.5f) / 0.4f);
        else if (a < 1.6f) { tint = Color.Lerp(green, yellow, (a - 0.9f) / 0.4f); strength = 1f - (a - 0.9f) / 0.7f; }
        else return c;
        return Color.Lerp(c, tint * (0.5f + Luma(c)), 0.6f * Mathf.Clamp01(k) * strength);   // shows less on darker skin, like real bruises
    }

    // ================= Decomposition colours =================
    private Color DecaySkin(Layer l, int i, Color c, float t)
    {
        float L = Luma(c);
        // Pallor mortis: within minutes the blood drains from the skin's surface, pale and waxy
        c = Color.Lerp(c, new Color(L * 1.06f + 0.03f, L * 1.04f + 0.03f, L * 0.98f + 0.02f), 0.45f * Smooth01(t / 0.03f));
        // Livor mortis: the blood settles into the lowest side and stains it purple-red
        float lv = l.livor[i] * Smooth01((t - 0.004f) / 0.06f);
        if (lv > 0f) c = Color.Lerp(c, Color.Lerp(c * 0.6f, livorColor, 0.55f), 0.85f * lv);
        // Green discolouration: starts low on the belly, then spreads over the body
        float g = Smooth01((t - 0.05f - l.greenDelay - l.rotSeed[i] * 0.03f) / 0.1f);
        c = Color.Lerp(c, new Color(L * 0.8f + 0.06f, L * 0.95f + 0.1f, L * 0.62f + 0.03f), 0.5f * g);
        // Marbling: the veins show through, dark green, purple and brown
        if (l.vein[i] > 0) c = Color.Lerp(c, new Color(0.17f, 0.19f, 0.15f), 0.75f * Smooth01((t - 0.09f) / 0.1f));
        // Bloat and active decay: the skin darkens in patches to purple-black, green-black and brown
        float dk = Smooth01((t - 0.18f) / 0.2f);
        if (dk > 0f)
        {
            float pick = l.rotPick[i];
            Color patch = pick < 0.35f ? new Color(0.2f, 0.12f, 0.16f) : pick < 0.7f ? new Color(0.14f, 0.16f, 0.09f) : new Color(0.27f, 0.17f, 0.1f);
            c = Color.Lerp(c, patch, 0.8f * dk * Mathf.Clamp01(0.6f + l.rotSeed[i]));
        }
        // Blisters (pale yellow bubbles), then the skin slips off in sheets and shows the raw layer under it
        if (t > 0.16f && t < 0.34f && l.rotPick[i] > 0.94f && l.rotSeed[i] < 0.6f) c = Color.Lerp(c, new Color(0.72f, 0.63f, 0.42f), 0.65f);
        if (t < 0.5f && l.rotSeed[i] < Smooth01((t - 0.2f) / 0.15f) * 0.35f) c = Color.Lerp(c, new Color(0.52f, 0.27f, 0.24f), 0.7f);
        // Wet while it liquefies
        if (t > 0.3f && t < 0.6f && (i * 7919) % 11 == 0) c += new Color(0.07f, 0.07f, 0.05f);
        // What's left dries into dark leather
        c = Color.Lerp(c, new Color(0.2f, 0.13f, 0.08f) * (0.75f + 0.5f * l.rotSeed[i]), 0.85f * Smooth01((t - 0.6f) / 0.2f));
        return c;
    }

    private Color DecayTissue(Layer l, int i, byte layer, Color c, float t)
    {
        if (layer == Bone)
        {
            if (Cur(l, i) != Anatomy.T.Bone) return c;                          // holes stay dark, teeth stay teeth
            // Stained by the rotting tissue round it, then bleached by the end (a few old stains stay). Tinted, so the detail stays
            float stain = Smooth01((t - 0.2f) / 0.2f) * (1f - Smooth01((t - 0.75f) / 0.25f) * (l.rotPick[i] < 0.25f ? 0.4f : 1f));
            c = c * Color.Lerp(Color.white, new Color(0.7f, 0.56f, 0.4f), 0.65f * stain);
            if (t > 0.85f) c = Color.Lerp(c, c * 1.12f + new Color(0.03f, 0.03f, 0.03f), Smooth01((t - 0.85f) / 0.15f));
            return c;
        }
        // Meat, organs and scabs: brown, then black and wet, then dried
        c = Color.Lerp(c, new Color(0.24f, 0.11f, 0.07f), Smooth01(t / 0.3f) * 0.8f);
        c = Color.Lerp(c, new Color(0.08f, 0.06f, 0.04f), Smooth01((t - 0.3f) / 0.15f) * 0.8f);
        c = Color.Lerp(c, new Color(0.17f, 0.1f, 0.06f), Smooth01((t - 0.6f) / 0.2f) * 0.7f);
        return c;
    }

    // ================= The living body (read by StickmanController) =================
    // Where on this part a point is, in its own drawing: u across (0 = his back, 1 = his front), v along (0 = bottom, 1 = top)
    public bool Locate(Rigidbody2D part, Vector2 world, out float u, out float v)
    {
        u = 0.5f; v = 0.5f;
        if (!byBody.TryGetValue(part, out Layer l)) return false;
        ToPixel(l, world, out int x, out int y);
        u = Mathf.Clamp01((x - l.pad) / Mathf.Max(1f, l.bodyW - 1f));
        v = Mathf.Clamp01(y / Mathf.Max(1f, l.h - 1f));
        return true;
    }

    // How far the flesh is open around this point: 0 = skin whole, 1 = through the skin, 2 = deep in the muscle, 3 = to the bone
    public int OpenDepth(Rigidbody2D part, Vector2 world, float radiusPx)
    {
        if (!byBody.TryGetValue(part, out Layer l)) return 0;
        ToPixel(l, world, out int cx, out int cy);
        NearestBody(l, ref cx, ref cy);
        radiusPx *= S;
        int r = Mathf.CeilToInt(radiusPx), best = 0;
        for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(l.h - 1, cy + r); y++)
            for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(l.w - 1, cx + r); x++)
            {
                int i = y * l.w + x;
                byte ly = l.layer[i];
                if (l.baseCol[i].a < 10 || ly == Skin || ly == Scab) continue;
                int d = ly == Bone || (ly == Gone && HasBone(l, i)) ? 3 : l.lvl[i] >= 2 ? 2 : 1;
                if (d > best) best = d;
            }
        return best;
    }

    // Decomposed down to the bones
    public bool IsBare(Rigidbody2D part) => byBody.TryGetValue(part, out Layer l) && Mathf.Max(decay, l.ownDecay) > 0.75f;

    // How much of this part's skeleton is still there (1 = every bone whole)
    public float BoneLeft(Rigidbody2D part)
    {
        if (!byBody.TryGetValue(part, out Layer l) || l.boneTotal == 0) return 1f;
        int left = 0;
        for (int i = 0; i < l.layer.Length; i++) if (l.layer[i] == Bone) left++;
        return left / (float)l.boneTotal;
    }

    // How much liquid is left in this part: 1 fresh, fading as it decomposes, 0 by active decay (no blood at all)
    private float WetOf(Layer l) => 1f - Smooth01((Mathf.Max(decay, l.ownDecay) - 0.04f) / 0.36f);

    // How badly an organ is hurt (0 = untouched, 1 = a third or more of it destroyed)
    public float LungDamage(Rigidbody2D torso) => TissueDamage(torso, Anatomy.T.Lung);
    public float HeartDamage(Rigidbody2D torso) => TissueDamage(torso, Anatomy.T.Heart);
    public float LiverDamage(Rigidbody2D torso) => TissueDamage(torso, Anatomy.T.Liver);
    // (an organ counts as hurt where the wound has gone past it, and half where it's open to the air)
    private float TissueDamage(Rigidbody2D part, Anatomy.T tissue)
    {
        if (part == null || !byBody.TryGetValue(part, out Layer l)) return 0f;
        int total = l.ana.tissueCount[(int)tissue];
        if (total == 0) return 0f;
        float hurt = 0f;
        for (int i = 0; i < l.layer.Length; i++)
        {
            byte ly = l.layer[i];
            if (ly == Skin || ly == Scab || (ly == Gone && l.baseCol[i].a < 10)) continue;
            int k = l.ana.Find(Src(l, i), tissue);
            if (k < 0) continue;
            if (ly == Gone || l.lvl[i] > k) hurt += 1f;
            else if (l.lvl[i] == k) hurt += 0.5f;
        }
        return Mathf.Clamp01(hurt / Mathf.Max(1f, total * 0.35f));
    }

    // The bleeding here has stopped: the open meat crusts over into a scab (it heals into a scar later)
    public void Clot(Rigidbody2D part)
    {
        if (!byBody.TryGetValue(part, out Layer l)) return;
        for (int i = 0; i < l.layer.Length; i++)
        {
            if (l.layer[i] == Muscle) SetLayer(l, i, Scab);
            else if (l.layer[i] == Bone && l.scabAt[i] <= 0f) l.scabAt[i] = Time.time;   // exposed bone gets covered over, slowly
        }
        l.dirty = true;
    }

    // Crushed in: a heavy blow squashes the body in where it landed, like crumpling a picture printed on paper. Nothing
    // is cut away: the skin is pushed in (deepest in the middle of the blow, less round its edge) and everything under it
    // is squeezed together into less room, the skin, the fat, the muscle, the bone, all still there, packed tighter.
    // The skin round the dent bruises dark. inward: the way the blow went; depthPx and radiusPx in stickman pixels.
    // Undone if he's revived. Returns how many pixels moved
    public int Dent(Rigidbody2D part, Vector2 world, Vector2 inward, float depthPx, float radiusPx)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l) || inward.sqrMagnitude < 1e-6f) return 0;
        ToPixel(l, world, out int cx, out int cy);
        NearestBody(l, ref cx, ref cy);
        Vector2 d = l.sr.transform.InverseTransformDirection(inward.normalized);
        if (l.sr.flipX) d.x = -d.x;
        d = d.normalized;
        Vector2 side = new Vector2(-d.y, d.x);
        // step back out to the skin along the blow, so the dent starts at the surface it hit
        Vector2 c = new Vector2(cx + 0.5f, cy + 0.5f);
        for (int k = 0; k < 8 * S; k++)
        {
            Vector2 q = c - d;
            int qx = Mathf.FloorToInt(q.x), qy = Mathf.FloorToInt(q.y);
            if (qx < 0 || qy < 0 || qx >= l.w || qy >= l.h || l.baseCol[qy * l.w + qx].a < 10) break;
            c = q;
        }
        float depth = depthPx * S, r = radiusPx * S;
        float zone = depth * 2.6f + 3f * S;                      // how deep the squeeze reaches: everything up to here is packed in

        // the first time: keep the untouched picture (for a revive), and give him his own copies of the shared maps
        int n = l.w * l.h;
        if (l.src == null)
        {
            l.src = new int[n];
            for (int i = 0; i < n; i++) l.src[i] = i;
            l.undentCol = (Color32[])l.baseCol.Clone();
            l.undentDepth = l.depth; l.undentVein = l.vein; l.undentSeed = l.rotSeed; l.undentPick = l.rotPick;
            l.depth = (byte[])l.depth.Clone(); l.vein = (byte[])l.vein.Clone();
            l.rotSeed = (float[])l.rotSeed.Clone(); l.rotPick = (float[])l.rotPick.Clone();
        }
        // read from how it was before this blow
        int reach = Mathf.CeilToInt(r + zone) + 2;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(c.x) - reach), x1 = Mathf.Min(l.w - 1, Mathf.FloorToInt(c.x) + reach);
        int y0 = Mathf.Max(0, Mathf.FloorToInt(c.y) - reach), y1 = Mathf.Min(l.h - 1, Mathf.FloorToInt(c.y) + reach);
        var was = new Dictionary<int, int>();                     // pixel -> where its old values are kept below
        var keepCol = new List<Color32>(); var keepLayer = new List<byte>(); var keepLvl = new List<byte>(); var keepSrc = new List<int>();
        var keepF = new List<float[]>(); var keepB = new List<byte[]>();
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int i = y * l.w + x;
                was[i] = keepCol.Count;
                keepCol.Add(l.baseCol[i]); keepLayer.Add(l.layer[i]); keepLvl.Add(l.lvl[i]); keepSrc.Add(l.src[i]);
                keepF.Add(new[] { l.hp[i], l.coat[i], l.coatAt[i], l.scar[i], l.scabAt[i], l.livor[i], l.order[i], l.bruise[i], l.bruiseAt[i], l.rotSeed[i], l.rotPick[i] });
                keepB.Add(new[] { l.depth[i], l.vein[i] });
            }
        int seed = Random.Range(0, 1000), moved = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int i = y * l.w + x;
                Vector2 rel = new Vector2(x + 0.5f, y + 0.5f) - c;
                float along = Vector2.Dot(rel, d), acrossPx = Vector2.Dot(rel, side);
                float a = Mathf.Abs(acrossPx) / Mathf.Max(0.5f, r);
                if (a >= 1f || along < -1f || along > zone) continue;
                // how far in the skin is pushed here: a smooth bowl, a little uneven
                float bowl = 0.5f + 0.5f * Mathf.Cos(a * Mathf.PI);   // round-bottomed, easing out to the skin at its edge
                float push = depth * bowl * Mathf.Lerp(0.88f, 1.08f, Anatomy.Noise(x / (1.5f * S), y / (1.5f * S), seed));
                if (push < 0.35f) continue;
                if (along < push)
                {
                    // between the old skin and where it's been pushed to: now outside him
                    if (l.baseCol[i].a < 10) continue;
                    l.baseCol[i] = new Color32(0, 0, 0, 0);
                    l.layer[i] = Gone;
                    l.px[i] = new Color32(0, 0, 0, 0);
                    moved++;
                    continue;
                }
                // squeezed: what was at 'from' (deeper toward the old skin) is packed into here
                float from = (along - push) * zone / Mathf.Max(0.01f, zone - push);
                Vector2 q = c + d * from + side * acrossPx;
                int qx = Mathf.Clamp(Mathf.FloorToInt(q.x), 0, l.w - 1), qy = Mathf.Clamp(Mathf.FloorToInt(q.y), 0, l.h - 1);
                int j = qy * l.w + qx;
                if (j == i || !was.TryGetValue(j, out int k)) continue;
                l.baseCol[i] = keepCol[k]; l.layer[i] = keepLayer[k]; l.lvl[i] = keepLvl[k]; l.src[i] = keepSrc[k];
                float[] f = keepF[k];
                l.hp[i] = f[0]; l.coat[i] = f[1]; l.coatAt[i] = f[2]; l.scar[i] = f[3]; l.scabAt[i] = f[4]; l.livor[i] = f[5];
                l.order[i] = f[6]; l.bruise[i] = f[7]; l.bruiseAt[i] = f[8]; l.rotSeed[i] = f[9]; l.rotPick[i] = f[10];
                l.depth[i] = keepB[k][0]; l.vein[i] = keepB[k][1];
                if (l.baseCol[i].a >= 10) l.px[i] = Shade(l, i); else l.px[i] = new Color32(0, 0, 0, 0);
                moved++;
            }
        if (moved > 0)
        {
            // the squashed skin bruises: darkest in the bottom of the dent
            Vector2 floorWorld = ToWorld(l, Mathf.RoundToInt(c.x + d.x * depth), Mathf.RoundToInt(c.y + d.y * depth));
            Bruise(part, floorWorld, radiusPx * 1.2f + depthPx * 0.5f, Mathf.Clamp01(0.5f + depthPx * 0.1f));
            l.dirty = true;
        }
        return moved;
    }

    // A bruise: bleeding under unbroken skin (a hard knock, or over a broken bone)
    public void Bruise(Rigidbody2D part, Vector2 world, float radiusPx, float strength)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return;
        ToPixel(l, world, out int cx, out int cy);
        NearestBody(l, ref cx, ref cy);
        radiusPx *= S;
        int r = Mathf.CeilToInt(radiusPx);
        int seed = Random.Range(0, 1000);
        for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(l.h - 1, cy + r); y++)
            for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(l.w - 1, cx + r); x++)
            {
                int i = y * l.w + x;
                if (l.layer[i] == Gone) continue;
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / Mathf.Max(0.5f, radiusPx);
                float blot = Anatomy.Noise(x / (1.2f * S), y / (1.2f * S), seed);      // blotchy, not speckled
                if (d > 1f || blot < d * 0.5f) continue;
                float k = strength * (1.1f - d) * Mathf.Lerp(0.7f, 1f, blot);
                if (k <= l.bruise[i]) continue;
                l.bruise[i] = Mathf.Clamp01(k);
                l.bruiseAt[i] = Time.time;
                l.px[i] = Shade(l, i);
            }
        l.dirty = true;
    }

    // His breathing: 0 = breathed out, 1 = a deep breath in. The front of his chest moves out a pixel as he breathes in
    public void SetBreath(float k)
    {
        breath = k;
        bool show = false;                       // (the chest no longer visibly moves with his breathing)
        if (show == breathShown) return;
        breathShown = show;
        foreach (Layer l in layers) if (l.breathPx.Count > 0) l.dirty = true;
    }

    // A bone broken across: the part below the break is bent off at an angle. dir +1 bends it forward, -1 back.
    // An open fracture also pushes a splinter of bone out through the skin on the outside of the bend
    public void KinkBone(Rigidbody2D part, Vector2 world, float angleDeg, int dir, bool open)
    {
        Init();
        if (!byBody.TryGetValue(part, out Layer l)) return;
        l.kink = null;
        ToPixel(l, world, out int cx, out int cy);
        int yb = Mathf.Clamp(cy, 3 * S, l.h - 4 * S);
        // A straight slant all the way down (never more than the spare columns allow)
        float tan = Mathf.Min(Mathf.Tan(angleDeg * Mathf.Deg2Rad), (l.pad - 1) / (float)Mathf.Max(1, yb));
        var kink = new int[l.h];
        for (int y = 0; y < yb; y++) kink[y] = Mathf.Clamp(Mathf.RoundToInt(dir * tan * (yb - y)), -(l.pad - 1), l.pad - 1);
        l.kink = kink;
        if (open)
        {
            int bx = -1, lo = int.MaxValue, hi = -1;
            for (int x = 0; x < l.w; x++)
                if (l.baseCol[yb * l.w + x].a >= 10 && FindLevel(l, yb * l.w + x, Bone) >= 0 && TisAt(l, yb * l.w + x, FindLevel(l, yb * l.w + x, Bone)) == Anatomy.T.Bone)
                { lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x); }
            if (hi >= 0) bx = (lo + hi) / 2;
            if (bx >= 0)
            {
                // a splinter as thick as the detail, pushed out past the skin on the outside of the bend, thinning to a point
                int sx = dir > 0 ? -1 : 1;
                for (int row = -S / 2; row <= S / 2; row++)
                {
                    int y = yb + row;
                    if (y < 0 || y >= l.h) continue;
                    int reach = 2 * S - Mathf.Abs(row) * 2, outside = 0;
                    for (int k = 1; k < l.w && outside < reach; k++)
                    {
                        int x = bx + sx * k;
                        if (x < 0 || x >= l.w) break;
                        int i = y * l.w + x;
                        if (l.baseCol[i].a < 10)
                        {
                            l.baseCol[i] = (Color32)boneColor;
                            if (!l.added.Contains(i)) l.added.Add(i);
                            l.extra[i] = ExtraShard;
                            l.lvl[i] = 0;
                            l.layer[i] = Bone; l.hp[i] = skinMuscleBoneToughness.z;
                            l.px[i] = Shade(l, i);
                            outside++;
                        }
                        else SetLayer(l, i, Bone);
                    }
                }
                Coat(l, bx, yb, 3f * S, 0.9f);
            }
        }
        l.dirty = true;
    }

    // How far a point on this part (its own space, facing right) has moved because the bone is bent
    public Vector2 KinkOffset(Rigidbody2D part, Vector2 local)
    {
        if (!byBody.TryGetValue(part, out Layer l) || l.kink == null) return Vector2.zero;
        int y = Mathf.Clamp(Mathf.FloorToInt(local.y * l.ppu + l.pivot.y), 0, l.h - 1);
        return new Vector2(l.kink[y] / l.ppu, 0f);
    }

    // His mouth (the front of his face), for coughing up blood and for what leaks out of a corpse
    public bool MouthPoint(out Vector2 world)
    {
        world = default;
        Layer l = FindLayer("Head");
        if (l == null || !l.sr.enabled) return false;
        int y = Mathf.RoundToInt(l.h * 0.33f);
        for (int x = l.w - 1; x >= 0; x--)
            if (l.layer[y * l.w + x] != Gone) { world = ToWorld(l, x, y); return true; }
        return false;
    }

    private Layer FindLayer(string prefix)
    {
        foreach (Layer l in layers) if (l.rb != null && l.rb.name.StartsWith(prefix)) return l;
        return null;
    }

    // ================= Healing =================
    private readonly List<int> healNow = new List<int>(), scabNow = new List<int>();
    private void HealTick(float step)
    {
        float full = skinMuscleBoneToughness.x;
        foreach (Layer l in layers)
        {
            bool changed = false;
            healNow.Clear(); scabNow.Clear();
            for (int i = 0; i < l.layer.Length; i++)
            {
                if (l.bruise[i] > 0f)
                {
                    if (Alive && Time.time - l.bruiseAt[i] > healTime * 1.6f) l.bruise[i] = 0f;
                    if (l.layer[i] != Gone) l.px[i] = Shade(l, i);
                    changed = true;
                }
                if (!Alive) continue;
                byte ly = l.layer[i];
                if (ly == Scab)
                {
                    // Closes in from the edges: new skin creeps over the scab, a ring at a time
                    if (Time.time - l.scabAt[i] >= healTime * (l.depth[i] >= 2 * S ? 1.6f : 1f) && NextToSkin(l, i)) healNow.Add(i);
                }
                else if (ly == Bone && l.scabAt[i] > 0f && !l.marrowAt && Time.time - l.scabAt[i] >= healTime * 1.2f
                         && (NextToSkin(l, i) || NextTo(l, i, Scab)))
                    scabNow.Add(i);
                else if (ly == Skin && l.hp[i] < full)
                {
                    l.hp[i] = Mathf.Min(full, l.hp[i] + full * step / Mathf.Max(1f, healTime * 0.4f));   // scrapes fade
                    l.px[i] = Shade(l, i);
                    changed = true;
                }
            }
            foreach (int i in healNow)
            {
                l.scar[i] = Mathf.Clamp01(0.25f + 0.22f * l.depth[i] / S);                                 // deeper wounds leave stronger scars
                SetLayer(l, i, Skin);
                changed = true;
            }
            foreach (int i in scabNow) { SetLayer(l, i, Scab); changed = true; }
            if (changed) l.dirty = true;
        }
    }

    // ================= After death =================
    // He's dead: work out what goes first. The face and any open wounds (where insects get in), the belly, then the rest;
    // hands and feet last, and a few patches of skin dry out instead of rotting
    public void Died()
    {
        Init();
        Alive = false;
        decayStarted = true;
        foreach (Layer l in layers) if (!l.prepared) PrepareDecay(l);
    }

    private void PrepareDecay(Layer l)
    {
        l.prepared = true;
        string n = l.rb.name;
        bool head = n.StartsWith("Head"), torso = n.StartsWith("Torso"), pelvis = n.StartsWith("Pelvis");
        bool ends = n.StartsWith("Hand") || n.StartsWith("Foot");
        int w = l.w, h = l.h;
        bool[] nearOpen = NearOpen(l, 2 * S);
        for (int i = 0; i < l.layer.Length; i++)
        {
            if (l.baseCol[i].a < 10) continue;
            int x = i % w, y = i / w;
            float o = l.rotSeed[i] * 0.85f + Anatomy.Hash(x / Mathf.Max(1, S / 2), y / Mathf.Max(1, S / 2), 3) * 0.15f;     // in patches, not speckles
            if (head) o -= 0.25f + (x > l.pad + l.bodyW * 0.6f && y < h * 0.55f ? 0.15f : 0f);
            if ((torso || pelvis) && HasOrgan(l, i)) o -= 0.12f;
            if (ends) o += 0.15f;
            if (nearOpen[i]) o -= 0.3f;
            l.order[i] = Mathf.Max(0f, o);
        }
        l.maggots.Clear();
        if (maggots)
        {
            if (head) AddMaggots(l, l.pad + l.bodyW * 0.8f, h * 0.35f);
            if (torso) { AddMaggots(l, l.pad + l.bodyW * 0.7f, h * 0.25f); AddMaggots(l, l.pad + l.bodyW * 0.5f, h * 0.5f); }
            if (pelvis) AddMaggots(l, l.pad + l.bodyW * 0.7f, h * 0.7f);
            if (l.wounds.Count > 0) { int wi = l.wounds[Random.Range(0, l.wounds.Count)]; AddMaggots(l, wi % w, wi / w); }
        }
        l.frontX = new int[h];
        l.bloatK = new int[h];
        for (int y = 0; y < h; y++)
        {
            l.frontX[y] = -1;
            for (int x = w - 1; x >= 0; x--) if (l.baseCol[y * w + x].a >= 10) { l.frontX[y] = x; break; }
        }
    }

    // Every pixel within r of an open wound (a body pixel that isn't skin any more)
    private static bool[] NearOpen(Layer l, int r)
    {
        int n = l.layer.Length;
        var dist = new int[n];
        var near = new bool[n];
        var q = new Queue<int>();
        for (int i = 0; i < n; i++)
        {
            dist[i] = int.MaxValue;
            if (l.baseCol[i].a >= 10 && l.layer[i] != Skin && l.layer[i] != Scab) { dist[i] = 0; near[i] = true; q.Enqueue(i); }
        }
        while (q.Count > 0)
        {
            int i = q.Dequeue(), x = i % l.w, y = i / l.w, d = dist[i] + 1;
            if (d > r) continue;
            for (int k = 0; k < 4; k++)
            {
                int j = k == 0 ? (x > 0 ? i - 1 : -1) : k == 1 ? (x < l.w - 1 ? i + 1 : -1) : k == 2 ? (y > 0 ? i - l.w : -1) : (y < l.h - 1 ? i + l.w : -1);
                if (j < 0 || dist[j] <= d) continue;
                dist[j] = d; near[j] = true; q.Enqueue(j);
            }
        }
        return near;
    }

    // Maggots gather here, and eat the tissue round them sooner
    private void AddMaggots(Layer l, float x, float y)
    {
        l.maggots.Add(new Vector3(x, y, 0f));
        int cx = Mathf.RoundToInt(x), cy = Mathf.RoundToInt(y), r = 4 * S;
        for (int yy = Mathf.Max(0, cy - r); yy <= Mathf.Min(l.h - 1, cy + r); yy++)
            for (int xx = Mathf.Max(0, cx - r); xx <= Mathf.Min(l.w - 1, cx + r); xx++)
            {
                int j = yy * l.w + xx;
                if (l.order[j] < 5f) l.order[j] = Mathf.Max(0f, l.order[j] - 0.2f);
            }
    }

    // The body has settled: blood sinks to whatever side is lowest now. Where he presses on the ground it can't, so that stays pale
    public void SettleBlood()
    {
        Init();
        var filter = new ContactFilter2D();
        filter.NoFilter();
        filter.useTriggers = false;
        var hits = new List<Collider2D>();
        foreach (Layer l in layers)
        {
            if (!l.rb.simulated || !l.sr.enabled) continue;
            Vector2 down = l.sr.transform.InverseTransformDirection(Vector2.down);
            if (l.sr.flipX) down.x = -down.x;
            down = down.sqrMagnitude > 1e-4f ? down.normalized : Vector2.down;
            float sx = 0f, sy = 0f; int cnt = 0;
            for (int i = 0; i < l.layer.Length; i++) if (l.baseCol[i].a >= 10) { sx += i % l.w; sy += i / l.w; cnt++; }
            if (cnt == 0) continue;
            Vector2 c = new Vector2(sx / cnt, sy / cnt);
            float reach = 0.5f * Mathf.Max(1f, Mathf.Abs(down.x) * l.bodyW + Mathf.Abs(down.y) * l.h);
            float px = 1f / l.ppu;
            for (int i = 0; i < l.layer.Length; i++)
            {
                if (l.baseCol[i].a < 10) continue;
                int x = i % l.w, y = i / l.w;
                float side = Vector2.Dot(new Vector2(x - c.x, y - c.y), down) / reach;     // -1 the top side, 1 the lowest
                float lv = Smooth01(Mathf.InverseLerp(-0.1f, 0.85f, side));
                if (lv > 0.3f && l.depth[i] == 1)
                {
                    hits.Clear();
                    CollisionBubbles.Area(ToWorld(l, x, y) + Vector2.down * px * 1.2f, 0.05f);
                    if (Physics2D.OverlapPoint(ToWorld(l, x, y) + Vector2.down * px * 1.2f, filter, hits) > 0)
                        foreach (Collider2D hc in hits)
                            if (hc.attachedRigidbody == null || hc.attachedRigidbody.bodyType == RigidbodyType2D.Static) { lv = 0f; break; }
                }
                l.livor[i] = lv;
            }
            l.decayAt = -1f;
        }
    }

    // Decomposition, 0 = just died, 1 = a dry skeleton. StickmanController moves it along
    public void SetDecay(float t)
    {
        Init();
        t = Mathf.Clamp01(t);
        if (!decayStarted) Died();
        float before = decay;
        decay = t;
        foreach (Layer l in layers) DecayStep(l, Mathf.Max(t, l.ownDecay));
        Fluids(before, t);
    }

    private void DecayStep(Layer l, float t)
    {
        if (Mathf.Abs(t - l.decayAt) < (S > 1 ? 0.004f : 0.002f)) return;
        l.decayAt = t;
        if (!l.prepared) PrepareDecay(l);
        // Soft tissue liquefies in its own order: skin sloughs to rotting meat, then it's gone and the bones show.
        // Only the hard parts stay: bone, teeth, the far side of the skull and ribcage seen through the gaps
        if (t > 0.3f)
            for (int i = 0; i < l.layer.Length; i++)
            {
                if (l.baseCol[i].a < 10) continue;
                byte ly = l.layer[i];
                if (ly == Gone || (ly == Bone && ly != Scab)) continue;
                float at = 0.32f + 0.4f * l.order[i];
                if (t < at) continue;
                bool through = t >= at + 0.07f;
                int k;
                if (!through)
                {
                    if (ly != Skin && ly != Scab) continue;
                    k = -1;
                    int n = Count(l, i);
                    for (int q = 1; q < n && k < 0; q++) if (TisAt(l, i, q) == Anatomy.T.Muscle) k = q;
                    if (k < 0) k = FindLevel(l, i, Muscle, 1);
                    if (k < 0) k = FindLevel(l, i, Bone, 0);
                }
                else k = FindLevel(l, i, Bone, ly == Scab ? 0 : l.lvl[i]);
                if (ly == Skin && l.coat[i] > 0f) l.coated--;
                if (k < 0) { l.layer[i] = Gone; l.hp[i] = 0f; continue; }
                l.lvl[i] = (byte)k;
                l.layer[i] = KindOf(TisAt(l, i, k));
                l.hp[i] = LevelHp(l, i, k);
            }
        // Old bone dries out and gets brittle: easier to chip, crack and smash
        float brittle = Mathf.Lerp(1f, 0.4f, Smooth01((t - 0.5f) / 0.4f));
        for (int i = 0; i < l.layer.Length; i++)
            if (l.layer[i] == Bone) l.hp[i] = Mathf.Min(l.hp[i], skinMuscleBoneToughness.z * brittle);
        // Bloat: gas swells the belly (and the face), then the belly bursts and it all goes down
        ApplyBloat(l, Smooth01((t - 0.12f) / 0.14f) * (t < 0.31f ? 1f : 0f));
        l.refresh = true; l.refreshAt = 0;                       // recoloured a few parts per frame, so it never hitches
    }

    private void ApplyBloat(Layer l, float amount)
    {
        if (l.frontX == null || l.bloatK == null) return;
        string n = l.rb.name;
        bool torso = n.StartsWith("Torso"), pelvis = n.StartsWith("Pelvis"), head = n.StartsWith("Head");
        if (!torso && !pelvis && !head) return;
        int maxK = head ? S : Mathf.Min(l.pad - 1, 3 * S);
        for (int y = 0; y < l.h; y++)
        {
            int x0 = l.frontX[y];
            if (x0 < 1) continue;
            float fy = y / Mathf.Max(1f, l.h - 1f);
            float prof = torso ? Bell(fy, 0.25f, 0.22f) : pelvis ? Bell(fy, 0.72f, 0.25f) : Bell(fy, 0.4f, 0.15f);
            int k = Mathf.RoundToInt(amount * maxK * prof);
            int cur = l.bloatK[y];
            int e = y * l.w + x0;
            if (k == cur || (k > cur && l.layer[e] == Gone)) continue;
            if (!l.restore.ContainsKey(e)) l.restore[e] = l.baseCol[e];
            Color32 edge = l.restore[e], inner = l.baseCol[e - 1];
            // Shrinking: what swelled out goes again
            for (int j = k + 1; j <= cur; j++)
            {
                int i = e + j;
                if (x0 + j >= l.w) break;
                l.baseCol[i] = new Color32(0, 0, 0, 0);
                l.layer[i] = Gone;
                l.extra.Remove(i);
                l.px[i] = new Color32(0, 0, 0, 0);
            }
            // The skin pushes out: the old edge becomes the inside, a new edge a pixel further out
            for (int j = 0; j <= k; j++)
            {
                int i = e + j;
                if (x0 + j >= l.w) break;
                l.baseCol[i] = j == k ? edge : inner;
                if (j > 0)
                {
                    if (!l.added.Contains(i)) l.added.Add(i);
                    l.extra[i] = ExtraBloat;
                    l.lvl[i] = 0;
                    l.layer[i] = Skin; l.hp[i] = skinMuscleBoneToughness.x;
                    l.depth[i] = 1; l.order[i] = l.order[e];
                }
            }
            if (k == 0) { l.baseCol[e] = edge; l.restore.Remove(e); }
            l.bloatK[y] = k;
        }
    }

    // What leaks out of a corpse: purge from the mouth and nose while it bloats, a burst when the belly gives way,
    // then seepage that stains the ground under him
    private void Fluids(float before, float t)
    {
        BloodSystem bs = BloodSystem.Instance;
        if (bs == null) return;
        if (t > 0.18f && t < 0.42f && Random.value < 0.45f && MouthPoint(out Vector2 m))
        {
            bs.BeginTint(purgeColor);
            bs.Emit(m, Vector2.down * 0.3f + Random.insideUnitCircle * 0.2f, Random.Range(1, 3));
            bs.EndTint();
        }
        Layer tl = FindLayer("Torso");
        if (tl == null || !tl.sr.enabled) return;
        if (!ruptured && before < 0.31f && t >= 0.31f)
        {
            ruptured = true;
            Vector2 at = ToWorld(tl, tl.pad + tl.bodyW - 2, tl.h / 4);
            bs.BeginTint(seepColor);
            bs.Spray(at, Vector2.up, 0.5f, Vector2.zero, 70f);
            bs.Pour(at, 8);
            bs.EndTint();
        }
        if (t > 0.3f && t < 0.72f)
        {
            bs.BeginTint(seepColor);
            bs.Pour(tl.sr.bounds.center, Random.Range(2, 5));
            bs.EndTint();
        }
    }

    // How many maggots each mass should have now; they hatch, grow in number, then leave. Each one moves slowly
    private void CrawlMaggots(Layer l)
    {
        float mg = maggots ? MaggotAmount(Mathf.Max(decay, l.ownDecay)) : 0f;
        int want = 0;
        foreach (Vector3 m in l.maggots) want += Mathf.RoundToInt((1f + 2.5f * mg) * (1f + 2.5f * mg) * 1.1f * mg);
        bool changed = false;
        // Ones on flesh that has gone have nothing to stand on
        for (int k = l.crawlers.Count - 1; k >= 0; k--)
        {
            Vector2Int c = l.crawlers[k];
            if (l.layer[c.y * l.w + c.x] == Gone) { l.crawlers.RemoveAt(k); changed = true; }
        }
        while (l.crawlers.Count > want) { l.crawlers.RemoveAt(l.crawlers.Count - 1); changed = true; }
        for (int tries = 0; l.crawlers.Count < want && tries < want * 4; tries++)
        {
            Vector3 m = l.maggots[Random.Range(0, l.maggots.Count)];
            float r = (1f + 2.5f * mg) * S;
            int x = Mathf.RoundToInt(m.x + Random.Range(-r, r)), y = Mathf.RoundToInt(m.y + Random.Range(-r, r));
            if (x < 0 || y < 0 || x >= l.w || y >= l.h || l.layer[y * l.w + x] == Gone) continue;
            l.crawlers.Add(new Vector2Int(x, y));
            changed = true;
        }
        // A few of them move one pixel each time
        for (int k = 0; k < l.crawlers.Count; k++)
        {
            if (Random.value > 0.2f) continue;
            Vector2Int c = l.crawlers[k];
            int d = Random.Range(0, 4);
            Vector2Int n = new Vector2Int(c.x + (d == 0 ? 1 : d == 1 ? -1 : 0), c.y + (d == 2 ? 1 : d == 3 ? -1 : 0));
            if (n.x < 0 || n.y < 0 || n.x >= l.w || n.y >= l.h || l.layer[n.y * l.w + n.x] == Gone) continue;
            l.crawlers[k] = n;
            changed = true;
        }
        if (changed) l.dirty = true;
    }

    private static float MaggotAmount(float t) => Smooth01((t - 0.22f) / 0.08f) * (1f - Smooth01((t - 0.55f) / 0.13f));

    // ================= What's drawn =================
    // The pixels as they are, plus a bent bone shifted over, his chest on a breath in, and maggots crawling
    private static readonly Color32 Maggot = new Color32(242, 235, 205, 255), MaggotShade = new Color32(214, 204, 168, 255);
    private Color32[] Compose(Layer l)
    {
        float mg = l.crawlers.Count > 0 ? 1f : 0f;
        bool breathe = breathShown && l.breathPx.Count > 0 && Alive;
        if (l.kink == null && mg <= 0f && !breathe) return l.px;
        if (l.disp == null || l.disp.Length != l.px.Length) l.disp = new Color32[l.px.Length];
        if (l.kink == null) System.Array.Copy(l.px, l.disp, l.px.Length);
        else
        {
            System.Array.Clear(l.disp, 0, l.disp.Length);
            for (int y = 0; y < l.h; y++)
            {
                int sh = l.kink[y];
                for (int x = 0; x < l.w; x++)
                {
                    int nx = x + sh;
                    if (nx < 0 || nx >= l.w) continue;
                    Color32 c = l.px[y * l.w + x];
                    if (c.a > 0) l.disp[y * l.w + nx] = c;
                }
            }
        }
        if (breathe)
            foreach (int front in l.breathPx)
            {
                // the front of the chest moves out by a pixel's worth (S of these pixels)
                int y = front / l.w, x0 = front % l.w, back = x0 - 2 * S;
                if (back < 1 || x0 + S >= l.w) continue;
                bool skin = true;
                for (int x = back; x <= x0 && skin; x++) skin = l.layer[y * l.w + x] == Skin;
                if (!skin) continue;
                for (int x = x0; x >= back; x--) l.disp[y * l.w + x + S] = l.px[y * l.w + x];
            }
        // each maggot: a little pale grub, a few pixels long, its head end a shade darker
        int len = Mathf.Max(1, S), thick = Mathf.Max(1, (S + 1) / 2);
        for (int k = 0; k < l.crawlers.Count; k++)
        {
            Vector2Int c = l.crawlers[k];
            bool across = k % 2 == 0;
            for (int a = 0; a < len; a++)
                for (int b = 0; b < thick; b++)
                {
                    if ((a == 0 || a == len - 1) && b > 0 && thick > 1 && len > 2) continue;   // rounded ends
                    int x = c.x + (across ? a : b), y = c.y + (across ? b : a);
                    if (x < 0 || y < 0 || y >= l.h || x >= l.w || l.layer[y * l.w + x] == Gone) continue;
                    int dx = l.kink != null ? l.kink[y] : 0;
                    if (x + dx < 0 || x + dx >= l.w) continue;
                    l.disp[y * l.w + x + dx] = a == 0 || b == thick - 1 && thick > 1 ? MaggotShade : Maggot;
                }
        }
        return l.disp;
    }

    // ================= Pixel <-> world =================
    private void ToPixel(Layer l, Vector2 world, out int x, out int y)
    {
        Vector2 local = l.sr.transform.InverseTransformPoint(world);
        if (l.sr.flipX) local.x = -local.x;
        y = Mathf.FloorToInt(local.y * l.ppu + l.pivot.y);
        x = Mathf.FloorToInt(local.x * l.ppu + l.pivot.x);
        if (l.kink != null && y >= 0 && y < l.h) x -= l.kink[y];      // the lower part of a broken bone is drawn shifted
    }

    private Vector2 ToWorld(Layer l, int x, int y)
    {
        float kx = l.kink != null && y >= 0 && y < l.h ? l.kink[y] : 0f;
        var local = new Vector2((x + kx + 0.5f - l.pivot.x) / l.ppu, (y + 0.5f - l.pivot.y) / l.ppu);
        if (l.sr.flipX) local.x = -local.x;
        return l.sr.transform.TransformPoint(local);
    }

    // Hits land on the outside of a collider; move to the nearest pixel that's actually body
    private static void NearestBody(Layer l, ref int cx, ref int cy)
    {
        cx = Mathf.Clamp(cx, 0, l.w - 1); cy = Mathf.Clamp(cy, 0, l.h - 1);
        if (l.layer[cy * l.w + cx] != Gone) return;
        int best = -1; float bestD = float.MaxValue;
        for (int i = 0; i < l.layer.Length; i++)
        {
            if (l.layer[i] == Gone) continue;
            float d = (i % l.w - cx) * (i % l.w - cx) + (i / l.w - cy) * (i / l.w - cy);
            if (d < bestD) { bestD = d; best = i; }
        }
        if (best >= 0) { cx = best % l.w; cy = best / l.w; }
    }

    // ================= Every frame =================
    private void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        // Trickles run down the body, one pixel at a time, always downhill in the world
        float dt = Time.deltaTime;
        for (int k = trickles.Count - 1; k >= 0; k--)
        {
            Trickle t = trickles[k];
            t.t += dt;
            if (t.t < trickleStep / S) continue;
            t.t = 0f;
            Vector2 down = t.l.sr.transform.InverseTransformDirection(Vector2.down);
            if (t.l.sr.flipX) down.x = -down.x;
            int sx = Mathf.Abs(down.x) > 0.38f ? (down.x > 0f ? 1 : -1) : 0;
            int sy = Mathf.Abs(down.y) > 0.38f ? (down.y > 0f ? 1 : -1) : 0;
            // a thin rivulet that drifts gently to one side and back as it finds its way down the skin
            t.wander = Mathf.Clamp(t.wander + Random.Range(-0.35f, 0.35f), -1f, 1f);
            if (sx == 0 && Random.value < Mathf.Abs(t.wander) * 0.3f) sx = t.wander > 0f ? 1 : -1;
            int nx = t.x + sx, ny = t.y + sy;
            bool onBody = nx >= 0 && ny >= 0 && nx < t.l.w && ny < t.l.h && t.l.layer[ny * t.l.w + nx] != Gone;
            if (!onBody || --t.left <= 0)
            {
                // Runs off the edge: drips to the ground. Runs out of blood: a little bead where it stopped
                if (!onBody && BloodSystem.Instance != null)
                    BloodSystem.Instance.Emit(ToWorld(t.l, t.x, t.y), t.l.rb.linearVelocity * 0.3f, 1);
                if (onBody) Bead(t.l, t.x, t.y);
                trickles.RemoveAt(k);
                continue;
            }
            t.x = nx; t.y = ny;
            // thickest where it starts, thinning as it runs (only the middle pixel is solid; a faint edge some of the way)
            float left01 = t.total > 0 ? (float)t.left / t.total : 1f;
            int wide = S >= 3 && left01 > 0.45f ? 2 : 1;
            CoatAcross(t.l, nx, ny, sx, sy, wide, Mathf.Lerp(0.55f, 0.95f, left01));
        }

        // Fresh blood slowly dries (checked twice a second, it's slow anyway)
        // (overwhelmed 5: one part at a time, the parts taking turns over the half second. All of them at once was a 5 ms
        // frame twice a second in a build)
        dryTimer -= dt;
        if (dryTimer <= 0f && layers.Count > 0)
        using (PerfLog.Section("Skin: drying"))
        {
            dryTimer = 0.5f / layers.Count;
            Layer l = layers[dryNext++ % layers.Count];
            if (l.wet)
            {
                bool stillWet = false;
                for (int i = 0; i < l.coat.Length; i++)
                {
                    if (l.coat[i] <= 0f && l.layer[i] != Muscle) continue;
                    l.px[i] = Shade(l, i);
                    if (Time.time - l.coatAt[i] < dryTime) stillWet = true;
                }
                l.wet = stillWet;
                l.dirty = true;
            }
        }

        // Healing (the living only) and bruises changing colour: slow, once a second
        healTimer -= dt;
        if (healTimer <= 0f) { healTimer = 1f; using (PerfLog.Section("Skin: healing")) HealTick(1f); }

        // Maggots crawl: each one stays where it is and now and then inches over a pixel
        maggotTimer -= dt;
        if (maggotTimer <= 0f)
        {
            maggotTimer = 0.4f;
            using (PerfLog.Section("Skin: maggots")) foreach (Layer l in layers) if (l.maggots.Count > 0 || l.crawlers.Count > 0) CrawlMaggots(l);
        }

        using (PerfLog.Section("Skin: RefreshSome")) RefreshSome(6000);   // (about 2 ms at most in a build; a whole body takes a few frames)
        foreach (Layer l in layers)
        {
            if (l.dirty)
            {
                l.dirty = false;
                Color32[] shown;
                using (PerfLog.Section("Skin: Compose")) shown = Compose(l);
                using (PerfLog.Section("Skin: upload")) { l.tex.SetPixels32(shown); l.tex.Apply(); }
                using (PerfLog.Section("Skin: shape and shadow")) if (ShapeChanged(l, shown)) UpdateShadow(l, shown);
            }
            using (PerfLog.Section("Skin: DepthUpkeep")) DepthUpkeep(l);
        }
    }

    // True when which pixels are showing has changed (a chunk blown off, a bone bent), not just their colours
    private static bool ShapeChanged(Layer l, Color32[] shown)
    {
        int n = shown.Length;
        bool same = true;
        for (int i = 0; i < n && same; i++) same = (shown[i].a > 0 ? (byte)1 : (byte)0) == l.shownA[i];
        if (same) return false;
        for (int i = 0; i < n; i++) l.shownA[i] = shown[i].a > 0 ? (byte)1 : (byte)0;
        return true;
    }

    // ================= Skin texture =================
    // Soft blotches a few pixels across plus a very fine grain, a touch redder in the darker spots, like real skin
    private void AddSkinTexture(Color32[] col, bool[] mask, int w, int h, int seed)
    {
        var rnd = new System.Random(seed);
        int cell = 4 * S;
        int gw = w / cell + 2, gh = h / cell + 2;
        var grid = new float[gw * gh];
        for (int i = 0; i < grid.Length; i++) grid[i] = (float)(rnd.NextDouble() + rnd.NextDouble() - 1.0);
        float amp = 0.045f * skinTexture, grain = 0.012f * skinTexture;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (!mask[i]) continue;
                float gx = (float)x / cell, gy = (float)y / cell;
                int x0 = (int)gx, y0 = (int)gy;
                float fx = gx - x0, fy = gy - y0;
                fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
                float a = Mathf.Lerp(grid[y0 * gw + x0], grid[y0 * gw + x0 + 1], fx);
                float b = Mathf.Lerp(grid[(y0 + 1) * gw + x0], grid[(y0 + 1) * gw + x0 + 1], fx);
                float t = Mathf.Lerp(a, b, fy) * amp + (float)(rnd.NextDouble() * 2.0 - 1.0) * grain;
                Color32 c = col[i];
                col[i] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * (1f + t)), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * (1f + t * 1.25f)), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * (1f + t * 1.3f)), 0, 255), c.a);
            }
    }

    // ================= Depth =================
    // Every part knows which way each pixel of its surface faces: arms, legs and the body are tubes (so where one
    // tube goes into the next there's no seam, they just carry on), the head is a ball, hands and feet are rounded
    // lumps. StickmanLit.shader lights that from one fixed direction in the world, matte, no shine.
    private Texture2D BuildNormals(string part, bool[] mask, int w, int h, int pad, int W, float ownJointY)
    {
        var px = new Color32[w * h];
        var flat = new Color32(128, 128, 255, 255);                // facing you, fully covered, no fade
        for (int i = 0; i < px.Length; i++) px[i] = flat;
        bool tube = part == "UpperArm" || part == "LowerArm" || part == "Thigh" || part == "Shin" || part == "Torso" || part == "Pelvis";
        if (tube)
        {
            // across the tube only: the round ends shade like the tube carrying on into the next part
            float cx = pad + W * 0.5f, hw = Mathf.Max(1f, W * 0.5f);
            for (int x = 0; x < w; x++)
            {
                float u = Mathf.Clamp((x + 0.5f - cx) / hw, -0.97f, 0.97f);
                var c = new Color32((byte)Mathf.RoundToInt((u * 0.5f + 0.5f) * 255f), 128, 255, 255);
                for (int y = 0; y < h; y++) if (mask[y * w + x]) px[y * w + x] = c;
            }
            // the round end going into the part above fades out (alpha = how much of this part shows there)
            if (ownJointY >= 0f && part != "Torso" && part != "Pelvis")
                for (int y = 0; y < h; y++)
                {
                    float along = Mathf.Clamp01((y + 0.5f - ownJointY) / (hw * 0.9f));
                    if (along <= 0f) continue;
                    byte a = (byte)Mathf.RoundToInt((1f - Mathf.Pow(along, 1.5f)) * 255f);
                    for (int x = 0; x < w; x++) if (mask[y * w + x]) px[y * w + x].a = a;
                }
        }
        else
        {
            // a rounded dome over the shape: height from how far inside the edge each pixel is, smoothed
            float[] d = DistanceInside(mask, w, h);
            float R = 1f;
            for (int i = 0; i < d.Length; i++) R = Mathf.Max(R, d[i]);
            var ht = new float[w * h];
            var wt = new float[w * h];
            for (int i = 0; i < ht.Length; i++)
            {
                if (!mask[i]) continue;
                float t = Mathf.Clamp01(d[i] / R);
                ht[i] = R * Mathf.Sqrt(Mathf.Clamp01(1f - (1f - t) * (1f - t)));
                wt[i] = 1f;
            }
            float sig = 0.8f * S;
            Blur(ht, w, h, sig); Blur(wt, w, h, sig);
            for (int i = 0; i < ht.Length; i++) ht[i] = wt[i] > 0.001f ? ht[i] / wt[i] : 0f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (!mask[i]) continue;
                    float gx = (ht[y * w + Mathf.Min(w - 1, x + 1)] - ht[y * w + Mathf.Max(0, x - 1)]) * 0.5f;
                    float gy = (ht[Mathf.Min(h - 1, y + 1) * w + x] - ht[Mathf.Max(0, y - 1) * w + x]) * 0.5f;
                    Vector3 n = new Vector3(-gx, -gy, 0.55f).normalized;
                    px[i] = new Color32((byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 255, 255);
                }
        }
        // smooth edges: how much of each edge pixel the true round outline covers (the stair-steps get partly see-through)
        var cov = new float[w * h];
        for (int i = 0; i < cov.Length; i++) cov[i] = mask[i] ? 1f : 0f;
        Blur(cov, w, h, 0.75f);
        for (int i = 0; i < cov.Length; i++)
            if (mask[i]) px[i].b = (byte)Mathf.RoundToInt(Mathf.Clamp01((cov[i] - 0.2f) / 0.5f) * 255f);
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = part + " normals" };
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    // How far each pixel inside the shape is from its edge (exact, in pixels)
    private static float[] DistanceInside(bool[] mask, int w, int h)
    {
        const float INF = 1e9f;
        var f = new float[w * h];
        for (int i = 0; i < f.Length; i++) f[i] = mask[i] ? INF : 0f;
        int m = Mathf.Max(w, h) + 2;
        var line = new float[m]; var outp = new float[m]; var v = new int[m]; var z = new float[m + 1];
        for (int x = 0; x < w; x++)
        {
            for (int y = 0; y < h; y++) line[y] = f[y * w + x];
            Edt1(line, h, outp, v, z);
            for (int y = 0; y < h; y++) f[y * w + x] = outp[y];
        }
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++) line[x] = f[y * w + x];
            Edt1(line, w, outp, v, z);
            for (int x = 0; x < w; x++) f[y * w + x] = Mathf.Sqrt(outp[x]);
        }
        return f;
    }

    private static void Edt1(float[] f, int n, float[] d, int[] v, float[] z)
    {
        int k = 0; v[0] = 0; z[0] = float.NegativeInfinity; z[1] = float.PositiveInfinity;
        for (int q = 1; q < n; q++)
        {
            float s;
            while (true)
            {
                s = ((f[q] + q * q) - (f[v[k]] + v[k] * v[k])) / (2f * q - 2f * v[k]);
                if (s <= z[k] && k > 0) k--; else break;
            }
            if (s <= z[k]) { v[0] = q; z[0] = float.NegativeInfinity; z[1] = float.PositiveInfinity; k = 0; continue; }
            k++; v[k] = q; z[k] = s; z[k + 1] = float.PositiveInfinity;
        }
        k = 0;
        for (int q = 0; q < n; q++)
        {
            while (z[k + 1] < q) k++;
            d[q] = (q - v[k]) * (q - v[k]) + f[v[k]];
        }
    }

    private static void Blur(float[] a, int w, int h, float sigma)
    {
        int r = Mathf.Max(1, Mathf.CeilToInt(sigma * 2.5f));
        var k = new float[2 * r + 1];
        float sum = 0f;
        for (int i = -r; i <= r; i++) { k[i + r] = Mathf.Exp(-i * i / (2f * sigma * sigma)); sum += k[i + r]; }
        for (int i = 0; i < k.Length; i++) k[i] /= sum;
        var tmp = new float[a.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float acc = 0f;
                for (int i = -r; i <= r; i++) { int xx = x + i; if (xx >= 0 && xx < w) acc += a[y * w + xx] * k[i + r]; }
                tmp[y * w + x] = acc;
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float acc = 0f;
                for (int i = -r; i <= r; i++) { int yy = y + i; if (yy >= 0 && yy < h) acc += tmp[yy * w + x] * k[i + r]; }
                a[y * w + x] = acc;
            }
    }

    private static bool CastsShadow(string name) =>
        name.StartsWith("Head") || name.EndsWith("_Front") && !name.StartsWith("Torso") && !name.StartsWith("Pelvis");
    private static bool IsTrunk(string name) => name.StartsWith("Torso") || name.StartsWith("Pelvis");

    private Shader LitShader => litShader != null ? litShader : Shader.Find("Stickman/Lit");
    private bool DepthOn => roundness > 0f && LitShader != null;

    private void MakeDepth()
    {
        Shader sh = LitShader;
        if (sh != null && litMaterial == null) litMaterial = new Material(sh) { name = "Stickman Lit" };
        if (sh == null && roundness > 0f && !litMissingWarned)
        {
            litMissingWarned = true;
            Debug.LogWarning("[Stickman] StickmanLit.shader isn't in the project, so he's drawn flat. Put it anywhere in Assets.");
        }
        foreach (Layer l in layers)
        {
            l.mpb = new MaterialPropertyBlock();
            Material plain = l.sr.sharedMaterial;
            if (plain != litMaterial && plain != null) plainMaterial = plain;
            if (litMaterial != null) l.sr.sharedMaterial = litMaterial;

            // where shadows can land: on him
            var mgo = new GameObject("Shadow catcher");
            mgo.layer = l.sr.gameObject.layer;
            mgo.transform.SetParent(l.sr.transform, false);
            l.mask = mgo.AddComponent<SpriteMask>();
            l.mask.sprite = l.sr.sprite;
            l.mask.alphaCutoff = 0.5f;

            bool trunk = IsTrunk(l.sr.name);
            if (trunk ? bodyOcclusion <= 0f : castShadows <= 0f || !CastsShadow(l.sr.name)) continue;
            l.shOffset = !trunk;
            l.shBlur = trunk ? 2.5f * S : 0.9f * S;
            l.shAlpha = trunk ? bodyOcclusion : castShadows;
            var sgo = new GameObject("Shadow");
            sgo.layer = l.sr.gameObject.layer;
            sgo.transform.SetParent(l.sr.transform, false);
            l.shtex = new Texture2D(l.w, l.h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = l.tex.name + " shadow" };
            l.shsr = sgo.AddComponent<SpriteRenderer>();
            l.shsr.sharedMaterial = plain;
            l.shsr.sortingLayerID = l.sr.sortingLayerID;
            l.shsr.sortingOrder = l.sr.sortingOrder;              // same order as the part, but further back: over what's behind it, under itself
            l.shsr.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            l.shsr.sprite = Sprite.Create(l.shtex, new Rect(0, 0, l.w, l.h), new Vector2(l.pivot.x / l.w, l.pivot.y / l.h), l.ppu, 0, SpriteMeshType.FullRect);
            UpdateShadow(l, l.px);
        }
    }

    // A soft, blurred copy of the part's shape in a warm dark colour
    private void UpdateShadow(Layer l, Color32[] shown)
    {
        if (l.shsr == null) return;
        int n = shown.Length;
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = shown[i].a > 0 ? 1f : 0f;
        Blur(a, l.w, l.h, l.shBlur);
        // a deep shade of his own skin colour (a fixed reddish shadow looked purple on darker skin)
        Color32 sc = (Color)ShadowColour();
        var px = new Color32[n];
        for (int i = 0; i < n; i++)
            px[i] = new Color32(sc.r, sc.g, sc.b, (byte)Mathf.RoundToInt(Mathf.Clamp01(a[i] * 1.4f) * l.shAlpha * 255f));
        l.shtex.SetPixels32(px);
        l.shtex.Apply();
    }

    private void DepthUpkeep(Layer l)
    {
        bool on = l.sr.enabled;
        Transform t = l.sr.transform;
        float flip = l.sr.flipX ? -1f : 1f;
        if (l.mask != null)
        {
            if (l.mask.enabled != on) l.mask.enabled = on;
            l.mask.transform.localScale = new Vector3(flip, 1f, 1f);   // a mask has no flip of its own
        }
        if (l.shsr != null)
        {
            if (l.shsr.enabled != on) l.shsr.enabled = on;
            if (l.shsr.flipX != l.sr.flipX) l.shsr.flipX = l.sr.flipX;
            // falls away from the light in the world, and sits just behind the part
            Vector2 away = l.shOffset ? -LightDir2D() * (shadowDistance * S / l.ppu) : Vector2.zero;
            l.shsr.transform.position = new Vector3(t.position.x + away.x, t.position.y + away.y, t.position.z + 0.001f);
        }
        if (litMaterial == null || l.mpb == null) return;
        l.sr.GetPropertyBlock(l.mpb);
        l.mpb.SetTexture("_NormalTex", l.ntex);
        l.mpb.SetFloat("_Lit", 1f);
        l.mpb.SetFloat("_Far", l.far && roundness > 0f ? farLimbs : 0f);
        l.mpb.SetFloat("_Dark", SkinDarkness);
        if (l.hinge == null && l.rb != null) l.hinge = l.rb.GetComponent<HingeJoint2D>();   // put back on (revived)
        bool attached = l.hinge != null && l.hinge.enabled && l.hinge.connectedBody != null;
        if (attached)
        {
            SpriteRenderer up = l.hinge.connectedBody.GetComponent<SpriteRenderer>();
            attached = up != null && up.enabled;
        }
        l.mpb.SetFloat("_Soft", attached ? softJoints : 0f);         // a cut-off limb shows its whole end
        l.mpb.SetFloat("_Smooth", smoothEdges ? 1f : 0f);
        l.mpb.SetVector("_TexInfo", new Vector4(l.w, l.h, l.tubeCx, l.tubeHw));
        l.mpb.SetVector("_CreaseA", new Vector4(l.ownJointY, l.tube && attached ? Crease(l.hinge, flip) : 0f, 0f, 0f));
        l.mpb.SetVector("_CreaseB", new Vector4(l.childJointY, l.tube ? Crease(l.childHinge, flip) : 0f, 0f, 0f));
        Vector2 ax = (Vector2)t.right * flip, ay = t.up;
        l.mpb.SetVector("_AxisX", new Vector4(ax.x, ax.y, 0f, 0f));
        l.mpb.SetVector("_AxisY", new Vector4(ay.x, ay.y, 0f, 0f));
        l.sr.SetPropertyBlock(l.mpb);
    }

    // How deep the crease at a joint is (0 to 1), and which side of the drawing it's on (the sign)
    private float Crease(HingeJoint2D hj, float flip)
    {
        if (creases <= 0f || hj == null || !hj.enabled || hj.connectedBody == null) return 0f;
        Rigidbody2D child = hj.attachedRigidbody, parent = hj.connectedBody;
        if (child == null) return 0f;
        float bend = Mathf.DeltaAngle(parent.rotation, child.rotation);
        float depth = Mathf.Clamp01((Mathf.Abs(bend) - 12f) / 55f) * creases;
        return depth * Mathf.Sign(bend) * flip;
    }

    // How dark his skin is: 0 = the palest, 1 = the deepest brown
    private float SkinDarkness => Mathf.Clamp01((0.62f - Luma(SkinTone)) / 0.5f);
    private Color ShadowColour()
    {
        Color t = SkinTone;
        Color deep = new Color(t.r * 0.32f, t.g * 0.22f, t.b * 0.24f, 1f);       // his skin, deeper and a little redder
        return Color.Lerp(deep, new Color(t.r * 0.3f, t.g * 0.26f, t.b * 0.26f, 1f), SkinDarkness);
    }

    private Vector2 LightDir2D()
    {
        float a = lightAngle * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(a), Mathf.Cos(a));
    }

    private void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        // one light for every stickman
        Vector2 d = LightDir2D();
        Vector3 L = new Vector3(d.x * 0.82f, d.y * 0.82f, 0.57f).normalized;
        Shader.SetGlobalVector("_StickLightDir", new Vector4(L.x, L.y, L.z, roundness));
        Shader.SetGlobalVector("_StickShade", new Vector4(shadeTint.r, shadeTint.g, shadeTint.b, 1f));
        Shader.SetGlobalVector("_StickLight", new Vector4(lightTint.r, lightTint.g, lightTint.b, 1f));
        Shader.SetGlobalVector("_StickExtra", new Vector4(skinGlow, bounceLight, edgeShading, 0f));
    }

    private void OnDestroy()
    {
        foreach (Layer l in layers)
        {
            if (l.tex != null) Destroy(l.tex);
            if (l.ntex != null) Destroy(l.ntex);
            if (l.shtex != null) Destroy(l.shtex);
        }
    }
}
