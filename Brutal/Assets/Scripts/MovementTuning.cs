// MOVEMENT TUNING: every number the brain (HumanBrain.cs) moves him with, in one place you can change.
// It lives in Assets/Resources/MovementTuning. Open it with the menu Stickman > Movement Tuning.
// Changes work straight away while playing, and they stay after you stop (it's a file, not part of the scene).
// The Reset button puts every number back to how it shipped.
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[CreateAssetMenu(fileName = "MovementTuning", menuName = "Stickman/Movement Tuning")]
public class MovementTuning : ScriptableObject
{
    static MovementTuning current;
    public static MovementTuning Current
    {
        get
        {
            if (current == null) current = Resources.Load<MovementTuning>("MovementTuning");
            if (current == null) current = CreateInstance<MovementTuning>();   // (no file yet: the defaults)
            return current;
        }
    }

    [Header("1. SPEED")]
    [Tooltip("Walking speed (m/s). A normal walk is about 1.4, a fast walk 2.")] public float walkSpeed = 1.6f;
    [Tooltip("Top speed holding Shift (m/s).")] public float sprintSpeed = 7f;
    [Tooltip("Speed crouched (Ctrl or C) (m/s).")] public float crouchSpeed = 1.4f;
    [Tooltip("How quickly he gets up to walking speed (m/s every second).")] public float acceleration = 7f;
    [Tooltip("How quickly he gets up to sprinting speed (m/s every second).")] public float sprintAcceleration = 10f;
    [Tooltip("How hard he brakes when you let go or turn (m/s every second).")] public float deceleration = 16f;
    [Tooltip("How fast he turns to face where he's going (degrees a second).")] public float turnSpeed = 360f;
    [Tooltip("Jump take-off speed (m/s). 3.1 lifts him about half a metre, like a real standing jump. 4.6 is over a metre (superhero).")] public float jumpSpeed = 3.1f;

    [Header("2. WALKING STEPS")]
    [Tooltip("Steps a second at full walking speed. Lower = slower, longer strides. (Walking slower than full speed he takes a few less.) A person walking at 1.6 m/s takes about 1.9.")] [Range(0.8f, 4f)] public float walkStepsPerSecond = 1.9f;
    [Tooltip("How much of each step the foot spends in the air (the rest both feet are down). 0.72 = 72%.")] [Range(0.4f, 0.95f)] public float walkSwingPart = 0.72f;
    [Tooltip("How far in front of his body a walking foot lands, as a share of one step's time. Higher = longer reach forward.")] [Range(0.1f, 0.8f)] public float walkLandAhead = 0.42f;
    [Tooltip("How far a walking foot may reach from the hip, in leg lengths.")] [Range(0.3f, 1f)] public float walkMaxReach = 0.7f;
    [Tooltip("How high a walking foot lifts (m).")] [Range(0f, 0.4f)] public float walkFootLift = 0.09f;
    [Tooltip("How far each foot stands out from his middle (m).")] [Range(0f, 0.3f)] public float stanceWidth = 0.11f;

    [Header("3. RUNNING STEPS")]
    [Tooltip("Speed (m/s) above which holding Shift makes him run (both feet leave the ground between steps).")] public float runStartSpeed = 3f;
    [Tooltip("Speed (m/s) above which he runs even without Shift.")] public float runWithoutShift = 4.2f;
    [Tooltip("Steps a second at full sprint. Lower = longer, bounding strides. (Running slower he takes a few less.) A sprinter takes about 3.3 to 4.5.")] [Range(1.5f, 6f)] public float runStepsPerSecond = 3.3f;
    [Tooltip("How long a running foot stays on the ground (seconds): jogging, and flat out. Shorter = bouncier, more time in the air.")] public float runContactJog = 0.2f, runContactSprint = 0.12f;
    [Tooltip("How far in front of his body a running foot lands, as a share of its time on the ground.")] [Range(0.1f, 1.5f)] public float runLandAhead = 0.55f;
    [Tooltip("How far a running foot may reach from the hip, in leg lengths.")] [Range(0.3f, 1f)] public float runMaxReach = 0.6f;
    [Tooltip("How high a running foot lifts (m).")] [Range(0f, 0.6f)] public float runFootLift = 0.24f;
    [Tooltip("Running, his feet come in this much closer to his middle (1 = no closer).")] [Range(0.2f, 1f)] public float runStanceWidth = 0.55f;

