using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Dreamrift.LevelEvents
{
    public enum LevelEventState
    {
        Idle,
        Running,
        Completed,
        Cancelled,
        Failed
    }

    public enum LevelEventErrorPolicy
    {
        SkipAndContinue,
        StopSequence
    }

    /// <summary>
    /// Menjalankan daftar LevelEventAction secara berurutan. Bisa dipicu oleh LevelEventTrigger,
    /// UnityEvent lain (Play()), atau script (TryPlay()).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Dreamrift/Level Events/Level Event Sequence")]
    public class LevelEventSequence : MonoBehaviour
    {
        private sealed class ActionInvocation
        {
            public readonly LevelEventAction Action;
            public readonly IEnumerator Routine;

            public ActionInvocation(LevelEventAction action, IEnumerator routine)
            {
                Action = action;
                Routine = routine;
            }
        }

        private struct Frame
        {
            public IEnumerator Routine;
            public LevelEventAction Action;
        }

        [SerializeReference] private List<LevelEventAction> actions = new List<LevelEventAction>();

        [Header("Pengaturan")]
        [Tooltip("Pakai waktu unscaled agar jeda tetap berjalan saat Time.timeScale = 0 (mis. saat game di-pause).")]
        [SerializeField] private bool useUnscaledTime;
        [Tooltip("SkipAndContinue: langkah yang error dilewati. StopSequence: sequence langsung dihentikan.")]
        [SerializeField] private LevelEventErrorPolicy onActionError = LevelEventErrorPolicy.SkipAndContinue;
        [Tooltip("Jika aktif, Play() saat sequence masih berjalan akan membatalkan lalu memulai ulang. Jika mati, permintaan diabaikan.")]
        [SerializeField] private bool restartIfRunning;
        [Tooltip("Referensi Player saat sequence dijalankan tanpa trigger. Jika kosong, dicari sekali lewat tag 'Player'.")]
        [SerializeField] private Transform playerOverride;

        [Header("Events")]
        [SerializeField] private UnityEvent onStarted = new UnityEvent();
        [SerializeField] private UnityEvent onCompleted = new UnityEvent();
        [Tooltip("Dipanggil saat sequence dibatalkan atau gagal.")]
        [SerializeField] private UnityEvent onCancelled = new UnityEvent();

        [Header("Debug")]
        [Tooltip("Tulis log setiap langkah dijalankan.")]
        [SerializeField] private bool verboseLogs = true;

        private const string PlayerTag = "Player";

        private readonly List<Coroutine> parallelRoutines = new List<Coroutine>();
        private LevelEventState state = LevelEventState.Idle;
        private LevelEventContext currentContext;
        private Coroutine mainRoutine;
        private Transform cachedPlayer;
        private int runId;
        private int currentActionIndex = -1;
        private int parallelRunning;
        private bool abortRequested;
        private float startTime;

        public event Action<LevelEventSequence> Started;
        public event Action<LevelEventSequence, LevelEventState> Finished;

        public IReadOnlyList<LevelEventAction> Actions => actions;
        public LevelEventState State => state;
        public bool IsRunning => state == LevelEventState.Running;
        public int CurrentActionIndex => currentActionIndex;
        public LevelEventContext CurrentContext => currentContext;
        public bool UseUnscaledTime => useUnscaledTime;

        public float ElapsedTime
        {
            get
            {
                if (!IsRunning) return 0f;
                return (useUnscaledTime ? Time.unscaledTime : Time.time) - startTime;
            }
        }

        public LevelEventAction CurrentAction =>
            currentActionIndex >= 0 && currentActionIndex < actions.Count ? actions[currentActionIndex] : null;

        /// <summary>Jalankan sequence tanpa trigger (untuk UnityEvent / tombol / script lain).</summary>
        public void Play()
        {
            TryPlay(null);
        }

        /// <summary>Jalankan sequence dengan context tertentu. False jika ditolak (sedang berjalan/nonaktif).</summary>
        public bool TryPlay(LevelEventContext context)
        {
            if (!isActiveAndEnabled)
            {
                Debug.LogWarning($"[LevelEvent] '{name}' tidak bisa dijalankan karena GameObject/komponennya nonaktif.", this);
                return false;
            }

            if (IsRunning)
            {
                if (!restartIfRunning)
                {
                    if (verboseLogs)
                        Debug.Log($"[LevelEvent] '{name}' masih berjalan, permintaan Play diabaikan.", this);
                    return false;
                }

                Stop();
            }

            context ??= new LevelEventContext(null, null, null);
            if (context.Player == null)
                context.Player = ResolvePlayer();

            context.Sequence = this;
            context.UseUnscaledTime = useUnscaledTime;

            currentContext = context;
            state = LevelEventState.Running;
            currentActionIndex = -1;
            parallelRunning = 0;
            abortRequested = false;
            startTime = context.Time;
            runId++;

            if (verboseLogs)
                Debug.Log($"[LevelEvent] '{name}' mulai ({CountEnabledActions()} langkah aktif).", this);

            onStarted.Invoke();
            Started?.Invoke(this);

            int thisRun = runId;
            Coroutine routine = StartCoroutine(Drive(RunSteps(context, thisRun), thisRun, true));
            if (runId == thisRun && IsRunning)
                mainRoutine = routine;

            return true;
        }

        /// <summary>Batalkan sequence yang sedang berjalan. Cleanup (kamera, kunci Player, dsb.) tetap dijalankan.</summary>
        public void Stop()
        {
            if (IsRunning)
                Finish(LevelEventState.Cancelled);
        }

        private void OnDisable()
        {
            if (IsRunning)
                Finish(LevelEventState.Cancelled);
        }

        private IEnumerator RunSteps(LevelEventContext context, int thisRun)
        {
            for (int i = 0; i < actions.Count; i++)
            {
                LevelEventAction action = actions[i];
                if (action == null)
                {
                    Debug.LogWarning($"[LevelEvent] '{name}' langkah {i + 1} kosong atau tipenya hilang (kelas di-rename/dihapus?). Dilewati.", this);
                    continue;
                }

                if (!action.Enabled) continue;

                currentActionIndex = i;

                if (action.DelayBefore > 0f)
                    yield return context.Wait(action.DelayBefore);

                if (verboseLogs)
                {
                    string summary = SafeSummary(action);
                    Debug.Log($"[LevelEvent] '{name}' langkah {i + 1}/{actions.Count}: {action.DisplayName}{(string.IsNullOrEmpty(summary) ? string.Empty : " → " + summary)}", this);
                }

                if (action.WaitForCompletion)
                {
                    yield return new ActionInvocation(action, action.Execute(context));
                }
                else
                {
                    parallelRunning++;
                    parallelRoutines.Add(StartCoroutine(Drive(RunParallel(action, context), thisRun, false)));
                }

                if (abortRequested) yield break;
            }

            currentActionIndex = actions.Count;
            while (parallelRunning > 0 && !abortRequested)
                yield return null;
        }

        private IEnumerator RunParallel(LevelEventAction action, LevelEventContext context)
        {
            yield return new ActionInvocation(action, action.Execute(context));
            parallelRunning--;
        }

        // Menjalankan routine beserta IEnumerator bersarang dalam satu coroutine sehingga error di satu action
        // bisa ditangkap tanpa menghentikan sequence, dan Stop() menghentikan semuanya sekaligus.
        private IEnumerator Drive(IEnumerator root, int thisRun, bool isMain)
        {
            var stack = new List<Frame> { new Frame { Routine = root } };

            while (stack.Count > 0)
            {
                if (thisRun != runId || !IsRunning) yield break;
                if (abortRequested)
                {
                    Finish(LevelEventState.Failed);
                    yield break;
                }

                Frame top = stack[stack.Count - 1];
                bool moved;
                object current = null;

                try
                {
                    moved = top.Routine.MoveNext();
                    if (moved) current = top.Routine.Current;
                }
                catch (Exception exception)
                {
                    int owner = stack.FindLastIndex(frame => frame.Action != null);
                    if (owner < 0)
                    {
                        Debug.LogException(exception, this);
                        Finish(LevelEventState.Failed);
                        yield break;
                    }

                    LevelEventAction failed = stack[owner].Action;
                    stack.RemoveRange(owner, stack.Count - owner);
                    HandleActionError(failed, exception);
                    continue;
                }

                if (thisRun != runId || !IsRunning) yield break;

                if (!moved)
                {
                    stack.RemoveAt(stack.Count - 1);
                    continue;
                }

                if (current is ActionInvocation invocation)
                {
                    if (invocation.Routine != null)
                        stack.Add(new Frame { Routine = invocation.Routine, Action = invocation.Action });
                    continue;
                }

                if (current is IEnumerator nested)
                {
                    stack.Add(new Frame { Routine = nested });
                    continue;
                }

                yield return current;
            }

            if (isMain && thisRun == runId && IsRunning)
                Finish(abortRequested ? LevelEventState.Failed : LevelEventState.Completed);
        }

        private void HandleActionError(LevelEventAction action, Exception exception)
        {
            Debug.LogError($"[LevelEvent] '{name}' langkah {IndexOf(action) + 1} ({action.DisplayName}) error: {exception.Message}", this);
            Debug.LogException(exception, this);

            if (onActionError == LevelEventErrorPolicy.StopSequence)
                abortRequested = true;
        }

        private void Finish(LevelEventState endState)
        {
            if (!IsRunning) return;

            state = endState;
            runId++;

            if (mainRoutine != null) StopCoroutine(mainRoutine);
            foreach (Coroutine routine in parallelRoutines)
            {
                if (routine != null) StopCoroutine(routine);
            }

            mainRoutine = null;
            parallelRoutines.Clear();
            parallelRunning = 0;
            currentActionIndex = -1;

            currentContext?.RunAllCleanups();

            if (verboseLogs || endState != LevelEventState.Completed)
            {
                string message = $"[LevelEvent] '{name}' {DescribeEnd(endState)} setelah {(currentContext != null ? currentContext.Time - startTime : 0f):0.00} detik.";
                if (endState == LevelEventState.Failed)
                    Debug.LogWarning(message, this);
                else
                    Debug.Log(message, this);
            }

            if (endState == LevelEventState.Completed)
                onCompleted.Invoke();
            else
                onCancelled.Invoke();

            Finished?.Invoke(this, endState);
        }

        internal void LogInfo(LevelEventAction action, string message)
        {
            if (verboseLogs)
                Debug.Log($"[LevelEvent] '{name}' langkah {IndexOf(action) + 1} ({action?.DisplayName}): {message}", this);
        }

        internal void LogWarning(LevelEventAction action, string message)
        {
            Debug.LogWarning($"[LevelEvent] '{name}' langkah {IndexOf(action) + 1} ({action?.DisplayName}): {message}", this);
        }

        public int IndexOf(LevelEventAction action)
        {
            return action == null ? -1 : actions.IndexOf(action);
        }

        /// <summary>Tambah action lewat script (mis. untuk template editor).</summary>
        public void AddAction(LevelEventAction action)
        {
            if (action != null) actions.Add(action);
        }

        private Transform ResolvePlayer()
        {
            if (playerOverride != null) return playerOverride;
            if (cachedPlayer != null) return cachedPlayer;

            GameObject found = GameObject.FindGameObjectWithTag(PlayerTag);
            cachedPlayer = found != null ? found.transform : null;
            return cachedPlayer;
        }

        private int CountEnabledActions()
        {
            int count = 0;
            foreach (LevelEventAction action in actions)
            {
                if (action != null && action.Enabled) count++;
            }

            return count;
        }

        private static string SafeSummary(LevelEventAction action)
        {
            try
            {
                return action.GetSummary();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string DescribeEnd(LevelEventState endState)
        {
            switch (endState)
            {
                case LevelEventState.Completed: return "selesai";
                case LevelEventState.Cancelled: return "dibatalkan";
                case LevelEventState.Failed: return "gagal";
                default: return endState.ToString();
            }
        }

        private void OnDrawGizmosSelected()
        {
            foreach (LevelEventAction action in actions)
            {
                if (action == null || !action.Enabled) continue;
                try
                {
                    action.DrawGizmos(transform);
                }
                catch
                {
                    // Gizmo tidak boleh mengganggu Scene View.
                }
            }
        }
    }
}
