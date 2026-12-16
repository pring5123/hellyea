// 텍스트 맵(Resources/HC/Data/p2_map.txt)을 읽어 타일을 깔고 오브젝트 위치를 돌려준다.
// 좌표는 "픽셀" 단위이고 y는 위쪽이 +. 타일 (cx, cy)는 x = cx*16 ~ cx*16+16, y = cy*16 ~ cy*16+16.
using System.Collections.Generic;
using UnityEngine;

namespace HC
{
    public struct Spawn { public char C; public int Cx, Cy; public Vector2 Px => new Vector2(Cx * 16, Cy * 16); }

    public class Level
    {
        public const int T = 16;
        public int W, H;
        char[,] g; // [cx, cy], cy는 아래가 0
        public readonly List<Spawn> Spawns = new List<Spawn>();
        public int EncounterCx = -1;

        public Level(string text)
        {
            var rows = text.Replace("\r", "").TrimEnd('\n').Split('\n');
            H = rows.Length;
            foreach (var r in rows) W = Mathf.Max(W, r.Length);
            g = new char[W, H];
            for (int r = 0; r < H; r++)
            {
                int cy = H - 1 - r;
                for (int cx = 0; cx < W; cx++)
                {
                    char c = cx < rows[r].Length ? rows[r][cx] : '.';
                    if (c == 'E') { EncounterCx = cx; c = '.'; }
                    else if (c != '.' && c != '#' && c != '=') { Spawns.Add(new Spawn { C = c, Cx = cx, Cy = cy }); c = '.'; }
                    g[cx, cy] = c;
                }
            }
        }

        public char At(int cx, int cy) => cx < 0 || cx >= W || cy < 0 || cy >= H ? (cx < 0 ? '#' : '.') : g[cx, cy];
        public bool Solid(int cx, int cy) { char c = At(cx, cy); return c == '#' || c == '='; }

        /// <summary>픽셀 영역이 고체 타일과 겹치는가</summary>
        public bool Overlaps(float x0, float y0, float x1, float y1)
        {
            int a = Mathf.FloorToInt(x0 / T), b = Mathf.FloorToInt((x1 - 0.001f) / T);
            int c = Mathf.FloorToInt(y0 / T), d = Mathf.FloorToInt((y1 - 0.001f) / T);
            for (int cx = a; cx <= b; cx++)
                for (int cy = c; cy <= d; cy++)
                    if (Solid(cx, cy)) return true;
            return false;
        }

        public void Build(Transform parent)
        {
            var tiles = Res.Sheet("Sprites/tiles", 16, Vector2.zero);
            var root = new GameObject("Tiles").transform; root.SetParent(parent, false);
            for (int cx = 0; cx < W; cx++)
                for (int cy = 0; cy < H; cy++)
                {
                    char c = g[cx, cy];
                    if (c != '#' && c != '=') continue;
                    int idx;
                    if (c == '=') idx = 6;
                    else
                    {
                        bool top = !Solid(cx, cy + 1), left = !Solid(cx - 1, cy) && cx > 0, right = !Solid(cx + 1, cy);
                        if (top && left && !right) idx = 2;
                        else if (top && right && !left) idx = 3;
                        else if (top) idx = 0;
                        else if (left) idx = 4;
                        else if (right) idx = 5;
                        else idx = ((cx * 7 + cy * 13) % 11 == 0) ? 7 : 1;
                    }
                    var go = new GameObject("t");
                    go.transform.SetParent(root, false);
                    go.transform.localPosition = new Vector3(cx, cy, 0);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = tiles[idx];
                    sr.sortingOrder = 0;
                }
        }

        /// <summary>바닥 높이 (발 아래 첫 고체 타일의 윗면)</summary>
        public float GroundBelow(float x, float y)
        {
            int cx = Mathf.FloorToInt(x / T);
            for (int cy = Mathf.FloorToInt(y / T); cy >= 0; cy--) if (Solid(cx, cy)) return (cy + 1) * T;
            return -999;
        }
    }
}
