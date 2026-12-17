using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    [Serializable]
    [LevelEventActionMenu("Flow/Wait")]
    public class WaitAction : LevelEventAction
    {
        [Tooltip("Lama menunggu (detik) sebelum lanjut ke langkah berikutnya.")]
        [SerializeField, Min(0f)] private float seconds = 1f;

        public float Seconds
        {
            get => seconds;
            set => seconds = Mathf.Max(0f, value);
        }

        public override IEnumerator Execute(LevelEventContext context)
        {
            yield return context.Wait(seconds);
        }

        public override string GetSummary() => $"{seconds:0.##} detik";
    }

    [Serializable]
    [LevelEventActionMenu("Flow/Play Sequence")]
    public class PlaySequenceAction : LevelEventAction
    {
        [Tooltip("Sequence lain yang dijalankan (mis. potongan event yang dipakai di banyak tempat).")]
        [SerializeField] private LevelEventSequence sequence;
        [Tooltip("Tunggu sequence tersebut selesai sebelum lanjut.")]
        [SerializeField] private bool waitUntilFinished = true;

        public override IEnumerator Execute(LevelEventContext context)
        {
            if (sequence == null)
            {
                context.Warn(this, "Sequence belum diisi. Dilewati.");
                yield break;
            }

            if (sequence == context.Sequence)
            {
                context.Warn(this, "Sequence tidak boleh memanggil dirinya sendiri. Dilewati.");
                yield break;
            }

            var childContext = new LevelEventContext(context.Trigger, context.Instigator, context.Player);
            if (!sequence.TryPlay(childContext))
            {
                context.Warn(this, $"'{sequence.name}' tidak bisa dijalankan (sedang berjalan atau nonaktif).");
                yield break;
            }

            while (waitUntilFinished && sequence != null && sequence.IsRunning)
                yield return null;
        }

        public override void Validate(List<string> warnings)
        {
            if (sequence == null) warnings.Add("Sequence belum diisi.");
        }

        public override string GetSummary() => NameOf(sequence);
    }
}
