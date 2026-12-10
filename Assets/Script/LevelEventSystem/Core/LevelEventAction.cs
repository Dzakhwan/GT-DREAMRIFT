using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    /// <summary>
    /// Path menu untuk tombol "Add Action" di Inspector, mis. "Camera/Focus".
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class LevelEventActionMenuAttribute : Attribute
    {
        public string Path { get; }

        public LevelEventActionMenuAttribute(string path)
        {
            Path = path;
        }
    }

    /// <summary>
    /// Base untuk semua langkah dalam LevelEventSequence.
    /// Action baru: buat kelas [Serializable] turunan ini + [LevelEventActionMenu], lalu override Execute.
    /// </summary>
    [Serializable]
    public abstract class LevelEventAction
    {
        [Tooltip("Matikan untuk melewati langkah ini tanpa menghapusnya.")]
        [SerializeField] private bool enabled = true;
        [Tooltip("Catatan untuk designer. Tampil di judul langkah.")]
        [SerializeField] private string note;
        [Tooltip("Jeda (detik) sebelum langkah ini dijalankan.")]
        [SerializeField, Min(0f)] private float delayBefore;
        [Tooltip("Aktif: sequence menunggu langkah ini selesai. Mati: langkah berikutnya langsung jalan bersamaan (paralel).")]
        [SerializeField] private bool waitForCompletion = true;

        public bool Enabled
        {
            get => enabled;
            set => enabled = value;
        }

        public string Note
        {
            get => note;
            set => note = value;
        }

        public float DelayBefore
        {
            get => delayBefore;
            set => delayBefore = Mathf.Max(0f, value);
        }

        public bool WaitForCompletion
        {
            get => waitForCompletion;
            set => waitForCompletion = value;
        }

        public string DisplayName => GetDisplayName(GetType());

        /// <summary>Jalankan langkah. Yield untuk menunggu (null, WaitForSeconds, atau context.Wait()).</summary>
        public abstract IEnumerator Execute(LevelEventContext context);

        /// <summary>Isi daftar peringatan konfigurasi (referensi kosong, dsb.) untuk ditampilkan di Inspector.</summary>
        public virtual void Validate(List<string> warnings) { }

        /// <summary>Ringkasan singkat untuk judul langkah di Inspector.</summary>
        public virtual string GetSummary() => string.Empty;

        /// <summary>Gizmo saat GameObject sequence dipilih (mis. garis ke target).</summary>
        public virtual void DrawGizmos(Transform owner) { }

        public static string GetDisplayName(Type type)
        {
            var attribute = (LevelEventActionMenuAttribute)Attribute.GetCustomAttribute(type, typeof(LevelEventActionMenuAttribute));
            return attribute != null ? attribute.Path : type.Name;
        }

        protected static string NameOf(UnityEngine.Object obj)
        {
            return obj != null ? obj.name : "(kosong)";
        }

        protected static void DrawGizmoLine(Transform owner, Transform target, Color color)
        {
            if (owner == null || target == null) return;
            Gizmos.color = color;
            Gizmos.DrawLine(owner.position, target.position);
            Gizmos.DrawWireSphere(target.position, 0.3f);
        }
    }
}
