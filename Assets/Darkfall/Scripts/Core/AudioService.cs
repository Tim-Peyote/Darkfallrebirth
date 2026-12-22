using System.Collections.Generic;
using Darkfall.World;
using UnityEngine;

namespace Darkfall.Core
{
    public enum ContactSound
    {
        Cleave, Pierce, Crush, Guard, Arrow, Masonry, Combust, Rime,
        Venom, Wound, ShatterWard, BladeAir, KnifeAir, Rumble
    }

    public sealed class AudioService : MonoBehaviour
    {
        private AudioSource music;
        private AudioSource effects;
        private AudioSource ambience;
        private readonly AudioSource[] local = new AudioSource[14];
        private readonly AudioSource[] contacts = new AudioSource[8];
        private readonly Dictionary<ContactSound, AudioClip[]> bank = new Dictionary<ContactSound, AudioClip[]>();
        private readonly Dictionary<(ContactSound, bool), (float time, float gain, int variant)> recent =
            new Dictionary<(ContactSound, bool), (float, float, int)>();
        private readonly int[] nextContact = new int[2];
        private float musicDuck = 1f;
        private float recoverAt;
        private int voice;
        private float ambienceGain;
        private int variation;
        private AudioClip roomTone;
        private readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, (float until, float gain)> effectReadyAt =
            new Dictionary<string, (float, float)>();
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
            for (int i = 0; i < contacts.Length; i++)
            {
                var source = contacts[i] = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.priority = 32;
            }
            foreach (ContactSound kind in System.Enum.GetValues(typeof(ContactSound)))
            {
                var clips = bank[kind] = new AudioClip[3];
                for (int i = 0; i < clips.Length; i++)
                {
                    clips[i] = Load("Audio/Fx/" + kind + i);
                    if (clips[i] != null) clips[i].LoadAudioData();
                }
            }
            SetVolume(volume);
        }

        public void ApplySettings(SaveData settings)
        {
            this.settings = settings;
            AudioListener.volume = settings.audioEnabled ? Mathf.Clamp01(settings.masterVolume) : 0;
            UpdateMusicVolume();
            effects.volume = Mathf.Clamp01(settings.sfxVolume);
            ambience.volume = effects.volume * ambienceGain * (paused ? .21f : 1f);
            foreach (var channel in local) channel.volume = effects.volume;
            foreach (var channel in contacts) channel.volume = effects.volume;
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

        private void UpdateMusicVolume()
        {
            if (settings != null)
                music.volume = Mathf.Clamp01(settings.musicVolume) * musicGain * musicDuck * (paused ? .35f : 1f);
        }

        private void Update()
        {
            if (musicDuck < 1f && Time.unscaledTime >= recoverAt)
            {
                musicDuck = Mathf.MoveTowards(musicDuck, 1f, Time.unscaledDeltaTime * 1.65f);
                UpdateMusicVolume();
            }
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

        // Resolve contacts independently of particle capacity, weapon windups and enemy cries.
        // Cluster simultaneous area hits, while a louder or direct hit still cuts through.
        public void Contact(ContactSound kind, Vector2 point, float gain = 1f, bool direct = false)
        {
            var game = GameManager.Instance;
            if (game == null || game.Player == null || gain <= 0f || effects.volume <= 0f) return;
            Vector2 origin = game.Player.transform.position;
            var delta = point - origin;
            var distance = delta.magnitude;
            if (distance >= 13f) return;
            gain *= 1f - Mathf.SmoothStep(0f, 1f, distance / 13f);
            if (!direct && distance > 2f && game.Dungeon != null && !game.Dungeon.HasLineOfSight(origin, point))
                gain *= .38f;
            if (gain < .035f) return;
            var key = (kind, direct);
            var now = Time.unscaledTime;
            var found = recent.TryGetValue(key, out var previous);
            if (found && now < previous.time + (direct ? .034f : .07f) && gain <= previous.gain * 1.28f) return;
            var clips = bank[kind];
            var index = found ? (previous.variant + 1) % clips.Length : 0;
            if (clips[index] == null) return;
            recent[key] = (now, gain, index);

            // Half the pool is reserved for player actions and damage. Never cut a player
            // impact short just because a volley has reached the far wall.
            int start = direct ? 0 : contacts.Length / 2;
            int size = contacts.Length / 2;
            int pool = direct ? 0 : 1;
            int chosen = start + nextContact[pool];
            for (int i = 0; i < size; i++)
            {
                int slot = start + (chosen - start + i) % size;
                if (!contacts[slot].isPlaying) { chosen = slot; break; }
            }
            nextContact[pool] = (chosen - start + 1) % size;
            var source = contacts[chosen];
            source.Stop();
            source.panStereo = Mathf.Clamp(IsoWorld.ProjectDirection(delta).x / 7f, -.75f, .75f);
            source.pitch = .98f + .02f * index;
            source.PlayOneShot(clips[index], Mathf.Clamp01(gain) * .81f);
            if (direct && gain >= .6f)
            {
                musicDuck = .71f;
                recoverAt = now + .065f;
                UpdateMusicVolume();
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
            if (effectReadyAt.TryGetValue(clipName, out var last) && now < last.until && gain <= last.gain * 1.3f) return;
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
            effectReadyAt[clipName] = (now + EffectCooldown(clipName), gain);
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
