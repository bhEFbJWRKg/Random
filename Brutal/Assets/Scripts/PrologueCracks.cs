// THE CRACKS (Scene 1): the simulation glitching. They start after 25 active seconds and come more and more often
// the longer he plays (one every 35 seconds or so at first, one every 7 by the end), only while the clock is running.
//
//  - Missing texture: the next time he turns round, a tree in front of him is plain pink (Unity's missing-material
//    look) for half a second.
//  - Doctors: faint voices of doctors talking about him, muffled as if through the pod glass. Put the recordings in
//    Assets/Resources/Sounds/Doctors (any number, one is picked at random). With none there, a note shows instead.
//  - Jitters: the game stutters, a few short freezes in a row, and the camera jolts.
//  - Air teleport: a white flash and he's 25 m up in the air, falling. 1.5 seconds later another flash and he's back
//    exactly where and how he was (pose, speed, camera), on his feet, not hurt. Twice at most, a minute apart.
using System.Collections.Generic;
using UnityEngine;

public class PrologueCracks : MonoBehaviour
{
    static PrologueCracks inst;
    public static bool Teleporting => inst != null && inst.teleporting;

    [Tooltip("Active seconds before the first crack")] public float firstAt = 15f;
    [Tooltip("Seconds between cracks at the start of Scene 1")] public float gapStart = 24f;
    [Tooltip("Seconds between cracks by the end of Scene 1")] public float gapEnd = 5f;

    enum Kind { Tree, Doctors, Jitter, Teleport }
    float nextAt;
    int teleports; float lastTeleport = -999f;
    readonly System.Random rng = new System.Random();

    HumanMotion player; HumanBody body; HumanHealth health;

    void Awake() { inst = this; Restart(); }
    void OnDestroy() { if (inst == this) inst = null; }

    public void Restart()
    {
        nextAt = firstAt; teleports = 0; lastTeleport = -999f;
        treeWaitUntil = -1f; EndTree(); flash = 0f;
        if (teleporting) EndTeleport();
    }

    float Gap(float active) => Mathf.Lerp(gapStart, gapEnd, Mathf.Clamp01(active / 180f)) * (0.6f + 0.8f * (float)rng.NextDouble());

    void Update()
    {
        if (player == null || body == null)
        {
            foreach (var hm in FindObjectsByType<HumanMotion>(FindObjectsInactive.Exclude))
                if (hm.playerControlled) { player = hm; body = hm.GetComponent<HumanBody>(); health = hm.GetComponent<HumanHealth>(); break; }
        }
        TrackTurning();
        TickTree(); TickTeleport(); TickJitter();
        if (Prologue.Main == null || !Prologue.Main.Running || HumanPowers.MenuOpen) return;

        float active = Prologue.ActiveTime;
        if (active < nextAt || teleporting || player == null) return;
        nextAt = active + Gap(active);
        Begin(Pick(active));
    }

    Kind Pick(float active)
    {
        bool canTeleport = teleports < 2 && active - lastTeleport > 45f && active > 30f && player.state == HumanMotion.State.Standing;
        float wTree = treeWaitUntil < 0f ? 45f : 0f, wDoc = 15f, wJit = 22f, wTel = canTeleport ? 12f : 0f;
        float r = (float)rng.NextDouble() * (wTree + wDoc + wJit + wTel);
        if ((r -= wTree) < 0f) return Kind.Tree;
        if ((r -= wDoc) < 0f) return Kind.Doctors;
        if ((r -= wJit) < 0f) return Kind.Jitter;
        return Kind.Teleport;
    }

    void Begin(Kind k)
    {
        float active = Prologue.ActiveTime;
        switch (k)
        {
            case Kind.Tree: treeWaitUntil = active + 20f; break;        // waits for him to turn round
            case Kind.Doctors: Doctors(); break;
            case Kind.Jitter: StartJitter(); break;
            case Kind.Teleport: lastTeleport = active; teleports++; StartTeleport(); break;
        }
    }

