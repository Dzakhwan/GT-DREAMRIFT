using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Dreamrift.LevelEvents
{
    /// <summary>
    /// Memanggil public method komponen lain lewat UnityEvent. Cara tercepat menambah aksi gameplay baru
    /// (quest, UI, fog, dsb.) tanpa menulis action baru.
    /// </summary>
    [Serializable]
    [LevelEventActionMenu("Custom/Unity Event")]
    public class UnityEventAction : LevelEventAction
    {
        [Tooltip("Method yang dipanggil (tanpa parameter atau dengan nilai statis).")]
        [SerializeField] private UnityEvent onInvoke = new UnityEvent();

        [Tooltip("Objek dari context yang dikirim ke 'On Invoke With Target' (mis. LastSpawned atau Player).")]
        [SerializeField] private LevelEventTarget dynamicTarget = new LevelEventTarget();
        [Tooltip("Method yang menerima GameObject dari Dynamic Target (pilih fungsi di bagian 'Dynamic GameObject').")]
        [SerializeField] private UnityEvent<GameObject> onInvokeWithTarget = new UnityEvent<GameObject>();

        public UnityEvent OnInvoke => onInvoke;
        public UnityEvent<GameObject> OnInvokeWithTarget => onInvokeWithTarget;

        public override IEnumerator Execute(LevelEventContext context)
        {
            onInvoke.Invoke();

            if (!dynamicTarget.IsNone)
            {
                GameObject target = dynamicTarget.Resolve(context);
                if (target == null)
                    context.Warn(this, $"Dynamic Target '{dynamicTarget.Describe()}' tidak ditemukan; dikirim null.");
                onInvokeWithTarget.Invoke(target);
            }

            yield break;
        }

        public override void Validate(List<string> warnings)
        {
            if (onInvoke.GetPersistentEventCount() == 0 && onInvokeWithTarget.GetPersistentEventCount() == 0)
                warnings.Add("Belum ada method yang dipanggil.");
            if (dynamicTarget.IsMisconfigured)
                warnings.Add("Dynamic Target belum lengkap.");
        }

        public override string GetSummary()
        {
            int count = onInvoke.GetPersistentEventCount() + onInvokeWithTarget.GetPersistentEventCount();
            return $"{count} listener";
        }
    }
}
