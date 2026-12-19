#if UNITY_EDITOR
using System.IO;
using Tritone.Editor.CodeGeneration;
using UnityEditor;
using UnityEngine;

namespace AfterHours.Editor
{
    /// <summary>Runs Tritone's generated message codec pipeline for the case relay schema.</summary>
    public static class AfterHoursNetworkAuthoring
    {
        private const string SchemaPath = "Assets/AfterHours/Schemas/Network.json";

        [MenuItem("Tritone/After Hours/Regenerate Network Messages")]
        public static void RegenerateNetworkMessages()
        {
            if (!File.Exists(SchemaPath))
            {
                Debug.LogError("Import the After Hours RPG sample before generating its protocol messages.");
                return;
            }

            var schema = GenerationUtility.ReadSchema<NetworkSchema>(SchemaPath);
            if (NetworkCodeGenerator.Generate(schema))
                AssetDatabase.Refresh();
            Debug.Log("After Hours network messages and protocol fingerprint regenerated from Schemas/Network.json.");
        }
    }
}
#endif
