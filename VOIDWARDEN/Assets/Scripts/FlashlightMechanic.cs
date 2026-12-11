using UnityEngine;

public class FlashlightMechanic : MonoBehaviour
{
    [Header("Flashlight Settings")]
    public Light flashlightLight;
    public float flashlightRadius = 20f;
    public Color lightColor = Color.white;
    
    private bool isActive = true;
    private Vector3 lastPosition;

    void Start()
    {
        if (flashlightLight == null)
        {
            // Try to find a nearby light component
            flashlightLight = GetComponent<Light>();
            if (flashlightLight == null)
            {
                flashlightLight = GameObject.FindObjectOfType<Light>();
            }
        }

        lastPosition = transform.position;
    }

    void Update()
    {
        // Toggle flashlight with spacebar
        if (Input.GetKeyDown(KeyCode.Space))
        {
            isActive = !isActive;
        }

        // Update light position to follow player
        if (flashlightLight != null)
        {
            flashlightLight.transform.position = transform.position;
            flashlightLight.transform.rotation = transform.rotation;
            
            if (isActive)
            {
                flashlightLight.enabled = true;
                flashlightLight.intensity = 2f;
            }
            else
            {
                flashlightLight.intensity = 0.1f;
            }
        }

        // Calculate light cone based on player direction
        if (flashlightLight != null && isActive)
        {
            Vector3 direction = transform.forward;
            
            // Create a simple light cone effect
            for (int i = 0; i < flashlightRadius / 2f; i++)
            {
                float angle = Random.Range(-45f, 45f);
                float height = Random.Range(0f, 10f);
                
                Vector3 lightPosition = new Vector3(
                    lastPosition.x + direction.x * (i + 1) * 2f,
                    lastPosition.y + height,
                    lastPosition.z + direction.z * (i + 1) * 2f
                );
                
                Light tempLight = new Light();
                tempLight.transform.position = lightPosition;
                tempLight.transform.rotation = Quaternion.LookRotation(direction);
                tempLight.intensity = 0.5f;
                tempLight.color = lightColor;
                tempLight.shadowMode = ShadowMode.Soft;
                
                GameObject lightObj = new GameObject("FlashlightRay" + i);
                lightObj.AddComponent<Light>();
            }
        }
    }
}
