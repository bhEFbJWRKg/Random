// THE PROLOGUE, Scenes 2 to 15 (Scene 1 is Prologue.cs). A rough draft: every scene playable from start to end.
//
// Where: everything is built out of plain boxes far above the fake world. The facility (dark, cold lights) at 3 km up,
// the virtual arenas (bright, plain, a grid on the floor) beside it, the city (night) further along.
//
// Dying: time slows over 2 seconds, stops for 1.5 seconds with the faint alarm, then the scene starts again (you're
// put back at its start, fresh). In Arena 2 you don't die: Scene 7 (time stopping) takes over instead.
//
// His thoughts: small text at the bottom of the screen.
// Sounds (all optional, in Assets/Resources/Sounds): Alarm, RoboticVoice, GlassBreak, Taser, Distant (the city far
// off), Gunshot3 (the guards' guns).
// Testing: F5 skips to the next scene.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DefaultExecutionOrder(-50)]   // (its LateUpdate goes before HumanLight passes the sun to the bodies)
public class PrologueStory : MonoBehaviour
{
    public static PrologueStory Main { get; private set; }
    public static int Scene { get; private set; }
    public static string PlayerName = "";

    static readonly Vector3 Lab = new Vector3(0f, 3000f, 0f);        // the facility
    static readonly Vector3 ArenaAt = new Vector3(500f, 3000f, 0f);  // the virtual arenas
    static readonly Vector3 CityAt = new Vector3(-800f, 3000f, 0f);  // the city

    public static void Begin(GameObject host)
    {
        if (Main != null) return;
        Main = host.AddComponent<PrologueStory>();
        Main.Go(2);
    }

    HumanSandbox sandbox;
    HumanBody player; HumanMotion pm; HumanHealth ph;
    readonly List<GameObject> made = new List<GameObject>();
    readonly List<HumanBody> npcs = new List<HumanBody>();
    bool dying;

    void Awake()
    {
        sandbox = FindAnyObjectByType<HumanSandbox>();
        // a blur for waking up and being stunned (its own post-processing, on top of the game's)
        var prof = ScriptableObject.CreateInstance<VolumeProfile>();
        dof = prof.Add<DepthOfField>(true); dof.mode.value = DepthOfFieldMode.Gaussian;
        dof.gaussianStart.value = 0f; dof.gaussianEnd.value = 1.2f; dof.gaussianMaxRadius.value = 1.5f; dof.highQualitySampling.value = true;
        tint = prof.Add<ColorAdjustments>(true); tint.colorFilter.value = Color.white;
        blur = gameObject.AddComponent<Volume>(); blur.isGlobal = true; blur.priority = 50f; blur.profile = prof; blur.weight = 0f;
        alarm = Source(); voice = Source(); distant = Source(); sfx = Source();
        var cam = Camera.main; if (cam != null) { var d = cam.GetComponent<UniversalAdditionalCameraData>(); if (d != null) d.renderPostProcessing = true; }
    }
    void OnDestroy() { if (Main == this) Main = null; Time.timeScale = 1f; PowerBehaviour.SurgeForce = 1f; PowerBehaviour.SurgeKnock = 0f; }

    Volume blur; DepthOfField dof; ColorAdjustments tint;
    AudioSource alarm, voice, distant, sfx;
    AudioSource Source() { var s = gameObject.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 0f; return s; }
    static AudioClip Clip(string n) => Resources.Load<AudioClip>("Sounds/" + n);
    void Play(AudioSource s, string clip, float vol, bool loop = false)
    {
        var c = Clip(clip); if (c == null) return;
        if (loop) { s.clip = c; s.loop = true; s.volume = vol; if (!s.isPlaying) s.Play(); }
        else s.PlayOneShot(c, vol);
    }

    // ------------------------------------------------------------------ scenes
    public void Go(int scene)
    {
        StopAllCoroutines();
        Scene = scene; dying = false;
        Time.timeScale = 1f;
        ClearSet();
        fade = 1f; fadeTo = 0f; blurTo = 0f; blur.weight = 0f; tint.colorFilter.value = Color.white; overlay = new Color(0, 0, 0, 0);
        title = ""; prompt = ""; askName = false;
        alarm.Stop(); distant.Stop();
        PowerBehaviour.SurgeForce = 1f; PowerBehaviour.SurgeKnock = 0f;
        RestoreCamera();
        if (HumanCamera.Main != null) HumanCamera.Main.view = HumanCamera.ViewMode.Third;
        switch (scene)
        {
            case 2: StartCoroutine(S2()); break;
            case 4: StartCoroutine(S4()); break;
            case 5: StartCoroutine(S5()); break;
            case 6: StartCoroutine(S6()); break;
            case 8: StartCoroutine(S8()); break;
            case 13: StartCoroutine(S13(false)); break;
            case 14: StartCoroutine(S14()); break;
            case 15: StartCoroutine(S15()); break;
            default: StartCoroutine(S2()); break;
        }
    }

    void Update()
    {
        if (player == null && sandbox != null && sandbox.Player != null) Grab(sandbox.Player);
        var k = Keyboard.current;
        if (askName && k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) askName = false;   // (the name box: Enter)
        else if (k != null && k.f5Key.wasPressedThisFrame) Skip();
        // dying: slow down, stop, the faint alarm, then this scene again (Arena 2 has its own ending)
        if (!dying && ph != null && ph.IsDead && Scene != 6 && Scene != 7 && Scene < 16) StartCoroutine(Death());
        fade = Mathf.MoveTowards(fade, fadeTo, Time.unscaledDeltaTime * fadeSpeed);
        blur.weight = Mathf.MoveTowards(blur.weight, blurTo, Time.unscaledDeltaTime * 0.6f);
        if (thoughtT > 0f) thoughtT -= Time.unscaledDeltaTime;
    }

    void Skip()
    {
        int next = Scene switch { 2 => 4, 3 => 4, 4 => 5, 5 => 6, 6 => 8, 7 => 8, 8 => 13, 9 => 13, 10 => 13, 11 => 13, 12 => 13, 13 => 14, 14 => 15, _ => -1 };
        if (next > 0) Go(next);
    }

    void Grab(HumanBody b) { player = b; pm = b.GetComponent<HumanMotion>(); ph = b.GetComponent<HumanHealth>(); }

    // him, fresh, at a place
    void PlacePlayer(Vector3 at, float yaw)
    {
        if (sandbox == null) return;
        Grab(sandbox.RespawnPlayer(at, yaw));
    }

    IEnumerator Death()
    {
        dying = true;
        float t = 0f;
        while (t < 2f) { t += Time.unscaledDeltaTime; Time.timeScale = Mathf.Lerp(1f, 0.05f, t / 2f); yield return null; }
        Time.timeScale = 0f;
        Play(sfx, "Alarm", 0.15f);
        yield return new WaitForSecondsRealtime(1.5f);
        fadeTo = 1f; fadeSpeed = 4f;
        yield return new WaitForSecondsRealtime(0.4f);
        Time.timeScale = 1f;
        Go(Scene == 3 ? 2 : Scene == 9 || Scene == 10 || Scene == 11 || Scene == 12 ? 8 : Scene);
    }

    // ------------------------------------------------------------------ Scene 2: waking up, and Scene 3: the taser
    IEnumerator S2()
    {
        BuildLab(false);
        Mood(new Color(0.55f, 0.65f, 0.8f), 0.45f, new Color(0.1f, 0.11f, 0.13f), 0.03f);
        Vector3 pod = Lab + new Vector3(0f, 0f, -6f);
        var glass = Pod(pod, true, false);
        PlacePlayer(pod + Vector3.up * 0.35f, 0f);
        var gear = Gear(player, pod, 0f);
        // the headset's just gone dark: dim, blurred, everything muffled
        overlay = new Color(0f, 0f, 0f, 0.3f); blurTo = 0.8f; blur.weight = 0.8f;
        fadeTo = 0f; fadeSpeed = 0.6f;
        yield return new WaitForSeconds(1.5f);
        Think("...where am I?");
        yield return new WaitForSeconds(2.5f);
        Think("I can't breathe.");
        prompt = "F  punch the glass";
        int hits = 0; float slow = 0f;
        while (hits < 3)
        {
            var k = Keyboard.current;
            if (k != null && k.fKey.wasPressedThisFrame) { hits++; Shake(0.4f); Play(sfx, "GlassBreak", 0.25f + 0.2f * hits); }
            slow += Time.deltaTime; if (slow > 25f) hits = 3;   // (he gets out in the end anyway)
            yield return null;
        }
        prompt = "";
        // the glass bursts, and he tears the gear off
        foreach (var g in glass) if (g != null) Destroy(g);
        StripGear(gear);
        Shards(pod + Vector3.up * 1.2f, new Color(0.75f, 0.9f, 1f), 40);
        Play(sfx, "GlassBreak", 1f);
        overlay = new Color(0, 0, 0, 0); blurTo = 0.35f;
        Shake(0.8f);
        yield return new WaitForSeconds(1.5f);
        Think("This place... none of it was real.");
        // he gets a few steps out before his legs give way
        float until = Time.time + 12f;
        while (Time.time < until && player != null && Flat(player[Bone.Pelvis].t.position - pod) < 2.6f) yield return null;
        yield return S3();
    }

