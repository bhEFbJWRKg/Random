using UnityEngine;
using System.Collections.Generic;

public class CollisionManager : MonoBehaviour
{
    public void OnPlayerCollision(Transform player)
    {
        Debug.Log("Player collided!");
    }
    
    public void OnEnemyCollision(Transform enemy)
    {
        Debug.Log("Enemy collided!");
    }
}
