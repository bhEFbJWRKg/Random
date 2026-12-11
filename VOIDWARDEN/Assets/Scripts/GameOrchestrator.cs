using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class GameOrchestrator : MonoBehaviour {
    [Header("Game Settings")]
    public bool isRunning = true;
    public float frameRate = 60f;
    
    [Header("Systems")]
    public PlayerHealth playerHealth;
    public PathfinderEnemy enemyAI;
    public FlashlightSystem flashlightSystem;
    public SoundManager soundManager;
    public DynamicLighting dynamicLighting;
    public CollisionManager collisionManager;
    public ParticleEmitter particleEmitter;
    public LevelManager levelManager;
    
    private void Start() {
        // Initialize all systems
        if (playerHealth == null) playerHealth = GetComponent<PlayerHealth>();
        if (enemyAI == null) enemyAI = FindObjectOfType<PathfinderEnemy>();
        if (flashlightSystem == null) flashlightSystem = FindObjectOfType<FlashlightSystem>();
        if (soundManager == null) soundManager = FindObjectOfType<SoundManager>();
        if (dynamicLighting == null) dynamicLighting = FindObjectOfType<DynamicLighting>();
        if (collisionManager == null) collisionManager = FindObjectOfType<CollisionManager>();
        if (particleEmitter == null) particleEmitter = FindObjectOfType<ParticleEmitter>();
        if (levelManager == null) levelManager = FindObjectOfType<LevelManager>();
        
        // Start game loop
        StartCoroutine(GameLoop());
    }

    private IEnumerator GameLoop() {
        while (isRunning) {
            yield return new WaitForSeconds(1f / frameRate);
            
            // Update all systems
            if (playerHealth != null) playerHealth.Update();
            if (enemyAI != null) enemyAI.Update();
            if (flashlightSystem != null) flashlightSystem.Update();
            if (soundManager != null) soundManager.Update();
            if (dynamicLighting != null) dynamicLighting.Update();
            if (collisionManager != null) collisionManager.Update();
            if (particleEmitter != null) particleEmitter.Update();
            if (levelManager != null) levelManager.Update();
            
            yield return 0; // Wait for next frame
        }
    }

    public void PauseGame() {
        isRunning = false;
        if (soundManager != null) soundManager.StopAllSounds();
    }

    public void ResumeGame() {
        isRunning = true;
        if (soundManager != null) soundManager.PlayAmbientSound();
    }

    private void OnDestroy() {
        StopAllCoroutines();
        Destroy(playerHealth);
        Destroy(enemyAI);
        Destroy(flashlightSystem);
        Destroy(soundManager);
        Destroy(dynamicLighting);
        Destroy(collisionManager);
        Destroy(particleEmitter);
        Destroy(levelManager);
    }
}