    IEnumerator S3()
    {
        Scene = 3;
        if (ph != null) ph.KnockOut(30f);
        if (pm != null) pm.Knock();
        blurTo = 0.9f;
        Think("My legs... won't work.");
        yield return new WaitForSeconds(2f);
        // a figure comes through the door: the Man in the Coat
        var man = Npc("The Man in the Coat", Lab + new Vector3(0f, 0.02f, 10.5f), 180f, new Color(0.1f, 0.1f, 0.12f, 0.85f));
        Vector3 stop = player != null ? player[Bone.Pelvis].t.position + Vector3.forward * 4f : Lab;
        yield return WalkTo(man, stop, 0.4f, 8f);
        Face(man, player);
        Think("Who... is that?");
        yield return new WaitForSeconds(2f);
        // the taser
        var hand = man[Bone.HandR]; var chest = player != null ? player[Bone.Chest] : null;
        Play(sfx, "Taser", 0.8f);
        if (hand != null && chest != null)
        {
            var wire = Box((hand.t.position + chest.t.position) / 2f, new Vector3(0.015f, 0.015f, (chest.t.position - hand.t.position).magnitude), Mat(new Color(1f, 0.95f, 0.5f), 2f), Quaternion.LookRotation(chest.t.position - hand.t.position), false);
            float t = 0f;
            while (t < 1.2f)
            {
                t += Time.deltaTime;
                foreach (var p in player.parts) if (p != null && p.rb != null && !p.severed) p.rb.AddForce(Random.insideUnitSphere * 2.5f, ForceMode.VelocityChange);
                overlay = new Color(1f, 1f, 0.8f, Random.value * 0.35f);
                yield return null;
            }
            Destroy(wire);
        }
        overlay = new Color(0, 0, 0, 0);
        fadeTo = 1f; fadeSpeed = 1.5f;
        yield return new WaitForSecondsRealtime(1.6f);
        Go(4);
    }

    // ------------------------------------------------------------------ Scene 4: Arena 1, the Scared One
    IEnumerator S4()
    {
        BuildArena(new Color(0.82f, 0.84f, 0.86f));
        PlacePlayer(ArenaAt + new Vector3(0f, 0.05f, -6f), 0f);
        var scared = Npc("Subject 16", ArenaAt + new Vector3(0f, 0.05f, 6f), 180f, new Color(0f, 0f, 0f, 0f));
        var f = Fighter(scared, PrologueFighter.Style.Scared, 1.2f, 0f);
        fadeTo = 0f; fadeSpeed = 1f;
        Title("SUBJECT 17   vs   SUBJECT 16", 3.5f);
        yield return new WaitForSeconds(1.5f);
        Think("He's shaking. He doesn't want this either.");
        yield return new WaitForSeconds(3f);
        Think("It's him or me.");
        var sh = scared.GetComponent<HumanHealth>();
        while (sh != null && !sh.IsDead)
        {
            // 3 minutes without either touching the other: the simulation ends it for them
            if (Time.time - f.lastContact > 180f)
            {
                var head = scared[Bone.Head];
                if (head != null && !head.gone) { HumanDamage.Blast(head, head.t.position, Vector3.up, 3f); sh.Sever(head); BloodFX.Burst(head.t.position, 0.6f, 2f); }
                sh.Die("The simulation: cowardice");
                Title("SUBJECT 16 TERMINATED.   SUBJECT 17 ADVANCES.", 3f);
                break;
            }
            yield return null;
        }
        yield return new WaitForSeconds(3f);
        fadeTo = 1f; fadeSpeed = 1.2f;
        yield return new WaitForSecondsRealtime(1f);
        Go(5);
    }

    // ------------------------------------------------------------------ Scene 5: the glimpse
    IEnumerator S5()
    {
        BuildLab(false);
        Mood(new Color(0.55f, 0.65f, 0.8f), 0.45f, new Color(0.1f, 0.11f, 0.13f), 0.03f);
        Vector3 mine = Lab + new Vector3(0f, 0f, -6f), his = Lab + new Vector3(4.5f, 0f, -3f);
        Pod(mine, true, false, 60f);
        var hisGlass = Pod(his, true, false, -90f);
        // him, in his pod (still, his headset slipped up: that's how he sees), and Subject 16 hanging in his rig
        PlacePlayer(mine + Vector3.up * 0.35f, 60f);
        Gear(player, mine, 60f, true);
        if (pm != null) pm.inputLocked = true;
        if (HumanCamera.Main != null) { HumanCamera.Main.view = HumanCamera.ViewMode.First; HumanCamera.Main.SetView(60f, 5f); }   // (his own eyes)
        var body16 = Floating(his + Vector3.up * 0.4f, -90f);
        var gear16 = Gear(body16, his, -90f);
        overlay = new Color(0f, 0f, 0f, 0.25f); blurTo = 0.7f; blur.weight = 0.7f;
        fadeTo = 0f; fadeSpeed = 3f;
        // two guards walk up to his pod and shoot it
        var g1 = Npc("Guard", Lab + new Vector3(3f, 0.02f, 9f), 180f, new Color(0.15f, 0.17f, 0.2f, 0.85f));
        var g2 = Npc("Guard", Lab + new Vector3(6f, 0.02f, 9.5f), 180f, new Color(0.15f, 0.17f, 0.2f, 0.85f));
        Gun(g1); Gun(g2);
        StartCoroutine(WalkTo(g2, his + new Vector3(1.6f, 0f, 2.2f), 0.4f, 6f));
        yield return WalkTo(g1, his + new Vector3(-0.6f, 0f, 2.4f), 0.4f, 6f);
        Face(g1, body16); Face(g2, body16);
        yield return new WaitForSeconds(0.6f);
        for (int i = 0; i < 3; i++)
        {
            foreach (var g in new[] { g1, g2 })
            {
                var c = g[Bone.Chest]; var target = body16[Bone.Chest];
                if (c != null && target != null) HumanDamage.Shoot(c.t.position + Vector3.up * 0.2f, (target.t.position - c.t.position).normalized, 1.5f);
                Play(sfx, "Gunshot3", 0.6f);
            }
            if (i == 0)
            {
                // shot: the gear's torn off him, and with nothing holding him up he drops
                StripGear(gear16);
                foreach (var p in body16.parts) if (p != null) { body16.Drive(p, 0.05f); if (p.rb != null) p.rb.useGravity = true; }
            }
            if (i == 0) { foreach (var gl in hisGlass) if (gl != null) Destroy(gl); Shards(his + Vector3.up * 1.2f, new Color(0.75f, 0.9f, 1f), 30); Shards(his + Vector3.up * 0.5f, new Color(0.5f, 0.05f, 0.05f), 25); }
            yield return new WaitForSeconds(0.45f);
        }
        yield return new WaitForSeconds(1.2f);
        Think("They... killed him.");
        // his eyes close
        fadeTo = 1f; fadeSpeed = 1.2f;
        yield return new WaitForSecondsRealtime(1.5f);
        Go(6);
    }

    // ------------------------------------------------------------------ Scene 6: Arena 2, the Veteran, and Scene 7: time stops
    IEnumerator S6()
    {
        BuildArena(new Color(0.55f, 0.57f, 0.6f));
        PlacePlayer(ArenaAt + new Vector3(0f, 0.05f, -7f), 0f);
        var vet = Veteran(ArenaAt + new Vector3(0f, 0.05f, 7f), 180f, 6f);
        fadeTo = 0f; fadeSpeed = 1f;
        Title("SUBJECT 17   vs   SUBJECT 5", 3.5f);
        yield return new WaitForSeconds(2f);
        Think("This one isn't scared.");
        // until he's nearly dead (or dead, or somehow wins)
        var vh = vet.GetComponent<HumanHealth>();
        while (ph != null && !ph.IsDead && ph.Health > 25f && (vh == null || !vh.IsDead)) yield return null;
        // Scene 7: as the finishing blow lands, time slows to a stop, and a faint robotic voice
        Scene = 7;
        Play(voice, "RoboticVoice", 0.3f);
        float t = 0f;
        while (t < 3f) { t += Time.unscaledDeltaTime; Time.timeScale = Mathf.Lerp(1f, 0.01f, Mathf.SmoothStep(0f, 1f, t / 3f)); yield return null; }
        Time.timeScale = 0f;
        yield return new WaitForSecondsRealtime(1.5f);
        fade = 1f; fadeTo = 1f;   // hard cut
        yield return new WaitForSecondsRealtime(0.6f);
        Time.timeScale = 1f;
        Go(8);
    }

