using UnityEngine;

[RequireComponent(typeof(Movement))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement Settings")]
    public float moveSpeed = 5f;
    public float acceleration = 10f;
    public float deceleration = 20f;
    public float jumpForce = 3f;

    private Movement movement;
    private bool isGrounded = false;
    private Vector3 velocity = Vector3.zero;
    private bool canJump = true;

    void Awake()
    {
        movement = GetComponent<Movement>();
    }

    void Start()
    {
        // Initialize jump state
        canJump = Physics.Raycast(transform.position, Vector3.down, 0.1f);
    }

    void Update()
    {
        if (!movement) return;

        float horizontalInput = Input.GetAxis("Horizontal");
        float verticalInput = Input.GetAxis("Vertical");

        // Calculate desired velocity
        Vector3 desiredVelocity = new Vector3(horizontalInput * moveSpeed, 0f, verticalInput * moveSpeed);

        // Apply acceleration or deceleration
        if (velocity.sqrMagnitude > 0.1f)
        {
            float speedRatio = velocity.magnitude / moveSpeed;
            if (speedRatio < 1f)
            {
                movement.AddVelocity(desiredVelocity * acceleration);
            }
            else
            {
                movement.AddVelocity(desiredVelocity * deceleration);
            }
        }
        else
        {
            movement.AddVelocity(desiredVelocity);
        }

        // Jump input
        if (Input.GetButtonDown("Jump") && canJump)
        {
            velocity.y = jumpForce;
            canJump = false;
        }

        // Check ground collision
        isGrounded = Physics.Raycast(transform.position, Vector3.down, 0.1f);
        if (!isGrounded && velocity.y < 0f)
        {
            velocity.y = 0f;
        }
    }
}
