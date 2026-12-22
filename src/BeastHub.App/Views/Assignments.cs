using static BeastHub.App.UI;

namespace BeastHub.App;

public partial class MainWindow
{
    bool side;
    FrameworkElement Assignments()
    {
        var buttons=Draft.Buttons??MouseSettings.StandardButtons;
        string[] labels=[T("Левая","Left"),T("Правая","Right"),T("Колесо","Wheel"),T("Назад","Back"),T("Вперёд","Forward")];
        string Label(string item) => item switch
        {
            "Dpi"=>T("Следующий DPI","Next DPI"),
            _ when item.StartsWith("Key:")=>item[4..],
            _=>labels[Array.IndexOf(MouseSettings.StandardButtons,item)]
        };
        void Select(int index) { buttonIndex=index; if(index<3) side=false; Render(true); }
        void Assign(string action)
        {
            var next=(string[])buttons.Clone();
            next[buttonIndex]=action;
            if (!next.Contains("Left") || !next.Contains("Right"))
            {
                vm.Message(T("Сначала назначьте основной клик другой кнопке. Нужны оба клика.","Assign this click to another button first. Both left and right clicks are required."),true);
                return;
            }
            vm.Edit(Draft with {Buttons=next});
        }
        var view=Choice(new[]{false,true},side,x=>{side=x; if(x && buttonIndex<3) buttonIndex=3; Render(true);},
            x=>x?T("Сбоку","Side"):T("Сверху","Top"));
        var mouse=new Viewbox { Child=side?MouseArt.Side(buttonIndex,Select):MouseArt.Draw(buttonIndex,Select), Height=328, Margin=new Thickness(10,12,10,20) };
        var detail=Stack(Text(T("Назначения","Assignments"),18,"Ink",true,12));
        foreach(int j in Enumerable.Range(0,5))
        {
            int i=j;
            bool selected=i==buttonIndex;
            var bound=macros.Bound(vm.State.ActiveId,i);
            var action=Text(bound==null?Label(buttons[i]):"▶  "+bound.Name,14,selected?"Accent":"Soft",true);
            action.TextWrapping=TextWrapping.NoWrap;
            action.TextTrimming=TextTrimming.CharacterEllipsis;
            action.ToolTip=Label(buttons[i]);
            action.MaxWidth=140;
            var b=Btn(Split(Text((i+1)+"   "+labels[i]),action),()=>Select(i),selected?"Selection":"Hover",pad:12);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.Margin=new Thickness(0,0,0,5);
            detail.Children.Add(b);
        }
        detail.Children.Add(Space(0,12));
        detail.Children.Add(Text(T("Действие","Action")+"   /   "+labels[buttonIndex],15,"Soft",true,10));
        var wrap=new WrapPanel();
        foreach(var choice in MouseSettings.StandardButtons.Append("Dpi"))
        {
            var selected=choice==buttons[buttonIndex];
            var b=Btn(Label(choice),()=>Assign(choice),selected?"Accent":"Hover",selected?"Base":"Ink",9);
            b.Margin=new Thickness(0,0,5,5);
            wrap.Children.Add(b);
        }
        detail.Children.Add(wrap);
        var keyBox=new TextBox { IsReadOnly=true,Text=T("Нажмите клавишу или сочетание…","Press a key or shortcut…"),
            Cursor=Cursors.Hand, Margin=new Thickness(0,8,0,10) };
        keyBox.PreviewKeyDown+=(_,e)=>
        {
            var k=e.Key==Key.System?e.SystemKey:e.Key;
            if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt) return;
            var mods=Keyboard.Modifiers;
            if (mods.HasFlag(ModifierKeys.Windows) || k==Key.F4 && mods.HasFlag(ModifierKeys.Alt)) return;
            e.Handled=true;
            var name=k switch
            {
                >=Key.A and <=Key.Z or >=Key.F1 and <=Key.F12 => k.ToString(),
                >=Key.D0 and <=Key.D9 => (k-Key.D0).ToString(),
                Key.Return=>"Enter", Key.Escape=>"Escape",Key.Back=>"Backspace",Key.Tab=>"Tab",Key.Space=>"Space",
                _=>""
            };
            if (name=="") { vm.Message(T("Эта клавиша не поддерживается","Key not supported"),true); return; }
            Assign("Key:"+(mods.HasFlag(ModifierKeys.Control)?"Ctrl+":"")+(mods.HasFlag(ModifierKeys.Shift)?"Shift+":"")+
                (mods.HasFlag(ModifierKeys.Alt)?"Alt+":"")+name);
        };
        detail.Children.Add(keyBox);
        detail.Children.Add(Text("Ctrl / Shift / Alt  +  A–Z, 0–9, F1–F12, Enter, Esc, Tab, Space, Backspace",12,"Muted"));
        detail.Children.Add(Space(0,12));
        detail.Children.Add(Split(Text(T("Макросы","Macros"),15,"Ink",true),
            Tool("arrow",T("Открыть редактор","Open editor"),()=>vm.Navigate(Section.Macros))));
        if(buttonIndex<2)
            detail.Children.Add(Text(T("Основные клики защищены. Выберите колесо или боковую кнопку.",
                "Primary clicks are protected. Select a side or middle button."),13,"Muted"));
        else
        {
            var profile=vm.State.ActiveId;
            int index=buttonIndex;
            var current=macros.Bound(profile,index);
            var choices=macros.Library.Macros.Where(m=>m.Actions.Length!=0).Select(m=>
                (m.Name,(Action)(async ()=>
                {
                    if(Ask(T("Назначить макрос для активного профиля? Исходное действие кнопки сохранится.",
                        "Bind macro to the active profile? The original button action stays active.")))
                        await macros.Bind(profile,index,m.Id);
                }))).ToList();
            if(current!=null)choices.Insert(0,(T("Снять назначение","Unbind"),async()=>await macros.Bind(profile,index,null)));
            if(choices.Count>0)
                detail.Children.Add(MacroDialogs.Picker(current?.Name??T("Выбрать макрос","Select macro"),choices));
            else detail.Children.Add(Btn(T("Создать макрос","Create macro"),()=>vm.Navigate(Section.Macros)));
            detail.Children.Add(Text(T("Действует при запущенном Beast Hub и штатной функции кнопки. Основное действие сохраняется.",
                "Requires Beast Hub running and the default button mapping. Original action stays active."),12,"Muted"));
        }
        var illustration=Stack(view,mouse,Text(T("Нажмите на кнопку мыши или выберите её в списке. Оба основных клика должны остаться доступными.",
            "Select a button on the mouse or in the list. Keep both primary clicks available."),13,"Muted",false,17),
            Btn(T("Стандартные назначения","Restore defaults"),()=>vm.Edit(Draft with {Buttons=null})));
        return Stack(Actions(Features.Buttons),Strip([Box(illustration),Box(detail)],14));
    }
}
