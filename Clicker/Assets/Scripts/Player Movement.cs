using UnityEngine;

public class PlayerMovement : MonoBehaviour
{
    [SerializeField] public float rollForce = 200f;
    [SerializeField] public float maxSpeed = 30f;
    [SerializeField] public float jumpForce = 10f;
    [SerializeField] private int jumpInterval = 2;
    [SerializeField] private float toohigh = 100f;
    private bool _canJump = true;
    private float _timer = 0f;
    private float _baseAltitude;
    private float _currentAltitude;
    private int _activeCollisions;
    private Rigidbody2D _rb;
    
    private bool _jumpRequested; 
    void OnCollisionEnter2D(Collision2D collision)
    {
        _baseAltitude = transform.position.y;
        print(_baseAltitude);
        _activeCollisions++;
    }

    void OnCollisionExit2D(Collision2D collision)
    {
        _activeCollisions--;
    }

    void Jump()
    {
        _rb.AddForce(Vector2.up * jumpForce, ForceMode2D.Impulse);
    }
    
    void Start()
    {
        _rb = GetComponent<Rigidbody2D>();
    }

    void Update() 
    {
        
        _currentAltitude = transform.position.y - _baseAltitude;
        if (_currentAltitude >= toohigh) {print("im scared of heights");}
        _timer += Time.deltaTime;
        if (_timer > jumpInterval)
        {
            _canJump = true;
            _timer = 0f;
        }
        
        if (Input.GetKeyDown(KeyCode.Space) && _activeCollisions >= 1 && _canJump)
        {
            _jumpRequested = true;
        }
    }

    void FixedUpdate()
    {
        float spinDirection = 0f;
        
        if (Input.GetKey(KeyCode.D)) spinDirection = -1f; 
        if (Input.GetKey(KeyCode.A)) spinDirection = 1f; 
        
        if (_jumpRequested)
        { 
            Jump();
            _jumpRequested = false;
            _canJump = false;
        }
        
        _rb.AddTorque(spinDirection * rollForce, ForceMode2D.Force);
        
        if (_rb.linearVelocity.magnitude > maxSpeed)
        {
            _rb.linearVelocity = _rb.linearVelocity.normalized * maxSpeed;
        }
    }
}