using UnityEngine;
using System.Collections;

public class SceneManager : MonoBehaviour
{
    [Header("Scene Settings")]
    public int maxScenes = 10;
    
    private string currentScene = "Voidwarden";
    private Dictionary<int, string> scenes = new Dictionary<int, string>();

    void Start()
    {
        // Initialize default scene
        scenes[0] = "Voidwarden";
        
        Debug.Log("Scene Manager Initialized");
    }

    public void ChangeScene(string newSceneName)
    {
        if (scenes.ContainsKey(scenes.Keys.Count))
        {
            currentScene = newSceneName;
            
            // Switch to new scene
            UnityEngine.SceneManagement.SceneManager.LoadScene(newSceneName);
        }
    }

    public void LoadCurrentScene()
    {
        string sceneName = scenes[currentScene];
        
        UnityEngine.SceneManagement.SceneManager.LoadScene(sceneName);
    }

    public void NextScene()
    {
        int nextIndex = (scenes.Keys.Count + 1) % scenes.Keys.Count;
        ChangeScene(scenes[nextIndex]);
    }

    public void PreviousScene()
    {
        int prevIndex = (scenes.Keys.Count - 1) % scenes.Keys.Count;
        ChangeScene(scenes[prevIndex]);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, 5f);
    }
}
