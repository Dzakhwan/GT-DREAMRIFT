using UnityEditor;
using UnityEngine;

namespace Dreamrift.LevelEvents.EditorTools
{
    [CustomPropertyDrawer(typeof(LevelEventTarget))]
    public class LevelEventTargetDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            return EditorGUIUtility.singleLineHeight;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            SerializedProperty source = property.FindPropertyRelative("source");
            SerializedProperty explicitObject = property.FindPropertyRelative("explicitObject");
            SerializedProperty spawnId = property.FindPropertyRelative("spawnId");

            Rect content = EditorGUI.PrefixLabel(position, label);
            int previousIndent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;

            var current = (LevelEventTargetSource)source.enumValueIndex;
            SerializedProperty extra = current == LevelEventTargetSource.Explicit ? explicitObject
                : current == LevelEventTargetSource.SpawnedById ? spawnId
                : null;

            if (extra == null)
            {
                EditorGUI.PropertyField(content, source, GUIContent.none);
            }
            else
            {
                float popupWidth = Mathf.Min(110f, content.width * 0.45f);
                EditorGUI.PropertyField(new Rect(content.x, content.y, popupWidth, content.height), source, GUIContent.none);
                EditorGUI.PropertyField(new Rect(content.x + popupWidth + 2f, content.y, content.width - popupWidth - 2f, content.height), extra, GUIContent.none);
            }

            EditorGUI.indentLevel = previousIndent;
            EditorGUI.EndProperty();
        }
    }
}
