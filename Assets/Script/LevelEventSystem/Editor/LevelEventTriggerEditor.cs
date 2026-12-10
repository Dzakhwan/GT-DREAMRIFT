using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Dreamrift.LevelEvents.EditorTools
{
    [CustomEditor(typeof(LevelEventTrigger))]
    public class LevelEventTriggerEditor : UnityEditor.Editor
    {
        private readonly List<string> actionWarnings = new List<string>();

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var trigger = (LevelEventTrigger)target;

            DrawValidation(trigger);
            if (Application.isPlaying) DrawRuntime(trigger);

            DrawPropertiesExcluding(serializedObject, "m_Script");
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawValidation(LevelEventTrigger trigger)
        {
            Collider[] colliders = trigger.GetComponents<Collider>();
            if (colliders.Length == 0)
            {
                EditorGUILayout.HelpBox("Belum ada Collider. Trigger hanya bisa diaktifkan manual lewat Activate().", MessageType.Warning);
                if (GUILayout.Button("Tambah Box Collider (Is Trigger)"))
                {
                    var box = Undo.AddComponent<BoxCollider>(trigger.gameObject);
                    box.isTrigger = true;
                    box.size = new Vector3(4f, 3f, 4f);
                    box.center = new Vector3(0f, 1.5f, 0f);
                }
            }
            else if (colliders.Any(col => !col.isTrigger))
            {
                EditorGUILayout.HelpBox("Ada Collider yang belum Is Trigger (akan diaktifkan otomatis saat Play, tetapi sebaiknya diperbaiki).", MessageType.Warning);
                if (GUILayout.Button("Jadikan semua Collider Is Trigger"))
                {
                    foreach (Collider col in colliders)
                    {
                        Undo.RecordObject(col, "Set Is Trigger");
                        col.isTrigger = true;
                    }
                }
            }

            string tag = trigger.PlayerTag;
            if (!string.IsNullOrEmpty(tag) && !InternalEditorUtility.tags.Contains(tag))
                EditorGUILayout.HelpBox($"Tag '{tag}' tidak ada di Tag Manager. Trigger tidak akan mendeteksi Player.", MessageType.Error);

            SerializedProperty sequenceProperty = serializedObject.FindProperty("sequence");
            var sequence = sequenceProperty.objectReferenceValue as LevelEventSequence;
            if (sequence == null)
            {
                EditorGUILayout.HelpBox("Belum ada Level Event Sequence. Trigger hanya memanggil UnityEvent 'On Activated'.", MessageType.Info);
                if (GUILayout.Button("Tambah Level Event Sequence"))
                {
                    sequence = trigger.GetComponent<LevelEventSequence>();
                    if (sequence == null)
                        sequence = Undo.AddComponent<LevelEventSequence>(trigger.gameObject);
                    sequenceProperty.objectReferenceValue = sequence;
                }

                return;
            }

            if (sequence.Actions.Count == 0)
            {
                EditorGUILayout.HelpBox("Sequence belum punya langkah. Tambahkan lewat '+' di komponen Level Event Sequence.", MessageType.Info);
                return;
            }

            int problemSteps = 0;
            foreach (LevelEventAction action in sequence.Actions)
            {
                if (action == null)
                {
                    problemSteps++;
                    continue;
                }

                if (!action.Enabled) continue;
                actionWarnings.Clear();
                action.Validate(actionWarnings);
                if (actionWarnings.Count > 0) problemSteps++;
            }

            if (problemSteps > 0)
                EditorGUILayout.HelpBox($"{problemSteps} langkah punya peringatan konfigurasi. Lihat komponen Level Event Sequence.", MessageType.Warning);
        }

        private static void DrawRuntime(LevelEventTrigger trigger)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Status Runtime", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Trigger aktif", trigger.IsTriggerEnabled ? "Ya" : "Tidak");
                EditorGUILayout.LabelField("Sudah aktif", $"{trigger.ActivationCount}x{(trigger.TriggerMode == LevelEventTriggerMode.Once && trigger.HasFired ? " (Once: selesai)" : string.Empty)}");
                EditorGUILayout.LabelField("Player di dalam", trigger.IsPlayerInside ? "Ya" : "Tidak");
                if (trigger.CooldownRemaining > 0f)
                    EditorGUILayout.LabelField("Cooldown", $"{trigger.CooldownRemaining:0.0} detik");
                if (trigger.Sequence != null)
                    EditorGUILayout.LabelField("Sequence", trigger.Sequence.State.ToString());

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Activate Now")) trigger.Activate();
                    if (GUILayout.Button("Reset Trigger")) trigger.ResetTrigger();
                    if (GUILayout.Button(trigger.IsTriggerEnabled ? "Disable" : "Enable"))
                        trigger.SetTriggerEnabled(!trigger.IsTriggerEnabled);
                }
            }
        }
    }
}
