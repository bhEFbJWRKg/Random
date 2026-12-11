using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Puts a player on the map when you press Play: as soon as the world's ground exists, your player prefab is made
// standing on it at the start of the world. If you already have a player in the scene, it leaves him alone.
// The prefab is found by itself in the editor (any prefab with RagdollBuilder and a StickmanController set to
// Player Controlled). For a built game, put it at Assets/Resources/Player.prefab. You don't add this anywhere.
public class PlayerSpawner : MonoBehaviour
{
    private GameObject prefab;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        foreach (StickmanController sc in FindObjectsByType<StickmanController>(FindObjectsSortMode.None))
            if (sc.IsPlayer) return;                               // there's one in the scene already
        GameObject p = FindPrefab();
        if (p == null) { Debug.LogWarning("[Spawn] No player in the scene and no player prefab found: make a prefab of your stickman (drag him from the Hierarchy into the Project window)."); return; }
        var s = new GameObject("Player spawner").AddComponent<PlayerSpawner>();
        s.prefab = p;
    }

    private static bool IsPlayerPrefab(GameObject g)
    {
        if (g == null || g.GetComponent<RagdollBuilder>() == null) return false;
        StickmanController sc = g.GetComponent<StickmanController>();
        return sc != null && sc.IsPlayer;
    }

    internal static GameObject FindPrefab()
    {
        GameObject r = Resources.Load<GameObject>("Player");
        if (IsPlayerPrefab(r)) return r;
#if UNITY_EDITOR
        string[] guids = AssetDatabase.FindAssets("t:Prefab");
        if (guids != null)
            foreach (string g in guids)
            {
                GameObject p = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                if (IsPlayerPrefab(p)) return p;
            }
#endif
        return null;
    }

    private void LateUpdate()
    {
        using var perf = PerfLog.Time(this, "LateUpdate");
        World w = World.Instance;
        if (w != null && !w.Ready) return;                         // the ground isn't there yet
        Vector3 at = prefab.transform.position;
        GameObject him = Instantiate(prefab);
        him.name = prefab.name;
        if (w != null)
        {
            // his feet just above the top of the ground at the start of the world
            float upm = w.UnitsPerMetre, px = w.PixelSize, x = w.SpawnFor(0).x;
            float surface = w.GroundAt(x);
            for (float y = w.GroundAt(x) + 30f * upm; y > w.GroundAt(x) - 50f * upm; y -= px)
                if (World.SolidAt(new Vector2(x, y))) { surface = y + px; break; }
            float feet = float.MaxValue;
            foreach (SpriteRenderer sr in him.GetComponentsInChildren<SpriteRenderer>(true))
                if (sr.sprite != null && sr.name.StartsWith("Foot")) feet = Mathf.Min(feet, sr.bounds.min.y);
            float below = feet < float.MaxValue ? him.transform.position.y - feet : 0f;
            at = new Vector3(x, surface + below + 0.03f * upm, him.transform.position.z);
            him.transform.position = at;
            foreach (Rigidbody2D rb in him.GetComponentsInChildren<Rigidbody2D>(true)) { rb.position = rb.transform.position; rb.linearVelocity = Vector2.zero; }
        }
        Debug.Log($"[Spawn] Player spawned at ({at.x:0.00}, {at.y:0.00})");
        Destroy(gameObject);
    }
}
