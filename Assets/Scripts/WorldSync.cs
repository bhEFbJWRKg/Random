using UnityEngine;

// Multiplayer sync for the world: switched off for now (single player).
// The world already records every change as a small edit (World.EditMade, World.Receive, World.Begin(seed, edits))
// and loot changes (LootSpots.Changed, LootSpots.SetContents), so sending them over the network can be added here later
// without touching anything else. You don't add this anywhere.
public static class WorldSync
{
    // In a networked game right now
    public static bool Active => false;
    // A client that hasn't had the host's world yet
    public static bool WaitingForHost => false;
    // This machine's player number (0 offline)
    public static int LocalIndex => 0;

    public static void Attach(World w) { }
}