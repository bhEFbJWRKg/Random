using UnityEngine;

public class VoidwardenScene : MonoBehaviour
{
    [Header("Scene Settings")]
    public bool isDark = true;
    public float fogDensity = 0.02f;
    public Color fogColor = Color.black;
    
    void Start()
    {
        // Set up dark environment
        if (isDark)
        {
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.fogColor = fogColor;
            
            // Dim all lights in scene
            foreach (Light light in FindObjectsOfType<Light>())
            {
                light.intensity = 0.3f;
            }
        }
    }

    void Update()
    {
        // Flicker lights for eerie effect
        if (Random.value < 0.015f)
        {
            foreach (Light light in FindObjectsOfType<Light>())
            {
                float intensityChange = (Random.value - 0.5f) * 0.4f;
                light.intensity += intensityChange;
                
                if (light.intensity > 1.0f) light.intensity = 1.0f;
                if (light.intensity < 0.1f) light.intensity = 0.1f;
            }
        }
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, 50f);
    }
}
