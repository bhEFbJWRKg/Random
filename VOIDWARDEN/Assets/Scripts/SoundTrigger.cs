using UnityEngine;
using System.Collections;

public class SoundTrigger : MonoBehaviour
{
    [Header("Sound Settings")]
    public AudioSource audioSource;
    public AudioClip windSound;
    public AudioClip staticNoise;
    public AudioClip distantFootsteps;
    
    private bool isPlaying = false;
    private float nextPlayTime = 0f;

    void Start()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }
        }
        
        nextPlayTime = Time.time;
    }

    void Update()
    {
        // Play wind sound randomly for eerie atmosphere
        if (isPlaying && Time.time >= nextPlayTime)
        {
            PlaySound(windSound);
            isPlaying = false;
            
            // Randomize next play time
            nextPlayTime = Time.time + Random.Range(1f, 3f);
        }

        // Occasionally play static noise for unsettling effect
        if (Time.time >= nextPlayTime && Random.value < 0.05f)
        {
            PlaySound(staticNoise);
            isPlaying = false;
            
            // Randomize next play time
            nextPlayTime = Time.time + Random.Range(2f, 5f);
        }

        // Sometimes play distant footsteps for tension
        if (Time.time >= nextPlayTime && Random.value < 0.02f)
        {
            PlaySound(distantFootsteps);
            isPlaying = false;
            
            // Randomize next play time
            nextPlayTime = Time.time + Random.Range(3f, 6f);
        }
    }

    void PlaySound(AudioClip clip)
    {
        if (audioSource != null && audioSource.clip == null)
        {
            audioSource.clip = clip;
        }
        
        audioSource.Play();
    }

    public void StopSounds()
    {
        if (audioSource != null)
        {
            audioSource.Stop();
        }
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, 5f);
    }
}
