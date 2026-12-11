using UnityEngine;
using System.Collections;

public class VoidwardenPlayer : MonoBehaviour
{
    [Header("Player Settings")]
    public HealthSystem healthSystem;
    public FlashlightMechanic flashlight;
    public SaveSystem saveSystem;
    
    [Header("Movement")]
    public PlayerController playerController;
    public Movement movement;
    
    private bool isDead = false;

    void Start()
    {
        // Initialize all systems
        healthSystem = GetComponent<HealthSystem>();
        flashlight = GetComponent<FlashlightMechanic>();
        saveSystem = GetComponent<SaveSystem>();
        playerController = GetComponent<PlayerController>();
        movement = GetComponent<Movement>();
        
        // Set up initial state
        healthSystem.TakeDamage(0); // Start with full health
        
        // Enable flashlight by default
        flashlight.isActive = true;
    }

    void Update()
    {
        if (isDead) return;
        
        // Toggle save game with F5
        if (Input.GetKeyDown(KeyCode.F5))
        {
            saveSystem.SaveGame();
            Debug.Log("Game Saved!");
        }
        
        // Toggle flashlight with Spacebar
        if (Input.GetKeyDown(KeyCode.Space))
        {
            flashlight.isActive = !flashlight.isActive;
        }
    }

    public void TakeDamage(int damage)
    {
        healthSystem.TakeDamage(damage);
        
        // Red flash effect on player
        GetComponent<Renderer>().material.color = Color.red;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Enemy"))
        {
            TakeDamage(10);
        }
    }

    public void Die()
    {
        isDead = true;
        
        // Disable controls
        playerController.enabled = false;
        movement.enabled = false;
        
        // Play death animation
        Invoke(nameof(Despawn), 3f);
    }

    void Despawn()
    {
        Destroy(gameObject);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, 2f);
    }
}
