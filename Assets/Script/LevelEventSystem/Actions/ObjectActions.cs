using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    public enum LevelEventToggleMode
    {
        Activate,
        Deactivate,
        Toggle
    }

    [Serializable]
    [LevelEventActionMenu("Object/Set Active")]
    public class SetActiveAction : LevelEventAction
    {
        [Tooltip("Activate: tampilkan. Deactivate: sembunyikan. Toggle: balik status aktif.")]
        [SerializeField] private LevelEventToggleMode mode = LevelEventToggleMode.Activate;
        [Tooltip("GameObject di scene yang diubah (pintu, peti, panel UI, dekorasi, dsb.).")]
        [SerializeField] private List<GameObject> targets = new List<GameObject>();
        [Tooltip("Target tambahan dari context, mis. objek hasil spawn. Biarkan None jika tidak perlu.")]
        [SerializeField] private LevelEventTarget contextTarget = new LevelEventTarget();

        private readonly List<GameObject> resolved = new List<GameObject>();

        public LevelEventToggleMode Mode
        {
            get => mode;
            set => mode = value;
        }

        public List<GameObject> Targets => targets;

        public override IEnumerator Execute(LevelEventContext context)
        {
            int changed = 0;
            foreach (GameObject target in targets)
            {
                if (Apply(target)) changed++;
            }

            contextTarget.ResolveAll(context, resolved);
            foreach (GameObject target in resolved)
            {
                if (Apply(target)) changed++;
            }

            if (changed == 0)
                context.Warn(this, "Tidak ada GameObject yang diubah (daftar target kosong?).");

            yield break;
        }

        private bool Apply(GameObject target)
        {
            if (target == null) return false;

            bool active = mode == LevelEventToggleMode.Toggle ? !target.activeSelf : mode == LevelEventToggleMode.Activate;
            target.SetActive(active);
            return true;
        }

        public override void Validate(List<string> warnings)
        {
            bool anyTarget = false;
            foreach (GameObject target in targets)
            {
                if (target != null) anyTarget = true;
            }

            if (targets.Count > 0 && !anyTarget) warnings.Add("Ada slot target yang masih kosong.");
            if (!anyTarget && contextTarget.IsNone) warnings.Add("Belum ada target.");
            if (contextTarget.IsMisconfigured) warnings.Add("Context Target belum lengkap.");
        }

        public override string GetSummary()
        {
            int count = 0;
            foreach (GameObject target in targets)
            {
                if (target != null) count++;
            }

            string extra = contextTarget.IsNone ? string.Empty : $" + {contextTarget.Describe()}";
            string first = count == 1 ? targets.Find(t => t != null).name : $"{count} objek";
            return $"{mode} {first}{extra}";
        }

        public override void DrawGizmos(Transform owner)
        {
            foreach (GameObject target in targets)
            {
                if (target != null) DrawGizmoLine(owner, target.transform, new Color(0.4f, 0.8f, 1f));
            }
        }
    }

    public enum LevelEventParticleCommand
    {
        Play,
        Stop,
        StopAndClear,
        Restart
    }

    [Serializable]
    [LevelEventActionMenu("Object/Particle System")]
    public class ParticleSystemAction : LevelEventAction
    {
        [SerializeField] private LevelEventParticleCommand command = LevelEventParticleCommand.Play;
        [Tooltip("Particle System di scene (air terjun, debu, kilau harta karun, dsb.).")]
        [SerializeField] private List<ParticleSystem> particleSystems = new List<ParticleSystem>();
        [Tooltip("Ikut jalankan Particle System di child.")]
        [SerializeField] private bool includeChildren = true;
        [Tooltip("Aktifkan GameObject particle jika masih nonaktif (untuk Play/Restart).")]
        [SerializeField] private bool activateGameObject = true;

        public LevelEventParticleCommand Command
        {
            get => command;
            set => command = value;
        }

        public List<ParticleSystem> ParticleSystems => particleSystems;

        public override IEnumerator Execute(LevelEventContext context)
        {
            int count = 0;
            foreach (ParticleSystem system in particleSystems)
            {
                if (system == null) continue;

                bool starting = command == LevelEventParticleCommand.Play || command == LevelEventParticleCommand.Restart;
                if (starting && activateGameObject && !system.gameObject.activeSelf)
                    system.gameObject.SetActive(true);

                switch (command)
                {
                    case LevelEventParticleCommand.Play:
                        system.Play(includeChildren);
                        break;
                    case LevelEventParticleCommand.Stop:
                        system.Stop(includeChildren, ParticleSystemStopBehavior.StopEmitting);
                        break;
                    case LevelEventParticleCommand.StopAndClear:
                        system.Stop(includeChildren, ParticleSystemStopBehavior.StopEmittingAndClear);
                        break;
                    case LevelEventParticleCommand.Restart:
                        system.Stop(includeChildren, ParticleSystemStopBehavior.StopEmittingAndClear);
                        system.Play(includeChildren);
                        break;
                }

                count++;
            }

            if (count == 0)
                context.Warn(this, "Daftar Particle System kosong.");

            yield break;
        }

        public override void Validate(List<string> warnings)
        {
            if (!particleSystems.Exists(system => system != null)) warnings.Add("Daftar Particle System kosong.");
        }

        public override string GetSummary()
        {
            int count = particleSystems.FindAll(system => system != null).Count;
            return count == 1 ? $"{command} {particleSystems.Find(system => system != null).name}" : $"{command} {count} particle";
        }

        public override void DrawGizmos(Transform owner)
        {
            foreach (ParticleSystem system in particleSystems)
            {
                if (system != null) DrawGizmoLine(owner, system.transform, new Color(0.6f, 0.9f, 1f));
            }
        }
    }

    [Serializable]
    [LevelEventActionMenu("Object/Set Component Enabled")]
    public class SetComponentEnabledAction : LevelEventAction
    {
        [Tooltip("Enable/Disable/Toggle komponen. Mendukung Behaviour (script, Light, dll.), Collider, dan Renderer.")]
        [SerializeField] private LevelEventToggleMode mode = LevelEventToggleMode.Activate;
        [Tooltip("Seret header komponen (bukan GameObject) ke slot ini.")]
        [SerializeField] private List<Component> components = new List<Component>();

        public List<Component> Components => components;

        public override IEnumerator Execute(LevelEventContext context)
        {
            int count = 0;
            foreach (Component component in components)
            {
                if (component == null) continue;

                switch (component)
                {
                    case Behaviour behaviour:
                        behaviour.enabled = Resolve(behaviour.enabled);
                        break;
                    case Collider collider:
                        collider.enabled = Resolve(collider.enabled);
                        break;
                    case Renderer renderer:
                        renderer.enabled = Resolve(renderer.enabled);
                        break;
                    default:
                        context.Warn(this, $"Komponen {component.GetType().Name} pada '{component.name}' tidak bisa di-enable/disable.");
                        continue;
                }

                count++;
            }

            if (count == 0)
                context.Warn(this, "Tidak ada komponen yang diubah.");

            yield break;
        }

        private bool Resolve(bool current)
        {
            return mode == LevelEventToggleMode.Toggle ? !current : mode == LevelEventToggleMode.Activate;
        }

        public override void Validate(List<string> warnings)
        {
            if (!components.Exists(component => component != null)) warnings.Add("Daftar komponen kosong.");
            if (components.Exists(component => component is Transform)) warnings.Add("Transform tidak bisa di-enable/disable. Seret header komponen yang dimaksud.");
        }

        public override string GetSummary()
        {
            string verb = mode == LevelEventToggleMode.Activate ? "Enable" : mode == LevelEventToggleMode.Deactivate ? "Disable" : "Toggle";
            return $"{verb} {components.FindAll(component => component != null).Count} komponen";
        }
    }

    public enum LevelEventMoveMode
    {
        ToTransform,
        ByOffset
    }

    /// <summary>Menggerakkan/memutar objek secara halus, mis. gerbang terangkat atau pintu berputar, tanpa animasi.</summary>
    [Serializable]
    [LevelEventActionMenu("Object/Move Transform")]
    public class MoveTransformAction : LevelEventAction
    {
        [Tooltip("Objek yang digerakkan.")]
        [SerializeField] private LevelEventTarget target = new LevelEventTarget(LevelEventTargetSource.Explicit);
        [Tooltip("ToTransform: pindah ke posisi & rotasi Destination. ByOffset: geser/putar relatif dari posisi sekarang.")]
        [SerializeField] private LevelEventMoveMode mode = LevelEventMoveMode.ByOffset;
        [Tooltip("Transform tujuan untuk mode ToTransform.")]
        [SerializeField] private Transform destination;
        [Tooltip("Geser posisi (meter) untuk mode ByOffset.")]
        [SerializeField] private Vector3 positionOffset = new Vector3(0f, 4f, 0f);
        [Tooltip("Putar (derajat) untuk mode ByOffset, mis. (0, 90, 0) untuk pintu.")]
        [SerializeField] private Vector3 rotationOffset;
        [Tooltip("Offset mengikuti orientasi objek (local) atau sumbu dunia (world).")]
        [SerializeField] private bool localSpace;
        [Tooltip("Durasi gerakan (detik).")]
        [SerializeField, Min(0f)] private float duration = 2f;
        [Tooltip("Kurva percepatan gerakan (0 → 1).")]
        [SerializeField] private AnimationCurve easing = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        public LevelEventTarget Target => target;

        public Vector3 PositionOffset
        {
            get => positionOffset;
            set => positionOffset = value;
        }

        public float Duration
        {
            get => duration;
            set => duration = Mathf.Max(0f, value);
        }

        public override IEnumerator Execute(LevelEventContext context)
        {
            Transform moving = target.ResolveTransform(context);
            if (moving == null)
            {
                context.Warn(this, $"Target '{target.Describe()}' tidak ditemukan. Dilewati.");
                yield break;
            }

            if (mode == LevelEventMoveMode.ToTransform && destination == null)
            {
                context.Warn(this, "Destination belum diisi. Dilewati.");
                yield break;
            }

            Vector3 startPosition = moving.position;
            Quaternion startRotation = moving.rotation;
            Vector3 endPosition;
            Quaternion endRotation;

            if (mode == LevelEventMoveMode.ToTransform)
            {
                endPosition = destination.position;
                endRotation = destination.rotation;
            }
            else
            {
                endPosition = startPosition + (localSpace ? startRotation * positionOffset : positionOffset);
                endRotation = localSpace ? startRotation * Quaternion.Euler(rotationOffset) : Quaternion.Euler(rotationOffset) * startRotation;
            }

            float elapsed = 0f;
            while (elapsed < duration && moving != null)
            {
                elapsed += context.DeltaTime;
                float t = easing != null && easing.length > 0 ? easing.Evaluate(Mathf.Clamp01(elapsed / duration)) : Mathf.Clamp01(elapsed / duration);
                moving.SetPositionAndRotation(Vector3.LerpUnclamped(startPosition, endPosition, t), Quaternion.SlerpUnclamped(startRotation, endRotation, t));
                yield return null;
            }

            if (moving != null)
                moving.SetPositionAndRotation(endPosition, endRotation);
        }

        public override void Validate(List<string> warnings)
        {
            if (target.IsNone || target.IsMisconfigured) warnings.Add("Target belum diisi.");
            if (mode == LevelEventMoveMode.ToTransform && destination == null) warnings.Add("Destination belum diisi.");
        }

        public override string GetSummary()
        {
            string where = mode == LevelEventMoveMode.ToTransform ? $"→ {NameOf(destination)}" : $"+{positionOffset}";
            return $"{target.Describe()} {where} ({duration:0.#}s)";
        }

        public override void DrawGizmos(Transform owner)
        {
            GameObject explicitObject = target.Source == LevelEventTargetSource.Explicit ? target.ExplicitObject : null;
            if (explicitObject == null) return;

            Color color = new Color(0.7f, 1f, 0.5f);
            DrawGizmoLine(owner, explicitObject.transform, color);
            Vector3 from = explicitObject.transform.position;
            Vector3 to = mode == LevelEventMoveMode.ToTransform && destination != null
                ? destination.position
                : from + (localSpace ? explicitObject.transform.rotation * positionOffset : positionOffset);
            Gizmos.color = color;
            Gizmos.DrawLine(from, to);
            Gizmos.DrawWireCube(to, Vector3.one * 0.4f);
        }
    }
}
