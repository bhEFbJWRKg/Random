// F10: a check of how his look is being drawn, written to the Console and to a file (diag.txt, the path is printed).
// It looks at the things that decide what the body shader shows: which shader is loaded (and whether there is more
// than one called Human/LowPoly), what the render pipeline is doing, and what settings the player's parts and the
// slime puddles are actually being drawn with. Send the file to find out why a look isn't showing.
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

public static class HumanDiag
{
    public static void Run(HumanBody b)
    {
        var s = new StringBuilder();
        s.AppendLine("=== HumanDiag " + HumanSandbox.Build + " ===");
        s.AppendLine("Unity " + Application.unityVersion + ", " + SystemInfo.graphicsDeviceType + ", instancing " + SystemInfo.supportsInstancing);
        var rp = GraphicsSettings.currentRenderPipeline;
        s.AppendLine("pipeline: " + (rp != null ? rp.name + " (" + rp.GetType().Name + ")" : "built-in"));
        s.AppendLine("SRP batcher: " + GraphicsSettings.useScriptableRenderPipelineBatching);
        if (rp != null)
        {
            // Unity 6's GPU Resident Drawer draws renderers its own way and can skip per-object settings
            foreach (var name in new[] { "gpuResidentDrawerMode", "gpuResidentDrawerEnableOcclusionCullingInCameras", "supportsDynamicBatching" })
            {
                var pr = rp.GetType().GetProperty(name);
                if (pr != null) s.AppendLine("  " + name + ": " + pr.GetValue(rp));
            }
        }
        // the shader
        var sh = Shader.Find("Human/LowPoly");
        int copies = 0;
        foreach (var x in Resources.FindObjectsOfTypeAll<Shader>()) if (x.name == "Human/LowPoly") copies++;
        s.AppendLine("Human/LowPoly found: " + (sh != null) + ", copies loaded: " + copies + (copies > 1 ? "   <<< MORE THAN ONE: an old copy may be the one in use" : ""));
        if (sh != null)
        {
            s.AppendLine("  supported " + sh.isSupported + ", passes " + sh.passCount + ", properties " + sh.GetPropertyCount());
            foreach (var p in new[] { "_Skin", "_Goo", "_Bend", "_FxCol", "_FxGlow", "_BoneMat", "_Tint", "_Inflate" })
                s.AppendLine("  has " + p + ": " + (sh.FindPropertyIndex(p) >= 0));
        }
        var goosh = Shader.Find("Human/Goo"); int gcopies = 0;
        foreach (var x in Resources.FindObjectsOfTypeAll<Shader>()) if (x.name == "Human/Goo") gcopies++;
        s.AppendLine("Human/Goo found: " + (goosh != null) + ", copies " + gcopies + (goosh != null ? ", supported " + goosh.isSupported : ""));
        // the shared body material
        var m = HumanBody.SharedMaterial();
        s.AppendLine("body material: " + (m != null ? m.name + ", shader " + (m.shader != null ? m.shader.name : "none") + (m.shader == sh ? " (the one found)" : " (NOT the one found)") + ", instancing " + m.enableInstancing + ", queue " + m.renderQueue : "none"));
        if (m != null) s.AppendLine("  material values: _Goo " + m.GetFloat("_Goo") + ", _Bend " + Val(m, "_Bend") + ", _BoneMat " + Val(m, "_BoneMat") + ", _FxCol " + m.GetColor("_FxCol"));
        var goo = Melt.GooMaterial();
        s.AppendLine("puddle (goo) material: " + (goo != null ? goo.name + ", shader " + (goo.shader != null ? goo.shader.name : "none") + ", _Goo " + goo.GetFloat("_Goo") + ", instancing " + goo.enableInstancing : "none"));
        s.AppendLine("slime material: " + (SlimeLook.Mat != null ? SlimeLook.Mat.shader.name + ", instancing " + SlimeLook.Mat.enableInstancing : "none"));
        // his parts: what each is actually drawn with
        if (b != null && b.parts != null)
        {
            var blk = new MaterialPropertyBlock();
            foreach (var id in new[] { Bone.Chest, Bone.UpperArmR, Bone.LowerArmR, Bone.HandR })
            {
                var p = b[id];
                if (p == null || p.rends == null) continue;
                int on = 0; foreach (var r in p.rends) if (r != null && r.enabled) on++;
                var r0 = p.rends.Length > 0 ? p.rends[0] : null;
                s.AppendLine(id + ": " + p.rends.Length + " renderers (" + on + " on), severed " + p.severed);
                if (r0 == null) continue;
                s.AppendLine("  material " + (r0.sharedMaterial != null ? r0.sharedMaterial.name + " / " + r0.sharedMaterial.shader.name : "none") + ", has block " + r0.HasPropertyBlock() + ", bounds " + r0.bounds.center + " size " + r0.bounds.size);
                r0.GetPropertyBlock(blk);
                s.AppendLine("  drawn with: _FxCol " + blk.GetColor("_FxCol") + ", _FxGlow " + blk.GetColor("_FxGlow") + ", _Bend " + blk.GetFloat("_Bend") + ", _Skin " + blk.GetColor("_Skin"));
                s.AppendLine("  its own record: fx " + p.fxCol + " / " + p.fxGlow + ", block is the part's: " + (p.block != null));
                if (id == Bone.Chest) s.AppendLine("  static batching " + r0.isPartOfStaticBatch + ", shadow " + r0.shadowCastingMode + ", layer " + r0.gameObject.layer);
            }
        }
        string path = System.IO.Path.Combine(Application.persistentDataPath, "diag.txt");
        try { System.IO.File.WriteAllText(path, s.ToString()); } catch { }
        Debug.Log(s.ToString());
        Debug.Log("HumanDiag written to " + path);
    }
    static string Val(Material m, string p) => m.HasProperty(p) ? m.GetFloat(p).ToString() : "(no such property)";
}
