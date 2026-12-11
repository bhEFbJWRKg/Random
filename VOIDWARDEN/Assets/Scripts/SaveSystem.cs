using UnityEngine;
using System.Collections.Generic;

public class SaveSystem : MonoBehaviour
{
    [Header("Save Settings")]
    public int maxSaves = 5;
    
    private Dictionary<int, PlayerSaveData> saves = new Dictionary<int, PlayerSaveData>();
    private int currentSaveIndex = -1;
    private string saveFolder = Application.persistentDataPath + "/Voidwarden";

    void Start()
    {
        // Create save folder if it doesn't exist
        Directory.CreateDirectory(saveFolder);
        
        // Load existing saves
        LoadSaves();
    }

    void LoadSaves()
    {
        string[] saveFiles = System.IO.Directory.GetFiles(saveFolder, "*.dat");
        
        for (int i = 0; i < saveFiles.Length; i++)
        {
            PlayerSaveData data = LoadPlayerSave(saveFiles[i]);
            saves[data.saveIndex] = data;
            
            Debug.Log($"Loaded save {data.saveIndex}");
        }
    }

    private PlayerSaveData LoadPlayerSave(string filePath)
    {
        string jsonContent = System.IO.File.ReadAllText(filePath);
        
        return JSONUtility.FromJson<PlayerSaveData>(jsonContent);
    }

    public void SaveGame()
    {
        if (currentSaveIndex == -1)
        {
            currentSaveIndex = saves.Count;
        }
        
        PlayerSaveData saveData = new PlayerSaveData();
        saveData.saveIndex = currentSaveIndex;
        saveData.health = 100;
        saveData.position = transform.position;
        saveData.lastSaveTime = System.DateTime.Now.ToString();
        
        string filePath = saveFolder + "/" + currentSaveIndex + ".dat";
        
        // Save to file
        string jsonContent = JSONUtility.ToJson(saveData);
        System.IO.File.WriteAllText(filePath, jsonContent);
        
        Debug.Log($"Saved game {currentSaveIndex}");
    }

    public void LoadGame(int saveIndex)
    {
        if (saves.ContainsKey(saveIndex))
        {
            PlayerSaveData data = saves[saveIndex];
            
            // Apply loaded data
            currentHealth = data.health;
            transform.position = data.position;
            
            Debug.Log($"Loaded game {saveIndex}");
        }
    }

    public void DeleteSave(int saveIndex)
    {
        string filePath = saveFolder + "/" + saveIndex + ".dat";
        
        if (System.IO.File.Exists(filePath))
        {
            System.IO.File.Delete(filePath);
            Debug.Log($"Deleted save {saveIndex}");
        }
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, 1f);
    }
}

[System.Serializable]
public class PlayerSaveData
{
    public int saveIndex;
    public float health;
    public Vector3 position;
    public string lastSaveTime;
}
