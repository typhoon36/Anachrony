using System.Collections.Generic;
using UnityEngine;

/*
 * File : SpriteContentBounds.cs
 * Desc : 스프라이트의 "불투명 픽셀 영역"을 정규화 좌표(0~1, 원점 좌하단)로 계산해 캐시한다.
 *        Read/Write 설정이 꺼진 텍스처도 RenderTexture로 복사해서 읽는다.
 *        긴 총 아이콘처럼 투명 여백이 큰 스프라이트를 칸에 정확히 맞출 때 사용.
 */
public static class SpriteContentBounds
{
    const float AlphaThreshold = 0.05f;
    static readonly Dictionary<Sprite, Rect> _cache = new Dictionary<Sprite, Rect>();
    static readonly HashSet<Sprite> _failed = new HashSet<Sprite>();

    public static bool TryGet(Sprite sprite, out Rect normalized)
    {
        normalized = default;
        if (sprite == null || _failed.Contains(sprite)) return false;
        if (_cache.TryGetValue(sprite, out normalized)) return true;

        // 1순위: Tight 메시 스프라이트의 정점 범위 (텍스처를 읽지 않으므로 Read/Write·플랫폼과 무관하다)
        // 2순위: 텍스처 알파 스캔. 둘 다 "스프라이트 전체"로 나오면 의미 없는 값이라 실패로 본다.
        if (!FromMesh(sprite, out normalized) && !Compute(sprite, out normalized))
        {
            _failed.Add(sprite);
            return false;
        }

        _cache[sprite] = normalized;
        return true;
    }

    static bool FromMesh(Sprite sprite, out Rect normalized)
    {
        normalized = default;
        Vector2[] verts = sprite.vertices;
        if (verts == null || verts.Length < 3) return false;

        float ppu = sprite.pixelsPerUnit;
        Rect r = sprite.rect;
        Vector2 pivot = sprite.pivot;   // 픽셀 단위

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (Vector2 v in verts)
        {
            float x = v.x * ppu + pivot.x;
            float y = v.y * ppu + pivot.y;
            if (x < minX) minX = x; if (x > maxX) maxX = x;
            if (y < minY) minY = y; if (y > maxY) maxY = y;
        }

        float nx = Mathf.Clamp01(minX / r.width), ny = Mathf.Clamp01(minY / r.height);
        float nw = Mathf.Clamp01(maxX / r.width) - nx, nh = Mathf.Clamp01(maxY / r.height) - ny;
        if (nw <= 0.01f || nh <= 0.01f) return false;

        // FullRect 메시(정점 4개가 모서리)라 의미 없는 값이면 실패 처리 -> 알파 스캔으로 넘어간다.
        if (nw > 0.98f && nh > 0.98f) return false;

        normalized = new Rect(nx, ny, nw, nh);
        return true;
    }

    static bool Compute(Sprite sprite, out Rect normalized)
    {
        normalized = default;
        Texture2D tex = sprite.texture;
        if (tex == null) return false;

        RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        RenderTexture prev = RenderTexture.active;
        Texture2D readable = null;

        //try-catch-fianlly까지 완전 검사
        try
        {
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            readable = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            readable.Apply();

            Rect r = sprite.textureRect;
            int x0 = Mathf.FloorToInt(r.x), y0 = Mathf.FloorToInt(r.y);
            int w = Mathf.CeilToInt(r.width), h = Mathf.CeilToInt(r.height);
            Color32[] px = readable.GetPixels32();

            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            byte th = (byte)(AlphaThreshold * 255f);

            for (int y = 0; y < h; y++)
            {
                int row = (y0 + y) * tex.width + x0;
                for (int x = 0; x < w; x++)
                {
                    if (px[row + x].a <= th) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }

            if (maxX < 0) return false;   // 완전 투명

            normalized = new Rect(minX / (float)w, minY / (float)h,
                                  (maxX - minX + 1) / (float)w, (maxY - minY + 1) / (float)h);

            // 스프라이트 전체가 불투명으로 읽힌 경우(알파 복사 실패 등)는 쓸 수 없는 값
            if (normalized.width > 0.98f && normalized.height > 0.98f) return false;
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[SpriteContentBounds] {sprite.name} 계산 실패: {e.Message}");
            return false;
        }
        finally
        {
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            if (readable != null) Object.Destroy(readable);
        }
    }
}