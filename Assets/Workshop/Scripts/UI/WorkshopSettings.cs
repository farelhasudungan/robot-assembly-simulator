using System;
using UnityEngine;

// Persistent workshop settings backed by PlayerPrefs with live change notifications.
// Audio volume values are persisted here now and ready to drive Milestone 3's AudioMixer
// exposed parameters ("MusicVol" / "SFXVol").
public class WorkshopSettings
{
    public const float DefaultSensitivity = 0.12f;
    public const bool DefaultInvertY = false;
    public const float DefaultMusicVolume = 0.80f;
    public const float DefaultSfxVolume = 0.90f;
    public const bool DefaultAssist = false;
    public const bool DefaultGuided = true;
    public const bool DefaultHdGraphics = true;

    const string KeySens = "RW_MouseSensitivity";
    const string KeyInvertY = "RW_InvertY";
    const string KeyMusic = "RW_MusicVolume";
    const string KeySfx = "RW_SfxVolume";
    const string KeyAssist = "RW_SnapAssist";
    const string KeyGuided = "RW_GuidedGhost";
    const string KeyHdGraphics = "RW_HdGraphics";

    public float MouseSensitivity { get; private set; } = DefaultSensitivity;
    public bool InvertY { get; private set; } = DefaultInvertY;
    public float MusicVolume { get; private set; } = DefaultMusicVolume;
    public float SfxVolume { get; private set; } = DefaultSfxVolume;
    public bool AssistMode { get; private set; } = DefaultAssist;
    public bool GuidedGhost { get; private set; } = DefaultGuided;
    public bool HdGraphics { get; private set; } = DefaultHdGraphics;

    public event Action Changed;

    public void Load()
    {
        MouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(KeySens, DefaultSensitivity), 0.04f, 0.32f);
        InvertY = PlayerPrefs.GetInt(KeyInvertY, DefaultInvertY ? 1 : 0) != 0;
        MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMusic, DefaultMusicVolume));
        SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeySfx, DefaultSfxVolume));
        AssistMode = PlayerPrefs.GetInt(KeyAssist, DefaultAssist ? 1 : 0) != 0;
        GuidedGhost = PlayerPrefs.GetInt(KeyGuided, DefaultGuided ? 1 : 0) != 0;
        HdGraphics = PlayerPrefs.GetInt(KeyHdGraphics, DefaultHdGraphics ? 1 : 0) != 0;
        Changed?.Invoke();
    }

    public void SetMouseSensitivity(float value)
    {
        MouseSensitivity = Mathf.Clamp(value, 0.04f, 0.32f);
        PlayerPrefs.SetFloat(KeySens, MouseSensitivity);
        Changed?.Invoke();
    }

    public void SetInvertY(bool value)
    {
        InvertY = value;
        PlayerPrefs.SetInt(KeyInvertY, value ? 1 : 0);
        Changed?.Invoke();
    }

    public void SetMusicVolume(float value)
    {
        MusicVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(KeyMusic, MusicVolume);
        Changed?.Invoke();
    }

    public void SetSfxVolume(float value)
    {
        SfxVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(KeySfx, SfxVolume);
        Changed?.Invoke();
    }

    public void SetAssistMode(bool value)
    {
        AssistMode = value;
        PlayerPrefs.SetInt(KeyAssist, value ? 1 : 0);
        Changed?.Invoke();
    }

    public void SetGuidedGhost(bool value)
    {
        GuidedGhost = value;
        PlayerPrefs.SetInt(KeyGuided, value ? 1 : 0);
        Changed?.Invoke();
    }

    public void SetHdGraphics(bool value)
    {
        HdGraphics = value;
        PlayerPrefs.SetInt(KeyHdGraphics, value ? 1 : 0);
        Changed?.Invoke();
    }

    public void ResetDefaults()
    {
        MouseSensitivity = DefaultSensitivity;
        InvertY = DefaultInvertY;
        MusicVolume = DefaultMusicVolume;
        SfxVolume = DefaultSfxVolume;
        AssistMode = DefaultAssist;
        GuidedGhost = DefaultGuided;
        HdGraphics = DefaultHdGraphics;
        Save();
        Changed?.Invoke();
    }

    public void Save()
    {
        PlayerPrefs.SetFloat(KeySens, MouseSensitivity);
        PlayerPrefs.SetInt(KeyInvertY, InvertY ? 1 : 0);
        PlayerPrefs.SetFloat(KeyMusic, MusicVolume);
        PlayerPrefs.SetFloat(KeySfx, SfxVolume);
        PlayerPrefs.SetInt(KeyAssist, AssistMode ? 1 : 0);
        PlayerPrefs.SetInt(KeyGuided, GuidedGhost ? 1 : 0);
        PlayerPrefs.SetInt(KeyHdGraphics, HdGraphics ? 1 : 0);
        PlayerPrefs.Save();
    }
}
