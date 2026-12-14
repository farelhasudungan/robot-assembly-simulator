using UnityEngine;

// Remembers, across sessions, which robots the player has assembled at least once. Keyed by the
// catalog entry's display name and stored in PlayerPrefs like the workshop settings.
public static class RobotProgress
{
    const string Prefix = "RobotWorkshop.Built.";

    public static bool IsBuilt(string robotName)
    {
        return !string.IsNullOrEmpty(robotName) && PlayerPrefs.GetInt(Prefix + robotName, 0) == 1;
    }

    public static void MarkBuilt(string robotName)
    {
        if (string.IsNullOrEmpty(robotName) || IsBuilt(robotName)) return;
        PlayerPrefs.SetInt(Prefix + robotName, 1);
        PlayerPrefs.Save();
    }

    public static void Forget(string robotName)
    {
        PlayerPrefs.DeleteKey(Prefix + robotName);
        PlayerPrefs.Save();
    }
}
