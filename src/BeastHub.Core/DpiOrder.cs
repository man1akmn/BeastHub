namespace BeastHub.Core;

public static class DpiOrder
{
    // Move by position, since two levels may have identical DPI values.
    public static MouseSettings Move(MouseSettings settings,int from,int to)
    {
        int count=settings.Stages.Length;
        if((uint)from>=count) throw new ArgumentOutOfRangeException(nameof(from));
        if((uint)to>=count) throw new ArgumentOutOfRangeException(nameof(to));
        if(from==to) return settings;

        int[] Shift(int[] source)
        {
            var result=(int[])source.Clone();
            int start=Math.Min(from,to);
            Array.Copy(source,start+(from<to?1:0),result,start+(from>to?1:0),Math.Abs(to-from));
            result[to]=source[from];
            return result;
        }

        int active=settings.ActiveStage;
        if(active==from) active=to;
        else if(from<active && active<=to) active--;
        else if(to<=active && active<from) active++;

        return settings with
        {
            ActiveStage=active,
            Stages=Shift(settings.Stages),
            YStages=settings.YStages is {} y ? Shift(y) : null,
            DpiColors=settings.DpiColors is {} colors ? Shift(colors) : null
        };
    }

    public static MouseSettings RemoveActive(MouseSettings settings)
    {
        int last=settings.Stages.Length-1;
        if(last==0) throw new InvalidOperationException("Keep at least one DPI level.");
        // Park the removed color in the first unused slot, ready for Add.
        var moved=Move(settings,settings.ActiveStage,last);
        return moved with
        {
            Stages=moved.Stages[..last], YStages=moved.YStages?[..last],
            ActiveStage=Math.Min(settings.ActiveStage,last-1)
        };
    }
}
