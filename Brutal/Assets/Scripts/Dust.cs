// DUST: puffs of powder knocked off a hit (earth, sand, brick, plaster, concrete...: Matter's dust and dustColour).
// Just data, drawn all together with GPU instancing (Dust.shader: soft round puffs facing you). They burst out of the
// surface, spread, slow in the air, drift down a little and fade over a second or two. Capped, so a big blast can't
// make thousands.
using UnityEngine;

public class Dust : MonoBehaviour
{
    struct P { public Vector3 pos, vel; public float age, life, size, grow; public Color col; }
    const int Max = 900;
    readonly P[] puffs = new P[Max];
    int count;
    static Dust inst;
    Material mat; Mesh quad;
    readonly Matrix4x4[] m = new Matrix4x4[Max];
    readonly Vector4[] cols = new Vector4[Max];
    MaterialPropertyBlock props;   // (made in Awake: Unity won't make one in a field initializer)
    void Awake() => props = new MaterialPropertyBlock();

    static Dust Get()
    {
        if (inst == null) inst = new GameObject("Dust").AddComponent<Dust>();
        return inst;
    }

    // a puff of `amount` (about 1: a bullet's) off a surface at `at` (n: out of it), in this colour
    public static void Puff(Vector3 at, Vector3 n, Color col, float amount)
    {
        if (amount <= 0.01f || col.a <= 0f) return;
        var s = Get();
        int k = Mathf.Clamp(Mathf.RoundToInt(3f * amount), 1, 40);
        for (int i = 0; i < k; i++)
        {
            if (s.count >= Max) { int j = Random.Range(0, Max); s.puffs[j] = s.puffs[--s.count]; }   // (full: an old one makes room)
            float big = Mathf.Sqrt(amount);
            Vector3 v = n * Random.Range(0.4f, 1.8f) * big + Random.insideUnitSphere * 0.9f * big + Vector3.up * 0.3f;
            float shade = Random.Range(0.85f, 1.1f);
            s.puffs[s.count++] = new P
            {
                pos = at + n * 0.03f + Random.insideUnitSphere * 0.05f, vel = v, life = Random.Range(0.9f, 2.2f),
                size = Random.Range(0.08f, 0.16f) * Mathf.Clamp(big, 0.7f, 3f), grow = Random.Range(0.25f, 0.6f) * Mathf.Clamp(big, 1f, 3f),
                col = new Color(col.r * shade, col.g * shade, col.b * shade, Mathf.Clamp(0.35f + 0.15f * big, 0.35f, 0.7f))
            };
        }
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        for (int i = count - 1; i >= 0; i--)
        {
            var p = puffs[i];
            p.age += dt;
            if (p.age >= p.life) { puffs[i] = puffs[--count]; continue; }
            p.vel *= 1f - Mathf.Min(1f, 3.5f * dt);           // (air slows powder fast)
            p.vel.y -= 0.35f * dt;                              // (and it settles slowly)
            p.pos += p.vel * dt;
            p.size += p.grow * dt;
            puffs[i] = p;
        }
        Draw();
    }

    void Draw()
    {
        if (count == 0) return;
        var cam = Camera.main; if (cam == null) return;
        if (mat == null)
        {
            var sh = Shader.Find("Human/Dust");
            if (sh == null || !sh.isSupported) return;
            mat = new Material(sh) { name = "Dust", enableInstancing = true };
        }
        if (quad == null) quad = Quad();
        var face = cam.transform.rotation;
        int n = 0;
        for (int i = 0; i < count && n < 1023; i++)
        {
            var p = puffs[i];
            float t = p.age / p.life;
            m[n] = Matrix4x4.TRS(p.pos, face, Vector3.one * p.size);
            var c = p.col; c.a *= Mathf.Clamp01(t * 8f) * (1f - t) * (1f - t);   // (in fast, out slowly)
            cols[n] = c;
            n++;
        }
        props.SetVectorArray("_Col", cols);
        Graphics.RenderMeshInstanced(new RenderParams(mat) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, worldBounds = new Bounds(Vector3.zero, Vector3.one * 4000f), matProps = props }, quad, 0, m, n);
    }

    static Mesh Quad()
    {
        var q = new Mesh { name = "Dust puff" };
        q.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
        q.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        q.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        q.RecalculateBounds();
        return q;
    }

    void OnDestroy() { if (mat != null) Destroy(mat); if (quad != null) Destroy(quad); }
}
