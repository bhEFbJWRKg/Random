using UnityEngine;

public class Movement : MonoBehaviour
{
    private Vector3 velocity = Vector3.zero;
    private Vector3 acceleration = Vector3.zero;

    void AddVelocity(Vector3 newVelocity)
    {
        velocity += newVelocity * Time.deltaTime;
    }

    void FixedUpdate()
    {
        transform.position += velocity * Time.fixedDeltaTime;

        // Apply gravity
        if (velocity.y < 0f)
        {
            velocity.y -= 9.81f * Time.fixedDeltaTime;
        }

        // Zero out horizontal velocity when not moving
        if (Input.GetAxis("Horizontal") == 0 && Input.GetAxis("Vertical") == 0)
        {
            acceleration = Vector3.zero;
        }
    }
}
