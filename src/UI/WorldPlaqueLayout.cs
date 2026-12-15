using System;
using System.Collections.Generic;
using UnityEngine;

namespace KeeperAssistantMod.UI
{
    // All world labels use screen pixels with the origin at the top left.
    public sealed class WorldPlaqueLayout
    {
        readonly List<Rect> occupied = new List<Rect>();
        readonly List<Rect> chests = new List<Rect>();
        public Func<Rect, bool> CoversInterface;
        public void Clear() { occupied.Clear(); chests.Clear(); }
        public void ReserveChest(Rect body) { chests.Add(body); }
        bool Blocked(Rect rect, float gap, Rect avoid)
        {
            if (avoid.width > 0 && rect.Overlaps(avoid)) return true;
            foreach (var chest in chests)
                if (rect.Overlaps(chest)) return true;
            var padded = new Rect(rect.x - gap, rect.y - gap, rect.width + 2 * gap, rect.height + 2 * gap);
            return CoversInterface != null && CoversInterface(padded);
        }
        public Rect Place(Rect preferred, float gap, Rect avoid, bool aboveChest = false)
        {
            float right = Screen.width - preferred.width - gap;
            float bottom = Screen.height - preferred.height - gap;
            if (right < gap || bottom < gap) return new Rect();
            float x = Mathf.Clamp(preferred.x, gap, right);
            float y = Mathf.Clamp(preferred.y, gap, bottom);
            if (aboveChest)
            {
                // Keep the caption at lid height when a small sideways nudge is enough.
                var best = new Rect();
                float least = preferred.width * preferred.height * .25f;
                for (int step = 0; step < 3; step++)
                {
                    float shift = (step == 0 ? 0 : step == 1 ? 1 : -1) * gap * 3.6f;
                    var rect = new Rect(Mathf.Clamp(x + shift, gap, right), y, preferred.width, preferred.height);
                    if (Blocked(rect, gap, avoid)) continue;
                    float area = 0;
                    foreach (var other in occupied)
                    {
                        float w = Mathf.Min(rect.xMax, other.xMax) - Mathf.Max(rect.xMin, other.xMin);
                        float h = Mathf.Min(rect.yMax, other.yMax) - Mathf.Max(rect.yMin, other.yMin);
                        area += Mathf.Max(0, w) * Mathf.Max(0, h);
                    }
                    if (area >= least) continue;
                    best = rect;
                    least = area;
                    if (area == 0) break;
                }
                if (best.width > 0) { occupied.Add(best); return best; }
            }
            // Stay near the target. Stagger vertically first, then try the adjacent columns.
            for (int column = 0; column < 3; column++)
            {
                float dx = column == 0 ? 0 : (preferred.width + gap) * (column == 1 ? 1 : -1);
                for (int row = 0; row <= 8; row++)
                {
                    int offset = aboveChest ? -row : ((row + 1) / 2) * (row % 2 == 0 ? 1 : -1);
                    float dy = offset * (preferred.height + gap);
                    var rect = new Rect(Mathf.Clamp(x + dx, gap, right), Mathf.Clamp(y + dy, gap, bottom), preferred.width, preferred.height);
                    var padded = new Rect(rect.x - gap, rect.y - gap, rect.width + 2 * gap, rect.height + 2 * gap);
                    if (Blocked(rect, gap, avoid)) continue;
                    bool clear = true;
                    foreach (var other in occupied)
                        if (padded.Overlaps(other)) { clear = false; break; }
                    if (!clear) continue;
                    occupied.Add(rect);
                    return rect;
                }
            }
            return new Rect();
        }
    }
}