    // ------------------------------------------------------------------ Scenes 8 to 12: the second wake up
    IEnumerator S8()
    {
        BuildLab(true);
        Mood(new Color(0.9f, 0.35f, 0.3f), 0.4f, new Color(0.12f, 0.06f, 0.06f), 0.03f);
        Vector3 pod = Lab + new Vector3(0f, 0f, -6f);
        Pod(pod, false, true);
        // three guards dead round his pod, blood everywhere
        for (int i = 0; i < 3; i++)
        {
            Vector3 at = pod + Quaternion.Euler(0f, 60f + i * 110f, 0f) * Vector3.forward * 2.2f + Vector3.up * 0.4f;
            var g = Npc("Guard (dead)", at, Random.Range(0f, 360f), new Color(0.15f, 0.17f, 0.2f, 0.85f));
            var gh = g.GetComponent<HumanHealth>();
            var part = g[i == 0 ? Bone.Head : i == 1 ? Bone.Chest : Bone.UpperArmL];
            if (part != null) { HumanDamage.Blast(part, part.t.position, Vector3.up, 2.5f); if (i == 0) gh.Sever(part); }
            gh.Die("Subject 17");
            BloodFX.Burst(at, 1f, 2f);
        }
        // the Man in the Coat at the exit door, banging on it
        var man = Npc("The Man in the Coat", Lab + new Vector3(0f, 0.02f, 9.6f), 0f, new Color(0.1f, 0.1f, 0.12f, 0.85f));
        var manClips = man.GetComponent<HumanClips>();
        // him: on the floor by his pod
        PlacePlayer(pod + new Vector3(1.2f, 0.3f, 1f), 0f);
        if (ph != null) ph.KnockOut(3f);
        if (pm != null) pm.Knock();
        Play(alarm, "Alarm", 0.35f, true);
        alarmLight = Lamp(Lab + new Vector3(0f, 3.2f, 0f), new Color(1f, 0.1f, 0.05f), 4f, 20f);
        fade = 1f; fadeTo = 0f; fadeSpeed = 3f;   // hard cut in
        Think("...what happened?");
        // Scene 9: standing up, he knows the voice
        float banging = 0f;
        while (pm == null || pm.state != HumanMotion.State.Standing)
        {
            banging += Time.deltaTime; if (banging > 0.7f && manClips != null) { banging = 0f; manClips.Punch(Random.value < 0.5f ? 1 : -1); }
            yield return null;
        }
        Scene = 9;
        Think("That voice... it was the alarm.");
        // Scene 10: too close to him: hard cut
        Scene = 10;
        while (player != null && Flat(player[Bone.Pelvis].t.position - man[Bone.Pelvis].t.position) > 3f)
        {
            banging += Time.deltaTime; if (banging > 0.7f && manClips != null) { banging = 0f; manClips.Punch(Random.value < 0.5f ? 1 : -1); }
            yield return null;
        }
        fade = 1f; fadeTo = 1f;
        var mh = man.GetComponent<HumanHealth>(); var head = man[Bone.Head];
        if (head != null && mh != null) { mh.Sever(head); BloodFX.Burst(head.t.position, 0.8f, 3f); }
        if (mh != null) mh.Die("Subject 17");
        yield return new WaitForSecondsRealtime(0.5f);
        fade = 0f; fadeTo = 0f;
        Think("Did I... do that?");
        yield return new WaitForSeconds(2f);
        // Scene 11: the name tag on his desk
        Scene = 11;
        Vector3 desk = Lab + new Vector3(-5f, 0f, 8f);
        while (true)
        {
            bool near = player != null && Flat(player[Bone.Pelvis].t.position - desk) < 1.8f;
            prompt = near ? "E  interact" : "";
            var k = Keyboard.current;
            if (near && k != null && k.eKey.wasPressedThisFrame) break;
            yield return null;
        }
        prompt = "";
        yield return NameTag(desk);
        // the door opens
        if (door != null) Destroy(door);
        Scene = 12;
        Think("I need to get out of here.");
        // Scene 12: down the corridor; the pods in the distance; from behind, the Veteran
        while (player != null && player[Bone.Pelvis].t.position.z < Lab.z + 26f) yield return null;
        Think("The other pods...");
        yield return new WaitForSeconds(0.8f);
        Vector3 back = player[Bone.Pelvis].t.position - player[Bone.Chest].t.forward * 1.6f; back.y = Lab.y + 0.05f;
        var vet = Veteran(back, Yaw(player[Bone.Pelvis].t.position - back), 1.5f);
        yield return new WaitForSeconds(0.15f);
        Vector3 fwd = player[Bone.Pelvis].t.position - back; fwd.y = 0f; fwd.Normalize();
        PowerFx.Launch(player, fwd * 14f + Vector3.up * 4f); PowerFx.Knock(player);
        if (ph != null) ph.Blunt(player[Bone.Chest], 12f);
        Shake(1f);
        yield return S13(true, vet);
    }

    // ------------------------------------------------------------------ Scene 13: the Veteran, for real
    IEnumerator S13(bool fromAmbush, HumanBody vet = null)
    {
        Scene = 13;
        if (!fromAmbush)
        {
            BuildLab(true);
            Mood(new Color(0.9f, 0.35f, 0.3f), 0.4f, new Color(0.12f, 0.06f, 0.06f), 0.03f);
            Play(alarm, "Alarm", 0.35f, true);
            alarmLight = Lamp(Lab + new Vector3(0f, 3.2f, 20f), new Color(1f, 0.1f, 0.05f), 4f, 20f);
            if (door != null) Destroy(door);
            PlacePlayer(Lab + new Vector3(0f, 0.05f, 26f), 0f);
            vet = Veteran(Lab + new Vector3(0f, 0.05f, 33f), 180f, 1.5f);
            fadeTo = 0f; fadeSpeed = 2f;
        }
        // the hidden force: his punches dent iron and throw a heavy man into the walls
        PowerBehaviour.SurgeForce = 3f; PowerBehaviour.SurgeKnock = 16f;
        Think("Something's... different.");
        var vh = vet.GetComponent<HumanHealth>();
        while (vh != null && !vh.IsDead) yield return null;
        PowerBehaviour.SurgeForce = 1f; PowerBehaviour.SurgeKnock = 0f;
        yield return new WaitForSeconds(1.5f);
        Think("The pods. I have to see.");
        if (gate != null) Destroy(gate);
        while (player != null && player[Bone.Pelvis].t.position.z < Lab.z + 40f) yield return null;
        Go(14);
    }

