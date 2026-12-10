using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// One sprite per body part, laid out like the body. Used by RagdollBuilder's Skin slots and by Skin assets.
[System.Serializable]
public class BodySprites
{
    public Sprite head, torso, pelvis;
    [Header("Front arm (the one nearer the camera)")]
    public Sprite upperArmFront, lowerArmFront, handFront;
    [Header("Back arm")]
    public Sprite upperArmBack, lowerArmBack, handBack;
    [Header("Front leg")]
    public Sprite thighFront, shinFront, footFront;
    [Header("Back leg")]
    public Sprite thighBack, shinBack, footBack;

    // The body part names the ragdoll uses (child objects are found by these names)
    public static readonly string[] Keys =
    {
        "Head", "Torso", "Pelvis",
        "UpperArm_Front", "LowerArm_Front", "Hand_Front", "UpperArm_Back", "LowerArm_Back", "Hand_Back",
        "Thigh_Front", "Shin_Front", "Foot_Front", "Thigh_Back", "Shin_Back", "Foot_Back",
    };

    public Sprite Get(string key)
    {
        switch (key)
        {
            case "Head": return head;
            case "Torso": return torso;
            case "Pelvis": return pelvis;
            case "UpperArm_Front": return upperArmFront;
            case "LowerArm_Front": return lowerArmFront;
            case "Hand_Front": return handFront;
            case "UpperArm_Back": return upperArmBack;
            case "LowerArm_Back": return lowerArmBack;
            case "Hand_Back": return handBack;
            case "Thigh_Front": return thighFront;
            case "Shin_Front": return shinFront;
            case "Foot_Front": return footFront;
            case "Thigh_Back": return thighBack;
            case "Shin_Back": return shinBack;
            case "Foot_Back": return footBack;
            default: return null;
        }
    }

    public void Set(string key, Sprite s)
    {
        switch (key)
        {
            case "Head": head = s; break;
            case "Torso": torso = s; break;
            case "Pelvis": pelvis = s; break;
            case "UpperArm_Front": upperArmFront = s; break;
            case "LowerArm_Front": lowerArmFront = s; break;
            case "Hand_Front": handFront = s; break;
            case "UpperArm_Back": upperArmBack = s; break;
            case "LowerArm_Back": lowerArmBack = s; break;
            case "Hand_Back": handBack = s; break;
            case "Thigh_Front": thighFront = s; break;
            case "Shin_Front": shinFront = s; break;
            case "Foot_Front": footFront = s; break;
            case "Thigh_Back": thighBack = s; break;
            case "Shin_Back": shinBack = s; break;
            case "Foot_Back": footBack = s; break;
        }
    }

    public bool IsEmpty
    {
        get
        {
            foreach (string k in Keys) if (Get(k) != null) return false;
            return true;
        }
    }

    public void CopyFrom(BodySprites other)
    {
        if (other == null) return;
        foreach (string k in Keys) Set(k, other.Get(k));
    }
}

// A skin: a full set of body sprites saved as an asset, so you can make as many variations as you like.
// Create one: right-click in the Project window > Create > Stickman > Skin, then drag a sprite into each slot.
// Shortcut: drag in just the Head, then use the ⋮ menu > "Fill From Same Folder" to find the rest by name.
[CreateAssetMenu(menuName = "Stickman/Skin", fileName = "New Skin")]
public class StickmanSkin : ScriptableObject
{
    public BodySprites sprites = new BodySprites();

#if UNITY_EDITOR
    // Finds the other body part sprites next to whichever one is already in a slot, by their names
    [ContextMenu("Fill From Same Folder")]
    private void FillFromFolder()
    {
        Sprite any = null;
        foreach (string k in BodySprites.Keys) if ((any = sprites.Get(k)) != null) break;
        if (any == null) { Debug.LogWarning("Skin: drag at least one sprite (the Head, say) into its slot first.", this); return; }
        string folder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(any));
        Undo.RecordObject(this, "Fill skin");
        int found = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Sprite", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(o is Sprite sp)) continue;
                foreach (string k in BodySprites.Keys)
                    if (sprites.Get(k) == null && (sp.name == k || sp.name.StartsWith(k + "_") || sp.name.StartsWith(k + " ") || System.IO.Path.GetFileNameWithoutExtension(path) == k))
                    { sprites.Set(k, sp); found++; }
            }
        }
        EditorUtility.SetDirty(this);
        Debug.Log($"Skin: filled {found} slot(s) from {folder}.", this);
    }
#endif
}
