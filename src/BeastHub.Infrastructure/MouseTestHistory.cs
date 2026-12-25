using BeastHub.Core;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BeastHub.Infrastructure;

public sealed class MouseTestHistory
{
    readonly string file;
    const int MaxBytes=32*1024*1024;
    sealed record HistoryFile(int Version,MouseTestResult[] Results);
    static readonly JsonSerializerOptions Options=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,MaxDepth=12,AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        Converters={new JsonStringEnumConverter<MouseTestKind>(allowIntegerValues:false)}
    };

    public MouseTestHistory(string? directory=null,bool demo=false)
    {
        file=Path.Combine(directory??LocalFiles.DirectoryPath,demo?"test-history-demo.json":"test-history.json");
    }

    static void Check(MouseTestResult r)
    {
        if(r==null || r.Id==Guid.Empty || r.Device is not {Length:>0 and <=128} || r.Device.Any(char.IsControl) ||
            !double.IsFinite(r.Seconds) || r.Seconds<0 || r.Time==default)throw new InvalidDataException();
        bool valid=r.Kind switch
        {
            MouseTestKind.Polling=>r.Polling is {Events:>0,SamplesHz.Length:100 or 150 or 300} p &&
                p.SamplesHz.Length==r.Seconds*10 && p.SamplesHz.All(v=>v>=0),
            MouseTestKind.Dpi=>r.Dpi is {Nominal:>0,DistanceCm:>0,Counts:>0,Measured:>0},
            MouseTestKind.Buttons or MouseTestKind.DoubleClick=>r.Buttons is
                {Downs.Length:5,Ups.Length:5,Fast.Length:5,ThresholdMs:>=1 and <=500} b &&
                b.Downs.Concat(b.Ups).Concat(b.Fast).All(v=>v is >=0 and <100000000),
            _=>false
        };
        if(!valid)throw new InvalidDataException();
    }

    public MouseTestResult[] Load()
    {
        if(!File.Exists(file))return [];
        using var stream=File.OpenRead(file);
        if(stream.Length>MaxBytes)throw new InvalidDataException();
        var history=JsonSerializer.Deserialize<HistoryFile>(stream,Options);
        if(history==null || history.Version!=1 || history.Results==null)throw new InvalidDataException();
        foreach(var result in history.Results)Check(result);
        return history.Results;
    }

    public MouseTestResult[] Add(MouseTestResult result)
    {
        Check(result);
        MouseTestResult[] rows=[result,..Load()];
        LocalFiles.Write(file,Serialize(rows));
        return rows;
    }
    public void Clear()=>File.Delete(file);
    public MouseTestResult[] Remove(Guid id)
    {
        var rows=Load().Where(x=>x.Id!=id).ToArray();
        LocalFiles.Write(file,Serialize(rows));
        return rows;
    }
    static byte[] Serialize(MouseTestResult[] rows)
    {
        var data=JsonSerializer.SerializeToUtf8Bytes(new HistoryFile(1,rows),Options);
        if(data.Length>MaxBytes)throw new InvalidDataException();
        return data;
    }

    public void Export(string path)
    {
        var rows=Load();
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext is not (".json" or ".csv") || Path.GetFileName(path).ToLowerInvariant() is
            "test-history.json" or "test-history-demo.json" or "settings.json" or "macros.json" or "demo.json" or "demo-macros.json")
            throw new InvalidDataException();
        LocalFiles.Write(path,ext==".json"?Serialize(rows):Csv(rows));
    }

    static byte[] Csv(MouseTestResult[] rows)
    {
        static string Number(object? value)=>Convert.ToString(value,CultureInfo.InvariantCulture)??"";
        static string Quote(string value)
        {
            if(value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@')value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        var s=new StringBuilder("\uFEFFid,timeUtc,test,device,seconds,events,currentHz,averageHz,minHz,maxHz,meanIntervalMs,nominalDpi,distanceCm,counts,measuredDpi,deviationPercent,thresholdMs,downs,ups,suspects,wheelUp,wheelDown,wheelLeft,wheelRight");
        foreach(var key in new[]{"left","right","middle","back","forward"})s.Append($",{key}Down,{key}Up,{key}Fast");
        s.AppendLine(",samplesHz100ms");
        foreach(var r in rows)
        {
            var p=r.Polling;var d=r.Dpi;var b=r.Buttons;
            s.AppendJoin(',',new object?[]{r.Id,r.Time.UtcDateTime.ToString("O",CultureInfo.InvariantCulture),r.Kind,Quote(r.Device),r.Seconds,
                p?.Events,p?.CurrentHz,p?.AverageHz,p?.MinimumHz,p?.MaximumHz,p?.IntervalMs,d?.Nominal,d?.DistanceCm,
                d?.Counts,d?.Measured,d?.DeviationPercent,b?.ThresholdMs,b?.Downs.Sum(),b?.Ups.Sum(),b?.Fast.Sum(),
                b?.Up,b?.Down,b?.Left,b?.Right}.Select(Number));
            for(int i=0;i<5;i++)s.Append(',').Append(Number(b?.Downs[i])).Append(',').Append(Number(b?.Ups[i])).Append(',').Append(Number(b?.Fast[i]));
            s.Append(',').AppendLine(p==null?"":Quote(string.Join(" ",p.SamplesHz)));
        }
        return Encoding.UTF8.GetBytes(s.ToString());
    }
}
