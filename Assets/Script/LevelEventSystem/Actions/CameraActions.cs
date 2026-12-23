using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    public enum LevelEventBlendStyle
    {
        Cut,
        EaseInOut,
        EaseIn,
        EaseOut,
        HardIn,
        HardOut,
        Linear
    }

    /// <summary>
    /// Blend per-transisi lewat CinemachineCore.GetBlendOverride (Cinemachine 3.x), sehingga DefaultBlend
    /// pada CinemachineBrain tidak pernah diubah.
    /// </summary>
    internal static class LevelEventCameraBlends
    {
        private static readonly Dictionary<ICinemachineCamera, CinemachineBlendDefinition> Incoming = new Dictionary<ICinemachineCamera, CinemachineBlendDefinition>();
        private static readonly Dictionary<ICinemachineCamera, CinemachineBlendDefinition> Outgoing = new Dictionary<ICinemachineCamera, CinemachineBlendDefinition>();
        private static CinemachineCore.GetBlendOverrideDelegate previousOverride;
        private static bool installed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Incoming.Clear();
            Outgoing.Clear();
            if (installed && CinemachineCore.GetBlendOverride == BlendOverride)
                CinemachineCore.GetBlendOverride = previousOverride;
            previousOverride = null;
            installed = false;
        }

        public static CinemachineBlendDefinition Create(LevelEventBlendStyle style, float duration)
        {
            if (style == LevelEventBlendStyle.Cut || duration <= 0f)
                return new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);

            CinemachineBlendDefinition.Styles cmStyle = style switch
            {
                LevelEventBlendStyle.EaseIn => CinemachineBlendDefinition.Styles.EaseIn,
                LevelEventBlendStyle.EaseOut => CinemachineBlendDefinition.Styles.EaseOut,
                LevelEventBlendStyle.HardIn => CinemachineBlendDefinition.Styles.HardIn,
                LevelEventBlendStyle.HardOut => CinemachineBlendDefinition.Styles.HardOut,
                LevelEventBlendStyle.Linear => CinemachineBlendDefinition.Styles.Linear,
                _ => CinemachineBlendDefinition.Styles.EaseInOut
            };
            return new CinemachineBlendDefinition(cmStyle, duration);
        }

        public static void SetIncoming(ICinemachineCamera camera, CinemachineBlendDefinition blend)
        {
            Install();
            Incoming[camera] = blend;
        }

        public static void SetOutgoing(ICinemachineCamera camera, CinemachineBlendDefinition blend)
        {
            Install();
            Incoming.Remove(camera);
            Outgoing[camera] = blend;
        }

        public static void Clear(ICinemachineCamera camera)
        {
            Incoming.Remove(camera);
            Outgoing.Remove(camera);
        }

        private static void Install()
        {
            if (installed) return;
            previousOverride = CinemachineCore.GetBlendOverride;
            CinemachineCore.GetBlendOverride = BlendOverride;
            installed = true;
        }

        private static CinemachineBlendDefinition BlendOverride(ICinemachineCamera fromCamera, ICinemachineCamera toCamera, CinemachineBlendDefinition defaultBlend, UnityEngine.Object owner)
        {
            CinemachineBlendDefinition blend = previousOverride != null ? previousOverride(fromCamera, toCamera, defaultBlend, owner) : defaultBlend;
            if (toCamera != null && Incoming.TryGetValue(toCamera, out CinemachineBlendDefinition incoming)) return incoming;
            if (fromCamera != null && Outgoing.TryGetValue(fromCamera, out CinemachineBlendDefinition outgoing)) return outgoing;
            return blend;
        }
    }

    /// <summary>
    /// Kamera fokus yang sedang aktif dalam satu eksekusi sequence, beserta state untuk dikembalikan.
    /// </summary>
    internal sealed class LevelEventCameraSession
    {
        public const string CleanupKey = "LevelEvent.Camera";
        public const int HiddenPriority = -1000;

        internal sealed class Shot
        {
            public CinemachineCamera Camera;
            public bool Temporary;
            public bool WasActive;
            public int OriginalPriority;
            public bool OverrodeLookAt;
            public bool OriginalCustomLookAt;
            public Transform OriginalLookAt;
        }

        private readonly List<Shot> shots = new List<Shot>();

        public CinemachineBrain Brain { get; private set; }
        public CinemachineBlendDefinition DefaultReturnBlend { get; set; } = LevelEventCameraBlends.Create(LevelEventBlendStyle.EaseInOut, 1f);
        public int ActiveShotCount => shots.Count;

        public static CinemachineBrain FindBrain()
        {
            for (int i = 0; i < CinemachineBrain.ActiveBrainCount; i++)
            {
                CinemachineBrain brain = CinemachineBrain.GetActiveBrain(i);
                if (brain != null && brain.isActiveAndEnabled) return brain;
            }

            return null;
        }

        public void Begin(CinemachineBrain brain, Shot shot, CinemachineBlendDefinition enterBlend, int priority)
        {
            Brain = brain;
            shots.Add(shot);

            LevelEventCameraBlends.SetIncoming(shot.Camera, enterBlend);
            shot.Camera.Priority = priority;
            if (!shot.Camera.gameObject.activeSelf) shot.Camera.gameObject.SetActive(true);
            shot.Camera.enabled = true;
            shot.Camera.Prioritize();
        }

        public void ReleaseAll(CinemachineBlendDefinition returnBlend, MonoBehaviour runner)
        {
            for (int i = shots.Count - 1; i >= 0; i--)
                Release(shots[i], returnBlend, runner);
        }

        public void Release(Shot shot, CinemachineBlendDefinition returnBlend, MonoBehaviour runner)
        {
            if (!shots.Remove(shot) || shot.Camera == null) return;

            LevelEventCameraBlends.SetOutgoing(shot.Camera, returnBlend);
            shot.Camera.Priority = shot.Temporary || !shot.WasActive ? HiddenPriority : shot.OriginalPriority;

            if (runner != null && runner.isActiveAndEnabled && returnBlend.Time > 0f)
                runner.StartCoroutine(FinalizeAfterBlend(shot, returnBlend.Time));
            else
                Finalize(shot);
        }

        private IEnumerator FinalizeAfterBlend(Shot shot, float blendTime)
        {
            float timeout = Time.realtimeSinceStartup + blendTime + 1f;
            yield return null;
            yield return null;
            while (Brain != null && Brain.IsBlending && Time.realtimeSinceStartup < timeout)
                yield return null;

            Finalize(shot);
        }

        private static void Finalize(Shot shot)
        {
            CinemachineCamera camera = shot.Camera;
            if (camera == null) return;

            LevelEventCameraBlends.Clear(camera);

            if (shot.Temporary)
            {
                UnityEngine.Object.Destroy(camera.gameObject);
                return;
            }

            if (shot.OverrodeLookAt)
            {
                camera.Target.CustomLookAtTarget = shot.OriginalCustomLookAt;
                camera.Target.LookAtTarget = shot.OriginalLookAt;
            }

            camera.Priority = shot.OriginalPriority;
            if (!shot.WasActive) camera.gameObject.SetActive(false);
        }

        public static IEnumerator WaitForBlend(CinemachineBrain brain, float blendTime)
        {
            if (brain == null) yield break;

            float timeout = Time.realtimeSinceStartup + blendTime + 1f;
            yield return null;
            yield return null;
            while (brain != null && brain.IsBlending && Time.realtimeSinceStartup < timeout)
                yield return null;
        }
    }

    [Serializable]
    [LevelEventActionMenu("Camera/Focus")]
    public class CameraFocusAction : LevelEventAction
    {
        [Tooltip("Kamera sinematik (CinemachineCamera) yang sudah ditaruh di scene. Kosongkan untuk membuat kamera sementara secara otomatis.")]
        [SerializeField] private CinemachineCamera cinematicCamera;
        [Tooltip("Objek yang disorot. Kamera otomatis akan melihat ke objek ini.")]
        [SerializeField] private LevelEventTarget focusTarget = new LevelEventTarget(LevelEventTargetSource.Explicit);
        [Tooltip("Untuk Cinematic Camera: ganti LookAt target kamera tersebut dengan Focus Target selama fokus.")]
        [SerializeField] private bool overrideCameraLookAt;

        [Header("Kamera Otomatis")]
        [Tooltip("Posisi kamera otomatis. Kosongkan untuk memakai posisi Focus Target + Camera Offset.")]
        [SerializeField] private Transform cameraPoint;
        [Tooltip("Offset posisi kamera otomatis dari Focus Target (world space) jika Camera Point kosong.")]
        [SerializeField] private Vector3 cameraOffset = new Vector3(0f, 6f, -8f);
        [Tooltip("Field of View kamera otomatis. Clip plane disalin dari kamera gameplay.")]
        [SerializeField, Range(10f, 90f)] private float fieldOfView = 40f;

        [Header("Transisi")]
        [SerializeField] private LevelEventBlendStyle blendStyle = LevelEventBlendStyle.EaseInOut;
        [Tooltip("Durasi transisi menuju kamera fokus (detik).")]
        [SerializeField, Min(0f)] private float blendDuration = 1f;
        [Tooltip("Priority kamera fokus. Harus lebih tinggi dari kamera gameplay (PlayerFollowCamera = 10).")]
        [SerializeField] private int priority = 100;
        [Tooltip("Tunggu transisi kamera selesai sebelum lanjut ke langkah berikutnya.")]
        [SerializeField] private bool waitForBlend = true;

        [Header("Fokus Sementara")]
        [Tooltip("Lama kamera menyorot (detik) setelah transisi selesai.")]
        [SerializeField, Min(0f)] private float holdDuration;
        [Tooltip("Kembali ke kamera gameplay setelah Hold Duration (tanpa perlu langkah Camera/Return).")]
        [SerializeField] private bool returnAfterHold;
        [Tooltip("Durasi transisi kembali ke kamera gameplay (dipakai juga jika sequence berakhir tanpa Camera/Return).")]
        [SerializeField, Min(0f)] private float returnBlendDuration = 1f;

        public CinemachineCamera CinematicCamera
        {
            get => cinematicCamera;
            set => cinematicCamera = value;
        }

        public LevelEventTarget FocusTarget => focusTarget;

        public Transform CameraPoint
        {
            get => cameraPoint;
            set => cameraPoint = value;
        }

        public float BlendDuration
        {
            get => blendDuration;
            set => blendDuration = Mathf.Max(0f, value);
        }

        public float HoldDuration
        {
            get => holdDuration;
            set => holdDuration = Mathf.Max(0f, value);
        }

        public bool ReturnAfterHold
        {
            get => returnAfterHold;
            set => returnAfterHold = value;
        }

        public float ReturnBlendDuration
        {
            get => returnBlendDuration;
            set => returnBlendDuration = Mathf.Max(0f, value);
        }

        public override IEnumerator Execute(LevelEventContext context)
        {
            CinemachineBrain brain = LevelEventCameraSession.FindBrain();
            if (brain == null)
            {
                context.Warn(this, "Tidak ada CinemachineBrain aktif di scene. Fokus kamera dilewati.");
                yield break;
            }

            if (context.UseUnscaledTime && !brain.IgnoreTimeScale)
                context.Warn(this, "Sequence memakai Unscaled Time tetapi CinemachineBrain tidak Ignore Time Scale; transisi kamera berhenti saat game di-pause.");

            Transform target = focusTarget.ResolveTransform(context);
            LevelEventCameraSession.Shot shot = cinematicCamera != null
                ? PrepareCinematicCamera(target)
                : CreateTemporaryCamera(brain, target, context);
            if (shot == null) yield break;

            var session = context.GetOrCreateData<LevelEventCameraSession>(LevelEventCameraSession.CleanupKey);
            CinemachineBlendDefinition returnBlend = LevelEventCameraBlends.Create(blendStyle, returnBlendDuration);
            session.DefaultReturnBlend = returnBlend;
            session.Begin(brain, shot, LevelEventCameraBlends.Create(blendStyle, blendDuration), priority);

            if (!context.HasCleanup(LevelEventCameraSession.CleanupKey))
            {
                MonoBehaviour runner = context.Sequence;
                context.AddCleanup(LevelEventCameraSession.CleanupKey, () => session.ReleaseAll(session.DefaultReturnBlend, runner));
            }

            if (waitForBlend || holdDuration > 0f || returnAfterHold)
            {
                yield return LevelEventCameraSession.WaitForBlend(brain, blendDuration);

                if ((brain.ActiveVirtualCamera as UnityEngine.Object) != shot.Camera)
                    context.Warn(this, $"Kamera aktif adalah '{brain.ActiveVirtualCamera?.Name}', bukan kamera fokus. Ada kamera lain dengan priority lebih tinggi?");
            }

            if (holdDuration > 0f)
                yield return context.Wait(holdDuration);

            if (returnAfterHold)
            {
                // Kembali penuh ke kamera gameplay: lepaskan semua shot fokus sebelumnya di session ini
                // agar kamera tidak tersangkut di shot sebelumnya (mis. EV2_Penghadang step 4 -> step 6).
                session.ReleaseAll(returnBlend, context.Sequence);
                if (waitForBlend)
                    yield return LevelEventCameraSession.WaitForBlend(brain, returnBlendDuration);
            }
        }

        private LevelEventCameraSession.Shot PrepareCinematicCamera(Transform target)
        {
            var shot = new LevelEventCameraSession.Shot
            {
                Camera = cinematicCamera,
                WasActive = cinematicCamera.gameObject.activeSelf && cinematicCamera.enabled,
                OriginalPriority = cinematicCamera.Priority.Value
            };

            if (overrideCameraLookAt && target != null)
            {
                shot.OverrodeLookAt = true;
                shot.OriginalCustomLookAt = cinematicCamera.Target.CustomLookAtTarget;
                shot.OriginalLookAt = cinematicCamera.Target.LookAtTarget;
                cinematicCamera.Target.CustomLookAtTarget = true;
                cinematicCamera.Target.LookAtTarget = target;
            }

            return shot;
        }

        private LevelEventCameraSession.Shot CreateTemporaryCamera(CinemachineBrain brain, Transform target, LevelEventContext context)
        {
            if (target == null && cameraPoint == null)
            {
                context.Warn(this, "Isi Cinematic Camera, atau Focus Target / Camera Point untuk kamera otomatis. Dilewati.");
                return null;
            }

            Vector3 position = cameraPoint != null ? cameraPoint.position : target.position + cameraOffset;
            Quaternion rotation = cameraPoint != null ? cameraPoint.rotation : Quaternion.identity;
            if (target != null && (target.position - position).sqrMagnitude > 0.0001f)
                rotation = Quaternion.LookRotation(target.position - position);

            var cameraObject = new GameObject($"LevelEvent_FocusCamera ({context.Sequence?.name})");
            cameraObject.transform.SetPositionAndRotation(position, rotation);

            var camera = cameraObject.AddComponent<CinemachineCamera>();
            LensSettings lens = brain.ActiveVirtualCamera is CinemachineCamera live ? live.Lens : camera.Lens;
            lens.FieldOfView = fieldOfView;
            camera.Lens = lens;

            if (target != null)
            {
                camera.Target.TrackingTarget = target;
                cameraObject.AddComponent<CinemachineHardLookAt>();
            }

            return new LevelEventCameraSession.Shot
            {
                Camera = camera,
                Temporary = true,
                WasActive = true,
                OriginalPriority = LevelEventCameraSession.HiddenPriority
            };
        }

        public override void Validate(List<string> warnings)
        {
            if (cinematicCamera == null && cameraPoint == null && focusTarget.IsNone)
                warnings.Add("Isi Cinematic Camera, atau Focus Target / Camera Point untuk kamera otomatis.");
            if (cinematicCamera == null && focusTarget.IsMisconfigured)
                warnings.Add("Focus Target belum diisi.");
            if (priority <= 10)
                warnings.Add("Priority ≤ 10: kamera gameplay (priority 10) mungkin tetap aktif.");
        }

        public override string GetSummary()
        {
            string camera = cinematicCamera != null ? cinematicCamera.name : $"auto → {focusTarget.Describe()}";
            string temp = returnAfterHold ? $", tahan {holdDuration:0.#}s lalu kembali" : string.Empty;
            return $"{camera} ({blendDuration:0.#}s{temp})";
        }

        public override void DrawGizmos(Transform owner)
        {
            Color color = new Color(1f, 0.85f, 0.2f);
            if (cinematicCamera != null) DrawGizmoLine(owner, cinematicCamera.transform, color);
            if (cameraPoint != null) DrawGizmoLine(owner, cameraPoint, color);

            Transform target = focusTarget.Source == LevelEventTargetSource.Explicit && focusTarget.ExplicitObject != null
                ? focusTarget.ExplicitObject.transform
                : null;
            if (target != null && cameraPoint != null)
            {
                Gizmos.color = color;
                Gizmos.DrawLine(cameraPoint.position, target.position);
            }
        }
    }

    [Serializable]
    [LevelEventActionMenu("Camera/Return")]
    public class CameraReturnAction : LevelEventAction
    {
        [SerializeField] private LevelEventBlendStyle blendStyle = LevelEventBlendStyle.EaseInOut;
        [Tooltip("Durasi transisi kembali ke kamera gameplay (detik).")]
        [SerializeField, Min(0f)] private float blendDuration = 1f;
        [Tooltip("Tunggu transisi selesai sebelum lanjut ke langkah berikutnya.")]
        [SerializeField] private bool waitForBlend = true;

        public float BlendDuration
        {
            get => blendDuration;
            set => blendDuration = Mathf.Max(0f, value);
        }

        public override IEnumerator Execute(LevelEventContext context)
        {
            if (!context.TryGetData(LevelEventCameraSession.CleanupKey, out LevelEventCameraSession session) || session.ActiveShotCount == 0)
            {
                context.Log(this, "Tidak ada fokus kamera aktif dari sequence ini.");
                yield break;
            }

            session.DefaultReturnBlend = LevelEventCameraBlends.Create(blendStyle, blendDuration);
            context.RunCleanups(LevelEventCameraSession.CleanupKey);

            if (waitForBlend)
                yield return LevelEventCameraSession.WaitForBlend(session.Brain, blendDuration);
        }

        public override string GetSummary() => $"{blendStyle} {blendDuration:0.#}s";
    }
}
