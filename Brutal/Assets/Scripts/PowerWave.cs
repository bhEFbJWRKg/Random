// Big ground impacts (heavy landings, the meteor drop, Neutron Star's release): a shockwave that looks the part.
//  - a crater dug into the voxel floor, with chunks of floor thrown out (the existing data-only debris)
//  - bright rings racing out along the ground, and a ring of pressure that rises and spreads behind them
//  - dust kicked up and thrown outward, drawn in one go (data only, gone in about a second)
//  - the wave front travels: people and things get pushed as it reaches them, not all at once
//  - the camera shakes, less the further away it happened
// Everything is capped (20 people or objects pushed, 200 dust pieces), nothing has a collider.
using System.Collections.Generic;
using UnityEngine;

public static class PowerWave
{
    static Mesh disc;
    public static Mesh RingMesh { get { if (disc == null) disc = WaveRunner.Annulus(0.82f, 1f); return disc; } }   // a flat ring, outer radius 1
    static Mesh full;
    public static Mesh DiscMesh { get { if (full == null) full = WaveRunner.Annulus(0.04f, 1f); return full; } }     // a flat disc, radius 1
    static WaveRunner runner;
    static readonly Color AirDust = new Color(0.78f, 0.76f, 0.72f);

    // the colour of what's at (just inside) a surface: the world's ground, a wall, tree or rock, the arena floor.
    // Dust and bits knocked off it take that colour.
    public static Color SurfaceColour(Vector3 at, Vector3 normal)
    {
        if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
        Vector3 p = at - normal.normalized * 0.08f;
        if (VoxelWorld.ColourAt(p, out Color c)) return c;
        if (VoxelTerrain.Main != null && VoxelTerrain.Main.ColourAt(p, out c)) return c;
        if (VoxelFloor.Main != null && p.y < 0.05f && Mathf.Abs(p.x) < HumanArena.Half && Mathf.Abs(p.z) < HumanArena.Half) return VoxelFloor.Main.Colour;
        return AirDust;
    }
    // dust off a surface: its colour, a little paler
    static Color DustOf(Color c) => Color.Lerp(c, AirDust, 0.3f);
    static WaveRunner R { get { if (runner == null) runner = new GameObject("Shockwaves").AddComponent<WaveRunner>(); return runner; } }

