using UnityEditor;
using UnityEngine;

namespace SpaceAI2.Editor
{
    [CustomEditor(typeof(Formation))]
    public sealed class FormationEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var flight = (Formation)target;
            using (new EditorGUI.DisabledScope(flight.IsAutomatic)) DrawDefaultInspector();
            if (flight.Profile == null || flight.Leader == null) return;
            var profile = flight.Profile;
            SerializedProperty wings = serializedObject.FindProperty("wingmen");
            int count = wings.arraySize;
            for (int i = 0; i < count; i++)
            {
                var pilot = wings.GetArrayElementAtIndex(i).objectReferenceValue as CombatBrain;
                if (pilot == null) continue;
                if (pilot.gameObject == flight.Leader.gameObject)
                    EditorGUILayout.HelpBox("The leader already has a station. Remove it from Wingmen.", MessageType.Warning);
                for (int j = 0; j < i; j++)
                    if (wings.GetArrayElementAtIndex(j).objectReferenceValue == pilot)
                        EditorGUILayout.HelpBox("Each wingman needs a unique entry.", MessageType.Warning);
            }

            if (Application.isPlaying)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Flight", $"{flight.Members.Count + 1} ships   /   {flight.BrokenCount} away");
                EditorGUILayout.LabelField("Effective spacing", $"{flight.EffectiveSpacing:0.#} m");
                using (new EditorGUI.DisabledScope(flight.Narrowing || flight.Order == SquadOrder.SplitPairs))
                {
                    var next = (FormationShape)EditorGUILayout.EnumPopup("Live shape", flight.Shape);
                    if (next != flight.Shape) flight.SetShape(next);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Split pairs")) flight.SplitPairs();
                    if (GUILayout.Button("Cover")) flight.Cover();
                    if (GUILayout.Button("Regroup")) flight.Regroup();
                    if (GUILayout.Button("Use profile")) flight.UseProfileShape();
                }
                return;
            }

            if (count == 0) return;
            if (GUI.enabled && GUILayout.Button("Create custom profile from these stations…"))
            {
                string path = EditorUtility.SaveFilePanelInProject("Save flight profile", "Custom Formation",
                    "asset", "Choose a location for the new independent profile.");
                if (string.IsNullOrEmpty(path)) return;
                var copy = Instantiate(profile);
                copy.CustomSlots = new Vector3[count];
                for (int i = 0; i < count; i++) copy.CustomSlots[i] = profile.Slot(i);
                copy.Shape = FormationShape.Custom;
                AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath(path));
                serializedObject.FindProperty("profile").objectReferenceValue = copy;
                serializedObject.ApplyModifiedProperties();
                SceneView.RepaintAll();
            }
            if (profile.Shape == FormationShape.Custom)
                EditorGUILayout.HelpBox("Drag handles in Scene view. Changes apply to every flight using this profile.", MessageType.Info);
        }

        private void OnSceneGUI()
        {
            var flight = (Formation)target;
            FormationProfile profile = flight.Profile;
            if (Application.isPlaying || profile == null || flight.Leader == null || profile.Shape != FormationShape.Custom ||
                profile.CustomSlots == null) return;
            Transform leader = flight.Leader.transform;
            for (int i = 0; i < profile.CustomSlots.Length; i++)
            {
                Vector3 world = leader.position + leader.rotation * profile.CustomSlots[i];
                Handles.Label(world, $"  {i + 1}");
                EditorGUI.BeginChangeCheck();
                Vector3 next = Handles.PositionHandle(world, leader.rotation);
                if (!EditorGUI.EndChangeCheck()) continue;
                Undo.RecordObject(profile, "Move formation station");
                profile.CustomSlots[i] = Quaternion.Inverse(leader.rotation) * (next - leader.position);
                EditorUtility.SetDirty(profile);
            }
        }
    }
}
