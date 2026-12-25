using BeastHub.Core;
using System.Text.Json;

namespace BeastHub.Infrastructure.Tests;

public class TestHistoryTests : IDisposable
{
    readonly DirectoryInfo root=Directory.CreateTempSubdirectory("BH6-");
    public void Dispose()=>root.Delete(true);
    MouseTestResult Result(string name="Test")
    {
        var measurement=new MouseTestSession(new(MouseTestKind.Dpi),name,1000);
        measurement.Begin(0);
        measurement.Feed(10,new(3000,0,0,0));
        return measurement.Read(1510).Data;
    }

    [Fact]
    public void HistorySurvivesRestartCanRemoveOrClearAndIsolatesDemo()
    {
        var history=new MouseTestHistory(root.FullName);
        var first=Result();var second=Result();
        history.Add(first);
        history.Add(second);
        var reopened=new MouseTestHistory(root.FullName);
        Assert.Equal(new[]{second,first},reopened.Load());
        var demo=new MouseTestHistory(root.FullName,true);
        Assert.Empty(demo.Load());
        demo.Add(second);
        Assert.Equal(first,Assert.Single(reopened.Remove(second.Id)));
        reopened.Clear();
        Assert.Empty(history.Load());Assert.Single(demo.Load());
    }
    [Fact]
    public void JsonRoundTripAndInvariantCsvEscapeQuotedDeviceName()
    {
        var history=new MouseTestHistory(root.FullName);
        var result=Result("=Test,\"Mouse\"");
        history.Add(result);
        var json=Path.Combine(root.FullName,"out.json");
        var csv=Path.Combine(root.FullName,"out.csv");
        history.Export(json);history.Export(csv);
        using var doc=JsonDocument.Parse(File.ReadAllBytes(json));
        var item=doc.RootElement.GetProperty("results")[0];
        Assert.Equal(result.Id,item.GetProperty("id").GetGuid());
        Assert.Equal("Dpi",item.GetProperty("kind").GetString());
        string line=File.ReadAllLines(csv)[1];
        Assert.Contains("\"'=Test,\"\"Mouse\"\"\"",line);
        Assert.Contains(",1.51,",line);
        Assert.Throws<InvalidDataException>(()=>history.Export(Path.Combine(root.FullName,"test-history.json")));
        Assert.Throws<InvalidDataException>(()=>history.Export(Path.Combine(root.FullName,"settings.json")));
    }
    [Fact]
    public void CorruptHistoryIsNotOverwritten()
    {
        var path=Path.Combine(root.FullName,"test-history.json");
        File.WriteAllText(path,"{}");
        Assert.Throws<JsonException>(()=>new MouseTestHistory(root.FullName).Add(Result()));
        Assert.Equal("{}",File.ReadAllText(path));
    }
}
