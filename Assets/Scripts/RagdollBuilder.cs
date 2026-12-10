using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

// Put this on the Player object, then use the component's ⋮ menu > "Build Ragdoll".
// Character faces right. Parts are found by name: Torso, Pelvis (optional), Head, UpperArm_Front, LowerArm_Front,
// Hand_Front, Thigh_Front, Shin_Front, Foot_Front, and the same with _Back.
// With a Pelvis, the torso is the chest and the waist bends. Without one, the legs attach to the torso as before.
public class RagdollBuilder : MonoBehaviour
{
    [Header("Joints")]
    [Tooltip("Resistance to bending, like muscle tone. 0 = noodle, 0.15 = unconscious human")]
    [SerializeField, Range(0f, 1f)] private float jointFriction = 0.15f;
    [Tooltip("How fast swinging limbs lose energy")]
    [SerializeField, Range(0f, 20f)] private float jointDamping = 6f;
    [Tooltip("Degrees before a limit where a limp joint starts to tighten, like a ligament")]
    [SerializeField, Range(0f, 30f)] private float cushionZone = 10f;
    [Tooltip("How hard a limp joint tightens as it nears its limit")]
    [SerializeField, Range(0f, 1000f)] private float cushionStrength = 300f;
    [Tooltip("Degrees a joint can be forced past its limit before it stops dead. In that bit it's pushed slowly back, " +
             "like a real joint giving a little at the end of its range")]
    [SerializeField, Range(0f, 10f)] private float limitGive = 3.5f;
    [Tooltip("How firmly a joint pushed past its limit is pushed back")]
    [SerializeField, Range(0f, 2000f)] private float limitPushBack = 450f;
    [Tooltip("How hard his back holds itself straight even when he's limp (ligaments and the spine itself). 0 = it only stops at its limits")]
    [SerializeField, Range(0f, 600f)] private float spineSpring = 220f;

    [Header("Joint positions (in pixels of the sprites, small changes)")]
    [Tooltip("Moves both shoulders down from the top of the chest")]
    [SerializeField, Range(-3f, 3f)] private float shoulderDrop = 0.75f;
    [Tooltip("Moves both hips down on the pelvis (the legs start lower)")]
    [SerializeField, Range(-3f, 3f)] private float hipDrop = 0.75f;

    [Header("Spine")]
    [Tooltip("Split the body into chest (Torso) and hips (Pelvis) with a bendable waist. Build Ragdoll creates the Pelvis for you.")]
    [SerializeField] private bool buildSpine = true;
    [HideInInspector, SerializeField] private Sprite pelvisSprite;   // old field, moved into the Skin slots

    [Header("Skin")]
    [Tooltip("Drag a Skin asset here to load all of its sprites into the slots below at once. " +
             "Make one with right-click in the Project window > Create > Stickman > Skin, or with the ⋮ menu > Save Skin As New Asset.")]
    [SerializeField] private StickmanSkin skin;
    [Tooltip("Drag a sprite into each body part. The body updates straight away, and the joints and colliders refit to the new sprite's size.")]
    [SerializeField] private BodySprites bodySprites = new BodySprites();
    [Tooltip("Optional. Every time this stickman spawns he picks one of these at random. Leave empty to always use the slots above.")]
    [SerializeField] private StickmanSkin[] randomSkins;

    [Header("Height and bulk (random every spawn, like the skin tone)")]
    [Tooltip("Give every stickman his own height when he spawns. The trunk, arms and legs all get longer or shorter together, pixel by pixel, so the art stays sharp")]
    [SerializeField] private bool randomHeight = true;
    [Tooltip("Average height compared with the sprites as drawn (1 = as drawn)")]
    [SerializeField, Range(0.8f, 1.1f)] private float averageHeight = 0.95f;
    [Tooltip("How much heights vary around the average. Most people land close to it, very tall or short ones are rare")]
    [SerializeField, Range(0f, 0.1f)] private float heightSpread = 0.03f;
    [Tooltip("The shortest and tallest allowed (1 = as drawn, 0.9 = 10% shorter)")]
    [SerializeField] private Vector2 heightLimits = new Vector2(0.88f, 1f);
    [Space]
    [Tooltip("Give every stickman his own bulk when he spawns: the whole body bigger or smaller, like scaling it 1-1-1 to 1.1-1.1-1.1. Mixes with the height")]
    [SerializeField] private bool randomBulk = true;
    [Tooltip("Average bulk (1 = as drawn, 2 = twice the size in every direction)")]
    [SerializeField, Range(0.5f, 2f)] private float averageBulk = 1f;
    [Tooltip("How much bulk varies around the average")]
    [SerializeField, Range(0f, 0.3f)] private float bulkSpread = 0.05f;
    [Tooltip("The smallest and biggest bulk allowed")]
    [SerializeField] private Vector2 bulkLimits = new Vector2(0.9f, 1.15f);

    // How he came out compared with the sprites as drawn (1 = as drawn)
    public float HeightScale { get; private set; } = 1f;
    public float Bulk { get; private set; } = 1f;
    private float chosenHeight = -1f, chosenBulk = -1f;
    private readonly List<Sprite> madeSprites = new List<Sprite>();

    [Header("Weight")]
    [Tooltip("Extra gravity on the body. 1 = normal; a bit above 1 makes him fall heavy instead of floaty")]
    [SerializeField, Range(0.5f, 2f)] private float bodyGravity = 1.25f;
    [Tooltip("How quickly limbs stop sliding and rolling once they're on the ground. Makes impacts thud and settle")]
    [SerializeField, Range(0f, 20f)] private float groundGrip = 6f;
    [Tooltip("How much a limb's spin is absorbed when it slams into the ground")]
    [SerializeField, Range(0f, 1f)] private float impactAbsorb = 0.5f;

