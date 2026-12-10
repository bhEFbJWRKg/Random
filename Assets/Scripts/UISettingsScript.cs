using UnityEngine;
public class UISettingsLogic : MonoBehaviour
{
    [SerializeField] GameObject settingsPanel;
    private bool opened = false;
    
    public void UISettingsButton()
    {
        if (opened)
        {
            opened = false;
        }
        else
        {
            opened = true;
        }
        settingsPanel.SetActive(opened);
    }
}