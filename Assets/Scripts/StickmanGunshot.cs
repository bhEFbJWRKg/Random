using System.Collections.Generic;
using UnityEngine;

// Being shot: what a bullet does to the stickman's body (Bullets.cs flies it).
// (Part of StickmanController. You don't add this anywhere.)
public partial class StickmanController
{
    // ================= Being shot =================
    [Header("Gunshots")]
    [Tooltip("Damage from a 9mm at the muzzle to his chest (scaled by the body part and by how much energy the bullet still had)")]
    [SerializeField] private float gunshotDamage = 34f;
    [Tooltip("How hard a bullet shoves the part it hits (m/s it gives a body part)")]
    [SerializeField] private float gunshotPush = 2.5f;

    private float heartShot, liverShot, heartStopT;
    private readonly List<Anatomy.T> shotTissues = new List<Anatomy.T>();

    // A bullet hit this part at this point, going this way, with this much energy (100 = a 9mm at the muzzle).
    // Opens the entry (and exit) holes, does what it hit inside, and shoves him. Returns false if it wasn't one of his parts.
    // used: the energy it lost in him. passed: it came out the other side, at 'exit'
    public bool Shot(Rigidbody2D part, Vector2 point, Vector2 dir, float energy, StickmanController shooter,
                     out float used, out bool passed, out Vector2 exit)
    {
        used = energy; passed = false; exit = point;
        if (part == null || !partOf.TryGetValue(part, out int idx) || energy <= 0f) return false;
        Part p = parts[idx];
        if (p.gibbed) return false;
        dir = dir.normalized;
        bool aliveBefore = !IsDead;
        float bloodScale = BloodScale;
        shotTissues.Clear();
        Vector2 entry = point;
        int opened = 0;
        if (blood != null)
        {
            float rangeM = shooter != null ? Vector2.Distance(shooter.SmoothPosition, point) / UPM : 10f;   // how far the shot came from
            opened = blood.Bullet(p.rb, point - dir * 0.4f * UPM, dir, energy, UPM, shotTissues, out entry, out exit, out used, out passed, rangeM);
        }
        else { used = Mathf.Min(energy, 45f); passed = energy > used; exit = point + dir * p.radius * 2f; }
        if (blood != null && shotTissues.Count == 0 && opened == 0) { used = 0f; passed = true; exit = point; return true; }   // grazed the outline, missed the body

        float k = Mathf.Clamp01(energy / 100f);
        // The damage itself (health, adrenaline, a knock on the head...): the holes are made above, not by Wound
        float dealt = Wound(p, gunshotDamage * Mathf.Lerp(0.35f, 1f, k), entry, false, true, false);
        p.bleed = Mathf.Min(1f, p.bleed + opened * 0.035f * (1f - 0.5f * Sk(Skills.Id.Clotting)) * CorpseWet);
        if (opened > 0) { p.clotted = false; CheckJoints(p); }

        // What it went through inside
        string what = null;
        foreach (Anatomy.T t in shotTissues)
        {
            switch (t)
            {
                case Anatomy.T.Brain:
                    if (!IsDead) { Health = 0f; what = "through the brain"; }
                    break;
                case Anatomy.T.Heart:
                    heartShot = Mathf.Max(heartShot, 0.35f);
                    if (heartStopT <= 0f) heartStopT = Random.Range(4f, 9f);    // a few seconds of blood pressure left
                    p.internalBleed += 1.5f; what = what ?? "through the heart";
                    break;
                case Anatomy.T.Lung:
                    lungPuncture = Mathf.Max(lungPuncture, Mathf.Min(0.9f, lungPuncture + 0.45f));
                    p.internalBleed += 0.25f; what = what ?? "through a lung";
                    break;
                case Anatomy.T.Liver:
                    liverShot = Mathf.Min(1f, liverShot + 0.5f); p.internalBleed += 0.5f; what = what ?? "through the liver";
                    break;
                case Anatomy.T.Spleen: case Anatomy.T.Kidney:
                    p.internalBleed += 0.45f;
                    break;
                case Anatomy.T.Stomach: case Anatomy.T.Bowel: case Anatomy.T.Colon: case Anatomy.T.Bladder: case Anatomy.T.Gall:
                    p.internalBleed += 0.15f;
                    break;
                case Anatomy.T.Vessel:
                    if (aliveBefore && Random.value < 0.65f) CutArtery(p, $"an artery in the {p.key.Split('_')[0].ToLower()} (shot)", Random.Range(0.55f, 0.95f));
                    break;
                case Anatomy.T.Bone: case Anatomy.T.Marrow: case Anatomy.T.Teeth:
                    if (aliveBefore && Breakable(p) && !p.broken && p.key != "Head" && Random.value < (p.limb ? 0.8f : 0.35f)) Break(p, true, entry);
                    break;
            }
        }
        if (what != null) LogHealth($"shot {what}");
        else LogHealth(IsDead ? $"shot in the {p.key}, DEAD" : $"shot in the {p.key} ({dealt:0} damage)");

        // Blood: a fine mist back out of the entry, a jet out of the exit
        if (BloodSystem.Instance != null && bloodScale > 0.01f)
        {
            BloodSystem.Instance.Spray(entry, -dir + Vector2.up * 0.15f, 0.06f * bloodScale, p.rb.linearVelocity, 30f);
            if (passed) BloodSystem.Instance.Spray(exit, dir + Vector2.up * 0.08f, Mathf.Lerp(0.2f, 0.45f, k) * bloodScale, p.rb.linearVelocity, 16f);
        }

        // The shove: a bullet hands over the momentum it lost (small: guns don't throw people across rooms)
        float push = gunshotPush * UPM * Mathf.Clamp01(used / 60f);
        p.rb.linearVelocity += dir * push;
        Vector2 knock = dir * push * 0.6f;
        if (playerControlled) CameraFollow.Shake(0.25f + Mathf.Clamp01(dealt / 60f) * 0.4f);

        if (IsDead) GoRagdoll(knock, 0f, entry);
        else if (state == State.Normal && knockout <= 0f && Awareness(dealt) >= 1f && CanStand) { ApplyHit(knock, entry); stumbleT = 0f; gait = Gait.Start; }
        else if (state == State.Normal) GoRagdoll(knock, Awareness(dealt), entry);
        Hit?.Invoke(this, shooter, dealt);
        return true;
    }

    // Part of the organs check (every half second): a shot heart keeps going a few seconds, then stops
    private void ShotOrgans(float dt)
    {
        heartDamage = Mathf.Max(heartDamage, heartShot);
        liverDamage = Mathf.Max(liverDamage, liverShot);
        if (heartStopT > 0f && !IsDead)
        {
            heartStopT -= dt;
            if (heartStopT <= 0f) { Health = 0f; LogHealth("his heart gave out (shot)"); }
        }
    }

    private void ResetShots() { heartShot = liverShot = heartStopT = 0f; }
}