    [Header("4. BALANCE")]
    [Tooltip("How much his momentum decides where he steps when he's pushed (1 = exactly where it's taking him). Higher catches shoves better.")] [Range(0f, 2f)] public float catchGain = 1.1f;
    [Tooltip("How much he relies on stepping, not stiffness, to stay up when off balance. Higher = more stumbling.")] [Range(0f, 1f)] public float stepBalance = 0.6f;
    [Tooltip("How off balance he has to be before he counts as stumbling (arms out, catching steps).")] [Range(0.1f, 1f)] public float stumbleAt = 0.6f;
    [Tooltip("While stumbling, how much he still brakes with the leg under him (1 = fully).")] [Range(0f, 1f)] public float stumbleBraking = 0.45f;
    [Tooltip("How strongly his hips and chest are held upright.")] public float uprightStrength = 60f;
    [Tooltip("How much that upright hold resists wobbling.")] public float uprightDamping = 9f;
    [Tooltip("Leaning past this many degrees for a moment, he falls.")] [Range(20f, 90f)] public float fallAngle = 55f;
    [Tooltip("How much getting hit knocks him off balance.")] [Range(0f, 3f)] public float staggerFromHits = 1f;

    [Header("5. HEIGHT AND LEGS")]
    [Tooltip("How straight his legs are standing (1 = fully straight). Lower = softer, bent knees.")] [Range(0.8f, 1f)] public float standHeight = 0.996f;
    [Tooltip("How low he crouches (share of his leg length).")] [Range(0.4f, 0.9f)] public float crouchHeight = 0.6f;
    [Tooltip("How firmly his hips are held at that height.")] public float liftStrength = 14f;
    [Tooltip("How much that resists bouncing.")] public float liftDamping = 6f;
    [Tooltip("How hard his legs can push, in times his body weight (landings need about 3).")] [Range(1f, 6f)] public float legPushLimit = 3.2f;
    [Tooltip("Overall strength of his leg muscles carrying his feet along their path (1 = normal, 0 = floppy).")] [Range(0f, 2f)] public float legStrength = 1f;
    [Tooltip("How hard each foot and knee is pulled to where the brain wants it.")] public float footPull = 240f, kneePull = 220f;
    [Tooltip("How much that resists overshooting.")] public float legDamping = 18f;
    [Tooltip("How far the toes point up while a foot swings through (degrees).")] [Range(0f, 40f)] public float toesUpInSwing = 14f;
    [Tooltip("How far the toes point down pushing off at the back of the stride (degrees).")] [Range(0f, 45f)] public float pushOffToes = 18f;

    [Header("6. BODY LEAN")]
    [Tooltip("Forward lean for every 1 m/s, walking and running (degrees).")] public float leanWalk = 1.1f, leanRun = 1.6f;
    [Tooltip("Extra lean into speeding up (and back when braking), for every 1 m/s he's not yet at.")] public float leanIntoSpeedUp = 4f;
    [Tooltip("Most he ever leans (degrees).")] [Range(0f, 45f)] public float maxLean = 22f;
    [Tooltip("How far his hips turn with the forward leg (degrees).")] [Range(0f, 25f)] public float hipTwist = 7f;
    [Tooltip("How much his shoulders turn against his hips (share of the hip turn).")] [Range(0f, 1.5f)] public float shoulderCounter = 0.6f;
    [Tooltip("How far he bends forward crouching (degrees).")] [Range(0f, 40f)] public float crouchBend = 12f;
    [Tooltip("Breathing movement standing still (degrees). 0 = none.")] [Range(0f, 5f)] public float breathing = 1.2f;

    [Header("7. ARMS")]
    [Tooltip("How far the arms swing forward and back walking (degrees each way).")] [Range(0f, 90f)] public float walkArmSwing = 34f;
    [Tooltip("How far the arms pump forward and back running (degrees each way).")] [Range(0f, 110f)] public float runArmSwing = 58f;
    [Tooltip("Elbow bend walking and running (degrees, 0 = straight).")] [Range(0f, 150f)] public float walkElbow = 12f, runElbow = 85f;
    [Tooltip("Extra elbow bend on the forward swing (share of the swing), walking and running.")] [Range(0f, 1.5f)] public float walkElbowOnSwing = 0.25f, runElbowOnSwing = 0.45f;
    [Tooltip("How far the arms hang out from his sides walking and running (degrees).")] [Range(0f, 45f)] public float walkArmsOut = 6f, runArmsOut = 12f;
    [Tooltip("How much harder the arm muscles work running (1 = same as walking).")] [Range(0.5f, 3f)] public float runArmStrength = 1.5f;
    [Tooltip("How far the arms go out to the sides when he's stumbling (degrees).")] [Range(0f, 120f)] public float stumbleArmsOut = 70f;

