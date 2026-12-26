using UnityEditor;
namespace Aethercrown.EditorTools
{
    // Card art under Resources/Art/Cards must import as Sprite for Resources.Load<Sprite>.
    public class CardArtImportPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.Contains("Resources/Art/Cards/")) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = true;
        }
    }
}
