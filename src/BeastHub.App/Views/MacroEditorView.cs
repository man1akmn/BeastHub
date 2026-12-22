using static BeastHub.App.UI;

namespace BeastHub.App;

internal sealed record MacroRow(MacrosViewModel Vm, MacroActionViewModel Action, MacroEditorView View);

/// <summary>Virtualized action row. Only the handle initiates a drag.</summary>
public sealed class MacroActionControl : Border
{
    Point? origin;
    public MacroActionControl()
    {
        DataContextChanged+=(_,_)=>Build();
        AllowDrop=true;
        DragOver+=(_,e)=>
        {
            if(DataContext is MacroRow row && row.View.DragIndex!=null)
            {
                e.Effects=DragDropEffects.Move;
                Background=B("Hover");
                e.Handled=true;
            }
        };
        DragLeave+=(_,_)=>Background=Brushes.Transparent;
        Drop+=(_,e)=>
        {
            Background=Brushes.Transparent;
            if(DataContext is MacroRow row && row.View.DragIndex is int index)
            {
                row.Vm.Editor.Move(index,row.Action.Index);
                e.Handled=true;
            }
        };
    }

    void Build()
    {
        if(DataContext is not MacroRow row){Child=null;return;}
        var vm=row.Vm;
        var a=row.Action.Item;
        var i=row.Action.Index;
        var icon=a.Type switch
        {
            MacroActionType.Delay=>"clock",
            MacroActionType.KeyDown or MacroActionType.KeyUp=>"keyboard",
            _=>"Buttons"
        };
        string value=a.Type switch
        {
            MacroActionType.Delay=>a.Value+vm.T(" мс"," ms"),
            MacroActionType.KeyDown or MacroActionType.KeyUp=>MacroActionViewModel.KeyName(a.Value),
            MacroActionType.MouseDown or MacroActionType.MouseUp=>vm.ButtonName(a.Value),
            MacroActionType.MouseWheel=>(a.Value>0?"↑ +":"↓ ")+a.Value,
            _=>$"X {a.X}   Y {a.Y}"
        };
        var handle=Icon("grip",17,"Muted");
        var grip=Box(handle,2,"Clear",4);
        grip.Cursor=Cursors.SizeAll;
        grip.MouseLeftButtonDown+=(_,e)=>
        {
            origin=e.GetPosition(grip);
            grip.CaptureMouse();
            e.Handled=true;
        };
        grip.MouseLeftButtonUp+=(_,_)=>{ origin=null; grip.ReleaseMouseCapture(); };
        grip.MouseMove+=(_,e)=>
        {
            if(e.LeftButton!=MouseButtonState.Pressed){origin=null;grip.ReleaseMouseCapture();return;}
            if(origin==null || (e.GetPosition(grip)-origin.Value).Length<5) return;
            origin=null;
            grip.ReleaseMouseCapture();
            row.View.DragIndex=i;
            try { DragDrop.DoDragDrop(grip,new DataObject("BeastHub.LocalAction",i),DragDropEffects.Move); }
            finally { row.View.DragIndex=null; }
        };
        var copy=Tool("copy",vm.T("Дублировать действие","Duplicate step"),()=>row.View.Edit(()=>vm.Editor.Duplicate(i)));
        var remove=Tool("close",vm.T("Удалить действие","Remove step"),()=>vm.Editor.Remove(i));
        copy.Padding=remove.Padding=new Thickness(4);
        var label=Text(vm.ActionName(a.Type),12,"Soft");
        label.TextTrimming=TextTrimming.CharacterEllipsis;
        label.TextWrapping=TextWrapping.NoWrap;
        var item=Text(value,14,a.Type==MacroActionType.Delay?"Warning":"Ink",true);
        var core=Stack(label,item);
        core.Cursor=Cursors.Hand;
        core.ToolTip=vm.T("Двойной щелчок для изменения","Double-click to edit");
        core.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2){e.Handled=true;row.View.ShowAction(i);}};
        var start=Row(grip,Space(5),Icon(icon,18,a.Type==MacroActionType.Delay?"Muted":"Accent"),Space(8));
        DockPanel.SetDock(start,Dock.Left);
        var line=new DockPanel();
        line.Children.Add(start);
        line.Children.Add(Split(core,Row(copy,remove)));
        Child=line;
        Background=Brushes.Transparent;
    }
}

