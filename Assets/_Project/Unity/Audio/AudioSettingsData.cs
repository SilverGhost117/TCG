using System;
using UnityEngine;

namespace Aethercrown.Unity.Audio
{
    /// <summary>
    /// Serializable volume settings for Master, Music (BGM), and SFX/Stinger buses.
    /// </summary>
    [Serializable]
    public sealed class AudioSettingsData
    {
        private const string PrefMasterKey = "Aethercrown.Audio.Master";
        private const string PrefMusicKey = "Aethercrown.Audio.Music";
        private const string PrefSfxKey = "Aethercrown.Audio.Sfx";

        [SerializeField] private float _masterVolume = 1.0f;
        [SerializeField] private float _musicVolume = 0.75f;
        [SerializeField] private float _sfxVolume = 0.90f;

        /// <summary>Gets or sets the master output volume in [0, 1].</summary>
        public float MasterVolume
        {
            get => _masterVolume;
            set => _masterVolume = Mathf.Clamp(value, 0f, 1f);
        }

        /// <summary>Gets or sets the music bus volume in [0, 1].</summary>
        public float MusicVolume
        {
            get => _musicVolume;
            set => _musicVolume = Mathf.Clamp(value, 0f, 1f);
        }

        /// <summary>Gets or sets the SFX and stinger bus volume in [0, 1].</summary>
        public float SfxVolume
        {
            get => _sfxVolume;
            set => _sfxVolume = Mathf.Clamp(value, 0f, 1f);
        }

        /// <summary>Computes the effective BGM bus volume (Master * Music).</summary>
        public float GetEffectiveMusicVolume()
        {
            return Mathf.Clamp(_masterVolume * _musicVolume, 0f, 1f);
        }

        /// <summary>Computes the effective SFX bus volume (Master * Sfx).</summary>
        public float GetEffectiveSfxVolume()
        {
            return Mathf.Clamp(_masterVolume * _sfxVolume, 0f, 1f);
        }

        /// <summary>Loads saved slider volumes from PlayerPrefs with safe fallback defaults.</summary>
        public void LoadFromPrefs()
        {
            MasterVolume = PlayerPrefs.GetFloat(PrefMasterKey, _masterVolume);
            MusicVolume = PlayerPrefs.GetFloat(PrefMusicKey, _musicVolume);
            SfxVolume = PlayerPrefs.GetFloat(PrefSfxKey, _sfxVolume);
        }

        /// <summary>Persists current slider volumes to PlayerPrefs.</summary>
        public void SaveToPrefs()
        {
            PlayerPrefs.SetFloat(PrefMasterKey, _masterVolume);
            PlayerPrefs.SetFloat(PrefMusicKey, _musicVolume);
            PlayerPrefs.SetFloat(PrefSfxKey, _sfxVolume);
        }
    }
}
