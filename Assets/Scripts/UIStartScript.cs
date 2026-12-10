using UnityEngine;
using UnityEngine.SceneManagement;

public class UIStartLogic : MonoBehaviour
{ 
    public void UIStartButton()
    {
        SceneManager.LoadScene("Map01");
    }
}