internal sealed class MacroEditorView : DockPanel
{
    readonly MacrosViewModel vm;
    readonly Window owner;
    readonly MacroEditorViewModel editor;
    internal int? DragIndex { get; set; }
    string T(string ru,string en)=>vm.T(ru,en);
    internal void Edit(Action work)
    {
        try { work(); }
        catch(ArgumentException) { vm.Error("Проверьте значения и лимит 4096 действий.","Check values and the 4096-step limit."); }
    }
    internal void ShowAction(int? index=null)
    {
        var old=index is int i?editor.Rows.ElementAt(i).Item:null;
        if(MacroDialogs.Edit(owner,vm,old) is not { } item)return;
        Edit(()=>{if(index is int pos)editor.Replace(pos,item);else editor.Add(item);});
    }
    public MacroEditorView(MacrosViewModel vm,Window owner)
    {
        this.vm=vm;
        this.owner=owner;
        editor=vm.Editor;
        if(editor.Source==null)
        {
            var empty=Stack(Icon("Macros",48,"Accent"),Space(0,20),
                Text(T("Соберите последовательность","Build a sequence"),19,"Ink",true,10),
                Text(T("Создайте макрос, затем запишите ввод или добавьте действия вручную.",
                    "Create a macro to record input or add individual steps."),14,"Soft",false,20),
                Primary(T("+  Создать макрос","+  New macro"),async ()=>await vm.Create(false)));
            empty.VerticalAlignment=VerticalAlignment.Center;
            empty.Margin=new Thickness(10);
            Children.Add(empty);
            return;
        }
        var name=new TextBox {Tag="macroName",Text=editor.Name,MaxLength=MacroValidator.MaxNameLength,FontSize=17,FontWeight=FontWeights.SemiBold,
            ToolTip=T("Название макроса","Macro name")};
        name.TextChanged+=(_,_)=>editor.Name=name.Text;
        var add=Btn(Row(Icon("plus",14,"Accent"),Space(4),Text(T("Действие","Add step"),13,"Ink",true)),()=>ShowAction(),pad:7);
        var rec=Btn(Row(Text("●",15,"Error"),Space(6),Text(T("Запись","Record"),13,"Ink",true)),
            ()=>MacroDialogs.Record(owner,vm),pad:8);
        rec.IsEnabled=!vm.Playing && editor.Count<MacroValidator.MaxActions;
        rec.ToolTip=T("Начать запись в отдельном окне","Start recording in a dedicated window");
        var undo=Tool("undo",T("Отменить","Undo"),editor.Undo);
        var redo=Tool("redo",T("Повторить","Redo"),editor.Redo);
        undo.IsEnabled=editor.CanUndo; redo.IsEnabled=editor.CanRedo;
        undo.Padding=redo.Padding=new Thickness(4,8,4,8);
        var stats=Text(T($"Действия · {editor.Count}",$"Steps · {editor.Count}"),12,"Muted",true);
        var duration=Text(editor.DurationMs+T(" мс"," ms"),12,"Soft",true);
        var top=Stack(name,Space(0,12),Split(Row(rec,Space(5),add),Row(undo,redo)),Space(0,15),Split(stats,duration),Space(0,8));
        DockPanel.SetDock(top,Dock.Top);
        Children.Add(top);
        var numbers=editor.Rows.Select(a=>new MacroRow(vm,a,this)).ToArray();
        var list=new ListBox { ItemsSource=numbers, SelectedIndex=editor.Index,
            ItemTemplate=(DataTemplate)FindResource("MacroRow"),ItemContainerStyle=(Style)FindResource("MacroItem"),
            Background=Brushes.Transparent, BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch };
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(list,true);
        VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
        var edit=Tool("edit",T("Изменить","Edit"),()=>ShowAction(editor.Index));
        var up=Tool("up",T("Вверх","Move up"),()=>editor.Move(editor.Index,editor.Index-1));
        var down=Tool("down",T("Вниз","Move down"),()=>editor.Move(editor.Index,editor.Index+1));
        var clear=Tool("trash",T("Очистить","Clear"),editor.Clear,"Error");
        var delay=Tool("clock",T("Общая задержка","Uniform delay"),()=>
        {
            if(MacroDialogs.Edit(owner,vm,new(MacroActionType.Delay,100),true) is { } a)Edit(()=>editor.Equalize(a.Value));
        });
        void Select()
        {
            editor.Index=list.SelectedIndex;
            up.IsEnabled=editor.Index>0;
            down.IsEnabled=editor.Index>=0 && editor.Index<editor.Count-1;
            edit.IsEnabled=editor.Index>=0;
            delay.IsEnabled=clear.IsEnabled=editor.Count>0;
        }
        Select();
        list.SelectionChanged+=(_,_)=>Select();
        list.PreviewKeyDown+=(_,e)=>
        {
            if(editor.Selected!=null && e.Key==Key.Delete) { e.Handled=true;editor.Remove(editor.Index); }
            else if(editor.Selected!=null && e.Key==Key.Enter) { e.Handled=true;ShowAction(editor.Index); }
        };
        if(list.SelectedItem!=null)list.Loaded+=(_,_)=>list.ScrollIntoView(list.SelectedItem);
        var bottom=Strip([edit,up,down,delay,clear],2);
        bottom.Margin=new Thickness(0,8,0,0);
        DockPanel.SetDock(bottom,Dock.Bottom);
        Children.Add(bottom);
        if(numbers.Length==0)
        {
            var blank=Stack(Icon("keyboard",35,"Muted"),Space(0,16),Text(T("Начните запись или добавьте первое действие.",
                "Start a recording or add your first step."),14,"Soft"));
            blank.VerticalAlignment=VerticalAlignment.Center;
            blank.Margin=new Thickness(18);
            Children.Add(blank);
        }
        else Children.Add(list);
    }
}