    // ------------------------------------------------------------------ Scene 14: the pod hallway
    IEnumerator S14()
    {
        fade = 1f; fadeTo = 1f;
        BuildLab(true);
        Mood(new Color(0.55f, 0.6f, 0.7f), 0.35f, new Color(0.07f, 0.07f, 0.08f), 0.035f);
        if (door != null) Destroy(door); if (gate != null) Destroy(gate);
        // every pod smashed
        for (int i = 0; i < 6; i++)
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 at = Lab + new Vector3(s * 3.2f, 0f, 46f + i * 3.2f);
                Pod(at, false, true, s < 0 ? 90f : -90f);
                if (i % 2 == 0) BloodFX.Burst(at + Vector3.up * 0.5f, 0.6f, 1.5f);
            }
        PlacePlayer(Lab + new Vector3(0.5f, 0.3f, 44f), 0f);
        if (ph != null) ph.KnockOut(3f);
        if (pm != null) pm.Knock();
        yield return new WaitForSecondsRealtime(1.5f);
        // he comes round: everything blurred, slowly clearing
        blur.weight = 1f; blurTo = 0f; fadeTo = 0f; fadeSpeed = 0.35f;
        Play(distant, "Distant", 0.2f, true);
        yield return new WaitForSeconds(3f);
        Think("...what happened here?");
        yield return new WaitForSeconds(3f);
        Think("No one's left. Just me.");
        while (player != null && player[Bone.Pelvis].t.position.z < Lab.z + 66f) yield return null;
        fadeTo = 1f; fadeSpeed = 2f;
        yield return new WaitForSecondsRealtime(0.6f);
        Go(15);
    }

    // ------------------------------------------------------------------ Scene 15: the city
    IEnumerator S15()
    {
        BuildCity();
        Mood(new Color(0.45f, 0.55f, 0.85f), 0.3f, new Color(0.05f, 0.06f, 0.1f), 0.006f);
        PlacePlayer(CityAt + new Vector3(0f, 0.05f, 0f), 0f);
        fadeTo = 0f; fadeSpeed = 0.8f;
        Play(distant, "Distant", 0.6f, true);
        StartCoroutine(Giant());
        StartCoroutine(PoliceCars());
        StartCoroutine(ThrownCars());
        yield return new WaitForSeconds(2f);
        Think("...this is the real world?");
        yield return BoneGuy();
        yield return new WaitForSeconds(4f);
        Title("THE GAME STARTS", 5f);
        Scene = 16;
    }

    IEnumerator Giant()
    {
        Vector3 at = CityAt + new Vector3(55f, 0.1f, 170f);
        var g = Npc("Giant", at, 270f, new Color(0f, 0f, 0f, 0f));
        g.SetSize(9f);
        var gm = g.GetComponent<HumanMotion>(); var gc = g.GetComponent<HumanClips>();
        yield return null;   // (his clips set themselves up in Start, a frame after he's made)
        float t = 0f;
        while (t < 14f)
        {
            t += 1.6f;
            if (gc != null) gc.Punch(Random.value < 0.5f ? 1 : -1);
            yield return new WaitForSeconds(0.5f);
            Smash(g[Bone.HandR] != null ? g[Bone.HandR].t.position : at);
            yield return new WaitForSeconds(1.1f);
        }
        // the planes come in and shoot it; it covers its head and runs
        for (int i = 0; i < 2; i++) StartCoroutine(Plane(at + new Vector3(-200f + i * 30f, 60f + i * 10f, -60f + i * 40f), g));
        yield return new WaitForSeconds(4f);
        if (gm != null) { gm.aiWish = new Vector3(1f, 0f, 0.4f).normalized; gm.aiSprint = true; }
        yield return new WaitForSeconds(15f);
        if (gm != null) gm.aiWish = Vector3.zero;
    }

    IEnumerator Plane(Vector3 from, HumanBody target)
    {
        var p = Box(from, new Vector3(3f, 0.8f, 9f), Mat(new Color(0.25f, 0.27f, 0.3f)), Quaternion.identity, false);
        var wing = Box(Vector3.zero, Vector3.one, Mat(new Color(0.25f, 0.27f, 0.3f)), Quaternion.identity, false).transform;
        wing.SetParent(p.transform, false); wing.localScale = new Vector3(4f, 0.3f, 0.28f);   // (12 m across, in the plane's own scale)
        float t = 0f; float shot = 0f;
        while (t < 8f && p != null)
        {
            t += Time.deltaTime;
            Vector3 aim = target != null && target[Bone.Chest] != null ? target[Bone.Chest].t.position : from;
            Vector3 dir = (aim + Vector3.up * 30f - p.transform.position).normalized;
            p.transform.rotation = Quaternion.Slerp(p.transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 2f);
            p.transform.position += p.transform.forward * 70f * Time.deltaTime;
            shot += Time.deltaTime;
            if (shot > 0.12f && target != null && Vector3.Distance(p.transform.position, aim) < 160f)
            {
                shot = 0f;
                Vector3 d = (aim - p.transform.position).normalized;
                HumanDamage.Shoot(p.transform.position + d * 6f, d, 3f, 300f);
                Tracer(p.transform.position + d * 6f, aim);
            }
            yield return null;
        }
        if (p != null) Destroy(p);
    }

    IEnumerator PoliceCars()
    {
        for (int i = 0; i < 3; i++)
        {
            float x = (i % 2 == 0 ? -1f : 1f) * 3f;
            var car = Box(CityAt + new Vector3(x, 0.75f, 120f + i * 12f), new Vector3(2f, 1.4f, 4.4f), Mat(new Color(0.08f, 0.08f, 0.1f)), Quaternion.Euler(0f, 180f, 0f), false);
            var lr = Lamp(car.transform.position + Vector3.up * 1f, new Color(1f, 0.1f, 0.1f), 6f, 12f); lr.transform.SetParent(car.transform, true);
            StartCoroutine(Drive(car, lr));
            yield return new WaitForSeconds(0.9f);
        }
    }
    IEnumerator Drive(GameObject car, Light siren)
    {
        float t = 0f;
        while (t < 12f && car != null)
        {
            t += Time.deltaTime;
            car.transform.position += car.transform.forward * 22f * Time.deltaTime;
            if (siren != null) siren.color = Mathf.Repeat(Time.time * 4f, 1f) < 0.5f ? new Color(1f, 0.1f, 0.1f) : new Color(0.15f, 0.3f, 1f);
            yield return null;
        }
        if (car != null) Destroy(car);
    }

    IEnumerator ThrownCars()
    {
        for (int i = 0; i < 6; i++)
        {
            yield return new WaitForSeconds(Random.Range(3f, 6f));
            Vector3 from = CityAt + new Vector3(Random.value < 0.5f ? -30f : 30f, 8f, Random.Range(40f, 120f));
            var car = Box(from, new Vector3(1.9f, 1.4f, 4.3f), Mat(new Color(Random.value * 0.6f, Random.value * 0.6f, Random.value * 0.6f)), Random.rotation, true);
            var rb = car.AddComponent<Rigidbody>(); rb.mass = 1200f;
            rb.linearVelocity = new Vector3(-Mathf.Sign(from.x - CityAt.x) * Random.Range(12f, 20f), Random.Range(6f, 12f), Random.Range(-6f, 6f));
            rb.angularVelocity = Random.insideUnitSphere * 4f;
        }
    }

    IEnumerator BoneGuy()
    {
        var bone = Npc("Bone Guy", CityAt + new Vector3(-2f, 0.05f, 16f), 180f, new Color(0.92f, 0.9f, 0.82f, 0.9f));
        var bh = bone.GetComponent<HumanHealth>(); bh.toughness = 12f;   // (his armour stops most of the bullets)
        var cops = new List<HumanBody>();
        for (int i = 0; i < 4; i++)
        {
            var c = Npc("Police officer", CityAt + new Vector3(-4f + i * 2.6f, 0.05f, 30f), 180f, new Color(0.05f, 0.08f, 0.22f, 0.85f));
            Gun(c); cops.Add(c);
        }
        Think("That guy... he's like me.");
        HumanBody victim = cops[1];
        float shoot = 0f, tAll = 0f;
        var bm = bone.GetComponent<HumanMotion>();
        while (!bh.IsDead && tAll < 40f)
        {
            tAll += Time.deltaTime; shoot += Time.deltaTime;
            foreach (var c in cops) if (c != null && !c.GetComponent<HumanHealth>().IsDead) Face(c, bone);
            if (shoot > 0.35f)
            {
                shoot = 0f;
                var c = cops[Random.Range(0, cops.Count)];
                if (c != null && !c.GetComponent<HumanHealth>().IsDead && c[Bone.Chest] != null && bone[Bone.Chest] != null)
                {
                    Vector3 o = c[Bone.Chest].t.position + Vector3.up * 0.2f, d = (bone[Bone.Chest].t.position - o).normalized;
                    HumanDamage.Shoot(o, d, 1.2f); Tracer(o, o + d * 15f);
                    Play(sfx, "Gunshot3", 0.25f);
                }
            }
            // he pushes through to one of them, and takes his head off
            if (victim != null && !victim.GetComponent<HumanHealth>().IsDead && bm != null)
            {
                Vector3 to = victim[Bone.Pelvis].t.position - bone[Bone.Pelvis].t.position; to.y = 0f;
                if (to.magnitude > 1.2f) bm.aiWish = to.normalized;
                else
                {
                    bm.aiWish = Vector3.zero;
                    var vh = victim.GetComponent<HumanHealth>(); var head = victim[Bone.Head];
                    if (head != null) { vh.Sever(head); BloodFX.Burst(head.t.position, 0.7f, 2f); }
                    vh.Die("Bone Guy");
                    bh.toughness = 1f;   // and then they mow him down
                }
            }
            yield return null;
        }
        if (bm != null) bm.aiWish = Vector3.zero;
    }

    // ------------------------------------------------------------------ the name tag (Scene 11)
    IEnumerator NameTag(Vector3 desk)
    {
        if (pm != null) pm.inputLocked = true;
        var cam = Camera.main; SaveCamera();
        var hc = cam.GetComponent<HumanCamera>(); if (hc != null) hc.enabled = false;
        Vector3 top = desk + Vector3.up * 0.82f;
        // the tag: off his chest, slammed on the desk
        var tag = Box(player[Bone.Chest].t.position, new Vector3(0.16f, 0.006f, 0.08f), Mat(new Color(0.92f, 0.92f, 0.9f)), Quaternion.identity, false);
        var text = Text(tag.transform, "SUBJECT 17");
        cam.transform.SetPositionAndRotation(top + new Vector3(0f, 0.55f, -0.45f), Quaternion.Euler(50f, 0f, 0f));
        Vector3 from = tag.transform.position; float t = 0f;
        while (t < 0.6f) { t += Time.deltaTime; tag.transform.position = Vector3.Lerp(from, top + Vector3.up * 0.004f, t / 0.6f); yield return null; }
        Shake(0.3f);
        Play(sfx, "Slam", 0.8f);
        // the pop up: his name
        askName = true; nameField = ""; Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        while (askName) yield return null;
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        PlayerName = nameField.Trim().Length > 0 ? nameField.Trim() : "17";
        PlayerPrefs.SetString("PlayerName", PlayerName); PlayerPrefs.Save();
        // closer: "17" rubbed out, his name written in
        Vector3 c0 = cam.transform.position, c1 = top + new Vector3(0f, 0.22f, -0.12f);
        for (t = 0f; t < 1f; t += Time.deltaTime) { cam.transform.position = Vector3.Lerp(c0, c1, t); yield return null; }
        string s = "SUBJECT 17";
        while (s.Length > 8) { s = s.Substring(0, s.Length - 1); text.text = s; yield return new WaitForSeconds(0.25f); }
        text.text = "";
        for (int i = 1; i <= PlayerName.Length; i++) { text.text = PlayerName.Substring(0, i); yield return new WaitForSeconds(0.18f); }
        yield return new WaitForSeconds(1.2f);
        if (hc != null) hc.enabled = true;
        RestoreCamera();
        if (pm != null) pm.inputLocked = false;
    }

    // ------------------------------------------------------------------ building
    GameObject door, gate; Light alarmLight;

    void ClearSet()
    {
        foreach (var g in made) if (g != null) Destroy(g);
        made.Clear();
        foreach (var n in npcs) if (n != null) Destroy(n.gameObject);
        npcs.Clear();
        door = gate = null; alarmLight = null;
    }

    // the facility: the pod room (his pod in the middle), a desk by the door, the door to the corridor, the corridor
    // to the pod hallway (behind a gate) and the way out at its far end
    void BuildLab(bool afterwards)
    {
        Vector3 o = Lab;
        var wall = Mat(new Color(0.32f, 0.34f, 0.36f)); var floor = Mat(new Color(0.2f, 0.21f, 0.22f)); var dark = Mat(new Color(0.12f, 0.12f, 0.13f));
        // pod room: 16 x 22, 4 high
        Room(o, 16f, 22f, 4f, wall, floor, true);
        // the door to the corridor, in the far wall
        door = Box(o + new Vector3(0f, 1.25f, 11.05f), new Vector3(1.6f, 2.5f, 0.15f), dark, Quaternion.identity);
        // the desk
        var wood = Mat(new Color(0.28f, 0.2f, 0.14f));
        Box(o + new Vector3(-5f, 0.4f, 8f), new Vector3(1.6f, 0.8f, 0.8f), wood, Quaternion.identity);
        // the other pods, along the sides
        for (int i = 0; i < 3; i++) for (int s = -1; s <= 1; s += 2)
            {
                Vector3 at = o + new Vector3(s * 4.5f, 0f, -6f + i * 3f);
                if (s > 0 && i == 1) continue;   // (Subject 16's: built by the scene that needs it)
                Pod(at, !afterwards, afterwards && i == 2, s < 0 ? 90f : -90f);
            }
        // corridor: 3 wide, from the door to the pod hallway
        Corridor(o + new Vector3(0f, 0f, 11f), 3f, 30f, 3.2f, wall, floor);
        // the pod hallway behind its gate, and the way out at the far end
        gate = Box(o + new Vector3(0f, 1.6f, 41f), new Vector3(3f, 3.2f, 0.2f), Mat(new Color(0.4f, 0.45f, 0.5f)), Quaternion.identity);
        Room(o + new Vector3(0f, 0f, 55f), 10f, 28f, 4f, wall, floor, false);
        for (int i = 0; i < 4; i++) Lamp(o + new Vector3(0f, 3.6f, -8f + i * 6f), new Color(0.7f, 0.8f, 1f), 2.2f, 10f);
        Lamp(o + new Vector3(0f, 3f, 25f), new Color(0.7f, 0.8f, 1f), 1.6f, 10f);
        Lamp(o + new Vector3(0f, 3.6f, 50f), new Color(0.7f, 0.8f, 1f), 2f, 12f);
        Lamp(o + new Vector3(0f, 3.6f, 62f), new Color(0.7f, 0.8f, 1f), 2f, 12f);
    }

    void BuildArena(Color floorCol)
    {
        Vector3 o = ArenaAt;
        Mood(new Color(1f, 0.98f, 0.95f), 1.1f, new Color(0.5f, 0.52f, 0.56f), 0f);
        var floor = Mat(floorCol); var line = Mat(floorCol * 0.75f); var wall = Mat(floorCol * 0.9f);
        Box(o + new Vector3(0f, -0.05f, 0f), new Vector3(28f, 0.1f, 28f), floor, Quaternion.identity);
        for (int i = -7; i <= 7; i++)
        {
            Box(o + new Vector3(i * 2f, 0.002f, 0f), new Vector3(0.04f, 0.004f, 28f), line, Quaternion.identity, false);
            Box(o + new Vector3(0f, 0.002f, i * 2f), new Vector3(28f, 0.004f, 0.04f), line, Quaternion.identity, false);
        }
        for (int s = -1; s <= 1; s += 2)
        {
            Box(o + new Vector3(s * 14.1f, 1.5f, 0f), new Vector3(0.2f, 3f, 28f), wall, Quaternion.identity);
            Box(o + new Vector3(0f, 1.5f, s * 14.1f), new Vector3(28f, 3f, 0.2f), wall, Quaternion.identity);
        }
    }

    void BuildCity()
    {
        Vector3 o = CityAt;
        var road = Mat(new Color(0.1f, 0.1f, 0.11f)); var walk = Mat(new Color(0.22f, 0.22f, 0.23f)); var lineM = Mat(new Color(0.8f, 0.75f, 0.4f));
        Box(o + new Vector3(0f, -0.05f, 120f), new Vector3(12f, 0.1f, 320f), road, Quaternion.identity);
        for (int s = -1; s <= 1; s += 2) Box(o + new Vector3(s * 9f, 0.05f, 120f), new Vector3(6f, 0.2f, 320f), walk, Quaternion.identity);
        for (int i = 0; i < 30; i++) Box(o + new Vector3(0f, 0.003f, -30f + i * 10f), new Vector3(0.15f, 0.006f, 4f), lineM, Quaternion.identity, false);
        // the ground beyond the street, where the giant stands
        Box(o + new Vector3(0f, -0.15f, 140f), new Vector3(400f, 0.1f, 420f), Mat(new Color(0.08f, 0.08f, 0.09f)), Quaternion.identity);
        var rnd = new System.Random(5);
        for (int i = 0; i < 14; i++)
            for (int s = -1; s <= 1; s += 2)
            {
                float h = 12f + (float)rnd.NextDouble() * 45f, w = 10f + (float)rnd.NextDouble() * 8f;
                var col = new Color(0.12f, 0.13f, 0.15f) * (0.8f + 0.4f * (float)rnd.NextDouble()); col.a = 1f;
                var b = Box(o + new Vector3(s * (14f + w / 2f), h / 2f, -20f + i * 22f), new Vector3(w, h, 18f), Mat(col), Quaternion.identity);
                b.name = "Building";
                // a few lit windows
                var lit = Mat(new Color(1f, 0.85f, 0.55f), 1.5f);
                for (int k = 0; k < 6; k++)
                    Box(b.transform.position + new Vector3(-s * (w / 2f + 0.02f), -h / 2f + 3f + (float)rnd.NextDouble() * (h - 4f), -7f + (float)rnd.NextDouble() * 14f), new Vector3(0.05f, 1.2f, 1.6f), lit, Quaternion.identity, false);
            }
        // buildings round the giant, to smash
        for (int i = 0; i < 6; i++)
        {
            var b = Box(o + new Vector3(40f + i * 9f, 15f, 160f + (i % 2) * 20f), new Vector3(8f, 30f, 8f), Mat(new Color(0.14f, 0.15f, 0.17f)), Quaternion.identity);
            b.name = "Building";
        }
        for (int i = 0; i < 6; i++) Lamp(o + new Vector3(i % 2 == 0 ? -6f : 6f, 6f, -10f + i * 25f), new Color(1f, 0.75f, 0.45f), 3f, 16f);
    }

    // a building the giant's fist hits comes apart
    void Smash(Vector3 at)
    {
        GameObject best = null; float bd = 30f;
        foreach (var g in made) if (g != null && g.name == "Building") { float d = Vector3.Distance(g.transform.position, at); if (d < bd) { bd = d; best = g; } }
        if (best == null) return;
        Vector3 c = best.transform.position, s = best.transform.localScale;
        for (int i = 0; i < 24; i++)
            HumanDebris.Wood(c + new Vector3((Random.value - 0.5f) * s.x, (Random.value - 0.2f) * s.y * 0.5f, (Random.value - 0.5f) * s.z), Random.insideUnitSphere * 12f + Vector3.up * 6f,
                Vector3.one * Random.Range(0.6f, 2f), Random.rotation, new Color(0.16f, 0.17f, 0.19f));
        Destroy(best);
        Shake(0.3f);
    }

    void Room(Vector3 c, float w, float d, float h, Material walls, Material floor, bool doorFar)
    {
        Box(c + new Vector3(0f, -0.05f, 0f), new Vector3(w, 0.1f, d), floor, Quaternion.identity);
        Box(c + new Vector3(0f, h + 0.05f, 0f), new Vector3(w, 0.1f, d), walls, Quaternion.identity);
        Box(c + new Vector3(-w / 2f - 0.05f, h / 2f, 0f), new Vector3(0.1f, h, d), walls, Quaternion.identity);
        Box(c + new Vector3(w / 2f + 0.05f, h / 2f, 0f), new Vector3(0.1f, h, d), walls, Quaternion.identity);
        // the far wall with a doorway (1.6 wide, or 3 for the hallway's way in) in the middle; the near wall whole, or
        // (the pod hallway) with a 3 m opening where the corridor comes in
        float side = (w - 1.6f) / 2f;
        if (doorFar) Box(c + new Vector3(0f, h / 2f, -d / 2f - 0.05f), new Vector3(w, h, 0.1f), walls, Quaternion.identity);
        else
        {
            float ns = (w - 3f) / 2f;
            Box(c + new Vector3(-(1.5f + ns / 2f), h / 2f, -d / 2f - 0.05f), new Vector3(ns, h, 0.1f), walls, Quaternion.identity);
            Box(c + new Vector3(1.5f + ns / 2f, h / 2f, -d / 2f - 0.05f), new Vector3(ns, h, 0.1f), walls, Quaternion.identity);
        }
        Box(c + new Vector3(-(0.8f + side / 2f), h / 2f, d / 2f + 0.05f), new Vector3(side, h, 0.1f), walls, Quaternion.identity);
        Box(c + new Vector3(0.8f + side / 2f, h / 2f, d / 2f + 0.05f), new Vector3(side, h, 0.1f), walls, Quaternion.identity);
        Box(c + new Vector3(0f, (h + 2.6f) / 2f, d / 2f + 0.05f), new Vector3(1.6f, h - 2.6f, 0.1f), walls, Quaternion.identity);
    }

    void Corridor(Vector3 start, float w, float len, float h, Material walls, Material floor)
    {
        Vector3 c = start + new Vector3(0f, 0f, len / 2f);
        Box(c + new Vector3(0f, -0.05f, 0f), new Vector3(w, 0.1f, len), floor, Quaternion.identity);
        Box(c + new Vector3(0f, h + 0.05f, 0f), new Vector3(w, 0.1f, len), walls, Quaternion.identity);
        Box(c + new Vector3(-w / 2f - 0.05f, h / 2f, 0f), new Vector3(0.1f, h, len), walls, Quaternion.identity);
        Box(c + new Vector3(w / 2f + 0.05f, h / 2f, 0f), new Vector3(0.1f, h, len), walls, Quaternion.identity);
    }

    // A pod (GlowingCube's design, 2026-11-22): no water. The subject stands inside four glass panes, facing out,
    // with the rig on the back wall behind him: the air pump at the top (its CO2 pipe out through the cap), the
    // emergency air tank under it, the power bank behind his neck and the electric unit at his lower back, whose
    // shocks make the simulation's pain real. yaw: the way the subject faces. Broken: shards on the floor and the rig
    // torn (the tank knocked over, wires hanging). Returns the glass, for breaking out.
    List<GameObject> Pod(Vector3 at, bool whole, bool broken, float yaw = 0f)
    {
        RigMats();
        var q = Quaternion.Euler(0f, yaw, 0f);
        System.Func<float, float, float, Vector3> L = (x, y, z) => at + q * new Vector3(x, y, z);
        Box(at + new Vector3(0f, 0.15f, 0f), new Vector3(1.4f, 0.3f, 1.4f), rigMetal, q);
        Box(at + new Vector3(0f, 2.75f, 0f), new Vector3(1.4f, 0.3f, 1.4f), rigMetal, q);
        // the rig: back plate, pump (with its fins), CO2 pipe, emergency tank, power bank, electric unit
        Box(L(0f, 1.45f, -0.57f), new Vector3(0.95f, 2.3f, 0.05f), rigDark, q, false);
        Box(L(-0.24f, 2.02f, -0.44f), new Vector3(0.32f, 0.22f, 0.2f), rigAir, q, false);
        for (int i = 0; i < 3; i++) Box(L(-0.24f, 1.95f + i * 0.07f, -0.33f), new Vector3(0.26f, 0.025f, 0.02f), rigDark, q, false);
        Box(L(-0.24f, 2.45f, -0.44f), new Vector3(0.06f, 0.6f, 0.06f), rigMetal, q, false);
        Box(L(-0.24f, 1.4f, -0.44f), new Vector3(0.26f, 0.8f, 0.2f), rigAir, q, false);
        Box(L(0.14f, 1.72f, -0.4f), new Vector3(0.2f, 0.13f, 0.1f), rigDark, q, false);
        Box(L(0.14f, 1.72f, -0.345f), new Vector3(0.04f, 0.02f, 0.01f), rigPower, q, false);
        Box(L(0.08f, 1.0f, -0.44f), new Vector3(0.42f, 0.26f, 0.2f), rigDark, q, false);
        Box(L(0.08f, 1.0f, -0.335f), new Vector3(0.34f, 0.03f, 0.01f), rigShock, q, false);
        var glass = new List<GameObject>();
        if (whole)
        {
            var g = Glass(new Color(0.6f, 0.85f, 1f, 0.18f));
            for (int i = 0; i < 4; i++)
            {
                var r = Quaternion.Euler(0f, i * 90f, 0f);
                glass.Add(Box(at + Vector3.up * 1.45f + r * new Vector3(0f, 0f, 0.62f), new Vector3(1.24f, 2.3f, 0.04f), g, r));
            }
        }
        if (broken)
        {
            var shard = Glass(new Color(0.7f, 0.9f, 1f, 0.35f));
            for (int i = 0; i < 14; i++)
                Box(at + new Vector3(Random.Range(-1.6f, 1.6f), 0.02f, Random.Range(-1.6f, 1.6f)), new Vector3(Random.Range(0.05f, 0.25f), 0.01f, Random.Range(0.05f, 0.3f)), shard, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), false);
            // a jagged stump of glass still in the frame
            Box(at + new Vector3(0.4f, 0.55f, 0.4f), new Vector3(0.5f, 0.5f, 0.03f), shard, Quaternion.Euler(0f, 45f, 8f), false);
            // a spare tank knocked over on the floor, the headset on the floor, wires torn out and hanging
            Box(L(0.55f, 0.12f, 0.75f), new Vector3(0.8f, 0.22f, 0.22f), rigAir, q * Quaternion.Euler(0f, 70f, 0f), false);
            Box(L(-0.6f, 0.05f, 0.7f), new Vector3(0.3f, 0.1f, 0.14f), rigDark, q * Quaternion.Euler(0f, 30f, 0f), false);
            for (int i = 0; i < 4; i++)
                Seg(L(-0.05f + i * 0.08f, 0.9f, -0.34f), L(-0.15f + i * 0.14f, 0.32f, -0.05f + (i % 2) * 0.12f), 0.015f, rigShock, null);
            Seg(L(-0.24f, 1.92f, -0.36f), L(-0.1f, 1.1f, -0.15f), 0.03f, rigAir, null);
        }
        return glass;
    }

    // the gear on a subject in his pod: the headset over his eyes (up on his forehead if it slipped), the breathing mask
    // on his mouth and its hose up to the pump, the power line from the power bank to the headset, and the electric
    // unit's wires into his body. All of it hangs on his parts (no colliders), so it moves with him. Returns it all,
    // so breaking out can tear it off.
    List<GameObject> Gear(HumanBody who, Vector3 podAt, float yaw, bool headsetUp = false)
    {
        var gear = new List<GameObject>();
        if (who == null) return gear;
        RigMats();
        var q = Quaternion.Euler(0f, yaw, 0f);
        Vector3 fwd = q * Vector3.forward, up = Vector3.up, right = q * Vector3.right;
        System.Func<float, float, float, Vector3> L = (x, y, z) => podAt + q * new Vector3(x, y, z);
        float P = HumanBody.P;
        var head = who[Bone.Head];
        if (head != null)
        {
            Vector3 hc = head.t.TransformPoint(0f, 12.6f * P, 0f), ht = head.t.position + head.t.up * 26f * P;
            // headset: visor and strap
            var visorAt = headsetUp ? hc + up * 0.15f + fwd * 0.08f : hc + fwd * 0.14f + up * 0.03f;
            var visorRot = headsetUp ? q * Quaternion.Euler(-55f, 0f, 0f) : q;
            gear.Add(Prop(visorAt, new Vector3(0.34f, 0.14f, 0.12f), rigHeadset, visorRot, head.t));
            gear.Add(Prop(visorAt + visorRot * new Vector3(0f, 0f, 0.061f), new Vector3(0.22f, 0.02f, 0.005f), rigPower, visorRot, head.t));
            // the strap: a band round the back and sides of his head
            Vector3 band = hc + up * (headsetUp ? 0.12f : 0.04f);
            gear.Add(Prop(band - fwd * 0.18f, new Vector3(0.3f, 0.05f, 0.03f), rigDark, q, head.t));
            gear.Add(Prop(band + right * 0.185f, new Vector3(0.03f, 0.05f, 0.3f), rigDark, q, head.t));
            gear.Add(Prop(band - right * 0.185f, new Vector3(0.03f, 0.05f, 0.3f), rigDark, q, head.t));
            // breathing mask, and its hose over his head and back to the pump
            Vector3 mask = hc + fwd * 0.17f - up * 0.09f, over = ht + up * 0.08f - fwd * 0.05f, pump = L(-0.24f, 2.12f, -0.4f);
            gear.Add(Prop(mask, new Vector3(0.15f, 0.1f, 0.09f), rigAir, q, head.t));
            gear.Add(Seg(mask + fwd * 0.03f + up * 0.05f, hc + fwd * 0.14f + up * 0.2f, 0.035f, rigAir, head.t));
            gear.Add(Seg(hc + fwd * 0.14f + up * 0.2f, over, 0.035f, rigAir, head.t));
            gear.Add(Seg(over, pump, 0.035f, rigAir, head.t));
            // power line: power bank to the headset
            gear.Add(Seg(L(0.14f, 1.75f, -0.35f), visorAt - fwd * 0.05f + right * 0.17f, 0.018f, rigPower, head.t));
        }
        // the electric unit's wires, into his back, waist and legs
        var unit = L(0.08f, 1.0f, -0.34f);
        foreach (var b in new[] { Bone.Chest, Bone.Spine, Bone.Pelvis, Bone.ThighL, Bone.ThighR, Bone.UpperArmL, Bone.UpperArmR })
        {
            var part = who[b]; if (part == null) continue;
            Vector3 end = part.t.TransformPoint(0f, (b == Bone.ThighL || b == Bone.ThighR ? -12f : b == Bone.UpperArmL || b == Bone.UpperArmR ? -8f : 5f) * P, 0f) - fwd * 0.1f;
            gear.Add(Seg(unit + right * Random.Range(-0.12f, 0.12f), end, 0.012f, rigShock, part.t));
        }
        return gear;
    }

    // tear the gear off (breaking out): gone, with a few bits flying
    void StripGear(List<GameObject> gear)
    {
        if (gear == null) return;
        foreach (var g in gear)
        {
            if (g == null) continue;
            if (g.transform.localScale.x > 0.1f)
                HumanDebris.Wood(g.transform.position, Random.insideUnitSphere * 2f + Vector3.up, g.transform.lossyScale, g.transform.rotation, g.GetComponent<MeshRenderer>().sharedMaterial.color);
            Destroy(g);
        }
        gear.Clear();
    }

    Material rigMetal, rigDark, rigAir, rigPower, rigShock, rigHeadset;
    void RigMats()
    {
        if (rigMetal != null) return;
        rigMetal = Mat(new Color(0.3f, 0.32f, 0.35f));
        rigDark = Mat(new Color(0.1f, 0.1f, 0.11f));
        rigAir = Mat(new Color(0.22f, 0.42f, 0.62f));
        rigPower = Mat(new Color(0.9f, 0.8f, 0.2f), 1.5f);
        rigShock = Mat(new Color(0.85f, 0.1f, 0.65f), 1.5f);
        rigHeadset = Mat(new Color(0.16f, 0.3f, 0.18f));
    }

    // a box with no collider at all (removed now, not at the end of the frame, since it may go on a body part),
    // stuck to a part if given
    GameObject Prop(Vector3 at, Vector3 size, Material m, Quaternion rot, Transform on)
    {
        var g = Box(at, size, m, rot, true);
        DestroyImmediate(g.GetComponent<Collider>());
        if (on != null) g.transform.SetParent(on, true);
        return g;
    }

    // a wire or hose from a to b
    GameObject Seg(Vector3 a, Vector3 b, float thick, Material m, Transform on)
    {
        Vector3 d = b - a; if (d.sqrMagnitude < 1e-6f) d = Vector3.up * 0.001f;
        return Prop((a + b) * 0.5f, new Vector3(thick, thick, d.magnitude), m, Quaternion.LookRotation(d), on);
    }

    void Shards(Vector3 at, Color c, int n)
    {
        for (int i = 0; i < n; i++)
            HumanDebris.Wood(at + Random.insideUnitSphere * 0.5f, Random.insideUnitSphere * 5f + Vector3.up * 2f, new Vector3(Random.Range(0.04f, 0.15f), 0.01f, Random.Range(0.04f, 0.2f)), Random.rotation, c);
    }

    void Tracer(Vector3 a, Vector3 b)
    {
        var t = Box((a + b) / 2f, new Vector3(0.03f, 0.03f, (b - a).magnitude), Mat(new Color(1f, 0.85f, 0.4f), 3f), Quaternion.LookRotation(b - a), false);
        Destroy(t, 0.06f);
    }

    // ------------------------------------------------------------------ people
    HumanBody Npc(string name, Vector3 at, float yaw, Color look)
    {
        var go = new GameObject(name);
        go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        var hb = go.AddComponent<HumanBody>(); go.AddComponent<HumanHealth>(); go.AddComponent<HumanGore>();
        var hm = go.AddComponent<HumanMotion>(); hm.playerControlled = false;
        go.AddComponent<HumanClips>();
        if (look.a > 0f) hb.SetFx(look, new Color(0f, 0f, 0f, 0f));
        npcs.Add(hb);
        return hb;
    }

    // Subject 5: Density at Iron III. Heavy as iron (5x), polished dark steel, punches that throw you (Iron III's
    // knockback, 10). tough: how hard he is to hurt (Arena 2: you can't, really; Scene 13: you can).
    HumanBody Veteran(Vector3 at, float yaw, float tough)
    {
        var v = Npc("Subject 5", at, yaw, new Color(0f, 0f, 0f, 0f));
        v.SetMassScale(5f);
        v.SetFx(new Color(0.62f, 0.63f, 0.66f, 1f), new Color(0f, 0f, 0f, 1f));
        var vm = v.GetComponent<HumanMotion>(); vm.steadfast = true;   // (Iron II: nothing knocks him over)
        v.GetComponent<HumanHealth>().toughness = tough;
        Fighter(v, PrologueFighter.Style.Veteran, 2.5f, 10f);
        return v;
    }

    PrologueFighter Fighter(HumanBody b, PrologueFighter.Style style, float force, float knock)
    {
        var f = b.gameObject.AddComponent<PrologueFighter>();
        f.style = style; f.punchForce = force; f.knock = knock; f.target = player;
        return f;
    }

    // a body standing in a pod (limp, held up by his rig)
    HumanBody Floating(Vector3 at, float yaw)
    {
        var go = new GameObject("Subject 16 (in his pod)"); go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        var hb = go.AddComponent<HumanBody>(); go.AddComponent<HumanHealth>(); go.AddComponent<HumanGore>();
        foreach (var p in hb.parts) if (p != null) { hb.Drive(p, 0.6f); if (p.rb != null) p.rb.useGravity = false; }
        npcs.Add(hb);
        return hb;
    }

    void Gun(HumanBody b)
    {
        var hand = b[Bone.HandR]; if (hand == null) return;
        var g = Box(hand.t.position, new Vector3(0.05f, 0.12f, 0.3f), Mat(new Color(0.05f, 0.05f, 0.05f)), hand.t.rotation, false);
        g.transform.SetParent(hand.t, true);
    }

    IEnumerator WalkTo(HumanBody who, Vector3 to, float stop, float maxTime)
    {
        var m = who != null ? who.GetComponent<HumanMotion>() : null; if (m == null) yield break;
        float t = 0f;
        while (t < maxTime && who != null)
        {
            Vector3 d = to - who[Bone.Pelvis].t.position; d.y = 0f;
            if (d.magnitude < stop) break;
            m.aiWish = d.normalized; t += Time.deltaTime;
            yield return null;
        }
        if (m != null) m.aiWish = Vector3.zero;
    }

    static void Face(HumanBody who, HumanBody at)
    {
        if (who == null || at == null) return;
        var m = who.GetComponent<HumanMotion>(); if (m == null) return;
        m.FaceTowards(Yaw(at[Bone.Pelvis].t.position - who[Bone.Pelvis].t.position));
    }
    static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
    static float Flat(Vector3 d) { d.y = 0f; return d.magnitude; }

    // ------------------------------------------------------------------ boxes, materials, lights, text
    static Material Mat(Color c, float glow = 0f)
    {
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = sh != null ? new Material(sh) : new Material(HumanBody.SharedMaterial());
        if (sh != null)
        {
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.15f);
            if (glow > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * glow); }
        }
        else m.SetColor("_Base", c);
        return m;
    }
    static Material Glass(Color c)
    {
        var m = Mat(c);
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
            m.SetFloat("_Smoothness", 0.9f);
        }
        return m;
    }

    GameObject Box(Vector3 centre, Vector3 size, Material mat, Quaternion rot, bool solid = true)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = "Prologue";
        g.transform.SetPositionAndRotation(centre, rot); g.transform.localScale = size;
        var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
        if (!solid) Destroy(g.GetComponent<Collider>());
        made.Add(g);
        return g;
    }

    Light Lamp(Vector3 at, Color c, float intensity, float range)
    {
        var g = new GameObject("Prologue light"); g.transform.position = at; made.Add(g);
        var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
        return l;
    }

    static TextMesh Text(Transform on, string s)
    {
        var g = new GameObject("Tag text"); g.transform.SetParent(on, false);
        g.transform.localPosition = new Vector3(0f, 0.6f, 0f); g.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        g.transform.localScale = new Vector3(1f / 0.16f, 1f / 0.08f, 1f) * 0.012f;
        var t = g.AddComponent<TextMesh>(); t.text = s; t.anchor = TextAnchor.MiddleCenter; t.alignment = TextAlignment.Center;
        t.fontSize = 48; t.color = new Color(0.1f, 0.1f, 0.12f);
        var f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); if (f != null) { t.font = f; g.GetComponent<MeshRenderer>().sharedMaterial = f.material; }
        return t;
    }

    // ------------------------------------------------------------------ the look: light, fog, the screen
    bool mood; Color moodSun; float moodInt; Color moodFill; float moodFog;
    void Mood(Color sun, float intensity, Color fill, float fog)
    {
        mood = true; moodSun = sun; moodInt = intensity; moodFill = fill; moodFog = fog;
        RenderSettings.fog = fog > 0f; RenderSettings.fogMode = FogMode.Exponential; RenderSettings.fogDensity = fog;
        RenderSettings.fogColor = fill * 0.6f; RenderSettings.ambientLight = fill;
        var cam = Camera.main; if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = fog > 0f ? fill * 0.6f : new Color(0.75f, 0.78f, 0.82f); }
    }
    void LateUpdate()
    {
        if (mood)
        {
            var sun = RenderSettings.sun;
            if (sun != null) { sun.color = moodSun; sun.intensity = moodInt; }
            var hl = FindAnyObjectByType<HumanLight>(); if (hl != null) { hl.sky = moodFill * 1.6f; hl.ground = moodFill; }
        }
        if (alarmLight != null) alarmLight.intensity = Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f ? 5f : 0.3f;
        if (camSaved && Camera.main != null && Camera.main.GetComponent<HumanCamera>() is HumanCamera hc && hc.enabled) camSaved = false;
    }

    bool camSaved; Vector3 camPos; Quaternion camRot;
    void SaveCamera() { var c = Camera.main; if (c == null) return; camSaved = true; camPos = c.transform.position; camRot = c.transform.rotation; }
    void RestoreCamera()
    {
        var c = Camera.main; if (c == null) return;
        var hc = c.GetComponent<HumanCamera>(); if (hc != null) hc.enabled = true;
    }

    void Shake(float k) { if (HumanCamera.Main != null && Camera.main != null) HumanCamera.Main.Shake(k, Camera.main.transform.position); }

    // ------------------------------------------------------------------ text and fades
    float fade = 1f, fadeTo, fadeSpeed = 1f, blurTo;
    Color overlay;
    string thought = ""; float thoughtT;
    string title = ""; float titleUntil;
    string prompt = "";
    bool askName; string nameField = "";
    void Think(string s) { thought = s; thoughtT = 4f; }
    void Title(string s, float secs) { title = s; titleUntil = Time.unscaledTime + secs; }

    static Texture2D white; GUIStyle small, big, mid;
    void OnGUI()
    {
        if (white == null) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }
        if (small == null)
        {
            small = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Italic }; small.normal.textColor = new Color(0.92f, 0.92f, 0.92f);
            big = new GUIStyle(small) { fontSize = 30, fontStyle = FontStyle.Bold };
            mid = new GUIStyle(small) { fontSize = 18, fontStyle = FontStyle.Normal };
        }
        if (overlay.a > 0f) { GUI.color = overlay; GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white); }
        if (fade > 0f) { GUI.color = new Color(0f, 0f, 0f, fade); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white); }
        GUI.color = Color.white;
        if (thoughtT > 0f) { GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(thoughtT)); GUI.Label(new Rect(0, Screen.height - 70, Screen.width, 30), thought, small); GUI.color = Color.white; }
        if (Time.unscaledTime < titleUntil) GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 50), title, big);
        if (prompt.Length > 0) GUI.Label(new Rect(0, Screen.height * 0.62f, Screen.width, 30), prompt, mid);
        if (askName)
        {
            float w = 360f, h = 130f; var r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            GUI.color = new Color(0f, 0f, 0f, 0.8f); GUI.DrawTexture(r, white); GUI.color = Color.white;
            GUI.Label(new Rect(r.x, r.y + 12, w, 30), "What's your name?", mid);
            var e = Event.current;   // (Enter, read before the text box gets the key and eats it)
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.character == '\n')) { askName = false; e.Use(); }
            GUI.SetNextControlName("name");
            nameField = GUI.TextField(new Rect(r.x + 40, r.y + 52, w - 80, 30), nameField, 12);
            GUI.FocusControl("name");
            GUI.Label(new Rect(r.x, r.y + 92, w, 26), "Enter", small);
        }
    }
}

