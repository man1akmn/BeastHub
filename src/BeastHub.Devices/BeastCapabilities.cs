using BeastHub.Core;
namespace BeastHub.Devices;

// The protocol already checks receiver revision, firmware, link and readable fields.
public sealed class BeastCapabilities(bool demo=false) : IDeviceCapabilitiesProvider
{
    public DeviceCapabilities Describe(DeviceState state)
    {
        var verified=demo || state.Firmware=="1.0.2.7" && (state.Connection==Link.Wired || state.Connection==Link.Wireless && state.ReceiverFirmware=="1.0.2.7");
        var snapshot=state with {Settings=state.Settings?.Copy(),Writable=verified?state.Writable:Features.None,
            Rates=state.Rates?.Where(hz=>demo || state.Connection==Link.Wireless || hz<=1000).ToArray()};
        return new("WLMOUSE",demo?"Beast X Max · DEMO":"Beast X Max",snapshot,
            50,30000,50,6,MouseSettings.StandardButtons,true,Sensor:new(15,30,[0.7,1,2]),
            ButtonActions:[..MouseSettings.StandardButtons,"Key","Dpi"]);
    }
}
