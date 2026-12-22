namespace BeastHub.Core;

public sealed class MacroSequence
{
    readonly List<MacroAction[]> past = [];
    readonly Stack<MacroAction[]> future = new();
    MacroAction[] items = [];
    public IReadOnlyList<MacroAction> Items => items;
    public long DurationMs => items.Where(a => a.Type == MacroActionType.Delay).Sum(a => (long)a.Value);
    public bool CanUndo => past.Count != 0;
    public bool CanRedo => future.Count != 0;

    public void Reset(IEnumerable<MacroAction> source)
    {
        items = source.ToArray();
        past.Clear();
        future.Clear();
    }

    void Change(List<MacroAction> next)
    {
        if (next.Count > MacroValidator.MaxActions) throw new ArgumentOutOfRangeException(nameof(next));
        if (next.SequenceEqual(items)) return;
        past.Add(items);
        if (past.Count > 64) past.RemoveAt(0);
        future.Clear();
        items = next.ToArray();
    }

    public void Insert(int at, params MacroAction[] actions)
    {
        foreach (var a in actions) MacroValidator.Validate(a);
        var next = items.ToList();
        next.InsertRange(at,actions);
        Change(next);
    }
    public void Update(int at, MacroAction item)
    {
        MacroValidator.Validate(item);
        var next = items.ToList();
        next[at] = item;
        Change(next);
    }
    public void Delete(int at)
    {
        var next = items.ToList();
        next.RemoveAt(at);
        Change(next);
    }
    public void Move(int from, int to)
    {
        var next = items.ToList();
        next.RemoveAt(from);
        next.Insert(to,items[from]);
        Change(next);
    }
    public void Duplicate(int at) => Insert(at+1,items[at]);
    public void Clear() => Change([]);
    public void Equalize(int milliseconds)
    {
        var delay = new MacroAction(MacroActionType.Delay,milliseconds);
        MacroValidator.Validate(delay);
        var next = new List<MacroAction>();
        foreach (var item in items)
        {
            if (item.Type == MacroActionType.Delay) continue;
            if (next.Count != 0 && milliseconds > 0) next.Add(delay);
            next.Add(item);
        }
        if (next.Count == 0 && items.Length != 0) next.Add(delay);
        Change(next);
    }

    public void Undo()
    {
        if (!CanUndo) return;
        future.Push(items);
        items = past[^1];
        past.RemoveAt(past.Count - 1);
    }
    public void Redo()
    {
        if (!CanRedo) return;
        past.Add(items);
        items = future.Pop();
    }
}
