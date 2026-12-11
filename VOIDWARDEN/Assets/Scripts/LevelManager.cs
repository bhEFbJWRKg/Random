using UnityEngine;
using System.Collections.Generic;

public class LevelManager : MonoBehaviour
{
    public static LevelManager instance;
    
    private Dictionary<string, GameObject> levelObjects = new Dictionary<string, GameObject>();
    
    void Awake()
    {
        if (instance == null)
            instance = this;
        else
            Destroy(gameObject);
    }
    
    public void RegisterLevelObject(string name, GameObject obj)
    {
        levelObjects[name] = obj;
    }
    
    public void LoadLevel(string levelName)
    {
        Debug.Log($"Loading level: {levelName}");
    }
}
