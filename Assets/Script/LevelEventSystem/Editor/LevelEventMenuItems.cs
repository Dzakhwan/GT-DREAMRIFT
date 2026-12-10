using UnityEditor;
using UnityEngine;

namespace Dreamrift.LevelEvents.EditorTools
{
    public enum LevelEventTemplate
    {
        Empty,
        MonsterAmbush,
        AncientGate,
        DiscoverWaterfall,
        HiddenTreasure
    }

    /// <summary>
    /// Menu GameObject > Level Events: membuat trigger siap pakai beserta langkah contoh.
    /// Referensi yang wajib diisi ditandai catatan dan peringatan di Inspector.
    /// </summary>
    public static class LevelEventMenuItems
    {
        private const string Root = "GameObject/Level Events/";

        [MenuItem(Root + "Empty Trigger", false, 10)]
        private static void CreateEmpty(MenuCommand command) => CreateFromMenu(LevelEventTemplate.Empty, command);

        [MenuItem(Root + "Monster Ambush", false, 30)]
        private static void CreateMonsterAmbush(MenuCommand command) => CreateFromMenu(LevelEventTemplate.MonsterAmbush, command);

        [MenuItem(Root + "Ancient Gate", false, 31)]
        private static void CreateAncientGate(MenuCommand command) => CreateFromMenu(LevelEventTemplate.AncientGate, command);

        [MenuItem(Root + "Discover Waterfall", false, 32)]
        private static void CreateDiscoverWaterfall(MenuCommand command) => CreateFromMenu(LevelEventTemplate.DiscoverWaterfall, command);

        [MenuItem(Root + "Hidden Treasure", false, 33)]
        private static void CreateHiddenTreasure(MenuCommand command) => CreateFromMenu(LevelEventTemplate.HiddenTreasure, command);

        private static void CreateFromMenu(LevelEventTemplate template, MenuCommand command)
        {
            var parent = command.context as GameObject;
            Vector3 position = parent != null ? parent.transform.position : GetSceneViewPosition();
            GameObject created = CreateTemplate(template, parent != null ? parent.transform : null, position);
            Selection.activeGameObject = created;
        }

        /// <summary>Buat trigger dari template. Bisa dipanggil dari script editor lain.</summary>
        public static GameObject CreateTemplate(LevelEventTemplate template, Transform parent, Vector3 position, Quaternion? rotation = null)
        {
            string name = template == LevelEventTemplate.Empty ? "LE_NewEvent" : $"LE_{template}";
            var root = new GameObject(GameObjectUtility.GetUniqueNameForSibling(parent, name));
            Undo.RegisterCreatedObjectUndo(root, $"Create Level Event ({template})");
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(SnapToGround(position), rotation ?? Quaternion.identity);

            var box = root.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(4f, 3f, 4f);
            box.center = new Vector3(0f, 1.5f, 0f);

            var sequence = root.AddComponent<LevelEventSequence>();
            var trigger = root.AddComponent<LevelEventTrigger>();
            var triggerObject = new SerializedObject(trigger);
            triggerObject.FindProperty("sequence").objectReferenceValue = sequence;
            triggerObject.ApplyModifiedPropertiesWithoutUndo();

            switch (template)
            {
                case LevelEventTemplate.MonsterAmbush: BuildMonsterAmbush(root, sequence); break;
                case LevelEventTemplate.AncientGate: BuildAncientGate(root, sequence); break;
                case LevelEventTemplate.DiscoverWaterfall: BuildDiscoverWaterfall(root, sequence); break;
                case LevelEventTemplate.HiddenTreasure: BuildHiddenTreasure(sequence); break;
            }

            EditorUtility.SetDirty(sequence);
            return root;
        }

        private static void BuildMonsterAmbush(GameObject root, LevelEventSequence sequence)
        {
            Transform spawnPoint = CreateChild(root, "SpawnPoint", new Vector3(0f, 0f, 8f));
            spawnPoint.rotation = Quaternion.LookRotation(-root.transform.forward);
            Transform cameraPoint = CreateChild(root, "CameraPoint", new Vector3(-5f, 4f, 1f));
            cameraPoint.LookAt(spawnPoint);

            sequence.AddAction(new PlayerControlAction { Mode = LevelEventPlayerControlMode.Lock });
            sequence.AddAction(Focus(spawnPoint, cameraPoint));
            sequence.AddAction(new SpawnPrefabAction { SpawnPoint = spawnPoint, SpawnId = "monster", Note = "Isi prefab monster" });
            sequence.AddAction(new EnemyControlAction { Command = LevelEventEnemyCommand.HoldInPlace, Note = "Monster diam selama mengaum" });

            var roar = new AnimatorParameterAction { ParameterType = LevelEventAnimatorParameterType.Trigger, ParameterName = "Roar", WaitAfter = 1.5f, Note = "Matikan jika monster tidak punya Animator" };
            roar.Target.Source = LevelEventTargetSource.LastSpawned;
            sequence.AddAction(roar);

            var roarSound = new PlayAudioClipAction { Note = "Isi klip auman", WaitForCompletion = false };
            roarSound.PlayAt.Source = LevelEventTargetSource.LastSpawned;
            sequence.AddAction(roarSound);

            sequence.AddAction(new WaitAction { Seconds = 1f });
            sequence.AddAction(new CameraReturnAction { BlendDuration = 1f });
            sequence.AddAction(new PlayerControlAction { Mode = LevelEventPlayerControlMode.Unlock });

            var chase = new EnemyControlAction { Command = LevelEventEnemyCommand.StartChase, ForcedChaseDuration = 15f };
            chase.Enemies.Source = LevelEventTargetSource.SpawnedById;
            chase.Enemies.SpawnId = "monster";
            sequence.AddAction(chase);
        }

