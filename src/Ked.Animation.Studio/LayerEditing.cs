using Ked.Animation.Authoring;

namespace Ked.Animation.Studio;

internal enum Insertion { Behind, Ahead, Inside }

internal sealed partial class Session
{
    public string? Solo { get; set; }

    private string SelectionGroup()
    {
        RequireAllWritable();
        var group = Data.Links[NodeId].Group;
        if (SelectedIds.Any(id => Data.Links[id].Group != group))
            throw new InvalidOperationException("같은 표시 그룹의 레이어를 선택하세요.");
        return group;
    }

    private NodeDocument[] Ordered(string group) => Document.Nodes.Where(n => Data.Links[n.Id].Group == group)
        .OrderBy(n => Original(n.Id, "drawOrder")).ToArray();

    public void GroupLayers()
    {
        string group = SelectionGroup();
        var front = Ordered(group).Last(n => Includes(n.Id));
        var folder = Motion.Node("새 폴더");
        folder.Rest["drawOrder"] = Original(front.Id, "drawOrder");
        EditScene((d, data) =>
        {
            d.Nodes.Insert(d.Nodes.FindIndex(n => n.Id == front.Id) + 1, folder);
            data.Links.Add(folder.Id, new(group, ""));
            foreach (var id in SelectedIds) data.Links[id] = data.Links[id] with { Group = folder.Id };
        });
        Select(folder.Id);
    }

    public void StepLayers(bool ahead)
    {
        var stack = Ordered(SelectionGroup());
        if (!ahead) Array.Reverse(stack);
        int index = Array.FindLastIndex(stack, n => Includes(n.Id));
        if (index + 1 < stack.Length) InsertLayers(stack[index + 1].Id, ahead ? Insertion.Ahead : Insertion.Behind);
    }

    public void InsertLayers(string target, Insertion position)
    {
        string group = SelectionGroup();
        if (Includes(target) || !Data.Links.ContainsKey(target))
            throw new InvalidOperationException("선택 범위 밖에 놓으세요.");
        bool inside = position == Insertion.Inside;
        if (inside && Document.Nodes.Single(n => n.Id == target).Rest.ContainsKey("sprite"))
            throw new InvalidOperationException("폴더에만 넣을 수 있습니다.");
        string destination = inside ? target : Data.Links[target].Group;
        if (Locked.Contains(destination)) throw new InvalidOperationException("대상 폴더의 잠금을 해제하세요.");
        var order = Ordered(group).Where(n => Includes(n.Id)).Select(n => n.Id).ToArray();
        float value = inside ? Ordered(target).Where(n => !Includes(n.Id)).Select(n => Original(n.Id, "drawOrder"))
            .DefaultIfEmpty(-1).Max() + 1 : Original(target, "drawOrder");
        EditScene((d, data) =>
        {
            // Equal draw orders resolve by document order. Never renumber unrelated or locked siblings.
            var moved = order.Select(id => d.Nodes.Single(n => n.Id == id)).ToList();
            d.Nodes.RemoveAll(n => Includes(n.Id));
            var index = d.Nodes.FindIndex(n => n.Id == target);
            d.Nodes.InsertRange(index + (position == Insertion.Behind ? 0 : 1), moved);
            foreach (var id in order)
            {
                data.Links[id] = data.Links[id] with { Group = destination };
                if (Original(id, "drawOrder") != value)
                    Motion.Set(d, id, "drawOrder", Time, value, d.Track(id, "drawOrder") != null);
            }
        });
    }
}
