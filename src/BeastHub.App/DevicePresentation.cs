using static BeastHub.App.UI;

namespace BeastHub.App;

public partial class MainWindow
{
    readonly DeviceArtwork artLibrary=new(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"BeastHub","Artwork"));
    MouseIdentity? identity;
    ImageSource? modelImage;
    DeviceLights? lights;
    CancellationTokenSource? discovery;
    long retryArtworkAt;
    bool OtherMouse => identity is { IsMax:false } && !vm.Connected && !vm.Demo;
    string DisplayStatus => OtherMouse ? T("Обнаружено","Detected") : vm.Status;

    async Task DiscoverModels()
    {
        discovery?.Cancel();
        discovery?.Dispose();
        discovery=null;
        if(vm.Connected)
        {
            // The verified HID identity already gives us the embedded artwork.
            bool changed=identity is { IsMax:false };
            identity=MouseIdentity.Max;
            modelImage=null;
            lights=null;
            if(changed) Render(true);
            return;
        }
        discovery=new();
        var token=discovery.Token;
        try
        {
            var found=await Task.Run(()=>MouseCatalog.Discover(MacroTriggerService.ConnectedMousePaths()),token);
            if(token.IsCancellationRequested) return;
            var selected=vm.Connected || vm.Device.Connection is Link.Wired or Link.Wireless
                ? MouseIdentity.Max : found.FirstOrDefault();
            if(selected!=identity)
            {
                identity=selected;
                retryArtworkAt=0;
                modelImage=null;
                lights=null;
                Render(true);
            }
            if(selected==null || selected.IsMax) return;
            var lighting=LoadLights(selected);
            if(selected.Artwork!=null && modelImage==null && Environment.TickCount64>=retryArtworkAt)
            {
                var loaded=await Task.Run(()=>artLibrary.Load(selected,vm.State.OnlineArtwork,token),token);
                if(token.IsCancellationRequested) return;
                modelImage=loaded;
                if(loaded==null && vm.State.OnlineArtwork)
                    retryArtworkAt=Environment.TickCount64+300000;
            }
            if(vm.Page==Section.Overview) Render(false);
            var available=await lighting;
            if(token.IsCancellationRequested) return;
            lights=available;
            if(vm.Page==Section.Overview) Render(false);
        }
        catch(OperationCanceledException) { }
        catch(Exception)
        {
            if(token.IsCancellationRequested) return;
            identity=null;
            lights=null;
            modelImage=null;
            Render(true);
        }
    }

    static async Task<DeviceLights?> LoadLights(MouseIdentity selected)
    {
        try { return await DeviceLights.Find(selected); }
        catch(Exception) { return null; }
    }

    FrameworkElement UnsupportedPage()
    {
        var content=Stack(Text(identity!.Brand+"  ·  "+identity.Model,20,"Ink",true,12),
            Text(T("Устройство распознано. Для этой модели пока нет проверенного протокола настройки. Команды на мышь не отправляются.",
                "Device detected. A verified settings protocol is not yet available for this model. Device commands are disabled."),14,"Soft",false,20),
            Btn(T("Обзор устройства","Device overview"),()=>vm.Navigate(Section.Overview)));
        return Box(content,26);
    }

    Button LightingButton(DeviceLights current)
    {
        return Btn(T("Цвет RGB","RGB color"),()=>
        {
            if(ChooseColor(vm.State.Active.Rgb??0x64edab) is not int rgb || current!=lights || !OtherMouse) return;
            try { current.Set(rgb); }
            catch(Exception) { vm.Message(T("Windows не предоставила доступ к подсветке.","Windows lighting unavailable."),true); }
        });
    }
}