// Someone he fights in the prologue. The Scared One keeps away, cowers, and only throws a weak punch when cornered.
// The Veteran walks him down and punches (each punch's knockback throws him; Iron III). Their punches are the punch
// clips; whatever part of him the fist reaches as it lands is hit.
[DefaultExecutionOrder(100)]
public class PrologueFighter : MonoBehaviour
{
    public enum Style { Scared, Veteran }
    public Style style;
    public HumanBody target;
    public float punchForce = 1.6f, knock;
    public float lastContact;   // the last time either of them hit the other

    HumanBody body; HumanMotion motion; HumanClips clips; HumanHealth health;
    float nextPunch; bool landed, wasStriking;

    void Start()
    {
        body = GetComponent<HumanBody>(); motion = GetComponent<HumanMotion>(); clips = GetComponent<HumanClips>(); health = GetComponent<HumanHealth>();
        lastContact = Time.time; nextPunch = Time.time + 2f;
        if (health != null) health.Damaged += (p, d, k) => lastContact = Time.time;
    }

    void Update()
    {
        if (body == null || motion == null || health == null || health.IsDead) { if (motion != null) motion.aiWish = Vector3.zero; return; }
        if (target == null && PrologueStory.Main != null) { var s = FindAnyObjectByType<HumanSandbox>(); if (s != null) target = s.Player; }
        if (target == null || target[Bone.Pelvis] == null) return;
        var th = target.GetComponent<HumanHealth>();
        Vector3 me = body[Bone.Pelvis].t.position, him = target[Bone.Pelvis].t.position;
        Vector3 to = him - me; to.y = 0f; float d = to.magnitude; Vector3 dir = d > 0.01f ? to / d : transform.forward;
        float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        bool targetDown = th == null || th.IsDead;

        if (style == Style.Scared)
        {
            // keeps his distance, backing off; cornered (or he's right on him) he lashes out, weakly
            if (d < 3f) motion.aiWish = -dir * 0.8f; else motion.aiWish = Vector3.zero;
            if (d < 1.4f && Time.time > nextPunch && !targetDown) { motion.aiWish = Vector3.zero; motion.FaceTowards(yaw); if (clips != null && clips.Punch(Random.value < 0.5f ? 1 : -1)) landed = false; nextPunch = Time.time + Random.Range(1.6f, 3f); }
            if (d >= 3f) motion.FaceTowards(yaw);
        }
        else
        {
            // walks him down and hits
            if (targetDown) { motion.aiWish = Vector3.zero; }
            else if (d > 1.15f) { motion.aiWish = dir; motion.aiSprint = d > 5f; }
            else
            {
                motion.aiWish = Vector3.zero; motion.FaceTowards(yaw);
                if (Time.time > nextPunch && clips != null && clips.Punch(Random.value < 0.5f ? 1 : -1)) { landed = false; nextPunch = Time.time + Random.Range(0.7f, 1.2f); }
            }
        }

        // a punch landing: whatever of him is in reach of either fist
        bool striking = clips != null && clips.PunchStriking;
        if (striking && !landed)
        {
            foreach (var hand in new[] { body[Bone.HandL], body[Bone.HandR] })
            {
                if (hand == null || hand.t == null) continue;
                BonePart hit = null; float best = 0.45f;
                foreach (var p in target.parts) if (p != null && !p.gone && p.t != null) { float dd = Vector3.Distance(p.t.position, hand.t.position); if (dd < best) { best = dd; hit = p; } }
                if (hit == null) continue;
                Vector3 hd = (hit.t.position - me); hd.y = 0f; hd.Normalize();
                PowerFx.Hit(hit, hit.t.position, hd, punchForce);
                if (knock > 0f) { PowerFx.Launch(target, hd * knock + Vector3.up * knock * 0.3f); PowerFx.Knock(target); if (HumanCamera.Main != null) HumanCamera.Main.Shake(0.6f, hit.t.position); }
                landed = true; lastContact = Time.time;
                break;
            }
        }
        wasStriking = striking;
    }
}
