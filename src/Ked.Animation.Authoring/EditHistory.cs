namespace Ked.Animation.Authoring;

/// <summary>One transaction per completed gesture. Mutating a rejected draft never invalidates the last preview.</summary>
public sealed class EditHistory
{
    private readonly int capacity;
    private readonly List<string> snapshots = [];
    private int position;

    public EditHistory(AnimationDocument document, int capacity = 100)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity = capacity;
        snapshots.Add(document.Save());
    }

    public AnimationDocument Read() => AnimationDocument.Load(snapshots[position]);
    public bool CanUndo => position != 0;
    public bool CanRedo => position + 1 < snapshots.Count;

    public void Commit(Action<AnimationDocument> edit)
    {
        var draft = Read();
        edit(draft);
        var next = draft.Save();
        if (next == snapshots[position]) return;
        snapshots.RemoveRange(position + 1, snapshots.Count - position - 1);
        snapshots.Add(next);
        if (position == capacity) snapshots.RemoveAt(0);
        else position++;
    }

    public bool Undo()
    {
        if (!CanUndo) return false;
        position--;
        return true;
    }

    public bool Redo()
    {
        if (!CanRedo) return false;
        position++;
        return true;
    }
}
