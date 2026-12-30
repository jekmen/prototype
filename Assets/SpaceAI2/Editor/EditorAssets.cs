using UnityEditor;

namespace SpaceAI2.Editor
{
    /// <summary>Asset paths and small helpers shared by the editor tools.</summary>
    internal static class EditorAssets
    {
        public const string Root = "Assets/SpaceAI2";
        public const string Profiles = Root + "/Profiles/";
        public const string SystemsPrefab = Root + "/Prefabs/SpaceAI Systems.prefab";

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
    }
}
