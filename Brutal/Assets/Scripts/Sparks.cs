// Sparks: hot little streaks thrown off metal scraping along something (Density's iron, Regeneration's hardened armour,
// see HumanGore.Rub). Just data, drawn all together with GPU instancing (Spark.shader: additive, white-hot cooling to
// orange and red). They fly off the surface, fall, skip once off the floor they came from, and die out in under a second.
using System.Collections.Generic;
using UnityEngine;

public class Sparks : MonoBehaviour
{
    struct S { public Vector3 pos, vel; public float age, life, floorY; public bool floor, bounced; }
    const int Max = 1500;
    readonly S[] sparks = new S[Max];
    int count;
    static Sparks inst;
    Material mat; Mesh mesh;
    readonly Matrix4x4[][] m = { new Matrix4x4[1023], new Matrix4x4[1023] };
    readonly float[][] heat = { new float[1023], new float[1023] };
    readonly MaterialPropertyBlock[] props = new MaterialPropertyBlock[2];   // (made in Awake: Unity won't make them in a field initializer)
    void Awake() { for (int b = 0; b < props.Length; b++) props[b] = new MaterialPropertyBlock(); }
    readonly int[] nb = new int[2];

    static Sparks Get()
    {
        if (inst == null) inst = new GameObject("Sparks").AddComponent<Sparks>();
        return inst;
    }

    // n sparks off a surface at `at` (n: the way out of the surface), scraping along `along` (m/s)
    public static void Scrape(Vector3 at, Vector3 n, Vector3 along, int count)
    {
        if (count <= 0) return;
        var s = Get();
        bool floor = n.y > 0.5f;
        for (int i = 0; i < count && s.count < Max; i++)
        {
            Vector3 v = along * Random.Range(0.3f, 1.1f) + n * Random.Range(0.6f, 3f) + Random.insideUnitSphere * 1.6f;
            s.sparks[s.count++] = new S { pos = at + n * 0.01f, vel = v, life = Random.Range(0.25f, 0.75f), floorY = at.y, floor = floor };
        }
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        Vector3 g = Physics.gravity;
        for (int i = count - 1; i >= 0; i--)
        {
            var p = sparks[i];
            p.age += dt;
            if (p.age >= p.life) { sparks[i] = sparks[--count]; continue; }
            p.vel += g * dt; p.vel *= 1f - 1.2f * dt;
            p.pos += p.vel * dt;
            // a skip off the floor it came from (once), then it's spent
            if (p.floor && p.pos.y < p.floorY && p.vel.y < 0f)
            {
                if (p.bounced) { sparks[i] = sparks[--count]; continue; }
                p.pos.y = p.floorY; p.vel.y = -p.vel.y * 0.35f; p.vel.x *= 0.6f; p.vel.z *= 0.6f; p.bounced = true;
            }
            sparks[i] = p;
        }
        Draw();
    }

    void Draw()
    {
        if (count == 0) return;
        if (mat == null)
        {
            var sh = Shader.Find("Human/Spark");
            if (sh == null || !sh.isSupported) return;
            mat = new Material(sh) { name = "Sparks", enableInstancing = true };
        }
        mesh ??= BloodFX.DropMesh();
        nb[0] = 0; nb[1] = 0;
        for (int i = 0; i < count; i++)
        {
            var p = sparks[i];
            int b = nb[0] < 1023 ? 0 : 1;
            if (nb[b] >= 1023) break;
            float sp = p.vel.magnitude;
            var rot = sp > 0.01f ? Quaternion.LookRotation(p.vel / sp) : Quaternion.identity;
            float t = p.age / p.life;
            float w = 0.006f * (1f - 0.5f * t), len = Mathf.Clamp(sp * 0.025f, 0.01f, 0.12f);   // (a streak along its flight)
            m[b][nb[b]] = Matrix4x4.TRS(p.pos - p.vel * 0.0125f, rot, new Vector3(w, w, len));
            heat[b][nb[b]] = 1f - t;
            nb[b]++;
        }
        var bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
        for (int b = 0; b < 2; b++)
        {
            if (nb[b] == 0) continue;
            props[b].SetFloatArray("_Heat", heat[b]);
            Graphics.RenderMeshInstanced(new RenderParams(mat) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false, worldBounds = bounds, matProps = props[b] }, mesh, 0, m[b], nb[b]);
        }
    }

    void OnDestroy() { if (mat != null) Destroy(mat); }
}
