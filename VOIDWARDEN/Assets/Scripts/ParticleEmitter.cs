using UnityEngine;

public class ParticleEmitter : MonoBehaviour
{
    public ParticleSystem particleSystem;
    
    void Start()
    {
        if (particleSystem != null)
            particleSystem.Play();
    }
}
