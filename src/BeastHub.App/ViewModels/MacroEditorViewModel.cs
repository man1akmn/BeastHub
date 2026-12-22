using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BeastHub.App;

public sealed class MacroActionViewModel(int index, MacroAction item)
{
    public int Index => index;
    public MacroAction Item => item;
    public static string KeyName(int vk)
    {
        var key = KeyInterop.KeyFromVirtualKey(vk);
        return key switch
        {
            >= Key.D0 and <= Key.D9 => (vk-48).ToString(),
            Key.Return => "Enter", Key.Back => "Backspace", Key.Escape => "Esc",
            Key.None => $"VK {vk:X2}", _ => key.ToString()
        };
    }
}

public sealed partial class MacroEditorViewModel : ObservableObject
{
    readonly MacroSequence sequence = new();
    Macro? source;
    public Macro? Source => source;
    public string Name { get; set; } = "";
    public string CountText { get; set; } = "2";
    public string GapText { get; set; } = "100";
    public MacroPlaybackMode Mode { get; set; }
    public bool Movement { get; set; }
    public long DurationMs => sequence.DurationMs;
    public int Count => sequence.Items.Count;
    public int Index { get; set; } = -1;
    public bool CanUndo => sequence.CanUndo;
    public bool CanRedo => sequence.CanRedo;
    public bool Dirty => source != null && (Name!=source.Name || CountText!=source.RepeatCount.ToString() ||
        GapText!=source.RepeatDelayMs.ToString() || Mode!=source.Mode || Movement!=source.RecordMovement ||
        !sequence.Items.SequenceEqual(source.Actions));
    public IEnumerable<MacroActionViewModel> Rows => sequence.Items.Select((item,index)=>new MacroActionViewModel(index,item));
    public MacroAction? Selected => Index>=0 && Index<Count ? sequence.Items[Index] : null;
    public event Action? Changed;

    public void Load(Macro? macro)
    {
        source=macro;
        Name=macro?.Name??"";
        Mode=macro?.Mode??MacroPlaybackMode.NoRepeat;
        Movement=macro?.RecordMovement??false;
        CountText=(macro?.RepeatCount??2).ToString();
        GapText=(macro?.RepeatDelayMs??100).ToString();
        sequence.Reset(macro?.Actions??[]);
        Index=Count-1;
    }

    public Macro Snapshot()
    {
        if (source==null || !int.TryParse(CountText,out var count) || !int.TryParse(GapText,out var gap))
            throw new ArgumentException();
        var now=DateTimeOffset.UtcNow;
        var result=source with { Name=Name.Trim(), Actions=sequence.Items.ToArray(), Mode=Mode, RecordMovement=Movement,
            RepeatCount=count, RepeatDelayMs=gap, ModifiedUtc=now<source.CreatedUtc?source.CreatedUtc:now };
        MacroValidator.Validate(result);
        return result;
    }

    void Refresh(int i)
    {
        Index=Math.Clamp(i,-1,Count-1);
        Changed?.Invoke();
    }
    public void Add(MacroAction item) { sequence.Insert(Index+1,item); Refresh(Index+1); }
    public void Append(MacroAction[] items) { if(items.Length>0) { sequence.Insert(Count,items); Refresh(Count-1); } }
    public void Replace(int i,MacroAction item) { sequence.Update(i,item); Refresh(i); }
    public void Remove(int i) { sequence.Delete(i); Refresh(i); }
    public void Duplicate(int i) { sequence.Duplicate(i); Refresh(i+1); }
    public void Move(int from,int to) { sequence.Move(from,to); Refresh(to); }
    public void Equalize(int ms) { sequence.Equalize(ms); Refresh(Index); }
    [RelayCommand] public void Clear() { sequence.Clear(); Refresh(-1); }
    [RelayCommand] public void Undo() { sequence.Undo(); Refresh(Index); }
    [RelayCommand] public void Redo() { sequence.Redo(); Refresh(Index); }
}
