using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SkiaSharp;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private readonly TextBox search = new()
    {
        Name = "LayerSearch", PlaceholderText = "레이어 이름 검색", Height = 28, MinHeight = 0,
        FontSize = 12, Padding = new Thickness(6, 2)
    };
    private Button solo = null!;
    private StackPanel layerTools = null!;
    private readonly List<(Border Row, string Id)> layerRows = [];
    private IPointer? layerPointer;
    private (string Target, Insertion Mode)? drop;

    internal void RevealPickedLayer()
    {
        if (treeMode != 1 || Session.Arranging) return;
        var session = Session;
        string id = session.NodeId;
        bool expanded = false;
        for (var group = session.Data.Links[id].Group; group != ""; group = session.Data.Links[group].Group)
            expanded |= session.Collapsed.Remove(group);
        if (expanded) BuildHierarchy();
        // Refresh rebuilds the rows. Scroll the current row only after it has a layout.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (Session != session || session.NodeId != id || treeMode != 1 || session.Arranging) return;
            layerRows.FirstOrDefault(item => item.Id == id).Row?.BringIntoView();
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private StackPanel LayerTools()
    {
        search.TextChanged += (_, _) => { if (!Session.Arranging && treeMode == 1) BuildHierarchy(); };
        solo = Btn("단독", () =>
        {
            Session.Solo = Session.Solo != null ? null : Session.NodeId;
            BuildHierarchy();
            Sample();
        }, "현재 레이어와 그 표시 자식만 보기");
        return new StackPanel
        {
            Spacing = 4,
            Children =
            {
                search, Line("*,3,*,3,38,3,38",
                    Btn("폴더", () => Change(() => Session.GroupLayers()), "선택 레이어를 표시 폴더로 묶기"), new Border(),
                    solo, new Border(), Btn("↑", () => Change(() => Session.StepLayers(true)), "한 단계 앞으로"), new Border(),
                    Btn("↓", () => Change(() => Session.StepLayers(false)), "한 단계 뒤로"))
            }
        };
    }

    private sealed class Thumbnail(MainWindow host, string id) : Surface(host)
    {
        protected override void Paint(SKCanvas c, float width, float height)
        {
            c.Clear(SKColor.Parse(Deep));
            if (S.Arranging || !S.Player.Frame.Pose.TryGet(new(id, "sprite"), out var sprite) ||
                sprite.Token is "" or Motion.Solid) return;
            using var image = SKImage.FromBitmap(S.Bitmap(sprite.Token));
            float scale = Math.Min(width / image.Width, height / image.Height);
            float w = image.Width * scale, h = image.Height * scale;
            c.DrawImage(image, SKRect.Create((width - w) / 2, (height - h) / 2, w, h), new SKSamplingOptions(SKFilterMode.Linear));
        }
    }

    private void CancelLayerDrag()
    {
        var held = layerPointer;
        layerPointer = null;
        drop = null;
        held?.Capture(null);
        foreach (var (row, _) in layerRows) row.BorderBrush = Brushes.Transparent;
    }

    private Control LayerRow(string id, Control content)
    {
        var grip = Box(new PathIcon
        {
            Data = StreamGeometry.Parse("M0 0H10V1.5H0Z M0 4H10V5.5H0Z M0 8H10V9.5H0Z"),
            Width = 10, Height = 10, Foreground = Brush(Quiet)
        }, Deep, 2);
        grip.Name = "Grip_" + id;
        grip.Cursor = new Cursor(StandardCursorType.SizeAll);
        ToolTip.SetTip(grip, "위·아래 가장자리로 순서 이동   ·   폴더 가운데로 넣기");
        var row = new Border
        {
            BorderThickness = new Thickness(0, 2), BorderBrush = Brushes.Transparent,
            Child = Line("17,*", grip, content)
        };
        layerRows.Add((row, id));
        grip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed || layerPointer != null) return;
            Session.Player.Pause();
            stage.Focus();
            if (!Session.Includes(id)) Session.Select(id);
            layerPointer = e.Pointer;
            e.Pointer.Capture(grip);
            e.Handled = true;
        };
        grip.PointerMoved += (_, e) =>
        {
            if (e.Pointer != layerPointer) return;
            drop = null;
            foreach (var (item, target) in layerRows)
            {
                item.BorderBrush = Brushes.Transparent;
                item.BorderThickness = new Thickness(0, 2);
                var p = e.GetPosition(item);
                if (!new Rect(item.Bounds.Size).Contains(p) || Session.Includes(target)) continue;
                var layer = Session.Document.Nodes.Single(n => n.Id == target);
                double fraction = p.Y / item.Bounds.Height;
                bool inside = !layer.Rest.ContainsKey("sprite") && fraction is > .28 and < .72;
                var mode = inside ? Insertion.Inside : fraction < .5 ? Insertion.Ahead : Insertion.Behind;
                item.BorderThickness = new Thickness(0, mode == Insertion.Behind ? 0 : inside ? 2 : 4, 0, mode == Insertion.Ahead ? 0 : inside ? 2 : 4);
                item.BorderBrush = Brush(Accent);
                drop = (target, mode);
                string group = inside ? target : Session.Data.Links[target].Group;
                string parent = group == "" ? "장면" : Session.Document.Nodes.Single(n => n.Id == group).Name;
                Notify($"{parent}    /    {layer.Name}   " + (inside ? "안에 넣기" : mode == Insertion.Ahead ? "앞에 놓기" : "뒤에 놓기"));
            }
        };
        grip.PointerReleased += (_, e) =>
        {
            if (e.Pointer != layerPointer) return;
            var placement = drop;
            CancelLayerDrag();
            if (placement is { } p) Change(() => Session.InsertLayers(p.Target, p.Mode));
            else Refresh();
        };
        grip.PointerCaptureLost += (_, _) => { if (layerPointer != null) { CancelLayerDrag(); Refresh(); } };
        return row;
    }
}
