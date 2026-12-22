using System.Runtime.InteropServices;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using static BeastHub.App.UI;

namespace BeastHub.App;

internal static class MacroDialogs
{
    internal static Button Picker(string label, IEnumerable<(string Name,Action Select)> choices)
    {
        var title=Text(label,13,"Ink",true);
        title.TextWrapping=TextWrapping.NoWrap;
        title.TextTrimming=TextTrimming.CharacterEllipsis;
        var b=Btn(Split(title,Icon("down",15)),()=>{},"Base",pad:10);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        b.ToolTip=label;
        AutomationProperties.SetName(b,label);
        b.Click+=(_,_) =>
        {
            var popup=new Popup { PlacementTarget=b,Placement=PlacementMode.Bottom,StaysOpen=false, AllowsTransparency=true,
                PopupAnimation=PopupAnimation.Fade,VerticalOffset=3 };
            var list=Stack();
            foreach(var option in choices)
            {
                var t=Text(option.Name,13,option.Name==label?"Accent":"Ink");
                var choice=Btn(t,()=>{popup.IsOpen=false; option.Select();},option.Name==label?"Selection":"Clear",pad:10);
                choice.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                list.Children.Add(choice);
            }
            var overlay=Box(new ScrollViewer {Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto, MaxHeight=245},5,"Side",11);
            overlay.Width=Math.Max(196,b.ActualWidth);
            overlay.BorderThickness=new Thickness(1);
            overlay.BorderBrush=B("Line");
            overlay.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)popup.IsOpen=false;};
            popup.Child=overlay;
            popup.IsOpen=true;
            if(list.Children.Count!=0) list.Children[0].Focus();
        };
        return b;
    }

    static Window Dialog(Window owner,string title,double width)=>new()
    {
        Title=title, Owner=owner, WindowStartupLocation=WindowStartupLocation.CenterOwner,
        SizeToContent=SizeToContent.Height, Width=width, ShowInTaskbar=false, ResizeMode=ResizeMode.NoResize,
        Style=(Style)Application.Current.FindResource(typeof(Window))
    };

    internal static MacroAction? Edit(Window owner,MacrosViewModel vm,MacroAction? initial=null,bool uniform=false)
    {
        string T(string ru,string en)=>vm.T(ru,en);
        var title=uniform?T("Интервал между действиями","Time between actions"):initial==null?
            T("Добавить действие","Add action"):T("Изменить действие","Edit action");
        var dialog=Dialog(owner,title,446);
        var root=Stack(Text(title,20,"Ink",true,16));
        var form=Stack();
        var error=Text("",13,"Error");
        var type=initial?.Type??MacroActionType.KeyDown;
        var code=initial?.Value??0;
        var first=new TextBox();
        var second=new TextBox();
        string Number(int n)=>n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        MacroAction? result=null;

        void Fields()
        {
            error.Text="";
            if(first.Parent is Panel panel)panel.Children.Remove(first);
            if(second.Parent is Panel other)other.Children.Remove(second);
            form.Children.Clear();
            if(!uniform)
            {
                var types=Enum.GetValues<MacroActionType>().Where(a=>a!=MacroActionType.MouseMove ||
                    vm.Editor.Movement || initial?.Type==MacroActionType.MouseMove);
                form.Children.Add(Picker(vm.ActionName(type),types.Select(t=>(vm.ActionName(t),(Action)(()=>
                {
                    if(t==type)return;
                    bool key=type is MacroActionType.KeyDown or MacroActionType.KeyUp;
                    bool click=type is MacroActionType.MouseDown or MacroActionType.MouseUp;
                    type=t;
                    code=t switch
                    {
                        MacroActionType.MouseWheel=>120, MacroActionType.Delay=>100,
                        MacroActionType.KeyDown or MacroActionType.KeyUp when key=>code,
                        MacroActionType.MouseDown or MacroActionType.MouseUp when click=>code,
                        _=>0
                    };
                    Fields();
                })))));
                form.Children.Add(Space(0,12));
            }
            switch(type)
            {
                case MacroActionType.KeyDown: case MacroActionType.KeyUp:
                    first.Text=code==0?T("Нажмите клавишу…","Press a key…"):MacroActionViewModel.KeyName(code);
                    first.IsReadOnly=true;
                    form.Children.Add(first);
                    dialog.Dispatcher.InvokeAsync(()=>first.Focus());
                    break;
                case MacroActionType.MouseDown: case MacroActionType.MouseUp:
                    form.Children.Add(Picker(vm.ButtonName(code),Enumerable.Range(0,5).Select(i=>
                        (vm.ButtonName(i),(Action)(()=> { code=i; Fields(); })))));
                    break;
                case MacroActionType.MouseMove:
                    first.IsReadOnly=false;
                    first.Text=Number(initial?.X??0);
                    second.Text=Number(initial?.Y??0);
                    form.Children.Add(Text(T("Смещение X и Y","Relative X and Y"),13,"Soft",false,6));
                    form.Children.Add(Strip([first,second]));
                    break;
                default:
                    first.IsReadOnly=false;
                    first.Text=Number(code);
                    form.Children.Add(Text(type==MacroActionType.MouseWheel?
                        T("Вверх +120, вниз −120 за один шаг","Up +120, down −120 per notch"):
                        T("Задержка от 0 до 60 000 мс","Delay from 0 to 60,000 ms"),13,"Soft",false,6));
                    form.Children.Add(first);
                    break;
            }
        }
        first.PreviewKeyDown+=(_,e)=>
        {
            if(type is not (MacroActionType.KeyDown or MacroActionType.KeyUp))return;
            e.Handled=true;
            int vk=KeyInterop.VirtualKeyFromKey(e.Key==Key.System?e.SystemKey:e.Key);
            if(!MacroValidator.IsKey(vk)) {error.Text=T("Клавиша недоступна","Unsupported key");return;}
            code=vk;
            first.Text=MacroActionViewModel.KeyName(vk);
            error.Text="";
        };
        Fields();
        void Submit()
        {
            int value=code,x=0,y=0;
            bool valid=type switch
            {
                MacroActionType.MouseMove=>int.TryParse(first.Text,out x)&&int.TryParse(second.Text,out y),
                MacroActionType.MouseWheel or MacroActionType.Delay=>int.TryParse(first.Text,out value),
                _=>true
            };
            var action=new MacroAction(type,type==MacroActionType.MouseMove?0:value,x,y);
            try { MacroValidator.Validate(action); }
            catch(ArgumentException) { valid=false; }
            if(!valid) {error.Text=T("Проверьте значение действия","Check action value");return;}
            result=action;
            dialog.DialogResult=true;
        }
        root.Children.Add(form);
        root.Children.Add(error);
        root.Children.Add(Space(0,20));
        root.Children.Add(Strip([Btn(T("Отмена","Cancel"),dialog.Close),Primary(T("Готово","Done"),Submit)]));
        dialog.Content=Box(root,24);
        dialog.ShowDialog();
        return result;
    }

    internal static void Record(Window owner,MacrosViewModel vm)
    {
        string T(string ru,string en)=>vm.T(ru,en);
        var dialog=Dialog(owner,T("Запись макроса","Record macro"),530);
        var warning=Text(T("Не вводите пароли и конфиденциальные данные. Записываются клавиши в этом окне и события мыши в области ниже.",
            "Do not enter passwords or sensitive data. This window records keys and mouse events inside the area below."),14,"Warning",false,15);
        var counter=Text("",14,"Soft",true);
        var indicator=Text(T("●   ИДЁТ ЗАПИСЬ","●   RECORDING"),17,"Error",true);
        var prompt=Text(T("Нажимайте клавиши и кнопки мыши здесь","Press keys and mouse buttons here"),16,"Ink",true);
        prompt.TextAlignment=TextAlignment.Center;
        var pad=Box(prompt,16,"Side",10,14);
        pad.Height=150;
        pad.Focusable=true;
        pad.BorderThickness=new Thickness(1);
        pad.BorderBrush=B("Line");
        bool started=false,done=false;
        var recorder=vm.Recorder;
        Point? previous=null;
        void End()
        {
            if(done || !started)return;
            done=true;
            dialog.DialogResult=true;
        }
        var stop=Btn(T("Остановить запись","Stop recording"),End,"Error","Base");
        dialog.Content=Box(Stack(Split(indicator,counter),Space(0,12),warning,pad,stop),24);
        void Counter()=>counter.Text=recorder.Count+" / "+(MacroValidator.MaxActions-vm.Editor.Count);
        bool Input(MacroAction action)
        {
            if(!started || done || !dialog.IsActive || Synthetic()) return false;
            bool accepted=recorder.Capture(action);
            if(accepted) Counter();
            if(!recorder.IsRecording)
            {
                vm.Error("Достигнут лимит. Запись остановлена.","Limit reached. Recording stopped.");
                End();
            }
            return accepted;
        }
        void KeyEvent(KeyEventArgs e,bool down)
        {
            e.Handled=true;
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            if(!e.IsRepeat) Input(new(down?MacroActionType.KeyDown:MacroActionType.KeyUp,KeyInterop.VirtualKeyFromKey(key)));
        }
        static int MouseCode(MouseButton button)=>button switch
        {
            MouseButton.Left=>0,MouseButton.Right=>1,MouseButton.Middle=>2,MouseButton.XButton1=>3,_=>4
        };
        dialog.PreviewKeyDown+=(_,e)=>KeyEvent(e,true);
        dialog.PreviewKeyUp+=(_,e)=>KeyEvent(e,false);
        pad.PreviewMouseDown+=(_,e)=>{e.Handled=true;Input(new(MacroActionType.MouseDown,MouseCode(e.ChangedButton)));};
        pad.PreviewMouseUp+=(_,e)=>{e.Handled=true;Input(new(MacroActionType.MouseUp,MouseCode(e.ChangedButton)));};
        pad.PreviewMouseWheel+=(_,e)=>{e.Handled=true;Input(new(MacroActionType.MouseWheel,e.Delta));};
        pad.MouseLeave+=(_,_)=>previous=null;
        pad.MouseMove+=(_,e)=>
        {
            if(!vm.Editor.Movement || Synthetic()) return;
            var current=pad.PointToScreen(e.GetPosition(pad));
            if(previous==null || Input(new(MacroActionType.MouseMove,0,(int)(current.X-previous.Value.X),(int)(current.Y-previous.Value.Y))))
                previous=current;
        };
        dialog.ContentRendered+=(_,_)=>
        {
            if(!dialog.IsActive || !vm.StartRecording()) {dialog.Close();return;}
            started=true;
            pad.Focus();
            Counter();
        };
        dialog.Deactivated+=(_,_)=>End();
        dialog.Closing+=(_,_)=>done=true;
        vm.EndRecording+=End;
        try { dialog.ShowDialog(); }
        finally
        {
            vm.EndRecording-=End;
            if(started) vm.FinishRecording(dialog.DialogResult==true);
        }
    }

    // Only check the source of messages already delivered to the visible recording dialog.
    [StructLayout(LayoutKind.Sequential)] struct Source { public int Device; public int Origin; }
    [DllImport("user32.dll")] static extern nint GetMessageExtraInfo();
    [DllImport("user32.dll")] static extern bool GetCurrentInputMessageSource(out Source source);
    static bool Synthetic()=>unchecked((uint)GetMessageExtraInfo())==WindowsMacroInput.Mark ||
        (GetCurrentInputMessageSource(out var source) && source.Origin==2);
}
