using BeastHub.Core;

namespace BeastHub.Infrastructure.Tests;

public class PreviewDataTests
{
    [Fact]
    public void MigrationKeepsLegacyFilesAndProfileIdentity()
    {
        var root=Directory.CreateTempSubdirectory("BeastHub-Migration-");
        try
        {
            var original=AppState.Create();
            var legacy=new JsonSettingsStorage(root.FullName);
            legacy.Save(original);
            var file=Path.Combine(root.FullName,"settings.json");
            var old=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
            old.AsObject().Remove("onlineArtwork");
            old["profiles"]![0]!["settings"]!.AsObject().Remove("dpiColors");
            File.WriteAllText(file,old.ToJsonString());
            var target=new JsonSettingsStorage(PreviewData.Prepare(false,root.FullName));
            var state=target.Load();
            Assert.Equal(original.ActiveId,state.ActiveId);
            Assert.True(state.OnlineArtwork);
            Assert.Null(state.Active.Settings.DpiColors);
            target.Save(state with {OnlineArtwork=false});
            Assert.False(new JsonSettingsStorage(PreviewData.Prepare(false,root.FullName)).Load().OnlineArtwork);
            Assert.Equal(old.ToJsonString(),File.ReadAllText(file));
            Assert.NotEqual(PreviewData.Prepare(true,root.FullName),PreviewData.Prepare(false,root.FullName));
        }
        finally {root.Delete(true);}
    }
}
