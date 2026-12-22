using System.Collections.Generic;
using Darkfall.World;
using UnityEngine;

namespace Darkfall.Core
{
    public sealed class AudioService : MonoBehaviour
    {
        private AudioSource music;
        private AudioSource effects;
        private AudioSource ambience;
        private readonly AudioSource[] local = new AudioSource[10];
        private int voice;
        private float ambienceGain;
        private int variation;
        private AudioClip roomTone;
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
            ambience = gameObject.AddComponent<AudioSource>();
            ambience.loop = true;
            ambience.volume = 0;
            for (int i = 0; i < local.Length; i++)
            {
                local[i] = gameObject.AddComponent<AudioSource>();
                local[i].playOnAwake = false;
            }
            SetVolume(volume);
        }

        public void ApplySettings(SaveData settings)
        {
            this.settings = settings;
            AudioListener.volume = settings.audioEnabled ? Mathf.Clamp01(settings.masterVolume) : 0;
            music.volume = Mathf.Clamp01(settings.musicVolume) * musicGain * (paused ? .35f : 1f);
            effects.volume = Mathf.Clamp01(settings.sfxVolume);
            ambience.volume = effects.volume * ambienceGain * (paused ? .21f : 1f);
            foreach (var channel in local) channel.volume = effects.volume;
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
            var chapter = clipName == "boss" ? ((GameManager.Instance.Depth - 1) / 10) % 5 + 1 :
                int.TryParse(clipName, out var track) ? track : 0;
            roomTone = chapter > 0 && chapter <= 5 ? Load("Audio/Fx/Ambience" + chapter) : null;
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

        private void Update()
        {
            // Let the old room decay even when the new floor uses the same music.
            var ready = roomTone == ambience.clip;
            var target = ready && roomTone != null ? .29f : 0f;
            if (ready && ambienceGain == target) return;
            ambienceGain = Mathf.MoveTowards(ambienceGain, target, Time.unscaledDeltaTime * (ready ? .32f : 1.25f));
            ambience.volume = effects.volume * ambienceGain * (paused ? .21f : 1f);
            if (!ready && ambienceGain <= 0f)
            {
                ambience.Stop();
                ambience.clip = roomTone;
                if (roomTone != null) ambience.Play();
            }
        }

        public void PlayAt(string clipName, Vector2 source, float gain = 1f)
        {
            var game = GameManager.Instance;
            if (game == null || game.Player == null) return;
            var listener = (Vector2)game.Player.transform.position;
            var delta = source - listener;
            var distance = delta.magnitude;
            if (distance >= 12f) return;
            var level = gain * (1f - Mathf.SmoothStep(0f, 1f, distance / 12f));
            if (level < .02f) return;
            if (distance > 2f && game.Dungeon != null && !game.Dungeon.HasLineOfSight(listener,source))
                level *= .42f;
            // Panning must follow projected screen X, not the dungeon's diagonal X axis.
            Play(clipName, level, Mathf.Clamp(IsoWorld.ProjectDirection(delta).x / 7f, -.8f, .8f));
        }

        public void PlayEffect(string clipName, float gain = 1f) => Play(clipName, gain, null);

        private void Play(string clipName, float gain, float? pan)
        {
            if (string.IsNullOrEmpty(clipName) || gain <= 0f) return;
            var now = Time.unscaledTime;
            if (effectReadyAt.TryGetValue(clipName, out var readyAt) && now < readyAt) return;
            var clip = Load("Audio/Fx/" + clipName);
            if (clip == null) return;
            var channel = effects;
            if (pan.HasValue)
            {
                for (int i = 0; i < local.Length; i++)
                {
                    voice = (voice + 1) % local.Length;
                    if (local[voice].isPlaying) continue;
                    channel = local[voice];
                    channel.panStereo = pan.Value;
                    variation = (variation + 5) % 11;
                    channel.pitch = .956f + variation * .0088f;
                    break;
                }
            }
            channel.PlayOneShot(clip, Mathf.Clamp01(gain) * .83f);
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
                case "Brand": return .18f;
                case "Clay": case "Censer": case "Porcelain": case "Husk": case "Shards":
                case "KillingBlow": return .10f;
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
