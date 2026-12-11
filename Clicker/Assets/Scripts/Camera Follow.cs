using UnityEngine;

public class CameraFollow : MonoBehaviour
{
    private Camera _cam;
    [SerializeField] float maxZoom;
    [SerializeField] float minZoom;
    [SerializeField] float zoomSpeed;
    [SerializeField] float reZoom;
    [SerializeField] GameObject target;
    [SerializeField] float speed;
    [SerializeField] float maxStretchX = 2f; 
    [SerializeField] float minStretchX = -2f; 

    void Awake()
    {
        _cam = GetComponent<Camera>();
    }

    void LateUpdate()
    {
        float targetX = target.transform.position.x;
        float currentCamX = transform.position.x;
        float offset = targetX - currentCamX;
        float desiredCamX;

        if (offset >= maxStretchX)
        {
            _cam.orthographicSize = Mathf.Lerp(_cam.orthographicSize, minZoom, reZoom * Time.deltaTime);
            desiredCamX = targetX - maxStretchX;
        }
        else if (offset <= minStretchX)
        {
            _cam.orthographicSize = Mathf.Lerp(_cam.orthographicSize, minZoom, reZoom * Time.deltaTime);
            desiredCamX = targetX - minStretchX;
        }
        else
        {
            desiredCamX = Mathf.MoveTowards(currentCamX, targetX, speed * Time.deltaTime);
            _cam.orthographicSize = Mathf.Lerp(_cam.orthographicSize, maxZoom, zoomSpeed * Time.deltaTime);
        }

        transform.position = new Vector3(desiredCamX, transform.position.y, transform.position.z);
    }
}