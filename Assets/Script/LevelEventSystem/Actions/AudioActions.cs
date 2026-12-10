using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace Dreamrift.LevelEvents
{
    [Serializable]
    [LevelEventActionMenu("Audio/Play Clip")]
    public class PlayAudioClipAction : LevelEventAction
    {
        [Tooltip("Klip suara yang diputar (auman, gerbang terbuka, jingle harta karun, dsb.).")]
        [SerializeField] private AudioClip clip;
        [SerializeField, Range(0f, 1f)] private float volume = 1f;
        [SerializeField, Range(0.1f, 3f)] private float pitch = 1f;
        [Tooltip("Variasi pitch acak (±) agar suara tidak monoton.")]
        [SerializeField, Range(0f, 0.5f)] private float pitchVariation;

        [Header("Posisi & Spatial")]
        [Tooltip("0 = 2D (terdengar sama di mana pun). 1 = 3D (volume bergantung jarak ke kamera/listener).")]
        [SerializeField, Range(0f, 1f)] private float spatialBlend = 1f;
        [Tooltip("Sumber suara. Default: posisi trigger. Pilih LastSpawned agar suara keluar dari monster.")]
        [SerializeField] private LevelEventTarget playAt = new LevelEventTarget(LevelEventTargetSource.Trigger);
        [Tooltip("Suara ikut bergerak bersama objek sumber.")]
        [SerializeField] private bool followTarget;
        [SerializeField, Min(0.01f)] private float minDistance = 2f;
        [SerializeField, Min(0.1f)] private float maxDistance = 40f;
        [Tooltip("Mixer group (opsional), mis. SFX.")]
        [SerializeField] private AudioMixerGroup output;

        [Header("Alur")]
        [Tooltip("Tunggu klip selesai sebelum lanjut ke langkah berikutnya.")]
        [SerializeField] private bool waitUntilFinished;

        public AudioClip Clip
        {
            get => clip;
            set => clip = value;
        }

        public LevelEventTarget PlayAt => playAt;

        public override IEnumerator Execute(LevelEventContext context)
        {
            if (clip == null)
            {
                context.Warn(this, "Audio Clip belum diisi. Dilewati.");
                yield break;
            }

            Transform source = playAt.ResolveTransform(context);
            if (source == null && !playAt.IsNone)
                context.Warn(this, $"Sumber suara '{playAt.Describe()}' tidak ditemukan; diputar di posisi trigger.");
            if (source == null) source = context.Origin;

            var audioObject = new GameObject($"LevelEvent_Audio ({clip.name})");
            if (source != null)
            {
                audioObject.transform.position = source.position;
                if (followTarget) audioObject.transform.SetParent(source, true);
            }

            var audioSource = audioObject.AddComponent<AudioSource>();
            audioSource.clip = clip;
            audioSource.volume = volume;
            audioSource.pitch = Mathf.Max(0.1f, pitch + UnityEngine.Random.Range(-pitchVariation, pitchVariation));
            audioSource.spatialBlend = spatialBlend;
            audioSource.minDistance = minDistance;
            audioSource.maxDistance = Mathf.Max(minDistance, maxDistance);
            audioSource.rolloffMode = AudioRolloffMode.Linear;
            audioSource.outputAudioMixerGroup = output;
            audioSource.playOnAwake = false;
            audioSource.Play();

            float length = clip.length / audioSource.pitch;
            UnityEngine.Object.Destroy(audioObject, length + 0.1f);

            if (waitUntilFinished)
                yield return context.Wait(length);
        }

        public override void Validate(List<string> warnings)
        {
            if (clip == null) warnings.Add("Audio Clip belum diisi.");
            if (playAt.IsMisconfigured) warnings.Add("Play At belum lengkap.");
        }

        public override string GetSummary() => $"{NameOf(clip)} @ {playAt.Describe()}";
    }

    public enum LevelEventAudioSourceCommand
    {
        Play,
        Stop,
        Pause,
        UnPause,
        ChangeClip
    }

    /// <summary>Mengontrol AudioSource yang sudah ada di scene, mis. mengganti ambience dengan fade.</summary>
    [Serializable]
    [LevelEventActionMenu("Audio/Audio Source")]
    public class AudioSourceControlAction : LevelEventAction
    {
        [Tooltip("AudioSource di scene (musik/ambience).")]
        [SerializeField] private AudioSource source;
        [Tooltip("ChangeClip: fade out klip lama lalu fade in klip baru (cocok untuk mengganti audio lingkungan).")]
        [SerializeField] private LevelEventAudioSourceCommand command = LevelEventAudioSourceCommand.ChangeClip;
        [Tooltip("Klip baru untuk ChangeClip.")]
        [SerializeField] private AudioClip newClip;
        [Tooltip("Ulangi klip baru (untuk ambience/musik).")]
        [SerializeField] private bool loop = true;
        [Tooltip("Volume akhir untuk Play/ChangeClip.")]
        [SerializeField, Range(0f, 1f)] private float targetVolume = 1f;
        [Tooltip("Durasi fade (detik). 0 = langsung.")]
        [SerializeField, Min(0f)] private float fadeDuration = 1f;
        [Tooltip("Tunggu fade selesai sebelum lanjut.")]
        [SerializeField] private bool waitForFade;

        public LevelEventAudioSourceCommand Command
        {
            get => command;
            set => command = value;
        }

        public override IEnumerator Execute(LevelEventContext context)
        {
            if (source == null)
            {
                context.Warn(this, "Audio Source belum diisi. Dilewati.");
                yield break;
            }

            if (command == LevelEventAudioSourceCommand.ChangeClip && newClip == null)
            {
                context.Warn(this, "New Clip belum diisi. Dilewati.");
                yield break;
            }

            switch (command)
            {
                case LevelEventAudioSourceCommand.Pause:
                    source.Pause();
                    yield break;
                case LevelEventAudioSourceCommand.UnPause:
                    source.UnPause();
                    yield break;
            }

            IEnumerator routine = Run(source, command, newClip, loop, targetVolume, fadeDuration, context.UseUnscaledTime);
            if (waitForFade || fadeDuration <= 0f || context.Sequence == null || !context.Sequence.isActiveAndEnabled)
                yield return routine;
            else
                context.Sequence.StartCoroutine(routine);
        }

        private static IEnumerator Run(AudioSource source, LevelEventAudioSourceCommand command, AudioClip clip, bool loop, float targetVolume, float duration, bool unscaled)
        {
            switch (command)
            {
                case LevelEventAudioSourceCommand.Play:
                    if (duration > 0f) source.volume = 0f;
                    if (!source.isPlaying) source.Play();
                    yield return Fade(source, targetVolume, duration, unscaled);
                    break;

                case LevelEventAudioSourceCommand.Stop:
                    float original = source.volume;
                    yield return Fade(source, 0f, duration, unscaled);
                    if (source == null) yield break;
                    source.Stop();
                    source.volume = original;
                    break;

                case LevelEventAudioSourceCommand.ChangeClip:
                    if (source.isPlaying)
                        yield return Fade(source, 0f, duration * 0.5f, unscaled);
                    if (source == null) yield break;
                    source.clip = clip;
                    source.loop = loop;
                    source.volume = duration > 0f ? 0f : targetVolume;
                    source.Play();
                    yield return Fade(source, targetVolume, duration * 0.5f, unscaled);
                    break;
            }
        }

        private static IEnumerator Fade(AudioSource source, float to, float duration, bool unscaled)
        {
            if (source == null) yield break;
            if (duration <= 0f)
            {
                source.volume = to;
                yield break;
            }

            float from = source.volume;
            float elapsed = 0f;
            while (elapsed < duration && source != null)
            {
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                source.volume = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
        }

        public override void Validate(List<string> warnings)
        {
            if (source == null) warnings.Add("Audio Source belum diisi.");
            if (command == LevelEventAudioSourceCommand.ChangeClip && newClip == null) warnings.Add("New Clip belum diisi.");
        }

        public override string GetSummary()
        {
            string clipName = command == LevelEventAudioSourceCommand.ChangeClip ? $" → {NameOf(newClip)}" : string.Empty;
            return $"{command} {NameOf(source)}{clipName}";
        }
    }
}
