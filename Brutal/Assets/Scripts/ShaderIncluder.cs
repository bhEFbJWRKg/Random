// SHADER INCLUDER (editor only): the game makes its materials in code (Shader.Find by name), so a built game only has
// those shaders if they're on the project's "Always Included Shaders" list (Project Settings > Graphics). Without it a
// build would draw them pink or not at all, and the city would fall back to its slow meshes. Each time the editor
// loads the scripts, this puts any of ours that are missing onto that list (and says so in the Console).
// Nothing of it is in the built game.
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
static class ShaderIncluder
{
    static readonly string[] names =
    {
        "Human/LowPoly", "Human/Glass", "Human/VoxelTrace", "Human/VoxelTraceGlass", "Human/BloodDecal", "Human/Spark", "Human/Dust",
        "Human/Ghost", "Human/Goo", "Human/PowerFx", "Human/Sky", "Human/Water", "Hidden/HumanSplat",
    };

    static ShaderIncluder() => EditorApplication.delayCall += Include;

    static void Include()
    {
        var settings = UnityEngine.Rendering.GraphicsSettings.GetGraphicsSettings();
        if (settings == null) return;
        var so = new SerializedObject(settings);
        var list = so.FindProperty("m_AlwaysIncludedShaders");
        if (list == null) return;
        int added = 0;
        foreach (var n in names)
        {
            var sh = Shader.Find(n);
            if (sh == null) continue;   // (not in the project: nothing to include)
            bool have = false;
            for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == sh) { have = true; break; }
            if (have) continue;
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = sh;
            added++;
        }
        if (added == 0) return;
        so.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
        Debug.Log("ShaderIncluder: added " + added + " of the game's shaders to Project Settings > Graphics > Always Included Shaders (needed for a built game).");
    }
}
#endif
