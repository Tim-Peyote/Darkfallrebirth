using System.Collections.Generic;
using UnityEngine;

namespace Darkfall.Core
{
    public sealed class AudioService : MonoBehaviour
    {
        private AudioSource music;
        private AudioSource effects;
        private readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, float> effectReadyAt = new Dictionary<string, float>();
        private SaveData settings;
        private bool paused;
        private float musicGain = 1f;
        private Coroutine transition;
        private AudioClip requested;

        public void Initialize(float volume)
        {
            music = gameObject.AddComponent<AudioSource>();
            effects = gameObject.AddComponent<AudioSource>();
            music.loop = true;
            SetVolume(volume);
        }

        public void ApplySettings(SaveData settings)
        {
            this.settings = settings;
            AudioListener.volume = settings.audioEnabled ? Mathf.Clamp01(settings.masterVolume) : 0;
            music.volume = Mathf.Clamp01(settings.musicVolume) * musicGain * (paused ? .35f : 1f);
            effects.volume = Mathf.Clamp01(settings.sfxVolume);
        }

        public void SetPaused(bool value)
        {
            paused = value;
            if (settings != null) ApplySettings(settings);
        }

        public void SetVolume(float volume)
        {
            AudioListener.volume = Mathf.Clamp01(volume);
        }

        public void PlayMusic(string clipName)
        {
            var clip = Load("Audio/" + clipName);
            if (clip == null || requested == clip && music.isPlaying) return;
            requested = clip;
            if (transition != null) StopCoroutine(transition);
            transition = StartCoroutine(ChangeTrack(clip));
        }

        private System.Collections.IEnumerator ChangeTrack(AudioClip clip)
        {
            if (music.clip != null && music.isPlaying)
                while (musicGain > 0f)
                {
                    musicGain = Mathf.MoveTowards(musicGain, 0, Time.unscaledDeltaTime * 4f);
                    if (settings != null) ApplySettings(settings);
                    yield return null;
                }
            music.clip = clip;
            musicGain = 0f;
            if (settings != null) ApplySettings(settings);
            music.Play();
            while (musicGain < 1f)
            {
                musicGain = Mathf.MoveTowards(musicGain, 1, Time.unscaledDeltaTime * 2.4f);
                if (settings != null) ApplySettings(settings);
                yield return null;
            }
            transition = null;
        }

        public void PlayAt(string clipName, Vector2 source, float gain = 1f)
        {
            var player = GameManager.Instance?.Player;
            if (player == null) return;
            var distance = Vector2.Distance(source, player.transform.position);
            if (distance < 12f) PlayEffect(clipName, gain * (1f - Mathf.SmoothStep(0f, 1f, distance / 12f)));
        }

        public void PlayEffect(string clipName, float gain = 1f)
        {
            if (string.IsNullOrEmpty(clipName)) return;
            var now = Time.unscaledTime;
            if (effectReadyAt.TryGetValue(clipName, out var readyAt) && now < readyAt) return;
            var clip = Load("Audio/Fx/" + clipName);
            if (clip == null) return;
            effects.PlayOneShot(clip, Mathf.Clamp01(gain) * .83f);
            effectReadyAt[clipName] = now + EffectCooldown(clipName);
        }

        private static float EffectCooldown(string clipName)
        {
            // Combat clips have long tails. A shared limiter prevents a pack from stacking the
            // same full-volume sample dozens of times in one frame without muting distinct events.
            switch (clipName)
            {
                case "Fireball": return .48f;
                case "Focus": return .09f;
                case "Press": return .06f;
                case "Coin": return .1f;
                case "Ward":
                case "Rite":
                case "Threat": return .34f;
                case "Impact": return .075f;
                case "StepWet":
                case "StepMetal": return .13f;
                case "BowRelease": return .13f;
                case "Spit": return .2f;
                case "sword":
                case "Dagger": return .16f;
                case "enemy_hit": return .075f;
                case "heroes_hit": return .12f;
                case "enemy_die": return .09f;
                case "explosion": return .35f;
                default: return .025f;
            }
        }

        private AudioClip Load(string path)
        {
            if (cache.TryGetValue(path, out var loaded)) return loaded;
            loaded = Resources.Load<AudioClip>(path);
            cache[path] = loaded;
            if (loaded == null) Debug.LogWarning("Audio clip is missing from Resources: " + path, this);
            return loaded;
        }
    }
}
