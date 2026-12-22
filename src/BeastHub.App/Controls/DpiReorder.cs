using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using static BeastHub.App.UI;

namespace BeastHub.App;

// Keep layout fixed while dragging. Only the render transforms move.
internal sealed class DpiReorder
{
    readonly UniformGrid strip;
    readonly Button[] cards;
    readonly TextBlock[] numbers;
    readonly Border slot;
    readonly TranslateTransform[] offsets;
    readonly Action<int,int,Vector[]> commit;
    int source=-1, target=-1;
    double startX;
    bool dragging;
    internal double Pitch=>strip.ActualWidth/cards.Length;
    internal int Destination=>target;
    internal bool Tracking=>source>=0;

    internal DpiReorder(UniformGrid panel,TextBlock[] numbers,Border slot,Action<int,int,Vector[]> commit,Vector[]? landing,string hint)
    {
        strip=panel;
        this.slot=slot;
        this.numbers=numbers;
        this.commit=commit;
        cards=panel.Children.Cast<Button>().ToArray();
        offsets=cards.Select(_=>new TranslateTransform()).ToArray();
        if(cards.Length<2)return;
        for(int i=0;i<cards.Length;i++)
        {
            int index=i;
            var card=cards[i];
            card.ToolTip=hint;
            card.RenderTransform=offsets[i];
            if(landing!=null)
            {
                if(landing[i].Y<0)
                {
                    Panel.SetZIndex(card,1);
                    card.Loaded+=(_,_)=>card.Focus();
                }
                offsets[i].X=landing[i].X;
                offsets[i].Y=landing[i].Y;
                Slide(i,0);
            }
            card.PreviewMouseLeftButtonDown+=(_,e)=>
            {
                if(Tracking || !strip.CaptureMouse())return;
                e.Handled=true;
                card.Focus();
                Start(index,e.GetPosition(strip).X);
            };
            card.PreviewKeyDown+=(_,e)=>
            {
                if(Tracking && e.Key==Key.Escape){ e.Handled=true; Finish(false); }
                else if(!Tracking && Keyboard.Modifiers==ModifierKeys.Control && e.Key is Key.Left or Key.Right)
                {
                    e.Handled=true;
                    int next=index+(e.Key==Key.Left?-1:1);
                    if(next<0||next>=cards.Length)return;
                    Start(index,(index+.5)*Pitch);
                    Move((next+.5)*Pitch);
                    Finish(true);
                }
            };
        }
        strip.PreviewMouseRightButtonDown+=(_,e)=>{if(Tracking){e.Handled=true;Finish(false);}};
        strip.PreviewMouseMove+=(_,e)=>
        {
            if(!Tracking)return;
            if(e.LeftButton!=MouseButtonState.Pressed)Finish(false);
            else Move(e.GetPosition(strip).X);
        };
        strip.PreviewMouseLeftButtonUp+=(_,e)=>
        {
            if(!Tracking)return;
            e.Handled=true;
            var point=e.GetPosition(strip);
            Move(point.X);
            bool inside=point.Y>=-18 && point.Y<=strip.ActualHeight+18 && point.X>=-18 && point.X<=strip.ActualWidth+18;
            Finish(inside);
        };
        strip.LostMouseCapture+=(_,_)=>Finish(false);
        strip.Unloaded+=(_,_)=>Finish(false);
    }

    internal void Start(int index,double pointerX)
    {
        source=target=index;
        startX=pointerX;
    }

    internal void Move(double pointerX)
    {
        if(!Tracking || Pitch<=0)return;
        double dx=pointerX-startX;
        if(!dragging)
        {
            if(Math.Abs(dx)<SystemParameters.MinimumHorizontalDragDistance)return;
            dragging=true;
            slot.Width=cards[source].ActualWidth;
            slot.Visibility=Visibility.Visible;
            slot.RenderTransform=new TranslateTransform(source*Pitch,0);
            var held=cards[source];
            Panel.SetZIndex(held,10);
            held.BorderBrush=B("Accent");
            held.Effect=new DropShadowEffect { BlurRadius=18,ShadowDepth=6,Opacity=.48 };
            strip.Cursor=Cursors.SizeWE;
            strip.ForceCursor=true;
            Slide(source,0,-6);
            offsets[source].BeginAnimation(TranslateTransform.XProperty,null);
        }
        offsets[source].X=Math.Clamp(dx,-source*Pitch,(cards.Length-1-source)*Pitch);
        int next=Math.Clamp(source+(int)Math.Round(dx/Pitch,MidpointRounding.AwayFromZero),0,cards.Length-1);
        if(next==target)return;
        target=next;
        slot.RenderTransform=new TranslateTransform(target*Pitch,0);
        numbers[source].Text=$"DPI {target+1}";
        for(int i=0;i<cards.Length;i++)
        {
            if(i==source)continue;
            int shift=i>source && i<=target?-1:i<source && i>=target?1:0;
            numbers[i].Text=$"DPI {i+shift+1}";
            Slide(i,shift*Pitch);
        }
    }

    internal void Finish(bool accept)
    {
        if(!Tracking)return;
        int from=source, to=target;
        bool moved=dragging;
        source=target=-1;
        dragging=false;
        if(strip.IsMouseCaptured)strip.ReleaseMouseCapture();
        if(!moved)
        {
            if(accept)cards[from].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return;
        }
        slot.Visibility=Visibility.Collapsed;
        strip.ForceCursor=false;
        strip.Cursor=null;
        cards[from].Effect=null;
        cards[from].BorderBrush=B(cards[from].Background==B("Selection")?"Accent":"Clear");
        Panel.SetZIndex(cards[from],0);
        if(!accept || from==to)
        {
            for(int i=0;i<cards.Length;i++) { numbers[i].Text=$"DPI {i+1}"; Slide(i,0); }
            return;
        }
        // The editor redraws immediately. Carry current positions across the redraw
        // so a quick release halfway through a slide does not cause a visual jump.
        var order=Enumerable.Range(0,cards.Length).ToList();
        order.RemoveAt(from);
        order.Insert(to,from);
        var landing=order.Select((old,index)=>new Vector((old-index)*Pitch+offsets[old].X,offsets[old].Y)).ToArray();
        commit(from,to,landing);
    }

    void Slide(int index,double x,double y=0)
    {
        var offset=offsets[index];
        void Animate(DependencyProperty property,double end)
        {
            double current=(double)offset.GetValue(property);
            offset.BeginAnimation(property,null);
            offset.SetValue(property,end);
            if(!SystemParameters.ClientAreaAnimation || Math.Abs(current-end)<.1)return;
            offset.BeginAnimation(property,new DoubleAnimation(current,end,TimeSpan.FromMilliseconds(165))
            {
                EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut },
                FillBehavior=FillBehavior.Stop
            });
        }
        Animate(TranslateTransform.XProperty,x);
        Animate(TranslateTransform.YProperty,y);
    }
}
