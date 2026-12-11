using UnityEngine;

public class EnemyAI : MonoBehaviour
{
    [Header("AI Settings")]
    public float moveSpeed = 3f;
    public float detectionRange = 10f;
    public float chaseDistance = 5f;
    
    private Transform player;
    private Vector3 startPos;

    void Start()
    {
        startPos = transform.position;
        
        // Find the player object
        player = GameObject.FindGameObjectWithTag("Player");
    }

    void Update()
    {
        // Check if player is in detection range
        if (player != null)
        {
            float distanceToPlayer = Vector3.Distance(transform.position, player.position);
            
            if (distanceToPlayer <= detectionRange)
            {
                // Start chasing the player
                Transform target = player;
                
                // Move towards player with simple pathfinding
                Vector3 direction = (target.position - transform.position).normalized;
                transform.position += direction * moveSpeed * Time.deltaTime;
                
                // Look at player
                transform.LookAt(target);
            }
        }
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(startPos, detectionRange);
    }
}
