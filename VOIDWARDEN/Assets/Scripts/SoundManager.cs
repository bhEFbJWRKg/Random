using UnityEngine;
using System.Collections.Generic;

public class SoundManager : MonoBehaviour
{
    public static SoundManager instance;
    
    private Dictionary<string, AudioClip> soundClips = new Dictionary<string, AudioClip>();
    
    void Awake()
    {
        if (instance == null)
            instance = this;
        else
            Destroy(gameObject);
    }
    
    public void RegisterSound(string name, AudioClip clip)
    {
        soundClips[name] = clip;
    }
    
    public void PlaySound(string name)
    {
        if (soundClips.ContainsKey(name))
        {
            AudioSource.PlayClipAtPoint(soundClips[name], transform.position);
        }
    }
}
