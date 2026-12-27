using UnityEditor;
using UnityEngine;
namespace LifeSimProto.EditorTools
{
    public sealed class MelissaAEImport : AssetPostprocessor
    {
        const string FilePath = "Assets/Proto/Resources/Chars/AE/CharAE.fbx";
        void OnPostprocessModel(GameObject root)
        {
            if (assetPath == FilePath && !root.GetComponent<MelissaAEFit>()) root.AddComponent<MelissaAEFit>();
        }
    }
}
