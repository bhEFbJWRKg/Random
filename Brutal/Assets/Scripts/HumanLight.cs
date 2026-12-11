// Feeds the Human/LowPoly shader its light: one world light from the scene's sun, and sky and ground fill. The sun's
// shadows come from URP's shadow map (the graphics settings, F2, set how far and how sharp).
using System.Collections.Generic;
using UnityEngine;

public class HumanLight : MonoBehaviour
{
    public Color sky = new Color(0.46f, 0.50f, 0.58f);
    public Color ground = new Color(0.30f, 0.26f, 0.22f);
    static readonly List<HumanBody> bodies = new List<HumanBody>();
    static HumanLight inst;
    Light sun;

    public static void Register(HumanBody b)
    {
        if (!bodies.Contains(b)) bodies.Add(b);
        BloodFX.Ensure();
        if (inst == null) { inst = FindAnyObjectByType<HumanLight>(); if (inst == null) inst = new GameObject("Human Light").AddComponent<HumanLight>(); }
    }
    public static void Unregister(HumanBody b) { bodies.Remove(b); }

    // the grass parts round people walking through it: the 6 nearest the camera, by their feet (and their hips, so
    // someone lying in it flattens it too)
    static readonly Vector4[] push = new Vector4[6];
    static readonly float[] pushD = new float[6];
    void PushGrass()
    {
        var cam = Camera.main;
        int n = 0;
        if (cam != null && VoxelTerrain.GrassDensity > 0f)
        {
            Vector3 c = cam.transform.position;
            foreach (var b in bodies)
            {
                if (b == null) continue;
                for (int w = 0; w < 3; w++)
                {
                    var part = b[w == 0 ? Bone.FootL : w == 1 ? Bone.FootR : Bone.Pelvis];
                    if (part == null || part.t == null) continue;
                    Vector3 p = part.t.position;
                    float d = (p - c).sqrMagnitude;
                    if (d > 60f * 60f) continue;
                    // kept sorted, nearest first; the furthest drops off the end
                    int at = n < push.Length ? n++ : push.Length;
                    while (at > 0 && pushD[at - 1] > d) { if (at < push.Length) { push[at] = push[at - 1]; pushD[at] = pushD[at - 1]; } at--; }
                    if (at < push.Length) { push[at] = new Vector4(p.x, p.y - (w == 2 ? 0.6f : 0.1f), p.z, w == 2 ? 1.0f : 0.75f); pushD[at] = d; }
                }
            }
        }
        Shader.SetGlobalVectorArray("_HL_Push", push);
        Shader.SetGlobalFloat("_HL_PushN", n);
    }

    void LateUpdate()
    {

        using var perf = PerfLog.Time(this, "LateUpdate");
        if (sun == null || !sun.isActiveAndEnabled)
        {
            sun = RenderSettings.sun;
            if (sun == null) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
        }
        Vector3 dir = sun != null ? -sun.transform.forward : new Vector3(0.35f, 0.85f, 0.25f).normalized;
        Color col = sun != null ? sun.color * sun.intensity : new Color(1f, 0.96f, 0.9f);
        Shader.SetGlobalVector("_HL_Dir", new Vector4(dir.x, dir.y, dir.z, 0f));
        Shader.SetGlobalColor("_HL_Col", col);
        Shader.SetGlobalColor("_HL_Sky", sky);
        Shader.SetGlobalColor("_HL_Gnd", ground);
        PushGrass();

    }
}
