using System.Numerics;
using Ked.Animation.Authoring;

namespace Ked.Animation.Studio;

internal enum AlignmentOp { Left, CenterX, Right, Top, CenterY, Bottom, SpreadX, SpreadY, Match, MatchPivot, MatchAll }

internal sealed partial class Session
{
    private Matrix4x4 World(string? id) => id == null ? Matrix4x4.Identity : player.Frame[id].World;
    private string? Parent(string id) => Document.Nodes.Single(n => n.Id == id).ParentId;
    internal Vector2 Pivot(string id)
    {
        var point = Vector3.Transform(new Vector3(Original(id, "pivot.x"), Original(id, "pivot.y"), Original(id, "pivot.z")), World(id));
        return new(point.X, point.Y);
    }

    internal bool HasSelectedParent(string id)
    {
        for (string? p = Parent(id); p != null; p = Parent(p)) if (Includes(p)) return true;
        return false;
    }

    private static Vector2 ToPlane(Matrix4x4 m, Vector2 delta)
    {
        if (!Matrix3x2.Invert(new Matrix3x2(m.M11, m.M12, m.M21, m.M22, 0, 0), out var inverse))
            throw new InvalidOperationException("축이 겹쳐 화면 좌표를 변환할 수 없습니다.");
        return Vector2.TransformNormal(delta, inverse);
    }

    public void RotateSelection(AnimationDocument d, float degrees)
    {
        RequireAllWritable();
        foreach (string id in SelectedIds.Where(id => !HasSelectedParent(id)))
            ApplyValues(d, id, new Dictionary<string, float> { ["rotation.z"] = Original(id, "rotation.z") + degrees });
    }

    public void ScaleSelection(AnimationDocument d, float x, float y)
    {
        RequireAllWritable();
        foreach (string id in SelectedIds.Where(id => !HasSelectedParent(id)))
        {
            var values = new Dictionary<string, float>();
            if (x != 1) values["scale.x"] = Original(id, "scale.x") * x;
            if (y != 1) values["scale.y"] = Original(id, "scale.y") * y;
            ApplyValues(d, id, values);
        }
    }

    public void MoveSelection(AnimationDocument d, Vector2 delta, bool snap, bool constrainToDrag = false)
    {
        RequireAllWritable();
        if (snap && delta != Vector2.Zero)
        {
            var offset = SnapOffset(Pivot(NodeId) + delta);
            // The allowed axis is already in world space, even for a rotated parent.
            if (constrainToDrag)
            {
                var axis = Vector2.Normalize(delta);
                offset = axis * Vector2.Dot(offset, axis);
            }
            delta += offset;
        }
        foreach (var id in SelectedIds.Where(id => !HasSelectedParent(id))) Move(d, id, delta);
    }

    private Vector2 SnapOffset(Vector2 point)
    {
        bool Visible(string id)
        {
            for (var p = id; p != ""; p = Data.Links[p].Group) if (Hidden.Contains(p)) return false;
            return true;
        }

        var target = new Vector2(MathF.Round(point.X / 10) * 10, MathF.Round(point.Y / 10) * 10);
        float nearest = float.PositiveInfinity;
        foreach (string id in Data.Guides.Keys)
        {
            if (Includes(id) || HasSelectedParent(id) || !Visible(id)) continue;
            var guide = Pivot(id);
            float distance = Vector2.DistanceSquared(point, guide);
            if (distance > 24 * 24 || distance >= nearest) continue;
            target = guide;
            nearest = distance;
        }
        return target - point;
    }

    private void Move(AnimationDocument d, string id, Vector2 delta)
    {
        var diff = ToPlane(World(Parent(id)), delta);
        ApplyValues(d, id, new Dictionary<string, float>
        {
            ["position.x"] = Original(id, "position.x") + diff.X,
            ["position.y"] = Original(id, "position.y") + diff.Y
        });
    }

    public void MovePivot(AnimationDocument d, string id, Vector2 delta)
    {
        var local = player.Frame[id].Local;
        var shift = new Vector3(ToPlane(World(id), delta), 0);
        // Keep T(-pivot) * A * T(pivot + position) fixed at the current time.
        var diff = Vector3.TransformNormal(shift, local) - shift;
        ApplyValues(d, id, new Dictionary<string, float>
        {
            ["pivot.x"] = Original(id, "pivot.x") + shift.X,
            ["pivot.y"] = Original(id, "pivot.y") + shift.Y,
            ["position.x"] = Original(id, "position.x") + diff.X,
            ["position.y"] = Original(id, "position.y") + diff.Y,
            ["position.z"] = Original(id, "position.z") + diff.Z
        });
    }