    [Header("Physics")]
    [SerializeField] private float friction = 0.8f;
    [Tooltip("Physics steps per second. Higher = joints stretch less on impact")]
    [SerializeField] private int physicsRate = 100;

    [Header("Mouse drag (Game view)")]
    [SerializeField] private float grabStrength = 10f;
    [SerializeField] private float grabRadius = 0.2f;

    private enum Shape { Capsule, Circle, Foot }

    private class Part
    {
        public string key, parentKey;
        public float mass, min, max; // limits in degrees, + = swing toward facing direction
        public int order;
        public Shape shape;
        public Transform t;
        public string Base => key.Split('_')[0];
    }

    private static List<Part> Define(bool hasPelvis)
    {
        // Joint limits in degrees, from measured human ranges of motion (side view; + = swings toward the way he faces).
        // Neck: bending forward 45.0, back 55.0. Waist (between his chest and hips only, the rest of the spine is in the chest): forward 35.0, back 10.0. Shoulder: forward and up 180.0, back 60.0.
        // Elbow: bends 150.0, straightens 2.5 past straight. Wrist: down 80.0, up 70.0. Hip: forward 120.0, back 30.0.
        // Knee: bends 135.0, straightens 2.5 past straight. Ankle: toes down 50.0, toes up 20.0.
        var list = new List<Part>
        {
            new Part { key = "Torso", mass = hasPelvis ? 6f : 10f, order = 0, shape = Shape.Capsule },
            new Part { key = "Head", parentKey = "Torso", mass = 2f, min = -45.0f, max = 55.0f, order = 1, shape = Shape.Circle },
        };
        // The waist: bends forward much further than back, like a real spine
        if (hasPelvis)
            list.Add(new Part { key = "Pelvis", parentKey = "Torso", mass = 4f, min = -10.0f, max = 35.0f, order = 0, shape = Shape.Capsule });

        string hips = hasPelvis ? "Pelvis" : "Torso";
        foreach (string side in new[] { "_Back", "_Front" })
        {
            bool front = side == "_Front";
            int leg = front ? 2 : -1, arm = front ? 3 : -2;
            list.Add(new Part { key = "UpperArm" + side, parentKey = "Torso",           mass = 1f,   min = -60.0f,  max = 180.0f, order = arm, shape = Shape.Capsule });
            list.Add(new Part { key = "LowerArm" + side, parentKey = "UpperArm" + side, mass = 0.8f, min = -2.5f,   max = 150.0f, order = arm, shape = Shape.Capsule });
            list.Add(new Part { key = "Hand" + side,     parentKey = "LowerArm" + side, mass = 0.4f, min = -80.0f,  max = 70.0f,  order = arm, shape = Shape.Circle });
            list.Add(new Part { key = "Thigh" + side,    parentKey = hips,              mass = 2.5f, min = -30.0f,  max = 120.0f, order = leg, shape = Shape.Capsule });
            list.Add(new Part { key = "Shin" + side,     parentKey = "Thigh" + side,    mass = 1.5f, min = -135.0f, max = 2.5f,   order = leg, shape = Shape.Capsule });
            list.Add(new Part { key = "Foot" + side,     parentKey = "Shin" + side,     mass = 0.6f, min = -50.0f,  max = 20.0f,  order = leg, shape = Shape.Foot });
        }
        return list;
    }

    // How stiff each kind of joint is compared to the base Joint Friction / Joint Damping.
    // Neck and spine are held firmly, shoulders and wrists swing loosely.
    private static float Stiffness(string childBase)
    {
        switch (childBase)
        {
            case "Head": return 2.0f;     // neck
            case "Pelvis": return 6f;     // spine: it doesn't flop
            case "UpperArm": return 0.6f; // shoulder
            case "LowerArm": return 0.8f; // elbow
            case "Hand": return 0.5f;     // wrist
            case "Thigh": return 1.0f;    // hip
            case "Shin": return 1.0f;     // knee
            case "Foot": return 0.8f;     // ankle
            default: return 1f;
        }
    }

    // ---------- Sprite geometry ----------
    private static Bounds B(Part p) => p.t.GetComponent<SpriteRenderer>().sprite.bounds;

    // Where this part attaches to its parent, in its own local space
    private static Vector2 OwnAnchor(Part p)
    {
        Bounds b = B(p);
        float w = b.size.x, h = b.size.y;
        Vector2 c = b.center;
        switch (p.Base)
        {
            case "Head": return c + new Vector2(0, -h / 2 + h * 0.05f);
            case "Hand": return c + new Vector2(0, h * 0.15f);
            case "Foot": return c + new Vector2(-(w / 2 - h / 2) + w * 0.13f, h * 0.1f);   // the heel sticks out behind the ankle, so he can stand on it
            default:     return c + new Vector2(0, h / 2 - w / 2);
        }
    }

    // Where this part attaches on the parent, in the parent's local space
    private Vector2 ParentAnchor(Part p, Part parent)
    {
        Bounds b = B(parent);
        float w = b.size.x, h = b.size.y;
        Vector2 c = b.center;
        float px = 1f / Mathf.Max(1f, parent.t.GetComponent<SpriteRenderer>().sprite.pixelsPerUnit);   // one sprite pixel
        if (p.Base == "Head") return c + new Vector2(0, h / 2 - w * 0.1f);                           // neck
        if (p.Base == "UpperArm") return c + new Vector2(0, h / 2 - w / 2 - shoulderDrop * px);      // shoulder
        if (p.Base == "Thigh") return c + new Vector2(0, -(h / 2 - w / 2) - hipDrop * px);           // hip
        return c + new Vector2(0, -(h / 2 - w / 2));                                                  // waist, elbow, knee, wrist, ankle
    }

