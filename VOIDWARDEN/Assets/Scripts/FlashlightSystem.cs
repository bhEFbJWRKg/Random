using UnityEngine;

public class FlashlightSystem : MonoBehaviour {
    [Header("Flashlight Settings")]
    public Light flashlightLight;
    public float radius = 25f;
    public float angle = 60f;
    public Color lightColor = Color.yellow;
    
    [Header("Integration")]
    public DynamicLighting dynamicLighting;
    public bool useDynamicLighting = true;
    
    private bool isActive = false;

    void Start() {
        if (flashlightLight == null) {
            flashlightLight = GetComponent<SpotLight>();
            if (flashlightLight == null) {
                flashlightLight = gameObject.AddComponent<SpotLight>();
            }
        }
        
        if (useDynamicLighting && dynamicLighting != null) {
            // Sync with dynamic lighting system
            dynamicLighting.mainLight = flashlightLight;
        }
    }

    void Update() {
        // Toggle with spacebar
        if (Input.GetKeyDown(KeyCode.Space)) {
            isActive = !isActive;
            OnFlashlightToggle(isActive);
        }
        
        // Update light position and rotation to follow player
        if (flashlightLight != null) {
            flashlightLight.transform.position = transform.position;
            flashlightLight.transform.rotation = transform.rotation;
            
            // Update spotlight settings
            if (isActive) {
                flashlightLight.enabled = true;
                flashlightLight.intensity = 2f;
                flashlightLight.range = radius;
                flashlightLight.innerAngle = angle;
                flashlightLight.castShadows = true;
            } else {
                flashlightLight.intensity = 0.1f;
            }
        }
    }

    public void OnFlashlightToggle(bool active) {
        if (useDynamicLighting && dynamicLighting != null) {
            // Notify dynamic lighting system of flashlight state
            dynamicLighting.ApplyFlashlightState(active);
        }
    }
}