    private void MatchWorld(AnimationDocument d, string id, Matrix4x4 world, string? parent)
    {
        if (!Matrix4x4.Invert(World(parent), out var inverse))
            throw new InvalidOperationException("배율이 0인 부모에는 월드 변환을 유지할 수 없습니다.");
        var local = world * inverse;
        float sx = MathF.Sqrt(local.M11 * local.M11 + local.M12 * local.M12);
        float sy = MathF.Sqrt(local.M21 * local.M21 + local.M22 * local.M22);
        if (sx < 1e-6f || sy < 1e-6f || MathF.Abs(local.M13) + MathF.Abs(local.M23) + MathF.Abs(local.M31) + MathF.Abs(local.M32) > 1e-5f ||
            MathF.Abs(local.M11 * local.M21 + local.M12 * local.M22) > 1e-5f * sx * sy)
            throw new InvalidOperationException("전단, 3D 기울기 또는 0 배율을 평면 변환으로 보존할 수 없습니다.");
        if (Original(id, "scale.x") < 0) sx = -sx;
        sy = (local.M11 * local.M22 - local.M12 * local.M21) / sx;
        float angle = MathF.Atan2(local.M12 / sx, local.M11 / sx) * 180 / MathF.PI;
        angle += 360 * MathF.Round((Original(id, "rotation.z") - angle) / 360);
        var pivot = new Vector3(Original(id, "pivot.x"), Original(id, "pivot.y"), Original(id, "pivot.z"));
        var position = Vector3.Transform(pivot, local) - pivot;
        var values = new Dictionary<string, float>
        {
            ["position.x"] = position.X,
            ["position.y"] = position.Y,
            ["position.z"] = position.Z,
            ["scale.x"] = sx,
            ["scale.y"] = sy,
            ["scale.z"] = local.M33,
            ["rotation.x"] = 0,
            ["rotation.y"] = 0,
            ["rotation.z"] = angle
        };
        foreach (var (prop, value) in values.ToArray())
            if (Math.Abs(value - Original(id, prop)) < 1e-5f) values.Remove(prop);
        ApplyValues(d, id, values);
    }

    public void Reparent(string? parent, bool keepWorld)
    {
        RequireBase();
        if (parent == Selected.ParentId) return;
        Edit(d =>
        {
            if (keepWorld) MatchWorld(d, NodeId, World(NodeId), parent);
            d.Nodes.Single(n => n.Id == NodeId).ParentId = parent;
        });
    }

    public void Align(AlignmentOp action)
    {
        if (!Multi) throw new InvalidOperationException("대상을 먼저 고른 뒤 Ctrl로 기준 노드를 마지막에 선택하세요.");
        if (SelectedIds.Any(HasSelectedParent))
            throw new InvalidOperationException("정렬할 때는 부모와 자식 중 하나만 선택하세요.");
        bool horizontal = action is AlignmentOp.Left or AlignmentOp.CenterX or AlignmentOp.Right or AlignmentOp.SpreadX;
        float Coordinate(string id)
        {
            var m = World(id);
            if (Data.Guides.ContainsKey(id)) return horizontal ? Pivot(id).X : Pivot(id).Y;
            var r = Presentation.ClipBounds.From(m, Math.Max(0, Original(id, "size.x")), Math.Max(0, Original(id, "size.y")));
            return action switch
            {
                AlignmentOp.Left => r.Left,
                AlignmentOp.Right => r.Right,
                AlignmentOp.Top => r.Top,
                AlignmentOp.Bottom => r.Bottom,
                _ => horizontal ? m.M41 : m.M42
            };
        }
        EditMotion(d =>
        {
            var ids = SelectedIds.OrderBy(Coordinate).ToArray();
            bool spread = action is AlignmentOp.SpreadX or AlignmentOp.SpreadY;
            if (spread && ids.Length < 3) throw new InvalidOperationException("간격을 정리할 노드를 세 개 이상 선택하세요.");
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                if (spread ? i == 0 || i == ids.Length - 1 : id == NodeId) continue;
                if (action == AlignmentOp.MatchAll) MatchWorld(d, id, World(NodeId), Parent(id));
                else if (action == AlignmentOp.MatchPivot) MovePivot(d, id, Pivot(NodeId) - Pivot(id));
                else if (action == AlignmentOp.Match) Move(d, id, Pivot(NodeId) - Pivot(id));
                else
                {
                    float goal = spread ? Coordinate(ids[0]) + (Coordinate(ids[^1]) - Coordinate(ids[0])) * i / (ids.Length - 1) : Coordinate(NodeId);
                    Move(d, id, (horizontal ? Vector2.UnitX : Vector2.UnitY) * (goal - Coordinate(id)));
                }
            }
        });
    }
}
