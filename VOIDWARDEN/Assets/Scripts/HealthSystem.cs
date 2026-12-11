using UnityEngine;
using System.Collections;

public class HealthSystem : MonoBehaviour
{
    [Header("Health Settings")]
    public int maxHealth = 10;
    public float healthVisualScale = 2f;
    
    private int currentHealth = maxHealth;
    private bool isDead = false;
    private Animator animator;

    void Awake()
    {
        animator = GetComponent<Animator>();
    }

    void Start()
    {
        currentHealth = maxHealth;
    }

    public void TakeDamage(int damage)
    {
        if (isDead) return;
        
        currentHealth -= damage;
        
        // Visual feedback for damage
        float scale = 1f + ((maxHealth - currentHealth) / maxHealth) * healthVisualScale;
        transform.localScale = new Vector3(scale, scale, scale);
        
        // Red flash effect
        GetComponent<Renderer>().material.color = Color.red;
        StartCoroutine(FlashEffect());
        
        // Check if player is dead
        if (currentHealth <= 0)
        {
            Die();
        }
    }

    IEnumerator FlashEffect()
    {
        yield return new WaitForSeconds(0.1f);
        GetComponent<Renderer>().material.color = Color.white;
        
        yield return new WaitForSeconds(0.2f);
        GetComponent<Renderer>().material.color = Color.black;
    }

    public void Heal(int amount)
    {
        if (isDead || currentHealth >= maxHealth) return;
        
        currentHealth = Mathf.Min(currentHealth + amount, maxHealth);
    }

    public void Die()
    {
        isDead = true;
        currentHealth = 0;
        Invoke(nameof(Despawn), 3f);
    }

    void Despawn()
    {
        Destroy(gameObject);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, healthVisualScale);
    }
}
