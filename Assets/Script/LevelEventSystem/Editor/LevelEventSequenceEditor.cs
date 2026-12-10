using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Dreamrift.LevelEvents.EditorTools
{
    [CustomEditor(typeof(LevelEventSequence))]
    public class LevelEventSequenceEditor : UnityEditor.Editor
    {
        private const float HeaderPadding = 2f;
        private const float FieldIndent = 14f;

        private static readonly Color RunningColor = new Color(0.25f, 0.75f, 0.35f, 0.28f);
        private static readonly Color DisabledTextColor = new Color(0.55f, 0.55f, 0.55f);

        private SerializedProperty actionsProperty;
        private ReorderableList list;
        private readonly List<string> warnings = new List<string>();
        private GUIStyle titleStyle;

        private void OnEnable()
        {
            actionsProperty = serializedObject.FindProperty("actions");
            list = new ReorderableList(serializedObject, actionsProperty, true, true, true, true)
            {
                drawHeaderCallback = DrawListHeader,
                elementHeightCallback = GetElementHeight,
                drawElementCallback = DrawElement,
                drawElementBackgroundCallback = DrawElementBackground,
                onAddDropdownCallback = (rect, _) => ShowAddMenu(rect)
            };
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            var sequence = (LevelEventSequence)target;
            DrawRuntimeStatus(sequence);

            EditorGUILayout.Space(2f);
            list.DoLayoutList();
            DrawPropertiesExcluding(serializedObject, "m_Script", "actions");

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawRuntimeStatus(LevelEventSequence sequence)
        {
            if (!Application.isPlaying) return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                LevelEventAction current = sequence.CurrentAction;
                string step = sequence.IsRunning && current != null
                    ? $"{sequence.CurrentActionIndex + 1}. {current.DisplayName}"
                    : "-";
                EditorGUILayout.LabelField("Status", sequence.State.ToString(), EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Langkah aktif", step);
                EditorGUILayout.LabelField("Waktu berjalan", $"{sequence.ElapsedTime:0.00} detik");

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(sequence.IsRunning))
                    {
                        if (GUILayout.Button("▶ Play (debug)")) sequence.Play();
                    }

                    using (new EditorGUI.DisabledScope(!sequence.IsRunning))
                    {
                        if (GUILayout.Button("■ Stop")) sequence.Stop();
                    }
                }
            }
        }

        private void DrawListHeader(Rect rect)
        {
            EditorGUI.LabelField(rect, $"Langkah Event ({actionsProperty.arraySize})  —  dijalankan dari atas ke bawah", EditorStyles.boldLabel);
        }

        private void DrawElementBackground(Rect rect, int index, bool isActive, bool isFocused)
        {
            var sequence = (LevelEventSequence)target;
            if (Application.isPlaying && sequence.IsRunning && index == sequence.CurrentActionIndex)
            {
                EditorGUI.DrawRect(rect, RunningColor);
                return;
            }

            ReorderableList.defaultBehaviours.DrawElementBackground(rect, index, isActive, isFocused, true);
        }

        private float GetElementHeight(int index)
        {
            if (index >= actionsProperty.arraySize) return EditorGUIUtility.singleLineHeight;

            SerializedProperty element = actionsProperty.GetArrayElementAtIndex(index);
            float line = EditorGUIUtility.singleLineHeight;
            if (!(element.managedReferenceValue is LevelEventAction action))
                return line * 2.4f + HeaderPadding * 2f;

            float height = line + HeaderPadding * 2f;
            if (element.isExpanded)
            {
                foreach (SerializedProperty child in VisibleChildren(element))
                    height += EditorGUI.GetPropertyHeight(child, true) + EditorGUIUtility.standardVerticalSpacing;
            }

            string warningText = CollectWarnings(action);
            if (warningText != null)
                height += WarningHeight(warningText) + EditorGUIUtility.standardVerticalSpacing;

            return height + HeaderPadding;
        }

        private void DrawElement(Rect rect, int index, bool isActive, bool isFocused)
        {
            SerializedProperty element = actionsProperty.GetArrayElementAtIndex(index);
            float line = EditorGUIUtility.singleLineHeight;
            rect.y += HeaderPadding;

            if (!(element.managedReferenceValue is LevelEventAction action))
            {
                EditorGUI.HelpBox(new Rect(rect.x, rect.y, rect.width, line * 2.2f),
                    $"Langkah {index + 1}: tipe action hilang atau tidak dikenal (kelas di-rename/dihapus?). Hapus langkah ini dengan tombol '-'.",
                    MessageType.Error);
                return;
            }

            HandleContextMenu(rect, index, action);

            SerializedProperty enabledProperty = element.FindPropertyRelative("enabled");
            Rect toggleRect = new Rect(rect.xMax - 18f, rect.y, 18f, line);
            Rect foldoutRect = new Rect(rect.x + 10f, rect.y, rect.width - 32f, line);

            string summary = SafeSummary(action);
            string title = $"{index + 1}. {action.DisplayName}";
            if (!string.IsNullOrEmpty(summary)) title += $"  →  {summary}";
            string tooltip = string.IsNullOrEmpty(summary) ? action.DisplayName : $"{action.DisplayName} → {summary}";
            if (!string.IsNullOrEmpty(action.Note))
            {
                title += $"   <i>// {action.Note}</i>";
                tooltip += $"\n{action.Note}";
            }

            // Panah foldout dan judul digambar terpisah: label bawaan Foldout dibatasi lebar labelWidth,
            // sedangkan judul di sini memakai seluruh lebar sampai toggle enabled dan dipotong rapi.
            element.isExpanded = EditorGUI.Foldout(new Rect(foldoutRect.x, foldoutRect.y, 12f, line), element.isExpanded, GUIContent.none, true);

            Event current = Event.current;
            if (current.type == EventType.MouseDown && current.button == 0 && foldoutRect.Contains(current.mousePosition))
            {
                element.isExpanded = !element.isExpanded;
                current.Use();
            }

            Color previous = GUI.contentColor;
            if (!action.Enabled) GUI.contentColor = DisabledTextColor;
            GUI.Label(foldoutRect, new GUIContent(title, tooltip), TitleStyle());
            GUI.contentColor = previous;

            enabledProperty.boolValue = EditorGUI.Toggle(toggleRect, new GUIContent(string.Empty, "Aktifkan/lewati langkah ini"), enabledProperty.boolValue);

            float y = rect.y + line + HeaderPadding;
            if (element.isExpanded)
            {
                foreach (SerializedProperty child in VisibleChildren(element))
                {
                    float height = EditorGUI.GetPropertyHeight(child, true);
                    EditorGUI.PropertyField(new Rect(rect.x + FieldIndent, y, rect.width - FieldIndent, height), child, true);
                    y += height + EditorGUIUtility.standardVerticalSpacing;
                }
            }

            string warningText = CollectWarnings(action);
            if (warningText != null)
                EditorGUI.HelpBox(new Rect(rect.x + FieldIndent, y, rect.width - FieldIndent, WarningHeight(warningText)), warningText, MessageType.Warning);
        }

        private GUIStyle TitleStyle()
        {
            return titleStyle ??= new GUIStyle(EditorStyles.boldLabel) { richText = true, clipping = TextClipping.Clip };
        }

        private static IEnumerable<SerializedProperty> VisibleChildren(SerializedProperty element)
        {
            SerializedProperty iterator = element.Copy();
            SerializedProperty end = element.GetEndProperty();
            bool enterChildren = true;

            while (iterator.NextVisible(enterChildren) && !SerializedProperty.EqualContents(iterator, end))
            {
                enterChildren = false;
                if (iterator.name == "enabled") continue;
                yield return iterator.Copy();
            }
        }

        private string CollectWarnings(LevelEventAction action)
        {
            warnings.Clear();
            try
            {
                action.Validate(warnings);
            }
            catch (Exception exception)
            {
                warnings.Add($"Validasi error: {exception.Message}");
            }

            return warnings.Count == 0 ? null : string.Join("\n", warnings);
        }

        private static float WarningHeight(string text)
        {
            float width = Mathf.Max(120f, EditorGUIUtility.currentViewWidth - 90f);
            return Mathf.Max(EditorGUIUtility.singleLineHeight * 1.5f, EditorStyles.helpBox.CalcHeight(new GUIContent(text), width) + 4f);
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

        private void HandleContextMenu(Rect rect, int index, LevelEventAction action)
        {
            Event current = Event.current;
            if (current.type != EventType.ContextClick || !rect.Contains(current.mousePosition)) return;

            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Duplicate"), false, () => DuplicateAction(index, action));
            if (index > 0)
                menu.AddItem(new GUIContent("Move Up"), false, () => MoveAction(index, index - 1));
            else
                menu.AddDisabledItem(new GUIContent("Move Up"));
            if (index < actionsProperty.arraySize - 1)
                menu.AddItem(new GUIContent("Move Down"), false, () => MoveAction(index, index + 1));
            else
                menu.AddDisabledItem(new GUIContent("Move Down"));
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Remove"), false, () => RemoveAction(index));
            menu.ShowAsContext();
            current.Use();
        }

        private void ShowAddMenu(Rect rect)
        {
            var menu = new GenericMenu();
            IEnumerable<Type> types = TypeCache.GetTypesDerivedFrom<LevelEventAction>()
                .Where(type => !type.IsAbstract && !type.IsGenericType && type.GetConstructor(Type.EmptyTypes) != null)
                .OrderBy(LevelEventAction.GetDisplayName);

            foreach (Type type in types)
            {
                Type captured = type;
                menu.AddItem(new GUIContent(LevelEventAction.GetDisplayName(type)), false, () => AddAction(captured));
            }

            menu.DropDown(rect);
        }

        private void AddAction(Type type)
        {
            serializedObject.Update();
            int index = actionsProperty.arraySize;
            actionsProperty.arraySize++;
            SerializedProperty element = actionsProperty.GetArrayElementAtIndex(index);
            element.managedReferenceValue = Activator.CreateInstance(type);
            element.isExpanded = true;
            serializedObject.ApplyModifiedProperties();
        }

        private void DuplicateAction(int index, LevelEventAction action)
        {
            serializedObject.Update();
            var copy = (LevelEventAction)Activator.CreateInstance(action.GetType());
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(action), copy);

            actionsProperty.InsertArrayElementAtIndex(index);
            SerializedProperty element = actionsProperty.GetArrayElementAtIndex(index + 1);
            element.managedReferenceValue = copy;
            element.isExpanded = true;
            serializedObject.ApplyModifiedProperties();
        }

        private void MoveAction(int from, int to)
        {
            serializedObject.Update();
            actionsProperty.MoveArrayElement(from, to);
            serializedObject.ApplyModifiedProperties();
        }

        private void RemoveAction(int index)
        {
            serializedObject.Update();
            actionsProperty.DeleteArrayElementAtIndex(index);
            serializedObject.ApplyModifiedProperties();
        }
    }
}
