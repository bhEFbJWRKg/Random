using UnityEngine;
using System.Collections;

public class ParticleEffects : MonoBehaviour
{
    [Header("Particle Settings")]
    public int particleCount = 50;
    public float lifetime = 2f;
    public Color particleColor = new Color(0.5f, 0.3f, 0.1f);
    
    private ParticleSystem[] particles = new ParticleSystem[particleCount];

    void Start()
    {
        // Create dust particles floating in the air
        for (int i = 0; i < particleCount; i++)
        {
            ParticleSystem ps = new ParticleSystem();
            
            ps.main = new ParticleSystem.Main();
            ps.main.startLifetime = lifetime;
            ps.main.color = particleColor;
            ps.main.size = new Vector3(0.1f, 0.1f, 0.1f);
            ps.main.alpha = 0.5f;
            
            ps.texture = null;
            ps.updateMode = ParticleSystemUpdateMode.Onecurrent;
            ps.type = ParticleSystemType.Particle;
            ps.emission.enabled = true;
            ps.emission.rateOverTime = 1f;
            ps.emission.startDelay = Random.value * lifetime;
            
            particles[i] = ps;
        }
    }

    void Update()
    {
        // Animate each particle
        for (int i = 0; i < particles.Length; i++)
        {
            if (particles[i] != null)
            {
                float age = Random.value * lifetime;
                
                // Move particles randomly
                Vector3 newPos = transform.position + 
                    new Vector3(
                        Random.Range(-0.5f, 0.5f),
                        Random.Range(-0.5f, 0.5f),
                        Random.Range(-0.5f, 0.5f)
                    );
                
                particles[i].transform.position = newPos;
            }
        }
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = particleColor;
        Gizmos.DrawWireSphere(transform.position, 1f);
    }
}