    // The hinge's hard stop: the joint's real limit plus a little give (Unity counts hinge angles opposite to rotation)
    private JointAngleLimits2D HardLimits(Part p) { float g = GiveFor(p.Base); return new JointAngleLimits2D { min = -(p.max + g), max = -(p.min - g) }; }
    public float LimitGive => limitGive;
    // How far this joint can be forced past its limit: the spine none at all (it just stops)
    public float GiveFor(string bone) => bone.StartsWith("Pelvis") ? 0f : limitGive;

    // ---------- Build (edit mode) ----------
    [ContextMenu("Build Ragdoll")]
    private void Build()
    {
#if UNITY_EDITOR
        if (Application.isPlaying) { Debug.LogWarning("Ragdoll: stop Play mode before building."); return; }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Build Ragdoll");

        // Prefab instances can't have their children re-parented, so unpack first
        if (PrefabUtility.IsPartOfPrefabInstance(gameObject))
        {
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(gameObject);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.UserAction);
            Debug.Log("Ragdoll: unpacked the Player prefab so its parts could be un-nested. " +
                      "Drag Player into your Prefabs folder to make it a prefab again.", this);
        }

        Undo.RegisterFullObjectHierarchyUndo(gameObject, "Build Ragdoll");
        PutOn(bodySprites, true);   // build with whatever is in the Skin slots

        Transform[] all = GetComponentsInChildren<Transform>(true);
        bool hasPelvis = false;
        foreach (Transform t in all) if (t != transform && t.name.StartsWith("Pelvis")) hasPelvis = true;

        // Spine: create the Pelvis object if it isn't there yet
        if (buildSpine && !hasPelvis)
        {
            if (!CreatePelvis(all)) return;
            all = GetComponentsInChildren<Transform>(true);
            hasPelvis = true;
        }
        if (!buildSpine && hasPelvis)
            Debug.LogWarning("Ragdoll: Build Spine is off, so the Pelvis object is ignored. Delete it or turn Build Spine on.", this);
        hasPelvis &= buildSpine;

        List<Part> parts = Define(hasPelvis);
        var byKey = new Dictionary<string, Part>();
        foreach (Part p in parts)
        {
            foreach (Transform t in all)
                if (t != transform && t.name.StartsWith(p.key)) { p.t = t; break; }

            if (p.t == null) { Debug.LogError($"Ragdoll: no child whose name starts with '{p.key}'", this); return; }
            SpriteRenderer sr = p.t.GetComponent<SpriteRenderer>();
            if (sr == null || sr.sprite == null) { Debug.LogError($"Ragdoll: '{p.t.name}' has no sprite", this); return; }
            sr.sortingOrder = p.order;
            byKey[p.key] = p;
        }

        // Upright root, all parts direct children, no rotation or scale
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;
        foreach (Part p in parts)
        {
            Undo.SetTransformParent(p.t, transform, "Build Ragdoll");
            p.t.localRotation = Quaternion.identity;
            p.t.localScale = Vector3.one;
        }

        // Remove old joints first, then old colliders
        foreach (Part p in parts)
            foreach (Joint2D j in p.t.GetComponents<Joint2D>()) Undo.DestroyObjectImmediate(j);
        foreach (Part p in parts)
            foreach (Collider2D c in p.t.GetComponents<Collider2D>()) Undo.DestroyObjectImmediate(c);

        // Stand him up: place every part in world space, chained from the torso
        foreach (Part p in parts)
        {
            if (p.parentKey == null) { p.t.localPosition = Vector3.zero; continue; }
            Part parent = byKey[p.parentKey];
            Vector3 joint = parent.t.TransformPoint(ParentAnchor(p, parent));
            Vector3 own = p.t.TransformVector(OwnAnchor(p));
            p.t.position = new Vector3(joint.x - own.x, joint.y - own.y, transform.position.z);
        }

        // Physics bodies and colliders
        foreach (Part p in parts)
        {
            GameObject go = p.t.gameObject;
            Rigidbody2D rb = go.GetComponent<Rigidbody2D>();
            if (rb == null) rb = Undo.AddComponent<Rigidbody2D>(go);
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.simulated = true;
            rb.gravityScale = 1f;
            rb.constraints = RigidbodyConstraints2D.None;
            rb.mass = p.mass;
            rb.angularDamping = 0.05f; // air only, joint damping is handled below
            rb.linearDamping = 0.05f;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            Bounds b = B(p);
            if (p.shape == Shape.Circle)
            {
                var cc = Undo.AddComponent<CircleCollider2D>(go);
                cc.radius = Mathf.Min(b.size.x, b.size.y) * 0.5f * 0.95f;
                cc.offset = b.center;
            }
            else
            {
                var cap = Undo.AddComponent<CapsuleCollider2D>(go);
                cap.direction = p.shape == Shape.Foot ? CapsuleDirection2D.Horizontal : CapsuleDirection2D.Vertical;
                cap.size = (Vector2)b.size * 0.95f;
                cap.offset = b.center;
            }
        }

