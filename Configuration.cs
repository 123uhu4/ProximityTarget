using Dalamud.Configuration;

namespace ProximityTarget;

[System.Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 3;

    public bool Enabled { get; set; } = true;
    public float Radius { get; set; } = 10f;               // yalms
    public string TargetName { get; set; } = "";           // exact character name, e.g. "Firstname Lastname"
    public bool OnlyIfNoTarget { get; set; } = false;      // if true, won't override your current target
    public bool OnlyOutOfCombat { get; set; } = false;
    public bool RetargetWhileInRange { get; set; } = true;  // re-select them every check if you've switched away
    public float CheckIntervalSeconds { get; set; } = 30f; // how often to look for the person
}
