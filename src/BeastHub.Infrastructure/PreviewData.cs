namespace BeastHub.Infrastructure;

// Older builds strictly reject unknown JSON members. Keep their files intact
// and seed the preview once, including the matching profile / macro IDs.
public static class PreviewData
{
    public static string Prepare(bool demo,string? parent=null)
    {
        var root=parent??LocalFiles.DirectoryPath;
        var previous=Path.Combine(root,demo?"preview-0.4-demo":"preview-0.4");
        if(!Directory.Exists(previous))previous=Path.Combine(root,demo?"preview-0.3-demo":"preview-0.3");
        var target=Path.Combine(root,demo?"preview-0.5-demo":"preview-0.5");
        if(Directory.Exists(previous))root=previous;
        if(Directory.Exists(target)) return target;
        var stage=target+"-"+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(stage);
        foreach(var name in demo?new[]{"demo.json","demo-macros.json"}:new[]{"settings.json","macros.json"})
            foreach(var file in new[]{name,name+".bak"})
            {
                var old=Path.Combine(root,file);
                if(File.Exists(old)) File.Copy(old,Path.Combine(stage,file));
            }
        Directory.Move(stage,target);
        return target;
    }
}
