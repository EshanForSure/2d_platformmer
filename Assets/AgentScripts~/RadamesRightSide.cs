using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RadamesRightSide
{
    const string Dir = "Assets/Bosses/Radames/Arena";
    const string PngPath = Dir + "/alhambra_entrance_right.png";

    public static string Run()
    {
        var log = new StringBuilder();
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        var left = GameObject.Find("/BossEntrance/Building");
        if (left == null) return "left Building not found";
        var lsr = left.GetComponent<SpriteRenderer>();
        var src = lsr.sprite;

        // 1. bake the left structure's sprite, mirrored, into its own tidy asset (originals stay untouched)
        Directory.CreateDirectory(Dir);
        var tex = src.texture;
        var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(tex, rt);
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        int w = Mathf.RoundToInt(src.rect.width), h = Mathf.RoundToInt(src.rect.height);
        var crop = new Texture2D(w, h, TextureFormat.RGBA32, false);
        crop.ReadPixels(new Rect(src.rect.x, src.rect.y, w, h), 0, 0);
        crop.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        var px = crop.GetPixels32();
        var flipped = new Color32[px.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) flipped[y * w + (w - 1 - x)] = px[y * w + x];
        crop.SetPixels32(flipped);
        crop.Apply();
        File.WriteAllBytes(PngPath, crop.EncodeToPNG());
        Object.DestroyImmediate(crop);
        AssetDatabase.ImportAsset(PngPath, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(PngPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = src.pixelsPerUnit;
        imp.filterMode = FilterMode.Bilinear;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 2048;
        imp.SaveAndReimport();
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PngPath);
        log.AppendLine("baked " + PngPath + " " + w + "x" + h + " ppu " + src.pixelsPerUnit + " sprite=" + (sprite != null));

        // 2. the right-hand structure: same size, layer and order as the left one, mirrored around the middle of the slab room
        var root = GameObject.Find("/BossEntrance");
        var old = root.transform.Find("BuildingR");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var go = new GameObject("BuildingR");
        go.transform.SetParent(root.transform, true);
        const float mirrorX = 40f;
        go.transform.position = new Vector3(2f * mirrorX - left.transform.position.x, left.transform.position.y, left.transform.position.z);
        go.transform.localScale = left.transform.localScale;
        go.layer = left.layer;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerID = lsr.sortingLayerID;
        sr.sortingOrder = lsr.sortingOrder;
        sr.sharedMaterial = lsr.sharedMaterial;
        sr.color = lsr.color;
        log.AppendLine("BuildingR at " + go.transform.position + " bounds x[" + sr.bounds.min.x.ToString("0.#") + "," + sr.bounds.max.x.ToString("0.#") + "] y[" + sr.bounds.min.y.ToString("0.#") + "," + sr.bounds.max.y.ToString("0.#") + "]");

        // 3. hide it together with the rest of the surface scenery when the player enters the Eviterno hallway
        var zone = Object.FindAnyObjectByType<EviternoZone>();
        if (zone != null)
        {
            var list = (zone.hideOnEnter ?? new GameObject[0]).Where(g => g != null && g != go).ToList();
            list.Add(go);
            zone.hideOnEnter = list.ToArray();
            EditorUtility.SetDirty(zone);
            log.AppendLine("added to EviternoZone.hideOnEnter (" + list.Count + ")");
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return log.ToString();
    }
}