    [Header("8. JUMP AND LANDING")]
    [Tooltip("How far he dips before jumping (m).")] [Range(0f, 0.4f)] public float jumpDip = 0.18f;
    [Tooltip("How long the dip takes (seconds).")] [Range(0.02f, 0.5f)] public float jumpDipTime = 0.16f;
    [Tooltip("How long his legs push to launch him, straightening as they go (seconds). Real legs take about 0.1. Shorter = more of a pop.")] [Range(0.02f, 0.3f)] public float jumpPushTime = 0.1f;
    [Tooltip("How deep he sinks landing, for every 1 m/s he comes down at (m).")] [Range(0f, 0.15f)] public float landingSoak = 0.045f;
    [Tooltip("Deepest he ever sinks landing (m).")] [Range(0f, 0.6f)] public float landingSoakMax = 0.24f;
    [Tooltip("How much he holds himself upright in the air (0 = not at all, tumbles freely). Higher looks stiff.")] [Range(0f, 1.5f)] public float airPosture = 0.25f;

    [Header("9. PUNCH (F)")]
    [Tooltip("Wind-up time, fist pulled back (seconds).")] [Range(0.01f, 0.4f)] public float punchWindUp = 0.08f;
    [Tooltip("When the strike is over (seconds from the start).")] [Range(0.05f, 0.6f)] public float punchStrikeEnd = 0.2f;
    [Tooltip("When the whole punch is over and he can throw another (seconds).")] [Range(0.1f, 1.2f)] public float punchEnd = 0.42f;
    [Tooltip("How hard his weight drives in with the punch (m/s).")] [Range(0f, 4f)] public float punchLunge = 1.1f;
    [Tooltip("How far his shoulders wind up and whip through (degrees).")] [Range(0f, 70f)] public float punchTwist = 28f;
    [Tooltip("How straight the arm gets (share of its full length).")] [Range(0.5f, 1f)] public float punchReach = 0.97f;
    [Tooltip("How hard the fist is snapped out.")] [Range(0f, 300f)] public float punchSnap = 90f;
}

#if UNITY_EDITOR
// the menu, the file being there, and a clear Inspector for it
[InitializeOnLoad]
public static class MovementTuningSetup
{
    const string PathInProject = "Assets/Resources/MovementTuning.asset";
    static MovementTuningSetup() { EditorApplication.delayCall += () => Ensure(); }

    public static MovementTuning Ensure()
    {
        var t = AssetDatabase.LoadAssetAtPath<MovementTuning>(PathInProject);
        if (t != null) return t;
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        t = ScriptableObject.CreateInstance<MovementTuning>();
        AssetDatabase.CreateAsset(t, PathInProject);
        AssetDatabase.SaveAssets();
        return t;
    }

    [MenuItem("Stickman/Movement Tuning", false, 0)]
    static void Open()
    {
        var t = Ensure();
        Selection.activeObject = t;
        EditorGUIUtility.PingObject(t);
    }
}

[CustomEditor(typeof(MovementTuning))]
public class MovementTuningEditor : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        var big = new GUIStyle(EditorStyles.boldLabel) { fontSize = 15 };
        EditorGUILayout.LabelField("Movement Tuning", big);
        EditorGUILayout.HelpBox("Every number the brain moves him with. Change them while playing: they work straight away and stay after you stop. Hover over a name to see what it does.", MessageType.Info);

        // what he's doing right now
        if (Application.isPlaying)
        {
            HumanMotion m = null;
            foreach (var hm in Object.FindObjectsByType<HumanMotion>(FindObjectsSortMode.None)) if (hm.playerControlled) { m = hm; break; }
            if (m != null)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField("Right now", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Doing", m.state == HumanMotion.State.Standing ? m.GaitName : m.state.ToString());
                EditorGUILayout.LabelField("Speed", m.Speed.ToString("0.0") + " m/s");
                EditorGUILayout.LabelField("Steps a second", m.StepsPerSecond.ToString("0.0"));
                EditorGUILayout.LabelField("Stride", m.StepsPerSecond > 0.2f ? (m.Speed / m.StepsPerSecond).ToString("0.00") + " m" : "-");
                if (!string.IsNullOrEmpty(m.fallWhy)) EditorGUILayout.LabelField("Last fell", m.fallWhy);
                EditorGUILayout.EndVertical();
            }
        }

        EditorGUILayout.Space(4);
        serializedObject.Update();
        var p = serializedObject.GetIterator();
        bool first = true;
        while (p.NextVisible(first))
        {
            first = false;
            if (p.name == "m_Script") continue;
            EditorGUILayout.PropertyField(p, true);
        }
        serializedObject.ApplyModifiedProperties();

        EditorGUILayout.Space(10);
        if (GUILayout.Button("Reset everything to how it shipped", GUILayout.Height(26)))
        {
            if (EditorUtility.DisplayDialog("Reset movement tuning", "Put every movement number back to its original value?", "Reset", "Cancel"))
            {
                Undo.RecordObject(target, "Reset movement tuning");
                var fresh = CreateInstance<MovementTuning>();
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(fresh), target);
                DestroyImmediate(fresh);
                EditorUtility.SetDirty(target);
            }
        }
    }
}
#endif
