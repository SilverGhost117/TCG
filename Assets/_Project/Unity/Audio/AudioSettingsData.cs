using System;
using UnityEngine;

namespace Aethercrown.Unity.Audio
{
    /// <summary>
    /// Serializable volume and mute settings for Master, Music (BGM), and SFX/Stinger buses,
    /// persisted across sessions via <see cref="PlayerPrefs"/>.
    /// </summary>
    [Serializable]
    public sealed class AudioSettingsData
    {
        private const string PrefMasterKey = "Aethercrown.Audio.Master";
        private const string PrefMusicKey = "Aethercrown.Audio.Music";
        private const string PrefSfxKey = "Aethercrown.Audio.Sfx";
        private const string PrefMutedKey = "Aethercrown.Audio.Muted";

        [SerializeField] private float _masterVolume = 1.0f;
        [SerializeField] private float _musicVolume = 0.45f;
        [SerializeField] private float _sfxVolume = 0.85f;
        [SerializeField] private bool _isMuted = false;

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

        /// <summary>Gets or sets whether all audio output is muted.</summary>
        public bool IsMuted
        {
            get => _isMuted;
            set => _isMuted = value;
        }

        /// <summary>Computes the effective BGM bus volume (0 when muted; otherwise Master * Music).</summary>
        public float GetEffectiveMusicVolume()
        {
            return _isMuted ? 0f : Mathf.Clamp(_masterVolume * _musicVolume, 0f, 1f);
        }

        /// <summary>Computes the effective SFX bus volume (0 when muted; otherwise Master * Sfx).</summary>
        public float GetEffectiveSfxVolume()
        {
            return _isMuted ? 0f : Mathf.Clamp(_masterVolume * _sfxVolume, 0f, 1f);
        }

        /// <summary>Loads saved slider volumes and mute flag from PlayerPrefs with safe fallback defaults.</summary>
        public void LoadFromPrefs()
        {
            MasterVolume = PlayerPrefs.GetFloat(PrefMasterKey, _masterVolume);
            MusicVolume = PlayerPrefs.GetFloat(PrefMusicKey, _musicVolume);
            SfxVolume = PlayerPrefs.GetFloat(PrefSfxKey, _sfxVolume);
            IsMuted = PlayerPrefs.GetInt(PrefMutedKey, _isMuted ? 1 : 0) != 0;
        }

        /// <summary>Persists current slider volumes and mute flag to PlayerPrefs.</summary>
        public void SaveToPrefs()
        {
            PlayerPrefs.SetFloat(PrefMasterKey, _masterVolume);
            PlayerPrefs.SetFloat(PrefMusicKey, _musicVolume);
            PlayerPrefs.SetFloat(PrefSfxKey, _sfxVolume);
            PlayerPrefs.SetInt(PrefMutedKey, _isMuted ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
