using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed partial class Stage
{
    private sealed record Hit(string Id, SKMatrix Inverse, SKRect Local, SKRect Clip, SKBitmap? Bitmap, float Wipe);
    private readonly List<Hit> hits = [];
    private bool activeVisible;
    internal bool SelectionPinned { get; set; }

    private bool Contains(Hit hit, SKPoint p, bool keepFrame)
    {
        if (!hit.Clip.Contains(p) || composite?.Allows(hit.Id, p.X, p.Y) == false) return false;
        var local = hit.Inverse.MapPoint(p);
        var r = hit.Local;
        if (!r.Contains(local) || !InsideWipe(local, r, hit.Wipe)) return false;
        if (hit.Bitmap is not { } image || keepFrame) return true;
        int x = Math.Clamp((int)((local.X - r.Left) / r.Width * image.Width), 0, image.Width - 1);
        int y = Math.Clamp((int)((local.Y - r.Top) / r.Height * image.Height), 0, image.Height - 1);
        return image.GetPixel(x, y).Alpha > 4;
    }

    // An ordinary drag can start on a selected PNG's transparent margin. An explicit
    // pick always follows visible pixels, masks and display order.
    internal string[] PickStack(Point cursor, bool keepFrame = false)
    {
        var point = (cursor - Center) / scale;
        var stack = hits.AsEnumerable().Reverse()
            .Where(h => Contains(h, new((float)point.X, (float)point.Y), keepFrame && S.Includes(h.Id)))
            .Select(h => h.Id);
        return controlHits.Where(h => h.Contains(cursor))
            .OrderBy(h => ((Vector)(h.Point - cursor)).Length).Select(h => h.Id).Concat(stack)
            .Where(id => !S.Locked.Contains(id)).Distinct().ToArray();
    }

    private void OpenStack(Point cursor)
    {
        var ids = PickStack(cursor);
        if (ids.Length == 0) { Host.Notify("이 위치에 선택할 수 있는 그림이 없습니다."); return; }
        var items = new List<MenuItem>();
        var session = S;
        var names = S.Document.Nodes.ToDictionary(n => n.Id, n => n.Name);
        foreach (var id in ids)
        {
            string group = S.Data.Links[id].Group;
            string title = group == "" ? names[id] : $"{names[group]}  /  {names[id]}";
            var item = new MenuItem
            {
                FontFamily = Host.FontFamily, Name = "Pick_" + id,
                Header = $"{(S.Includes(id) ? "✓" : "　")}   {items.Count + 1}   {title}"
            };
            item.Click += (_, _) =>
            {
                if (S != session || S.Arranging || S.Locked.Contains(id)) return;
                S.Select(id);
                Host.Refresh();
                Host.RevealPickedLayer();
                Host.Notify("선택   ·   " + title);
            };
            items.Add(item);
        }
        var menu = new ContextMenu { FontFamily = Host.FontFamily, ItemsSource = items };
        ContextMenu = menu;
        menu.Closed += (_, _) => { if (ContextMenu == menu) ContextMenu = null; };
        menu.Open(this);
    }

    private bool BeginTransform(KeyModifiers modifiers)
    {
        bool cycle = modifiers.HasFlag(KeyModifiers.Alt);
        bool extend = modifiers.HasFlag(KeyModifiers.Control);
        bool pickOnly = Mode == Tool.Select || extend || cycle;
        if (!pickOnly && PickHandle(start) is { } handle)
        {
            tool = handle;
            return true;
        }
        if (SelectionPinned && Mode != Tool.Select)
        {
            if (pickOnly || !activeVisible || S.ReadOnly)
            {
                Host.Notify("선택 고정 중   ·   Q로 해제하거나 레이어 목록에서 선택하세요.");
                return false;
            }
        }
        else
        {
            var ids = PickStack(start, !pickOnly);
            if (ids.Length == 0) return false;
            int index = cycle ? (Array.IndexOf(ids, S.NodeId) + 1) % ids.Length : 0;
            string id = ids[index];
            if (pickOnly)
            {
                S.Select(id, extend);
                Host.Refresh();
                Host.RevealPickedLayer();
                Host.Notify($"선택   ·   {S.Selected.Name}   ·   {index + 1} / {ids.Length}");
                return false;
            }
            // Explicit transform tools stay on the selection across overlapping artwork.
            if (Mode != Tool.Free && ids.Any(S.Includes)) id = ids.First(S.Includes);
            if (!S.Includes(id))
            {
                S.Select(id);
                Host.RevealPickedLayer();
            }
        }
        tool = Mode == Tool.Free ? Tool.Move : Mode;
        return true;
    }
}
