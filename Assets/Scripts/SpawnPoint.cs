using System.Collections.Generic;
using UnityEngine;

// Where players appear. Add empty GameObjects with this on them around your map (on or just above the ground).
// Each player gets a different one; with none in the scene, everyone appears at the world origin.
public class SpawnPoint : MonoBehaviour
{
    private static readonly List<SpawnPoint> all = new List<SpawnPoint>();

    private void OnEnable() => all.Add(this);
    private void OnDisable() => all.Remove(this);

    // A spawn for this player number (the same order on every machine)
    public static Vector2 Pick(int player)
    {
        if (all.Count == 0) return World.Instance != null && World.Instance.Ready ? World.Instance.SpawnFor(player) : Vector2.zero;   // the generated world's street
        all.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return all[Mathf.Abs(player) % all.Count].transform.position;
    }

    // A random spawn, preferring ones far from everyone else (for respawning in deathmatch later)
    public static Vector2 Safest()
    {
        if (all.Count == 0) return World.Instance != null && World.Instance.Ready ? World.Instance.SpawnFor(Random.Range(0, 4)) : Vector2.zero;
        SpawnPoint best = all[Random.Range(0, all.Count)];
        float bestD = -1f;
        foreach (SpawnPoint sp in all)
        {
            float nearest = float.MaxValue;
            foreach (StickmanController s in StickmanController.All)
                if (s != null && !s.IsDead) nearest = Mathf.Min(nearest, Vector2.Distance(s.SmoothPosition, sp.transform.position));
            if (nearest > bestD) { bestD = nearest; best = sp; }
        }
        return best.transform.position;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, 0.4f);
        Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 2.5f);
    }
}
