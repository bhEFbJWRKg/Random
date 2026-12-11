using UnityEngine;

[RequireComponent(typeof(Camera))]
public class DynamicLighting : MonoBehaviour {
    [Header("Player Distance")]
    public Transform player;
    public float maxDistance = 50f;
    
    [Header("Fog Settings")]
    public Color fogColor = Color.black;
    public float minFogDensity = 0.01f;
    public float maxFogDensity = 0.05f;
    
    [Header("Lighting")]
    public Light mainLight;
    public float baseIntensity = 0.3f;
    public float intensityDecay = 2f;
    
    private float playerDistance = 0f;
    private float currentFogDensity = 0.01f;
    private float currentLightIntensity = 0.3f;

    void Start() {
        if (player == null) {
            player = GameObject.FindGameObjectWithTag("Player");
        }
        
        if (mainLight != null) {
            mainLight.intensity = baseIntensity;
        }
    }

    void Update() {
        // Calculate player distance
        if (player != null) {
            playerDistance = Vector3.Distance(transform.position, player.position);
        } else {
            playerDistance = 0f;
        }
        
        // Adjust fog density based on distance
        float targetFogDensity = Mathf.Lerp(minFogDensity, maxFogDensity, 
            Mathf.Clamp01(playerDistance / maxDistance));
        currentFogDensity = Mathf.SmoothStep(targetFogDensity, currentFogDensity, 0.05f);
        
        // Adjust light intensity based on distance (dimmer when player is far)
        float targetIntensity = baseIntensity * Mathf.Pow(Mathf.Clamp01(playerDistance / maxDistance), intensityDecay);
        currentLightIntensity = Mathf.SmoothStep(targetIntensity, currentLightIntensity, 0.05f);
        
        // Apply fog and lighting settings
        if (Camera.main != null) {
            Camera.main.fogMode = FogMode.Linear;
            Camera.main.fogColor = fogColor;
            Camera.main.fogDensity = currentFogDensity;
            Camera.main.nearClipPlane = 0.1f;
            Camera.main.farClipPlane = 1000f;
        }
        
        if (mainLight != null) {
            mainLight.intensity = currentLightIntensity;
        }
    }
}
