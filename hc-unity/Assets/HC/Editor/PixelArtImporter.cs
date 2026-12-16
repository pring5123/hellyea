// HC 리소스를 도트 그래픽에 맞는 설정으로 가져온다: 포인트 필터, 압축 없음, 밉맵 없음, 2의 거듭제곱으로 늘리지 않음.
// (기본 설정이면 흐려지고, 스트립 폭이 바뀌어 프레임을 자를 수 없게 된다.)
using UnityEditor;
using UnityEngine;

namespace HC.EditorTools
{
    public class PixelArtImporter : AssetPostprocessor
    {
        static bool Ours(string path) => path.Replace('\\', '/').Contains("/HC/Resources/HC/");

        void OnPreprocessTexture()
        {
            if (!Ours(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = 16;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
        }

        void OnPreprocessAudio()
        {
            if (!Ours(assetPath)) return;
            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            // 압축 포맷은 앞부분 패딩 때문에 루프 싱크가 어긋날 수 있어 PCM으로 둔다
            s.compressionFormat = AudioCompressionFormat.PCM;
            s.loadType = AudioClipLoadType.DecompressOnLoad;
            ai.defaultSampleSettings = s;
            ai.loadInBackground = false;
        }

        [MenuItem("HC/Reimport Pixel Art")]
        static void Reimport()
        {
            AssetDatabase.ImportAsset("Assets/HC/Resources/HC", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            Debug.Log("[HC] Resources/HC를 다시 가져왔습니다.");
        }
    }
}
