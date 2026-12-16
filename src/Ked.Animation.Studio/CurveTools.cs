using Avalonia.Controls;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class Session
{
    public void SetTangent(Handle handle, bool weight, double value)
    {
        RequireWritable();
        if (Selection.Count != 1 || Key == null || Track?.Curve == null)
            throw new InvalidOperationException("활성 곡선에서 키 하나를 선택하세요.");
        var id = Key.Id;
        var solved = Track.Curve.Build().Keys.Single(k => k.Input == Key.Input);
        double slope = handle == Handle.In ? solved.InSlope : solved.OutSlope;
        double distance = handle == Handle.In ? solved.InWeight : solved.OutWeight;
        if (!double.IsFinite(value) || (weight && (value <= 0 || value > 1)))
            throw new InvalidOperationException("가중치는 0보다 크고 1 이하여야 합니다.");
        EditMotion(d => d.Track(NodeId, Property)!.Curve!.Keys.Single(k => k.Id == id)
            .SetHandle(handle, weight ? slope : value, weight ? value : distance));
    }
}

internal sealed partial class MainWindow
{
    private Control curveTools = null!;
    private Button reference = null!;
    private TextBlock curveHint = null!;
    private TextBox inSlope = null!, inWeight = null!, outSlope = null!, outWeight = null!;

    private Control CurveBar()
    {
        reference = Btn("기준 고정", () => Change(timeline.ToggleReference),
            "현재 곡선을 편집 전 모습으로 고정합니다. 원본이나 배치에 기록되지 않습니다.");
        curveHint = Label("", Quiet, 12);
        TextBox Value(string id, Handle side, bool weight)
        {
            var field = Field("", text => Session.SetTangent(side, weight, Parse(text)), true);
            field.Name = id;
            field.Width = weight ? 66 : 85;
            ToolTip.SetTip(field, weight ? "해당 키 간격에 대한 길이 비율 (0 초과, 1 이하)" : "초당 값 변화량");
            return field;
        }
        inSlope = Value("InSlope", Handle.In, false);
        inWeight = Value("InWeight", Handle.In, true);
        outSlope = Value("OutSlope", Handle.Out, false);
        outWeight = Value("OutWeight", Handle.Out, true);
        var bar = Box(Line("100,16,*,Auto", reference, new Border(), curveHint,
            Across(Label("진입 기울기", Quiet, 12), inSlope, Label("가중치", Quiet, 12), inWeight,
                Label("      진출 기울기", Quiet, 12), outSlope, Label("가중치", Quiet, 12), outWeight)), SurfaceColor);
        bar.Height = 36;
        return bar;
    }

    private void UpdateCurveBar()
    {
        curveTools.IsVisible = timeline.Graph;
        if (!timeline.Graph) return;
        var s = Session;
        reference.Content = timeline.Reference != null ? "기준 해제" : "기준 고정";
        Highlight(reference, timeline.Reference != null);
        reference.IsEnabled = timeline.Reference != null || s.Track?.Curve != null;
        var labels = timeline.Reference == null ? "" : $"기준  {timeline.Reference.Label}    ·    ";
        curveHint.Text = labels + (s.Key == null || s.Selection.Count != 1 ? "키 하나를 선택해 수치 편집" :
            s.Key.Linked ? "접선 연결  ·  양쪽 기울기 변경" : "접선 분리  ·  한쪽씩 변경");
        var curve = s.Track?.Curve?.Build();
        var key = s.Key;
        bool edit = key != null && curve != null && s.Selection.Count == 1 && !s.ReadOnly && !s.Player.Playing;
        int i = edit ? curve!.Keys.ToList().FindIndex(k => k.Input == key!.Input) : -1;
        bool incoming = i > 0 && curve!.Keys[i - 1].Mode == Interpolation.Cubic;
        bool outgoing = i >= 0 && i + 1 < curve!.Keys.Count && curve.Keys[i].Mode == Interpolation.Cubic;
        void Fill(TextBox box, bool enabled, double value)
        {
            box.IsEnabled = enabled;
            if (!box.IsFocused) box.Text = enabled ? value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) : "";
        }
        var k = i >= 0 ? curve!.Keys[i] : default;
        Fill(inSlope, incoming, incoming ? k!.InSlope : 0);
        Fill(inWeight, incoming, incoming ? k!.InWeight : 0);
        Fill(outSlope, outgoing, outgoing ? k!.OutSlope : 0);
        Fill(outWeight, outgoing, outgoing ? k!.OutWeight : 0);
    }
}
