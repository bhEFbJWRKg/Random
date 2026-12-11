using TMPro;
using UnityEngine;

public class GameSelection : MonoBehaviour
{
    public TMP_Dropdown dropdown;
    
    void Update()
    {
        int dropdownIndex = dropdown.value;
        print(dropdownIndex.ToString());
    }
}
