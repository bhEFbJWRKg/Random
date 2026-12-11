using UnityEngine;

[RequireComponent(typeof(Camera))]
public class AtmosphericEffects : MonoBehaviour {
    [Header("Fog Settings")]
    public bool useFog = true;
    public Color fogColor = Color.black;
    public float fogDensity = 0.02f;
    public float nearClip = 0.1f;
    public float farClip = 1000f;

    [Header("Lighting")]
    public Transform mainCamera;
    public Light mainLight;

    void Start() {
        if (mainCamera == null) {
            mainCamera = Camera.main;
        }

        // Set up fog and lighting for that dark atmosphere
        if (useFog && mainCamera != null) {
            mainCamera.fogMode = FogMode.Linear;
            mainCamera.fogColor = fogColor;
            mainCamera.fogDensity = fogDensity;
            mainCamera.nearClipPlane = nearClip;
            mainCamera.farClipPlane = farClip;
        }

        // Dim the main light for that eerie effect
        if (mainLight != null) {
            mainLight.intensity = 0.3f;
        }
    }

    void Update() {
        // Occasionally flicker the light for that unsettling horror effect
        if (mainLight != null && Random.value < 0.015f) {
            float intensityChange = (Random.value - 0.5f) * 0.4f;
            mainLight.intensity += intensityChange;
            
            // Clamp the intensity
            if (mainLight.intensity > 1.0f) mainLight.intensity = 1.0f;
            if (mainLight.intensity < 0.1f) mainLight.intensity = 0.1f;
        }
    }
}
