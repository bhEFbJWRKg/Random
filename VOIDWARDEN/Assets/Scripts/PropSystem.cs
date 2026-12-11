using UnityEngine;
using System.Collections;

public class PropSystem : MonoBehaviour
{
    [Header("Prop Settings")]
    public bool movable = true;
    public float dragForce = 5f;
    public float rotationSpeed = 10f;
    
    private Rigidbody rb;
    private Collider collider;
    private bool isDragging = false;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        collider = GetComponent<Collider>();
        
        if (rb == null)
        {
            rb = gameObject.AddComponent<Rigidbody>();
        }
        
        rb.freezeRotation = true;
        rb.drag = 0.9f;
    }

    void Update()
    {
        // Check for input to drag prop
        if (Input.GetButtonDown("Fire1") && isDragging)
        {
            MoveProp();
        }
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.blue;
        Gizmos.DrawWireSphere(transform.position, 1f);
    }

    private void MoveProp()
    {
        if (movable && rb != null)
        {
            Vector3 moveDirection = Input.mousePosition;
            
            // Apply force to prop
            rb.AddForce(moveDirection * dragForce, ForceMode.Impulse);
            
            // Rotate prop based on input direction
            Quaternion rotation = Quaternion.Euler(0, 0, moveDirection.y * 180f);
            transform.rotation *= rotation;
        }
    }

    public void SetMovable(bool movable)
    {
        this.movable = movable;
    }
}