        // Joints
        foreach (Part p in parts)
        {
            if (p.parentKey == null) continue;
            Part parent = byKey[p.parentKey];

            var h = Undo.AddComponent<HingeJoint2D>(p.t.gameObject);
            h.connectedBody = parent.t.GetComponent<Rigidbody2D>();
            h.autoConfigureConnectedAnchor = false;
            h.anchor = OwnAnchor(p);
            h.connectedAnchor = ParentAnchor(p, parent);
            h.enableCollision = false;
            h.useMotor = false; // joint friction is set at runtime

            // Unity counts hinge angles the opposite way from rotation, so flip
            h.useLimits = true;
            h.limits = HardLimits(p);
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
        Debug.Log($"Ragdoll: built{(hasPelvis ? " with a bendable spine" : "")}. Press Play and drag him in the Game view.", this);
#endif
    }

#if UNITY_EDITOR
    // Makes the hips object: a sprite named Pelvis under Player, styled like the torso
    private bool CreatePelvis(Transform[] all)
    {
        Transform torsoT = null;
        foreach (Transform t in all) if (t != transform && t.name.StartsWith("Torso")) { torsoT = t; break; }
        if (torsoT == null) { Debug.LogError("Ragdoll: can't build a spine without a Torso.", this); return false; }

        Sprite sprite = bodySprites.pelvis != null ? bodySprites.pelvis : pelvisSprite;
        if (sprite == null)
        {
            foreach (string guid in AssetDatabase.FindAssets("Pelvis t:Sprite"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (o is Sprite sp && sp.name.StartsWith("Pelvis")) { sprite = sp; break; }
                if (sprite != null) break;
            }
        }
        if (sprite == null)
        {
            Debug.LogError("Ragdoll: no Pelvis sprite found. Import Pelvis.png from Spine_HD.zip (Pixels Per Unit 64), " +
                           "or drag a hips sprite into the Skin > Pelvis slot, then Build Ragdoll again.", this);
            return false;
        }

        var go = new GameObject("Pelvis");
        Undo.RegisterCreatedObjectUndo(go, "Build Ragdoll");
        go.transform.SetParent(transform, false);
        go.transform.position = torsoT.position + Vector3.down * 0.3f;
        go.layer = torsoT.gameObject.layer;

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        SpriteRenderer torsoSr = torsoT.GetComponent<SpriteRenderer>();
        if (torsoSr != null)
        {
            sr.sharedMaterial = torsoSr.sharedMaterial;
            sr.color = torsoSr.color;
            sr.sortingLayerID = torsoSr.sortingLayerID;
            sr.flipX = torsoSr.flipX;

            // The spine needs the shorter chest sprite, or he ends up too tall
            if (torsoSr.sprite != null && torsoSr.sprite.bounds.size.y > 0.68f)
                Debug.LogWarning("Ragdoll: your Torso sprite is still the full-length one. Replace Torso.png with the chest " +
                                 "version from Spine_HD.zip, or he'll be taller than before.", this);
        }
        Debug.Log("Ragdoll: created the Pelvis for the spine.", this);
        return true;
    }
#endif

    // ---------- Skin ----------
    private static Transform FindPart(Transform root, Transform[] all, string key)
    {
        foreach (Transform t in all)
            if (t != root && t.name.StartsWith(key)) return t;
        return null;
    }

    // Puts the sprites on the body parts (empty slots leave that part as it is). Returns true if any part changed size.
    private bool PutOn(BodySprites set, bool undo)
    {
        if (set == null) return false;
        Transform[] all = GetComponentsInChildren<Transform>(true);
        bool resized = false;
        foreach (string k in BodySprites.Keys)
        {
            Sprite s = set.Get(k);
            if (s == null) continue;
            Transform t = FindPart(transform, all, k);
            SpriteRenderer sr = t != null ? t.GetComponent<SpriteRenderer>() : null;
            if (sr == null || sr.sprite == s) continue;
            if (sr.sprite == null || (sr.sprite.bounds.size - s.bounds.size).sqrMagnitude > 1e-6f
                || (sr.sprite.bounds.center - s.bounds.center).sqrMagnitude > 1e-6f) resized = true;
#if UNITY_EDITOR
            if (undo) Undo.RecordObject(sr, "Change skin");
#endif
            sr.sprite = s;
        }
        return resized;
    }

    // Copies the sprites currently on the body into a set of slots
    private void TakeOff(BodySprites into)
    {
        Transform[] all = GetComponentsInChildren<Transform>(true);
        foreach (string k in BodySprites.Keys)
        {
            Transform t = FindPart(transform, all, k);
            SpriteRenderer sr = t != null ? t.GetComponent<SpriteRenderer>() : null;
            if (sr != null && sr.sprite != null) into.Set(k, sr.sprite);
        }
    }

    // Refits the joints, colliders and part positions to the sprites, so a bigger head or longer arm still lines up.
    // The same maths as Build Ragdoll, but it only adjusts what's already there.
    private void FitToSprites(bool undo)
    {
        Transform[] all = GetComponentsInChildren<Transform>(true);
        bool hasPelvis = FindPart(transform, all, "Pelvis") != null;
        List<Part> parts = Define(hasPelvis);
        var byKey = new Dictionary<string, Part>();
        foreach (Part p in parts)
        {
            p.t = FindPart(transform, all, p.key);
            SpriteRenderer sr = p.t != null ? p.t.GetComponent<SpriteRenderer>() : null;
            if (sr == null || sr.sprite == null) return;   // not a full body, leave it alone
            byKey[p.key] = p;
        }

        foreach (Part p in parts)
        {
            Bounds b = B(p);
#if UNITY_EDITOR
            if (undo) Undo.RecordObject(p.t, "Change skin");
#endif
            // Stand the part on its joint again
            if (p.parentKey != null)
            {
                Part parent = byKey[p.parentKey];
                Vector3 joint = parent.t.TransformPoint(ParentAnchor(p, parent));
                Vector3 own = p.t.TransformVector(OwnAnchor(p));
                p.t.position = new Vector3(joint.x - own.x, joint.y - own.y, p.t.position.z);
            }

            foreach (Collider2D c in p.t.GetComponents<Collider2D>())
            {
#if UNITY_EDITOR
                if (undo) Undo.RecordObject(c, "Change skin");
#endif
                if (c is CircleCollider2D cc) { cc.radius = Mathf.Min(b.size.x, b.size.y) * 0.5f * 0.95f; cc.offset = b.center; }
                else if (c is CapsuleCollider2D cap) { cap.size = (Vector2)b.size * 0.95f; cap.offset = b.center; }
            }

            if (p.parentKey == null) continue;
            Rigidbody2D parentRb = byKey[p.parentKey].t.GetComponent<Rigidbody2D>();
            foreach (HingeJoint2D h in p.t.GetComponents<HingeJoint2D>())
            {
                if (h.connectedBody != parentRb) continue;
#if UNITY_EDITOR
                if (undo) Undo.RecordObject(h, "Change skin");
#endif
                h.autoConfigureConnectedAnchor = false;
                h.anchor = OwnAnchor(p);
                h.connectedAnchor = ParentAnchor(p, byKey[p.parentKey]);
                h.useLimits = true;
                h.limits = HardLimits(p);                    // the exact limits, even on a prefab built before they changed
            }
        }
    }

    // Puts a skin on this stickman from code (a spawner can call this before the first frame)
    public void Wear(StickmanSkin s)
    {
        if (s == null) return;
        if (PutOn(s.sprites, false)) FitToSprites(false);
    }

    // At spawn: a random skin from the list (or the slots), then his height
    private void WearOnSpawn()
    {
        var pool = new List<StickmanSkin>();
        if (randomSkins != null) foreach (StickmanSkin s in randomSkins) if (s != null) pool.Add(s);
        StickmanSkin pick = pool.Count > 0 ? pool[Random.Range(0, pool.Count)] : null;
        if (pick != null) PutOn(pick.sprites, false); else PutOn(bodySprites, false);
        bool refit = true;   // always fit the joints to the sprites at spawn (prefabs saved before a fix pick it up)

        float height = chosenHeight > 0f ? chosenHeight : randomHeight ? Bell(averageHeight, heightSpread, heightLimits) : 1f;
        float bulk = chosenBulk > 0f ? chosenBulk : randomBulk ? Bell(averageBulk, bulkSpread, bulkLimits) : 1f;
        if (Mathf.Abs(height - 1f) > 0.005f || Mathf.Abs(bulk - 1f) > 0.005f)
        {
            float lowBefore = Lowest();
            if (Resize(height, bulk)) { FitToSprites(false); refit = false; }
            float lowAfter = Lowest();
            transform.position += Vector3.up * (lowBefore - lowAfter);   // keep his feet where they were (not sunk into the ground)
        }
        if (refit) FitToSprites(false);
    }

    // Choose his height or bulk from code (a spawner, a character creator). 1 = as drawn. Call it before his first frame.
    public void SetHeight(float scale) => chosenHeight = Mathf.Clamp(scale, 0.75f, 1.3f);
    public void SetBulk(float scale) => chosenBulk = Mathf.Clamp(scale, 0.3f, 3f);

    // A bell curve: most land near the average, the far ends are rare
    private static float Bell(float average, float spread, Vector2 limits)
    {
        float u1 = 1f - Random.value, u2 = Random.value;
        float gauss = Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Cos(2f * Mathf.PI * u2);
        return Mathf.Clamp(average + gauss * spread, Mathf.Min(limits.x, limits.y), Mathf.Max(limits.x, limits.y));
    }

    private float Lowest()
    {
        float low = float.MaxValue;
        foreach (SpriteRenderer sr in GetComponentsInChildren<SpriteRenderer>())
            if (sr.sprite != null) low = Mathf.Min(low, sr.bounds.min.y);
        return low == float.MaxValue ? 0f : low;
    }

    // Height: the trunk, arms and legs all stretch by the same amount, so he stays in proportion.
    // The head, hands and feet keep their size (a tall man doesn't have a bigger foot in proportion).
    private static bool Stretches(string key)
    {
        switch (key.Split('_')[0])
        {
            case "Torso": case "Pelvis": case "Thigh": case "Shin": case "UpperArm": case "LowerArm": return true;
            default: return false;
        }
    }

    // Height adds or removes rows of pixels through the middle of each part, so the rounded ends stay pixel-sharp.
    // Bulk makes every pixel bigger (the same as scaling the whole stickman), so nothing gets blurry either.
    private bool Resize(float height, float bulk)
    {
        Transform[] all = GetComponentsInChildren<Transform>(true);
        bool any = false;
        foreach (string k in BodySprites.Keys)
        {
            Transform t = FindPart(transform, all, k);
            SpriteRenderer sr = t != null ? t.GetComponent<SpriteRenderer>() : null;
            if (sr == null || sr.sprite == null) continue;
            Sprite s = sr.sprite;
            int w = Mathf.RoundToInt(s.rect.width), h = Mathf.RoundToInt(s.rect.height);
            int rows = Stretches(k) ? Mathf.RoundToInt(h * (height - 1f)) : 0;
            if (rows < 0) rows = Mathf.Min(0, Mathf.Max(rows, -(h - Mathf.Max(w, 4) - 2)));   // shortening: never shorter than it is wide (it has to stay a limb)
            if (rows == 0 && Mathf.Abs(bulk - 1f) < 0.005f) continue;

            Texture2D src = StickmanBlood.ReadSprite(sr);
            if (src == null) continue;
            Color[] from = src.GetPixels();
            Destroy(src);
            int nh = h + rows, mid = h / 2;
            var to = new Color[w * nh];
            for (int y = 0; y < nh; y++)
            {
                // Below the middle: the original rows. Above it: the original top, shifted. In the gap: the middle row repeated
                int sy = y < mid ? y : rows > 0 ? (y < mid + rows ? mid : y - rows) : y - rows;
                sy = Mathf.Clamp(sy, 0, h - 1);
                System.Array.Copy(from, sy * w, to, y * w, w);
            }
            var tex = new Texture2D(w, nh, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = s.name + " (sized)" };
            tex.SetPixels(to);
            tex.Apply();
            Vector2 pivot = new Vector2(s.pivot.x / w, s.pivot.y / h);   // same relative pivot (the centre, usually)
            Sprite made = Sprite.Create(tex, new Rect(0, 0, w, nh), pivot, s.pixelsPerUnit / bulk, 0, SpriteMeshType.FullRect);
            made.name = s.name;
            madeSprites.Add(made);
            sr.sprite = made;

            // A longer or bulkier part weighs more (bulk counts twice: wider and taller)
            Rigidbody2D rb = t.GetComponent<Rigidbody2D>();
            if (rb != null) rb.mass *= nh / (float)h * bulk * bulk;
            any = true;
        }
        if (any) { HeightScale = height; Bulk = bulk; }
        return any;
    }

    private void OnDestroy()
    {
        foreach (Sprite s in madeSprites) if (s != null) { Destroy(s.texture); Destroy(s); }
        madeSprites.Clear();
    }

#if UNITY_EDITOR
    [System.NonSerialized] private BodySprites shown;
    [System.NonSerialized] private StickmanSkin shownSkin;
    [System.NonSerialized] private bool pending;

    private void OnValidate()
    {
        if (Application.isPlaying) return;
        if (bodySprites == null) bodySprites = new BodySprites();
        if (bodySprites.pelvis == null && pelvisSprite != null) bodySprites.pelvis = pelvisSprite;

        // First look after a reload: fill empty slots from what he's wearing, nothing to apply
        if (shown == null)
        {
            if (bodySprites.IsEmpty) TakeOff(bodySprites);
            shown = new BodySprites();
            shown.CopyFrom(bodySprites);
            shownSkin = skin;
            return;
        }

        // A Skin asset was dropped in: load its sprites into the slots (its empty slots keep what's there)
        if (skin != shownSkin)
        {
            shownSkin = skin;
            if (skin != null)
                foreach (string k in BodySprites.Keys)
                    if (skin.sprites.Get(k) != null) bodySprites.Set(k, skin.sprites.Get(k));
        }

        bool changed = false;
        foreach (string k in BodySprites.Keys) if (bodySprites.Get(k) != shown.Get(k)) { changed = true; break; }
        if (!changed || pending) return;
        pending = true;
        // Unity doesn't allow changing other objects inside OnValidate, so do it right after
        EditorApplication.delayCall += () =>
        {
            pending = false;
            if (this == null) return;
            shown.CopyFrom(bodySprites);
            ApplySkin();
        };
    }

    [ContextMenu("Apply Skin")]
    private void ApplySkin()
    {
        if (Application.isPlaying) { Debug.LogWarning("Ragdoll: stop Play mode to change the skin (the blood layers are already made from it)."); return; }
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        bool resized = PutOn(bodySprites, true);
        if (resized) FitToSprites(true);
        Undo.CollapseUndoOperations(group);
        if (gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(gameObject.scene);
        EditorUtility.SetDirty(this);
    }

    [ContextMenu("Read Skin From Body")]
    private void ReadSkin()
    {
        Undo.RecordObject(this, "Read skin");
        TakeOff(bodySprites);
        if (shown != null) shown.CopyFrom(bodySprites);
        EditorUtility.SetDirty(this);
        Debug.Log("Ragdoll: copied the body's sprites into the Skin slots.", this);
    }

    [ContextMenu("Save Skin As New Asset")]
    private void SaveSkin()
    {
        string path = EditorUtility.SaveFilePanelInProject("Save skin", "New Skin", "asset", "Where to save this skin");
        if (string.IsNullOrEmpty(path)) return;
        var asset = ScriptableObject.CreateInstance<StickmanSkin>();
        asset.sprites.CopyFrom(bodySprites);
        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.SaveAssets();
        Undo.RecordObject(this, "Save skin");
        skin = shownSkin = asset;
        EditorUtility.SetDirty(this);
        EditorGUIUtility.PingObject(asset);
        Debug.Log($"Ragdoll: saved the skin to {path}.", this);
    }
#endif

    // ---------- Runtime ----------
    private class Link
    {
        public HingeJoint2D h;
        public Rigidbody2D child, parent;
        public float rest, halfLength, stiffness;
    }

    private readonly List<Link> links = new List<Link>();

    // Turned off by StickmanController on a corpse: no joint springs, so a dead body lies perfectly still
    public bool SoftJoints { get; set; } = true;
    // Set by StickmanController: his own muscles (the joint motors) move him now. The builder's joint springs, motor friction
    // and ground grip step aside, so nothing but his muscles and real physics moves the body
    public bool Driven { get; set; }
    // Is one of his body parts held by the mouse right now
    public bool MouseHeld => grab != null;
    private readonly List<Rigidbody2D> bodies = new List<Rigidbody2D>();
    private readonly Dictionary<Rigidbody2D, bool> wasTouching = new Dictionary<Rigidbody2D, bool>();
    private ContactFilter2D groundFilter;
    private int hingeSign = -1;     // -1 = Unity counts opposite to rotation (expected)
    private bool directionChecked;
    private float appliedFriction = -1f;
    private float totalMass;
    private Rigidbody2D torso;
    private Camera cam;
    private TargetJoint2D grab;

    private void Awake()
    {
        WearOnSpawn();   // before anything reads the sprites (the blood layers are made from them in Start)
        // Performance: 60 physics steps a second and Unity's normal solver iterations are plenty for motor-driven bodies.
        // (100 steps and 16/8 iterations cost almost twice as much, and a slow frame then runs even more steps to catch up)
        Time.fixedDeltaTime = 1f / Mathf.Max(30, physicsRate);
        Time.maximumDeltaTime = 0.1f;                      // never more than 6 catch-up physics steps after a slow frame
        // Enough solver passes for a chain of joints with muscles to settle every step (with 16 the joints rang back and forth)
        Physics2D.velocityIterations = Mathf.Max(Physics2D.velocityIterations, 40);
        Physics2D.positionIterations = Mathf.Max(Physics2D.positionIterations, 10);

        cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
        groundFilter = new ContactFilter2D();
        groundFilter.NoFilter();
        groundFilter.useTriggers = false;

        var mat = new PhysicsMaterial2D("Ragdoll") { friction = friction, bounciness = 0f };
        foreach (Rigidbody2D rb in GetComponentsInChildren<Rigidbody2D>())
        {
            rb.sharedMaterial = mat;
            rb.gravityScale = bodyGravity;
            totalMass += rb.mass;
            bodies.Add(rb);
            if (rb.name.StartsWith("Torso")) torso = rb;
        }

        // Body parts never collide with each other
        Collider2D[] cols = GetComponentsInChildren<Collider2D>();
        for (int i = 0; i < cols.Length; i++)
            for (int j = i + 1; j < cols.Length; j++)
                Physics2D.IgnoreCollision(cols[i], cols[j]);

        foreach (HingeJoint2D h in GetComponentsInChildren<HingeJoint2D>())
        {
            if (h.connectedBody == null) continue;
            Rigidbody2D rb = h.GetComponent<Rigidbody2D>();
            SpriteRenderer sr = h.GetComponent<SpriteRenderer>();
            links.Add(new Link
            {
                h = h, child = rb, parent = h.connectedBody,
                rest = Mathf.DeltaAngle(h.connectedBody.rotation, rb.rotation),
                halfLength = sr != null && sr.sprite != null ? sr.sprite.bounds.extents.y : 0.25f,
                stiffness = Stiffness(rb.name.Split('_')[0])
            });
        }
    }

    // Past a joint's real limit (in its little bit of give): pushed slowly back, firmly damped so it eases back instead of bouncing
    private void LimitGiveStep()
    {
        if (limitGive <= 0f || limitPushBack <= 0f) return;
        float dt = Time.fixedDeltaTime;
        foreach (Link l in links)
        {
            if (l.h == null || !l.h.enabled) continue;
            if (l.child.bodyType != RigidbodyType2D.Dynamic || l.parent.bodyType != RigidbodyType2D.Dynamic) continue;
            float ic = l.child.inertia, ip = l.parent.inertia;
            if (ic <= 0f || ip <= 0f) continue;
            JointAngleLimits2D lim = l.h.limits;
            float give = GiveFor(l.child.name);
            if (give <= 0f) continue;
            float lo = (hingeSign > 0 ? lim.min : -lim.max) + give;
            float hi = (hingeSign > 0 ? lim.max : -lim.min) - give;
            if (hi - lo < 1f) continue;                    // a stiffened corpse's joint: rigor holds it, not this
            float bend = Bend(l);
            float past = bend > hi ? bend - hi : bend < lo ? bend - lo : 0f;
            if (past == 0f) continue;
            float relW = (l.child.angularVelocity - l.parent.angularVelocity) * Mathf.Deg2Rad;
            float outward = Mathf.Sign(past) == Mathf.Sign(relW) ? relW : relW * 0.3f;   // resist going further more than coming back
            float accel = -limitPushBack * past * Mathf.Deg2Rad - 2f * Mathf.Sqrt(limitPushBack) * outward;
            float iRed = ic * ip / (ic + ip);
            float impulse = accel * iRed * dt;
            l.child.angularVelocity += impulse / ic * Mathf.Rad2Deg;
            l.parent.angularVelocity -= impulse / ip * Mathf.Rad2Deg;
        }
    }

    private static float Bend(Link l) =>
        Mathf.DeltaAngle(l.rest, Mathf.DeltaAngle(l.parent.rotation, l.child.rotation));

    private void FixedUpdate()
    {
        using var perf = PerfLog.Time(this, "FixedUpdate");
        LimitGiveStep();
        if (Driven) return;                                // (and never flip joint limits under a body that's moving itself)
        if (!directionChecked) CheckHingeDirection();
        if (!Mathf.Approximately(appliedFriction, jointFriction)) ApplyFriction();

        float dt = Time.fixedDeltaTime;
        foreach (Link l in links)
        {
            if (!SoftJoints) break;
            if (l.h == null) continue;              // torn off (dismembered)
            if (l.child.bodyType != RigidbodyType2D.Dynamic || l.parent.bodyType != RigidbodyType2D.Dynamic) continue;
            float ic = l.child.inertia, ip = l.parent.inertia;
            if (ic <= 0f || ip <= 0f) continue;
            float iRed = ic * ip / (ic + ip);

            // This joint's limits, measured the same way as Bend()
            JointAngleLimits2D lim = l.h.limits;
            float lo = hingeSign > 0 ? lim.min : -lim.max;
            float hi = hingeSign > 0 ? lim.max : -lim.min;

            float bend = Bend(l);
            float relW = (l.child.angularVelocity - l.parent.angularVelocity) * Mathf.Deg2Rad;
            float damping = jointDamping * l.stiffness;

            // Joint damping: flesh and muscle absorb swinging
            float accel = -damping * relW;

            // Cushion: a limp joint tightens like a ligament as it nears its real limit, more and more the closer it gets
            float give = GiveFor(l.child.name);
            lo += give; hi -= give;
            // his back holds itself fairly straight, even limp
            if (spineSpring > 0f && l.child.name.StartsWith("Pelvis")) accel += -spineSpring * bend * Mathf.Deg2Rad;
            float zone = Mathf.Min(cushionZone, (hi - lo) * 0.25f);
            if (zone > 0f)
            {
                float over = 0f;
                if (bend > hi - zone) over = Mathf.Min(bend, hi) - (hi - zone);
                else if (bend < lo + zone) over = Mathf.Max(bend, lo) - (lo + zone);
                if (over != 0f)
                    accel += -cushionStrength * over * Mathf.Abs(over) / zone * Mathf.Deg2Rad - damping * relW;
            }

            // Equal and opposite, so the body doesn't spin itself
            float impulse = accel * iRed * dt;
            l.child.angularVelocity += impulse / ic * Mathf.Rad2Deg;
            l.parent.angularVelocity -= impulse / ip * Mathf.Rad2Deg;
        }

        // Weight: limbs on the ground grip it instead of sliding and rolling,
        // and a limb slamming down loses its spin, so impacts thud and settle
        foreach (Rigidbody2D rb in bodies)
        {
            if (rb.bodyType != RigidbodyType2D.Dynamic) { wasTouching[rb] = false; continue; }
            bool touching = rb.IsTouching(groundFilter);
            wasTouching.TryGetValue(rb, out bool before);
            if (touching)
            {
                if (!before) rb.angularVelocity *= 1f - impactAbsorb;
                float k = Mathf.Clamp01(groundGrip * dt);
                rb.angularVelocity *= 1f - k;
                rb.linearVelocity = new Vector2(rb.linearVelocity.x * (1f - k * 0.5f), rb.linearVelocity.y);
            }
            wasTouching[rb] = touching;
        }
    }

    // A motor with zero speed acts like joint friction, stronger on stiff joints
    private void ApplyFriction()
    {
        foreach (Link l in links)
        {
            if (l.h == null) continue;
            l.h.useMotor = jointFriction > 0f;
            l.h.motor = new JointMotor2D
            {
                motorSpeed = 0f,
                maxMotorTorque = jointFriction * l.stiffness * l.child.mass * 9.81f * bodyGravity * l.halfLength
            };
        }
        appliedFriction = jointFriction;
    }

    // Safety net: confirm which way Unity counts hinge angles, flip limits if needed
    private void CheckHingeDirection()
    {
        foreach (Link l in links)
        {
            if (l.h == null) continue;
            float bend = Bend(l);
            float ja = Mathf.DeltaAngle(0f, l.h.jointAngle);
            if (Mathf.Abs(bend) < 3f || Mathf.Abs(ja) < 3f) continue;

            directionChecked = true;
            if (Mathf.Sign(bend) == Mathf.Sign(ja))
            {
                hingeSign = 1;
                foreach (Link o in links)
                {
                    if (o.h == null) continue;
                    JointAngleLimits2D lim = o.h.limits;
                    o.h.limits = new JointAngleLimits2D { min = -lim.max, max = -lim.min };
                }
                Debug.Log("Ragdoll: flipped joint limits to match this Unity version.");
            }
            return;
        }
    }

    // Drag any body part with the mouse in the Game view
    private void Update()
    {
        using var perf = PerfLog.Time(this, "Update");
        Mouse mouse = Mouse.current;
        if (mouse != null && cam != null)
        {
            Vector2 world = PixelCamera.MouseWorld(cam, mouse.position.ReadValue());

            if (mouse.leftButton.wasPressedThisFrame && !Inventory.IsOpen) TryGrab(world);   // (not while clicking in the inventory)
            if (grab != null)
            {
                grab.target = world;
                if (!mouse.leftButton.isPressed) { Destroy(grab); grab = null; }
            }
        }
    }

    private void TryGrab(Vector2 world)
    {
        Rigidbody2D best = null;
        Vector2 bestPoint = world;
        float bestDist = float.MaxValue;

        foreach (Collider2D c in Physics2D.OverlapCircleAll(world, grabRadius))
        {
            Rigidbody2D rb = c.attachedRigidbody;
            if (rb == null || !rb.transform.IsChildOf(transform)) continue;
            Vector2 p = c.ClosestPoint(world);
            float d = (p - world).sqrMagnitude;
            if (d < bestDist) { bestDist = d; best = rb; bestPoint = p; }
        }
        if (best == null) return;

        SendMessage("OnGrabbed", SendMessageOptions.DontRequireReceiver);
        grab = best.gameObject.AddComponent<TargetJoint2D>();
        grab.autoConfigureTarget = false;
        grab.anchor = best.transform.InverseTransformPoint(bestPoint);
        grab.target = world;
        grab.frequency = grabStrength;
        grab.dampingRatio = 1f;
        grab.maxForce = totalMass * Mathf.Abs(Physics2D.gravity.y) * 10f;   // lifts and swings him easily, without tearing him apart
    }
}
