using UnityEngine;

// Added automatically to every body part by StickmanController. You don't add this yourself.
// Tells the controller when a body part slams into something, so he takes damage from impacts.
public class StickmanBodyPart : MonoBehaviour
{
    [HideInInspector] public StickmanController owner;
    private Rigidbody2D rb;

    private void Awake() => rb = GetComponent<Rigidbody2D>();

    private void OnCollisionEnter2D(Collision2D c)
    {
        if (owner != null) owner.PartImpact(rb, c);
    }

    // Sliding along something: bloody limbs smear it
    private void OnCollisionStay2D(Collision2D c)
    {
        if (owner != null) owner.PartSlide(rb, c);
    }
}