    // ------------------------------------------------------------------ turning round
    readonly float[] yawT = new float[64]; readonly float[] yawV = new float[64]; int yawN;
    bool turnedRound;
    void TrackTurning()
    {
        turnedRound = false;
        var cam = HumanCamera.Main; if (cam == null) return;
        int i = yawN % yawT.Length; yawT[i] = Time.unscaledTime; yawV[i] = cam.Yaw; yawN++;
        // compare with where it was looking about 0.6 s ago
        for (int b = 1; b < Mathf.Min(yawN, yawT.Length); b++)
        {
            int j = ((yawN - 1 - b) % yawT.Length + yawT.Length) % yawT.Length;
            if (Time.unscaledTime - yawT[j] >= 0.6f) { turnedRound = Mathf.Abs(Mathf.DeltaAngle(yawV[j], cam.Yaw)) > 90f; break; }
        }
    }

    // ------------------------------------------------------------------ missing texture
    float treeWaitUntil = -1f, treeEnd;
    readonly List<MeshRenderer> treeRends = new List<MeshRenderer>();
    readonly List<Material[]> treeMats = new List<Material[]>();
    static Material pink;
    static Material Pink()
    {
        if (pink != null) return pink;
        var sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh != null) { pink = new Material(sh) { name = "Missing" }; pink.SetColor("_BaseColor", new Color(1f, 0f, 1f)); }
        else { pink = new Material(HumanBody.SharedMaterial()) { name = "Missing" }; pink.SetColor("_Base", new Color(1f, 0f, 1f)); }
        return pink;
    }

    void TickTree()
    {
        if (treeRends.Count > 0 && Time.time >= treeEnd) EndTree();
        if (treeWaitUntil < 0f) return;
        if (Prologue.ActiveTime > treeWaitUntil) { treeWaitUntil = -1f; return; }   // he never turned round: forget it
        if (!turnedRound || Camera.main == null) return;
        // a tree in front of him, on screen
        var cam = Camera.main.transform;
        VoxelWorld best = null; float bd = float.MaxValue;
        foreach (var v in VoxelWorld.All)
        {
            if (v == null) continue;
            var r = v.GetComponentInChildren<MeshRenderer>(); if (r == null || !r.enabled || !r.isVisible) continue;
            var b = r.bounds; if (b.size.y < 2.5f) continue;                        // trees, not rocks and bushes
            Vector3 to = b.center - cam.position; float d = to.magnitude;
            if (d < 4f || d > 60f || Vector3.Dot(to / d, cam.forward) < 0.6f) continue;
            if (d < bd) { bd = d; best = v; }
        }
        if (best == null) return;
        treeWaitUntil = -1f;
        foreach (var r in best.GetComponentsInChildren<MeshRenderer>())
        {
            treeRends.Add(r); treeMats.Add(r.sharedMaterials);
            var m = new Material[r.sharedMaterials.Length]; for (int i = 0; i < m.Length; i++) m[i] = Pink();
            r.sharedMaterials = m;
        }
        treeEnd = Time.time + 0.7f;
    }

    void EndTree()
    {
        for (int i = 0; i < treeRends.Count; i++) if (treeRends[i] != null) treeRends[i].sharedMaterials = treeMats[i];
        treeRends.Clear(); treeMats.Clear();
    }

    // ------------------------------------------------------------------ doctors
    AudioSource voices; AudioClip[] doctorClips; int lastDoctor = -1;
    void Doctors()
    {
        if (doctorClips == null) doctorClips = Resources.LoadAll<AudioClip>("Sounds/Doctors");
        if (doctorClips.Length == 0) { Prologue.Main?.Say("(faint doctors' voices: no recordings yet, put them in Assets/Resources/Sounds/Doctors)"); return; }
        if (voices == null)
        {
            var go = new GameObject("Doctors' voices"); go.transform.SetParent(transform, false);
            voices = go.AddComponent<AudioSource>(); voices.playOnAwake = false; voices.spatialBlend = 0f;
            go.AddComponent<AudioLowPassFilter>().cutoffFrequency = 1100f;   // through the glass of the pod
        }
        int i = rng.Next(doctorClips.Length);
        if (doctorClips.Length > 1 && i == lastDoctor) i = (i + 1) % doctorClips.Length;
        lastDoctor = i;
        voices.PlayOneShot(doctorClips[i], 0.3f);
    }

    // ------------------------------------------------------------------ jitters
    float jitterUntil, freezeUntil, nextFreeze; int freezesLeft; float savedScale = 1f; bool frozen;
    void StartJitter()
    {
        freezesLeft = 2 + rng.Next(3); nextFreeze = Time.unscaledTime; jitterUntil = Time.unscaledTime + 1.2f;
        if (HumanCamera.Main != null && Camera.main != null) HumanCamera.Main.Shake(0.35f, Camera.main.transform.position);
    }
    void TickJitter()
    {
        float now = Time.unscaledTime;
        if (frozen && now >= freezeUntil) { frozen = false; Time.timeScale = savedScale; nextFreeze = now + 0.04f + (float)rng.NextDouble() * 0.12f; }
        if (!frozen && freezesLeft > 0 && now >= nextFreeze && !HumanPowers.MenuOpen)
        {
            freezesLeft--; frozen = true; savedScale = Time.timeScale; Time.timeScale = 0f;
            freezeUntil = now + 0.06f + (float)rng.NextDouble() * 0.16f;
        }
        if (now > jitterUntil && !frozen) freezesLeft = 0;
    }

    static Texture2D white;

    // ------------------------------------------------------------------ air teleport
    bool teleporting; float teleportEnd, flash;
    struct Saved { public Vector3 pos, vel, spin; public Quaternion rot; }
    readonly Saved[] saved = new Saved[32];
    float savedYaw, savedPitch;
    void StartTeleport()
    {
        if (body == null || body.parts == null) return;
        teleporting = true; teleportEnd = Time.time + 1.5f;   // (no flash: one moment he's here, the next he's falling)
        var clips = body.GetComponent<HumanClips>(); if (clips != null) clips.Stop();
        player.ResetToStanding();
        for (int i = 0; i < body.parts.Length && i < saved.Length; i++)
        {
            var p = body.parts[i]; if (p == null || p.rb == null) continue;
            saved[i] = new Saved { pos = p.rb.position, rot = p.rb.rotation, vel = p.rb.linearVelocity, spin = p.rb.angularVelocity };
        }
        if (HumanCamera.Main != null) { savedYaw = HumanCamera.Main.Yaw; savedPitch = HumanCamera.Main.Pitch; }
        if (health != null) health.noFallDamage = true;
        foreach (var p in body.parts) if (p != null && p.rb != null && !p.severed) { p.rb.linearVelocity = Vector3.zero; p.rb.angularVelocity = Vector3.zero; }
        PowerFx.Move(body, Vector3.up * 90f);
    }
    void TickTeleport()
    {
        if (flash > 0f) flash = Mathf.MoveTowards(flash, 0f, Time.unscaledDeltaTime * 5f);
        if (teleporting && Time.time >= teleportEnd) EndTeleport();
    }
    void EndTeleport()
    {
        teleporting = false;
        if (body != null && body.parts != null)
        {
            var clips = body.GetComponent<HumanClips>(); if (clips != null) clips.Stop();
            for (int i = 0; i < body.parts.Length && i < saved.Length; i++)
            {
                var p = body.parts[i]; if (p == null || p.rb == null || p.severed) continue;
                p.rb.position = saved[i].pos; p.rb.rotation = saved[i].rot;
                p.t.position = saved[i].pos; p.t.rotation = saved[i].rot;
                p.rb.linearVelocity = saved[i].vel; p.rb.angularVelocity = saved[i].spin;
            }
            if (player != null) player.ResetToStanding();
        }
        if (HumanCamera.Main != null) HumanCamera.Main.SetView(savedYaw, savedPitch);
        if (health != null) { health.noFallDamage = false; health.softLandingUntil = Time.time + 0.5f; }
    }

    // ------------------------------------------------------------------ drawing
    void OnGUI()
    {
        if (white == null) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }
        if (flash > 0f)
        {
            GUI.color = new Color(1f, 1f, 1f, flash);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white);
            GUI.color = Color.white;
        }
    }
}
