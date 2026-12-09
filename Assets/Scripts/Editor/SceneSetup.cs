using System.Collections.Generic;
using System.Linq;
using UnityEditor;

/// <summary>
/// Tools > Car Racer > Add Scenes To Build: puts Home first (the game starts
/// there) and Game second in the build's scene list. Other scenes already in
/// the list are kept after them.
/// </summary>
public static class SceneSetup
{
    private static readonly string[] Wanted = { "Assets/Scenes/Home.unity", "Assets/Scenes/Game.unity" };

    [MenuItem("Tools/Car Racer/Add Scenes To Build")]
    private static void AddScenes()
    {
        var list = new List<EditorBuildSettingsScene>();
        foreach (string path in Wanted)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
            {
                EditorUtility.DisplayDialog("Add Scenes To Build", $"Couldn't find {path}.", "OK");
                return;
            }
            list.Add(new EditorBuildSettingsScene(path, true));
        }

        list.AddRange(EditorBuildSettings.scenes.Where(s => !Wanted.Contains(s.path)));
        EditorBuildSettings.scenes = list.ToArray();
        EditorUtility.DisplayDialog("Add Scenes To Build", "Done! Home is first, Game is second.", "OK");
    }
}