    // at: where it hit; radius: how far the wave reaches; power: how hard it pushes (m/s at the middle);
    // dig: crater radius in metres (0 for none)
    public static void Hit(Vector3 at, float radius, float power, HumanBody self, float dig = 0f)
    {
        Vector3 g = at;
        CollisionBubbles.Ray(at + Vector3.up * 0.5f, Vector3.down, 3f);
        if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out var h, 3f, ~0, QueryTriggerInteraction.Ignore) && HumanBody.BodyOf(h.collider) == null) g = h.point;
        g.y += 0.02f;
        Color ground = SurfaceColour(g, Vector3.up), dustCol = DustOf(ground);
        // the crater, and bits of floor thrown out of it
        if (dig > 0.05f) VoxelWorld.Blast(g + Vector3.up * 0.3f, dig * 0.8f);   // the bottoms of walls, pillars, cover nearby
        if (dig > 0.05f && VoxelFloor.Any)
        {
            VoxelFloor.DigAt(g, dig, dig * 0.45f);
            int n = Mathf.Clamp(Mathf.RoundToInt(dig * 9f), 4, 24);
            for (int i = 0; i < n; i++)
            {
                Vector2 r = Random.insideUnitCircle;
                Vector3 out_ = new Vector3(r.x, 0f, r.y);
                float s = Random.Range(0.06f, 0.16f) * Mathf.Clamp(dig, 0.6f, 2f);
                HumanDebris.Wood(g + out_ * dig * 0.5f + Vector3.up * 0.1f, out_ * Random.Range(3f, 8f) + Vector3.up * Random.Range(4f, 9f),
                                 new Vector3(s, s * 0.7f, s * 0.9f), Random.rotation, ground * Random.Range(0.85f, 1.05f));
            }
        }
        // rings: a sharp bright one in front, a softer wider one just behind, and the rising pressure band
        float speed = Mathf.Max(14f, radius * 4f);
        float life = radius / speed;
        R.Ring(g, 0.3f, radius, life, new Color(1f, 0.97f, 0.9f, 0.85f), 0.07f, 0f, false);
        R.Ring(g, 0.2f, radius * 1.15f, life * 1.3f, new Color(0.85f, 0.83f, 0.8f, 0.45f), 0.22f, 0.07f, false);
        R.Ring(g, 0.4f, radius * 0.9f, life * 1.1f, new Color(1f, 1f, 1f, 0.35f), Mathf.Clamp(power * 0.05f, 0.3f, 1.4f), 0.02f, true);
        // dust
        int dust = Mathf.Clamp(Mathf.RoundToInt(radius * 16f), 24, 120);
        for (int i = 0; i < dust; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            R.Dust(g + d * Random.Range(0.1f, 0.6f) + Vector3.up * 0.05f,
                   d * Random.Range(0.5f, 1.2f) * speed * 0.6f + Vector3.up * Random.Range(1.5f, 4f) * Mathf.Clamp(power / 8f, 0.6f, 2f),
                   Random.Range(0.6f, 1.3f), Random.Range(0.05f, 0.14f), dustCol, g.y);
        }
        // the wave front: everything gets its push when the front reaches it
        PowerFx.Near(g, radius, self);
        foreach (var hb in PowerFx.People)
        {
            Vector3 d = hb[Bone.Pelvis].t.position - g; float dist = d.magnitude; d.y = 0f;
            float k = 1f - Mathf.Clamp01(dist / radius);
            Vector3 v = ((d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward) + Vector3.up * 0.45f) * power * (0.35f + 0.65f * k);
            var who = hb;
            R.Later(dist / speed, () => { if (who != null) { PowerFx.Launch(who, v); if (k > 0.2f) PowerFx.Knock(who); } });
        }
        foreach (var rb in PowerFx.Things)
        {
            Vector3 d = rb.worldCenterOfMass - g; float dist = d.magnitude;
            float k = 1f - Mathf.Clamp01(dist / radius);
            Vector3 v = ((d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.up) + Vector3.up * 0.4f) * power * (0.4f + 0.6f * k);
            var body = rb;
            R.Later(dist / speed, () => { if (body != null && !PowerFx.TimeFrozen.Contains(body)) { CorpseFreeze.Wake(body); body.AddForce(v, ForceMode.VelocityChange); } });
        }
        if (HumanCamera.Main != null) HumanCamera.Main.Shake(Mathf.Clamp(power / 12f, 0.2f, 1.4f), g);
    }

    // A hit landing on something (a punch): dust bursting off it, a small ring of air spreading over the surface, and
    // a camera kick, all as big as the hit (k 1 a normal punch, 3 a huge one).
    public static void Impact(Vector3 at, Vector3 normal, float k)
    {
        if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
        var rot = Quaternion.FromToRotation(Vector3.up, normal);
        R.Ring(at + normal * 0.02f, 0.05f, 0.35f * k, 0.18f, new Color(1f, 0.97f, 0.9f, 0.7f), 0.06f, 0f, false, rot);
        R.Ring(at + normal * 0.02f, 0.05f, 0.6f * k, 0.28f, new Color(0.85f, 0.83f, 0.8f, 0.35f), 0.15f, 0.04f, false, rot);
        int dust = Mathf.Clamp(Mathf.RoundToInt(8f * k), 6, 30);
        Color dc = DustOf(SurfaceColour(at, normal));
        float floor = at.y - 2f;
        CollisionBubbles.Ray(at + Vector3.up * 0.3f, Vector3.down, 4f);
        if (Physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out var gh, 4f, ~0, QueryTriggerInteraction.Ignore)) floor = gh.point.y;
        for (int i = 0; i < dust; i++)
        {
            Vector3 d = (normal * Random.Range(0.4f, 1f) + Random.insideUnitSphere * 0.8f).normalized;
            R.Dust(at + normal * 0.03f, d * Random.Range(2f, 5f) * k, Random.Range(0.25f, 0.55f), Random.Range(0.03f, 0.07f) * Mathf.Sqrt(k), dc, floor);
        }
        if (HumanCamera.Main != null) HumanCamera.Main.Shake(Mathf.Clamp(0.08f * k, 0.06f, 0.5f), at);
    }

    // a crater knocked into a wall, pillar or the floor where something hit it (radius metres)
    public static void Crater(Vector3 at, Vector3 normal, float radius, Collider what)
    {
        if (radius <= 0.01f) return;
        bool floor = VoxelFloor.IsGround(what);
        if (floor) VoxelFloor.DigAt(at, radius * 1.4f, radius * 0.55f);
        else VoxelWorld.Blast(at - normal * radius * 0.35f, radius);
    }

    // just a few cubes knocked out (2 to 4), no rim, no cracks: a light hit
    public static void Knock(Vector3 at, Vector3 normal, int cubes, Collider what)
    {
        bool floor = VoxelFloor.IsGround(what);
        if (floor) VoxelFloor.PitAt(at, cubes);
        else VoxelWorld.Blast(at - normal * VoxelWorld.H * 0.5f, VoxelWorld.H * (0.6f + 0.25f * cubes));
    }

    // drawn rings and dust, and pushes waiting for the wave front
    public class WaveRunner : MonoBehaviour
    {
        class RingFx { public Vector3 at; public float r0, r1, life, t, height, lift; public Color col; public bool band; public Quaternion rot = Quaternion.identity; }
        class Speck { public Vector3 p, v; public float life, t, size, floor; public Color col; }
        class Wait { public float at; public System.Action act; }
        readonly List<RingFx> rings = new List<RingFx>();
        readonly List<Speck> dust = new List<Speck>();
        readonly List<Wait> waits = new List<Wait>();
        Matrix4x4[] mats = new Matrix4x4[256];
        readonly List<Color> drawn = new List<Color>();
        readonly MaterialPropertyBlock[] dmpbs = new MaterialPropertyBlock[8];
        MaterialPropertyBlock mpb, dmpb;
        static Mesh ringMesh, bandMesh;

        public void Ring(Vector3 at, float r0, float r1, float life, Color col, float height, float lift, bool band) => Ring(at, r0, r1, life, col, height, lift, band, Quaternion.identity);
        public void Ring(Vector3 at, float r0, float r1, float life, Color col, float height, float lift, bool band, Quaternion rot)
        {
            if (rings.Count >= 24) rings.RemoveAt(0);
            rings.Add(new RingFx { at = at, r0 = r0, r1 = r1, life = Mathf.Max(0.05f, life), col = col, height = height, lift = lift, band = band, rot = rot });
        }
        public void Dust(Vector3 p, Vector3 v, float life, float size, Color col, float floor)
        {
            if (dust.Count >= 200) dust.RemoveAt(0);
            dust.Add(new Speck { p = p, v = v, life = life, size = size, col = col, floor = floor });
        }
        public void Later(float seconds, System.Action act) => waits.Add(new Wait { at = Time.time + seconds, act = act });

        void FixedUpdate()
        {
            for (int i = waits.Count - 1; i >= 0; i--) if (Time.time >= waits[i].at) { var w = waits[i]; waits.RemoveAt(i); w.act(); }
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (ringMesh == null) { ringMesh = Annulus(0.82f, 1f); bandMesh = Band(); }
            if (mpb == null) { mpb = new MaterialPropertyBlock(); dmpb = new MaterialPropertyBlock(); }
            for (int i = rings.Count - 1; i >= 0; i--)
            {
                var r = rings[i]; r.t += dt;
                float k = r.t / r.life;
                if (k >= 1f) { rings.RemoveAt(i); continue; }
                float rad = Mathf.Lerp(r.r0, r.r1, 1f - (1f - k) * (1f - k));     // fast out, slowing
                var c = r.col; c.a *= (1f - k) * (1f - k * 0.3f);
                mpb.SetColor("_Color", c); mpb.SetFloat("_Rim", r.band ? 1f : 0f); mpb.SetFloat("_Add", 1f);
                var rp = new RenderParams(PowerFx.Mat) { matProps = mpb };
                if (r.band) Graphics.RenderMesh(rp, bandMesh, 0, Matrix4x4.TRS(r.at, r.rot, new Vector3(rad, r.height * (1f - k * 0.5f), rad)));
                else Graphics.RenderMesh(rp, ringMesh, 0, Matrix4x4.TRS(r.at + r.rot * Vector3.up * r.lift * k, r.rot, new Vector3(rad, 1f, rad)));
            }
            // moved, then drawn a colour at a time (one draw per colour of dust about)
            for (int i = dust.Count - 1; i >= 0; i--)
            {
                var s = dust[i]; s.t += dt;
                if (s.t >= s.life) { dust.RemoveAt(i); continue; }
                s.v *= 1f - 2.2f * dt;                     // air slows it
                s.v += Physics.gravity * 0.35f * dt;       // dust drifts down slowly
                s.p += s.v * dt;
                if (s.p.y < s.floor + 0.02f) { s.p.y = s.floor + 0.02f; s.v.y = 0f; }
            }
            drawn.Clear();
            for (int first = 0; first < dust.Count; first++)
            {
                Color col = dust[first].col;
                if (drawn.Contains(col)) continue;
                drawn.Add(col);
                int n = 0;
                for (int i = first; i < dust.Count; i++)
                {
                    var s = dust[i];
                    if (s.col != col) continue;
                    float grow = s.size * (1f + s.t * 2.5f) * (1f - s.t / s.life);
                    if (n < mats.Length && PowerFx.Visible(s.p, 0.5f)) mats[n++] = Matrix4x4.TRS(s.p, Quaternion.Euler(s.t * 200f + i * 37f, i * 53f, 0f), Vector3.one * grow);
                }
                if (n == 0) continue;
                var mp = dmpbs[(drawn.Count - 1) % dmpbs.Length] ?? (dmpbs[(drawn.Count - 1) % dmpbs.Length] = new MaterialPropertyBlock());
                mp.SetColor("_Color", new Color(col.r, col.g, col.b, 0.8f)); mp.SetFloat("_Rim", 0.4f); mp.SetFloat("_Add", 0f);
                Graphics.RenderMeshInstanced(new RenderParams(PowerFx.Mat) { matProps = mp }, PowerFx.Cube, 0, mats, n);
            }
        }

        // a flat ring lying on the ground (inner to outer radius, outer = 1)
        public static Mesh Annulus(float inner, float outer)
        {
            const int seg = 48;
            var V = new Vector3[seg * 2 + 2]; var N = new Vector3[V.Length]; var T = new int[seg * 6];
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg; Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                V[i * 2] = d * inner; V[i * 2 + 1] = d * outer; N[i * 2] = N[i * 2 + 1] = Vector3.up;
            }
            for (int i = 0; i < seg; i++) { int b = i * 2, t = i * 6; T[t] = b; T[t + 1] = b + 1; T[t + 2] = b + 2; T[t + 3] = b + 2; T[t + 4] = b + 1; T[t + 5] = b + 3; }
            var m = new Mesh { name = "Shock ring" }; m.vertices = V; m.normals = N; m.triangles = T; m.RecalculateBounds();
            return m;
        }
        // an upright band (radius 1, height 1, opening upward a little like a splash)
        static Mesh Band()
        {
            const int seg = 48;
            var V = new Vector3[(seg + 1) * 2]; var N = new Vector3[V.Length]; var T = new int[seg * 6];
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg; Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                V[i * 2] = d; V[i * 2 + 1] = d * 1.12f + Vector3.up; N[i * 2] = N[i * 2 + 1] = d;
            }
            for (int i = 0; i < seg; i++) { int b = i * 2, t = i * 6; T[t] = b; T[t + 1] = b + 1; T[t + 2] = b + 2; T[t + 3] = b + 2; T[t + 4] = b + 1; T[t + 5] = b + 3; }
            var m = new Mesh { name = "Shock band" }; m.vertices = V; m.normals = N; m.triangles = T; m.RecalculateBounds();
            return m;
        }
    }
}
