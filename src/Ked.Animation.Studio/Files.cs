using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private static readonly FilePickerFileType ProjectFile = new("KED Motion") { Patterns = ["*.kedmotion"] };
    private static readonly FilePickerFileType UnityFile = new("Unity Motion") { Patterns = ["*.json"] };
    private static readonly FilePickerFileType PictureFile = new("PNG") { Patterns = ["*.png"] };
    private bool allowClose, confirming;

    private async Task<string?> Pick(FilePickerFileType type)
    {
        Session.Player.Pause();
        Sample();
        var files = await StorageProvider.OpenFilePickerAsync(new() { FileTypeFilter = [type], AllowMultiple = false });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task<string?> Destination(bool export, bool screenOnly = false)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new()
        {
            SuggestedFileName = name + (screenOnly ? "-Screen" : "") + (export ? ".motion.json" : ".kedmotion"),
            FileTypeChoices = [export ? UnityFile : ProjectFile],
            DefaultExtension = export ? "json" : "kedmotion",
            ShowOverwritePrompt = true
        });
        var path = file?.TryGetLocalPath();
        if (path != null && !path.EndsWith(export ? ".json" : ".kedmotion", StringComparison.OrdinalIgnoreCase))
            throw new IOException(export ? ".json으로 저장하세요." : ".kedmotion으로 저장하세요.");
        return path;
    }

    private async Task<bool> Save(bool saveAs = false)
    {
        try
        {
            Session.Player.Pause();
            var path = !saveAs && Session.Path != null ? Session.Path : await Destination(false);
            if (path == null) return false;
            Session.Save(path);
            name = Path.GetFileNameWithoutExtension(path);
            Refresh();
            Notify("저장 완료   ·   " + path);
            return true;
        }
        catch (Exception ex) { Notify(ex.Message, true); return false; }
    }

    private async Task Export(bool screenOnly = false)
    {
        try
        {
            Session.Player.Pause();
            Sample();
            if (Session.Data.Arrangement?.Screen?.Warning is { } warning) throw new InvalidDataException(warning);
            if (!screenOnly && Session.Warning is { } message)
            {
                var dialog = new Window
                {
                    Title = "전환 마커 확인",
                    Width = 560,
                    Height = 170,
                    CanResize = false,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    FontFamily = FontFamily
                };
                dialog.Content = Box(Rows("*,50", Label(message, Orange, 13, true),
                    Across(Btn("편집으로 돌아가기", () => dialog.Close(false), null, Accent, Deep),
                        Btn("그대로 내보내기", () => dialog.Close(true)))), SurfaceColor, 22, 12);
                if (!await dialog.ShowDialog<bool>(this)) return;
            }
            var path = await Destination(true, screenOnly);
            if (path == null) return;
            MotionFile.Write(path, MotionFile.Export(Session.Document, Session.Pictures, Session.Data, screenOnly));
            Notify("Unity 내보내기 완료   ·   " + path);
        }
        catch (Exception ex) { Notify(ex.Message, true); }
    }

    private async Task Open()
    {
        try
        {
            var path = await Pick(ProjectFile);
            if (path == null || !await MayLeave()) return;
            OpenProject(path);
        }
        catch (Exception ex) { Notify(ex.Message, true); }
    }

    // Construct the complete replacement first so a corrupt file leaves the working session intact.
    internal void OpenProject(string path)
    {
        var (d, bank, data) = MotionFile.Read(File.ReadAllBytes(path));
        Session next;
        try { next = new Session(d, bank, path, data); }
        catch { bank.Dispose(); throw; }
        Switch(next, Path.GetFileNameWithoutExtension(path));
    }

    private async Task PickSprite(PictureEdit edit = PictureEdit.Shot)
    {
        Session.Player.Pause();
        Sample();
        var thumbnails = new List<Avalonia.Media.Imaging.Bitmap>();
        try
        {
            var window = new Window
            {
                Title = edit == PictureEdit.Key ? "현재 원본 시각에 이미지 키 기록" : "그림 선택",
                Width = 540,
                Height = 400,
                FontFamily = FontFamily,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var grid = new WrapPanel();
            foreach (var id in Session.ImageIds.Prepend(Motion.Solid))
            {
                var button = Btn("", () => window.Close(id), id == Motion.Solid ? "단색" : id);
                button.Width = 112;
                button.Height = 98;
                button.Margin = new Thickness(3);
                Highlight(button, id == (edit == PictureEdit.Detail ?
                    Session.Player.Frame.Pose[new(Session.CurrentShot.Target(Session.Data.Arrangement!.DetailSlot!), "sprite")].Token :
                    Session.Arranging ? Session.ShotPicture : Session.Sprite));
                if (id == Motion.Solid) button.Content = "단색";
                else
                {
                    var picture = Session.Pictures[Session.SourceOf(id).Hash];
                    using var stream = new MemoryStream(picture.Png);
                    var thumb = picture.Bitmap.Width >= picture.Bitmap.Height
                        ? Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, 128)
                        : Avalonia.Media.Imaging.Bitmap.DecodeToHeight(stream, 128);
                    thumbnails.Add(thumb);
                    var image = new Image { Source = thumb, Width = 90, Height = 64 };
                    button.Content = Rows("66,18", image,
                        Label($"{picture.Bitmap.Width} × {picture.Bitmap.Height}", Quiet, 11));
                }
                grid.Children.Add(button);
            }
            window.Content = Box(Rows("34,*", Label("그림을 고르면 현재 이미지가 바뀝니다."), new ScrollViewer { Content = grid }), SurfaceColor, 16, 8);
            var selected = await window.ShowDialog<string?>(this);
            if (selected != null) Change(() => Session.ApplyPicture(selected, edit));
        }
        catch (Exception ex) { Notify(ex.Message, true); }
        finally { foreach (var thumb in thumbnails) thumb.Dispose(); }
    }

    private async Task<string?> PickPng()
    {
        var path = await Pick(PictureFile);
        if (path != null && new FileInfo(path).Length > PictureBank.Limit)
            throw new IOException("PNG는 64 MB까지 가져올 수 있습니다.");
        return path;
    }

    private async Task Import(PictureEdit edit)
    {
        try
        {
            if (edit is PictureEdit.Default or PictureEdit.Key) Session.RequireWritable();
            var path = await PickPng();
            if (path == null) return;
            var hash = Session.Pictures.Add(File.ReadAllBytes(path));
            Session.ImportPicture(hash, path, edit);
            Refresh();
            Notify("그림을 가져왔습니다.   " + Path.GetFileName(path));
        }
        catch (Exception ex) { Notify(ex.Message, true); }
    }

    private async Task Replace(bool example, bool rig = false)
    {
        if (!await MayLeave()) return;
        Switch(example ? Demo.Create(rig) : new Session(Motion.New(), new()), rig ? "Golden Hour Rig" : example ? "Golden Hour" : "새 모션");
    }

    internal void Switch(Session next, string title)
    {
        var previous = Session;
        Session = next;
        EditingScreen = false;
        placementTab = bandIndex = 0;
        bandOwner = null;
        shots.SlipMode = false;
        trackInspector.Offset = default;
        name = title;
        treeMode = next.Data.Adjustments.Count > 0 ? 4 : next.Data.Guides.Count == 0 ? 1 : 0;
        rigInput = null;
        openSections.Remove("리그 · 사용자 속성");
        if (next.Document.Nodes.Any(n => n.Rest.Keys.Any(Motion.IsCustom)) ||
            next.Document.Rules.Any(r => !MotionPath.IsPathRule(r))) openSections.Add("리그 · 사용자 속성");
        search.Text = "";
        setName = "";
        ResetPicker();
        stage.ResetReferences();
        editingPoint = null;
        openSections.Remove("모션 경로");
        if (next.Document.Rules.Any(MotionPath.IsPathRule)) openSections.Add("모션 경로");
        stage.Fit();
        timeline.Fit();
        timeline.Graph = timeline.Compare = false;
        timeline.ClearReference();
        stage.Ghosts = stage.Trail = stage.SelectionPinned = false;
        stage.Mode = Stage.Tool.Free;
        stage.Guides = timeline.PinTime = true;
        Refresh();
        previous.Dispose();
        Notify(title + "   ·   편집 준비 완료");
    }

    private async Task<bool> MayLeave()
    {
        Session.Player.Pause();
        if (!Session.Dirty) return true;
        if (confirming) return false;
        confirming = true;
        try
        {
            var dialog = new Window
            {
                Title = "KED Motion Studio",
                Width = 440,
                Height = 160,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                FontFamily = FontFamily
            };
            dialog.Content = Box(Rows("*,52", Label("변경 사항을 저장하시겠습니까?", Ink, 16, true),
                Across(Btn("저장", () => dialog.Close(1), null, Accent, Deep),
                    Btn("저장하지 않음", () => dialog.Close(2)), Btn("취소", () => dialog.Close(0)))), SurfaceColor, 24, 16);
            int answer = await dialog.ShowDialog<int>(this);
            return answer == 2 || answer == 1 && await Save();
        }
        finally { confirming = false; }
    }

    private async void ClosingWindow(object? sender, WindowClosingEventArgs e)
    {
        if (allowClose) return;
        if (FocusManager?.GetFocusedElement() is TextBox) FocusEditor();
        if (!Session.Dirty) return;
        e.Cancel = true;
        if (!await MayLeave()) return;
        allowClose = true;
        Close();
    }
}
