using UnityEngine;
using System.Collections.Generic;

public class PathfinderEnemy : MonoBehaviour
{
    public Transform player;
    public float moveSpeed = 5f;
    
    void Start()
    {
        // TODO: Set up AI behavior
    }
    
    void Update()
    {
        if (player != null)
        {
            Vector3 direction = (player.position - transform.position).normalized;
            Transform targetDir = new GameObject("Target").transform;
            targetDir.position = player.position;
            
            // Move towards player
            Vector3 moveDirection = Quaternion.LookRotation(direction).Multiply(new Vector3(moveSpeed, 0, 0));
            transform.position += moveDirection * Time.deltaTime;
        }
    }
}