        private static void BuildAncientGate(GameObject root, LevelEventSequence sequence)
        {
            Transform gateFocus = CreateChild(root, "GateFocus", new Vector3(0f, 2f, 10f));
            Transform cameraPoint = CreateChild(root, "CameraPoint", new Vector3(-4f, 3.5f, 3f));
            cameraPoint.LookAt(gateFocus);

            sequence.AddAction(new PlayerControlAction { Mode = LevelEventPlayerControlMode.Lock });
            sequence.AddAction(Focus(gateFocus, cameraPoint));

            var open = new AnimatorParameterAction { ParameterType = LevelEventAnimatorParameterType.Trigger, ParameterName = "Open", WaitAfter = 2f, Enabled = false, Note = "Pakai ini jika gerbang punya animasi 'Open'" };
            sequence.AddAction(open);
            sequence.AddAction(new MoveTransformAction { Duration = 2.5f, PositionOffset = new Vector3(0f, 4.5f, 0f), Note = "Isi objek gerbang (diangkat tanpa animasi)" });

            var sound = new PlayAudioClipAction { Note = "Isi suara gerbang", WaitForCompletion = false };
            sound.PlayAt.Source = LevelEventTargetSource.Explicit;
            sound.PlayAt.ExplicitObject = gateFocus.gameObject;
            sequence.AddAction(sound);

            sequence.AddAction(new WaitAction { Seconds = 1f });
            sequence.AddAction(new CameraReturnAction { BlendDuration = 1f });
            sequence.AddAction(new PlayerControlAction { Mode = LevelEventPlayerControlMode.Unlock });
        }

        private static void BuildDiscoverWaterfall(GameObject root, LevelEventSequence sequence)
        {
            Transform waterfallFocus = CreateChild(root, "WaterfallFocus", new Vector3(0f, 4f, 14f));
            Transform cameraPoint = CreateChild(root, "CameraPoint", new Vector3(-3f, 3f, 4f));
            cameraPoint.LookAt(waterfallFocus);

            sequence.AddAction(new PlayerControlAction { Mode = LevelEventPlayerControlMode.Lock });
            sequence.AddAction(Focus(waterfallFocus, cameraPoint));
            sequence.AddAction(new ParticleSystemAction { Command = LevelEventParticleCommand.Play, Note = "Isi particle air terjun" });
            sequence.AddAction(new AudioSourceControlAction { Command = LevelEventAudioSourceCommand.ChangeClip, WaitForCompletion = false, Note = "Isi AudioSource ambience dan klip air terjun" });
            sequence.AddAction(new WaitAction { Seconds = 2.5f });
            sequence.AddAction(new CameraReturnAction { BlendDuration = 1.5f });
            sequence.AddAction(new PlayerControlAction { Mode = LevelEventPlayerControlMode.Unlock });
        }

        private static void BuildHiddenTreasure(LevelEventSequence sequence)
        {
            sequence.AddAction(new SetActiveAction { Mode = LevelEventToggleMode.Activate, Note = "Isi peti harta karun (nonaktif di scene)" });

            var open = new AnimatorParameterAction { ParameterType = LevelEventAnimatorParameterType.Trigger, ParameterName = "Open", WaitAfter = 1f, Note = "Isi peti yang punya Animator" };
            sequence.AddAction(open);

            var jingle = new PlayAudioClipAction { Note = "Isi suara harta karun", WaitForCompletion = false };
            jingle.PlayAt.Source = LevelEventTargetSource.Trigger;
            sequence.AddAction(jingle);

            sequence.AddAction(new SetActiveAction { Mode = LevelEventToggleMode.Activate, Note = "Isi panel Reward UI" });
            sequence.AddAction(new UnityEventAction { Note = "Opsional: beri item/koin lewat method publik" });
        }

        private static CameraFocusAction Focus(Transform target, Transform cameraPoint)
        {
            var focus = new CameraFocusAction { CameraPoint = cameraPoint, BlendDuration = 1f };
            focus.FocusTarget.Source = LevelEventTargetSource.Explicit;
            focus.FocusTarget.ExplicitObject = target.gameObject;
            return focus;
        }

        private static Transform CreateChild(GameObject root, string name, Vector3 localPosition)
        {
            var child = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(child, "Create Level Event Point");
            child.transform.SetParent(root.transform, false);
            child.transform.localPosition = localPosition;
            if (Mathf.Approximately(localPosition.y, 0f))
                child.transform.position = SnapToGround(child.transform.position);
            return child.transform;
        }

        private static Vector3 GetSceneViewPosition()
        {
            SceneView view = SceneView.lastActiveSceneView;
            return view != null ? view.pivot : Vector3.zero;
        }

        private static Vector3 SnapToGround(Vector3 position)
        {
            return Physics.Raycast(position + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point
                : position;
        }
    }
}
